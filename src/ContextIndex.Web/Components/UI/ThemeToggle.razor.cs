// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.UI;

public partial class ThemeToggle : IDisposable
{
    [Inject]
    private IJSRuntime JS { get; set; } = default!;

    [Inject]
    private IStringLocalizer<SharedResource> L { get; set; } = default!;

    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    private const string Light = "light";
    private const string Dark = "dark";
    private string theme = Light;
    private string? plugin;
    private IReadOnlyList<ContextIndex.Core.Extensions.UiThemeView> themes = [];
    private ContextIndex.Core.Extensions.IUiContributions? ui;
    private ContextIndex.Core.Usage.FeatureUsageCounters? usage;
    private bool administrator;
    private bool dialog;
    private bool offeredCounted;
    private bool listening;
    private volatile bool disposed;
    /// <summary>The themes written into the page as "&lt;id&gt;=&lt;base&gt;" pairs (null: not yet in this circuit; App.razor wrote them on load).</summary>
    private string? offered;
    /// <summary>The state of the Dark Mode plugin when the dialog opened (null: not active, the dialog offers the plugin catalog).</summary>
    private ContextIndex.Core.Extensions.UiThemePluginState? installed;

    [Parameter]
    public string? Class { get; set; }

    [CascadingParameter]
    private Task<AuthenticationState>? Authentication { get; set; }

    /// <summary>No plugin offers a dark theme: "Dark theme" opens the dialog about the Dark Mode plugin.</summary>
    private bool NoDarkTheme => ContextIndex.Core.Extensions.UiThemeView.DarkOf(themes) is null;

    protected override async Task OnInitializedAsync()
    {
        this.ui = RenderServices.Optional<ContextIndex.Core.Extensions.IUiContributions>(Services);
        this.usage = RenderServices.Optional<ContextIndex.Core.Usage.FeatureUsageCounters>(Services);
        if (Authentication is null) return;
        try
        {
            this.administrator = (await Authentication).User.IsInRole(Roles.Administrator);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            this.administrator = false;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender || !RendererInfo.IsInteractive) return;
        if (this.ui is not null && !this.disposed)
        {
            this.ui.Changed += OnContributionsChanged;
            this.listening = true;
        }
        await RefreshAsync();
        if (this.NoDarkTheme && !this.offeredCounted)
        {
            this.offeredCounted = true;
            this.usage?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "theme.dark-mode-entry.offered");
        }
        StateHasChanged();
    }

    /// <summary>
    /// Reads the offered themes again. When they changed since they were last written into the page (a plugin activated, selected, hidden or
    /// licensed while the page is open), writes them and the link to the style sheet with its new version (ci.theme.offer); then reads the
    /// theme in effect.
    /// </summary>
    private async Task RefreshAsync()
    {
        try
        {
            this.themes = this.ui is null ? [] : await this.ui.ThemesAsync(CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            this.themes = [];
        }
        try
        {
            var list = string.Join(' ', this.themes.Select(t => t.Id + "=" + t.Base));
            if (list != this.offered)
            {
                string? href = null;
                if (this.themes.Count > 0 && this.ui is not null)
                {
                    try
                    {
                        href = "plugin-themes.css?v=" + (await this.ui.ThemeStylesheetAsync(CancellationToken.None)).ETag.Trim('"');
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        href = null;
                    }
                }
                // A theme that arrived while the page is open (the first reading of the circuit only confirms what App.razor wrote).
                if (this.offered is not null && this.themes.Any(t => !this.offered.Split(' ').Contains(t.Id + "=" + t.Base)))
                    this.usage?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "theme.plugin-theme.arrived-live");
                await JS.InvokeVoidAsync("ci.theme.offer", list.Length == 0 ? null : list, ContextIndex.Core.Extensions.UiThemeView.DarkOf(this.themes)?.Id, href);
                this.offered = list;
            }
            this.theme = await JS.InvokeAsync<string>("ci.theme.get") == Dark ? Dark : Light;
            this.plugin = await JS.InvokeAsync<string?>("ci.theme.plugin");
            // A plugin theme that is not offered now (plugin removed, hidden, licence or trial ended): the light theme shows; the choice stays
            // stored in the browser, so it comes back with the plugin.
            if (this.plugin is not null && this.themes.All(t => t.Id != this.plugin)) (this.plugin, this.theme) = (null, Light);
        }
        catch (JSException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (TaskCanceledException)
        {
        }
    }

    /// <summary>A plugin was activated, revoked or selected, or a theme was hidden or shown (on a background thread).</summary>
    private void OnContributionsChanged()
    {
        if (this.disposed) return;
        _ = InvokeAsync(async () =>
        {
            if (this.disposed) return;
            await RefreshAsync();
            if (!this.disposed) StateHasChanged();
        });
    }

    /// <summary>
    /// "Dark theme" (no dark plugin theme was offered when the menu opened): a dark theme offered by now is applied at once; otherwise the
    /// dialog explains where the dark theme comes from, or why the installed plugin does not offer it.
    /// </summary>
    private async Task DarkEntryAsync()
    {
        await RefreshAsync();
        if (ContextIndex.Core.Extensions.UiThemeView.DarkOf(this.themes) is { } dark)
        {
            this.usage?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "theme.dark-mode-entry.applied-directly");
            await ChooseAsync(dark.Id, dark.Base);
            return;
        }
        try
        {
            var state = this.ui is null ? null : await this.ui.ThemePluginStateAsync(DarkModePluginDialog.PluginId, CancellationToken.None);
            this.installed = state is { Active: true } or { InstalledNotApproved: true } ? state : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            this.installed = null;
        }
        this.dialog = true;
    }

    /// <summary>The theme this user had before the dialog switched Dark Mode on (Undo goes back to it).</summary>
    private (string? Plugin, string Base) beforeSwitchOn = (null, Light);

    /// <summary>
    /// The dialog switched the plugin's themes on (or showed them again): read the themes (the selection reaches the theme list at once; a
    /// plugin's availability check may take a moment, so a few short retries) and apply the dark one for this user. Other users keep theirs.
    /// </summary>
    private async Task<bool> UseSwitchedOnThemeAsync()
    {
        this.beforeSwitchOn = (this.plugin, this.plugin is null ? Light : this.themes.FirstOrDefault(t => t.Id == this.plugin)?.Base ?? Light);
        for (var attempt = 0; attempt < 10 && !this.disposed; attempt++)
        {
            await RefreshAsync();
            if (this.themes.FirstOrDefault(t => t.Id.StartsWith(DarkModePluginDialog.PluginId + "/", StringComparison.Ordinal) && t.Base == Dark) is { } dark)
            {
                await ChooseAsync(dark.Id, dark.Base);
                return this.plugin == dark.Id;
            }
            await Task.Delay(300);
        }
        return false;
    }

    /// <summary>The dialog's Undo: the theme this user had before (the light theme when it was the plugin's, which is withdrawn now).</summary>
    private async Task RestoreThemeAsync()
    {
        await RefreshAsync();
        var (id, baseTheme) = this.beforeSwitchOn;
        if (id is not null && this.themes.Any(t => t.Id == id)) await ChooseAsync(id, baseTheme);
        else await ChooseAsync(null, Light);
    }

    private async Task ChooseAsync(string? id, string baseTheme)
    {
        try
        {
            var applied = await JS.InvokeAsync<string?>("ci.theme.setPlugin", id, id is null ? null : baseTheme);
            this.plugin = id is null ? null : applied;
            this.theme = this.plugin is not null && baseTheme == Dark ? Dark : Light;
            this.ui?.CountThemeChosen(id is not null);
        }
        catch (JSException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
    }

    public void Dispose()
    {
        this.disposed = true;
        if (this.listening && this.ui is not null) this.ui.Changed -= OnContributionsChanged;
    }
}
