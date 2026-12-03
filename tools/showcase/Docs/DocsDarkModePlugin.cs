// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// A documentation stand-in for the Dark Mode plugin (<c>contextindex.dark-mode</c>, private source; extension point
/// <c>ui-contributions</c>, kind theme): the same theme id, title and colour tokens (the dark palette of the design system, docs/design-system.md),
/// always available (no licence check). ContextIndex itself has the light theme only, so the documentation screenshots are light; only the
/// captures of the Dark Mode page (<c>dark-mode/*</c>, light and dark variants) offer this theme to the host, while <see cref="Enabled"/> is set.
/// Everything around it (the theme switch, the style sheet the host writes, the theme applied before the first paint) is the product's real code.
/// </summary>
public sealed class DocsDarkModePlugin : IUiContributionProvider
{
    public const string PluginId = "contextindex.dark-mode";
    public const string PluginName = "Dark Mode";
    public const string ThemeId = "dark";

    /// <summary>Whether the host sees the stand-in (set around the captures of the Dark Mode page only).</summary>
    public static volatile bool Enabled;

    public string Id => "appearance";
    public string DisplayName => PluginName;

    /// <summary>The dark theme's colour tokens: every colour token of tokens.css (85), as the plugin sets them.</summary>
    public static IReadOnlyDictionary<string, string> Tokens { get; } = new Dictionary<string, string>
    {
        ["--ci-bg"] = "#0A0C10", ["--ci-sidebar"] = "#0C0F14", ["--ci-surface"] = "#0F1218",
        ["--ci-surface-2"] = "#121722", ["--ci-surface-3"] = "#18202D", ["--ci-inset"] = "#0A0D12",
        ["--ci-hover"] = "#121722", ["--ci-selected"] = "#131A25", ["--ci-border"] = "#1C2130",
        ["--ci-border-subtle"] = "#171C26", ["--ci-border-strong"] = "#2A3244", ["--ci-border-focus"] = "#647BA3",
        ["--ci-control-border"] = "#626E87", ["--ci-control-border-hover"] = "#75819A", ["--ci-text"] = "#E6E8EE",
        ["--ci-text-strong"] = "#F2F4F8", ["--ci-text-2"] = "#A9B1C2", ["--ci-text-muted"] = "#8A93A6",
        ["--ci-text-dim"] = "#838CA0", ["--ci-accent"] = "#5EEAD4", ["--ci-accent-hover"] = "#99F6E4",
        ["--ci-on-accent"] = "#04201C", ["--ci-accent-text"] = "#5EEAD4", ["--ci-accent-soft"] = "#142028",
        ["--ci-accent-soft-border"] = "#1E3A3A", ["--ci-accent-2"] = "#A78BFA", ["--ci-accent-2-text"] = "#C4B2FF",
        ["--ci-accent-2-soft"] = "#12101A", ["--ci-accent-2-border"] = "#2E2747", ["--ci-inverse-bg"] = "#E6E8EE",
        ["--ci-inverse-text"] = "#0A0C10", ["--ci-brand-frame"] = "#5EEAD4", ["--ci-brand-lines"] = "#E6E8EE",
        ["--ci-brand-dot"] = "#A78BFA", ["--ci-brand-word"] = "#E6E8EE", ["--ci-brand-word-accent"] = "#5EEAD4",
        ["--ci-success"] = "#5EEAD4", ["--ci-success-text"] = "#5EEAD4", ["--ci-success-soft"] = "#0E1A19",
        ["--ci-success-border"] = "#1E4A44", ["--ci-info"] = "#7CB4FF", ["--ci-info-text"] = "#9CC4FF",
        ["--ci-info-soft"] = "#0E1522", ["--ci-info-border"] = "#1E3350", ["--ci-warning"] = "#F5C76B",
        ["--ci-warning-text"] = "#F5C76B", ["--ci-warning-soft"] = "#15130C", ["--ci-warning-border"] = "#3A3220",
        ["--ci-warning-strong-border"] = "#5B4A22", ["--ci-error"] = "#FF8A8A", ["--ci-error-text"] = "#FF9C9C",
        ["--ci-error-soft"] = "#160F12", ["--ci-error-border"] = "#3A1F25", ["--ci-neutral-text"] = "#A9B1C2",
        ["--ci-neutral-soft"] = "#141924", ["--ci-neutral-border"] = "#2A3244", ["--ci-chart-1"] = "#5EEAD4",
        ["--ci-chart-2"] = "#7CB4FF", ["--ci-chart-3"] = "#A78BFA", ["--ci-chart-4"] = "#F5C76B",
        ["--ci-chart-error"] = "#FF8A8A", ["--ci-chart-grid"] = "#1A1F2B", ["--ci-chart-axis"] = "#262D3D",
        ["--ci-track"] = "#1A2232", ["--ci-code-bg"] = "#0A0D12", ["--ci-code-text"] = "#D7DCE5",
        ["--ci-line-number"] = "#838CA0", ["--ci-code-keyword"] = "#C4B2FF", ["--ci-code-string"] = "#8FD9A8",
        ["--ci-code-comment"] = "#8A93A6", ["--ci-code-number"] = "#F5C76B", ["--ci-code-type"] = "#7CB4FF",
        ["--ci-code-attr"] = "#5EEAD4", ["--ci-line-highlight"] = "rgba(245, 199, 107, 0.12)", ["--ci-mark-bg"] = "rgba(94, 234, 212, 0.16)",
        ["--ci-mark-text"] = "#E6E8EE", ["--ci-grid-line"] = "rgba(255, 255, 255, 0.035)", ["--ci-glow-1"] = "rgba(94, 234, 212, 0.16)",
        ["--ci-glow-2"] = "rgba(167, 139, 250, 0.08)", ["--ci-hero-bg"] = "#0D1219", ["--ci-hero-border"] = "#22304A",
        ["--ci-scrim"] = "rgba(4, 6, 10, 0.68)", ["--ci-shadow-color"] = "rgba(0, 0, 0, 0.55)", ["--ci-scrollbar"] = "#2A3244",
        ["--ci-motion-shine"] = "rgba(255, 255, 255, 0.07)",
    };

    public IReadOnlyList<UiContribution> GetContributions() =>
    [
        new(ThemeId, UiContributionKinds.Theme, PluginName)
        {
            Description = "The dark theme of ContextIndex: every colour token, checked against WCAG 2.2 AA.",
            Order = -100,
            Theme = new UiTheme("dark", Tokens),
        },
    ];

    public Task<UiAvailability> GetAvailabilityAsync(UiRequest request, CancellationToken cancellationToken) => Task.FromResult(UiAvailability.All);

    public Task<UiContent> RenderAsync(UiRequest request, CancellationToken cancellationToken) => Task.FromResult(UiContent.Empty);

    public Task<UiActionResult> InvokeActionAsync(UiRequest request, string actionId, CancellationToken cancellationToken) =>
        Task.FromResult(new UiActionResult(""));

    public Task<TopBarSettingsForm> GetSettingsAsync(UiRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new TopBarSettingsForm(PluginName, "", []));
}
