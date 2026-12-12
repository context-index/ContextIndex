// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Projects;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>An installed first-party plugin, its state with this ContextIndex and the version released with this ContextIndex the store offers.</summary>
/// <param name="BuiltForHostVersion">The ContextIndex version its package was built for (manifest <c>hostVersion</c>), null when the package does not say.</param>
/// <param name="Matches">Compatible and tested with this ContextIndex version (built for it, or verified with it by the release job).</param>
/// <param name="AvailableVersion">The version the cloud store offers for this ContextIndex (its verified catalog of this version) when it differs
/// from the installed one, null when none.</param>
/// <param name="CanUpdate">The offered version can be downloaded now (cloud on, linked, offered, compatible). The update is offered, never forced.</param>
/// <param name="Problem">Why it cannot be downloaded now, null when it can (or when it is tested).</param>
/// <param name="Acknowledged">An administrator acknowledged that this untested version keeps running with this ContextIndex (audited).</param>
public sealed record PluginHostVersionItem(string PluginId, string? Name, string? InstalledVersion, string? BuiltForHostVersion, bool Matches, string? AvailableVersion,
    long? SizeBytes, bool CanUpdate, string? Problem, PluginCompatibilityInfo Compatibility, bool Acknowledged = false);

/// <summary>The installed first-party plugins and this ContextIndex version (the notice after a ContextIndex update).</summary>
/// <param name="MismatchCount">Installed first-party plugins that need attention: not compatible, or compatible but untested and not acknowledged.</param>
/// <param name="UntestedCount">Compatible but not tested with this version (they run; an update is recommended).</param>
/// <param name="IncompatibleCount">Not compatible (the plugin API they need is missing, or the signed catalog blocks their version).</param>
public sealed record PluginHostVersionStatus(string HostVersion, bool CloudEnabled, bool Linked, string? CatalogVersion, int MismatchCount,
    IReadOnlyList<PluginHostVersionItem> Plugins, int UntestedCount = 0, int IncompatibleCount = 0);

/// <summary>Download the versions released with this ContextIndex.</summary>
/// <param name="Consent">The administrator agreed to download the listed packages from the ContextIndex Cloud (required).</param>
/// <param name="PluginIds">Only these plugins (null or empty: every installed first-party plugin that is not tested with this version).</param>
/// <param name="AcceptFreeTerms">The free-plugin terms confirmed (for free plugins with free-plugin terms whose current terms were not accepted before).</param>
/// <param name="LicenseTermsVersion">The version of the ContextIndex Cloud's licence terms the free-plugin terms linked (recorded with the acceptance).</param>
public sealed record PluginHostVersionUpdateRequest(bool Consent, IReadOnlyList<string>? PluginIds = null, bool AcceptFreeTerms = false, string? TermsVersion = null,
    string? LicenseTermsVersion = null);

/// <param name="Outcome"><c>updated</c>, <c>installed</c>, <c>unchanged</c> or <c>failed</c>.</param>
public sealed record PluginHostVersionUpdateItem(string PluginId, string? FromVersion, string? ToVersion, string Outcome, string Message)
{
    /// <summary>A free plugin: the outcome of the request of its free licence (<see cref="PluginInstallResult.FreeLicense"/>); null for other plugins.</summary>
    public string? FreeLicense { get; init; }
}

public sealed record PluginHostVersionUpdateResult(string HostVersion, int Updated, int Failed, IReadOnlyList<PluginHostVersionUpdateItem> Items);

/// <summary>Keep running untested plugins with this ContextIndex (the acknowledgement hides the notice until the next ContextIndex or plugin version).</summary>
/// <param name="PluginIds">Only these plugins (null or empty: every untested plugin that is not acknowledged yet).</param>
public sealed record PluginUntestedAcknowledgeRequest(IReadOnlyList<string>? PluginIds = null);

/// <summary>The acknowledgements of untested plugins (document <c>extension-points.plugin-untested-acknowledgements</c>).</summary>
public sealed class PluginUntestedAcknowledgements
{
    public const string Document = "plugin-untested-acknowledgements";

    /// <summary>"&lt;plugin id&gt; &lt;plugin version&gt; &lt;ContextIndex version&gt;" → who acknowledged it and when.</summary>
    public Dictionary<string, string> Entries { get; set; } = new(StringComparer.Ordinal);

    public static string Key(string pluginId, string? pluginVersion, string hostVersion) => $"{pluginId} {pluginVersion ?? "?"} {hostVersion}";
}

/// <summary>
/// First-party plugins are released with every ContextIndex version under that same version, but an update of ContextIndex does not force a
/// plugin update: every installed first-party plugin keeps running while the plugin API it needs is present. Here each one shows its state
/// with this ContextIndex - compatible and tested (built for it, or verified with it by the release job, from the signed catalog), compatible
/// but untested (an update is recommended), or not compatible with the reason (plugin API missing, or the signed catalog revoked or withdrew
/// the version or raised the minimum version) - with the version the cloud store offers for this ContextIndex. An administrator downloads
/// the offered versions with an explicit consent, or acknowledges that the untested ones keep running. Audited
/// (<c>plugin.host-version.updated</c>, one <c>cloud.package.installed</c> per package, <c>plugin.compatibility.untested-acknowledged</c>) and counted.
/// </summary>
public sealed class PluginHostVersionService(PluginAdministrationService plugins, CloudStateStore store, ContextIndexDbContext db, ContextIndexOptions options,
    CloudPackageDownloads downloads, IAuditLog audit, Extensions.ExtensionStateStore? state = null, FeatureUsageCounters? usage = null)
{
    /// <summary>The installed first-party plugins with their state and the version the store offers for this ContextIndex (no request to the cloud).</summary>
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
        var acknowledged = state is null ? new PluginUntestedAcknowledgements()
            : await state.GetAsync<PluginUntestedAcknowledgements>(PluginUntestedAcknowledgements.Document, cancellationToken);
        var offered = catalog is not null && catalog.HostVersion == CloudClient.HostVersion ? catalog.Plugins : [];
        var items = overview.Plugins.Where(p => p.Compatibility is not null && p.FileOnDisk)
            .GroupBy(p => p.PluginId ?? p.ExpectedPluginId, StringComparer.Ordinal)
            .Select(g => g.First())
            .Select(p =>
            {
                var id = p.PluginId ?? p.ExpectedPluginId;
                var entry = offered.FirstOrDefault(o => string.Equals(o.Id, id, StringComparison.Ordinal));
                var entryCompatibility = entry is null ? null : CloudService.CompatibilityOf(entry);
                var entryVersion = entry?.Package?.Version ?? entry?.Version;
                var available = entry is not null && entryCompatibility!.Compatible && entry.Package?.ArtifactId is { Length: > 0 } && entryVersion != p.Version
                    ? entryVersion : null;
                var verdict = p.Compatibility! with { MatchingVersion = available };
                var tested = verdict.State == PluginCompatibilityStates.Tested;
                var problem = tested ? null
                    : !cloud ? ServiceMessages.CloudDisabled
                    : available is null ? verdict.Message
                    : !linked ? ServiceMessages.CloudNotLinked
                    : null;
                return new PluginHostVersionItem(id, p.DisplayName, p.Version, p.Compatibility.RequiredVersion, tested, available,
                    entry?.Package?.SizeBytes is > 0 ? entry.Package.SizeBytes : null, !tested && available is not null && cloud && linked, problem, verdict,
                    verdict.State == PluginCompatibilityStates.Untested && acknowledged.Entries.ContainsKey(PluginUntestedAcknowledgements.Key(id, p.Version, host)));
            })
            .OrderBy(i => i.Matches).ThenBy(i => i.PluginId, StringComparer.Ordinal)
            .ToList();
        var untested = items.Count(i => i.Compatibility.State == PluginCompatibilityStates.Untested);
        var incompatible = items.Count(i => !i.Compatibility.Compatible);
        return new PluginHostVersionStatus(host, cloud, linked, catalog is not null && catalog.HostVersion == CloudClient.HostVersion ? catalog.CatalogVersion : null,
            incompatible + items.Count(i => i.Compatibility.State == PluginCompatibilityStates.Untested && !i.Acknowledged), items, untested, incompatible);
    }

    /// <summary>
    /// Acknowledges that the untested plugins (all, or <see cref="PluginUntestedAcknowledgeRequest.PluginIds"/>) keep running with this
    /// ContextIndex: the notice stops asking until the ContextIndex or the plugin version changes. The update stays offered. Audited
    /// (<c>plugin.compatibility.untested-acknowledged</c>) and counted.
    /// </summary>
    public async Task<PluginHostVersionStatus> AcknowledgeUntestedAsync(AccessScope scope, PluginUntestedAcknowledgeRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        var status = await GetAsync(scope, cancellationToken);
        var wanted = request.PluginIds is { Count: > 0 } ids ? ids.Select(i => i.Trim()).ToHashSet(StringComparer.Ordinal) : null;
        if (wanted is not null && wanted.FirstOrDefault(w => status.Plugins.All(p => p.PluginId != w)) is { } unknown)
            throw new NotFoundException($"No installed first-party plugin has the id '{CloudService.Clip(unknown, 100)}'.");
        var candidates = status.Plugins.Where(p => p.Compatibility.State == PluginCompatibilityStates.Untested && !p.Acknowledged && (wanted is null || wanted.Contains(p.PluginId)))
            .ToList();
        if (candidates.Count == 0) throw ValidationException.For("pluginIds", ServiceMessages.Format(ServiceMessages.PluginUntestedNothingToAcknowledge, status.HostVersion));
        if (state is null) throw new InvalidOperationException("The acknowledgements cannot be stored here.");
        var at = DateTimeOffset.UtcNow;
        await state.UpdateAsync<PluginUntestedAcknowledgements>(PluginUntestedAcknowledgements.Document, scope.DisplayName, document =>
        {
            foreach (var plugin in candidates)
                document.Entries[PluginUntestedAcknowledgements.Key(plugin.PluginId, plugin.InstalledVersion, status.HostVersion)] = $"{scope.DisplayName} {at:u}";
            return document;
        }, cancellationToken);
        await PluginAccess.AuditAsync(audit, scope, "plugin.compatibility.untested-acknowledged", $"ContextIndex {status.HostVersion}", true,
            string.Join("; ", candidates.Select(p => $"{p.PluginId} {p.InstalledVersion ?? "?"} (built for {p.BuiltForHostVersion ?? "?"}): untested → runs untested, acknowledged" +
                (p.AvailableVersion is { } offered ? $"; version {offered} stays offered" : ""))), cancellationToken);
        usage?.Count(FeatureUsageKeys.Feature, "plugin-compatibility.untested-acknowledged");
        return await GetAsync(scope, cancellationToken);
    }

    /// <summary>
    /// Downloads and installs the offered versions (every plugin that is not tested with this version, or
    /// <see cref="PluginHostVersionUpdateRequest.PluginIds"/>) after the administrator's consent. Each plugin is handled on its own: a failure
    /// does not stop the others.
    /// </summary>
    public async Task<PluginHostVersionUpdateResult> UpdateAsync(AccessScope scope, PluginHostVersionUpdateRequest request, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (!request.Consent) throw ValidationException.For("consent", ServiceMessages.PluginHostVersionConsentRequired);
        var status = await GetAsync(scope, cancellationToken);
        var wanted = request.PluginIds is { Count: > 0 } ids ? ids.Select(i => i.Trim()).ToHashSet(StringComparer.Ordinal) : null;
        var candidates = status.Plugins.Where(p => !p.Matches && (wanted?.Contains(p.PluginId) ?? p.AvailableVersion is not null)).ToList();
        if (wanted is not null && wanted.FirstOrDefault(w => status.Plugins.All(p => p.PluginId != w)) is { } unknown)
            throw new NotFoundException($"No installed first-party plugin has the id '{CloudService.Clip(unknown, 100)}'.");
        if (candidates.Count == 0) throw ValidationException.For("pluginIds", ServiceMessages.Format(ServiceMessages.PluginHostVersionNothingToUpdate, status.HostVersion));

        var results = new List<PluginHostVersionUpdateItem>();
        foreach (var plugin in candidates)
        {
            if (!plugin.CanUpdate)
            {
                results.Add(new PluginHostVersionUpdateItem(plugin.PluginId, plugin.InstalledVersion, plugin.AvailableVersion, "failed", plugin.Problem ??
                    plugin.Compatibility.Message ?? ServiceMessages.Format(ServiceMessages.CloudPackageMissing, plugin.PluginId, status.HostVersion)));
                continue;
            }
            try
            {
                var installed = await downloads.InstallAsync(scope, plugin.PluginId, new CloudPackageInstallRequest(request.AcceptFreeTerms, request.TermsVersion, request.LicenseTermsVersion), cancellationToken,
                    reason: "host-version");
                results.Add(new PluginHostVersionUpdateItem(plugin.PluginId, plugin.InstalledVersion, installed.Version, installed.Outcome, installed.Message)
                    { FreeLicense = installed.FreeLicense });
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
