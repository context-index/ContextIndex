// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// Left-to-right values inside translated text. A monospace element that holds a translated sentence has the classes <c>ci-mono ci-mono-text</c>
/// (it follows the direction of the page, rtl.css), and each Latin value in the sentence goes through <see cref="Ltr"/>.
/// </summary>
public static class BidiText
{
    /// <summary>U+2066 LEFT-TO-RIGHT ISOLATE and U+2069 POP DIRECTIONAL ISOLATE.</summary>
    internal const char LeftToRightIsolate = '\u2066', PopDirectionalIsolate = '\u2069';

    /// <summary>
    /// A value such as "2.6 GB" or "Vulkan 1.4.325" that keeps its own order inside right-to-left text (without the isolate Arabic shows "GB 2.6");
    /// in left-to-right languages the value is returned unchanged.
    /// </summary>
    public static string Ltr(string value) =>
        CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft ? LeftToRightIsolate + value + PopDirectionalIsolate : value;
}
