// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Web.Components.UI;

namespace ContextIndex.Web.Components.Shared;

/// <summary>How the host renders the plugins' UI contributions (extension point ui-contributions): icons and tones of the declarative model.</summary>
public static class PluginUi
{
    /// <summary>The host icon of a <see cref="UiIcons"/> name (unknown: the plug).</summary>
    public static string Icon(string? name) => name switch
    {
        "chart" => Icons.Chart, "gauge" => Icons.Gauge, "chip" => Icons.Chip, "activity" => Icons.Activity, "sparkle" => Icons.Sparkle,
        "shield" => Icons.Shield, "folder" => Icons.Folder, "search" => Icons.Search, "book" => Icons.Book, "bell" => Icons.Bell,
        "sliders" => Icons.Sliders, "database" => Icons.Database, "users" => Icons.Users, "heart" => Icons.Heart, "layers" => Icons.Layers,
        _ => Icons.Plug,
    };

    /// <summary>The host tone of a <see cref="UiTones"/> name.</summary>
    public static Tone Tone(string? tone) => tone switch
    {
        UiTones.Success => UI.Tone.Success, UiTones.Warning => UI.Tone.Warning, UiTones.Error => UI.Tone.Error, UiTones.Info => UI.Tone.Info,
        _ => UI.Tone.Neutral,
    };

    /// <summary>The CSS class suffix of a tone (figures, stats).</summary>
    public static string ToneClass(string? tone) => UiTones.All.Contains(tone ?? "") ? tone! : UiTones.Neutral;

    /// <summary>The UI id of a block with a key: <c>&lt;contribution ui id&gt;.&lt;key&gt;</c>.</summary>
    public static string? BlockId(string contributionUiId, UiBlock block) => block.Key is { } key ? contributionUiId + "." + key : null;

    /// <summary>Whether a link leaves ContextIndex (opened in a new tab).</summary>
    public static bool External(string href) => href.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
}
