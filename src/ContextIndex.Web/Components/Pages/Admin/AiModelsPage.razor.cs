// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.AspNetCore.Components;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Web.Components.Shared.Chat;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Pages.Admin;

public partial class AiModelsPage
{
    private bool savingSettings;
    private bool SettingsDirty => !ReferenceEquals(this.settings, this.draft) &&
        System.Text.Json.JsonSerializer.Serialize(this.settings) != System.Text.Json.JsonSerializer.Serialize(this.draft);

    private async Task SaveSettingsAsync()
    {
        if (this.savingSettings || !this.SettingsDirty) return;
        this.savingSettings = true;
        try { await this.SaveAsync(this.draft, this.L["AiSettingsSaved"]); }
        finally { this.savingSettings = false; }
    }

    private PageTabs? pageTabs;
    private string TabUrl(string key) => this.Navigation.GetUriWithQueryParameter("tab", key);

    private string catalogQuery = "";
    internal static readonly PageTab[] Views =
    [
        new("loaded", "AiRtFilterLoaded"),
        new("installed", "AiInstalled"),
        new("find", "AiModelsTabFind"),
        new("settings", "AiSettings")
    ];

    internal static string? LegacyTab(string value) => value switch
    {
        "runtime" or "ai-status" => "loaded",
        "ai-catalog" or "ai-huggingface" => "find",
        "ai-other-models" or "ai-installed-catalog" => "installed",
        "hardware" or "plugin-acceleration" or "web-search" or "ai-settings" or "ai-offline" or "ai-secrets" => "settings",
        _ when RuntimeSettingAnchors.IsRuntimeField(value) => "settings",
        _ => null
    };

    /// <summary>
    /// A link from another page to a runtime setting (<c>/admin/ai-models#ai-rt-default-parallel-input</c>, e.g. from the chat's "Increase
    /// parallel chats"): the field exists only once the page has loaded, so it is scrolled to and focused then (once).
    /// </summary>
    private string? PrepareRuntimeAnchor(string fragment)
    {
        if (this.runtimeStatus is null && RuntimeSettingAnchors.IsRuntimeField(fragment)) return null;
        if (fragment == "ai-status") return "runtime";
        // A model's own field is in its editor: open it (the dialog focuses the field).
        if (RuntimeSettingAnchors.ModelOf(fragment, this.RuntimeModelChoices.Select(m => m.Ref)) is { } model
            && (this.editingModel != model || this.editingField != fragment))
        {
            this.editingModel = model;
            this.editingField = fragment;
            this.StateHasChanged();
        }
        return fragment;
    }

    private IEnumerable<ChatCatalogEntryView> CatalogForTab(string active) => (this.overview?.Catalog ?? [])
        .Where(entry => active != "installed" || entry.Installed is not null);

    private IReadOnlyList<InstalledChatModel> InstalledWithLicence =>
        (this.overview?.Catalog.Select(entry => entry.Installed).OfType<InstalledChatModel>() ?? [])
        .Concat(this.overview?.OtherInstalled ?? []).Where(model => !string.IsNullOrWhiteSpace(model.License))
        .OrderBy(model => model.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();

    private bool MatchesSearch(string? name, string id) =>
        name?.Contains(this.catalogQuery, StringComparison.OrdinalIgnoreCase) == true ||
        id.Contains(this.catalogQuery, StringComparison.OrdinalIgnoreCase);
}
