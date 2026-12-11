// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;

namespace ContextIndex.Core.Extensions;

/// <summary>
/// A UI contribution as the host shows it, checked and shortened (extension point <c>ui-contributions</c>, and the figures of
/// <c>top-bar-indicators</c> as kind <c>top-bar</c>).
/// </summary>
/// <param name="Key">
/// <c>&lt;plugin id&gt;/&lt;extension id&gt;/&lt;contribution id&gt;</c>; for a <c>top-bar-indicators</c> contribution
/// <c>&lt;plugin id&gt;/&lt;extension id&gt;</c>. Administrators hide a contribution by this key.
/// </param>
/// <param name="Point">The extension point it comes from (<c>ui-contributions</c> or <c>top-bar-indicators</c>).</param>
/// <param name="UiId">The stable UI id (<c>data-ui-id</c>): <c>plugins.&lt;plugin id&gt;.&lt;contribution id&gt;</c>.</param>
/// <param name="Route">Pages: the base-relative path (<c>/plugins/&lt;plugin id&gt;/&lt;id&gt;</c>); top-bar items: the page they open.</param>
/// <param name="Hidden">An administrator hid it (it is shown to nobody).</param>
/// <param name="Available">The plugin answered that it is available (and its licence allows it).</param>
/// <param name="Problem">Why it is not available (administrators only).</param>
public sealed record UiContributionView(string Key, string Point, string PluginId, string PluginName, string Id, string Kind, string Title, string? Description,
    string? Slot, string Audience, string? Icon, string UiId, string? Route, int Order, bool Hidden, bool Available, string? Problem)
{
    /// <summary>Settings: <see cref="UiSettingsScopes"/>.</summary>
    public string? SettingsScope { get; init; }

    /// <summary>Themes: the value of the <c>data-ci-theme</c> attribute (<c>&lt;plugin id&gt;/&lt;contribution id&gt;</c>) and the base theme.</summary>
    public string? ThemeId { get; init; }

    public string? ThemeBase { get; init; }
}

/// <summary>The content of one contribution for the current user.</summary>
/// <param name="Failed">The plugin failed, was too slow or answered with something invalid: the host shows an error card.</param>
public sealed record UiRenderedContribution(UiContributionView Contribution, UiContent Content, bool Failed);

/// <summary>An action (a button of a contribution's content).</summary>
public sealed record UiActionRequest(string Key, string ActionId, string? ProjectId = null);

/// <summary>The outcome of an action.</summary>
public sealed record UiActionOutcome(string Key, string ActionId, bool Succeeded, string? Message)
{
    /// <summary>The file the action generated (plugin API 1.6), or null: download it from <see cref="UiDownloadLink.Url"/> within its lifetime.</summary>
    public UiDownloadLink? Download { get; init; }
}

/// <summary>
/// A short-lived download link of a file a plugin's action generated (<see cref="UiActionResult.Download"/>): bound to the user who pressed the
/// button, valid until <see cref="ExpiresAt"/>, always served as an attachment.
/// </summary>
/// <param name="Url">The base-relative path (<c>/api/v1/ui-contributions/downloads/&lt;token&gt;</c>).</param>
/// <param name="Sha256">The SHA-256 of the content (lower-case hex), also in the audit entries.</param>
public sealed record UiDownloadLink(string Url, string FileName, string MediaType, long SizeBytes, string Sha256, DateTimeOffset ExpiresAt);

/// <summary>A file of a download link, read for its user.</summary>
public sealed record UiDownloadFile(string Key, string FileName, string MediaType, byte[] Content, string Sha256);

/// <summary>An administrator hides or shows a contribution.</summary>
public sealed record UiVisibilityRequest(string Key, bool Hidden);

/// <summary>A theme of the theme switch (ContextIndex itself has the light theme only; every other theme is a plugin's).</summary>
/// <param name="Id">The value of the <c>data-ci-theme</c> attribute.</param>
/// <param name="Base">"light" or "dark".</param>
public sealed record UiThemeView(string Id, string Title, string Base, string UiId)
{
    /// <summary>
    /// The dark theme among the themes of the switch (in their order): the first one with a dark base, or null. It follows the operating
    /// system's dark preference for users who chose no theme, takes over the built-in dark theme of earlier versions, and is the other
    /// theme of the sign-in pages' button.
    /// </summary>
    public static UiThemeView? DarkOf(IEnumerable<UiThemeView> themes) => themes.FirstOrDefault(t => t.Base == "dark");
}

/// <summary>Why an active plugin's themes are not in the theme switch (<see cref="UiThemePluginState.Withheld"/>).</summary>
public static class UiThemeWithheld
{
    /// <summary>The plugin's ui-contributions provider is not selected under Extension points.</summary>
    public const string NotSelected = "not-selected";

    /// <summary>The host refuses the plugin for its licence (a paid plugin without a usable licence, or a check that is still running).</summary>
    public const string Licence = "licence";

    /// <summary>The plugin answered that its themes are not available (its own reason in <see cref="UiThemePluginState.Problem"/>).</summary>
    public const string Unavailable = "unavailable";

    /// <summary>An administrator hid the plugin's themes for everyone.</summary>
    public const string Hidden = "hidden";

    /// <summary>
    /// The plugin is installed but not active (<see cref="UiThemePluginState.Active"/> false): it is not approved yet (or waits for its
    /// permissions, a restart or failed to load) - its row under Plugin assemblies says which and approves it.
    /// </summary>
    public const string NotApproved = "not-approved";
}

/// <summary>
/// The state of a plugin's themes for the theme switch (its dialog about the Dark Mode plugin): whether the plugin is active (installed,
/// approved, loaded), and why its themes are not offered now.
/// </summary>
/// <param name="Active">The plugin is active. False: not installed, not approved or deactivated (the dialog offers the plugin catalog).</param>
/// <param name="Withheld">Why an active plugin's themes are not offered (<see cref="UiThemeWithheld"/>); null when they are offered.</param>
/// <param name="Problem">The reason in plain text (the host's licence verdict or the plugin's own answer; administrators only), or null.</param>
public sealed record UiThemePluginState(bool Active, string? Withheld, string? Problem)
{
    /// <summary>The plugin is not active.</summary>
    public static UiThemePluginState NotActive { get; } = new(false, null, null);

    /// <summary>The plugin is installed but not active (<see cref="UiThemeWithheld.NotApproved"/>).</summary>
    public static UiThemePluginState InstalledNotActive { get; } = new(false, UiThemeWithheld.NotApproved, null);

    /// <summary>Installed but not approved (or not loaded): the dialog leads to the plugin's row to approve it, not to the store.</summary>
    public bool InstalledNotApproved => !Active && Withheld == UiThemeWithheld.NotApproved;

    /// <summary>
    /// The contribution key (<c>&lt;plugin id&gt;/&lt;extension id&gt;</c>) an administrator adds to the selection of <c>ui-contributions</c> to
    /// switch the plugin's themes on (the dialog's "Switch on and use it"); null when the plugin is not active or contributes no provider.
    /// </summary>
    public string? SelectionKey { get; init; }

    /// <summary>The theme contributions an administrator hid for everyone (<see cref="UiThemeWithheld.Hidden"/>): "Show it again" shows them.</summary>
    public IReadOnlyList<string> HiddenKeys { get; init; } = [];

    /// <summary>Who hid the themes (the administrator's display name), or null when that is not recorded (hidden before it was).</summary>
    public string? HiddenBy { get; init; }

    /// <summary>When the themes were hidden, or null when that is not recorded.</summary>
    public DateTimeOffset? HiddenAt { get; init; }
}

/// <summary>
/// The host side of the extension point <c>ui-contributions</c>: which contributions a user sees (selected, licensed, available according to
/// the plugin, not hidden, in the audience), their checked content, their actions (audited), their settings (validated, stored, audited), the
/// themes and the administrators' hide list (audited). Never throws for a failing plugin: its contribution shows an error card.
/// </summary>
public interface IUiContributions
{
    /// <summary>
    /// The contributions <paramref name="scope"/> can see now. With <paramref name="all"/> (administrators only): every contribution of the
    /// selected providers and of <c>top-bar-indicators</c>, with the hidden ones and those that are not available.
    /// </summary>
    Task<IReadOnlyList<UiContributionView>> ListAsync(AccessScope scope, bool all, CancellationToken cancellationToken);

    /// <summary>The visible contributions of one kind (and slot) for <paramref name="scope"/>, in their order.</summary>
    Task<IReadOnlyList<UiContributionView>> VisibleAsync(AccessScope scope, string kind, string? slot, string? projectId, CancellationToken cancellationToken);

    /// <summary>The content of a visible contribution (NotFoundException when it is not visible to the caller).</summary>
    Task<UiRenderedContribution> RenderAsync(AccessScope scope, string key, string? projectId, CancellationToken cancellationToken);

    /// <summary>Runs an action of a visible contribution (audited <c>ui-contribution.action</c>; refused for read-only API keys).</summary>
    Task<UiActionOutcome> InvokeAsync(AccessScope scope, UiActionRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// The file of a download link the caller received from an action (<see cref="UiActionOutcome.Download"/>; audited
    /// <c>ui-contribution.file-downloaded</c>). NotFoundException when the token is unknown, expired or another user's.
    /// </summary>
    Task<UiDownloadFile> OpenDownloadAsync(AccessScope scope, string? token, CancellationToken cancellationToken);

    /// <summary>The form of a visible settings section with its stored values.</summary>
    Task<TopBarSettingsView> GetSettingsAsync(AccessScope scope, string key, CancellationToken cancellationToken);

    /// <summary>Stores a settings section's values (validated against its form; audited <c>ui-contribution.settings-changed</c> with old → new).</summary>
    Task<TopBarSettingsView> SaveSettingsAsync(AccessScope scope, TopBarSettingsRequest request, CancellationToken cancellationToken);

    /// <summary>Hides or shows a contribution for everyone (administrators; audited <c>ui-contribution.visibility-changed</c>).</summary>
    Task<UiContributionView> SetHiddenAsync(AccessScope scope, UiVisibilityRequest request, CancellationToken cancellationToken);

    /// <summary>The keys administrators hid (read by the top bar's <c>top-bar-indicators</c> figures).</summary>
    IReadOnlySet<string> HiddenKeys();

    /// <summary>The themes of the theme switch (available, not hidden).</summary>
    Task<IReadOnlyList<UiThemeView>> ThemesAsync(CancellationToken cancellationToken);

    /// <summary>The style sheet of the themes (only <c>--ci-*</c> colour tokens, written by the host) and its version tag.</summary>
    Task<(string Css, string ETag)> ThemeStylesheetAsync(CancellationToken cancellationToken);

    /// <summary>Counts a theme chosen in the theme switch (usage statistics; no state change).</summary>
    void CountThemeChosen(bool pluginTheme);

    /// <summary>
    /// Whether a plugin is active and why its themes are not offered now (the theme switch's dialog about the Dark Mode plugin, so that it does
    /// not ask to install a plugin that is installed). Never throws for a failing plugin.
    /// </summary>
    Task<UiThemePluginState> ThemePluginStateAsync(string pluginId, CancellationToken cancellationToken) => Task.FromResult(UiThemePluginState.NotActive);

    /// <summary>
    /// Raised (on a background thread) after the contributions may have changed: a plugin was activated, revoked or unloaded, a selection
    /// under Extension points or the hide list changed. Open pages read the themes again (the theme switch), without a reload.
    /// </summary>
    event Action? Changed
    {
        add { }
        remove { }
    }
}
