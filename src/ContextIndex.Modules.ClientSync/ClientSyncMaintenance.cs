// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using SourceStates = ContextIndex.Modules.ClientSync.ClientSourceStates;

namespace ContextIndex.Modules.ClientSync;

/// <summary>What one cleanup of the content store did.</summary>
public sealed record ClientSyncCleanup(
    int SessionsExpired,
    int StagingRemoved,
    int UploadsRemoved,
    int ManifestsRemoved,
    int BlobsRemoved,
    long BytesRemoved,
    int FoldersNeedingResync)
{
    public static readonly ClientSyncCleanup None = new(0, 0, 0, 0, 0, 0, 0);

    public ClientSyncCleanup Add(ClientSyncCleanup other) => new(SessionsExpired + other.SessionsExpired, StagingRemoved + other.StagingRemoved,
        UploadsRemoved + other.UploadsRemoved, ManifestsRemoved + other.ManifestsRemoved, BlobsRemoved + other.BlobsRemoved, BytesRemoved + other.BytesRemoved,
        FoldersNeedingResync + other.FoldersNeedingResync);

    public bool IsEmpty => this == None;

    public string Describe() =>
        $"sessions expired: {SessionsExpired}; staging removed: {StagingRemoved}; uploads removed: {UploadsRemoved}; manifests removed: {ManifestsRemoved}; " +
        $"blobs removed: {BlobsRemoved}; bytes removed: {BytesRemoved}; folders needing a full sync: {FoldersNeedingResync}";
}

/// <summary>
/// Housekeeping of the client agent's content store (run by the daily maintenance; also after a personal project was deleted):
/// <list type="bullet">
/// <item>open sessions past their expiry are closed and their reservations released;</item>
/// <item>staging of closed sessions and resumable uploads older than a day are removed;</item>
/// <item>garbage collection: the blobs referenced by the current manifest of each folder, by pinned generations (index runs) and by the
/// staged manifests of open sessions are kept; every other blob older than <see cref="BlobGrace"/> is removed, as are old manifest
/// generations and the manifests of folders that no longer exist;</item>
/// <item>a folder whose current manifest or content is missing (a restore without the store) becomes <c>resync-required</c>, so its agent
/// sends a full manifest and uploads what is missing.</item>
/// </list>
/// Audited as <c>agent.blobs-collected</c> (system) with counts.
/// </summary>
public sealed class ClientSyncMaintenance(IClientSyncDb db, ClientBlobStore store, TimeProvider time, IAuditLog? audit = null,
    IEnumerable<IClientSyncPins>? pins = null, ClientAgentAlerts? alerts = null)
{
    /// <summary>Unreferenced blobs and old manifest generations are kept this long (an agent may still commit a session that uploaded them).</summary>
    public static readonly TimeSpan BlobGrace = TimeSpan.FromHours(48);

    /// <summary>Staging and uploads of sessions that are not open anymore, and abandoned uploads, are kept this long.</summary>
    public static readonly TimeSpan StagingGrace = TimeSpan.FromHours(24);

    /// <summary>
    /// Deletes the finished sync sessions created before <paramref name="cutoff"/> (the usage retention: the usage reports read them), but never
    /// those of the diagnostics window. Returns how many.
    /// </summary>
    public Task<int> PurgeSessionsAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var window = time.GetUtcNow() - ClientAgentDiagnosticsService.Window;
        var before = cutoff < window ? cutoff : window;
        return db.ClientSyncSessions.Where(s => s.CreatedAt < before && s.State != ClientSyncSessionStates.Open).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>One cleanup of every user's area.</summary>
    public async Task<ClientSyncCleanup> RunAsync(CancellationToken cancellationToken)
    {
        var expired = await ExpireSessionsAsync(cancellationToken);
        var owners = await db.ClientSources.AsNoTracking().Select(s => s.OwnerUserId)
            .Union(db.ClientStorage.AsNoTracking().Select(s => s.OwnerUserId)).Distinct().ToListAsync(cancellationToken);
        var total = ClientSyncCleanup.None with { SessionsExpired = expired };
        foreach (var owner in owners)
            total = total.Add(await CollectAsync(owner, BlobGrace, cancellationToken));
        store.DeleteTemporaryFiles(time.GetUtcNow() - StagingGrace);
        if (!total.IsEmpty) await AuditAsync(total, "all areas");
        return total;
    }

    /// <summary>Closes open sessions past their expiry (their device did not come back).</summary>
    public async Task<int> ExpireSessionsAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var stale = await (from session in db.ClientSyncSessions.AsNoTracking()
                           join source in db.ClientSources.AsNoTracking() on session.SourceId equals source.FolderId
                           where session.State == ClientSyncSessionStates.Open && session.ExpiresAt <= now
                           select new { Session = session, source.OwnerUserId }).ToListAsync(cancellationToken);
        var closed = 0;
        foreach (var item in stale)
        {
            var updated = await db.ClientSyncSessions.Where(s => s.Id == item.Session.Id && s.State == ClientSyncSessionStates.Open)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, ClientSyncSessionStates.Expired).SetProperty(s => s.Error, "expired"), cancellationToken);
            if (updated == 0) continue;
            closed++;
            if (item.Session.MissingBytes != 0) await ReleaseAsync(item.OwnerUserId, item.Session.MissingBytes, cancellationToken);
            store.DeleteStaged(item.OwnerUserId, item.Session.Id);
            if (audit is not null)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = AuditActor.System.Actor, Action = ClientSyncAuditActions.SyncAborted, Target = item.Session.SourceId.ToString("D"),
                    Details = $"session: {item.Session.Id}; reason: expired", Channel = AuditChannels.System,
                }, CancellationToken.None);
        }
        return closed;
    }

    /// <summary>
    /// Garbage collection of one user's area: keeps what current manifests, pinned generations and open sessions reference, removes the rest
    /// once older than <paramref name="grace"/>, and corrects the storage counters.
    /// </summary>
    public async Task<ClientSyncCleanup> CollectAsync(string owner, TimeSpan grace, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(owner);
        var now = time.GetUtcNow();
        var cutoff = now - grace;
        var stagingCutoff = now - StagingGrace;
        var sources = await db.ClientSources.AsNoTracking().Where(s => s.OwnerUserId == owner).ToListAsync(cancellationToken);
        var sourceIds = sources.Select(s => s.FolderId).ToList();
        var openSessions = await db.ClientSyncSessions.AsNoTracking()
            .Where(s => sourceIds.Contains(s.SourceId) && s.State == ClientSyncSessionStates.Open).Select(s => s.Id).ToListAsync(cancellationToken);
        var pinned = new HashSet<(Guid, long)>();
        foreach (var pin in pins ?? [])
            foreach (var item in await pin.PinnedAsync(cancellationToken))
                pinned.Add(item);

        // Staging of sessions that are not open, and uploads nobody completed.
        var stagingRemoved = 0;
        foreach (var (sessionId, changedAt) in store.ListStaged(owner))
        {
            if (openSessions.Contains(sessionId) || changedAt > stagingCutoff) continue;
            store.DeleteStaged(owner, sessionId);
            stagingRemoved++;
        }
        var uploadsRemoved = 0;
        foreach (var upload in store.ListUploads(owner).Where(u => u.CreatedAt < stagingCutoff))
        {
            store.DeleteUpload(owner, upload.UploadId);
            uploadsRemoved++;
        }

        // Mark: current manifests, pinned generations, open sessions.
        var marked = new HashSet<string>(StringComparer.Ordinal);
        var resync = 0;
        foreach (var source in sources)
        {
            var current = store.ReadManifest(owner, source.FolderId, source.Generation);
            if (current is null || current.Any(e => !store.Exists(owner, e.Hash)))
            {
                if (source.State != SourceStates.ResyncRequired)
                {
                    await db.ClientSources.Where(s => s.FolderId == source.FolderId && s.Generation == source.Generation)
                        .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, SourceStates.ResyncRequired).SetProperty(s => s.UpdatedAt, now), cancellationToken);
                    resync++;
                    if (alerts is not null) await ClientSyncService.NotifySyncFailedAsync(db, alerts, source.FolderId, cancellationToken);
                }
            }
            foreach (var entry in current ?? []) marked.Add(entry.Hash);
            foreach (var (_, generation) in pinned.Where(p => p.Item1 == source.FolderId))
                foreach (var entry in store.ReadManifest(owner, source.FolderId, generation) ?? [])
                    marked.Add(entry.Hash);
        }
        foreach (var sessionId in openSessions)
            foreach (var entry in store.ReadStaged(owner, sessionId) ?? [])
                marked.Add(entry.Hash);

        // Manifests: old generations and folders that are gone.
        var manifestsRemoved = 0;
        var known = sources.ToDictionary(s => s.FolderId);
        foreach (var sourceId in store.ListManifestSources(owner))
        {
            if (!known.TryGetValue(sourceId, out var source))
            {
                manifestsRemoved += store.ListManifests(owner, sourceId).Count;
                store.DeleteManifests(owner, sourceId);
                continue;
            }
            foreach (var (generation, writtenAt) in store.ListManifests(owner, sourceId))
            {
                if (generation >= source.Generation || pinned.Contains((sourceId, generation)) || writtenAt > cutoff) continue;
                store.DeleteManifest(owner, sourceId, generation);
                manifestsRemoved++;
            }
        }

        // Sweep.
        long blobs = 0, storedBytes = 0, removedRaw = 0, removedStored = 0;
        var blobsRemoved = 0;
        foreach (var blob in store.EnumerateBlobs(owner).ToList())
        {
            if (marked.Contains(blob.Hash) || blob.LastWriteAt > cutoff)
            {
                blobs++;
                storedBytes += blob.StoredBytes;
                continue;
            }
            var raw = ClientBlobStore.RawLength(blob);
            if (!ClientBlobStore.Delete(blob)) continue;
            blobsRemoved++;
            removedRaw += raw;
            removedStored += blob.StoredBytes;
        }
        if (await db.ClientStorage.AnyAsync(u => u.OwnerUserId == owner, cancellationToken))
            await db.ClientStorage.Where(u => u.OwnerUserId == owner).ExecuteUpdateAsync(u => u
                .SetProperty(s => s.BlobCount, blobs).SetProperty(s => s.StoredBytes, storedBytes)
                .SetProperty(s => s.RawBytes, s => s.RawBytes - removedRaw > 0 ? s.RawBytes - removedRaw : 0)
                .SetProperty(s => s.UpdatedAt, now), cancellationToken);
        return new ClientSyncCleanup(0, stagingRemoved, uploadsRemoved, manifestsRemoved, blobsRemoved, removedStored, resync);
    }

    internal async Task ReleaseAsync(string owner, long bytes, CancellationToken cancellationToken) =>
        await db.ClientStorage.Where(u => u.OwnerUserId == owner)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.ReservedBytes, s => s.ReservedBytes - bytes > 0 ? s.ReservedBytes - bytes : 0), cancellationToken);

    internal async Task AuditAsync(ClientSyncCleanup cleanup, string target)
    {
        if (audit is null) return;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = AuditActor.System.Actor, Action = ClientSyncAuditActions.BlobsCollected, Target = target, Details = cleanup.Describe(),
            Channel = AuditChannels.System,
        }, CancellationToken.None);
    }
}

/// <summary>
/// Deleting a personal project removes its synced folders' sessions, staging, manifests and the blobs no other folder of the owner uses
/// (the database rows go with the project by cascade).
/// </summary>
public sealed class ClientSyncProjectCleanup(IClientSyncDb db, ClientBlobStore store, ClientSyncMaintenance maintenance) : IProjectDeletionParticipant
{
    private readonly Dictionary<string, Captured> captured = new(StringComparer.Ordinal);

    private sealed record Captured(IReadOnlyList<(Guid FolderId, string Owner)> Sources, IReadOnlyList<(Guid Id, Guid SourceId, long MissingBytes)> OpenSessions);

    public async Task OnProjectDeletingAsync(string projectId, CancellationToken cancellationToken)
    {
        var sources = await db.ClientSources.AsNoTracking().Where(s => s.ProjectId == projectId)
            .Select(s => new { s.FolderId, s.OwnerUserId }).ToListAsync(cancellationToken);
        if (sources.Count == 0) return;
        var ids = sources.Select(s => s.FolderId).ToList();
        var open = await db.ClientSyncSessions.AsNoTracking().Where(s => ids.Contains(s.SourceId) && s.State == ClientSyncSessionStates.Open)
            .Select(s => new { s.Id, s.SourceId, s.MissingBytes }).ToListAsync(cancellationToken);
        captured[projectId] = new Captured(sources.Select(s => (s.FolderId, s.OwnerUserId)).ToList(), open.Select(s => (s.Id, s.SourceId, s.MissingBytes)).ToList());
    }

    public async Task OnProjectDeletedAsync(string projectId, CancellationToken cancellationToken)
    {
        if (!captured.Remove(projectId, out var project)) return;
        var owners = project.Sources.ToDictionary(s => s.FolderId, s => s.Owner);
        foreach (var (sessionId, sourceId, missingBytes) in project.OpenSessions)
        {
            var owner = owners[sourceId];
            if (missingBytes != 0) await maintenance.ReleaseAsync(owner, missingBytes, cancellationToken);
            store.DeleteStaged(owner, sessionId);
        }
        // Rows of folders that a provider did not remove by cascade.
        var ids = project.Sources.Select(s => s.FolderId).ToList();
        await db.ClientSources.Where(s => ids.Contains(s.FolderId)).ExecuteDeleteAsync(cancellationToken);
        await db.PersonalProjects.Where(p => p.ProjectId == projectId).ExecuteDeleteAsync(cancellationToken);
        var cleanup = ClientSyncCleanup.None;
        foreach (var (folderId, owner) in project.Sources) store.DeleteManifests(owner, folderId);
        foreach (var owner in project.Sources.Select(s => s.Owner).Distinct(StringComparer.Ordinal))
            cleanup = cleanup.Add(await maintenance.CollectAsync(owner, TimeSpan.Zero, cancellationToken));
        cleanup = cleanup with { ManifestsRemoved = cleanup.ManifestsRemoved + project.Sources.Count };
        await maintenance.AuditAsync(cleanup, "project " + projectId);
    }
}
