// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Storage.EngineIndex;

/// <summary>One build of a project's search index.</summary>
public sealed record EngineIndexBuildView
{
    public required string Build { get; init; }
    public DateTimeOffset ValidatedAt { get; init; }
    public DateTimeOffset? ConfirmedAt { get; init; }
    /// <summary>False when the index is missing or was written by another version of the engine: rebuild it.</summary>
    public bool Usable { get; init; }
    /// <summary>False while changes of the project are being copied; searches use the project's own tables meanwhile.</summary>
    public bool UpToDate { get; init; }
    public long Documents { get; init; }
    public long Chunks { get; init; }
    public long Vectors { get; init; }
    public long? SizeBytes { get; init; }

    internal static EngineIndexBuildView? From(EngineIndexBuildDetails? build) => build is null ? null : new()
    {
        Build = build.State.Build, ValidatedAt = build.State.ValidatedAt, ConfirmedAt = build.State.ConfirmedAt, Usable = build.Usable, UpToDate = build.Current,
        Documents = build.Documents, Chunks = build.Chunks, Vectors = build.Vectors, SizeBytes = build.SizeBytes,
    };
}

/// <summary>The search index of ContextIndex Engine of a project.</summary>
public sealed record EngineIndexView
{
    public required string ProjectId { get; init; }
    /// <summary>The setting <c>ContextIndex:Storage:EngineIndex</c>.</summary>
    public bool Enabled { get; init; }
    /// <summary>False for a project in the shared database: it needs its own database first.</summary>
    public bool Supported { get; init; }
    /// <summary>none, building, ready (waits for the confirmation) or active.</summary>
    public required string State { get; init; }
    /// <summary>The index searches use after the confirmation.</summary>
    public EngineIndexBuildView? Active { get; init; }
    /// <summary>A checked rebuild that waits for the confirmation.</summary>
    public EngineIndexBuildView? Candidate { get; init; }
    /// <summary>The latest rebuild with its progress and the results of its checks.</summary>
    public StorageJobView? Job { get; init; }
}

public static class EngineIndexStates
{
    public const string None = "none";
    public const string Building = "building";
    public const string Ready = "ready";
    public const string Active = "active";
}

/// <summary>
/// The search index of ContextIndex Engine for one project (administrators only): a rebuild beside the project's own tables as a background job,
/// the confirmation that lets searches use it, and the way back. The project's own tables are never changed or deleted.
/// </summary>
public sealed class EngineIndexService(
    ContextIndexDbContext db,
    IProjectsDb projects,
    StorageCatalog catalog,
    EngineIndexes indexes,
    IDataPaths paths,
    IServiceProvider services,
    IAuditLog audit)
{
    public async Task<EngineIndexView> GetAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        await RequireProjectAsync(scope, projectId, cancellationToken);
        var route = await catalog.RouteAsync(projectId, cancellationToken);
        var job = await db.StorageJobs.AsNoTracking().Where(j => j.ProjectId == projectId && j.Method == StorageJobMethods.EngineIndex)
            .OrderByDescending(j => j.CreatedAt).FirstOrDefaultAsync(cancellationToken);
        var details = route is { UnavailableReason: null, Database: { } database } ? await indexes.DescribeAsync(database, cancellationToken) : new EngineIndexDetails(null, null);
        return new EngineIndexView
        {
            ProjectId = projectId, Enabled = indexes.Enabled, Supported = route.Database is not null,
            State = job is not null && StorageJobStatuses.IsOpen(job.Status) ? EngineIndexStates.Building
                : details.Candidate is not null ? EngineIndexStates.Ready
                : details.Active is not null ? EngineIndexStates.Active : EngineIndexStates.None,
            Active = EngineIndexBuildView.From(details.Active), Candidate = EngineIndexBuildView.From(details.Candidate),
            Job = job is null ? null : StorageJobView.From(job),
        };
    }

    /// <summary>Queues the rebuild (<see cref="StorageJobRunner"/>). Searches do not change; indexing of the project waits until it ends.</summary>
    public async Task<StorageJobView> RebuildAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        await RequireProjectAsync(scope, projectId, cancellationToken);
        RequireEnabled();
        var database = await RequireDatabaseAsync(projectId, cancellationToken);
        await RequireNoJobAsync(projectId, cancellationToken);
        var job = new StorageJob
        {
            ProjectId = projectId, Method = StorageJobMethods.EngineIndex, SourceStorageId = database.Id, TargetStorageId = database.Id, TargetProvider = database.Provider,
            RequestedBy = scope.DisplayName, RequestedById = scope.UserId, Phase = "queued", Message = ServiceMessages.StorageJobWaiting,
        };
        db.StorageJobs.Add(job);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The filtered unique index allows one open job per project (also across concurrent requests).
            db.ChangeTracker.Clear();
            throw new InvalidOperationException(ServiceMessages.StorageChangeRunning);
        }
        await AuditAsync(scope, "project.storage.engine-index-rebuild-started", projectId, $"job {job.Id}: rebuild from the stored content of {database.Location}.", cancellationToken);
        services.GetService<StorageJobRunner>()?.Enqueue(job.Id);
        return StorageJobView.From(job);
    }

    /// <summary>Lets searches use the checked rebuild, after it was brought up to date and compared once more.</summary>
    public async Task<EngineIndexView> ConfirmAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        await RequireProjectAsync(scope, projectId, cancellationToken);
        RequireEnabled();
        var database = await RequireDatabaseAsync(projectId, cancellationToken);
        await RequireNoJobAsync(projectId, cancellationToken);
        using (ProjectIndexLease.TryAcquire(paths, projectId) ?? throw new InvalidOperationException(ServiceMessages.StorageProjectIndexing))
        {
            var active = await indexes.ConfirmAsync(database, cancellationToken);
            await AuditAsync(scope, "project.storage.engine-index-confirmed", projectId,
                $"Searches use search index {active.Build}; the tables of {database.Location} are kept.", CancellationToken.None);
        }
        return await GetAsync(scope, projectId, cancellationToken);
    }

    /// <summary>Lets searches use the project's own tables again and deletes the search index. Also works while the setting is off.</summary>
    public async Task<EngineIndexView> RevertAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        await RequireProjectAsync(scope, projectId, cancellationToken);
        var database = await RequireDatabaseAsync(projectId, cancellationToken);
        await RequireNoJobAsync(projectId, cancellationToken);
        if (!await indexes.RevertAsync(database, cancellationToken)) throw new InvalidOperationException(ServiceMessages.EngineIndexNothingToRevert);
        await AuditAsync(scope, "project.storage.engine-index-reverted", projectId, $"Searches use the tables of {database.Location}; the search index was deleted.",
            CancellationToken.None);
        return await GetAsync(scope, projectId, cancellationToken);
    }

    private async Task RequireProjectAsync(AccessScope scope, string projectId, CancellationToken cancellationToken)
    {
        StorageJobService.RequireAdministrator(scope);
        // Another user's personal project is hidden from administrators too.
        if (scope.IsHidden(projectId) || !await projects.Projects.AsNoTracking().AnyAsync(p => p.Id == projectId, cancellationToken))
            throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ProjectNotFound, projectId));
    }

    private void RequireEnabled()
    {
        if (!indexes.Enabled) throw new InvalidOperationException(ServiceMessages.EngineIndexDisabled);
    }

    private async Task<ProjectDatabase> RequireDatabaseAsync(string projectId, CancellationToken cancellationToken)
    {
        var route = await catalog.RouteAsync(projectId, cancellationToken);
        if (route.UnavailableReason is { } reason) throw new InvalidOperationException(reason);
        return route.Database ?? throw new InvalidOperationException(ServiceMessages.EngineIndexSharedDatabase);
    }

    private async Task RequireNoJobAsync(string projectId, CancellationToken cancellationToken)
    {
        if (await db.StorageJobs.AnyAsync(j => j.ProjectId == projectId && StorageJobStatuses.Open.Contains(j.Status), cancellationToken))
            throw new InvalidOperationException(ServiceMessages.StorageChangeRunning);
    }

    private Task AuditAsync(AccessScope scope, string action, string projectId, string details, CancellationToken cancellationToken) =>
        audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = projectId, Details = details }, cancellationToken);
}

/// <summary>After an indexing run the active search index of the project is brought up to date, without waiting for the next search.</summary>
public sealed class EngineIndexRunHandler(EngineIndexes indexes, StorageCatalog catalog) : IDomainEventHandler<IndexRunCompleted>
{
    public async Task HandleAsync(IndexRunCompleted domainEvent, CancellationToken cancellationToken)
    {
        if (!indexes.Enabled) return;
        if ((await catalog.RouteAsync(domainEvent.Run.ProjectId, cancellationToken)) is { UnavailableReason: null, Database: { } database }) indexes.RequestCatchUp(database);
    }
}
