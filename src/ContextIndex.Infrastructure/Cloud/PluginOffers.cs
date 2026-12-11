// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>A plugin of the store the administration may point to: it is available now and not installed here.</summary>
/// <param name="StoreLink">Its entry in the ContextIndex Cloud store (Administration → Plugins).</param>
public sealed record PluginOffer(string PluginId, string Name, string StoreLink);

/// <summary>
/// An acceleration pack of the catalogs (signed plugin catalog and ContextIndex Cloud) that serves hardware found on this host: its hardware
/// declaration (<c>requirements.hardware</c>: kind, vendors, operating systems) is what maps a GPU or NPU to the pack, never an id in code.
/// </summary>
/// <param name="Requirements">The pack's declared requirements (the mapping to devices).</param>
/// <param name="Installed">The pack's package is installed here (it may still be inactive).</param>
/// <param name="CanInstall">It can be installed from the store here (installing packages is on and a verified download exists).</param>
/// <param name="StoreLink">Its detail view in the plugin store (Administration → Plugins), the install flow with approvals and licences.</param>
public sealed record AcceleratorPack(string PluginId, string Name, PluginRequirements Requirements, bool Installed, bool CanInstall, string StoreLink);

/// <summary>
/// Whether a plugin of the store is available, so that the administration can mention it where it helps. Answers from the stored cloud
/// state only (no request).
/// </summary>
public interface IPluginOffers
{
    Task<IReadOnlyList<PluginSectionOffer>> ForSectionAsync(AccessScope scope, string section, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PluginSectionOffer>>([]);

    Task DismissAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    /// <summary>Published accelerators matching hardware detected on this host.</summary>
    Task<IReadOnlyList<PluginOffer>> AcceleratorsAsync(AccessScope scope, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PluginOffer>>([]);

    /// <summary>Acceleration packs of the catalogs that serve hardware found on this host, installed or not.</summary>
    Task<IReadOnlyList<AcceleratorPack>> AcceleratorPacksAsync(AccessScope scope, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<AcceleratorPack>>([]);

    /// <summary>The offer for administrators when the plugin is on sale and available for installation.</summary>
    Task<PluginOffer?> FindAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken);
}

/// <summary>
/// The offers of the ContextIndex Cloud. A plugin is on sale only when <b>everything</b> holds:
/// <list type="bullet">
/// <item>the commerce release switch is on (<c>ContextIndex:Commerce:Enabled</c>);</item>
/// <item>the cloud's last status opens sales (<c>salesOpen</c>) and is not a test deployment (<c>deployment</c> null or <c>production</c>,
/// never <c>staging</c>);</item>
/// <item>the last verified catalog of exactly this ContextIndex version opens sales too and lists the plugin as live (<c>state</c>
/// <c>active</c> or <c>live</c>, never <c>test</c> or <c>retired</c>), for sale and compatible;</item>
/// <item>the plugin is not installed here.</item>
/// </list>
/// So nothing is shown on staging, in test mode, while commerce is off or before the catalog was fetched.
/// </summary>
public sealed partial class CloudPluginOffers(ContextIndexDbContext db, CloudStateStore store, ContextIndexOptions options, IServiceProvider services) : IPluginOffers
{
    public async Task<PluginOffer?> FindAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator || !options.Commerce.Enabled) return null;
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (state.Status is not { SalesOpen: true } status || !IsProduction(status.Deployment)) return null;
        var catalog = await store.ReadCatalogAsync(db, cancellationToken);
        if (catalog.HostVersion != CloudClient.HostVersion || catalog.Commerce is not { SalesOpen: true }) return null;
        var plugin = catalog.Plugins.FirstOrDefault(p => string.Equals(p.Id, pluginId, StringComparison.Ordinal));
        if (plugin is not { Teaser: null, ForSale: true, Name.Length: > 0 } || plugin.State is not ("active" or "live")) return null;
        if (!CloudService.CompatibilityOf(plugin).Compatible || Installed(pluginId)) return null;
        return new PluginOffer(pluginId, plugin.Name.Length > 200 ? plugin.Name[..200] : plugin.Name,
            Extensions.PluginStoreLinks.For(pluginId));
    }

    /// <summary>A production deployment of the cloud (the status of a staging deployment says <c>"deployment": "staging"</c>).</summary>
    public static bool IsProduction(string? deployment) => deployment is null || string.Equals(deployment, "production", StringComparison.OrdinalIgnoreCase);

    public async Task<IReadOnlyList<PluginOffer>> AcceleratorsAsync(AccessScope scope, CancellationToken cancellationToken) =>
        (await AcceleratorPacksAsync(scope, cancellationToken)).Where(p => !p.Installed).Select(p => new PluginOffer(p.PluginId, p.Name, p.StoreLink)).ToArray();

    public async Task<IReadOnlyList<AcceleratorPack>> AcceleratorPacksAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator) return [];
        var host = PluginHostPlatformProvider.Current();
        var installAvailable = services.GetService<PluginRuntime>()?.Options is { Enabled: true, PackageInstallAvailable: true };
        var packs = new Dictionary<string, AcceleratorPack>(StringComparer.OrdinalIgnoreCase);
        IReadOnlyList<PluginCatalogItem> local = [];
        if (services.GetService<PluginCatalogService>() is { } signedCatalog)
        {
            var document = await signedCatalog.GetAsync(scope, cancellationToken);
            if (document.Enabled && document.Fingerprint is { Length: > 0 })
                local = await signedCatalog.ListAsync(scope, cancellationToken);
        }
        foreach (var item in local.Where(i => i.Entry.ProductionRelease && i.Entry.Download is not null && i.Entry.Sha256 is not null
                     && i.Compatibility?.Compatible == true))
        {
            if (MatchesAccelerator(item.Entry.StoreCategory, item.Entry.Requirements, host, item.Entry.Capabilities))
                packs[item.Entry.Id] = new AcceleratorPack(item.Entry.Id, item.Entry.Name, item.Entry.Requirements!,
                    item.InstalledVersion is not null || Installed(item.Entry.Id), item.Installable, PluginStoreLinks.For(item.Entry.Id));
        }

        if (options.Commerce.Enabled)
        {
            var connection = await store.ReadConnectionAsync(db, cancellationToken);
            var catalog = await store.ReadCatalogAsync(db, cancellationToken);
            var source = services.GetService<CloudClient>()?.BaseUri.AbsoluteUri;
            if (source is not null && catalog.Source == source && catalog.HostVersion == CloudClient.HostVersion &&
                catalog.Fingerprint is { Length: > 0 } && connection.StatusSource == source && connection.Status is { } status && IsProduction(status.Deployment))
            {
                foreach (var plugin in catalog.Plugins.Where(IsPublishedAcceleratorCandidate))
                {
                    var manifest = local.FirstOrDefault(i => i.FirstParty && i.Entry.Id == plugin.Id && i.Entry.Version == plugin.Package!.Version)?.Entry;
                    var capabilities = plugin.Capabilities ?? manifest?.Capabilities ?? [];
                    var category = PluginStoreCategories.Resolve(plugin.StoreCategory ?? manifest?.Category, capabilities);
                    var requirements = plugin.Requirements ?? manifest?.Requirements;
                    if (MatchesAccelerator(category, requirements, host, capabilities))
                        packs[plugin.Id!] = new AcceleratorPack(plugin.Id!, plugin.Name!, requirements!, Installed(plugin.Id!), installAvailable, PluginStoreLinks.For(plugin.Id!));
                }
            }
        }
        return packs.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal static bool IsPublishedAcceleratorCandidate(CloudCatalogPlugin plugin) =>
        plugin.State is "active" or "live" && plugin.Package?.ArtifactId is { Length: > 0 } &&
        plugin.Id is { Length: > 0 } && plugin.Name is { Length: > 0 } && CloudService.CompatibilityOf(plugin).Compatible;

    internal static bool MatchesAccelerator(string category, PluginRequirements? requirements, PluginHostPlatform host,
        IEnumerable<string>? capabilities = null) =>
        (category == PluginStoreCategories.Acceleration || PluginStoreCategories.FromCapabilities(capabilities) == PluginStoreCategories.Acceleration) && requirements?.Hardware is { Count: > 0 } hardware &&
        PluginPlatformCompatibility.Validate(requirements).Count == 0 &&
        hardware.Any(h => h.OperatingSystems is not { Count: > 0 } || h.OperatingSystems.Contains(host.OperatingSystem)) &&
        PluginPlatformCompatibility.Evaluate(requirements, host).Compatible;

    private bool Installed(string pluginId)
    {
        if (services.GetService<PluginRuntime>() is not { } runtime) return false;
        try { return runtime.Scan().Packages.Any(p => p.Manifest?.Id == pluginId); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
    }
}
