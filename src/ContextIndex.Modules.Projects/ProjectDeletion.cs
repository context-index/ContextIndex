// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Projects;

/// <summary>
/// The journal of a project deletion (<c>ci_project_deletions</c>, one row per project id). The row is written before anything is removed
/// and marks the project as being deleted: the project disappears from the lists, cannot be changed or indexed and its id cannot be reused
/// until the deletion completed. The steps (cancel indexing, retire and remove the project's databases, remove the project and its grants)
/// run in the background, independent of the request that started them, and are resumed after a restart when they were interrupted.
/// </summary>
public sealed class ProjectDeletion
{
    public string ProjectId { get; set; } = "";
    /// <summary>The project's name when the deletion was requested (the project row is removed last).</summary>
    public string ProjectName { get; set; } = "";
    /// <summary><see cref="ProjectDeletionStates"/>.</summary>
    public string State { get; set; } = ProjectDeletionStates.Pending;
    public DateTimeOffset RequestedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>Who requested the deletion (the actor of the final audit entry).</summary>
    public string RequestedBy { get; set; } = "";
    public string? RequestedById { get; set; }
    /// <summary>How the request arrived (ui, api, cli, mcp); the final audit entry keeps it.</summary>
    public string? RequestedChannel { get; set; }
    /// <summary>The credential of the request (apikey:&lt;id&gt;), when not a sign-in session.</summary>
    public string? RequestedCredential { get; set; }
    /// <summary>Attempts so far (a resumed or retried deletion counts again).</summary>
    public int Attempts { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    /// <summary>The reason of the last failure (a service message; never a stack trace).</summary>
    public string? Error { get; set; }
    /// <summary>What was removed (databases, sizes, cancelled runs), for the audit entry and the status.</summary>
    public string? Summary { get; set; }
}

public static class ProjectDeletionStates
{
    /// <summary>Requested; the background step has not started yet (or the server stopped before it started).</summary>
    public const string Pending = "pending";
    /// <summary>The steps are running (or were interrupted by a stop: resumed at the next start).</summary>
    public const string Running = "running";
    /// <summary>A step failed; the project stays hidden and the deletion is retried at the next start or by deleting it again.</summary>
    public const string Failed = "failed";
    /// <summary>Everything was removed; the project id can be used again.</summary>
    public const string Completed = "completed";

    /// <summary>States of a deletion that has not finished (the project is hidden and locked).</summary>
    public static readonly IReadOnlyList<string> Unfinished = [Pending, Running, Failed];

    public static bool IsUnfinished(string state) => state is Pending or Running or Failed;
}

public static class ProjectDeletionQueries
{
    /// <summary>The projects that are not being deleted (lists, the scheduler and the watchers skip the others).</summary>
    public static IQueryable<Core.Projects.Project> NotBeingDeleted(this IProjectsDb db) =>
        db.Projects.Where(p => !db.ProjectDeletions.Any(d => d.ProjectId == p.Id && d.State != ProjectDeletionStates.Completed));
}

/// <summary>Feature usage keys of project deletions (<c>feature:project-deletion.*</c>, allow-listed in feature-usage-keys.json).</summary>
public static class ProjectDeletionUsage
{
    public const string Category = "feature";
    public const string Completed = "project-deletion.completed";
    public const string CompletedAfterResume = "project-deletion.completed-after-resume";
    public const string Failed = "project-deletion.failed";
    public const string Resumed = "project-deletion.resumed";
}

/// <summary>The state of a project deletion (HTTP API, CLI, administration page).</summary>
public sealed record ProjectDeletionStatus
{
    public required string ProjectId { get; init; }
    public required string ProjectName { get; init; }
    /// <summary>pending, running, failed or completed.</summary>
    public required string State { get; init; }
    public DateTimeOffset RequestedAt { get; init; }
    public required string RequestedBy { get; init; }
    public int Attempts { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset? CompletedAt { get; init; }
    public string? Error { get; init; }
    public string? Summary { get; init; }

    /// <summary>True when the deletion finished (successfully); false while it runs or after a failure.</summary>
    public bool Done => State == ProjectDeletionStates.Completed;

    public static ProjectDeletionStatus From(ProjectDeletion row) => new()
    {
        ProjectId = row.ProjectId, ProjectName = row.ProjectName, State = row.State, RequestedAt = row.RequestedAt, RequestedBy = row.RequestedBy,
        Attempts = row.Attempts, StartedAt = row.StartedAt, CompletedAt = row.CompletedAt, Error = row.Error, Summary = row.Summary,
    };
}

/// <summary>
/// Runs project deletions in the background of the process, never on the thread (or the cancellation token) of the request that asked for
/// them: a closed browser tab, a CLI that gives up waiting or a dropped connection cannot stop a deletion halfway. One deletion per project
/// runs at a time; asking again while it runs joins it.
/// </summary>
public interface IProjectDeletionQueue
{
    /// <summary>Starts the deletion of <paramref name="projectId"/> (its journal row must exist) unless it is already running in this process.</summary>
    void Schedule(string projectId);

    /// <summary>Waits until the deletion of <paramref name="projectId"/> ended (or <paramref name="timeout"/> passed); true when it is not running.</summary>
    Task<bool> WaitAsync(string projectId, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>True while the deletion of the project runs in this process.</summary>
    bool IsRunning(string projectId);
}

/// <summary>
/// The in-process deletion runner: each deletion runs in its own dependency-injection scope on the thread pool without the caller's execution
/// context (no request token, no ambient audit tracking). Disposing the queue (the host stops) cancels running deletions between two steps;
/// their journal rows stay unfinished and are resumed at the next start.
/// </summary>
public sealed class ProjectDeletionQueue(IServiceScopeFactory scopeFactory, ILogger<ProjectDeletionQueue> logger) : IProjectDeletionQueue, IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, Task> running = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> again = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private readonly CancellationTokenSource stopping = new();

    public void Schedule(string projectId)
    {
        lock (gate)
        {
            if (stopping.IsCancellationRequested) return;
            if (running.ContainsKey(projectId))
            {
                again[projectId] = 0;
                return;
            }
            // The deletion must not inherit the caller's execution context: the request's audit tracker and actor would otherwise count and
            // attribute the background steps.
            using (ExecutionContext.SuppressFlow()) running[projectId] = Task.Run(() => RunAsync(projectId));
        }
    }

    public async Task<bool> WaitAsync(string projectId, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (!running.TryGetValue(projectId, out var task)) return true;
        try
        {
            await task.WaitAsync(timeout, cancellationToken);
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    public bool IsRunning(string projectId) => running.ContainsKey(projectId);

    private async Task RunAsync(string projectId)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ProjectService>().RunDeletionAsync(projectId, stopping.Token);
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            logger.LogInformation("Deleting project {Project} was interrupted by the shutdown; it is resumed at the next start", LogText.OneLine(projectId));
        }
        catch (Exception ex)
        {
            // RunDeletionAsync records its own failures; this only catches what happened before it could (no database, no scope).
            logger.LogError(ex, "Deleting project {Project} failed", LogText.OneLine(projectId));
        }
        finally
        {
            lock (gate)
            {
                // A request that arrived while this run was ending (a retry after a failure) runs once more instead of being lost.
                if (again.TryRemove(projectId, out _) && !stopping.IsCancellationRequested)
                    using (ExecutionContext.SuppressFlow()) running[projectId] = Task.Run(() => RunAsync(projectId));
                else running.TryRemove(projectId, out _);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (stopping.IsCancellationRequested) return;
        await stopping.CancelAsync();
        try
        {
            await Task.WhenAll(running.Values).WaitAsync(TimeSpan.FromSeconds(15));
        }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
        {
            // Interrupted deletions are resumed at the next start.
        }
        stopping.Dispose();
    }
}
