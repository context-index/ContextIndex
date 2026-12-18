// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>
/// Live, in-memory progress of running indexing jobs. UI components subscribe to <see cref="Changed"/>. The last snapshot of a run that ended
/// stays available (<see cref="Finished"/>, <see cref="RecentlyFinished"/>), so its view keeps every stage bar with its final state.
/// </summary>
public interface IIndexProgressTracker
{
    event Action<IndexProgress>? Changed;
    event Action<string>? Completed;
    IReadOnlyCollection<IndexProgress> Current { get; }
    IndexProgress? Get(string projectId);
    void Report(IndexProgress progress);

    /// <summary>The run of the project ended; <paramref name="outcome"/> (its final status) replaces the one of its last snapshot when given.</summary>
    void Complete(string projectId, string? outcome = null);

    /// <summary>The last snapshot of a run that ended in this process (null: unknown, still running, or forgotten).</summary>
    IndexProgress? Finished(Guid runId) => null;

    /// <summary>The last snapshot of the project's most recently ended run in this process (null: none).</summary>
    IndexProgress? LastFinished(string projectId) => null;

    /// <summary>The last snapshot of each project's most recently ended run (newest first, at most <paramref name="limit"/> projects).</summary>
    IReadOnlyList<IndexProgress> RecentlyFinished(int limit) => [];
}

public static class IndexProgressAccess
{
    /// <summary>
    /// The running runs of the projects the caller may read (none without a scope). Every list or count of running runs that is shown to a
    /// user goes through this: <see cref="IIndexProgressTracker.Current"/> holds the runs of all users.
    /// </summary>
    public static IReadOnlyList<IndexProgress> CurrentFor(this IIndexProgressTracker tracker, AccessScope? scope) =>
        scope is null ? [] : [.. tracker.Current.Where(p => scope.CanRead(p.ProjectId))];
}

public sealed class IndexProgressTracker : IIndexProgressTracker
{
    /// <summary>How many finished runs keep their last snapshot (the oldest are forgotten first).</summary>
    public const int FinishedCapacity = 64;

    /// <summary>
    /// Minimum time between two UI notifications of a project (progress re-renders about four times per second); the first report of a run,
    /// a change of phase and the end of a run are always sent.
    /// </summary>
    public static readonly TimeSpan NotifyInterval = TimeSpan.FromMilliseconds(250);

    private readonly ConcurrentDictionary<string, IndexProgress> current = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> lastNotified = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<Guid, IndexProgress> finished = new();
    private readonly ConcurrentQueue<Guid> finishedOrder = new();

    public event Action<IndexProgress>? Changed;
    public event Action<string>? Completed;

    public IReadOnlyCollection<IndexProgress> Current => current.Values.ToList();

    public IndexProgress? Get(string projectId) => current.TryGetValue(projectId, out var p) ? p : null;

    public void Report(IndexProgress progress)
    {
        current.TryGetValue(progress.ProjectId, out var previous);
        current[progress.ProjectId] = progress;
        var now = Environment.TickCount64;
        var last = lastNotified.GetOrAdd(progress.ProjectId, 0);
        var always = previous is null || previous.RunId != progress.RunId || previous.Phase != progress.Phase
            || progress.Phase is IndexPhases.Completed or IndexPhases.Failed;
        if (!always && now - last < (long)NotifyInterval.TotalMilliseconds) return;
        lastNotified[progress.ProjectId] = now;
        try { Changed?.Invoke(progress); } catch (Exception) { /* subscriber failures must not break indexing */ }
    }

    public void Complete(string projectId, string? outcome = null)
    {
        if (current.TryRemove(projectId, out var last))
        {
            var final = outcome ?? last.Outcome;
            last = last with
            {
                Outcome = final ?? nameof(IndexRunStatus.Succeeded),
                FinishedAt = last.FinishedAt ?? DateTimeOffset.UtcNow,
                // A snapshot reported before the run settled its stages (older code paths): no stage stays "running" after the run.
                Stages = IndexStages.Settle(last.Stages, final),
                EtaSeconds = null,
            };
            finished[last.RunId] = last;
            finishedOrder.Enqueue(last.RunId);
            while (finishedOrder.Count > FinishedCapacity && finishedOrder.TryDequeue(out var oldest)) finished.TryRemove(oldest, out _);
        }
        lastNotified.TryRemove(projectId, out _);
        try { Completed?.Invoke(projectId); } catch (Exception) { /* ignore subscriber failures */ }
    }

    public IndexProgress? Finished(Guid runId) => finished.TryGetValue(runId, out var p) ? p : null;

    public IndexProgress? LastFinished(string projectId) =>
        finished.Values.Where(p => p.ProjectId == projectId).OrderByDescending(p => p.FinishedAt).FirstOrDefault();

    public IReadOnlyList<IndexProgress> RecentlyFinished(int limit) =>
        finished.Values.OrderByDescending(p => p.FinishedAt).ThenBy(p => p.ProjectId, StringComparer.Ordinal)
            .DistinctBy(p => p.ProjectId, StringComparer.Ordinal).Take(Math.Max(0, limit)).ToList();
}
