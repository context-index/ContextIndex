// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Updates;

public enum DownloadState { Idle, Downloading, Verified, Failed, Cancelled }

/// <param name="Path">Location of the verified archive (administrators only; never shown to other users).</param>
public sealed record DownloadProgress(
    DownloadState State,
    string? Version,
    string? AssetName,
    long BytesReceived,
    long? TotalBytes,
    string? Sha256,
    string? Path,
    string? Error,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Downloads the release archive for this platform into <c>&lt;data&gt;/updates/&lt;version&gt;/</c> and verifies it. It never installs
/// anything and never touches the running binaries: installing is a documented manual step (docs/UPGRADING.md).
/// <list type="bullet">
/// <item>Only releases from the last update check; the asset must be named <c>contextindex-&lt;version&gt;-&lt;rid&gt;.(zip|tar.gz)</c> for this
/// process's runtime identifier, and the release must publish <c>SHA256SUMS.txt</c>.</item>
/// <item>HTTPS only; redirects are followed manually (at most 5) and every hop must be on <see cref="UpdateOptions.AllowedDownloadHosts"/>;
/// connections to non-public addresses are refused (<see cref="OutboundHttp"/>).</item>
/// <item>Size: the announced size must match the release metadata and stay below <see cref="UpdateOptions.MaxDownloadBytes"/>; the stream is
/// cut off at the expected size; free disk space is checked first.</item>
/// <item>Integrity: SHA-256 computed while streaming must equal the SHA256SUMS entry (and GitHub's asset digest when reported). The file is
/// written to a temporary name and moved into place only after verification; failures and cancellation delete it.</item>
/// </list>
/// Build provenance and the Sigstore signature of <c>SHA256SUMS.txt</c> are not verified in-process (they need the Sigstore trust root); the
/// page shows the <c>gh attestation verify</c> command and docs/VERIFY-DOWNLOAD.md the <c>cosign verify-blob</c> command.
/// </summary>
public sealed partial class UpdateDownloadService(IHttpClientFactory httpClientFactory, UpdateService updates, UpdateOptions options, DataPaths paths,
    IServiceScopeFactory scopes, TimeProvider time, ILogger<UpdateDownloadService> logger)
{
    /// <summary>The checksum asset of a release (sha256sum format; scripts/release/checksums.sh).</summary>
    public const string ChecksumsAssetName = "SHA256SUMS.txt";
    private const int MaxRedirects = 5;
    private const int MaxChecksumBytes = 256 * 1024;
    private readonly Lock sync = new();
    private DownloadProgress progress = new(DownloadState.Idle, null, null, 0, null, null, null, null, DateTimeOffset.UtcNow);
    private CancellationTokenSource? running;

    public event Action<DownloadProgress>? Changed;

    public DownloadProgress Progress
    {
        get
        {
            lock (sync) return progress;
        }
    }

    public string DownloadRoot => string.IsNullOrWhiteSpace(options.DownloadDirectory)
        ? System.IO.Path.Combine(paths.DataDirectory, "updates")
        : System.IO.Path.GetFullPath(Environment.ExpandEnvironmentVariables(options.DownloadDirectory));

    /// <summary>The archive name of this platform, e.g. <c>contextindex-1.2.3-linux-x64.tar.gz</c>.</summary>
    public static string ArchiveName(string version, string runtimeIdentifier) =>
        $"contextindex-{version}-{runtimeIdentifier}{(runtimeIdentifier.StartsWith("win", StringComparison.Ordinal) ? ".zip" : ".tar.gz")}";

    /// <summary>Starts the download in the background. Throws for requests that cannot be served (see <see cref="ServiceMessages"/>).</summary>
    public async Task<DownloadProgress> StartAsync(string version, string actor, string? actorId, CancellationToken cancellationToken)
    {
        if (!options.Allowed) throw new InvalidOperationException(ServiceMessages.UpdatesDisabledByConfiguration);
        if (UpdateService.DetectDeployment() == DeploymentKind.Container) throw new InvalidOperationException(ServiceMessages.UpdateContainerDownload);
        var status = await updates.GetStatusAsync(cancellationToken);
        var release = status.LastCheck?.Releases.FirstOrDefault(r => r.Version == version)
                      ?? throw new ArgumentException(ServiceMessages.Format(ServiceMessages.UpdateUnknownRelease, version));
        var name = ArchiveName(release.Version, status.RuntimeIdentifier);
        var asset = release.Assets.FirstOrDefault(a => a.Name == name)
                    ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.UpdateNoAssetForPlatform, release.Version, status.RuntimeIdentifier));
        var sums = release.Assets.FirstOrDefault(a => a.Name == ChecksumsAssetName)
                   ?? throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.UpdateNoChecksums, release.Version));
        CancellationTokenSource cts;
        lock (sync)
        {
            if (progress.State == DownloadState.Downloading) throw new InvalidOperationException(ServiceMessages.UpdateDownloadRunning);
            cts = running = new CancellationTokenSource();
            Set(new DownloadProgress(DownloadState.Downloading, release.Version, asset.Name, 0, asset.SizeBytes, null, null, null, time.GetUtcNow()));
        }
        await AuditAsync(actor, actorId, "updates.download-started", $"{release.Version} {asset.Name} ({asset.SizeBytes} bytes)", true);
        _ = Task.Run(() => RunAsync(release, asset, sums, actor, actorId, cts.Token), CancellationToken.None);
        return Progress;
    }

    public bool Cancel()
    {
        lock (sync)
        {
            if (progress.State != DownloadState.Downloading || running is null) return false;
            running.Cancel();
            return true;
        }
    }

    /// <summary>Runs the download and verification synchronously (the background task; also used by tests).</summary>
    internal async Task RunAsync(ReleaseInfo release, ReleaseAsset asset, ReleaseAsset sums, string actor, string? actorId, CancellationToken cancellationToken)
    {
        string? partial = null;
        try
        {
            var directory = System.IO.Path.Combine(DownloadRoot, SafeSegment(release.Version));
            Directory.CreateDirectory(directory);
            if (asset.SizeBytes <= 0 || asset.SizeBytes > options.MaxDownloadBytes)
                throw new InvalidDataException($"The archive is {asset.SizeBytes} bytes; at most {options.MaxDownloadBytes} bytes are downloaded.");
            EnsureFreeSpace(directory, asset.SizeBytes);

            var checksums = await DownloadTextAsync(sums, cancellationToken);
            var expected = ParseChecksums(checksums).GetValueOrDefault(asset.Name)
                           ?? throw new InvalidDataException($"SHA256SUMS has no entry for {asset.Name}.");
            if (asset.Sha256 is { } reported && !string.Equals(reported, expected, StringComparison.Ordinal))
                throw new InvalidDataException("The checksum in SHA256SUMS differs from the digest GitHub reports for the asset.");

            partial = System.IO.Path.Combine(directory, $".{asset.Name}.{Guid.NewGuid():N}.partial");
            var hash = await DownloadFileAsync(asset, partial, cancellationToken);
            if (!string.Equals(hash, expected, StringComparison.Ordinal))
                throw new InvalidDataException($"Checksum mismatch: expected {expected}, received {hash}. The file was discarded.");
            var target = System.IO.Path.Combine(directory, asset.Name);
            File.Move(partial, target, overwrite: true);
            partial = null;
            await File.WriteAllTextAsync(target + ".sha256", $"{hash}  {asset.Name}\n", CancellationToken.None);
            // Each outcome is audited before it is published (whoever sees the state finds the audit entry as well).
            await AuditAsync(actor, actorId, "updates.download-verified", $"{asset.Name} sha256 {hash}", true);
            Set(Progress with { State = DownloadState.Verified, BytesReceived = asset.SizeBytes, Sha256 = hash, Path = target, UpdatedAt = time.GetUtcNow() });
        }
        catch (OperationCanceledException)
        {
            await AuditAsync(actor, actorId, "updates.download-cancelled", asset.Name, true);
            Set(Progress with { State = DownloadState.Cancelled, Error = null, UpdatedAt = time.GetUtcNow() });
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or TimeoutException)
        {
            logger.LogWarning("Update download of {Asset} failed: {Error}", asset.Name, ex.Message);
            await AuditAsync(actor, actorId, "updates.download-failed", $"{asset.Name}: {ex.Message}", false);
            Set(Progress with { State = DownloadState.Failed, Error = ex.Message, UpdatedAt = time.GetUtcNow() });
        }
        finally
        {
            if (partial is not null) TryDelete(partial);
        }
    }

    /// <summary>Lines "&lt;64 hex&gt;  &lt;name&gt;" (sha256sum format, also with "*" binary marker).</summary>
    public static IReadOnlyDictionary<string, string> ParseChecksums(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in text.Split('\n'))
        {
            var match = ChecksumLine().Match(line.TrimEnd('\r'));
            if (match.Success) result[match.Groups[2].Value] = match.Groups[1].Value.ToLowerInvariant();
        }
        return result;
    }

    private async Task<string> DownloadTextAsync(ReleaseAsset asset, CancellationToken cancellationToken)
    {
        using var response = await SendFollowingRedirectsAsync(asset.DownloadUrl, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > MaxChecksumBytes) throw new InvalidDataException("SHA256SUMS is too large.");
            buffer.Write(chunk, 0, read);
        }
        return System.Text.Encoding.UTF8.GetString(buffer.ToArray());
    }

    private async Task<string> DownloadFileAsync(ReleaseAsset asset, string partial, CancellationToken cancellationToken)
    {
        using var response = await SendFollowingRedirectsAsync(asset.DownloadUrl, cancellationToken);
        if (response.Content.Headers.ContentLength is { } length && length != asset.SizeBytes)
            throw new InvalidDataException($"The server announced {length} bytes instead of {asset.SizeBytes}.");
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
        {
            var buffer = new byte[81920];
            long total = 0;
            var lastReport = 0L;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += read;
                if (total > asset.SizeBytes) throw new InvalidDataException("The download is larger than the release metadata says.");
                sha.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                if (total - lastReport >= 1024 * 1024)
                {
                    lastReport = total;
                    Set(Progress with { BytesReceived = total, UpdatedAt = time.GetUtcNow() });
                }
            }
            if (total != asset.SizeBytes) throw new InvalidDataException($"The download ended after {total} of {asset.SizeBytes} bytes.");
            await file.FlushAsync(cancellationToken);
        }
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>GET with manual redirect handling: every hop must be HTTPS on an allowed host.</summary>
    private async Task<HttpResponseMessage> SendFollowingRedirectsAsync(string url, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(GitHubReleaseClient.HttpClientName);
        client.Timeout = Timeout.InfiniteTimeSpan;
        var current = url;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!OutboundHttp.IsAllowedHttpsUrl(current, options.AllowedDownloadHosts, out var uri))
                throw new InvalidDataException($"Refusing to download from {SafeHost(current)}: only HTTPS from {string.Join(", ", options.AllowedDownloadHosts)} is allowed.");
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("ContextIndex-UpdateDownload/1");
            request.Headers.Accept.ParseAdd("application/octet-stream");
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308)
            {
                var location = response.Headers.Location;
                response.Dispose();
                if (location is null) throw new InvalidDataException("A redirect without a target.");
                current = (location.IsAbsoluteUri ? location : new Uri(uri!, location)).ToString();
                continue;
            }
            if (!response.IsSuccessStatusCode)
            {
                var code = (int)response.StatusCode;
                response.Dispose();
                throw new HttpRequestException($"The download server answered {code}.");
            }
            return response;
        }
        throw new InvalidDataException("Too many redirects.");
    }

    private static string SafeHost(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Scheme + "://" + uri.Host : "an invalid URL";

    private static void EnsureFreeSpace(string directory, long size)
    {
        try
        {
            var drive = new DriveInfo(System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(directory))!);
            var needed = size * 2 + 100L * 1024 * 1024;
            if (drive.IsReady && drive.AvailableFreeSpace < needed)
                throw new IOException($"Not enough free disk space: {needed / (1024 * 1024)} MB needed, {drive.AvailableFreeSpace / (1024 * 1024)} MB available.");
        }
        catch (ArgumentException)
        {
            // Unknown drive: the write reports a full disk.
        }
    }

    private static string SafeSegment(string version) => new(version.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? c : '_').ToArray());

    private void Set(DownloadProgress value)
    {
        lock (sync) progress = value;
        Changed?.Invoke(value);
    }

    private void TryDelete(string file)
    {
        try
        {
            if (File.Exists(file)) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete the incomplete download {File}", file);
        }
    }

    private async Task AuditAsync(string actor, string? actorId, string action, string details, bool success)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent { Actor = actor, ActorId = actorId, Action = action, Target = "updates", Details = details, Success = success },
                    CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Could not audit {Action}", action);
        }
    }

    [GeneratedRegex(@"^([0-9a-fA-F]{64}) [ *]([A-Za-z0-9][A-Za-z0-9._+-]{0,199})$")]
    private static partial Regex ChecksumLine();
}
