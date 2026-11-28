namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// The links into the plugin store (Administration → Plugin store), one helper for every place that offers a plugin: the Dark Mode dialog and
/// notice, the NPU hints, the licence panel's "buy", the GPU acceleration hint and the cloud's notifications.
/// <see cref="For"/> opens the store filtered to that plugin with its detail view open (the store opens the details when the link names a
/// plugin it lists, and says why when it lists none).
/// </summary>
public static class PluginStoreLinks
{
    /// <summary>The store page.</summary>
    public const string Store = "/admin/plugins/store";

    /// <summary>The ContextIndex Cloud section of the store page (account, licences, purchases).</summary>
    public const string Cloud = Store + "#plugin-cloud";

    /// <summary>The store with the plugin's detail view open.</summary>
    public static string For(string pluginId) => Store + "?plugin=" + Uri.EscapeDataString(pluginId);
}
