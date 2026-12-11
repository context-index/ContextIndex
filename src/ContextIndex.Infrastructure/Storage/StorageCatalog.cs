// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Storage;

/// <summary>Where one project's knowledge is read and written.</summary>
public sealed record StorageRoute(string ProjectId, int Slot, ProjectDatabase? Database, string? UnavailableReason)
{
    public bool IsShared => Database is null;
}

/// <summary>
/// The routing table of the management database (project → active knowledge database, slot → database), cached in memory.
/// Projects without an active dedicated database use the shared knowledge tables (slot 0); a project whose database is
/// still being provisioned is unavailable instead (never silently redirected to another database). Changes made by this
/// process apply immediately (<see cref="Invalidate"/>); changes of other processes after <c>CatalogRefreshSeconds</c>.
/// </summary>
public sealed class StorageCatalog(IServiceScopeFactory scopeFactory, ContextIndexOptions options, SharedKnowledgeStore shared) : IProjectStorageDirectory
{
    private static readonly AsyncLocal<RouteOverride?> Override = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private volatile Snapshot? snapshot;
    private long version;

    public StorageProviderKind SharedProvider => shared.ProviderKind;

    public void Invalidate() => Interlocked.Increment(ref version);

    /// <summary>
    /// Routes the project to <paramref name="target"/> for the current asynchronous flow only (a reindexing job writes into the new
    /// database while every other caller keeps reading the active one). Dispose to end the override.
    /// </summary>
    public IDisposable OverrideRoute(ProjectDatabase target)
    {
        var previous = Override.Value;
        Override.Value = new RouteOverride(target, previous);
        return new Restore(previous);
    }

    private sealed record RouteOverride(ProjectDatabase Target, RouteOverride? Previous)
    {
        public ProjectDatabase? Find(Func<ProjectDatabase, bool> match) => match(Target) ? Target : Previous?.Find(match);
    }

    private sealed class Restore(RouteOverride? previous) : IDisposable
    {
        public void Dispose() => Override.Value = previous;
    }

    public async ValueTask<StorageRoute> RouteAsync(string projectId, CancellationToken cancellationToken)
    {
        if (Override.Value?.Find(d => d.ProjectId == projectId) is { } target) return new StorageRoute(projectId, target.Slot, target, null);
        var current = await GetSnapshotAsync(cancellationToken);
        return current.Route(projectId);
    }

    /// <summary>The active database that serves a slot (null for slot 0 and for unknown or inactive slots).</summary>
    public async ValueTask<ProjectDatabase?> BySlotAsync(int slot, CancellationToken cancellationToken)
    {
        if (slot <= 0) return null;
        if (Override.Value?.Find(d => d.Slot == slot) is { } target) return target;
        var current = await GetSnapshotAsync(cancellationToken);
        return current.BySlot.GetValueOrDefault(slot);
    }

    public async ValueTask<IReadOnlyList<ProjectDatabase>> ActiveDatabasesAsync(CancellationToken cancellationToken) =>
        (await GetSnapshotAsync(cancellationToken)).BySlot.Values.ToList();

    public async Task<ProjectStorageInfo> GetAsync(string projectId, CancellationToken cancellationToken) =>
        Describe(await RouteAsync(projectId, cancellationToken));

    public async Task<IReadOnlyDictionary<string, ProjectStorageInfo>> GetManyAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, ProjectStorageInfo>(StringComparer.Ordinal);
        foreach (var id in projectIds.Distinct(StringComparer.Ordinal)) result[id] = Describe(await RouteAsync(id, cancellationToken));
        return result;
    }

    public ProjectStorageInfo Describe(StorageRoute route) => route.Database is { } db
        ? new ProjectStorageInfo
        {
            ProjectId = route.ProjectId, Provider = db.Provider, Layout = StorageLayout.Dedicated, StorageId = db.Id,
            State = ProjectStorageStates.Active, FallbackReason = db.FallbackReason,
        }
        : new ProjectStorageInfo
        {
            ProjectId = route.ProjectId, Provider = shared.ProviderKind, Layout = StorageLayout.Shared,
            State = route.UnavailableReason is null ? ProjectStorageStates.Active : ProjectStorageStates.Provisioning,
        };

    private async ValueTask<Snapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        var current = snapshot;
        var wanted = Interlocked.Read(ref version);
        var ttl = TimeSpan.FromSeconds(Math.Max(1, options.Storage.CatalogRefreshSeconds));
        if (current is not null && current.Version == wanted && DateTimeOffset.UtcNow - current.LoadedAt < ttl) return current;
        await gate.WaitAsync(cancellationToken);
        try
        {
            current = snapshot;
            wanted = Interlocked.Read(ref version);
            if (current is not null && current.Version == wanted && DateTimeOffset.UtcNow - current.LoadedAt < ttl) return current;
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var rows = await db.ProjectDatabases.AsNoTracking()
                .Where(d => d.State == ProjectDatabaseStates.Active || d.State == ProjectDatabaseStates.Provisioning)
                .ToListAsync(cancellationToken);
            var loaded = new Snapshot(rows, wanted, DateTimeOffset.UtcNow);
            snapshot = loaded;
            return loaded;
        }
        finally
        {
            gate.Release();
        }
    }

    private sealed class Snapshot
    {
        public Snapshot(IReadOnlyList<ProjectDatabase> rows, long version, DateTimeOffset loadedAt)
        {
            Version = version;
            LoadedAt = loadedAt;
            foreach (var row in rows)
            {
                if (row.State == ProjectDatabaseStates.Active)
                {
                    Active[row.ProjectId] = row;
                    BySlot[row.Slot] = row;
                }
                else Provisioning.Add(row.ProjectId);
            }
        }

        public long Version { get; }
        public DateTimeOffset LoadedAt { get; }
        public Dictionary<string, ProjectDatabase> Active { get; } = new(StringComparer.Ordinal);
        public Dictionary<int, ProjectDatabase> BySlot { get; } = [];
        public HashSet<string> Provisioning { get; } = new(StringComparer.Ordinal);

        public StorageRoute Route(string projectId)
        {
            if (Active.TryGetValue(projectId, out var db)) return new StorageRoute(projectId, db.Slot, db, null);
            if (Provisioning.Contains(projectId))
                return new StorageRoute(projectId, 0, null, ServiceMessages.Format(ServiceMessages.StorageBeingProvisioned, projectId));
            return new StorageRoute(projectId, 0, null, null);
        }
    }
}
