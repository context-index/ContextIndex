// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginStatusChip
{
    [Parameter]
    public PluginInfo? Plugin { get; set; }

    [Parameter]
    public PluginLifecycle? Lifecycle { get; set; }

    private PluginLifecycle Current => this.Lifecycle ?? this.Plugin?.Lifecycle ?? PluginLifecycle.NotInstalled;

    [Parameter, EditorRequired]
    public string UiId { get; set; } = string.Empty;

    private string Label => this.Current.State switch
    {
        "not-installed" => this.L["NotInstalled"],
        "installed" => this.L["AiInstalled"],
        "update-available" => this.L["PluginInstalledUpdate", this.Current.UpdateVersion!],
        "needs-approval" when this.Plugin is { Status: not PluginStatuses.NotApproved } => this.L["PluginState_" + this.Plugin.Status],
        "needs-restart" => this.L["PluginState_requires-restart"],
        "needs-permissions" => this.L["PluginState_permissions-pending"],
        "needs-licence" => this.L["PluginLicenseShort_needed"],
        "denied" => this.L["PluginState_permissions-denied"],
        "failed" => this.L["PluginState_failed"],
        "blocked" => this.L["PluginState_blocked-by-configuration"],
        var state => this.L["PluginLifecycle_" + state],
    };

    private StatusKind Kind => this.Current.State switch
    {
        "in-use" => StatusKind.Success,
        "failed" => StatusKind.Failed,
        "denied" or "blocked" => StatusKind.Disabled,
        "update-available" or "needs-restart" => StatusKind.Info,
        _ => StatusKind.Warning,
    };
}
