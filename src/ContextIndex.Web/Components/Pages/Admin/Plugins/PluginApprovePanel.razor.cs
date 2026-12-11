// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginApprovePanel
{
    [Parameter]
    public EventCallback<bool> OnChanged { get; set; }

    [Parameter, EditorRequired]
    public PluginInfo Candidate { get; set; } = default!;

    [Parameter]
    public EventCallback OnClose { get; set; }

    private bool busy;
    private bool reviewed;
    private PluginInfo? completed;
    private string? displayed;
    private bool Confirmed => this.Candidate.CanApprove && (this.Candidate.Verification?.State == PluginPackageVerificationInfo.Trusted
        ? this.reviewed : string.Equals(this.confirmId?.Trim(), this.Candidate.ExpectedPluginId, StringComparison.Ordinal));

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

    protected override void OnParametersSet()
    {
        var plugin = this.Candidate;
        var signature = string.Join("|", plugin.Path, plugin.Sha256, plugin.ManifestSha256, plugin.Verification?.State);
        if (this.displayed == signature) return;
        this.displayed = signature;
        this.completed = null;
        this.FieldErrors.Clear();
        this.reviewed = false;
        this.confirmId = null;
        this.approvalNote = null;
        this.approveDecisions = (plugin.Permissions ?? []).ToDictionary(p => p.Id, p => p.State != ContextIndex.Core.Plugins.PluginPermissionStates.Denied, StringComparer.Ordinal);
        this.approveAddresses = (plugin.Permissions ?? []).Where(p => p.Endpoint).ToDictionary(p => p.Id, p => p.Address ?? "", StringComparer.Ordinal);
    }

    private async Task ApproveAsync()
    {
        if (this.busy || !this.Confirmed) return;
        var plugin = this.Candidate;
        this.busy = true;
        PluginActionResult? result = null;
        var request = new ApprovePluginRequest(plugin.Path, plugin.Sha256, plugin.ManifestSha256, this.reviewed ? null : this.confirmId, this.approvalNote,
            this.approveDecisions.Count == 0 ? null : this.approveDecisions.Select(d => new PluginPermissionDecision(d.Key, d.Value,
                d.Value && this.approveAddresses.TryGetValue(d.Key, out var address) && address.Trim().Length > 0 ? address.Trim() : null)).ToList(), Reviewed: this.reviewed);
        var ok = await TryAsync(async () => result = await QueryAdminAsync((sp, scope, ct) => sp.Get<PluginAdministrationService>().ApproveAsync(scope, request, ct)));
        this.busy = false;
        if (!ok || result is null) return;
        this.CountFeature("plugins.approval.completed");
        var updated = result.Plugin ?? plugin;
        await TryAsync(async () =>
        {
            var overview = await QueryAdminAsync((sp, scope, ct) => sp.Get<PluginAdministrationService>().GetOverviewAsync(scope, ct));
            updated = overview.Plugins.FirstOrDefault(p => p.Path == plugin.Path) ?? updated;
        });
        this.completed = updated;
        Toast.Add(result.Message, result.Outcome == "failed" ? ToastLevel.Error : result.Outcome == "restart-required" ? ToastLevel.Warning : ToastLevel.Success);
        await OnChanged.InvokeAsync(result.ReindexRecommended);
    }

    private string CapabilityLabel(string capability)
    {
        var label = this.L["ExtensionPoint_" + capability];
        return label.ResourceNotFound ? capability : label.Value;
    }

    private Task CloseAsync() => this.OnClose.InvokeAsync();

    private void NextAsync(string action)
    {
        var id = this.Candidate.PluginId ?? this.Candidate.ExpectedPluginId;
        var href = ContextIndex.Infrastructure.Extensions.PluginStoreLinks.Installed(id);
        this.Navigation.NavigateTo(action switch
        {
            "update" => ContextIndex.Infrastructure.Extensions.PluginStoreLinks.For(id),
            "settings" => ContextIndex.Infrastructure.Extensions.PluginStoreLinks.Settings + "#plugin-loading",
            "permissions" or "licence" or "technical" => href + "?tab=" + action,
            _ => href,
        });
    }

    private static StatusKind VerificationKind(string state) => state switch
    {
        PluginPackageVerificationInfo.Trusted => StatusKind.Success,
        PluginPackageVerificationInfo.Invalid => StatusKind.Failed,
        _ => StatusKind.Warning,
    };

}
