// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Pages.Admin.Plugins;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class PluginDetailPage
{
    [Parameter]
    public string PluginId { get; set; } = string.Empty;

    [SupplyParameterFromQuery(Name = "tab")]
    public string? Tab { get; set; }

    [SupplyParameterFromQuery(Name = "step")]
    public string? Step { get; set; }

    private PluginInfo? plugin;
    private PluginApprovalDialog? approval;
    private string? loadedId;
    private string? openedApproval;
    private bool loading;
    private FeatureSelectionChange? undo;

    private string ActiveTab => this.Tab is "permissions" or "licence" or "data" or "technical" ? this.Tab : "overview";
    private TabItem[] Tabs => [new("overview", this.L["PluginDetailOverview"]), new("permissions", this.L["PluginStorePermissions"]),
        new("licence", this.L["PluginStoreLicence"]), new("data", this.L["PluginDataTitle"]), new("technical", this.L["PluginDetailTechnical"])];
    private IReadOnlyList<PluginLifecycleSteps.Step> Steps
    {
        get
        {
            var stage = this.plugin!.Lifecycle.State;
            var approved = stage is not ("needs-approval" or "blocked");
            var active = stage is "in-use" or "update-available";
            var licenceStage = stage == "needs-licence" ? "current" : approved && PluginLifecycle.LicenceState(this.plugin) != "needed" ? "done" : "todo";
            return [new("install", this.L["PluginLifecycleStep_installed"], "done"),
                new("approve", this.L[approved ? "PluginLifecycleStep_approved" : "PluginLifecycleStep_approve"], approved ? "done" : "current"),
                .. this.plugin.Permissions is { Count: > 0 } ? new[] { new PluginLifecycleSteps.Step("permissions", this.L["PluginPermissionsTitle"],
                    stage is "needs-permissions" or "denied" ? "current" : approved ? "done" : "todo") } : Array.Empty<PluginLifecycleSteps.Step>(),
                new("licence", this.L["PluginStoreLicence"], licenceStage),
                new("switch-on", this.L[active ? "PluginLifecycleStep_switched-on" : "PluginLifecycleStep_switch-on"], active ? "done" : stage is "switched-off" or "needs-activation" ? "current" : "todo")];
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        if (this.Step != "approve") this.openedApproval = null;
        if (this.loadedId == this.PluginId) return;
        this.loadedId = this.PluginId;
        this.plugin = null;
        this.undo = null;
        CountFeature("plugins.detail.viewed");
        await ReloadAsync();
    }

    protected override Task OnAfterRenderAsync(bool firstRender)
    {
        if (this.Step == "approve" && this.plugin is { CanApprove: true } candidate && this.openedApproval != this.PluginId && this.approval is not null)
        {
            this.openedApproval = this.PluginId;
            this.approval.Open(candidate);
        }
        return Task.CompletedTask;
    }

    protected override Task OnPluginsChangedAsync() => ReloadAsync();

    private async Task ReloadAsync()
    {
        var id = this.PluginId;
        this.loading = this.plugin is null;
        await TryAsync(async () =>
        {
            var overview = await QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<PluginAdministrationService>().GetOverviewAsync(scope, ct));
            if (id == this.PluginId) this.plugin = overview.Plugins.FirstOrDefault(p => (p.PluginId ?? p.ExpectedPluginId) == id);
        });
        if (id == this.PluginId) this.loading = false;
    }

    private void ShowTab(string tab) => this.Navigation.NavigateTo(PluginStoreLinks.Installed(this.PluginId) + "?tab=" + Uri.EscapeDataString(tab));

    private async Task ActAsync(string action)
    {
        if (this.plugin is not { } candidate) return;
        switch (action)
        {
            case "approve": this.approval?.Open(candidate); break;
            case "switch-on":
                if (candidate.Lifecycle.Contributions is [var only]) await ToggleAsync(only, true);
                else ShowTab("overview");
                break;
            case "activate":
                await TryAsync(() => QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<PluginAdministrationService>().RescanAsync(scope, ct)));
                await ReloadAsync();
                break;
            case "update": this.Navigation.NavigateTo(PluginStoreLinks.For(this.PluginId)); break;
            case "settings": this.Navigation.NavigateTo("admin/plugins#plugin-loading"); break;
            default: ShowTab(action); break;
        }
    }

    private async Task ToggleAsync(PluginLifecycleContribution contribution, bool enabled)
    {
        if (enabled && contribution.Point == PluginExtensionPoints.McpTools &&
            !await this.Confirm.AskAsync(this.L["ExtensionPoint_mcp-tools"], this.L["ExtensionPointsMcpConfirm"], this.L["ExtensionPointEnable"], this.L["Cancel"])) return;
        var point = await QueryAdminAsync(async (sp, scope, ct) => (await sp.GetRequiredService<ExtensionPointHost>()
            .DescribeAsync(scope, ct)).Single(p => p.Name == contribution.Point));
        var after = enabled ? point.Cardinality == "single" ? [contribution.Key] : point.Selected.Union([contribution.Key]).ToArray()
            : point.Selected.Except([contribution.Key]).ToArray();
        await ApplySelectionAsync(new(point, point.Selected, after), undoing: false);
    }

    private async Task ApplySelectionAsync(FeatureSelectionChange change, bool undoing)
    {
        bool applied = false;
        if (await TryAsync(async () => applied = await QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<ExtensionPointHost>()
            .TryChangeFeatureAsync(scope, change.Point.Name, change.Before, change.After, ct, ExtensionSelectionSources.PluginDetail))))
        {
            this.undo = applied && !undoing ? new(change.Point, change.After, change.Before) : null;
            if (!applied) this.Toast.Add(this.L["PluginFeaturesChoiceChanged"], ToastLevel.Warning);
            else CountFeature(undoing ? "plugins.detail.undo" : "plugins.detail.selection");
        }
        await ReloadAsync();
    }
}
