// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Analyzers.Common;

/// <summary>
/// Parses hierarchical heading numbers such as <c>1.2.3 Customer Management</c>, <c>1.2.3. Title</c>,
/// <c>1.2.3) Title</c>, <c>1.2.3 - Title</c>, <c>§ 4.1 Title</c> or <c>A.1 Appendix</c>.
/// </summary>
public static partial class HeadingNumbering
{
    [GeneratedRegex(@"^\s*(?:§\s*)?(?<num>(?:[A-Z]|\d{1,4})(?:\.\d{1,4}){0,9})(?:\.|\)|:|\s+[-–—]|\s)\s*(?<title>\S.*?)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedRegex();

    /// <summary>Tries to split a heading into numbering and title. Returns false for unnumbered headings.</summary>
    public static bool TryParse(string headingText, out string numbering, out string title)
    {
        numbering = "";
        title = headingText.Trim();
        var match = NumberedRegex().Match(headingText);
        if (!match.Success) return false;
        var num = match.Groups["num"].Value;
        // A single capital letter alone ("A Title") is a normal word, not a numbering.
        if (num.Length == 1 && char.IsLetter(num[0])) return false;
        // Avoid treating years or plain numbers inside titles like "2024 Roadmap" as numbering only when
        // the number is long and there is no dot; accept "1 Introduction" (common) but not "2024 Roadmap".
        if (!num.Contains('.', StringComparison.Ordinal) && num.Length > 2) return false;
        numbering = num;
        title = match.Groups["title"].Value.Trim().TrimStart('-', '–', '—', ':', ')').Trim();
        if (title.Length == 0) { numbering = ""; title = headingText.Trim(); return false; }
        return true;
    }

    /// <summary>Parent numbering ("1.2" for "1.2.3"), or null for a root numbering.</summary>
    public static string? ParentOf(string numbering)
    {
        var idx = numbering.LastIndexOf('.');
        return idx <= 0 ? null : numbering[..idx];
    }

    public static int Depth(string numbering) => numbering.Count(c => c == '.') + 1;
}
