// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Buffers.Binary;
using System.Globalization;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Events;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using Microsoft.EntityFrameworkCore;
using SourceStates = ContextIndex.Modules.ClientSync.ClientSourceStates;

namespace ContextIndex.Modules.ClientSync;

/// <summary>The blob uploads (packs and parts) the server accepts at once from all devices (backpressure: more get 429 with Retry-After).</summary>
public sealed class ClientSyncUploadGate(ClientSyncStoreOptions options)
{
    private readonly SemaphoreSlim slots = new(Math.Max(1, options.MaxConcurrentUploads), Math.Max(1, options.MaxConcurrentUploads));

    /// <summary>How long a refused upload should wait.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);

    /// <summary>A slot for one upload, released on dispose; throws 429 when every slot is taken.</summary>
    public IDisposable Enter()
    {
        if (!slots.Wait(0))
            throw new ClientSyncException(429, ClientAgentErrorCodes.ServerBusy, ClientSyncMessages.ServerBusy) { RetryAfter = RetryAfter };
        return new Slot(slots);
    }

    private sealed class Slot(SemaphoreSlim slots) : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0) slots.Release();
        }
    }
}

/// <summary>
/// The sync protocol of the client agent on the server (plan section 3): sessions with a full manifest or delta changes against a base
/// generation, the hashes the owner's store lacks (never another user's: no cross-user lookup), packs and resumable uploads, the commit
/// with optimistic concurrency on the generation, quotas with reservations, aborts, and the takeover of a folder by another device of the
/// owner. Every request is checked against the policy (switched on, Central mode), the device (not revoked, its owner's) and the folder
/// (the owner's, synced by this device). Audited per session (<c>agent.sync-started</c>, <c>agent.sync-committed</c>,
/// <c>agent.sync-rejected</c>, <c>agent.sync-aborted</c>) with counts and bytes, never paths; blob transfers are counted in the commit entry.
/// </summary>
public sealed class ClientSyncService(
    IClientSyncDb db,
    ClientBlobStore store,
    ClientAgentPolicyService policies,
    ClientAgentDeployment deployment,
    ISettingsStore settings,
    ClientSyncUploadGate gate,
    TimeProvider time,
    IAuditLog? audit = null,
    FeatureUsageCounters? counters = null,
    IDomainEventPublisher? events = null,
    Indexing.IIndexingDb? indexing = null,
    ClientAgentAlerts? alerts = null,
    IAgentUserDirectory? users = null,
    IClientGitBase? gitBase = null)
{
    /// <summary>How long an open session lives without activity.</summary>
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(24);

    /// <summary>The Retry-After of 503 <c>server-busy</c> (low disk space).</summary>
    public static readonly TimeSpan BusyRetryAfter = TimeSpan.FromMinutes(5);

    private const string UploadIncomplete = "upload-incomplete";
    private const string NotFound = "not-found";
    private const string InvalidBody = "invalid-body";

    private DateTimeOffset Now => time.GetUtcNow();

    // ---- Sessions -------------------------------------------------------------------------------------------------------------------------

    /// <summary>Opens a sync session of a folder (409 when another one is open, the base generation is old or another device syncs it).</summary>
    public async Task<ClientSyncSessionInfo> OpenSessionAsync(ClientSyncCaller caller, Guid sourceId, OpenClientSyncSessionRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caller);
        ArgumentNullException.ThrowIfNull(request);
        var mode = request.Mode == ClientSyncMode.Delta ? ClientSyncSessionModes.Delta : ClientSyncSessionModes.Full;
        try
        {
            await EnsureAllowedAsync(caller, cancellationToken);
        }
        catch (ClientSyncException ex) when (ex.Code == ClientAgentErrorCodes.PolicyDisabled)
        {
            Count(ClientSyncUsage.SyncRejectedPolicy);
            await RejectedAsync(sourceId, mode, ex.Code);
            throw;
        }
        var source = await OwnSourceAsync(caller, sourceId, tracking: false, cancellationToken);
        if (source.DeviceId != caller.DeviceId)
            throw await RejectAsync(sourceId, mode, new ClientSyncException(409, ClientAgentErrorCodes.SourceTakenOver, ClientSyncMessages.SourceTakenOver));
        if (source.State == SourceStates.Suspended)
        {
            Count(ClientSyncUsage.SyncRejectedPolicy);
            throw await RejectAsync(sourceId, mode, new ClientSyncException(403, ClientAgentErrorCodes.SourceNotActive, ClientSyncMessages.SourceSuspended));
        }
        if (source.State == SourceStates.Paused)
            throw await RejectAsync(sourceId, mode, new ClientSyncException(409, ClientAgentErrorCodes.SourceNotActive, ClientSyncMessages.SourcePaused));
        if (store.IsLowOnSpace())
            throw await RejectAsync(sourceId, mode,
                new ClientSyncException(503, ClientAgentErrorCodes.ServerBusy, ClientSyncMessages.ServerBusy) { RetryAfter = BusyRetryAfter });

        await ExpireStaleAsync(source.FolderId, cancellationToken);
        if (await db.ClientSyncSessions.AnyAsync(s => s.SourceId == source.FolderId && s.State == ClientSyncSessionStates.Open, cancellationToken))
            throw await RejectAsync(sourceId, mode, new ClientSyncException(409, ClientAgentErrorCodes.SessionOpen, ClientSyncMessages.SessionOpen));
        if (request.BaseGeneration != source.Generation)
        {
            Count(ClientSyncUsage.SyncConflict);
            throw await RejectAsync(sourceId, mode,
                new ClientSyncException(409, ClientAgentErrorCodes.GenerationConflict, ClientSyncMessages.GenerationConflict));
        }
        if (mode == ClientSyncSessionModes.Delta && source.State == SourceStates.ResyncRequired)
            throw await RejectAsync(sourceId, mode, new ClientSyncException(409, ClientAgentErrorCodes.GenerationConflict, ClientSyncMessages.ResyncRequired));

        var session = new ClientSyncSession
        {
            SourceId = source.FolderId, DeviceId = caller.DeviceId, BaseGeneration = source.Generation, Mode = mode, State = ClientSyncSessionStates.Open,
            CreatedAt = Now, ExpiresAt = Now + SessionLifetime,
        };
        db.ClientSyncSessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(ClientSyncAuditActions.SyncStarted, source.FolderId, true,
            $"session: {session.Id}; mode: {mode}; base generation: {session.BaseGeneration}");
        return new ClientSyncSessionInfo(session.Id, source.FolderId, session.BaseGeneration, request.Mode, session.ExpiresAt);
    }

    /// <summary>Receives the full manifest of a full session and answers with the first page of missing hashes and the rejected entries.</summary>
    /// <param name="gitBases">Git-aware sync: commits the working copy is based on (<see cref="ClientAgentProtocol.GitBaseParameter"/>).</param>
    public Task<ClientManifestResult> PutManifestAsync(ClientSyncCaller caller, Guid sessionId, IReadOnlyList<ClientManifestEntry> entries,
        CancellationToken cancellationToken, IReadOnlyList<string>? gitBases = null) =>
        StageAsync(caller, sessionId, ClientSyncSessionModes.Full, (base_, limits) => ClientManifestRules.MergeFull(base_, entries, limits), gitBases,
            cancellationToken);

    /// <summary>Receives the changes of a delta session against its base generation.</summary>
    public Task<ClientManifestResult> PutChangesAsync(ClientSyncCaller caller, Guid sessionId, IReadOnlyList<ClientChangeEntry> changes,
        CancellationToken cancellationToken, IReadOnlyList<string>? gitBases = null) =>
        StageAsync(caller, sessionId, ClientSyncSessionModes.Delta, (base_, limits) => ClientManifestRules.MergeChanges(base_, changes, limits), gitBases,
            cancellationToken);

    private async Task<ClientManifestResult> StageAsync(ClientSyncCaller caller, Guid sessionId, string mode,
        Func<IReadOnlyCollection<ClientManifestEntry>, ClientManifestLimits, ClientManifestMerge> merge, IReadOnlyList<string>? gitBases,
        CancellationToken cancellationToken)
    {
        var policy = await EnsureAllowedAsync(caller, cancellationToken);
        var (session, source) = await OpenSessionOfAsync(caller, sessionId, cancellationToken);
        if (session.Mode != mode)
            throw new ClientSyncException(400, InvalidBody, mode == ClientSyncSessionModes.Full
                ? "A delta session takes changes (PUT …/changes), not a full manifest."
                : "A full session takes the full manifest (PUT …/manifest), not changes.");
        var owner = caller.OwnerUserId;
        var baseEntries = store.ReadManifest(owner, source.FolderId, session.BaseGeneration);
        var resync = source.State == SourceStates.ResyncRequired || baseEntries is null;
        if (baseEntries is null)
        {
            // The manifest of the base generation is gone (a restore without the content store): only a full manifest can heal the folder.
            await MarkResyncRequiredAsync(source.FolderId, cancellationToken);
            if (mode == ClientSyncSessionModes.Delta)
                throw new ClientSyncException(409, ClientAgentErrorCodes.GenerationConflict, ClientSyncMessages.ResyncRequired);
            baseEntries = [];
        }
        var result = merge(baseEntries, await LimitsAsync(policy, cancellationToken));

        // Only content the base does not reference can be missing (the cleanup never removes referenced blobs); after a restore, all is checked.
        var known = resync ? new HashSet<string>(StringComparer.Ordinal) : baseEntries.Select(e => e.Hash).ToHashSet(StringComparer.Ordinal);
        var missing = new List<ClientManifestEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in result.Entries)
        {
            if (!seen.Add(entry.Hash) || known.Contains(entry.Hash) || store.Exists(owner, entry.Hash)) continue;
            missing.Add(entry);
        }
        var missingBytes = missing.Sum(e => e.Size);

        var (usage, limit) = await QuotaAsync(owner, policy, cancellationToken);
        var otherReservations = Math.Max(0, usage.ReservedBytes - session.MissingBytes);
        if (usage.RawBytes + otherReservations + missingBytes > limit)
        {
            Count(ClientSyncUsage.SyncRejectedQuota);
            await CloseAsync(session, owner, ClientSyncSessionStates.Aborted, ClientAgentErrorCodes.QuotaExceeded, cancellationToken);
            await db.ClientSources.Where(s => s.FolderId == source.FolderId)
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, SourceStates.QuotaExceeded).SetProperty(s => s.UpdatedAt, Now), cancellationToken);
            await WriteAuditAsync(ClientSyncAuditActions.SyncRejected, source.FolderId, false,
                $"session: {session.Id}; reason: {ClientAgentErrorCodes.QuotaExceeded}; missing bytes: {missingBytes}; used bytes: {usage.RawBytes}; quota bytes: {limit}");
            if (alerts is not null) await alerts.QuotaExceededAsync(owner, await OwnerNameAsync(owner, cancellationToken), limit, cancellationToken);
            throw new ClientSyncException(507, ClientAgentErrorCodes.QuotaExceeded, ClientSyncMessages.QuotaExceeded);
        }
        store.EnsureFreeSpace(missingBytes);

        // The quota above counts seeded contents too: they take the same room in the owner's area as uploaded ones.
        var seeded = await SeedFromGitAsync(caller, source, gitBases, missing, policy, cancellationToken);
        if (seeded.Count > 0)
        {
            missing = missing.Where(e => !seeded.Contains(e.Hash)).ToList();
            missingBytes = missing.Sum(e => e.Size);
        }

        store.WriteStaged(owner, session.Id, result.Entries, missing.Select(e => e.Hash).ToList(), seeded.Count);
        var reservationChange = missingBytes - session.MissingBytes;
        if (reservationChange != 0) await ReserveAsync(owner, reservationChange, cancellationToken);
        await db.ClientSyncSessions.Where(s => s.Id == session.Id).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.Added, result.Added).SetProperty(s => s.Changed, result.Changed).SetProperty(s => s.Deleted, result.Deleted)
            .SetProperty(s => s.Renamed, result.Renamed).SetProperty(s => s.MissingCount, missing.Count).SetProperty(s => s.MissingBytes, missingBytes)
            .SetProperty(s => s.ExpiresAt, Now + SessionLifetime), cancellationToken);
        if (result.Rejected.Any(r => r.Reason is ClientRejectionReasons.TooLarge or ClientRejectionReasons.Excluded or ClientRejectionReasons.Limit))
            Count(ClientSyncUsage.SyncRejectedPolicy);
        return Page(missing.Select(e => e.Hash).ToList(), 0, missing.Count, missingBytes, result.Rejected) with { Seeded = seeded.Count };
    }

    /// <summary>
    /// Git-aware sync: takes the missing contents that a company repository readable by the owner has unchanged at the agent's base commit
    /// (<see cref="IClientGitBase"/>) into the owner's store. Returns their hashes. Only for a folder with a Git remote, only with valid
    /// commit ids, and never for content the owner could not read in that company project.
    /// </summary>
    private async Task<HashSet<string>> SeedFromGitAsync(ClientSyncCaller caller, ClientSource source, IReadOnlyList<string>? gitBases,
        IReadOnlyList<ClientManifestEntry> missing, ClientAgentPolicy policy, CancellationToken cancellationToken)
    {
        var seeded = new HashSet<string>(StringComparer.Ordinal);
        var commits = gitBases?.Where(ClientAgentProtocol.IsCommitId).Distinct(StringComparer.Ordinal).Take(ClientAgentProtocol.MaxGitBases).ToList() ?? [];
        if (gitBase is null || source.GitRemote is not { } remote || commits.Count == 0 || missing.Count == 0) return seeded;
        long blobs = 0, raw = 0, onDisk = 0;
        try
        {
            await gitBase.SeedAsync(caller.OwnerUserId, remote, commits, missing, policy.MaxFileBytes, async (hash, content) =>
            {
                var write = await store.WriteAsync(caller.OwnerUserId, hash, content, cancellationToken);
                if (write is null) return false;
                seeded.Add(hash);
                if (write.Created)
                {
                    blobs++;
                    raw += write.RawBytes;
                    onDisk += write.StoredBytes;
                }
                return true;
            }, cancellationToken);
        }
        finally
        {
            if (blobs > 0) await StoredAsync(caller, blobs, raw, onDisk, uploaded: false);
        }
        if (seeded.Count > 0) Count(ClientSyncUsage.SyncGitSeeded);
        return seeded;
    }

    /// <summary>A further page of the missing hashes (<see cref="ClientManifestResult.NextPage"/>).</summary>
    public async Task<ClientManifestResult> GetMissingAsync(ClientSyncCaller caller, Guid sessionId, string? page, CancellationToken cancellationToken)
    {
        await EnsureAllowedAsync(caller, cancellationToken);
        var (session, _) = await OpenSessionOfAsync(caller, sessionId, cancellationToken);
        if (!int.TryParse(page ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out var offset))
            throw new ClientSyncException(400, InvalidBody, "The page cursor is not valid.");
        var missing = store.ReadStagedMissing(caller.OwnerUserId, session.Id);
        return Page(missing, offset, session.MissingCount, session.MissingBytes, []);
    }

    private static ClientManifestResult Page(IReadOnlyList<string> missing, int offset, int count, long bytes, IReadOnlyList<ClientRejectedEntry> rejected)
    {
        var size = ClientAgentProtocol.Defaults.MissingPageSize;
        var next = offset + size < missing.Count ? (offset + size).ToString(CultureInfo.InvariantCulture) : null;
        return new ClientManifestResult
        {
            Missing = missing.Skip(offset).Take(size).ToList(), MissingCount = count, MissingBytes = bytes, NextPage = next, Rejected = rejected,
        };
    }

    /// <summary>
    /// Commits the session: every referenced blob must be in the owner's store (409 <c>missing-blobs</c> with the list), the folder must
    /// still be at the base generation (409 <c>generation-conflict</c>). Writes the new manifest generation, the folder's counters, releases
    /// the reservation and announces <see cref="ClientSourceCommitted"/>.
    /// </summary>
    public async Task<ClientCommitResult> CommitAsync(ClientSyncCaller caller, Guid sessionId, CancellationToken cancellationToken)
    {
        await EnsureAllowedAsync(caller, cancellationToken);
        var (session, source) = await OpenSessionOfAsync(caller, sessionId, cancellationToken);
        var owner = caller.OwnerUserId;
        var staged = store.ReadStaged(owner, session.Id) ?? throw new ClientSyncException(409, InvalidBody, ClientSyncMessages.NoManifest);
        var stillMissing = store.ReadStagedMissing(owner, session.Id).Where(h => !store.Exists(owner, h)).ToList();
        var seededBlobs = store.ReadStagedSeeded(owner, session.Id);
        if (stillMissing.Count > 0)
            throw new ClientSyncException(409, ClientAgentErrorCodes.MissingBlobs, ClientSyncMessages.MissingBlobs) { Missing = stillMissing };

        var generation = session.BaseGeneration + 1;
        if (source.Generation != session.BaseGeneration || !store.TryWriteManifest(owner, source.FolderId, generation, staged, out var manifestHash))
            throw await ConflictAsync(session, owner, cancellationToken);
        var files = staged.Count;
        var bytes = staged.Sum(e => e.Size);
        var now = Now;
        var updated = await db.ClientSources
            .Where(s => s.FolderId == source.FolderId && s.Generation == session.BaseGeneration && s.DeviceId == caller.DeviceId)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.Generation, generation).SetProperty(s => s.ManifestHash, manifestHash)
                .SetProperty(s => s.FileCount, files).SetProperty(s => s.TotalBytes, bytes).SetProperty(s => s.LastCommitAt, now).SetProperty(s => s.UpdatedAt, now)
                .SetProperty(s => s.State, s => s.State == SourceStates.QuotaExceeded || s.State == SourceStates.ResyncRequired ? SourceStates.Active : s.State),
                cancellationToken);
        if (updated == 0)
        {
            store.DeleteManifest(owner, source.FolderId, generation);
            var current = await db.ClientSources.AsNoTracking().FirstOrDefaultAsync(s => s.FolderId == source.FolderId, cancellationToken);
            if (current is not null && current.DeviceId != caller.DeviceId)
                throw new ClientSyncException(409, ClientAgentErrorCodes.SourceTakenOver, ClientSyncMessages.SourceTakenOver);
            throw await ConflictAsync(session, owner, cancellationToken);
        }
        await db.ClientSyncSessions.Where(s => s.Id == session.Id)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, ClientSyncSessionStates.Committed).SetProperty(s => s.CommittedAt, now), cancellationToken);
        if (session.MissingBytes != 0) await ReserveAsync(owner, -session.MissingBytes, cancellationToken);
        store.DeleteStaged(owner, session.Id);
        var uploaded = await db.ClientSyncSessions.Where(s => s.Id == session.Id).Select(s => s.UploadedBytes).FirstAsync(cancellationToken);
        await WriteAuditAsync(ClientSyncAuditActions.SyncCommitted, source.FolderId, true, string.Create(CultureInfo.InvariantCulture,
            $"session: {session.Id}; mode: {session.Mode}; generation: {generation}; files: {files}; bytes: {bytes}; added: {session.Added}; changed: {session.Changed}; " +
            $"deleted: {session.Deleted}; renamed: {session.Renamed}; missing blobs: {session.MissingCount}; uploaded bytes: {uploaded}; " +
            $"taken from the company repository: {seededBlobs}"));
        Count(session.Mode == ClientSyncSessionModes.Delta ? ClientSyncUsage.SyncDelta : ClientSyncUsage.SyncFull);
        if (events is not null) await events.PublishAsync(new ClientSourceCommitted(source.ProjectId, source.FolderId, owner, generation), cancellationToken);
        await WarnQuotaAsync(owner, cancellationToken);
        return new ClientCommitResult
        {
            Generation = generation, Added = session.Added, Changed = session.Changed, Deleted = session.Deleted, Renamed = session.Renamed, UploadedBytes = uploaded,
        };
    }

    /// <summary>Aborts a session of this device (an already closed one is left as it is).</summary>
    public async Task AbortAsync(ClientSyncCaller caller, Guid sessionId, CancellationToken cancellationToken)
    {
        await EnsureAllowedAsync(caller, cancellationToken, write: false);
        var session = await db.ClientSyncSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId && s.DeviceId == caller.DeviceId, cancellationToken)
                      ?? throw new ClientSyncException(404, NotFound, ClientSyncMessages.SessionNotFound);
        if (session.State != ClientSyncSessionStates.Open) return;
        if (await CloseAsync(session, caller.OwnerUserId, ClientSyncSessionStates.Aborted, "aborted-by-agent", cancellationToken))
            await WriteAuditAsync(ClientSyncAuditActions.SyncAborted, session.SourceId, true, $"session: {session.Id}; reason: aborted by the agent");
    }

    // ---- Folders --------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Another device of the owner takes a folder over (owner decision Q7): from now on only this device syncs it; the previous device's open
    /// session is aborted and its next request gets 409 <c>source-taken-over</c>.
    /// </summary>
    public async Task<ClientSourceInfo> TakeoverAsync(ClientSyncCaller caller, Guid sourceId, CancellationToken cancellationToken)
    {
        await EnsureAllowedAsync(caller, cancellationToken);
        var source = await OwnSourceAsync(caller, sourceId, tracking: true, cancellationToken);
        if (source.DeviceId == caller.DeviceId) return Info(source);
        if (source.State == SourceStates.Suspended)
            throw new ClientSyncException(403, ClientAgentErrorCodes.SourceNotActive, ClientSyncMessages.SourceSuspended);
        var previous = source.DeviceId;
        foreach (var open in await db.ClientSyncSessions.AsNoTracking()
                     .Where(s => s.SourceId == source.FolderId && s.State == ClientSyncSessionStates.Open).ToListAsync(cancellationToken))
            await CloseAsync(open, caller.OwnerUserId, ClientSyncSessionStates.Aborted, ClientAgentErrorCodes.SourceTakenOver, cancellationToken);
        source.DeviceId = caller.DeviceId;
        source.UpdatedAt = Now;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(ClientSyncAuditActions.SourceTakenOver, source.FolderId, true, $"project: {source.ProjectId}; from device: {previous}; to device: {caller.DeviceId}");
        Count(ClientSyncUsage.SourceTakenOver);
        return Info(source);
    }

    /// <summary>The folder's generation and state, and the latest index run of its personal project (counts only: no paths, no server data).</summary>
    public async Task<ClientSourceStatus> StatusAsync(ClientSyncCaller caller, Guid sourceId, CancellationToken cancellationToken)
    {
        await EnsureAllowedAsync(caller, cancellationToken, write: false);
        var source = await OwnSourceAsync(caller, sourceId, tracking: false, cancellationToken);
        var status = new ClientSourceStatus { SourceId = source.FolderId, Generation = source.Generation, State = source.State };
        if (indexing is null) return status;
        var run = await indexing.IndexRuns.AsNoTracking().Where(r => r.ProjectId == source.ProjectId).OrderByDescending(r => r.QueuedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (run is null) return status;
        var diagnostics = await indexing.IndexDiagnostics.AsNoTracking().CountAsync(d => d.RunId == run.Id, cancellationToken);
        return status with
        {
            RunState = RunState(run.Status), RunFinishedAt = run.FinishedAt, DiagnosticCount = diagnostics,
            FilesIndexed = run.FilesAdded + run.FilesChanged + run.FilesRenamed + run.FilesUnchanged,
        };
    }

    /// <summary>The protocol's name of a run status: <c>queued</c>, <c>running</c>, <c>succeeded</c>, <c>completed-with-errors</c>, ...</summary>
    public static string RunState(Core.Indexing.IndexRunStatus status) =>
        string.Concat(status.ToString().Select((c, i) => char.IsUpper(c) ? (i > 0 ? "-" : "") + char.ToLowerInvariant(c) : c.ToString()));

    /// <summary>A folder as the protocol reports it.</summary>
    public static ClientSourceInfo Info(ClientSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new ClientSourceInfo
        {
            SourceId = source.FolderId, ProjectId = source.ProjectId, DisplayName = source.DisplayName, RootId = source.RootId, Generation = source.Generation,
            ActiveDeviceId = source.DeviceId, State = source.State, FileCount = (int)Math.Min(int.MaxValue, source.FileCount), TotalBytes = source.TotalBytes,
            LastCommitAt = source.LastCommitAt,
        };
    }

    // ---- Blobs ----------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Stores the frames of a pack (<see cref="PackFrame"/>, <paramref name="frames"/> already decompressed and capped): each frame's content
    /// is checked against its hash; frames that do not match are reported as invalid and not stored; frames the store has are reported as
    /// stored without writing. Needs an open session of this device; refused (507) when the owner's quota would be exceeded.
    /// </summary>
    public async Task<ClientPackResult> WritePackAsync(ClientSyncCaller caller, Stream frames, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(frames);
        using var slot = gate.Enter();
        var policy = await EnsureAllowedAsync(caller, cancellationToken);
        await EnsureUploadingAsync(caller, cancellationToken);
        var owner = caller.OwnerUserId;
        var (usage, limit) = await QuotaAsync(owner, policy, cancellationToken);
        var stored = new List<string>();
        var invalid = new List<string>();
        var header = new byte[PackFrame.HeaderBytes];
        long blobs = 0, raw = 0, onDisk = 0;
        try
        {
            while (true)
            {
                var read = await frames.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
                if (read == 0) break;
                if (read < header.Length) throw new ClientSyncException(400, InvalidBody, "The pack ends inside a frame header.");
                var hash = Convert.ToHexStringLower(header.AsSpan(0, PackFrame.HashBytes));
                var length = BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(PackFrame.HashBytes));
                if (length > (ulong)policy.MaxFileBytes) throw new ClientSyncException(413, ClientAgentErrorCodes.TooLarge, ClientSyncMessages.TooLarge);
                var content = new byte[(int)length];
                if (await frames.ReadAtLeastAsync(content, content.Length, throwOnEndOfStream: false, cancellationToken) < content.Length)
                    throw new ClientSyncException(400, InvalidBody, "The pack ends inside a frame.");
                if (store.Exists(owner, hash))
                {
                    stored.Add(hash);
                    continue;
                }
                if (usage.RawBytes + raw + content.Length > limit)
                    throw new ClientSyncException(507, ClientAgentErrorCodes.QuotaExceeded, ClientSyncMessages.QuotaExceeded);
                var write = await store.WriteAsync(owner, hash, content, cancellationToken);
                if (write is null)
                {
                    invalid.Add(hash);
                    continue;
                }
                stored.Add(hash);
                if (!write.Created) continue;
                blobs++;
                raw += write.RawBytes;
                onDisk += write.StoredBytes;
            }
        }
        finally
        {
            // Stored blobs count even when a later frame failed.
            if (blobs > 0) await StoredAsync(caller, blobs, raw, onDisk);
        }
        return new ClientPackResult { Stored = stored, Invalid = invalid };
    }

    /// <summary>Starts a resumable upload of a large file, or resumes the owner's open upload of the same content.</summary>
    public async Task<ClientUploadInfo> StartUploadAsync(ClientSyncCaller caller, StartClientUploadRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var policy = await EnsureAllowedAsync(caller, cancellationToken);
        await EnsureUploadingAsync(caller, cancellationToken);
        if (!ClientAgentProtocol.IsContentHash(request.Hash)) throw new ClientSyncException(400, InvalidBody, ClientSyncMessages.InvalidHash);
        if (request.Size < 0 || request.Size > policy.MaxFileBytes) throw new ClientSyncException(413, ClientAgentErrorCodes.TooLarge, ClientSyncMessages.TooLarge);
        var owner = caller.OwnerUserId;
        var existing = store.ListUploads(owner).FirstOrDefault(u => u.Hash == request.Hash && u.Size == request.Size);
        if (existing is not null) return UploadInfo(owner, existing);
        if (!store.Exists(owner, request.Hash))
        {
            var (usage, limit) = await QuotaAsync(owner, policy, cancellationToken);
            if (usage.RawBytes + request.Size > limit) throw new ClientSyncException(507, ClientAgentErrorCodes.QuotaExceeded, ClientSyncMessages.QuotaExceeded);
            store.EnsureFreeSpace(request.Size);
        }
        var upload = new ClientUploadState(Guid.NewGuid(), caller.DeviceId, request.Hash, request.Size, ClientAgentProtocol.Defaults.PartBytes, Now);
        store.CreateUpload(owner, upload);
        return UploadInfo(owner, upload);
    }

    /// <summary>The upload's parts received so far (resume after an interruption).</summary>
    public async Task<ClientUploadInfo> GetUploadAsync(ClientSyncCaller caller, Guid uploadId, CancellationToken cancellationToken)
    {
        await EnsureAllowedAsync(caller, cancellationToken, write: false);
        return UploadInfo(caller.OwnerUserId, FindUpload(caller, uploadId));
    }

    /// <summary>Stores one part (0-based) of an upload; its length must be the part size (the last part: the rest).</summary>
    public async Task PutPartAsync(ClientSyncCaller caller, Guid uploadId, int part, Stream body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        using var slot = gate.Enter();
        await EnsureAllowedAsync(caller, cancellationToken);
        var upload = FindUpload(caller, uploadId);
        if (part < 0 || part >= upload.PartCount || !await store.WritePartAsync(caller.OwnerUserId, upload, part, body, cancellationToken))
            throw new ClientSyncException(400, InvalidBody, ClientSyncMessages.InvalidPart);
    }

    /// <summary>Completes an upload: checks the whole content against its hash and moves it into the owner's store.</summary>
    public async Task CompleteUploadAsync(ClientSyncCaller caller, Guid uploadId, CancellationToken cancellationToken)
    {
        using var slot = gate.Enter();
        var policy = await EnsureAllowedAsync(caller, cancellationToken);
        var owner = caller.OwnerUserId;
        var upload = FindUpload(caller, uploadId);
        if (store.Exists(owner, upload.Hash))
        {
            store.DeleteUpload(owner, upload.UploadId);
            return;
        }
        if (store.ReceivedParts(owner, upload).Count < upload.PartCount)
            throw new ClientSyncException(409, UploadIncomplete, ClientSyncMessages.UploadIncomplete);
        var (usage, limit) = await QuotaAsync(owner, policy, cancellationToken);
        if (usage.RawBytes + upload.Size > limit) throw new ClientSyncException(507, ClientAgentErrorCodes.QuotaExceeded, ClientSyncMessages.QuotaExceeded);
        try
        {
            var assembled = await store.AssembleAsync(owner, upload, cancellationToken);
            var write = await store.WriteFileAsync(owner, upload.Hash, assembled, cancellationToken)
                        ?? throw new ClientSyncException(422, ClientRejectionReasons.InvalidHash, ClientSyncMessages.UploadHashMismatch);
            if (write.Created) await StoredAsync(caller, 1, write.RawBytes, write.StoredBytes);
        }
        finally
        {
            store.DeleteUpload(owner, upload.UploadId);
        }
    }

    private ClientUploadState FindUpload(ClientSyncCaller caller, Guid uploadId) =>
        store.FindUpload(caller.OwnerUserId, uploadId) ?? throw new ClientSyncException(404, NotFound, ClientSyncMessages.UploadNotFound);

    private ClientUploadInfo UploadInfo(string owner, ClientUploadState upload) =>
        new(upload.UploadId, upload.PartBytes, store.Exists(owner, upload.Hash) ? Enumerable.Range(0, upload.PartCount).ToList() : store.ReceivedParts(owner, upload));

    /// <summary>Blob content is accepted only while this device has an open session (a stolen token cannot fill the owner's area at will).</summary>
    private async Task EnsureUploadingAsync(ClientSyncCaller caller, CancellationToken cancellationToken)
    {
        var now = Now;
        if (!await db.ClientSyncSessions.AnyAsync(s => s.DeviceId == caller.DeviceId && s.State == ClientSyncSessionStates.Open && s.ExpiresAt > now,
                cancellationToken))
            throw new ClientSyncException(409, ClientAgentErrorCodes.SessionExpired, ClientSyncMessages.NoOpenSession);
    }

    /// <summary>Counts newly stored blobs in the owner's storage and in the device's open sessions (the commit entry reports them).</summary>
    /// <param name="uploaded">False for contents taken from a company repository (git-aware sync): they count in the storage, not as uploaded bytes.</param>
    private async Task StoredAsync(ClientSyncCaller caller, long blobs, long raw, long onDisk, bool uploaded = true)
    {
        // Not the request's token: a stored blob is counted even when the request was cancelled afterwards.
        var cancellationToken = CancellationToken.None;
        await db.InsertIfMissingAsync(new ClientStorageUsage { OwnerUserId = caller.OwnerUserId, UpdatedAt = Now }, cancellationToken);
        var now = Now;
        await db.ClientStorage.Where(u => u.OwnerUserId == caller.OwnerUserId).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.BlobCount, s => s.BlobCount + blobs).SetProperty(s => s.RawBytes, s => s.RawBytes + raw)
            .SetProperty(s => s.StoredBytes, s => s.StoredBytes + onDisk).SetProperty(s => s.UpdatedAt, now), cancellationToken);
        if (!uploaded) return;
        var expires = now + SessionLifetime;
        await db.ClientSyncSessions.Where(s => s.DeviceId == caller.DeviceId && s.State == ClientSyncSessionStates.Open)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.UploadedBytes, s => s.UploadedBytes + raw).SetProperty(s => s.ExpiresAt, expires), cancellationToken);
    }

    // ---- Access, quota, plumbing ----------------------------------------------------------------------------------------------------------

    /// <summary>The feature is on (Central mode, policy enabled) and the device is the caller's and not revoked.</summary>
    internal async Task<ClientAgentPolicy> EnsureAllowedAsync(ClientSyncCaller caller, CancellationToken cancellationToken, bool write = true)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var policy = await policies.GetAsync(cancellationToken);
        if (!deployment.Central || !policy.Enabled)
            throw new ClientSyncException(403, ClientAgentErrorCodes.PolicyDisabled, ClientSyncMessages.PolicyDisabled);
        var device = await db.AgentDevices.AsNoTracking().Where(d => d.Id == caller.DeviceId)
            .Select(d => new { d.OwnerUserId, d.RevokedAt }).FirstOrDefaultAsync(cancellationToken);
        if (device is null || device.RevokedAt is not null || !string.Equals(device.OwnerUserId, caller.OwnerUserId, StringComparison.Ordinal))
            throw new ClientSyncException(401, ClientAgentErrorCodes.DeviceRevoked, ClientSyncMessages.DeviceRevoked);
        // A suspended area (an administrator, or offboarding) accepts no sync and no new synced folder; reading the folders' state, an
        // upload's state and aborting a session stay possible (write: false), so the agent can show why it stopped.
        if (write && await db.ClientStorage.AsNoTracking().AnyAsync(s => s.OwnerUserId == caller.OwnerUserId && s.SuspendedAt != null, cancellationToken))
            throw new ClientSyncException(403, ClientAgentErrorCodes.SourceNotActive, ClientSyncMessages.SourceSuspended);
        return policy;
    }

    /// <summary>The caller's folder (404 for an unknown folder and for another user's folder alike: no existence oracle).</summary>
    private async Task<ClientSource> OwnSourceAsync(ClientSyncCaller caller, Guid sourceId, bool tracking, CancellationToken cancellationToken)
    {
        var query = tracking ? db.ClientSources : db.ClientSources.AsNoTracking();
        return await query.FirstOrDefaultAsync(s => s.FolderId == sourceId && s.OwnerUserId == caller.OwnerUserId, cancellationToken)
               ?? throw new ClientSyncException(404, NotFound, ClientSyncMessages.SourceNotFound);
    }

    /// <summary>An open, unexpired session of this device whose folder this device still syncs.</summary>
    private async Task<(ClientSyncSession Session, ClientSource Source)> OpenSessionOfAsync(ClientSyncCaller caller, Guid sessionId,
        CancellationToken cancellationToken)
    {
        var session = await db.ClientSyncSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId && s.DeviceId == caller.DeviceId, cancellationToken)
                      ?? throw new ClientSyncException(404, NotFound, ClientSyncMessages.SessionNotFound);
        var source = await db.ClientSources.AsNoTracking()
            .FirstOrDefaultAsync(s => s.FolderId == session.SourceId && s.OwnerUserId == caller.OwnerUserId, cancellationToken);
        if (source is not null && source.DeviceId != caller.DeviceId)
            throw new ClientSyncException(409, ClientAgentErrorCodes.SourceTakenOver, ClientSyncMessages.SourceTakenOver);
        if (session.State != ClientSyncSessionStates.Open || source is null)
            throw new ClientSyncException(409, ClientAgentErrorCodes.SessionExpired, ClientSyncMessages.SessionClosed);
        if (session.ExpiresAt <= Now)
        {
            if (await CloseAsync(session, caller.OwnerUserId, ClientSyncSessionStates.Expired, "expired", cancellationToken))
                await WriteAuditAsync(ClientSyncAuditActions.SyncAborted, session.SourceId, true, $"session: {session.Id}; reason: expired");
            throw new ClientSyncException(409, ClientAgentErrorCodes.SessionExpired, ClientSyncMessages.SessionClosed);
        }
        return (session, source);
    }

    /// <summary>The owner's storage row (created on first use) and quota.</summary>
    private async Task<(ClientStorageUsage Usage, long Limit)> QuotaAsync(string owner, ClientAgentPolicy policy, CancellationToken cancellationToken)
    {
        await db.InsertIfMissingAsync(new ClientStorageUsage { OwnerUserId = owner, UpdatedAt = Now }, cancellationToken);
        var usage = await db.ClientStorage.AsNoTracking().FirstAsync(u => u.OwnerUserId == owner, cancellationToken);
        return (usage, usage.QuotaOverrideBytes ?? policy.QuotaBytesPerUser);
    }

    private async Task ReserveAsync(string owner, long change, CancellationToken cancellationToken)
    {
        await db.InsertIfMissingAsync(new ClientStorageUsage { OwnerUserId = owner, UpdatedAt = Now }, cancellationToken);
        await db.ClientStorage.Where(u => u.OwnerUserId == owner).ExecuteUpdateAsync(u => u
            .SetProperty(s => s.ReservedBytes, s => s.ReservedBytes + change > 0 ? s.ReservedBytes + change : 0), cancellationToken);
    }

    /// <summary>What the server accepts in a manifest: the policy's sizes and counts, and the exclusions it never indexes.</summary>
    private async Task<ClientManifestLimits> LimitsAsync(ClientAgentPolicy policy, CancellationToken cancellationToken)
    {
        var system = await settings.GetAsync(cancellationToken);
        var excludes = new IgnoreMatcher(ignoreCase: true);
        excludes.Add(system.GlobalExcludePatterns ?? []);
        excludes.Add(policy.ExtraExcludePatterns);
        return new ClientManifestLimits(policy.MaxFileBytes, policy.MaxFilesPerSource, path => SensitiveFiles.IsSensitive(path) || excludes.IsIgnored(path));
    }

    /// <summary>Closes an open session (state, reason, reservation, staging); false when it was not open anymore.</summary>
    internal async Task<bool> CloseAsync(ClientSyncSession session, string owner, string state, string reason, CancellationToken cancellationToken)
    {
        var closed = await db.ClientSyncSessions.Where(s => s.Id == session.Id && s.State == ClientSyncSessionStates.Open)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, state).SetProperty(s => s.Error, reason), cancellationToken);
        if (closed == 0) return false;
        if (session.MissingBytes != 0) await ReserveAsync(owner, -session.MissingBytes, cancellationToken);
        store.DeleteStaged(owner, session.Id);
        return true;
    }

    /// <summary>Sessions of the folder that expired while open (their device never came back).</summary>
    private async Task ExpireStaleAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        var now = Now;
        var stale = await db.ClientSyncSessions.AsNoTracking()
            .Where(s => s.SourceId == sourceId && s.State == ClientSyncSessionStates.Open && s.ExpiresAt <= now).ToListAsync(cancellationToken);
        foreach (var session in stale)
        {
            var owner = await db.ClientSources.AsNoTracking().Where(s => s.FolderId == session.SourceId).Select(s => s.OwnerUserId).FirstAsync(cancellationToken);
            if (await CloseAsync(session, owner, ClientSyncSessionStates.Expired, "expired", cancellationToken))
                await WriteAuditAsync(ClientSyncAuditActions.SyncAborted, session.SourceId, true, $"session: {session.Id}; reason: expired");
        }
    }

    private async Task<ClientSyncException> ConflictAsync(ClientSyncSession session, string owner, CancellationToken cancellationToken)
    {
        Count(ClientSyncUsage.SyncConflict);
        await CloseAsync(session, owner, ClientSyncSessionStates.Aborted, ClientAgentErrorCodes.GenerationConflict, cancellationToken);
        await WriteAuditAsync(ClientSyncAuditActions.SyncRejected, session.SourceId, false,
            $"session: {session.Id}; reason: {ClientAgentErrorCodes.GenerationConflict}; base generation: {session.BaseGeneration}");
        return new ClientSyncException(409, ClientAgentErrorCodes.GenerationConflict, ClientSyncMessages.GenerationConflict);
    }

    private async Task MarkResyncRequiredAsync(Guid sourceId, CancellationToken cancellationToken)
    {
        var marked = await db.ClientSources.Where(s => s.FolderId == sourceId && s.State != SourceStates.ResyncRequired)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, SourceStates.ResyncRequired).SetProperty(s => s.UpdatedAt, Now), cancellationToken);
        if (marked > 0 && alerts is not null) await NotifySyncFailedAsync(db, alerts, sourceId, cancellationToken);
    }

    /// <summary>Tells the owner of a folder that it must be synced again (its personal project's name is in the text: to the owner only).</summary>
    internal static async Task NotifySyncFailedAsync(IClientSyncDb db, ClientAgentAlerts alerts, Guid sourceId, CancellationToken cancellationToken)
    {
        var folder = await db.ClientSources.AsNoTracking().Where(s => s.FolderId == sourceId).Select(s => new { s.ProjectId, s.OwnerUserId, s.DisplayName })
            .FirstOrDefaultAsync(cancellationToken);
        if (folder is not null) await alerts.SyncFailedAsync(folder.OwnerUserId, folder.ProjectId, folder.DisplayName, cancellationToken);
    }

    /// <summary>After a commit: tells the owner (and the administrators) when the area reached the policy's share of its quota.</summary>
    private async Task WarnQuotaAsync(string owner, CancellationToken cancellationToken)
    {
        if (alerts is null) return;
        var policy = await policies.GetAsync(cancellationToken);
        if (policy.QuotaWarningPercent <= 0) return;
        var (usage, limit) = await QuotaAsync(owner, policy, cancellationToken);
        if (limit <= 0 || usage.RawBytes * 100 < limit * policy.QuotaWarningPercent) return;
        var percent = (int)Math.Min(100, usage.RawBytes * 100 / limit);
        await alerts.QuotaWarningAsync(owner, await OwnerNameAsync(owner, cancellationToken), usage.RawBytes, limit, percent, cancellationToken);
    }

    private async Task<string> OwnerNameAsync(string owner, CancellationToken cancellationToken) =>
        users is not null && await users.FindAsync(owner, cancellationToken) is { } user ? user.DisplayName : owner;

    private async Task<ClientSyncException> RejectAsync(Guid sourceId, string mode, ClientSyncException exception)
    {
        await RejectedAsync(sourceId, mode, exception.Code);
        return exception;
    }

    private Task RejectedAsync(Guid sourceId, string mode, string reason) =>
        WriteAuditAsync(ClientSyncAuditActions.SyncRejected, sourceId, false, $"mode: {mode}; reason: {reason}");

    private async Task WriteAuditAsync(string action, Guid sourceId, bool success, string details)
    {
        if (audit is null) return;
        // Not the request's token: a refused or aborted session is still recorded.
        await audit.WriteAsync(new AuditEvent { Action = action, Target = sourceId.ToString("D"), Success = success, Details = details }, CancellationToken.None);
    }

    private void Count(string name) => counters?.Count(FeatureUsageKeys.Feature, name);
}
