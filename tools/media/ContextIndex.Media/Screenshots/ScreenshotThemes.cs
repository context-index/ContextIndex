// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Media.Screenshots;

/// <summary>
/// The themes of the documentation screenshots (owner decision 2026-12-04): every screenshot in the light theme (ContextIndex's own) and
/// in the dark theme (the Dark Mode plugin's, taken with its documentation stand-in tools/showcase/Docs/DocsDarkModePlugin.cs), so the
/// documentation site shows dark screenshots to a reader in the dark theme. The generator (tools/showcase) and the registry
/// (<see cref="ScreenshotStorageConfig"/>) both read this list.
/// </summary>
public static class ScreenshotThemes
{
    public const string Light = "light";
    public const string Dark = "dark";

    /// <summary>Every theme a screenshot is taken in, light first.</summary>
    public static readonly IReadOnlyList<string> All = [Light, Dark];

    /// <summary>
    /// The screenshots that exist in the light theme only: they show ContextIndex <em>without</em> a dark theme (the theme switch's
    /// "Dark theme" entry and the dialog it opens, which appear only while no plugin offers a dark theme, and the one-time notice that the
    /// light theme applies). A dark variant of them would show a state that cannot exist; the site shows their light image in both themes.
    /// </summary>
    public static readonly IReadOnlySet<string> LightOnly = new SortedSet<string>(StringComparer.Ordinal)
    {
        "interface/theme-switch",
        "interface/dark-mode-dialog",
        "interface/dark-mode-dialog-not-approved",
        "interface/dark-mode-notice",
        "dark-mode/dialog-ready",
        "dark-mode/dialog-done",
    };

    /// <summary>The themes of the screenshot <paramref name="id"/>.</summary>
    public static IReadOnlyList<string> Of(string id) => LightOnly.Contains(id) ? [Light] : All;
}
