using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginStatusChip
{
    [Parameter, EditorRequired]
    public PluginInfo Plugin { get; set; } = default!;

    [Parameter, EditorRequired]
    public string UiId { get; set; } = string.Empty;

    private string Label => this.Plugin.Lifecycle.State switch
    {
        "update-available" => this.L["PluginInstalledUpdate", this.Plugin.Lifecycle.UpdateVersion!],
        "needs-approval" when this.Plugin.Status != PluginStatuses.NotApproved => this.L["PluginState_" + this.Plugin.Status],
        "needs-restart" => this.L["PluginState_requires-restart"],
        "needs-permissions" => this.L["PluginState_permissions-pending"],
        "needs-licence" => this.L["PluginLicenseShort_needed"],
        "denied" => this.L["PluginState_permissions-denied"],
        "failed" => this.L["PluginState_failed"],
        "blocked" => this.L["PluginState_blocked-by-configuration"],
        var state => this.L["PluginLifecycle_" + state],
    };

    private StatusKind Kind => this.Plugin.Lifecycle.State switch
    {
        "in-use" => StatusKind.Success,
        "failed" => StatusKind.Failed,
        "denied" or "blocked" => StatusKind.Disabled,
        "update-available" or "needs-restart" => StatusKind.Info,
        _ => StatusKind.Warning,
    };
}
