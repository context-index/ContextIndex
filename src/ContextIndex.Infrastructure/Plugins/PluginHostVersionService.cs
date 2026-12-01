// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>An installed first-party plugin and the version of it that matches this ContextIndex.</summary>
/// <param name="BuiltForHostVersion">The ContextIndex version its package was built for (manifest <c>hostVersion</c>), null when the package does not say.</param>
/// <param name="Matches">Built for exactly this ContextIndex version.</param>
/// <param name="AvailableVersion">The version the cloud store offers for this ContextIndex (its verified catalog of this version), null when none.</param>
/// <param name="CanUpdate">The matching version can be downloaded now (cloud on, linked, offered, compatible).</param>
/// <param name="Problem">Why it cannot be downloaded now, null when it can (or when it already matches).</param>
public sealed record PluginHostVersionItem(string PluginId, string? Name, string? InstalledVersion, string? BuiltForHostVersion, bool Matches, string? AvailableVersion,
    long? SizeBytes, bool CanUpdate, string? Problem, PluginCompatibilityInfo Compatibility);

/// <summary>The version lockstep of the installed first-party plugins (the flags after a ContextIndex update).</summary>
/// <param name="MismatchCount">Installed first-party plugins built for another ContextIndex version.</param>
public sealed record PluginHostVersionStatus(string HostVersion, bool CloudEnabled, bool Linked, string? CatalogVersion, int MismatchCount,
    IReadOnlyList<PluginHostVersionItem> Plugins);

/// <summary>Download the matching versions.</summary>
/// <param name="Consent">The administrator agreed to download the listed packages from the ContextIndex Cloud (required).</param>
/// <param name="PluginIds">Only these plugins (null or empty: every installed first-party plugin that does not match).</param>
/// <param name="AcceptFreeTerms">The free-plugin terms confirmed (for free plugins that may become paid whose current terms were not accepted before).</param>
public sealed record PluginHostVersionUpdateRequest(bool Consent, IReadOnlyList<string>? PluginIds = null, bool AcceptFreeTerms = false, string? TermsVersion = null);

/// <param name="Outcome"><c>updated</c>, <c>installed</c>, <c>unchanged</c> or <c>failed</c>.</param>
public sealed record PluginHostVersionUpdateItem(string PluginId, string? FromVersion, string? ToVersion, string Outcome, string Message);

public sealed record PluginHostVersionUpdateResult(string HostVersion, int Updated, int Failed, IReadOnlyList<PluginHostVersionUpdateItem> Items);

/// <summary>
/// First-party plugins are released with every ContextIndex version under that same version. After ContextIndex is updated, the installed
/// first-party plugins built for the previous version are flagged here, the matching versions of the cloud store (the signed catalog of exactly
/// this version) are offered, and an administrator downloads them with an explicit consent. The downloaded packages are installed like uploads
/// and need an approval to run (an update keeps the running version until then). Audited (<c>plugin.host-version.updated</c> and one
/// <c>cloud.package.installed</c> per package) and counted.
/// </summary>
public sealed class PluginHostVersionService(PluginAdministrationService plugins, CloudStateStore store, ContextIndexDbContext db, ContextIndexOptions options,
    CloudPackageDownloads downloads, IAuditLog audit, FeatureUsageCounters? usage = null)
{
    /// <summary>The installed first-party plugins with their verdict and the matching version the store offers (no request to the cloud).</summary>
    public async Task<PluginHostVersionStatus> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var host = PluginCompatibility.CurrentHostVersion;
        var overview = await plugins.GetOverviewAsync(scope, cancellationToken);
        var cloud = options.Commerce.Enabled;
        CloudCatalogState? catalog = null;
        var linked = false;
        if (cloud)
        {
            catalog = await store.ReadCatalogAsync(db, cancellationToken);
            linked = (await store.ReadConnectionAsync(db, cancellationToken)).Linked;
        }
        var offered = catalog is not null && catalog.HostVersion == CloudClient.HostVersion ? catalog.Plugins : [];
        var items = overview.Plugins.Where(p => p.Compatibility is not null && p.FileOnDisk)
            .GroupBy(p => p.PluginId ?? p.ExpectedPluginId, StringComparer.Ordinal)
            .Select(g => g.First())
            .Select(p =>
            {
                var id = p.PluginId ?? p.ExpectedPluginId;
                var entry = offered.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.Ordinal));
                var entryCompatibility = entry is null ? null : CloudService.CompatibilityOf(entry);
                var available = entry is not null && entryCompatibility!.Compatible && entry.Package?.ArtifactId is { Length: > 0 }
                    ? entry.Package.Version ?? entry.Version : null;
                var verdict = PluginCompatibility.FirstParty(p.Compatibility!.RequiredVersion, available, host);
                var problem = verdict.Compatible ? null
                    : !cloud ? ServiceMessages.CloudDisabled
                    : available is null ? verdict.Message
                    : !linked ? ServiceMessages.CloudNotLinked
                    : null;
                return new PluginHostVersionItem(id, p.DisplayName, p.Version, p.Compatibility.RequiredVersion, verdict.Compatible, available,
                    entry?.Package?.SizeBytes is > 0 ? entry.Package.SizeBytes : null, !verdict.Compatible && problem is null, problem, verdict);
            })
            .OrderBy(i => i.Matches).ThenBy(i => i.PluginId, StringComparer.Ordinal)
            .ToList();
        return new PluginHostVersionStatus(host, cloud, linked, catalog is not null && catalog.HostVersion == CloudClient.HostVersion ? catalog.CatalogVersion : null,
            items.Count(i => !i.Matches), items);
    }

    /// <summary>
    /// Downloads and installs the matching versions (all flagged plugins, or <see cref="PluginHostVersionUpdateRequest.PluginIds"/>) after the
    /// administrator's consent. Each plugin is handled on its own: a failure does not stop the others.
    /// </summary>
    public async Task<PluginHostVersionUpdateResult> UpdateAsync(AccessScope scope, PluginHostVersionUpdateRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (!request.Consent) throw ValidationException.For("consent", ServiceMessages.PluginHostVersionConsentRequired);
        var status = await GetAsync(scope, cancellationToken);
        var wanted = request.PluginIds is { Count: > 0 } ids ? ids.Select(i => i.Trim()).ToHashSet(StringComparer.Ordinal) : null;
        var candidates = status.Plugins.Where(p => !p.Matches && (wanted is null || wanted.Contains(p.PluginId))).ToList();
        if (wanted is not null && wanted.FirstOrDefault(w => status.Plugins.All(p => p.PluginId != w)) is { } unknown)
            throw new NotFoundException($"No installed first-party plugin has the id '{CloudService.Clip(unknown, 100)}'.");
        if (candidates.Count == 0) throw ValidationException.For("pluginIds", ServiceMessages.Format(ServiceMessages.PluginHostVersionNothingToUpdate, status.HostVersion));

        var results = new List<PluginHostVersionUpdateItem>();
        foreach (var plugin in candidates)
        {
            if (!plugin.CanUpdate)
            {
                results.Add(new PluginHostVersionUpdateItem(plugin.PluginId, plugin.InstalledVersion, plugin.AvailableVersion, "failed", plugin.Problem ?? plugin.Compatibility.Message ?? ""));
                continue;
            }
            try
            {
                var installed = await downloads.InstallAsync(scope, plugin.PluginId, new CloudPackageInstallRequest(request.AcceptFreeTerms, request.TermsVersion), cancellationToken,
                    reason: "host-version");
                results.Add(new PluginHostVersionUpdateItem(plugin.PluginId, plugin.InstalledVersion, installed.Version, installed.Outcome, installed.Message));
            }
            catch (Exception ex) when (ex is ValidationException or InvalidOperationException or NotFoundException)
            {
                var message = ex is ValidationException validation ? string.Join(" ", validation.Errors.SelectMany(e => e.Value)) : ex.Message;
                results.Add(new PluginHostVersionUpdateItem(plugin.PluginId, plugin.InstalledVersion, plugin.AvailableVersion, "failed", message));
            }
        }
        var updated = results.Count(r => r.Outcome != "failed");
        var failed = results.Count - updated;
        await PluginAccess.AuditAsync(audit, scope, "plugin.host-version.updated", $"ContextIndex {status.HostVersion}", failed == 0,
            $"consent given by {scope.DisplayName}; " + string.Join("; ", results.Select(r => $"{r.PluginId} {r.FromVersion ?? "?"} → {r.ToVersion ?? "?"}: {r.Outcome}" +
                (r.Outcome == "failed" ? " (" + CloudService.Clip(r.Message, 200) + ")" : ""))), cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, "plugin-host-version.update." + (failed == 0 ? "ok" : updated == 0 ? "failed" : "partial"));
        return new PluginHostVersionUpdateResult(status.HostVersion, updated, failed, results);
    }
}
