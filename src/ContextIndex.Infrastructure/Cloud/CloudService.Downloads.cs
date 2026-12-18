// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Signing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// Runs the downloads of the ContextIndex Cloud in the background (one task per download, each in its own service scope) and keeps their
/// progress in memory. The state that survives a restart (session, parts, which parts are verified) is in <c>ci_settings</c>
/// (<see cref="CloudStateStore.DownloadsKey"/>); an interrupted download is resumed by the next maintenance pass with HTTP Range.
/// </summary>
public sealed class CloudDownloadManager(IServiceScopeFactory scopes, ILogger<CloudDownloadManager> logger)
{
    /// <summary>Named HTTP client of the part downloads (presigned storage links; no redirects, the manager sets its own time limits).</summary>
    public const string HttpClientName = "contextindex-cloud-downloads";

    private readonly ConcurrentDictionary<string, (Task Task, CancellationTokenSource Stop)> running = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, long> progress = new(StringComparer.Ordinal);

    /// <summary>True while the download runs in this process.</summary>
    public bool IsRunning(string id) => running.TryGetValue(id, out var r) && !r.Task.IsCompleted;

    /// <summary>The downloads that run in this process now.</summary>
    public IReadOnlySet<string> RunningIds() => running.Where(r => !r.Value.Task.IsCompleted).Select(r => r.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>Bytes of the part in progress while the worker reports them (verified parts are counted from the stored state).</summary>
    public long? InProgressBytes(string id) => progress.TryGetValue(id, out var bytes) ? bytes : null;

    internal void Report(string id, long bytes) => progress[id] = bytes;

    /// <summary>Starts (or resumes) the download unless it already runs.</summary>
    public Task Run(string id)
    {
        lock (running)
        {
            if (running.TryGetValue(id, out var current) && !current.Task.IsCompleted) return current.Task;
            var stop = new CancellationTokenSource();
            var task = Task.Run(async () =>
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    await scope.ServiceProvider.GetRequiredService<CloudService>().RunDownloadAsync(id, stop.Token);
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested)
                {
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "The ContextIndex Cloud download {Id} stopped", id);
                }
                finally
                {
                    progress.TryRemove(id, out _);
                }
            });
            running[id] = (task, stop);
            return task;
        }
    }

    /// <summary>Stops the download in this process (its state and files are handled by the caller) and waits briefly for it.</summary>
    public async Task StopAsync(string id)
    {
        if (!running.TryRemove(id, out var r)) return;
        await r.Stop.CancelAsync();
        try { await r.Task.WaitAsync(TimeSpan.FromSeconds(10)); }
        catch (Exception ex) when (ex is TimeoutException or OperationCanceledException) { }
    }
}

/// <summary>
/// The download manager (contract §11): the downloads of the linked account (plugin packages of exactly this version, index bundles, models and
/// other files), sessions with an <c>Idempotency-Key</c> and <c>ContextIndex-Version</c> (charged once against the subscription's quota of the
/// billing cycle, then against download credit), parts downloaded directly from storage with HTTP Range (resume after an interruption or a
/// restart) and verified with their SHA-256, expired links renewed (never charged again), the quota and the download-credit packs.
/// Audited: <c>cloud.download.started</c>, <c>cloud.download.completed</c> (system), <c>cloud.download.cancelled</c>; installing a
/// downloaded plugin package is the package installer's (<c>plugin.package.installed</c>).
/// </summary>
public sealed partial class CloudService
{
    /// <summary>Attempts per part (a broken connection resumes with HTTP Range; a checksum mismatch downloads the part again).</summary>
    public const int PartAttempts = 3;

    private static readonly string[] ArtifactKinds = ["plugin-package", "index-bundle", "model", "other"];

    private string DownloadsDirectory => Path.Combine(services.GetRequiredService<IDataPaths>().DataDirectory, "downloads", "cloud");

    /// <summary>Prefix of the download ids this server makes (<see cref="StartDownloadAsync"/>), followed by <see cref="DownloadIdDigits"/> lowercase hex digits.</summary>
    private const string DownloadIdPrefix = "dl_";

    private const int DownloadIdDigits = 24;

    private const string HexAlphabet = "0123456789abcdef";

    /// <summary>Characters of the file names this server gives an assembled download (<see cref="Safe"/> of the artifact id).</summary>
    private const string DownloadFileNameAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    private static readonly string[] DownloadFileExtensions = [PluginPackageArchive.FileExtension, ".bin"];

    /// <summary>
    /// The folder of the download <paramref name="id"/> directly in <paramref name="root"/>, or null when <paramref name="id"/> is no id
    /// this server made (<c>dl_</c> and 24 lowercase hex digits) or the folder is a symbolic link, junction or other reparse point. The
    /// id in the returned path is rebuilt from <see cref="HexAlphabet"/>, so the text of a request never reaches the file system.
    /// </summary>
    internal static string? DownloadFolderOf(string root, string? id)
    {
        if (id is not { Length: 27 } || !id.StartsWith(DownloadIdPrefix, StringComparison.Ordinal)) return null;
        var safe = new char[DownloadIdDigits];
        for (var i = 0; i < DownloadIdDigits; i++)
        {
            var index = HexAlphabet.IndexOf(id[DownloadIdPrefix.Length + i], StringComparison.Ordinal);
            if (index < 0) return null;
            safe[i] = HexAlphabet[index];
        }
        var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var folder = Path.Join(directory, DownloadIdPrefix + new string(safe));
        if (!string.Equals(Path.GetDirectoryName(folder), directory, StringComparison.Ordinal)) return null;
        return IsLink(folder) ? null : folder;
    }

    /// <summary>
    /// The assembled file <paramref name="fileName"/> directly in the download folder <paramref name="folder"/>, or null when the name is
    /// not one this server gives (letters, digits, <c>-</c>, <c>_</c>, at most 40 of them, then <c>.cipkg</c> or <c>.bin</c>) or the file
    /// is a link. The name in the returned path is rebuilt from <see cref="DownloadFileNameAlphabet"/>.
    /// </summary>
    internal static string? DownloadFileOf(string folder, string? fileName)
    {
        if (fileName is null || DownloadFileExtensions.FirstOrDefault(e => fileName.EndsWith(e, StringComparison.Ordinal)) is not { } extension) return null;
        var stem = fileName.Length - extension.Length;
        if (stem is < 1 or > 40) return null;
        var safe = new char[stem];
        for (var i = 0; i < stem; i++)
        {
            var index = DownloadFileNameAlphabet.IndexOf(fileName[i], StringComparison.Ordinal);
            if (index < 0) return null;
            safe[i] = DownloadFileNameAlphabet[index];
        }
        var file = Path.Join(folder, new string(safe) + (extension == PluginPackageArchive.FileExtension ? PluginPackageArchive.FileExtension : ".bin"));
        return IsLink(file) ? null : file;
    }

    /// <summary>True when <paramref name="path"/> exists and is a symbolic link, junction or other reparse point (it could lead elsewhere).</summary>
    private static bool IsLink(string path)
    {
        FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
        return info.Exists && (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0);
    }

    /// <summary>The folder of a download this server made (<see cref="DownloadFolderOf"/>); refused as unknown otherwise.</summary>
    private string DownloadFolder(string id) =>
        DownloadFolderOf(DownloadsDirectory, id) ?? throw ValidationException.For("download", ServiceMessages.CloudDownloadUnknown);

    private CloudDownloadManager Downloads => services.GetRequiredService<CloudDownloadManager>();

    /// <summary>The downloads of a plugin for exactly this ContextIndex version (<c>GET /api/v1/artifacts</c>).</summary>
    public async Task<IReadOnlyList<CloudArtifact>> ListArtifactsAsync(AccessScope scope, string pluginId, string? kind, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        if (kind is not null && !ArtifactKinds.Contains(kind, StringComparer.Ordinal)) throw ValidationException.For("kind", ServiceMessages.CloudDownloadKindInvalid);
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var token = store.Unprotect(state.ProtectedToken);
        var query = $"api/v1/artifacts?pluginId={Uri.EscapeDataString(pluginId)}&hostVersion={Uri.EscapeDataString(CloudClient.HostVersion)}" +
                    (kind is null ? "" : "&kind=" + Uri.EscapeDataString(kind));
        var result = await client.GetAsync<CloudArtifactsWire>(query, token, cancellationToken, versioned: true);
        await RecordContactAsync(result, cancellationToken);
        if (!result.Succeeded) throw Failure(result, "pluginId");
        Count("commerce.download.artifacts-listed");
        var current = await store.ReadConnectionAsync(db, cancellationToken);
        var accountView = token is not null && current.ProtectedToken == state.ProtectedToken
            && current.StatusSource == client.BaseUri.AbsoluteUri && current.Status?.Deployment == "staging";
        var accountCatalog = accountView ? await VisibleCatalogAsync(cancellationToken) : null;
        var allowTest = accountCatalog?.AccountScoped == true &&
            (await store.ReadConnectionAsync(db, cancellationToken)).ProtectedToken == state.ProtectedToken;
        var testParent = allowTest && accountCatalog!.Plugins.Any(p => p.Id == pluginId && (p.Test || p.State == "test"));
        return (result.Value!.Artifacts ?? []).Where(a => allowTest || a.Status != "test").Where(a => a.Id is { Length: > 0 and <= 100 }).Take(50)
            .Select(a => new CloudArtifact(a.Id, pluginId, ArtifactKinds.Contains(a.Kind ?? "", StringComparer.Ordinal) ? a.Kind! : "other", Clip(a.Version, 64), Math.Max(0, a.TotalBytes),
                Clip(a.Os, 40), Clip(a.Arch, 40), Clip(a.ReleaseNotes, 2000), a.PublishedAt, testParent || a.Status == "test")).ToList();
    }

    /// <summary>The download quota of each subscription and the account's download credit, with the credit packs (<c>GET /api/v1/downloads/quota</c>).</summary>
    public async Task<CloudQuotaInfo> GetQuotaAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var result = await client.GetAsync<CloudQuotasWire>("api/v1/downloads/quota", Token(state, "downloads"), cancellationToken);
        await RecordContactAsync(result, cancellationToken);
        if (!result.Succeeded) throw Failure(result, "download");
        Count("commerce.download.quota-viewed");
        return new CloudQuotaInfo(
            (result.Value!.Quotas ?? []).Take(100).Select(q => new CloudQuota(Clip(q.SubscriptionId, 100), q.CycleStart, q.CycleEnd, q.QuotaBytes, q.UsedBytes, q.CreditBytes, q.CreditUsedBytes)).ToList(),
            TopUps(result.Value.TopUps, state.Status?.PricesExcludeTax == true));
    }

    /// <summary>The credit packs; a pack without <c>taxExclusive</c> (a cloud before 2026-11-28) follows the status's <c>pricesExcludeTax</c>.</summary>
    private static List<CloudTopUp> TopUps(IEnumerable<CloudTopUpWire>? packs, bool pricesExcludeTax) =>
        (packs ?? []).Take(20).Select(t => new CloudTopUp(Clip(t.PlanId, 100), Clip(t.Name, 200), t.Bytes,
            t.Amounts is { Count: > 0 } amounts ? amounts : new Dictionary<string, long> { [(t.Currency ?? "chf").ToLowerInvariant()] = t.Amount }, HttpsOrNull(t.BuyUrl),
            t.TaxExclusive ?? pricesExcludeTax)).ToList();

    /// <summary>The downloads of this server (newest first) with their progress.</summary>
    public async Task<IReadOnlyList<CloudDownloadInfo>> ListDownloadsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        // Taken before the state is read: a download that ends in between was read as running, which it was, not as interrupted.
        var running = Downloads.RunningIds();
        var state = await store.ReadDownloadsAsync(db, cancellationToken);
        var visible = new List<CloudDownloadInfo>();
        foreach (var download in state.Downloads.Values.OrderByDescending(d => d.StartedAt))
            if (await CanAccessDownloadAsync(download, cancellationToken)) visible.Add(DownloadInfo(download, running.Contains(download.Id)));
        return visible;
    }

    /// <param name="runningAtRead">The download ran when <paramref name="d"/> was read (a running download is interrupted only when it did not).</param>
    private CloudDownloadInfo DownloadInfo(CloudDownloadState d, bool runningAtRead)
    {
        var done = d.Parts.Where(p => p.Done).Sum(p => p.Size);
        var active = runningAtRead || Downloads.IsRunning(d.Id);
        var status = d.Status == "running" && !active ? "interrupted" : d.Status;
        // The worker's count while it reports one, else the bytes on disk (a worker that has just ended no longer reports; its part file holds them).
        var partial = d.Status is "completed" or "cancelled" ? 0 : Downloads.InProgressBytes(d.Id) ?? PartialBytes(d);
        return new CloudDownloadInfo(d.Id, d.ArtifactId, d.PluginId, d.Kind, d.Version, status, d.TotalBytes,
            d.Status == "completed" ? d.TotalBytes : Math.Min(d.TotalBytes, done + partial), d.Parts.Count, d.Parts.Count(p => p.Done), d.LinksRenewed,
            d.ChargedCycleBytes, d.ChargedCreditBytes, d.StartedAt, d.StartedBy, d.CompletedAt, d.Error, d.FileName, d.Installed);
    }

    /// <summary>Bytes of the unfinished parts already on disk (an interrupted download resumes from there).</summary>
    private long PartialBytes(CloudDownloadState d)
    {
        long total = 0;
        if (DownloadFolderOf(DownloadsDirectory, d.Id) is not { } folder) return 0;
        foreach (var part in d.Parts.Where(p => !p.Done))
        {
            var file = new FileInfo(Path.Join(folder, $"part-{part.Index:D5}"));
            if (file.Exists) total += Math.Min(file.Length, part.Size);
        }
        return total;
    }

    /// <summary>
    /// Starts a download: creates the session (charged once: the quota of the billing cycle, then download credit; a retry with the same
    /// key is the same session) and downloads its parts in the background. Refusals: quota used up (with the credit packs), not entitled,
    /// another ContextIndex version. Audited (<c>cloud.download.started</c>).
    /// </summary>
    public async Task<CloudDownloadInfo> StartDownloadAsync(AccessScope scope, CloudDownloadRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var artifactId = string.IsNullOrWhiteSpace(request.ArtifactId) ? null : request.ArtifactId.Trim();
        if (artifactId is null || artifactId.Length > 100) throw ValidationException.For("artifactId", ServiceMessages.CloudDownloadUnknown);
        var pluginId = string.IsNullOrWhiteSpace(request.PluginId) ? null : Clip(request.PluginId, 100);
        var (download, refusal) = await OpenDownloadAsync(scope, artifactId, pluginId, cancellationToken);
        if (refusal is not null) throw DownloadFailure(refusal);
        // Just started: running (a small download may already have completed, which the next list shows).
        return DownloadInfo(download!, runningAtRead: true);
    }

    /// <summary>
    /// Opens a download of <paramref name="artifactId"/> (or returns the one that already runs) and starts its parts in the background; the
    /// cloud's refusal is returned (already counted and audited), not thrown, so that callers can word it themselves (the catalog install).
    /// </summary>
    internal async Task<(CloudDownloadState? Download, CloudResult<CloudDownloadSessionWire>? Refusal)> OpenDownloadAsync(AccessScope scope, string artifactId, string? pluginId,
        CancellationToken cancellationToken)
    {
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var token = Token(state, "downloads");
        var existing = (await store.ReadDownloadsAsync(db, cancellationToken)).Downloads.Values
            .FirstOrDefault(d => d.ArtifactId == artifactId && d.Status == "running");
        if (existing is not null && await CanAccessDownloadAsync(existing, cancellationToken))
        {
            _ = Downloads.Run(existing.Id);
            return (existing, null);
        }
        var id = "dl_" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(12));
        var result = await client.PostAsync<CloudDownloadSessionWire>("api/v1/downloads/sessions", new { artifactId }, token, cancellationToken, idempotencyKey: id, versioned: true);
        await RecordContactAsync(result, cancellationToken);
        if (!result.Succeeded || result.Value is not { SessionId.Length: > 0, Parts.Count: > 0 } session)
        {
            var code = result.Problem?.Code;
            Count(code == CloudErrors.QuotaExceeded ? "commerce.download.quota-exceeded" : "commerce.download.refused");
            await AuditAsync(scope, "cloud.download.started", artifactId, false, $"download of {artifactId}" + (pluginId is null ? "" : $" ({pluginId})") + $": no session; {result.Code}" +
                                                                                 Detail(result), cancellationToken);
            return (null, result);
        }
        var parts = session.Parts.OrderBy(p => p.Index).Take(10_000).Select(p => new CloudDownloadPartState
        {
            Index = p.Index, Size = Math.Max(0, p.Size), Sha256 = (p.Sha256 ?? "").ToLowerInvariant(),
            ProtectedUrl = HttpsOrNullLong(p.Url) is { } url ? store.Protect(url) : null, UrlExpiresAt = p.ExpiresAt,
        }).ToList();
        var artifact = await DownloadArtifactAsync(pluginId, artifactId, cancellationToken);
        var kind = artifact?.Kind ?? "other";
        var download = new CloudDownloadState
        {
            IsTest = artifact?.IsTest == true,
            LinkFingerprint = state.Status?.Deployment == "staging" && (artifact is null || artifact.IsTest)
                ? LinkFingerprint(state.ProtectedToken) : null,
            Id = id, ArtifactId = artifactId, PluginId = artifact?.PluginId ?? pluginId, Kind = kind, Version = artifact?.Version, SessionId = Clip(session.SessionId, 100)!, SessionExpiresAt = session.ExpiresAt,
            TotalBytes = parts.Sum(p => p.Size), ChargedCycleBytes = session.Charged?.CycleBytes ?? 0, ChargedCreditBytes = session.Charged?.CreditBytes ?? 0, Parts = parts,
            StartedAt = Now, StartedBy = scope.DisplayName,
        };
        await store.UpdateDownloadAsync(db, id, _ => download, cancellationToken);
        Count("commerce.download.started");
        Count("commerce.download.started." + kind);
        await AuditAsync(scope, "cloud.download.started", artifactId, true,
            $"no download → session {download.SessionId} for {artifactId} ({kind}{(pluginId is null ? "" : ", " + pluginId)}): {parts.Count} part(s), {download.TotalBytes} bytes; charged " +
            $"{download.ChargedCycleBytes} bytes of the quota and {download.ChargedCreditBytes} bytes of download credit; ContextIndex {CloudClient.HostVersion}", cancellationToken);
        _ = Downloads.Run(id);
        return (download, null);
    }

    /// <summary>
    /// Waits until the download has ended in this process (the catalog install and the host-version update install right after it) and returns
    /// its final state with the assembled file (null unless it completed).
    /// </summary>
    internal async Task<(CloudDownloadState Download, string? File)> CompleteDownloadAsync(string id, CancellationToken cancellationToken)
    {
        await Downloads.Run(id).WaitAsync(cancellationToken);
        var download = (await store.ReadDownloadsAsync(db, cancellationToken)).Downloads.GetValueOrDefault(id)
                       ?? throw ValidationException.For("download", ServiceMessages.Format(ServiceMessages.CloudDownloadNotFound, Clip(id, 100) ?? ""));
        var file = download is { Status: "completed", FileName: { } name } && DownloadFolderOf(DownloadsDirectory, id) is { } folder ? DownloadFileOf(folder, name) : null;
        return (download, file is not null && File.Exists(file) ? file : null);
    }

    /// <summary>Marks a downloaded plugin package as installed (the downloads list shows it).</summary>
    internal async Task MarkInstalledAsync(string id, CancellationToken cancellationToken) =>
        await store.UpdateDownloadAsync(db, id, d => d is null ? null : d with { Installed = true }, cancellationToken);

    internal static string? LinkFingerprint(string? protectedToken) => protectedToken is null ? null :
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(protectedToken)));

    private async Task<bool> CanAccessDownloadAsync(CloudDownloadState download, CancellationToken ct)
    {
        if (download.LinkFingerprint is null) return !download.IsTest;
        var connection = await store.ReadConnectionAsync(db, ct);
        if (download.LinkFingerprint != LinkFingerprint(connection.ProtectedToken)) return false;
        if (!download.IsTest) return true;
        var artifact = await DownloadArtifactAsync(download.PluginId, download.ArtifactId, ct);
        return artifact is not null;
    }

    private async Task<CloudArtifact?> DownloadArtifactAsync(string? pluginId, string artifactId, CancellationToken cancellationToken)
    {
        var catalog = await VisibleCatalogAsync(cancellationToken);
        var owner = catalog.Plugins.FirstOrDefault(p => p.Package?.ArtifactId == artifactId);
        if (owner is { Id: { } id, Package: { } package })
            return new CloudArtifact(artifactId, id, "plugin-package", package.Version, package.SizeBytes, null, null, null, null, owner.IsTest);
        if (pluginId is null) return null;
        try
        {
            var list = await ListArtifactsAsync(SystemScope, pluginId, null, cancellationToken);
            return list.FirstOrDefault(a => a.Id == artifactId);
        }
        catch (ValidationException) { return null; }
    }

    private Exception DownloadFailure<T>(CloudResult<T> result)
    {
        var problem = result.Problem;
        return problem?.Code switch
        {
            CloudErrors.QuotaExceeded => ValidationException.For("download", ServiceMessages.Format(ServiceMessages.CloudDownloadQuotaExceeded, problem.Number("neededBytes") ?? 0,
                Math.Max(0, (problem.Number("quotaBytes") ?? 0) - (problem.Number("usedBytes") ?? 0)) + (problem.Number("creditBytes") ?? 0),
                problem.Text("cycleEnd") is { } end && DateTimeOffset.TryParse(end, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var at)
                    ? at.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) : "-")),
            CloudErrors.NotEntitled => ValidationException.For("download", ServiceMessages.CloudDownloadNotEntitled),
            CloudErrors.VersionMismatch => ValidationException.For("download", ServiceMessages.Format(ServiceMessages.CloudDownloadVersionMismatch,
                Clip(problem.Text("packageVersion"), 64) ?? "?", CloudClient.HostVersion)),
            CloudErrors.ArtifactUnknown => ValidationException.For("artifactId", ServiceMessages.CloudDownloadUnknown),
            CloudErrors.SessionExpired => ValidationException.For("download", ServiceMessages.CloudDownloadSessionExpired),
            _ when result.Outcome == CloudOutcome.Succeeded => ValidationException.For("download", ServiceMessages.Format(ServiceMessages.CloudInvalidAnswer, result.Host)),
            _ => Failure(result, "download"),
        };
    }

    /// <summary>Cancels a download (or removes a finished one from the list) and deletes its files. Audited (<c>cloud.download.cancelled</c>).</summary>
    public async Task<IReadOnlyList<CloudDownloadInfo>> CancelDownloadAsync(AccessScope scope, string id, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var current = (await store.ReadDownloadsAsync(db, cancellationToken)).Downloads.GetValueOrDefault(id)
                      ?? throw ValidationException.For("download", ServiceMessages.Format(ServiceMessages.CloudDownloadNotFound, Clip(id, 100) ?? ""));
        await Downloads.StopAsync(id);
        DeleteFiles(id);
        await store.UpdateDownloadAsync(db, id, _ => null, cancellationToken);
        Count("commerce.download.cancelled");
        await AuditAsync(scope, "cloud.download.cancelled", current.ArtifactId, true,
            $"download {id} of {current.ArtifactId} ({current.Kind}): {current.Status}, {current.Parts.Count(p => p.Done)} of {current.Parts.Count} part(s) → removed with its files" +
            (current.Status == "completed" ? "" : "; the session's links can be renewed for 72 hours, a new download is charged again"), cancellationToken);
        return await ListDownloadsAsync(scope, cancellationToken);
    }

    /// <summary>Installs a downloaded plugin package with the package installer (signature, policy and licence checks as for an upload).</summary>
    public async Task<PluginInstallResult> InstallDownloadAsync(AccessScope scope, string id, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        EnsureEnabled();
        var current = (await store.ReadDownloadsAsync(db, cancellationToken)).Downloads.GetValueOrDefault(id)
                      ?? throw ValidationException.For("download", ServiceMessages.Format(ServiceMessages.CloudDownloadNotFound, Clip(id, 100) ?? ""));
        if (!await CanAccessDownloadAsync(current, cancellationToken)) throw ValidationException.For("download", ServiceMessages.CloudDownloadUnknown);
        if (current.Kind != "plugin-package") throw ValidationException.For("download", ServiceMessages.CloudDownloadNotPackage);
        // The path is rebuilt from the checked id and file name (DownloadFolderOf, DownloadFileOf): request text never reaches the file system.
        var path = current.Status == "completed" ? DownloadFileOf(DownloadFolder(id), current.FileName) : null;
        if (path is null || !File.Exists(path)) throw ValidationException.For("download", ServiceMessages.CloudDownloadNotFinished);
        await using var file = File.OpenRead(path);
        var result = await services.GetRequiredService<PluginPackageInstaller>().InstallAsync(scope, file, current.FileName, cancellationToken, source: "cloud",
            testPackage: current.IsTest ? new(current.PluginId!, current.Version!, current.ArtifactId) : null);
        await store.UpdateDownloadAsync(db, id, d => d is null ? null : d with { Installed = true }, cancellationToken);
        Count("commerce.download.installed");
        return result;
    }

    /// <summary>The worker of one download (called by <see cref="CloudDownloadManager"/> in its own scope): parts with Range and SHA-256, link renewal.</summary>
    internal async Task RunDownloadAsync(string id, CancellationToken cancellationToken)
    {
        var download = (await store.ReadDownloadsAsync(db, cancellationToken)).Downloads.GetValueOrDefault(id);
        if (download is null || download.Status is not ("running" or "interrupted")) return;
        if (DownloadFolderOf(DownloadsDirectory, id) is not { } folder)
        {
            // Not an id this server made, or its folder is a link: nothing is written, the download fails.
            await store.UpdateDownloadAsync(db, id, d => d is null ? null : d with { Status = "failed", Error = ServiceMessages.CloudDownloadUnknown }, CancellationToken.None);
            Count("commerce.download.failed");
            await AuditAsync(SystemScope, "cloud.download.completed", download.ArtifactId, false,
                $"download {Clip(id, 100)} of {download.ArtifactId}: failed; its id or folder is not one this server made (nothing written)", CancellationToken.None);
            return;
        }
        if (download.Status != "running") download = await store.UpdateDownloadAsync(db, id, d => d! with { Status = "running", Error = null }, cancellationToken);
        Directory.CreateDirectory(folder);
        var renewedBefore = download!.LinksRenewed;
        try
        {
            foreach (var part in download.Parts.Where(p => !p.Done).ToList())
            {
                if (!await CanAccessDownloadAsync(download, cancellationToken))
                    throw ValidationException.For("download", ServiceMessages.CloudDownloadUnknown);
                await DownloadPartAsync(id, part.Index, folder, cancellationToken);
            }
            download = (await store.ReadDownloadsAsync(db, cancellationToken)).Downloads.GetValueOrDefault(id) ?? download;
            var fileName = Safe(download.ArtifactId) + (download.Kind == "plugin-package" ? PluginPackageArchive.FileExtension : ".bin");
            await AssembleAsync(folder, download.Parts, DownloadFileOf(folder, fileName) ?? throw ValidationException.For("download", ServiceMessages.CloudDownloadUnknown), cancellationToken);
            await store.UpdateDownloadAsync(db, id, d => d! with { Status = "completed", CompletedAt = Now, FileName = fileName, Error = null }, cancellationToken);
            Count("commerce.download.completed");
            await AuditAsync(SystemScope, "cloud.download.completed", download.ArtifactId, true,
                $"download {id} of {download.ArtifactId} ({download.Kind}): running → completed; {download.Parts.Count} part(s), {download.TotalBytes} bytes, every part verified with its SHA-256; " +
                $"links renewed {download.LinksRenewed - renewedBefore} time(s) (not charged again); saved as {fileName}", cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is ValidationException or IOException or HttpRequestException or CryptographicException or InvalidDataException or UnauthorizedAccessException)
        {
            var message = ex is ValidationException v ? string.Join(" ", v.Errors.SelectMany(e => e.Value)) : ServiceMessages.Format(ServiceMessages.CloudDownloadInterrupted, Clip(ex.Message, 200) ?? "");
            // A broken connection leaves the download interrupted (the next check resumes it with HTTP Range); refusals and checksum errors fail it.
            var interrupted = ex is IOException or HttpRequestException;
            await store.UpdateDownloadAsync(db, id, d => d is null ? null : d with { Status = interrupted ? "interrupted" : "failed", Error = message }, CancellationToken.None);
            Count(interrupted ? "commerce.download.interrupted" : "commerce.download.failed");
            await AuditAsync(SystemScope, "cloud.download.completed", download.ArtifactId, false,
                $"download {id} of {download.ArtifactId}: running → {(interrupted ? "interrupted (resumed by the next check)" : "failed")}; {message}", CancellationToken.None);
        }
    }

    private async Task DownloadPartAsync(string id, int index, string folder, CancellationToken cancellationToken)
    {
        var path = Path.Combine(folder, $"part-{index:D5}");
        var renewed = false;
        for (var attempt = 1; ; attempt++)
        {
            if (attempt > PartAttempts * 3) throw ValidationException.For("download", ServiceMessages.CloudDownloadSessionExpired);
            var download = (await store.ReadDownloadsAsync(db, cancellationToken)).Downloads.GetValueOrDefault(id)
                           ?? throw new OperationCanceledException("The download was removed.");
            var part = download.Parts.Single(p => p.Index == index);
            var url = store.Unprotect(part.ProtectedUrl);
            if (url is null || part.UrlExpiresAt is { } expires && expires <= Now)
            {
                await RenewLinksAsync(download, cancellationToken);
                renewed = true;
                continue;
            }
            var outcome = await FetchAsync(id, url, path, part.Size, cancellationToken);
            if (outcome == HttpStatusCode.RequestedRangeNotSatisfiable) continue;
            if (outcome is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized or HttpStatusCode.Gone or HttpStatusCode.NotFound)
            {
                // The link expired (presigned links live minutes): fresh links of the same session, never charged again.
                if (renewed && attempt >= PartAttempts) throw ValidationException.For("download", ServiceMessages.CloudDownloadSessionExpired);
                await RenewLinksAsync(download, cancellationToken);
                renewed = true;
                continue;
            }
            if (outcome != HttpStatusCode.OK) throw new HttpRequestException($"The storage answered {(int)outcome} for part {index}.");
            await using (var stream = File.OpenRead(path))
            {
                var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
                if (stream.Length == part.Size && string.Equals(hash, part.Sha256, StringComparison.Ordinal))
                {
                    await store.UpdateDownloadAsync(db, id, d => d! with { Parts = d.Parts.Select(p => p.Index == index ? p with { Done = true } : p).ToList() }, cancellationToken);
                    Downloads.Report(id, 0);
                    return;
                }
            }
            File.Delete(path);
            Count("commerce.download.checksum-mismatch");
            if (attempt >= PartAttempts)
            {
                // The storage keeps sending other bytes than the session announced: the download is damaged (never installed).
                await store.UpdateDownloadAsync(db, id, d => d is null ? null : d with { Damaged = true }, cancellationToken);
                throw ValidationException.For("download", ServiceMessages.Format(ServiceMessages.CloudDownloadChecksum, index));
            }
        }
    }

    /// <summary>Downloads one part to <paramref name="path"/>, resuming what is there with HTTP Range; returns the HTTP status (OK when the part is complete).</summary>
    private async Task<HttpStatusCode> FetchAsync(string id, string url, string path, long size, CancellationToken cancellationToken)
    {
        var have = File.Exists(path) ? new FileInfo(path).Length : 0;
        if (have > size) { File.Delete(path); have = 0; }
        if (have == size && size > 0) return HttpStatusCode.OK;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromHours(2));
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("ContextIndex", CloudClient.HostVersion));
        if (have > 0) request.Headers.Range = new RangeHeaderValue(have, null);
        var http = services.GetRequiredService<IHttpClientFactory>().CreateClient(CloudDownloadManager.HttpClientName);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token);
        if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable) { File.Delete(path); return HttpStatusCode.RequestedRangeNotSatisfiable; }
        if (response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.PartialContent)) return response.StatusCode;
        var append = response.StatusCode == HttpStatusCode.PartialContent && have > 0;
        if (!append) have = 0;
        await using var target = new FileStream(path, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await using var source = await response.Content.ReadAsStreamAsync(limit.Token);
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer, limit.Token)) > 0)
        {
            if (have + read > size) throw new InvalidDataException("The storage sent more bytes than the part has.");
            await target.WriteAsync(buffer.AsMemory(0, read), limit.Token);
            have += read;
            Downloads.Report(id, have);
        }
        return have == size ? HttpStatusCode.OK : throw new IOException($"The connection ended after {have} of {size} bytes.");
    }

    /// <summary>Fresh links of the session (<c>POST /api/v1/downloads/sessions/{id}/links</c>; never charged again; 410 after 72 hours).</summary>
    private async Task RenewLinksAsync(CloudDownloadState download, CancellationToken cancellationToken)
    {
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var pending = download.Parts.Where(p => !p.Done).Select(p => p.Index).ToArray();
        var result = await client.PostAsync<CloudDownloadSessionWire>($"api/v1/downloads/sessions/{Uri.EscapeDataString(download.SessionId)}/links", new { parts = pending },
            Token(state, "downloads"), cancellationToken, versioned: true);
        await RecordContactAsync(result, cancellationToken);
        if (!result.Succeeded || result.Value?.Parts is not { } parts)
        {
            if (result.Outcome == CloudOutcome.Unreachable) throw new HttpRequestException(FailureMessage(result));
            throw DownloadFailure(result);
        }
        var fresh = parts.ToDictionary(p => p.Index);
        await store.UpdateDownloadAsync(db, download.Id, d => d! with
        {
            LinksRenewed = d.LinksRenewed + 1,
            Parts = d.Parts.Select(p => fresh.TryGetValue(p.Index, out var f) && HttpsOrNullLong(f.Url) is { } url
                ? p with { ProtectedUrl = store.Protect(url), UrlExpiresAt = f.ExpiresAt } : p).ToList(),
        }, cancellationToken);
        Count("commerce.download.links-renewed");
    }

    private static async Task AssembleAsync(string folder, IReadOnlyList<CloudDownloadPartState> parts, string target, CancellationToken cancellationToken)
    {
        var temp = target + ".partial";
        await using (var output = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
        {
            foreach (var part in parts.OrderBy(p => p.Index))
            {
                await using var input = File.OpenRead(Path.Combine(folder, $"part-{part.Index:D5}"));
                await input.CopyToAsync(output, cancellationToken);
            }
        }
        File.Move(temp, target, overwrite: true);
        foreach (var part in parts) File.Delete(Path.Combine(folder, $"part-{part.Index:D5}"));
    }

    private void DeleteFiles(string id)
    {
        // Only a folder this server made, rebuilt from the checked id; nothing to delete otherwise.
        if (DownloadFolderOf(DownloadsDirectory, id) is not { } folder) return;
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogInformation("The files of the download {Id} could not be deleted: {Message}", LogText.OneLine(id), ex.Message);
        }
    }

    /// <summary>Resumes interrupted downloads (maintenance pass: connectivity may be back).</summary>
    private async Task<int> ResumeDownloadsAsync(CancellationToken cancellationToken)
    {
        var state = await store.ReadDownloadsAsync(db, cancellationToken);
        var resumed = 0;
        foreach (var d in state.Downloads.Values.Where(d => d.Status is "running" or "interrupted" && !Downloads.IsRunning(d.Id)))
        {
            _ = Downloads.Run(d.Id);
            resumed++;
        }
        if (resumed > 0) Count("commerce.download.resumed");
        return resumed;
    }

    /// <summary>An HTTPS address (presigned links are long): null otherwise.</summary>
    private static string? HttpsOrNullLong(string? url) =>
        url is { Length: <= 4000 } && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps ? url : null;
}
