using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Cloud;

/// <summary>A plugin of the store the administration may point to: it is available now and not installed here.</summary>
/// <param name="StoreLink">Its entry in the ContextIndex Cloud store (Administration → Plugins).</param>
public sealed record PluginOffer(string PluginId, string Name, string StoreLink);

/// <summary>
/// Whether a plugin of the store is available, so that the administration can mention it where it helps. Answers from the stored cloud
/// state only (no request).
/// </summary>
public interface IPluginOffers
{
    /// <summary>The offer for administrators, or null: not on sale, already installed, or not an administrator.</summary>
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
public sealed class CloudPluginOffers(ContextIndexDbContext db, CloudStateStore store, ContextIndexOptions options, IServiceProvider services) : IPluginOffers
{
    public async Task<PluginOffer?> FindAsync(AccessScope scope, string pluginId, CancellationToken cancellationToken)
    {
        if (!scope.IsAdministrator || !options.Commerce.Enabled) return null;
        var state = await store.ReadConnectionAsync(db, cancellationToken);
        if (state.Status is not { SalesOpen: true } status || !IsProduction(status.Deployment)) return null;
        var catalog = await store.ReadCatalogAsync(db, cancellationToken);
        if (catalog.HostVersion != CloudClient.HostVersion || catalog.Commerce is not { SalesOpen: true }) return null;
        var plugin = catalog.Plugins.FirstOrDefault(p => string.Equals(p.Id, pluginId, StringComparison.Ordinal));
        if (plugin is not { ForSale: true, Name.Length: > 0 } || plugin.State is not ("active" or "live")) return null;
        if (!CloudService.CompatibilityOf(plugin).Compatible || Installed(pluginId)) return null;
        return new PluginOffer(pluginId, plugin.Name.Length > 200 ? plugin.Name[..200] : plugin.Name,
            "/admin/plugins/store?plugin=" + Uri.EscapeDataString(pluginId) + "#plugin-cloud");
    }

    /// <summary>A production deployment of the cloud (the status of a staging deployment says <c>"deployment": "staging"</c>).</summary>
    public static bool IsProduction(string? deployment) => deployment is null || string.Equals(deployment, "production", StringComparison.OrdinalIgnoreCase);

    private bool Installed(string pluginId)
    {
        if (services.GetService<PluginRuntime>() is not { } runtime) return false;
        try { return runtime.Scan().Packages.Any(p => p.Manifest?.Id == pluginId); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return false; }
    }
}
