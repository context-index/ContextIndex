// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Code;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class PluginSettingsPage
{
    private IReadOnlyList<PluginApprovalInfo> approvals = [];
    private IReadOnlyList<PluginLicenseEntry> licenseEntries = [];
    private string directory = "";
    private bool enabled;
    private bool busy;
    private int configurationApprovals;
    private string? revealed;

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        var fragment = new Uri(this.Navigation.Uri).Fragment.TrimStart('#');
        if (fragment.Length == 0 || this.revealed == fragment) return;
        try
        {
            if (await this.JS.InvokeAsync<bool>("ci.reveal", [Uri.UnescapeDataString(fragment)])) this.revealed = fragment;
        }
        catch (Microsoft.JSInterop.JSDisconnectedException) { }
        catch (InvalidOperationException) { }
    }

    protected override Task OnInitializedAsync() => LoadAsync();
    protected override Task OnPluginsChangedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        await TryAsync(async () =>
        {
            var overview = await QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<PluginAdministrationService>().GetOverviewAsync(scope, ct));
            this.approvals = overview.Approvals;
            this.enabled = overview.LoadingEnabled;
            this.directory = overview.Directory;
            this.configurationApprovals = overview.ConfigurationApprovalCount;
            this.licenseEntries = await QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<PluginLicenseService>().ListAsync(ct));
        });
    }

    private async Task RevokeAsync(string sha256, string name)
    {
        if (!await Confirm.AskAsync(L["Revoke"], L["PluginRevokeConfirm", name], L["Revoke"], L["Cancel"])) return;
        busy = true;
        PluginActionResult? result = null;
        var ok = await TryAsync(async () => result = await QueryAdminAsync((sp, scope, ct) => sp.GetRequiredService<PluginAdministrationService>().RevokeAsync(scope, sha256, ct)));
        busy = false;
        if (ok && result is not null)
        {
            Toast.Add(result.Message, result.Outcome == "restart-required" ? ToastLevel.Warning : ToastLevel.Success);

        }
        await LoadAsync();
    }

}
