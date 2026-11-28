using System.Security.Cryptography;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>
/// Downloads the plugin package of exactly this ContextIndex version from the cloud store and installs it (contract §11): the package listed by
/// the signed catalog of this version, a download session (<c>POST /api/v1/downloads/sessions</c> with an <c>Idempotency-Key</c> and
/// <c>ContextIndex-Version</c>), its parts fetched directly from the storage links (HTTPS, no redirects) and each checked against the size and
/// SHA-256 of the session and of the signed catalog, then installed like an upload (publisher signature, version lockstep, approval before it
/// runs). Incompatible plugins are never downloaded. Every attempt is audited (<c>cloud.package.installed</c>) and counted.
/// </summary>
public sealed class CloudPackageDownloads(ContextIndexDbContext db, CloudStateStore store, CloudClient client, ContextIndexOptions options, IHttpClientFactory http,
    PluginPackageInstaller installer, PluginRuntime runtime, PluginTrustStore trust, IAuditLog audit, ILogger<CloudPackageDownloads> logger,
    FreePluginTermsStore? terms = null, FeatureUsageCounters? usage = null)
{
    /// <summary>The HTTP client of the part downloads (pre-signed storage links; no redirects).</summary>
    public const string HttpClientName = "contextindex-cloud-download";

    /// <summary>Downloads and installs the package of <paramref name="pluginId"/> for this ContextIndex version. The plugin needs an approval to run.</summary>
    /// <param name="reason">Why (<c>store</c>: the store's download button; <c>host-version</c>: the matching version after a ContextIndex update).</param>
    public async Task<PluginInstallResult> InstallAsync(AccessScope scope, string pluginId, CloudPackageInstallRequest request, CancellationToken cancellationToken,
        string reason = "store")
    {
        PluginAccess.EnsureAdministrator(scope);
        if (!options.Commerce.Enabled) throw new CloudUnavailableException(ServiceMessages.CloudDisabled);
        var host = CloudClient.HostVersion;
        var catalog = await store.ReadCatalogAsync(db, cancellationToken);
        var id = pluginId?.Trim() ?? "";
        var plugin = (catalog.HostVersion == host ? catalog.Plugins : []).FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal))
                     ?? throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudPluginNotListed, CloudService.Clip(id, 100), host));
        var name = plugin.Name ?? id;
        // Listed, but blocked when not compatible: the same reason as the store's label.
        await CloudService.EnsureCompatibleAsync(audit, usage, scope, plugin, "cloud download", cancellationToken);
        var package = plugin.Package;
        if (package?.ArtifactId is not { Length: > 0 and <= 200 } artifactId)
            throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudPackageMissing, name, host));
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        var token = store.Unprotect(state.ProtectedToken) ?? throw ValidationException.For("cloud", ServiceMessages.CloudNotLinked);
        // A free plugin that may become paid: the terms confirmed now, or the current terms accepted for this plugin before (an update).
        var acceptedTerms = request.AcceptFreeTerms ? request.TermsVersion
            : terms?.Latest(id) is { TermsVersion: var earlier } && earlier == FreePluginTerms.Version ? earlier : null;
        var target = $"{id} {package.Version ?? plugin.Version}";

        var session = await client.PostAsync<CloudDownloadSession>("api/v1/downloads/sessions", new CloudDownloadSessionRequest(artifactId), token, cancellationToken,
            idempotencyKey: "pkg-" + Guid.NewGuid().ToString("N"), versioned: true);
        if (!session.Succeeded || session.Value?.Parts is not { Count: > 0 } parts)
        {
            var message = session.Succeeded ? ServiceMessages.Format(ServiceMessages.CloudInvalidAnswer, session.Host) : SessionFailure(session, name, host);
            await FailAsync(scope, target, $"{reason}: download session refused ({session.Code}): {message}", cancellationToken);
            throw ValidationException.For("pluginId", message);
        }

        var policy = await trust.GetPolicyAsync(cancellationToken);
        var maxBytes = policy.MaxPackageSizeMegabytes * 1024L * 1024;
        var staging = Path.Combine(runtime.PluginsDirectory, PluginPackageInstaller.StagingFolder);
        Directory.CreateDirectory(staging);
        var file = Path.Combine(staging, "cloud-" + Guid.NewGuid().ToString("N") + ".cipkg");
        try
        {
            long total;
            try
            {
                total = await DownloadPartsAsync(parts, package, file, maxBytes, cancellationToken);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or IOException)
            {
                var damaged = ex is InvalidDataException { Data.Count: > 0 };
                var message = damaged
                    ? ServiceMessages.Format(ServiceMessages.CloudPackageDamaged, name)
                    : ServiceMessages.Format(ServiceMessages.CloudPackageDownloadFailed, name, CloudService.Clip(ex.Message, 200));
                await FailAsync(scope, target, $"{reason}: session {session.Value.SessionId}: {message}", cancellationToken);
                throw ValidationException.For("pluginId", message);
            }
            PluginInstallResult result;
            await using (var stream = File.OpenRead(file))
            {
                try
                {
                    result = await installer.InstallAsync(scope, stream, $"{id}-{package.Version ?? host}.cipkg", allowUnverifiedOverride: false, cancellationToken,
                        acceptedTerms, source: "cloud");
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    await FailAsync(scope, target, $"{reason}: install failed: {CloudService.Clip(ex.Message, 500)}", cancellationToken);
                    throw;
                }
            }
            await PluginAccess.AuditAsync(audit, scope, "cloud.package.installed", target, true,
                $"{reason}: {result.Outcome}" + (result.PreviousVersion is { } previous && previous != result.Version ? $" {previous} → {result.Version}" : $" {result.Version}") +
                $" for ContextIndex {host}; artifact {artifactId}, session {session.Value.SessionId}, {total} bytes in {parts.Count} part(s), verified against catalog " +
                $"{catalog.CatalogVersion}; awaiting approval", cancellationToken);
            Count("commerce.package.installed");
            return result;
        }
        finally
        {
            try { if (File.Exists(file)) File.Delete(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Downloads the parts in order into <paramref name="file"/>; each must have the session's and the catalog's size and SHA-256.</summary>
    private async Task<long> DownloadPartsAsync(IReadOnlyList<CloudDownloadPart> parts, CloudCatalogPackage package, string file, long maxBytes,
        CancellationToken cancellationToken)
    {
        var ordered = parts.OrderBy(p => p.Index).ToList();
        if (ordered.Select(p => p.Index).Distinct().Count() != ordered.Count || ordered[0].Index != 0 || ordered[^1].Index != ordered.Count - 1)
            throw Damaged("The download session lists its parts out of order.");
        if (package.Parts is { Count: > 0 } expected && expected.Count != ordered.Count) throw Damaged("The session's parts differ from the signed catalog.");
        var downloads = http.CreateClient(HttpClientName);
        long total = 0;
        await using var target = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        foreach (var part in ordered)
        {
            var catalogPart = package.Parts is { Count: > 0 } list ? list[part.Index] : null;
            var sha = part.Sha256?.ToLowerInvariant();
            if (sha is not { Length: 64 } || (catalogPart?.Sha256 is { } signed && !string.Equals(signed, sha, StringComparison.OrdinalIgnoreCase))
                || (catalogPart is not null && catalogPart.Size != part.Size))
                throw Damaged("The session's part differs from the signed catalog.");
            if (!Uri.TryCreate(part.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException("A download link is not HTTPS.");
            if (total + part.Size > maxBytes) throw new InvalidDataException($"The package is larger than {maxBytes / (1024 * 1024)} MB.");
            using var response = await downloads.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[81920];
            long read = 0;
            int count;
            while ((count = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                read += count;
                if (read > part.Size) throw Damaged("A part is larger than announced.");
                hash.AppendData(buffer, 0, count);
                await target.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
            }
            if (read != part.Size || !string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), sha, StringComparison.Ordinal))
                throw Damaged("A part does not match its size or SHA-256.");
            total += read;
        }
        return total;
    }

    /// <summary>A part that does not match: reported as a damaged package (<see cref="ServiceMessages.CloudPackageDamaged"/>).</summary>
    private static InvalidDataException Damaged(string detail)
    {
        var exception = new InvalidDataException(detail);
        exception.Data["damaged"] = true;
        return exception;
    }

    private static string SessionFailure(CloudResult<CloudDownloadSession> result, string name, string host) => result.Problem?.Code switch
    {
        "version-mismatch" => ServiceMessages.Format(ServiceMessages.CloudPackageVersionMismatch, name, host, CloudService.Clip(result.Problem.Text("packageVersion"), 64) ?? "?"),
        "not-entitled" => ServiceMessages.Format(ServiceMessages.CloudPackageNotEntitled, name),
        "quota-exceeded" => ServiceMessages.Format(ServiceMessages.CloudPackageQuotaExceeded, $"{result.Problem.Number("neededBytes") ?? 0} bytes"),
        _ => CloudService.FailureMessage(result),
    };

    private async Task FailAsync(AccessScope scope, string target, string details, CancellationToken cancellationToken)
    {
        logger.LogWarning("Installing {Plugin} from the ContextIndex Cloud failed: {Details}", target, details);
        await PluginAccess.AuditAsync(audit, scope, "cloud.package.installed", target, false, details, cancellationToken);
        Count("commerce.package.failed");
    }

    private void Count(string name) => usage?.Count(FeatureUsageKeys.Feature, name);
}
