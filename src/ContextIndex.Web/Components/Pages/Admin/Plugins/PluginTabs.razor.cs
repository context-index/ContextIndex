using ContextIndex.Infrastructure.Extensions;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginTabs
{
    [Parameter, EditorRequired]
    public string Active { get; set; } = string.Empty;

    private static readonly (string Key, string Label, string Href)[] Tabs =
    [
        ("installed", "PluginsTabInstalled", PluginStoreLinks.Plugins),
        ("store", "PluginsTabStore", PluginStoreLinks.Store),
        ("features", "PluginFeatures", PluginStoreLinks.Features),
        ("settings", "PluginsTabSettings", PluginStoreLinks.Settings),
    ];
}
