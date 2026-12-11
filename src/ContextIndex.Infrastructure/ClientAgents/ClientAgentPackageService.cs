// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Modules.ClientSync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.ClientAgents;

/// <summary>One package of the client agent on the server's mirror (metadata only; the file is served by <see cref="ClientAgentPackageService.Find"/>).</summary>
/// <param name="Os">windows, macos or linux.</param>
/// <param name="RuntimeIdentifier">The .NET runtime identifier (win-x64, osx-arm64, linux-x64, linux-arm64).</param>
/// <param name="Kind">archive, msi, pkg, deb or rpm.</param>
public sealed record AgentPackageFile(string FileName, string Os, string RuntimeIdentifier, string Kind, long SizeBytes, string Sha256);

/// <summary>The agent packages the server offers its users (one version: the server's).</summary>
/// <param name="Source">fetched (from the release) or imported (uploaded by an administrator).</param>
/// <param name="SignatureVerified">The release's <c>SHA256SUMS.txt.sig</c> was present and is the owner's signature of the checksum list.</param>
public sealed record AgentPackageMirror(string Version, string Source, DateTimeOffset StoredAt, string StoredBy, bool SignatureVerified, IReadOnlyList<AgentPackageFile> Files);

public enum AgentPackageFetchState { Idle, Running, Completed, Failed }

/// <summary>The progress of fetching the packages from the release.</summary>
public sealed record AgentPackageFetchProgress(AgentPackageFetchState State, string? Version, int FilesDone, int FilesTotal, long BytesReceived, string? Error,
    DateTimeOffset UpdatedAt);

/// <summary>What the administration shows: the server's version, whether fetching from the release is possible, the mirror and the fetch progress.</summary>
public sealed record AgentPackagesStatus(string ServerVersion, bool FetchAllowed, string? Repository, AgentPackageMirror? Mirror, AgentPackageFetchProgress Fetch);

/// <summary>A refused package operation (HTTP 400/404/409 with the message).</summary>
public sealed class AgentPackageException(int status, string message) : InvalidOperationException(message)
{
    public int Status { get; } = status;
}

/// <summary>
/// The server's mirror of the client agent packages (plan ticket P2-05, owner decision Q13): an administrator fetches the agent packages of this
/// server's version from its GitHub release, or imports them (offline sites); signed-in users then download them from the server. Every file is
/// checked against the release's <c>SHA256SUMS.txt</c> and, when the release has <c>SHA256SUMS.txt.sig</c>, the checksum list against the
/// owner's signature (<see cref="ReleaseSignature"/>); a bad signature or checksum refuses the whole set. The packages are stored as they are
/// (never modified) under <c>&lt;data&gt;/client-agent/packages</c>; a new set replaces the old one only once it is complete and verified.
/// Fetching uses the update check's outbound rules (HTTPS, allowed hosts after every redirect, no private addresses, size limit).
/// </summary>
public sealed partial class ClientAgentPackageService(
    DataPaths paths,
    UpdateOptions options,
    GitHubReleaseClient releases,
    IHttpClientFactory httpClientFactory,
    IServiceScopeFactory scopes,
    TimeProvider time,
    ILogger<ClientAgentPackageService> logger,
    FeatureUsageCounters? usage = null)
{
    public const string ChecksumsFileName = UpdateDownloadService.ChecksumsAssetName;
    public const string MirrorFileName = "mirror.json";
    public const string SourceFetched = "fetched";
    public const string SourceImported = "imported";
    private const int MaxRedirects = 5;
    private const int MaxChecksumBytes = 256 * 1024;
    private const int MaxFiles = 64;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly Lock sync = new();
    private AgentPackageFetchProgress progress = new(AgentPackageFetchState.Idle, null, 0, 0, 0, null, DateTimeOffset.UtcNow);

    /// <summary>The version whose packages are offered (the server's own; tests set another).</summary>
    public string Version { get; set; } = ProductInfo.Current.Version;

    /// <summary>The repository whose release is fetched.</summary>
    public string? Repository { get; set; } = UpdateService.ResolveRepository(options, ProductInfo.Current);

    public string Root => Path.Combine(paths.DataDirectory, "client-agent", "packages");

    private string CurrentDirectory => Path.Combine(Root, "current");

    public AgentPackageFetchProgress Progress
    {
        get
        {
            lock (sync) return progress;
        }
    }

    public AgentPackagesStatus Status() => new(Version, options.Allowed && Repository is not null, Repository, Mirror(), Progress);

    /// <summary>The stored mirror, or null when no packages are stored.</summary>
    public AgentPackageMirror? Mirror()
    {
        var file = Path.Combine(CurrentDirectory, MirrorFileName);
        if (!File.Exists(file)) return null;
        try
        {
            return JsonSerializer.Deserialize<AgentPackageMirror>(File.ReadAllText(file), Json);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            logger.LogWarning("The client agent package list {File} cannot be read: {Error}", file, ex.Message);
            return null;
        }
    }

    // ----------------------------------------------------------------------------------------------------------------------------- names

    /// <summary>The platform and kind of an agent package file name (<c>contextindex-agent-&lt;version&gt;-&lt;rid&gt;.&lt;ext&gt;</c>), or null.</summary>
    public static (string Version, string Os, string RuntimeIdentifier, string Kind)? Parse(string? fileName)
    {
        var match = PackageName().Match(fileName ?? "");
        if (!match.Success) return null;
        var rid = match.Groups["rid"].Value;
        var os = rid.StartsWith("win", StringComparison.Ordinal) ? "windows" : rid.StartsWith("osx", StringComparison.Ordinal) ? "macos" : "linux";
        var kind = match.Groups["ext"].Value switch { "zip" or "tar.gz" => "archive", var other => other };
        return (match.Groups["version"].Value, os, rid, kind);
    }

    [GeneratedRegex(@"^contextindex-agent-(?<version>[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.]+)?)-(?<rid>(?:win|osx|linux)-(?:x64|arm64))\.(?<ext>zip|tar\.gz|msi|pkg|deb|rpm)$")]
    private static partial Regex PackageName();

    // ----------------------------------------------------------------------------------------------------------------------------- fetch

    /// <summary>Starts fetching the packages of <see cref="Version"/> from the release in the background (progress: <see cref="Progress"/>; audited as <c>agent.packages-fetch-started</c>).</summary>
    public async Task<AgentPackageFetchProgress> StartFetchAsync(string actor, string? actorId)
    {
        if (!options.Allowed) throw new AgentPackageException(409, ServiceMessages.UpdatesDisabledByConfiguration);
        if (Repository is null) throw new AgentPackageException(409, ServiceMessages.AgentPackagesNoRepository);
        lock (sync)
        {
            if (progress.State == AgentPackageFetchState.Running) throw new AgentPackageException(409, ServiceMessages.AgentPackagesFetchRunning);
            progress = new AgentPackageFetchProgress(AgentPackageFetchState.Running, Version, 0, 0, 0, null, time.GetUtcNow());
        }
        await AuditAsync(actor, actorId, "agent.packages-fetch-started", $"{Version} from {Repository}", true);
        _ = Task.Run(() => FetchAsync(actor, actorId, CancellationToken.None), CancellationToken.None);
        return Progress;
    }

    /// <summary>Fetches and verifies the packages (the background task of <see cref="StartFetchAsync"/>; tests call it directly).</summary>
    public async Task<AgentPackageMirror?> FetchAsync(string actor, string? actorId, CancellationToken cancellationToken)
    {
        var staging = NewStaging();
        try
        {
            var fetch = await releases.FetchAsync(Repository ?? "", null, cancellationToken);
            if (!fetch.Success) throw new InvalidDataException(fetch.Error ?? "The release could not be read.");
            var release = fetch.Releases.FirstOrDefault(r => r.Version == Version)
                          ?? throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.AgentPackagesNoRelease, Version));
            var packages = release.Assets.Where(a => Parse(a.Name) is { } p && p.Version == Version).ToList();
            if (packages.Count == 0) throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.AgentPackagesNoneInRelease, Version));
            var sumsAsset = release.Assets.FirstOrDefault(a => a.Name == ChecksumsFileName)
                            ?? throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.UpdateNoChecksums, Version));
            var sums = await DownloadSmallAsync(sumsAsset, MaxChecksumBytes, cancellationToken);
            var signatureAsset = release.Assets.FirstOrDefault(a => a.Name == ReleaseSignature.FileName);
            var signature = signatureAsset is null ? null : await DownloadSmallAsync(signatureAsset, ReleaseSignature.MaxSignatureBytes, cancellationToken);
            var expected = VerifyChecksumList(sums, signature);
            await File.WriteAllBytesAsync(Path.Combine(staging, ChecksumsFileName), sums, cancellationToken);
            if (signature is not null) await File.WriteAllBytesAsync(Path.Combine(staging, ReleaseSignature.FileName), signature, cancellationToken);
            Report(0, packages.Count, 0);
            var files = new List<AgentPackageFile>();
            long received = 0;
            foreach (var asset in packages)
            {
                var hash = expected.GetValueOrDefault(asset.Name) ?? throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.AgentPackagesNotListed, asset.Name));
                if (asset.Sha256 is { } reported && !string.Equals(reported, hash, StringComparison.Ordinal))
                    throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.AgentPackagesChecksumMismatch, asset.Name));
                if (asset.SizeBytes <= 0 || asset.SizeBytes > options.MaxDownloadBytes)
                    throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.AgentPackagesTooLarge, asset.Name, options.MaxDownloadBytes));
                var actual = await DownloadFileAsync(asset, Path.Combine(staging, asset.Name), cancellationToken);
                if (!string.Equals(actual, hash, StringComparison.Ordinal))
                    throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.AgentPackagesChecksumMismatch, asset.Name));
                files.Add(FileInfo(asset.Name, asset.SizeBytes, hash));
                received += asset.SizeBytes;
                Report(files.Count, packages.Count, received);
            }
            var mirror = new AgentPackageMirror(Version, SourceFetched, time.GetUtcNow(), actor, signature is not null, files);
            await CommitAsync(staging, mirror, cancellationToken);
            staging = null;
            await AuditAsync(actor, actorId, "agent.packages-fetched", Describe(mirror), true);
            usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.PackagesFetched);
            Set(new AgentPackageFetchProgress(AgentPackageFetchState.Completed, Version, files.Count, files.Count, received, null, time.GetUtcNow()));
            return mirror;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or TimeoutException
                                       or OperationCanceledException)
        {
            // The message can carry text of the release server: no line breaks in the log.
            logger.LogWarning("Fetching the client agent packages {Version} failed: {Error}", OneLine(Version), OneLine(ex.Message));
            await AuditAsync(actor, actorId, "agent.packages-fetched", $"{Version}: {ex.Message}", false);
            Set(Progress with { State = AgentPackageFetchState.Failed, Error = ex.Message, UpdatedAt = time.GetUtcNow() });
            return null;
        }
        finally
        {
            if (staging is not null) TryDeleteDirectory(staging);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------------- import

    /// <summary>Starts an import (offline sites): add the release files with <see cref="AgentPackageImport.AddAsync"/>, then complete it.</summary>
    public AgentPackageImport BeginImport() => new(this, NewStaging());

    internal async Task<AgentPackageMirror> CompleteImportAsync(string staging, IReadOnlyList<string> names, string actor, string? actorId, CancellationToken cancellationToken)
    {
        try
        {
            var sumsFile = Path.Combine(staging, ChecksumsFileName);
            if (!File.Exists(sumsFile)) throw new AgentPackageException(400, ServiceMessages.AgentPackagesImportNeedsChecksums);
            var sums = await File.ReadAllBytesAsync(sumsFile, cancellationToken);
            var signatureFile = Path.Combine(staging, ReleaseSignature.FileName);
            var signature = File.Exists(signatureFile) ? await File.ReadAllBytesAsync(signatureFile, cancellationToken) : null;
            Dictionary<string, string> expected;
            try
            {
                expected = VerifyChecksumList(sums, signature);
            }
            catch (InvalidDataException ex)
            {
                throw new AgentPackageException(400, ex.Message);
            }
            var packages = names.Where(n => Parse(n) is not null).ToList();
            if (packages.Count == 0) throw new AgentPackageException(400, ServiceMessages.AgentPackagesImportEmpty);
            var versions = packages.Select(n => Parse(n)!.Value.Version).Distinct(StringComparer.Ordinal).ToList();
            if (versions.Count != 1) throw new AgentPackageException(400, ServiceMessages.AgentPackagesImportMixedVersions);
            if (versions[0] != Version) throw new AgentPackageException(400, ServiceMessages.Format(ServiceMessages.AgentPackagesImportWrongVersion, versions[0], Version));
            var files = new List<AgentPackageFile>();
            foreach (var name in packages)
            {
                var hash = expected.GetValueOrDefault(name) ?? throw new AgentPackageException(400, ServiceMessages.Format(ServiceMessages.AgentPackagesNotListed, name));
                var path = Path.Combine(staging, name);
                string actual;
                await using (var stream = File.OpenRead(path)) actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken));
                if (!string.Equals(actual, hash, StringComparison.Ordinal))
                    throw new AgentPackageException(400, ServiceMessages.Format(ServiceMessages.AgentPackagesChecksumMismatch, name));
                files.Add(FileInfo(name, new FileInfo(path).Length, hash));
            }
            // Files that are neither packages nor the checksum list and its signature are not kept.
            foreach (var other in names.Where(n => Parse(n) is null && n is not ChecksumsFileName and not ReleaseSignature.FileName))
                TryDeleteFile(Path.Combine(staging, other));
            var mirror = new AgentPackageMirror(Version, SourceImported, time.GetUtcNow(), actor, signature is not null, files);
            await CommitAsync(staging, mirror, cancellationToken);
            await AuditAsync(actor, actorId, "agent.packages-imported", Describe(mirror), true);
            usage?.Count(FeatureUsageKeys.Feature, ClientAgentUsage.PackagesImported);
            return mirror;
        }
        catch
        {
            TryDeleteDirectory(staging);
            throw;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------- serve, remove

    /// <summary>A stored package and the full path of its file (the endpoint serves it), or null when the mirror has no such file.</summary>
    public (AgentPackageFile File, string Path)? Find(string? fileName)
    {
        if (Mirror() is not { } mirror || mirror.Files.FirstOrDefault(f => string.Equals(f.FileName, fileName, StringComparison.Ordinal)) is not { } file) return null;
        var path = Path.GetFullPath(Path.Combine(CurrentDirectory, file.FileName));
        if (!File.Exists(path)) return null;
        return (file, path);
    }

    /// <summary>The stored checksum list (users verify their download with it), or null.</summary>
    public byte[]? Checksums()
    {
        var path = Path.Combine(CurrentDirectory, ChecksumsFileName);
        return File.Exists(path) ? File.ReadAllBytes(path) : null;
    }

    /// <summary>Removes the mirror (users then get the links to the release again).</summary>
    public async Task<bool> RemoveAsync(string actor, string? actorId)
    {
        if (!Directory.Exists(CurrentDirectory)) return false;
        var old = Path.Combine(Root, "removed-" + Guid.NewGuid().ToString("N"));
        Directory.Move(CurrentDirectory, old);
        TryDeleteDirectory(old);
        await AuditAsync(actor, actorId, "agent.packages-removed", Version, true);
        return true;
    }

    // ----------------------------------------------------------------------------------------------------------------------------- helpers

    /// <summary>Checks the signature (when there is one) and parses the checksum list; throws <see cref="InvalidDataException"/> when it is bad.</summary>
    internal static Dictionary<string, string> VerifyChecksumList(byte[] sums, byte[]? signature)
    {
        if (signature is not null && !ReleaseSignature.Verify(sums, signature)) throw new InvalidDataException(ServiceMessages.AgentPackagesBadSignature);
        var parsed = UpdateDownloadService.ParseChecksums(Encoding.UTF8.GetString(sums));
        if (parsed.Count == 0) throw new InvalidDataException(ServiceMessages.AgentPackagesChecksumsEmpty);
        return new Dictionary<string, string>(parsed, StringComparer.Ordinal);
    }

    private static AgentPackageFile FileInfo(string name, long size, string hash)
    {
        var parsed = Parse(name)!.Value;
        return new AgentPackageFile(name, parsed.Os, parsed.RuntimeIdentifier, parsed.Kind, size, hash);
    }

    private static string OneLine(string text) => text.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);

    private static string Describe(AgentPackageMirror mirror) =>
        $"{mirror.Version}: {mirror.Files.Count} packages, {mirror.Files.Sum(f => f.SizeBytes)} bytes; owner signature: {(mirror.SignatureVerified ? "verified" : "not published")}";

    private string NewStaging()
    {
        var staging = Path.Combine(Root, "staging-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        return staging;
    }

    private async Task CommitAsync(string staging, AgentPackageMirror mirror, CancellationToken cancellationToken)
    {
        await File.WriteAllTextAsync(Path.Combine(staging, MirrorFileName), JsonSerializer.Serialize(mirror, Json), cancellationToken);
        lock (sync)
        {
            string? old = null;
            if (Directory.Exists(CurrentDirectory))
            {
                old = Path.Combine(Root, "old-" + Guid.NewGuid().ToString("N"));
                Directory.Move(CurrentDirectory, old);
            }
            Directory.Move(staging, CurrentDirectory);
            if (old is not null) TryDeleteDirectory(old);
        }
    }

    private void Report(int done, int total, long bytes) =>
        Set(Progress with { FilesDone = done, FilesTotal = total, BytesReceived = bytes, UpdatedAt = time.GetUtcNow() });

    private void Set(AgentPackageFetchProgress value)
    {
        lock (sync) progress = value;
    }

    private async Task<byte[]> DownloadSmallAsync(ReleaseAsset asset, int limit, CancellationToken cancellationToken)
    {
        using var response = await SendFollowingRedirectsAsync(asset.DownloadUrl, cancellationToken);
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > limit) throw new InvalidDataException(ServiceMessages.Format(ServiceMessages.AgentPackagesTooLarge, asset.Name, limit));
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private async Task<string> DownloadFileAsync(ReleaseAsset asset, string target, CancellationToken cancellationToken)
    {
        using var response = await SendFollowingRedirectsAsync(asset.DownloadUrl, cancellationToken);
        if (response.Content.Headers.ContentLength is { } length && length != asset.SizeBytes)
            throw new InvalidDataException($"The server announced {length} bytes instead of {asset.SizeBytes} for {asset.Name}.");
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        var buffer = new byte[81920];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > asset.SizeBytes) throw new InvalidDataException($"{asset.Name} is larger than the release says.");
            sha.AppendData(buffer, 0, read);
            await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        if (total != asset.SizeBytes) throw new InvalidDataException($"The download of {asset.Name} ended after {total} of {asset.SizeBytes} bytes.");
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>GET with manual redirects: every hop must be HTTPS on an allowed download host (the update check's rules).</summary>
    private async Task<HttpResponseMessage> SendFollowingRedirectsAsync(string url, CancellationToken cancellationToken)
    {
        var client = httpClientFactory.CreateClient(GitHubReleaseClient.HttpClientName);
        client.Timeout = Timeout.InfiniteTimeSpan;
        var current = url;
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!OutboundHttp.IsAllowedHttpsUrl(current, options.AllowedDownloadHosts, out var uri))
                throw new InvalidDataException($"Refusing to download from an address outside {string.Join(", ", options.AllowedDownloadHosts)} (HTTPS only).");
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

    private async Task AuditAsync(string actor, string? actorId, string action, string details, bool success)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent { Actor = actor, ActorId = actorId, Action = action, Target = "client agent packages", Details = details, Success = success },
                    CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Could not audit {Action}", action);
        }
    }

    internal void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not delete {Directory}: {Error}", directory, ex.Message);
        }
    }

    private void TryDeleteFile(string file)
    {
        try
        {
            if (File.Exists(file)) File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not delete {File}: {Error}", file, ex.Message);
        }
    }

    internal int MaxImportFiles => MaxFiles;

    internal long MaxImportFileBytes => options.MaxDownloadBytes;
}

/// <summary>
/// An import of agent packages in progress: the release files (<c>SHA256SUMS.txt</c>, optionally <c>SHA256SUMS.txt.sig</c>, and the
/// <c>contextindex-agent-*</c> packages) are written to a staging folder, then verified together; nothing is offered before
/// <see cref="CompleteAsync"/> succeeded. Disposing an import that was not completed deletes its files.
/// </summary>
public sealed class AgentPackageImport : IAsyncDisposable
{
    private readonly ClientAgentPackageService service;
    private readonly string staging;
    private readonly List<string> names = [];
    private bool completed;

    internal AgentPackageImport(ClientAgentPackageService service, string staging)
    {
        this.service = service;
        this.staging = staging;
    }

    /// <summary>Adds one file (its plain file name; other names are refused).</summary>
    public async Task AddAsync(string? fileName, Stream content, CancellationToken cancellationToken)
    {
        var name = Path.GetFileName(fileName ?? "");
        if (name.Length == 0 || name != fileName || (ClientAgentPackageService.Parse(name) is null && name is not ClientAgentPackageService.ChecksumsFileName
                and not ReleaseSignature.FileName))
            throw new AgentPackageException(400, ServiceMessages.Format(ServiceMessages.AgentPackagesImportUnknownFile, fileName));
        if (names.Contains(name, StringComparer.Ordinal) || names.Count >= service.MaxImportFiles)
            throw new AgentPackageException(400, ServiceMessages.Format(ServiceMessages.AgentPackagesImportUnknownFile, fileName));
        var limit = name is ReleaseSignature.FileName ? ReleaseSignature.MaxSignatureBytes : service.MaxImportFileBytes;
        await using (var file = new FileStream(Path.Combine(staging, name), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
        {
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                total += read;
                if (total > limit) throw new AgentPackageException(400, ServiceMessages.Format(ServiceMessages.AgentPackagesTooLarge, name, limit));
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }
        names.Add(name);
    }

    public async Task<AgentPackageMirror> CompleteAsync(string actor, string? actorId, CancellationToken cancellationToken)
    {
        completed = true;
        return await service.CompleteImportAsync(staging, names, actor, actorId, cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        if (!completed) service.TryDeleteDirectory(staging);
        return ValueTask.CompletedTask;
    }
}
