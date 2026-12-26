// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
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
        this.completed = await ReadCurrentAsync(updated);
        Toast.Add(result.Message, result.Outcome == "failed" ? ToastLevel.Error : result.Outcome == "restart-required" ? ToastLevel.Warning : ToastLevel.Success);
        await OnChanged.InvokeAsync(result.ReindexRecommended);
    }

    private string CapabilityLabel(string capability)
    {
        var label = this.L["ExtensionPoint_" + capability];
        return label.ResourceNotFound ? capability : label.Value;
    }

    private Task CloseAsync() => this.OnClose.InvokeAsync();

    /// <summary>The installed plugin as it is now (its next step changes with every action); <paramref name="known"/> when it cannot be read.</summary>
    private async Task<PluginInfo> ReadCurrentAsync(PluginInfo known)
    {
        var current = known;
        await TryAsync(async () =>
        {
            var overview = await QueryAdminAsync((sp, scope, ct) => sp.Get<PluginAdministrationService>().GetOverviewAsync(scope, ct));
            current = overview.Plugins.FirstOrDefault(p => p.Path == known.Path) ?? known;
        });
        return current;
    }

    /// <summary>
    /// The next step after the approval. "Activate" and "Switch on" (of a plugin with one contribution) act here and the dialog shows the
    /// result; every other step closes the dialog and opens the page where it is done (also when that page is already open behind it).
    /// </summary>
    private async Task NextAsync(string action)
    {
        if (this.busy || this.completed is not { } done) return;
        if (action == "activate") await ActAsync(done, async () =>
        {
            await QueryAdminAsync((sp, scope, ct) => sp.Get<PluginAdministrationService>().RescanAsync(scope, ct));
        });
        else if (action == "switch-on" && done.Lifecycle.Contributions is [var only]) await SwitchOnAsync(done, only);
        else
        {
            var id = done.PluginId ?? done.ExpectedPluginId;
            await CloseAsync();
            this.Navigation.NavigateTo(action == "update" ? PluginStoreLinks.For(id) : PluginStoreDetail.ActionLink(id, action));
        }
    }

    private async Task SwitchOnAsync(PluginInfo done, PluginLifecycleContribution contribution)
    {
        if (contribution.Point == PluginExtensionPoints.McpTools &&
            !await this.Confirm.AskAsync(L["ExtensionPoint_mcp-tools"], L["ExtensionPointsMcpConfirm"], L["ExtensionPointEnable"], L["Cancel"])) return;
        await ActAsync(done, async () =>
        {
            var applied = await QueryAdminAsync(async (sp, scope, ct) =>
            {
                var host = sp.Get<ExtensionPointHost>();
                var point = (await host.DescribeAsync(scope, ct)).Single(p => p.Name == contribution.Point);
                var change = FeatureSelectionChange.For(point, contribution.Key, enabled: true);
                return await host.TryChangeFeatureAsync(scope, point.Name, change.Before, change.After, ct, ExtensionSelectionSources.PluginDetail);
            });
            if (!applied) Toast.Add(L["PluginFeaturesChoiceChanged"], ToastLevel.Warning);
            else this.CountFeature("plugins.detail.selection");
        });
    }

    private async Task ActAsync(PluginInfo done, Func<Task> action)
    {
        this.busy = true;
        var ok = await TryAsync(action);
        this.completed = await ReadCurrentAsync(done);
        this.busy = false;
        if (ok) await OnChanged.InvokeAsync(false);
    }

    private static StatusKind VerificationKind(string state) => state switch
    {
        PluginPackageVerificationInfo.Trusted => StatusKind.Success,
        PluginPackageVerificationInfo.Invalid => StatusKind.Failed,
        _ => StatusKind.Warning,
    };

}
