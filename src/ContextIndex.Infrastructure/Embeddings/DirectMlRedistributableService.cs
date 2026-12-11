// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>The DirectML redistributable installed by ContextIndex into the data directory (<c>native/directml/&lt;version&gt;/install.json</c>).</summary>
public sealed record DirectMlInstallation
{
    public required string PackageId { get; init; }
    public required string PackageVersion { get; init; }
    /// <summary>The package folder the DLL came from (<c>x64-win</c>, <c>arm64-win</c>).</summary>
    public required string Architecture { get; init; }
    /// <summary>The verified SHA-512 of the package (Base64, as the NuGet catalog lists it).</summary>
    public required string PackageSha512 { get; init; }
    /// <summary>The SHA-256 (hex) of the licence text that was shown and accepted.</summary>
    public required string LicenseSha256 { get; init; }
    public DateTimeOffset InstalledAt { get; init; }
    public string InstalledBy { get; init; } = "";
    public string? Path { get; init; }
    /// <summary>Removed, but loaded by this process: the files are deleted at the next start.</summary>
    public bool RemovalPending { get; init; }
}

/// <summary>Whether GPU embeddings need the DirectML redistributable here, and what is installed (part of the hardware overview).</summary>
public sealed record DirectMlStatus
{
    /// <summary>The DirectML library used (or to be used).</summary>
    public DirectMlLibrary? Library { get; init; }
    /// <summary>The DirectML of this Windows is missing or too old: GPU embeddings need Windows 11 or the redistributable.</summary>
    public bool Needed { get; init; }
    /// <summary>The redistributable can be installed now (needed, not installed, a package for this architecture, an install feed).</summary>
    public bool CanInstall { get; init; }
    public DirectMlInstallation? Installed { get; init; }
    /// <summary>A verified download waits for its licence to be accepted.</summary>
    public bool Downloaded { get; init; }
    /// <summary>A change takes effect only after a restart (another DirectML is loaded already, or a removal is pending).</summary>
    public bool RestartRequired { get; init; }
    public string PackageId { get; init; } = DirectMlRuntime.PackageId;
    public string PackageVersion { get; init; } = DirectMlRuntime.PackageVersion;
    /// <summary>The package's size on nuget.org (it also contains builds for other platforms; about 18 MB stay on disk).</summary>
    public long DownloadBytes { get; init; } = DirectMlRedistributable.PackageBytes;
    public string LicenseUrl { get; init; } = DirectMlRuntime.LicenseUrl;
    public string Minimum { get; init; } = DirectMlRuntime.MinimumVersion.ToString(3);
}

/// <summary>A verified download of the redistributable: its licence (from the package) to show and accept before installing.</summary>
public sealed record DirectMlDownload
{
    public required string PackageId { get; init; }
    public required string PackageVersion { get; init; }
    public long Bytes { get; init; }
    public required string PackageSha512 { get; init; }
    public required string LicenseText { get; init; }
    /// <summary>The SHA-256 (hex) of <see cref="LicenseText"/>: the install request repeats it to accept exactly this licence.</summary>
    public required string LicenseSha256 { get; init; }
}

/// <summary>Installs the downloaded redistributable after its licence was accepted.</summary>
/// <param name="LicenseAccepted">The administrator accepted the licence.</param>
/// <param name="LicenseSha256">The <see cref="DirectMlDownload.LicenseSha256"/> of the licence that was shown.</param>
public sealed record InstallDirectMlRequest(bool LicenseAccepted, string? LicenseSha256);

/// <summary>The outcome of an install or removal.</summary>
public sealed record DirectMlChangeResult
{
    public bool Changed { get; init; }
    /// <summary>The change takes effect after a restart (another DirectML is loaded already, or the installed one is in use).</summary>
    public bool RestartRequired { get; init; }
    public required DirectMlStatus Status { get; init; }
}

/// <summary>The files of the redistributable in the data directory (static: the detector loads it before anything else uses DirectML).</summary>
public static class DirectMlRedistributable
{
    /// <summary>The size of microsoft.ai.directml.1.15.4.nupkg on nuget.org.</summary>
    public const long PackageBytes = 202_292_617;
    /// <summary>The largest package accepted from a feed.</summary>
    public const long MaxPackageBytes = 512L << 20;
    public const string DefaultFeed = "https://api.nuget.org/v3/index.json";
    private const string ManifestName = "install.json";
    private const string PendingRemovalName = "remove-pending";
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string Root(string dataDirectory) => Path.Combine(dataDirectory, "native", "directml");

    public static string VersionDirectory(string dataDirectory) => Path.Combine(Root(dataDirectory), DirectMlRuntime.PackageVersion);

    public static string DownloadDirectory(string dataDirectory) => Path.Combine(Root(dataDirectory), "download");

    internal static string PendingRemovalMarker(string dataDirectory) => Path.Combine(Root(dataDirectory), PendingRemovalName);

    /// <summary>The installed DirectML.dll (with its manifest, not marked for removal), else null.</summary>
    public static string? InstalledDll(string dataDirectory)
    {
        var directory = VersionDirectory(dataDirectory);
        var dll = Path.Combine(directory, DirectMlRuntime.FileName);
        return File.Exists(dll) && File.Exists(Path.Combine(directory, ManifestName)) && !File.Exists(PendingRemovalMarker(dataDirectory)) ? dll : null;
    }

    public static DirectMlInstallation? ReadInstallation(string dataDirectory)
    {
        var directory = VersionDirectory(dataDirectory);
        var manifest = Path.Combine(directory, ManifestName);
        if (!File.Exists(manifest) || !File.Exists(Path.Combine(directory, DirectMlRuntime.FileName))) return null;
        try
        {
            var installation = JsonSerializer.Deserialize<DirectMlInstallation>(File.ReadAllText(manifest), Json);
            return installation is null ? null : installation with
            {
                Path = Path.Combine(directory, DirectMlRuntime.FileName), RemovalPending = File.Exists(PendingRemovalMarker(dataDirectory)),
            };
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static void WriteInstallation(string directory, DirectMlInstallation installation) =>
        File.WriteAllText(Path.Combine(directory, ManifestName), JsonSerializer.Serialize(installation with { Path = null, RemovalPending = false }, Json));

    /// <summary>Deletes a redistributable that was removed while it was loaded (at the start, before anything loads it).</summary>
    public static void ApplyPendingRemoval(string dataDirectory, ILogger? logger = null)
    {
        var marker = PendingRemovalMarker(dataDirectory);
        if (!File.Exists(marker)) return;
        try
        {
            var directory = VersionDirectory(dataDirectory);
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            File.Delete(marker);
            logger?.LogInformation("The DirectML redistributable was removed ({Directory}).", directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(ex, "The DirectML redistributable could not be removed; it is not used.");
        }
    }

    /// <summary>Whether the redistributable is needed and can be installed (pure).</summary>
    public static DirectMlStatus Status(EmbeddingHardwareEnvironment environment, string dataDirectory, Architecture architecture, bool feedConfigured)
    {
        var installed = ReadInstallation(dataDirectory);
        var needed = environment.GpuUnsupported == EmbeddingHardwareReasons.DirectMlOutdated;
        var downloaded = File.Exists(Path.Combine(DownloadDirectory(dataDirectory), DirectMlDownloader.PackageFileName))
                         && File.Exists(Path.Combine(DownloadDirectory(dataDirectory), DirectMlDownloader.DownloadManifestName));
        var library = environment.DirectMl;
        // Installed, but another DirectML (the one of Windows) is loaded already, or the installed one is removed but still loaded.
        var restart = installed is { RemovalPending: true }
                      || (installed is not null && library is { Loaded: true } && library.Source != DirectMlSource.Installed);
        return new DirectMlStatus
        {
            Library = library, Needed = needed, Installed = installed, Downloaded = downloaded, RestartRequired = restart,
            CanInstall = needed && installed is null && feedConfigured && DirectMlRuntime.PackageFolder(architecture) is not null,
        };
    }
}

/// <summary>
/// Downloads the official DirectML redistributable (<c>Microsoft.AI.DirectML</c>) from a NuGet v3 feed (nuget.org by default,
/// <c>ContextIndex:Embeddings:DirectMlFeed</c>): the package's SHA-512 comes from the feed's catalog (on nuget.org it must also equal the
/// pinned hash of the version ONNX Runtime is built against), the download is hashed while it is written and deleted when it does not match.
/// </summary>
public sealed class DirectMlDownloader(HttpClient http)
{
    public const string PackageFileName = "microsoft.ai.directml.1.15.4.nupkg";
    internal const string DownloadManifestName = "download.json";
    private const int MaxJsonBytes = 4 << 20;
    private const int MaxLicenseBytes = 512 << 10;
    /// <summary>The largest DirectML.dll extracted (18.5 MB in 1.15.4).</summary>
    private const long MaxDllBytes = 128L << 20;

    /// <summary>The verified package's licence and hashes; the package is kept in <paramref name="directory"/> until it is installed or discarded.</summary>
    public async Task<DirectMlDownload> DownloadAsync(string feed, string directory, string architectureFolder, CancellationToken cancellationToken)
    {
        var id = DirectMlRuntime.PackageId.ToLowerInvariant();
        var version = DirectMlRuntime.PackageVersion.ToLowerInvariant();
        var index = await GetJsonAsync(new Uri(feed), cancellationToken);
        var resources = index["resources"]?.AsArray() ?? throw new InvalidDataException("the feed has no service index");
        string? Resource(Func<string, bool> type) => resources.Select(r => (Type: r?["@type"]?.GetValue<string>() ?? "", Id: r?["@id"]?.GetValue<string>()))
            .Where(r => type(r.Type)).Select(r => r.Id).FirstOrDefault(i => i is not null);
        var packages = Resource(t => t == "PackageBaseAddress/3.0.0") ?? throw new InvalidDataException("the feed has no package content resource");
        var registrations = Resource(t => t == "RegistrationsBaseUrl") ?? Resource(t => t.StartsWith("RegistrationsBaseUrl", StringComparison.Ordinal))
                            ?? throw new InvalidDataException("the feed has no registration resource");
        var leaf = await GetJsonAsync(new Uri($"{registrations.TrimEnd('/')}/{id}/{version}.json"), cancellationToken);
        var catalogUrl = leaf["catalogEntry"] switch
        {
            JsonValue value => value.GetValue<string>(),
            JsonObject entry => entry["@id"]?.GetValue<string>(),
            _ => null,
        } ?? throw new InvalidDataException("the feed lists no catalog entry for the package");
        var catalog = await GetJsonAsync(new Uri(catalogUrl), cancellationToken);
        if (!string.Equals(catalog["packageHashAlgorithm"]?.GetValue<string>(), "SHA512", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("the catalog lists no SHA-512 of the package");
        var expected = catalog["packageHash"]?.GetValue<string>() ?? throw new InvalidDataException("the catalog lists no SHA-512 of the package");
        if (string.Equals(new Uri(feed).Host, "api.nuget.org", StringComparison.OrdinalIgnoreCase) && expected != DirectMlRuntime.PackageSha512)
            throw new InvalidDataException("the catalog's SHA-512 differs from the one ContextIndex expects for this version");
        var declared = catalog["packageSize"]?.GetValue<long>();
        if (declared is > DirectMlRedistributable.MaxPackageBytes) throw new InvalidDataException("the package is larger than expected");

        Directory.CreateDirectory(directory);
        var target = Path.Combine(directory, PackageFileName);
        var partial = target + ".partial";
        var url = RequireHttps(new Uri($"{packages.TrimEnd('/')}/{id}/{version}/{id}.{version}.nupkg"));
        long bytes = 0;
        string actual;
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var file = new FileStream(partial, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true))
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
                var buffer = new byte[1 << 16];
                int read;
                while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    bytes += read;
                    if (bytes > DirectMlRedistributable.MaxPackageBytes) throw new InvalidDataException("the package is larger than expected");
                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
                actual = Convert.ToBase64String(hash.GetHashAndReset());
            }
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(actual), Encoding.ASCII.GetBytes(expected)))
                throw new DirectMlVerificationException();
            File.Move(partial, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(partial)) File.Delete(partial);
        }
        try
        {
            var license = ReadPackage(target, architectureFolder);
            var download = new DirectMlDownload
            {
                PackageId = DirectMlRuntime.PackageId, PackageVersion = DirectMlRuntime.PackageVersion, Bytes = bytes, PackageSha512 = actual,
                LicenseText = license, LicenseSha256 = Sha256(license),
            };
            await File.WriteAllTextAsync(Path.Combine(directory, DownloadManifestName), JsonSerializer.Serialize(download with { LicenseText = "" }, DirectMlRedistributable.Json), cancellationToken);
            return download;
        }
        catch
        {
            File.Delete(target);
            throw;
        }
    }

    /// <summary>The licence text of a downloaded package; checks that it contains the DLL of <paramref name="architectureFolder"/>.</summary>
    internal static string ReadPackage(string package, string architectureFolder)
    {
        using var zip = ZipFile.OpenRead(package);
        if (zip.GetEntry($"bin/{architectureFolder}/{DirectMlRuntime.FileName}") is not { } dll)
            throw new InvalidDataException($"the package has no {DirectMlRuntime.FileName} for {architectureFolder}");
        if (dll.Length > MaxDllBytes) throw new InvalidDataException($"{DirectMlRuntime.FileName} is larger than expected");
        var entry = zip.GetEntry(LicenseFile(zip)) ?? throw new InvalidDataException("the package has no licence file");
        if (entry.Length > MaxLicenseBytes) throw new InvalidDataException("the licence file is larger than expected");
        using var reader = new StreamReader(entry.Open(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>The licence file the nuspec names (<c>&lt;license type="file"&gt;</c>), else LICENSE.txt.</summary>
    private static string LicenseFile(ZipArchive zip)
    {
        var nuspec = zip.Entries.FirstOrDefault(e => !e.FullName.Contains('/') && e.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase));
        if (nuspec is not null && nuspec.Length < MaxLicenseBytes)
        {
            try
            {
                using var stream = nuspec.Open();
                var document = XDocument.Load(stream);
                var license = document.Descendants().FirstOrDefault(e => e.Name.LocalName == "license" && (string?)e.Attribute("type") == "file")?.Value.Trim();
                if (license is { Length: > 0 } && !license.Contains("..", StringComparison.Ordinal)) return license.Replace('\\', '/');
            }
            catch (System.Xml.XmlException)
            {
            }
        }
        return "LICENSE.txt";
    }

    public static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>The SHA-512 (Base64) of a file.</summary>
    public static async Task<string> Sha512Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToBase64String(await SHA512.HashDataAsync(stream, cancellationToken));
    }

    /// <summary>Feeds are read over HTTPS only (plain HTTP on loopback, a local mirror).</summary>
    private static Uri RequireHttps(Uri url) =>
        url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback) ? url : throw new InvalidDataException($"only HTTPS feeds are used ({url})");

    private async Task<JsonNode> GetJsonAsync(Uri url, CancellationToken cancellationToken)
    {
        RequireHttps(url);
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > MaxJsonBytes) throw new InvalidDataException($"{url} is larger than expected");
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (text.Length > MaxJsonBytes) throw new InvalidDataException($"{url} is larger than expected");
        return JsonNode.Parse(text) ?? throw new InvalidDataException($"{url} is empty");
    }
}

/// <summary>The downloaded package does not match the SHA-512 of the catalog.</summary>
public sealed class DirectMlVerificationException() : Exception("the package does not match the SHA-512 of the catalog");

/// <summary>
/// Installs and removes the DirectML redistributable for systems whose own DirectML is too old for ONNX Runtime (Windows 10, older Windows
/// 11 versions; <see cref="DirectMlRuntime.MinimumVersion"/>). Three steps, each audited: download (verified against the catalog's SHA-512;
/// the licence from the package is returned to be shown), install (only with the accepted licence's hash: the DLL of this architecture and the
/// licence are extracted into <c>&lt;data&gt;/native/directml/1.15.4</c> and loaded from there), remove (deleted; when it is loaded already, at the
/// next start). ContextIndex never ships DirectML itself.
/// </summary>
public sealed class DirectMlRedistributableService(
    IDataPaths paths, ContextIndexOptions options, IHttpClientFactory http, IAuditLog audit, EmbeddingHardwareProbe probe,
    ILogger<DirectMlRedistributableService> logger)
{
    public const string HttpClientName = "directml";
    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>The configured feed (<c>ContextIndex:Embeddings:DirectMlFeed</c>; empty: nuget.org, "off": no install offered).</summary>
    private string? Feed => options.Embeddings.DirectMlFeed is { Length: > 0 } feed
        ? feed.Equals("off", StringComparison.OrdinalIgnoreCase) ? null : feed
        : DirectMlRedistributable.DefaultFeed;

    public async Task<DirectMlStatus> GetStatusAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        return Status(await probe.GetAsync(false, cancellationToken));
    }

    private DirectMlStatus Status(EmbeddingHardwareEnvironment environment) =>
        DirectMlRedistributable.Status(environment, paths.DataDirectory, RuntimeInformation.ProcessArchitecture, Feed is not null);

    /// <summary>Downloads and verifies the package and returns its licence (audited <c>embedding-hardware.directml-downloaded</c>).</summary>
    public async Task<DirectMlDownload> DownloadAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var status = Status(await probe.GetAsync(true, cancellationToken));
            var architecture = Installable(status);
            var directory = DirectMlRedistributable.DownloadDirectory(paths.DataDirectory);
            if (await WaitingAsync(directory, architecture, cancellationToken) is { } waiting) return waiting;
            DirectMlDownload download;
            try
            {
                download = await new DirectMlDownloader(http.CreateClient(HttpClientName)).DownloadAsync(Feed!, directory, architecture, cancellationToken);
            }
            catch (DirectMlVerificationException)
            {
                await WriteAuditAsync(scope, "embedding-hardware.directml-downloaded", $"{Package}: SHA-512 mismatch, deleted", false, cancellationToken);
                throw Invalid(ServiceMessages.DirectMlVerificationFailed);
            }
            catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or IOException or JsonException or UnauthorizedAccessException
                                           or TaskCanceledException { CancellationToken.IsCancellationRequested: false } or UriFormatException)
            {
                logger.LogWarning(ex, "The DirectML redistributable could not be downloaded from {Feed}", Feed);
                await WriteAuditAsync(scope, "embedding-hardware.directml-downloaded", $"{Package} from {Feed}: {ex.Message}", false, cancellationToken);
                throw Invalid(ServiceMessages.Format(ServiceMessages.DirectMlDownloadFailed, ex.Message));
            }
            await WriteAuditAsync(scope, "embedding-hardware.directml-downloaded",
                $"{Package} from {Feed}: {download.Bytes:N0} bytes, SHA-512 verified against the catalog; licence shown (SHA-256 {download.LicenseSha256})", true, cancellationToken);
            return download;
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Installs the downloaded package after its licence was accepted (audited <c>embedding-hardware.directml-installed</c>).</summary>
    public async Task<DirectMlChangeResult> InstallAsync(AccessScope scope, InstallDirectMlRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (!request.LicenseAccepted || string.IsNullOrWhiteSpace(request.LicenseSha256)) throw Invalid(ServiceMessages.DirectMlLicenseNotAccepted);
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var status = Status(await probe.GetAsync(false, cancellationToken));
            var architecture = Installable(status);
            var downloads = DirectMlRedistributable.DownloadDirectory(paths.DataDirectory);
            var package = Path.Combine(downloads, DirectMlDownloader.PackageFileName);
            var manifest = Path.Combine(downloads, DirectMlDownloader.DownloadManifestName);
            if (!File.Exists(package) || !File.Exists(manifest)) throw Invalid(ServiceMessages.DirectMlNotDownloaded);
            var download = JsonSerializer.Deserialize<DirectMlDownload>(await File.ReadAllTextAsync(manifest, cancellationToken), DirectMlRedistributable.Json)
                           ?? throw Invalid(ServiceMessages.DirectMlNotDownloaded);
            // The package is checked again (it waited on disk) and the licence must be the one that was shown and accepted.
            if (await DirectMlDownloader.Sha512Async(package, cancellationToken) != download.PackageSha512)
            {
                Discard(downloads);
                throw Invalid(ServiceMessages.DirectMlVerificationFailed);
            }
            var license = DirectMlDownloader.ReadPackage(package, architecture);
            if (!string.Equals(DirectMlDownloader.Sha256(license), request.LicenseSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                throw Invalid(ServiceMessages.DirectMlLicenseNotAccepted);

            var target = DirectMlRedistributable.VersionDirectory(paths.DataDirectory);
            var staging = Path.Combine(DirectMlRedistributable.Root(paths.DataDirectory), $".install-{Guid.NewGuid():N}");
            var installation = new DirectMlInstallation
            {
                PackageId = DirectMlRuntime.PackageId, PackageVersion = DirectMlRuntime.PackageVersion, Architecture = architecture,
                PackageSha512 = download.PackageSha512, LicenseSha256 = download.LicenseSha256, InstalledAt = DateTimeOffset.UtcNow, InstalledBy = scope.DisplayName,
            };
            try
            {
                Directory.CreateDirectory(staging);
                using (var zip = ZipFile.OpenRead(package))
                {
                    // Fixed entry names and fixed target names: nothing else from the package reaches the disk.
                    zip.GetEntry($"bin/{architecture}/{DirectMlRuntime.FileName}")!.ExtractToFile(Path.Combine(staging, DirectMlRuntime.FileName));
                }
                await File.WriteAllTextAsync(Path.Combine(staging, "LICENSE.txt"), license, cancellationToken);
                DirectMlRedistributable.WriteInstallation(staging, installation);
                if (Directory.Exists(target)) Directory.Delete(target, recursive: true);
                File.Delete(DirectMlRedistributable.PendingRemovalMarker(paths.DataDirectory));
                Directory.Move(staging, target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
                await WriteAuditAsync(scope, "embedding-hardware.directml-installed", $"{Package}: {ex.Message}", false, cancellationToken);
                throw Invalid(ServiceMessages.Format(ServiceMessages.DirectMlInstallFailed, ex.Message));
            }
            Discard(downloads);
            var dll = Path.Combine(target, DirectMlRuntime.FileName);
            string? loadError = null;
            var loaded = OperatingSystem.IsWindows() && EmbeddingGpuSupport.DirectMlProvider && DirectMlRuntime.TryLoadInstalled(dll, out loadError);
            // Used by this process only once it is loaded; otherwise from the next start on (the detector loads it first then).
            if (loaded) DirectMlRuntime.InstalledPath = dll;
            var environment = await probe.GetAsync(true, cancellationToken);
            var after = Status(environment);
            var restart = after.RestartRequired || (OperatingSystem.IsWindows() && EmbeddingGpuSupport.DirectMlProvider && !loaded);
            await WriteAuditAsync(scope, "embedding-hardware.directml-installed",
                $"{Package} ({architecture}, SHA-512 {download.PackageSha512[..16]}… verified against the catalog) into {target}; licence accepted (SHA-256 {download.LicenseSha256}); " +
                (restart ? $"takes effect after a restart{(loadError is null ? "" : $" ({loadError})")}" : "in use"), true, cancellationToken);
            return new DirectMlChangeResult { Changed = true, RestartRequired = restart, Status = after with { RestartRequired = restart } };
        }
        finally
        {
            Gate.Release();
        }
    }

    /// <summary>Removes the installed redistributable and a waiting download (audited <c>embedding-hardware.directml-removed</c>).</summary>
    public async Task<DirectMlChangeResult> RemoveAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        await Gate.WaitAsync(cancellationToken);
        try
        {
            var downloads = DirectMlRedistributable.DownloadDirectory(paths.DataDirectory);
            var hadDownload = Directory.Exists(downloads);
            var installed = DirectMlRedistributable.ReadInstallation(paths.DataDirectory);
            if (!hadDownload && (installed is null || installed.RemovalPending))
                return new DirectMlChangeResult { Status = Status(await probe.GetAsync(false, cancellationToken)), RestartRequired = installed is not null };
            Discard(downloads);
            var restart = false;
            if (installed?.Path is { } dll && !installed.RemovalPending)
            {
                var loaded = DirectMlRuntime.LoadedPath() is { } path && string.Equals(Path.GetFullPath(path), Path.GetFullPath(dll), StringComparison.OrdinalIgnoreCase);
                DirectMlRuntime.InstalledPath = null;
                if (loaded)
                {
                    // A loaded library cannot be unloaded from the process: it is deleted at the next start.
                    await File.WriteAllTextAsync(DirectMlRedistributable.PendingRemovalMarker(paths.DataDirectory), DateTimeOffset.UtcNow.ToString("O"), cancellationToken);
                    restart = true;
                }
                else
                {
                    Directory.Delete(DirectMlRedistributable.VersionDirectory(paths.DataDirectory), recursive: true);
                }
            }
            var after = Status(await probe.GetAsync(true, cancellationToken));
            var what = installed is null ? "the waiting download was deleted"
                : restart ? $"{Package} removed; it is in use and deleted at the next start"
                : $"{Package} removed from {DirectMlRedistributable.VersionDirectory(paths.DataDirectory)}";
            await WriteAuditAsync(scope, "embedding-hardware.directml-removed", what, true, cancellationToken);
            return new DirectMlChangeResult { Changed = true, RestartRequired = restart, Status = after with { RestartRequired = restart || after.RestartRequired } };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw Invalid(ServiceMessages.Format(ServiceMessages.DirectMlInstallFailed, ex.Message));
        }
        finally
        {
            Gate.Release();
        }
    }

    private static string Package => $"{DirectMlRuntime.PackageId} {DirectMlRuntime.PackageVersion}";

    /// <summary>A download that waits for its licence (still matching its hash): shown again without downloading again (nothing changes).</summary>
    private static async Task<DirectMlDownload?> WaitingAsync(string directory, string architecture, CancellationToken cancellationToken)
    {
        var package = Path.Combine(directory, DirectMlDownloader.PackageFileName);
        var manifest = Path.Combine(directory, DirectMlDownloader.DownloadManifestName);
        if (!File.Exists(package) || !File.Exists(manifest)) return null;
        try
        {
            var download = JsonSerializer.Deserialize<DirectMlDownload>(await File.ReadAllTextAsync(manifest, cancellationToken), DirectMlRedistributable.Json);
            if (download is null || await DirectMlDownloader.Sha512Async(package, cancellationToken) != download.PackageSha512) return null;
            var license = DirectMlDownloader.ReadPackage(package, architecture);
            return download with { LicenseText = license, LicenseSha256 = DirectMlDownloader.Sha256(license) };
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The package folder of this architecture when the redistributable may be installed now; else a validation error.</summary>
    private string Installable(DirectMlStatus status)
    {
        if (!status.Needed) throw Invalid(ServiceMessages.DirectMlNotNeeded);
        if (Feed is null) throw Invalid(ServiceMessages.Format(ServiceMessages.DirectMlDownloadFailed, "ContextIndex:Embeddings:DirectMlFeed is off"));
        return DirectMlRuntime.PackageFolder(RuntimeInformation.ProcessArchitecture) ?? throw Invalid(ServiceMessages.DirectMlUnsupportedArchitecture);
    }

    private static void Discard(string downloads)
    {
        if (Directory.Exists(downloads)) Directory.Delete(downloads, recursive: true);
    }

    private Task WriteAuditAsync(AccessScope scope, string action, string details, bool success, CancellationToken cancellationToken) =>
        audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = "directml", Success = success,
            Details = details.Length > 1000 ? details[..1000] : details,
        }, cancellationToken);

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.DirectMlAdminOnly);
    }

    private static ValidationException Invalid(string message) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { ["directml"] = [message] });
}
