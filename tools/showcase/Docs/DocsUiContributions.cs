// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The host's UI contributions (<see cref="UiContributionService"/>, the product's real code) with one documentation stand-in: while
/// <see cref="DarkModeInstalledNotSelected"/> is set, the Dark Mode plugin counts as installed but not selected under Extension points, so the
/// dialog of the theme switch's dark entry shows that state (<c>dark-mode/dialog-ready</c>; "Switch on and use it" selects the stand-in's key and
/// its Undo removes it again). Everything else is passed through.
/// </summary>
public sealed class DocsUiContributions(UiContributionService inner) : IUiContributions
{
    /// <summary>Set around the capture of the dialog for an installed plugin only.</summary>
    public static volatile bool DarkModeInstalledNotSelected;

    /// <summary>Set around the capture of the dialog for an installed plugin that is not approved yet (<c>interface/dark-mode-dialog-not-approved</c>).</summary>
    public static volatile bool DarkModeInstalledNotApproved;

    public static void Register(IServiceCollection services) =>
        services.AddSingleton<IUiContributions>(sp => new DocsUiContributions(sp.GetRequiredService<UiContributionService>()));

    public Task<UiThemePluginState> ThemePluginStateAsync(string pluginId, CancellationToken cancellationToken) =>
        DarkModeInstalledNotSelected && pluginId == DocsDarkModePlugin.PluginId
            ? Task.FromResult(new UiThemePluginState(true, UiThemeWithheld.NotSelected, null)
            {
                SelectionKey = ContextIndex.Core.Plugins.PluginExtensionPoints.ContributionKey(DocsDarkModePlugin.PluginId, "appearance"),
            })
            : DarkModeInstalledNotApproved && pluginId == DocsDarkModePlugin.PluginId
                ? Task.FromResult(UiThemePluginState.InstalledNotActive)
                : inner.ThemePluginStateAsync(pluginId, cancellationToken);

    public event Action? Changed
    {
        add => inner.Changed += value;
        remove => inner.Changed -= value;
    }

    public Task<IReadOnlyList<UiContributionView>> ListAsync(AccessScope scope, bool all, CancellationToken cancellationToken) => inner.ListAsync(scope, all, cancellationToken);

    public Task<IReadOnlyList<UiContributionView>> VisibleAsync(AccessScope scope, string kind, string? slot, string? projectId, CancellationToken cancellationToken) =>
        inner.VisibleAsync(scope, kind, slot, projectId, cancellationToken);

    public Task<UiRenderedContribution> RenderAsync(AccessScope scope, string key, string? projectId, CancellationToken cancellationToken) =>
        inner.RenderAsync(scope, key, projectId, cancellationToken);

    public Task<UiActionOutcome> InvokeAsync(AccessScope scope, UiActionRequest request, CancellationToken cancellationToken) => inner.InvokeAsync(scope, request, cancellationToken);

    public Task<UiDownloadFile> OpenDownloadAsync(AccessScope scope, string? token, CancellationToken cancellationToken) => inner.OpenDownloadAsync(scope, token, cancellationToken);

    public Task<TopBarSettingsView> GetSettingsAsync(AccessScope scope, string key, CancellationToken cancellationToken) => inner.GetSettingsAsync(scope, key, cancellationToken);

    public Task<TopBarSettingsView> SaveSettingsAsync(AccessScope scope, TopBarSettingsRequest request, CancellationToken cancellationToken) =>
        inner.SaveSettingsAsync(scope, request, cancellationToken);

    public Task<UiContributionView> SetHiddenAsync(AccessScope scope, UiVisibilityRequest request, CancellationToken cancellationToken) =>
        inner.SetHiddenAsync(scope, request, cancellationToken);

    public IReadOnlySet<string> HiddenKeys() => inner.HiddenKeys();

    public Task<IReadOnlyList<UiThemeView>> ThemesAsync(CancellationToken cancellationToken) => inner.ThemesAsync(cancellationToken);

    public Task<(string Css, string ETag)> ThemeStylesheetAsync(CancellationToken cancellationToken) => inner.ThemeStylesheetAsync(cancellationToken);

    public void CountThemeChosen(bool pluginTheme) => inner.CountThemeChosen(pluginTheme);
}
