// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// The themes of the end-to-end host. ContextIndex has the light theme only; the dark theme is the Dark Mode plugin's, which the
/// test host does not install. <c>ci.theme.set("dark")</c> therefore applies the light theme (js/ci.js), and a test that loops over
/// "light" and "dark" checks that a dark request without the plugin stays fully readable in the light theme.
/// </summary>
public static class Themes
{
    /// <summary>The theme in effect after asking for <paramref name="requested"/>: always the light theme without a dark plugin theme.</summary>
    public static string Effective(string requested) => "light";
}
