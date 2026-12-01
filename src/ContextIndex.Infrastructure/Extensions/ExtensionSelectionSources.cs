// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Infrastructure.Extensions;

/// <summary>Where a selection change came from: recorded as "via: ..." in its audit entry (<c>extension-point.selection-changed</c>).</summary>
public static class ExtensionSelectionSources
{
    /// <summary>"Switch on and use it" (or its Undo) in the theme switch's dialog about the Dark Mode plugin.</summary>
    public const string ThemeDialog = "theme-dialog";

    /// <summary>The Features tab of Administration → Plugins (what plugins can change).</summary>
    public const string Features = "features";

    /// <summary>Whether <paramref name="via"/> is one of the known sources (anything else is not written into the audit entry).</summary>
    public const string PluginDetail = "plugin-detail";

    public static bool IsKnown(string? via) => via is ThemeDialog or Features or PluginDetail;
}
