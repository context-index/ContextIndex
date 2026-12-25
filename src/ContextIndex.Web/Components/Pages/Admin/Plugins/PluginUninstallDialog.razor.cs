// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.AspNetCore.Components;

namespace ContextIndex.Web.Components.Pages.Admin.Plugins;

public partial class PluginUninstallDialog
{
    /// <summary>Raised after the plugin was removed (the page reloads).</summary>
    [Parameter]
    public EventCallback<PluginUninstallResult> OnRemoved { get; set; }

    private readonly HashSet<string> selected = new(StringComparer.Ordinal);
    private IReadOnlyList<PluginDataKindInfo>? data;
    private string pluginId = "";
    private string? typed;
    private bool open;
    private bool loading;
    private bool busy;

    private bool CanRemove => !busy && !loading && (selected.Count == 0 || string.Equals(typed?.Trim(), pluginId, StringComparison.Ordinal));

    /// <summary>Opens the dialog for a plugin and lists its data; nothing is selected.</summary>
    public void Open(PluginInfo plugin)
    {
        var id = plugin.PluginId ?? plugin.ExpectedPluginId;
        pluginId = id;
        data = null;
        selected.Clear();
        typed = null;
        busy = false;
        loading = true;
        open = true;
        StateHasChanged();
        _ = InvokeAsync(() => LoadAsync(id));
    }

    private async Task LoadAsync(string id)
    {
        PluginUninstallPreview? preview = null;
        await TryAsync(async () => preview = await QueryAdminAsync((sp, scope, ct) => sp.Get<PluginUninstallService>().PreviewAsync(scope, id, ct)));
        // The dialog was opened for another plugin meanwhile.
        if (id != pluginId) return;
        data = preview?.Data.Where(d => d.Count > 0).ToList();
        loading = false;
        StateHasChanged();
    }

    private void Select(string kind, bool value)
    {
        if (value) selected.Add(kind);
        else selected.Remove(kind);
    }

    private async Task RemoveAsync()
    {
        if (!CanRemove) return;
        busy = true;
        var id = pluginId;
        string[] kinds = [.. selected];
        var confirm = typed?.Trim();
        PluginUninstallResult? result = null;
        if (await TryAsync(async () => result = await QueryAdminAsync((sp, scope, ct) => sp.Get<PluginUninstallService>().UninstallAsync(scope, id, kinds, confirm, ct)))
            && result is { } removed)
        {
            open = false;
            var restart = removed.Outcome == "restart-required";
            Toast.Add(restart ? L["PluginUninstalledRestart", id] : L["PluginUninstalled", id], restart ? ToastLevel.Warning : ToastLevel.Success);
            if (removed.Failed.Count > 0)
                Toast.Add(L["PluginUninstallDeleteFailed", string.Join(", ", removed.Failed.Select(Label))], ToastLevel.Error);
            await OnRemoved.InvokeAsync(removed);
        }
        busy = false;
    }

    private string Label(string kind) => kind switch
    {
        PluginDataKindNames.DataStore => L["PluginUninstallKindDataStore"],
        PluginDataKindNames.ProtectedStore => L["PluginUninstallKindProtectedStore"],
        PluginDataKindNames.Credentials => L["PluginUninstallKindCredentials"],
        PluginDataKindNames.Permissions => L["PluginUninstallKindPermissions"],
        PluginDataKindNames.Licence => L["PluginUninstallKindLicence"],
        PluginDataKindNames.Selections => L["PluginUninstallKindSelections"],
        PluginDataKindNames.Settings => L["PluginUninstallKindSettings"],
        _ => L["PluginUninstallKindIndexedDocuments"],
    };

    private string Amount(PluginDataKindInfo item) => item.Bytes is { } bytes
        ? L["PluginUninstallItemsSize", item.Count, FileSizeLimits.FormatBytes(bytes)]
        : L["PluginUninstallItems", item.Count];
}
