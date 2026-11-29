using ContextIndex.Infrastructure.Extensions;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginTabs
{
    [Parameter]
    public string? PageId { get; set; }

    [Parameter]
    public string? UserKey { get; set; }

    [Parameter]
    public string Label { get; set; } = "";

    [Parameter]
    public RenderFragment? ChildContent { get; set; }

    [Parameter]
    public EventCallback<string> ActiveChanged { get; set; }

    private async Task PageTabChanged(string key)
    {
        CountFeature(this.PageId + ".tab." + key);
        await this.ActiveChanged.InvokeAsync(key);
    }

    [Parameter]
    public string Active { get; set; } = string.Empty;

    private static readonly (string Key, string Label, string Href)[] Tabs =
    [
        ("installed", "PluginsTabInstalled", PluginStoreLinks.Plugins),
        ("store", "PluginsTabStore", PluginStoreLinks.Store),
        ("features", "PluginFeatures", PluginStoreLinks.Features),
        ("settings", "PluginsTabSettings", PluginStoreLinks.Settings),
    ];
}
