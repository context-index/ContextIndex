using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginAttentionStrip
{
    [Parameter, EditorRequired]
    public IReadOnlyList<PluginInfo> Plugins { get; set; } = [];

    private IReadOnlyList<IGrouping<string, (string Kind, PluginInfo Plugin)>> Groups =>
        this.Plugins.SelectMany(plugin => Kinds(plugin).Select(kind => (Kind: kind, Plugin: plugin))).GroupBy(item => item.Kind).ToList();

    internal static IEnumerable<string> Kinds(PluginInfo plugin)
    {
        if (plugin.Lifecycle.NextStep is { } step) yield return step;
        if (plugin.Lifecycle.UpdateVersion is not null && plugin.Lifecycle.NextStep != "update") yield return "update";
        if (plugin.License?.Lifecycle == PluginLicenseLifecycle.ExpiringSoon) yield return "renew";
        if (plugin.Compatibility?.Compatible == false) yield return "host";
    }

    private static string Label(string kind) => kind switch
    {
        "host" => "PluginHostVersionUpdate",
        "renew" => "PluginAttentionRenew",
        _ => "PluginNext_" + kind,
    };

    private static string Link(string kind, PluginInfo plugin)
    {
        var id = PluginInstalledList.IdOf(plugin);
        var detail = PluginStoreLinks.Installed(id);
        return kind switch
        {
            "approve" => detail + "?step=approve",
            "update" => PluginStoreLinks.For(id),
            "renew" or "licence" => detail + "?tab=licence",
            "technical" or "permissions" => detail + "?tab=" + kind,
            "host" => PluginStoreLinks.Plugins + "#plugin-host-version",
            _ => detail,
        };
    }
}
