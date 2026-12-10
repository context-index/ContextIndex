// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Events;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.ClientSync;

/// <summary>
/// How personal projects are indexed (owner decision Q18): a commit of a synced folder queues an index run of its personal project (trigger
/// <c>client-sync</c>) after <see cref="ClientAgentPersonalIndexing.DebounceSeconds"/> without further commits; the runs of personal projects
/// share a lane of their own in the indexing coordinator (<see cref="ClientAgentPersonalIndexing.MaxConcurrentRuns"/>, one by default) and run
/// with the policy's CPU limit, so company projects always keep workers. The first commit of a folder also sets the folder's kind from its
/// file list (code, documentation or mixed), before its first run.
/// </summary>
public sealed class PersonalIndexing(
    IServiceScopeFactory scopes,
    IPersonalProjectDirectory directory,
    ClientAgentPolicyService policies,
    ClientBlobStore store,
    ILogger<PersonalIndexing> logger)
    : IIndexingLanes, IDomainEventHandler<ClientSourceCommitted>, IDomainEventHandler<SettingsChanged>, IDomainEventHandler<ProjectChanged>, IDisposable
{
    /// <summary>The name of the lane of personal projects.</summary>
    public const string LaneName = "personal";

    /// <summary>Who requests the runs (the run's <c>RequestedBy</c>).</summary>
    public const string RequestedBy = "client-agent";

    private readonly ConcurrentDictionary<string, Timer> pending = new(StringComparer.Ordinal);

    /// <summary>Index runs queued by commits so far (tests).</summary>
    internal int Queued;

    public async Task<IndexingLane?> LaneOfAsync(string projectId, CancellationToken cancellationToken)
    {
        if (!PersonalProjectIds.IsReserved(projectId) || !(await directory.GetAsync(cancellationToken)).IsPersonal(projectId)) return null;
        var policy = await policies.GetAsync(cancellationToken);
        return new IndexingLane(LaneName, Math.Max(1, policy.PersonalIndexing.MaxConcurrentRuns));
    }

    public async Task HandleAsync(ClientSourceCommitted domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.Generation == 1) await DetectKindAsync(domainEvent, cancellationToken);
        var policy = await policies.GetAsync(cancellationToken);
        var delay = TimeSpan.FromSeconds(Math.Max(0, policy.PersonalIndexing.DebounceSeconds));
        if (delay == TimeSpan.Zero)
        {
            await EnqueueAsync(domainEvent.ProjectId);
            return;
        }
        // Debounce: every commit of the project moves its run further out, so a burst of commits makes one run.
        pending.AddOrUpdate(domainEvent.ProjectId,
            id => new Timer(_ => Fire(id), null, delay, Timeout.InfiniteTimeSpan),
            (_, timer) => { timer.Change(delay, Timeout.InfiniteTimeSpan); return timer; });
    }

    /// <summary>A policy change brings the CPU limit of every personal project in line with the policy.</summary>
    public async Task HandleAsync(SettingsChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.Section != ClientAgentPolicyService.SettingsKey) return;
        policies.Invalidate();
        var cpu = (await policies.GetAsync(cancellationToken)).PersonalIndexing.CpuLimitPercent;
        using var scope = scopes.CreateScope();
        var ids = await scope.ServiceProvider.GetRequiredService<IClientSyncDb>().PersonalProjects.AsNoTracking().Select(p => p.ProjectId).ToListAsync(cancellationToken);
        if (ids.Count == 0) return;
        await scope.ServiceProvider.GetRequiredService<IProjectsDb>().Projects.Where(p => ids.Contains(p.Id) && p.CpuLimitPercent != cpu)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.CpuLimitPercent, cpu), cancellationToken);
    }

    /// <summary>A deleted project's pending run is dropped.</summary>
    public Task HandleAsync(ProjectChanged domainEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.Change == "deleted" && pending.TryRemove(domainEvent.ProjectId, out var timer)) timer.Dispose();
        return Task.CompletedTask;
    }

    private void Fire(string projectId)
    {
        if (pending.TryRemove(projectId, out var timer)) timer.Dispose();
        _ = Task.Run(() => EnqueueAsync(projectId));
    }

    private async Task EnqueueAsync(string projectId)
    {
        try
        {
            using var scope = scopes.CreateScope();
            if (scope.ServiceProvider.GetService<IIndexingCoordinator>() is not { } coordinator) return;
            await coordinator.EnqueueAsync(projectId, IndexTrigger.ClientSync, false, RequestedBy, CancellationToken.None);
            Interlocked.Increment(ref Queued);
        }
        catch (Exception ex)
        {
            // A project deleted meanwhile, or a stopping host: the next commit queues the run again.
            logger.LogWarning(ex, "Could not queue the index run of personal project {Project} after a sync", projectId);
        }
    }

    /// <summary>The kind of a newly synced folder from the paths of its first manifest (the agent's selection of code and documentation files).</summary>
    private async Task DetectKindAsync(ClientSourceCommitted committed, CancellationToken cancellationToken)
    {
        try
        {
            var manifest = store.ReadManifest(committed.OwnerUserId, committed.SourceId, committed.Generation);
            if (manifest is null || manifest.Count == 0) return;
            using var scope = scopes.CreateScope();
            var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
            var kind = SourceKindDetector.Detect(manifest.Select(e => e.Path), settings).Kind;
            await scope.ServiceProvider.GetRequiredService<ProjectService>().SetClientSyncFolderKindAsync(committed.SourceId, kind, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not detect the kind of synced folder {Source}; it stays mixed", committed.SourceId);
        }
    }

    public void Dispose()
    {
        foreach (var timer in pending.Values) timer.Dispose();
        pending.Clear();
    }
}
