using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginApprovalDialog
{
    [Parameter]
    public EventCallback<bool> OnChanged { get; set; }

    private bool busy;
    private bool reviewed;
    private bool Confirmed => this.approving is { } plugin && (plugin.Verification?.State == PluginPackageVerificationInfo.Trusted
        ? this.reviewed : string.Equals(this.confirmId?.Trim(), plugin.ExpectedPluginId, StringComparison.Ordinal));

    private bool approveOpen;
    private PluginInfo? approving;
    private string? confirmId;
    private string? approvalNote;
    /// <summary>The decisions of the approval dialog (permission id → granted); pending permissions start granted, earlier decisions as they are.</summary>
    private Dictionary<string, bool> approveDecisions = new(StringComparer.Ordinal);
    /// <summary>The addresses of the network endpoints in the approval dialog (permission id → address).</summary>
    private Dictionary<string, string> approveAddresses = new(StringComparer.Ordinal);

    private IReadOnlyList<ValidationIssue> ApprovalIssues(string pluginId) => IssuesFor(
        new("confirmPluginId", L["PluginConfirmIdLabel", pluginId], "approve-confirm-plugin-id"),
        new("note", L["PluginApprovalNote"], "approve-note"),
        new("permissions", L["PluginApprovePermissionsTitle"], "plugin-approve-permissions"),
        new("address", L["PluginEndpointAddressLabel"], "plugin-approve-permissions"));

    public void Open(PluginInfo plugin)
    {
        FieldErrors.Clear();
        this.approving = plugin;
        this.reviewed = false;
        this.confirmId = null;
        this.approvalNote = null;
        this.approveDecisions = (plugin.Permissions ?? []).ToDictionary(p => p.Id, p => p.State != ContextIndex.Core.Plugins.PluginPermissionStates.Denied, StringComparer.Ordinal);
        this.approveAddresses = (plugin.Permissions ?? []).Where(p => p.Endpoint).ToDictionary(p => p.Id, p => p.Address ?? "", StringComparer.Ordinal);
        this.approveOpen = true;
        StateHasChanged();
    }

    private async Task ApproveAsync()
    {
        if (this.busy || !Confirmed || this.approving is not { } plugin) return;
        this.busy = true;
        PluginActionResult? result = null;
        var request = new ApprovePluginRequest(plugin.Path, plugin.Sha256, plugin.ManifestSha256, plugin.Verification?.State == PluginPackageVerificationInfo.Trusted ? plugin.ExpectedPluginId : this.confirmId ?? "", this.approvalNote,
            this.approveDecisions.Count == 0 ? null : this.approveDecisions.Select(d => new PluginPermissionDecision(d.Key, d.Value,
                d.Value && this.approveAddresses.TryGetValue(d.Key, out var address) && address.Trim().Length > 0 ? address.Trim() : null)).ToList());
        var ok = await TryAsync(async () => result = await QueryAdminAsync((sp, scope, ct) => sp.Get<PluginAdministrationService>().ApproveAsync(scope, request, this.reviewed, ct)));
        this.busy = false;
        if (!ok || result is null)
        {
            if (!HasError("confirmPluginId") && !HasError("note") && !HasError("permissions") && !HasError("address")) this.approveOpen = false;
            await OnChanged.InvokeAsync(false);
            return;
        }
        this.approveOpen = false;
        this.approving = null;
        Toast.Add(result.Message, result.Outcome == "failed" ? ToastLevel.Error : result.Outcome == "restart-required" ? ToastLevel.Warning : ToastLevel.Success);
        await OnChanged.InvokeAsync(result.ReindexRecommended);
    }

    private static StatusKind VerificationKind(string state) => state switch
    {
        PluginPackageVerificationInfo.Trusted => StatusKind.Success,
        PluginPackageVerificationInfo.Invalid => StatusKind.Failed,
        _ => StatusKind.Warning,
    };

}
