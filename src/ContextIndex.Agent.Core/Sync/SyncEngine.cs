// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Buffers.Binary;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Agent.AiTools;
using ContextIndex.Agent.Protocol;
using ContextIndex.Agent.Scanning;
using ContextIndex.Agent.State;
using ContextIndex.Core.ClientAgents;
using ContextIndex.Core.Versioning;

namespace ContextIndex.Agent.Sync;

/// <summary>What a sync of one folder did.</summary>
public sealed record RootSyncResult
{
    public required AgentRoot Root { get; init; }
    /// <summary><c>full</c>, <c>delta</c>, <c>none</c> (no changes), <c>paused</c> or <c>skipped</c> (the folder cannot be synced now).</summary>
    public required string Mode { get; init; }
    public long Generation { get; init; }
    public int Files { get; init; }
    public int Added { get; init; }
    public int Changed { get; init; }
    public int Deleted { get; init; }
    public int Renamed { get; init; }
    public int UploadedBlobs { get; init; }
    public long UploadedBytes { get; init; }
    /// <summary>Contents the server took from its copy of the company repository instead of an upload (git-aware sync).</summary>
    public int Seeded { get; init; }
    public int Skipped { get; init; }
    public int Rejected { get; init; }
    public int Hashed { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
    /// <summary>Why the folder was not synced (<c>skipped</c>).</summary>
    public string? Message { get; init; }
}

/// <summary>
/// Synchronises local folders with the server (section 3 of the plan): handshake (rules, limits, token rotation), scan, a full manifest or a
/// delta session, upload of only the hashes the owner's store lacks (small files in Brotli packs, large files in resumable parts), commit
/// with optimistic concurrency. Transient failures (not reachable, 429, 502–504) are retried with backoff honouring Retry-After; a
/// generation conflict falls back to a full manifest; a file that changes during the upload restarts the session. Offline, nothing is
/// lost: the local state keeps what the server has, so the next sync sends exactly the difference and never re-uploads a stored blob.
/// </summary>
public sealed class SyncEngine
{
    private const int MaxSessionAttempts = 3;
    private const int MaxRequestAttempts = 5;
    private static readonly HashSet<string> TransientSkips = new(StringComparer.Ordinal)
    {
        AgentSkipReasons.Locked, AgentSkipReasons.Changing, AgentSkipReasons.PermissionDenied,
    };

    private readonly AgentWorkspace workspace;
    private readonly AgentApiClient api;
    private readonly AgentScanner scanner;

    public SyncEngine(AgentWorkspace workspace, AgentApiClient api, AgentScanner? scanner = null)
    {
        this.workspace = workspace;
        this.api = api;
        this.scanner = scanner ?? new AgentScanner();
    }

    private static readonly AsyncLocal<Func<TimeSpan, CancellationToken, Task>?> defaultDelay = new();

    /// <summary>Test hook: the wait between retries of every engine created in this asynchronous flow (the commands create their own engines).</summary>
    internal static Func<TimeSpan, CancellationToken, Task>? DefaultDelay
    {
        get => defaultDelay.Value;
        set => defaultDelay.Value = value;
    }

    /// <summary>Waits between retries (tests replace it).</summary>
    public Func<TimeSpan, CancellationToken, Task> Delay { get; set; } = DefaultDelay ?? Task.Delay;

    /// <summary>The backoff of transient failures within one request.</summary>
    public Func<Backoff> BackoffFactory { get; set; } = () => new Backoff(TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(2));

    /// <summary>The last handshake answer.</summary>
    public AgentHelloResponse? Hello { get; private set; }

    /// <summary>The engine runs in the background start (<c>run --background</c>): the first handshake of the device says so once.</summary>
    public bool Background { get; init; }

    /// <summary>
    /// The handshake: sends the agent's version and platform, stores the rules, quota and sources, and stores and confirms a rotated token.
    /// </summary>
    public async Task<AgentHelloResponse> HelloAsync(CancellationToken cancellationToken = default)
    {
        var reportAutostart = Background && workspace.State.GetMeta(AgentMeta.AutostartReported) is null;
        var aiTools = AiToolConfig.Ids.Where(id => workspace.State.GetMeta(AgentMeta.AiTool + id) == "pending").ToArray();
        var reportTray = workspace.State.GetMeta(AgentMeta.TrayShown) == "pending";
        var request = new AgentHelloRequest(AgentVersion.Current, Core.Versioning.ProductInfo.RuntimeIdentifier, Truncate(RuntimeInformation.OSDescription, 128),
            workspace.DeviceName) { AutostartInstalled = reportAutostart, AiToolsSetUp = aiTools, TrayShown = reportTray };
        var hello = await RetryAsync(() => api.HelloAsync(request, cancellationToken), cancellationToken);
        if (hello.MinimumAgentVersion is { } minimum && SemanticVersion.TryParse(minimum, out var required)
            && SemanticVersion.TryParse(AgentVersion.Current, out var current) && current.CompareTo(required) < 0)
            throw new AgentException($"The server needs agent version {minimum} or later; this is {AgentVersion.Current}. Download the current agent from the dashboard.");
        if (hello.RotateToken is { } rotation)
        {
            // Store first, then confirm with the new token: a crash in between leaves a token the server already issued.
            workspace.Tokens.Write(rotation.Token);
            api.Token = rotation.Token;
            await RetryAsync(async () =>
            {
                await api.ConfirmTokenAsync(rotation.Token[..ClientAgentProtocol.DeviceTokenLookupLength], cancellationToken);
                return true;
            }, cancellationToken);
            workspace.Log.Info("The device token was rotated.");
        }
        var state = workspace.State;
        state.SetMeta(AgentMeta.DeviceId, hello.DeviceId.ToString("D"));
        state.SetMeta(AgentMeta.AccountName, hello.AccountName);
        state.SetMeta(AgentMeta.LastHello, JsonSerializer.Serialize(hello with { RotateToken = null }, ClientAgentJsonContext.Default.AgentHelloResponse));
        state.SetMeta(AgentMeta.LastHelloAt, DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        if (reportAutostart) state.SetMeta(AgentMeta.AutostartReported, "1");
        if (reportTray) state.SetMeta(AgentMeta.TrayShown, "reported");
        foreach (var id in aiTools) state.SetMeta(AgentMeta.AiTool + id, "reported");
        if (api.ClockSkew is { } skew && skew.Duration() > TimeSpan.FromMinutes(5))
            workspace.Log.Warn($"The clock of this computer differs from the server's by {(int)skew.Duration().TotalMinutes} minutes; check the time settings.");
        Hello = hello;
        return hello;
    }

    /// <summary>Synchronises every folder that is not paused; one folder's failure does not stop the others (except a refused device).</summary>
    public async Task<IReadOnlyList<(AgentRoot Root, RootSyncResult? Result, AgentException? Error)>> SyncAllAsync(bool full, CancellationToken cancellationToken = default)
    {
        try
        {
            await HelloAsync(cancellationToken);
        }
        catch (AgentApiException ex) when (ex.IsTransient)
        {
            // Not reachable: every folder that would sync now waits with its changes.
            foreach (var root in workspace.State.ListRoots().Where(r => !r.Paused && r.State is not (AgentRootStates.TakenOver or AgentRootStates.Missing)))
                workspace.State.SaveRoot(root with { State = AgentRootStates.Waiting, LastError = Truncate(ex.Message, 500) });
            throw;
        }
        var results = new List<(AgentRoot, RootSyncResult?, AgentException?)>();
        foreach (var root in workspace.State.ListRoots())
        {
            try
            {
                results.Add((root, await SyncRootAsync(root.RootId, full, cancellationToken), null));
            }
            catch (AgentApiException ex) when (ex.ExitCode == AgentExitCodes.Forbidden)
            {
                throw;
            }
            catch (AgentException ex)
            {
                results.Add((root, null, ex));
            }
        }
        return results;
    }

    /// <summary>Synchronises one folder (<paramref name="full"/>: send the whole manifest).</summary>
    public async Task<RootSyncResult> SyncRootAsync(Guid rootId, bool full, CancellationToken cancellationToken = default)
    {
        var state = workspace.State;
        var root = state.FindRoot(rootId) ?? throw new AgentException("The folder is not synced by this agent.");
        if (root.Paused) return new RootSyncResult { Root = root, Mode = "paused", Generation = root.Generation };
        var hello = Hello ?? await HelloAsync(cancellationToken);
        try
        {
            // A folder added after the last handshake (add in another terminal while run is running) is not in it yet: ask again
            // before reporting it as removed on the server.
            if (hello.Sources.All(s => s.SourceId != root.SourceId)) hello = await HelloAsync(cancellationToken);
            return await SyncCoreAsync(root, hello, full, cancellationToken);
        }
        catch (AgentException ex) when (ex is not AgentApiException { ExitCode: AgentExitCodes.Forbidden })
        {
            // Unreachable or busy is no error: the changes wait here until the server answers.
            var waiting = ex is AgentApiException { IsTransient: true };
            var current = state.FindRoot(rootId) ?? root;
            if (current.State is not (AgentRootStates.TakenOver or AgentRootStates.Missing))
                state.SaveRoot(current with { State = waiting ? AgentRootStates.Waiting : AgentRootStates.Error, LastError = Truncate(ex.Message, 500) });
            if (waiting) workspace.Log.Warn($"Sync of {root.LocalPath} waits for the server: {ex.Message}");
            else workspace.Log.Error($"Sync of {root.LocalPath} failed: {ex.Message}");
            throw;
        }
    }

    /// <summary>
    /// While the server cannot be reached: scans a folder with the rules of the last handshake and records what changed, so the queue of
    /// changes (paths and hashes, never content) is known locally and <c>status</c> counts it. Nothing is sent; the next sync asks the server
    /// for its current rules first and scans again with them, reusing the hashes of unchanged files. Null when there is nothing to scan.
    /// </summary>
    public AgentScanResult? ScanQueued(Guid rootId, CancellationToken cancellationToken = default)
    {
        var state = workspace.State;
        var root = state.FindRoot(rootId);
        if (root is null || root.Paused || root.State is AgentRootStates.TakenOver or AgentRootStates.Missing || !Directory.Exists(root.LocalPath)) return null;
        var hello = Hello ?? (state.GetMeta(AgentMeta.LastHello) is { } stored
            ? JsonSerializer.Deserialize(stored, ClientAgentJsonContext.Default.AgentHelloResponse)
            : null);
        if (hello is null) return null;
        var scan = scanner.Scan(root, hello.Rules, hello.Limits, workspace.Settings.Settings.ExtraExcludePatterns, state, full: false, cancellationToken);
        state.MarkWaiting(rootId);
        return scan;
    }

    private bool? offline;

    /// <summary>Records since when the server has not answered (kept until the next answer), for <c>status</c> in any process.</summary>
    private void MarkOffline()
    {
        if (offline == true) return;
        offline = true;
        if (workspace.State.GetMeta(AgentMeta.OfflineSince) is null)
            workspace.State.SetMeta(AgentMeta.OfflineSince, DateTimeOffset.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }

    private void MarkOnline()
    {
        if (offline == false) return;
        offline = false;
        workspace.State.SetMeta(AgentMeta.OfflineSince, null);
    }

    private async Task<RootSyncResult> SyncCoreAsync(AgentRoot root, AgentHelloResponse hello, bool full, CancellationToken cancellationToken)
    {
        var state = workspace.State;
        if (!Directory.Exists(root.LocalPath))
        {
            state.SaveRoot(root with { State = AgentRootStates.Missing, LastError = "The folder does not exist." });
            throw new AgentException($"The folder {root.LocalPath} does not exist (anymore). The server copy is kept; 'contextindex-agent remove' forgets the folder.");
        }
        var source = hello.Sources.FirstOrDefault(s => s.SourceId == root.SourceId)
                     ?? throw new AgentException($"The server no longer has the synced folder of {root.LocalPath} (removed in the dashboard?). " +
                                                 "Remove it here and add it again.");
        if (source.ActiveDeviceId is { } active && active != hello.DeviceId)
        {
            state.SaveRoot(root with { State = AgentRootStates.TakenOver, LastError = "Another device of the account took this folder over." });
            throw new AgentException($"Another device of your account took {root.LocalPath} over; this computer no longer syncs it.");
        }
        switch (source.State)
        {
            case ClientSourceStates.Paused:
                return new RootSyncResult { Root = root, Mode = "skipped", Generation = source.Generation, Message = "Paused on the server." };
            case ClientSourceStates.Suspended:
                throw new AgentException("An administrator suspended the synced folders of your account.");
            case ClientSourceStates.ResyncRequired:
                full = true;
                break;
        }
        if (source.Kind is { } kind && kind != root.Kind) root = root with { Kind = kind };
        if (source.Generation != root.Generation || root.NeedsFull) full = true;
        if (root.OpenSession is { } stale)
        {
            await AbortQuietlyAsync(stale, cancellationToken);
            root = root with { OpenSession = null };
            state.SaveRoot(root);
        }

        var baseGeneration = source.Generation;
        // Git-aware sync: a working copy of a repository with a remote names its base commits (ids only), so the server can take the files
        // it has unchanged from its copy of the company repository.
        IReadOnlyList<string> gitBases = GitRemote.Read(root.LocalPath) is null ? [] : GitBase.Read(root.LocalPath);
        for (var attempt = 1; ; attempt++)
        {
            var scan = scanner.Scan(root, hello.Rules, hello.Limits, workspace.Settings.Settings.ExtraExcludePatterns, state, full, cancellationToken);
            var known = state.LoadFiles(root.RootId);
            var server = known.Values.Where(f => f.SyncedHash is not null).ToDictionary(f => f.Path, f => f.SyncedHash!, StringComparer.Ordinal);
            var wanted = new Dictionary<string, ClientManifestEntry>(StringComparer.Ordinal);
            foreach (var file in scan.Files) wanted[file.Path] = new ClientManifestEntry(file.Path, file.Hash, file.Size, file.Modified.ToUnixTimeMilliseconds());
            // A file that is only locked or changing right now keeps its server copy instead of being deleted.
            foreach (var file in known.Values.Where(f => f.Present && f.SyncedHash is not null && f.SkipReason is not null && TransientSkips.Contains(f.SkipReason)))
                wanted[file.Path] = new ClientManifestEntry(file.Path, file.SyncedHash!, file.Size, new DateTimeOffset(file.ModifiedTicks, TimeSpan.Zero).ToUnixTimeMilliseconds());
            var changes = ManifestDiff.Compute(server, wanted);
            if (!full && changes.Count == 0)
            {
                root = root with { State = AgentRootStates.Synced, LastSyncAt = DateTimeOffset.UtcNow, LastError = null };
                state.SaveRoot(root);
                return new RootSyncResult
                {
                    Root = root, Mode = "none", Generation = root.Generation, Files = wanted.Count, Skipped = scan.Skipped.Count, Hashed = scan.Hashed, Warnings = scan.Warnings,
                };
            }

            var mode = full ? ClientSyncMode.Full : ClientSyncMode.Delta;
            var session = await RetryAsync(() => api.OpenSessionAsync(root.SourceId, new OpenClientSyncSessionRequest(baseGeneration, mode), cancellationToken), cancellationToken);
            root = root with { OpenSession = session.SessionId, State = AgentRootStates.Pending };
            state.SaveRoot(root);
            try
            {
                var answer = full
                    ? await RetryAsync(() => api.PutManifestAsync(session.SessionId, wanted.Values.OrderBy(e => e.Path, StringComparer.Ordinal), cancellationToken, gitBases),
                        cancellationToken)
                    : await RetryAsync(() => api.PutChangesAsync(session.SessionId, changes, cancellationToken, gitBases), cancellationToken);
                var missing = new List<string>(answer.Missing);
                var rejected = new List<ClientRejectedEntry>(answer.Rejected);
                for (var page = answer.NextPage; page is not null;)
                {
                    var next = await RetryAsync(() => api.GetMissingAsync(session.SessionId, page, cancellationToken), cancellationToken);
                    missing.AddRange(next.Missing);
                    rejected.AddRange(next.Rejected);
                    page = next.NextPage;
                }
                var rejectedPaths = rejected.Select(r => r.Path).ToHashSet(StringComparer.Ordinal);
                foreach (var entry in rejected) state.MarkRejected(root.RootId, entry.Path, entry.Reason);

                var files = scan.Files.Where(f => !rejectedPaths.Contains(f.Path)).GroupBy(f => f.Hash, StringComparer.Ordinal)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
                var (blobs, bytes) = await UploadAsync(root, missing, files, hello.Limits, cancellationToken);
                ClientCommitResult commit;
                try
                {
                    commit = await RetryAsync(() => api.CommitAsync(session.SessionId, cancellationToken), cancellationToken);
                }
                catch (AgentApiException ex) when (ex.Code == ClientAgentErrorCodes.MissingBlobs && ex.Missing.Count > 0)
                {
                    var (moreBlobs, moreBytes) = await UploadAsync(root, ex.Missing, files, hello.Limits, cancellationToken);
                    blobs += moreBlobs;
                    bytes += moreBytes;
                    commit = await RetryAsync(() => api.CommitAsync(session.SessionId, cancellationToken), cancellationToken);
                }

                var committed = full
                    ? wanted.Where(e => !rejectedPaths.Contains(e.Key)).ToDictionary(e => e.Key, e => e.Value.Hash, StringComparer.Ordinal)
                    : ManifestDiff.Apply(server, changes, rejectedPaths);
                state.RecordCommitted(root.RootId, committed);
                root = root with
                {
                    Generation = commit.Generation, OpenSession = null, NeedsFull = false, State = AgentRootStates.Synced,
                    LastSyncAt = DateTimeOffset.UtcNow, LastError = null,
                };
                state.SaveRoot(root);
                // The cached handshake must know the new generation, or the next sync would take it for a foreign change.
                if (Hello is { } cached)
                    Hello = cached with
                    {
                        Sources = [.. cached.Sources.Select(s => s.SourceId == root.SourceId ? s with { Generation = commit.Generation, State = ClientSourceStates.Active } : s)],
                    };
                workspace.Log.Info($"Synced {root.LocalPath}: generation {commit.Generation}, +{commit.Added} ~{commit.Changed} -{commit.Deleted} " +
                                   $"renamed {commit.Renamed}, {blobs} blobs ({bytes} bytes) uploaded, {answer.Seeded} taken from the company repository, " +
                                   $"{scan.Skipped.Count} skipped, {rejected.Count} rejected.");
                return new RootSyncResult
                {
                    Root = root, Mode = full ? "full" : "delta", Generation = commit.Generation, Files = committed.Count, Added = commit.Added, Changed = commit.Changed,
                    Deleted = commit.Deleted, Renamed = commit.Renamed, UploadedBlobs = blobs, UploadedBytes = bytes, Seeded = answer.Seeded, Skipped = scan.Skipped.Count,
                    Rejected = rejected.Count,
                    Hashed = scan.Hashed, Warnings = scan.Warnings,
                };
            }
            catch (Exception ex) when (attempt < MaxSessionAttempts && (ex is ContentChangedException
                                                                        || ex is AgentApiException { Code: ClientAgentErrorCodes.GenerationConflict }
                                                                        || ex is AgentApiException { Code: ClientAgentErrorCodes.MissingBlobs }))
            {
                // A file changed while it was uploaded, another commit came first, or blobs vanished: start over with a fresh scan; after a
                // conflict with the server's current generation and a full manifest.
                await AbortQuietlyAsync(session.SessionId, cancellationToken);
                if (ex is AgentApiException { Code: ClientAgentErrorCodes.GenerationConflict })
                {
                    var refreshed = await HelloAsync(cancellationToken);
                    hello = refreshed;
                    baseGeneration = refreshed.Sources.FirstOrDefault(s => s.SourceId == root.SourceId)?.Generation ?? baseGeneration;
                    full = true;
                }
                root = root with { OpenSession = null };
                state.SaveRoot(root);
                workspace.Log.Warn($"Sync of {root.LocalPath} restarts: {ex.Message}");
            }
            catch (AgentApiException ex) when (ex.Code == ClientAgentErrorCodes.SourceTakenOver)
            {
                root = root with { OpenSession = null, State = AgentRootStates.TakenOver, LastError = "Another device of the account took this folder over." };
                state.SaveRoot(root);
                throw new AgentException($"Another device of your account took {root.LocalPath} over; this computer no longer syncs it.", AgentExitCodes.Failed, ex);
            }
            catch
            {
                await AbortQuietlyAsync(session.SessionId, CancellationToken.None);
                root = root with { OpenSession = null };
                state.SaveRoot(root);
                throw;
            }
        }
    }

    /// <summary>Uploads the missing blobs: small files in packs, large files in resumable parts. Returns the count and bytes sent.</summary>
    private async Task<(int Blobs, long Bytes)> UploadAsync(AgentRoot root, IEnumerable<string> missing, IReadOnlyDictionary<string, ScannedFile> files,
        ClientSyncLimits limits, CancellationToken cancellationToken)
    {
        var blobs = 0;
        long bytes = 0;
        var largeThreshold = limits.LargeFileThreshold > 0 ? limits.LargeFileThreshold : ClientAgentProtocol.Defaults.LargeFileThreshold;
        var maxPack = limits.MaxPackBytes > 0 ? limits.MaxPackBytes : ClientAgentProtocol.Defaults.MaxPackBytes;
        using var pack = new MemoryStream();
        var header = new byte[PackFrame.HeaderBytes];
        var inPack = 0;
        foreach (var hash in missing.Distinct(StringComparer.Ordinal))
        {
            if (!files.TryGetValue(hash, out var file))
                throw new AgentException("The server asked for content that this folder does not have; run 'contextindex-agent sync --full'.");
            var path = Path.Combine(root.LocalPath, file.DiskPath);
            if (file.Size >= largeThreshold)
            {
                bytes += await UploadLargeAsync(path, file, cancellationToken);
                blobs++;
                continue;
            }
            var content = ReadVerified(path, file);
            if (pack.Length > 0 && pack.Length + PackFrame.HeaderBytes + content.Length > maxPack)
            {
                bytes += await FlushPackAsync(pack, inPack, cancellationToken);
                inPack = 0;
            }
            Convert.FromHexString(file.Hash).CopyTo(header, 0);
            BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(PackFrame.HashBytes), (ulong)content.Length);
            pack.Write(header);
            pack.Write(content);
            inPack++;
            blobs++;
        }
        if (pack.Length > 0) bytes += await FlushPackAsync(pack, inPack, cancellationToken);
        return (blobs, bytes);
    }

    private async Task<long> FlushPackAsync(MemoryStream pack, int frames, CancellationToken cancellationToken)
    {
        var body = pack.ToArray();
        pack.SetLength(0);
        var result = await RetryAsync(() => api.UploadPackAsync(body, cancellationToken), cancellationToken);
        if (result.Invalid.Count > 0)
            throw new ContentChangedException($"The server could not verify {result.Invalid.Count} of {frames} files of a pack.");
        return body.Length;
    }

    /// <summary>Uploads a large file in parts; a stored upload id resumes it (only the parts the server lacks are sent).</summary>
    private async Task<long> UploadLargeAsync(string path, ScannedFile file, CancellationToken cancellationToken)
    {
        var state = workspace.State;
        ClientUploadInfo? upload = null;
        if (state.FindUpload(file.Hash) is { } known)
        {
            try
            {
                upload = await RetryAsync(() => api.GetUploadAsync(known, cancellationToken), cancellationToken);
            }
            catch (AgentApiException ex) when (ex.Status is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                state.RemoveUpload(file.Hash);
            }
        }
        upload ??= await RetryAsync(() => api.StartUploadAsync(new StartClientUploadRequest(file.Hash, file.Size), cancellationToken), cancellationToken);
        state.SaveUpload(file.Hash, upload.UploadId);
        var partBytes = upload.PartBytes > 0 ? upload.PartBytes : ClientAgentProtocol.Defaults.PartBytes;
        var received = upload.ReceivedParts.ToHashSet();
        long sent = 0;
        using (var stream = OpenShared(path))
        using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            var buffer = new byte[partBytes];
            for (var part = 0; ; part++)
            {
                var read = stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
                if (read == 0) break;
                sha.AppendData(buffer, 0, read);
                if (!received.Contains(part))
                {
                    var chunk = buffer.AsMemory(0, read).ToArray();
                    var number = part;
                    await RetryAsync(async () =>
                    {
                        await api.PutPartAsync(upload.UploadId, number, chunk, cancellationToken);
                        return true;
                    }, cancellationToken);
                    sent += read;
                }
                if (read < buffer.Length) break;
            }
            if (Convert.ToHexStringLower(sha.GetHashAndReset()) != file.Hash)
            {
                state.RemoveUpload(file.Hash);
                throw new ContentChangedException($"{file.Path} changed while it was uploaded.");
            }
        }
        await RetryAsync(async () =>
        {
            await api.CompleteUploadAsync(upload.UploadId, cancellationToken);
            return true;
        }, cancellationToken);
        state.RemoveUpload(file.Hash);
        return sent;
    }

    private static byte[] ReadVerified(string path, ScannedFile file)
    {
        byte[] content;
        try
        {
            using var stream = OpenShared(path);
            content = new byte[stream.Length];
            stream.ReadExactly(content);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ContentChangedException($"{file.Path} cannot be read anymore ({ex.Message}).");
        }
        if (Convert.ToHexStringLower(SHA256.HashData(content)) != file.Hash) throw new ContentChangedException($"{file.Path} changed while it was uploaded.");
        return content;
    }

    private static FileStream OpenShared(string path) =>
        new(path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.ReadWrite | FileShare.Delete, Options = FileOptions.SequentialScan });

    private async Task AbortQuietlyAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        try
        {
            await api.AbortSessionAsync(sessionId, cancellationToken);
        }
        catch (AgentApiException ex) when (ex.ExitCode != AgentExitCodes.Forbidden)
        {
            // Already expired, committed or unknown: nothing to clean up.
        }
    }

    /// <summary>Runs a request and retries transient failures with backoff (Retry-After honoured).</summary>
    internal async Task<T> RetryAsync<T>(Func<Task<T>> request, CancellationToken cancellationToken)
    {
        var backoff = BackoffFactory();
        for (var attempt = 1; ; attempt++)
        {
            T result;
            try
            {
                result = await request();
            }
            catch (AgentApiException ex) when (ex.IsTransient && attempt < MaxRequestAttempts)
            {
                var wait = backoff.Next(ex.RetryAfter);
                workspace.Log.Warn($"{ex.Message} Retrying in {Math.Ceiling(wait.TotalSeconds)} s.");
                await Delay(wait, cancellationToken);
                continue;
            }
            catch (AgentApiException ex) when (ex.IsTransient)
            {
                MarkOffline();
                throw;
            }
            MarkOnline();
            return result;
        }
    }

    private static string Truncate(string text, int length) => text.Length <= length ? text : text[..length];
}

/// <summary>A file changed between the scan and its upload; the session starts over.</summary>
public sealed class ContentChangedException(string message) : AgentException(message);
