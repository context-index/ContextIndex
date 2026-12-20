// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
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
/// the signed catalog of this version, fetched by the download manager (<see cref="CloudService.OpenDownloadAsync"/>: one session with an
/// <c>Idempotency-Key</c> and <c>ContextIndex-Version</c>, parts from the storage links with HTTP Range, each checked against its SHA-256), the
/// session's parts checked against the size and SHA-256 of the signed catalog, then installed like an upload (publisher signature, version
/// lockstep, approval before it runs). Incompatible plugins are never downloaded. Every attempt is audited (<c>cloud.package.installed</c>) and counted.
/// </summary>
public sealed class CloudPackageDownloads(ContextIndexDbContext db, CloudStateStore store, CloudService cloud, ContextIndexOptions options,
    PluginPackageInstaller installer, PluginTrustStore trust, IAuditLog audit, ILogger<CloudPackageDownloads> logger,
    FreePluginTermsStore? terms = null, FeatureUsageCounters? usage = null)
{
    /// <summary>The HTTP client of the part downloads: the download manager's (pre-signed storage links; no redirects).</summary>
    public const string HttpClientName = CloudDownloadManager.HttpClientName;

    /// <summary>Downloads and installs the package of <paramref name="pluginId"/> for this ContextIndex version. The plugin needs an approval to run.</summary>
    /// <param name="reason">Why (<c>store</c>: the store's download button; <c>host-version</c>: the matching version after a ContextIndex update).</param>
    public async Task<PluginInstallResult> InstallAsync(AccessScope scope, string pluginId, CloudPackageInstallRequest request, CancellationToken cancellationToken,
        string reason = "store")
    {
        PluginAccess.EnsureAdministrator(scope);
        if (!options.Commerce.Enabled) throw new CloudUnavailableException(ServiceMessages.CloudDisabled);
        var host = CloudClient.HostVersion;
        var catalog = await cloud.VisibleCatalogAsync(cancellationToken);
        var id = pluginId?.Trim() ?? "";
        var plugin = (catalog.HostVersion == host ? catalog.Plugins : []).FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.Ordinal))
                     ?? throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudPluginNotListed, CloudService.Clip(id, 100), host));
        var name = plugin.Name ?? id;
        // Listed, but blocked when not compatible: the same reason as the store's label.
        await CloudService.EnsureCompatibleAsync(audit, usage, scope, plugin, "cloud download", cancellationToken);
        var package = plugin.Package;
        if (package?.ArtifactId is not { Length: > 0 and <= 100 } artifactId)
            throw ValidationException.For("pluginId", ServiceMessages.Format(ServiceMessages.CloudPackageMissing, name, host));
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (store.Unprotect(state.ProtectedToken) is null) throw ValidationException.For("cloud", ServiceMessages.CloudNotLinked);
        // A free plugin with free-plugin terms: the terms confirmed now, or the current terms accepted for this plugin before (an update).
        var acceptedTerms = request.AcceptFreeTerms ? request.TermsVersion
            : terms?.Latest(id) is { TermsVersion: var earlier } && earlier == FreePluginTerms.Version ? earlier : null;
        var target = $"{id} {package.Version ?? plugin.Version}";

        // One download manager: the session (charged once), the parts with HTTP Range and their SHA-256, link renewal.
        var (download, refusal) = await cloud.OpenDownloadAsync(scope, artifactId, id, cancellationToken);
        if (download is null)
        {
            var message = refusal is null or { Succeeded: true } ? ServiceMessages.Format(ServiceMessages.CloudInvalidAnswer, refusal?.Host ?? "") : SessionFailure(refusal, name, host);
            await FailAsync(scope, target, $"{reason}: download session refused ({refusal?.Code}): {message}", cancellationToken);
            throw ValidationException.For("pluginId", message);
        }

        var policy = await trust.GetPolicyAsync(cancellationToken);
        var maxBytes = policy.MaxPackageSizeMegabytes * 1024L * 1024;
        string? problem = null;
        var damaged = false;
        if (!MatchesCatalog(download.Parts, package)) (problem, damaged) = ("the session's parts differ from the signed catalog", true);
        else if (download.TotalBytes > maxBytes) problem = $"The package is larger than {maxBytes / (1024 * 1024)} MB.";
        if (problem is not null)
        {
            await cloud.CancelDownloadAsync(scope, download.Id, cancellationToken);
            var message = damaged ? ServiceMessages.Format(ServiceMessages.CloudPackageDamaged, name)
                : ServiceMessages.Format(ServiceMessages.CloudPackageDownloadFailed, name, problem);
            await FailAsync(scope, target, $"{reason}: download {download.Id} (session {download.SessionId}): {problem}", cancellationToken);
            throw ValidationException.For("pluginId", message);
        }

        var (done, file) = await cloud.CompleteDownloadAsync(download.Id, cancellationToken);
        if (file is null)
        {
            var message = done.Damaged ? ServiceMessages.Format(ServiceMessages.CloudPackageDamaged, name)
                : ServiceMessages.Format(ServiceMessages.CloudPackageDownloadFailed, name, CloudService.Clip(done.Error ?? done.Status, 200));
            await FailAsync(scope, target, $"{reason}: download {download.Id} (session {download.SessionId}) {done.Status}: {message}", cancellationToken);
            throw ValidationException.For("pluginId", message);
        }

        PluginInstallResult result;
        await using (var stream = File.OpenRead(file))
        {
            try
            {
                result = await installer.InstallAsync(scope, stream, $"{id}-{package.Version ?? host}.cipkg", cancellationToken,
                    acceptedTerms, source: "cloud", testPackage: plugin.IsTest ? new(id, package.Version ?? host, artifactId) : null,
                    licenseTermsVersion: request.AcceptFreeTerms ? request.LicenseTermsVersion : null);
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                await FailAsync(scope, target, $"{reason}: install failed: {CloudService.Clip(ex.Message, 500)}", cancellationToken);
                throw;
            }
        }
        await cloud.MarkInstalledAsync(download.Id, cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "cloud.package.installed", target, true,
            $"{reason}: {result.Outcome}" + (result.PreviousVersion is { } previous && previous != result.Version ? $" {previous} → {result.Version}" : $" {result.Version}") +
            $" for ContextIndex {host}; artifact {artifactId}, download {download.Id}, session {done.SessionId}, {done.TotalBytes} bytes in {done.Parts.Count} part(s), " +
            $"verified against catalog {catalog.CatalogVersion}; awaiting approval", cancellationToken);
        Count("commerce.package.installed");
        return result;
    }

    /// <summary>Whether the session's parts are the signed catalog's (same count, sizes and SHA-256; a catalog without parts lists none to compare).</summary>
    private static bool MatchesCatalog(IReadOnlyList<CloudDownloadPartState> parts, CloudCatalogPackage package)
    {
        var ordered = parts.OrderBy(p => p.Index).ToList();
        if (ordered.Count == 0 || ordered.Select(p => p.Index).Distinct().Count() != ordered.Count || ordered[0].Index != 0 || ordered[^1].Index != ordered.Count - 1) return false;
        if (package.Parts is not { Count: > 0 } expected) return true;
        if (expected.Count != ordered.Count) return false;
        return ordered.Zip(expected).All(x => x.First.Size == x.Second.Size &&
                                             (x.Second.Sha256 is not { } signed || string.Equals(signed, x.First.Sha256, StringComparison.OrdinalIgnoreCase)));
    }

    private static string SessionFailure(CloudResult<CloudDownloadSessionWire> result, string name, string host) => result.Problem?.Code switch
    {
        CloudErrors.VersionMismatch => ServiceMessages.Format(ServiceMessages.CloudPackageVersionMismatch, name, host, CloudService.Clip(result.Problem.Text("packageVersion"), 64) ?? "?"),
        CloudErrors.NotEntitled => ServiceMessages.Format(ServiceMessages.CloudPackageNotEntitled, name),
        CloudErrors.QuotaExceeded => ServiceMessages.Format(ServiceMessages.CloudPackageQuotaExceeded, $"{result.Problem.Number("neededBytes") ?? 0} bytes"),
        _ => CloudService.FailureMessage(result),
    };

    private async Task FailAsync(AccessScope scope, string target, string details, CancellationToken cancellationToken)
    {
        logger.LogWarning("Installing {Plugin} from the ContextIndex Cloud failed: {Details}", LogText.OneLine(target), LogText.OneLine(details));
        await PluginAccess.AuditAsync(audit, scope, "cloud.package.installed", target, false, details, cancellationToken);
        Count("commerce.package.failed");
    }

    private void Count(string name) => usage?.Count(FeatureUsageKeys.Feature, name);
}
