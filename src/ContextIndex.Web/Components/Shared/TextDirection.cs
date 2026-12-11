// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// The text direction of content whose language is not the interface's (chat answers, questions, titles). The majority of its words decides,
/// not the first letter: an Arabic sentence often starts with a product name ("ContextIndex ..."), and <c>unicode-bidi: plaintext</c> would
/// lay it out left-to-right.
/// </summary>
public static partial class TextDirection
{
    public const string RightToLeft = "rtl";
    public const string LeftToRight = "ltr";

    /// <summary>
    /// <c>rtl</c> or <c>ltr</c> for the <c>dir</c> attribute: by the first letter of each word, the direction most words have (a tie: the
    /// first letter's); inline code, citation markers, URLs and numbers do not count. Null without a letter (the surrounding direction stays).
    /// </summary>
    public static string? Of(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var prose = Ignored().Replace(text, " ");
        int rtl = 0, ltr = 0;
        bool? first = null;
        var counted = false;
        foreach (var rune in prose.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune)) counted = false;
            else if (!counted && Rune.IsLetter(rune))
            {
                counted = true;
                var right = IsRightToLeft(rune);
                first ??= right;
                if (right) rtl++;
                else ltr++;
            }
        }
        if (first is null) return null;
        return rtl > ltr || (rtl == ltr && first.Value) ? RightToLeft : LeftToRight;
    }

    /// <summary>Hebrew, Arabic, Syriac, Thaana, N'Ko and their presentation forms, and the right-to-left scripts of the supplementary planes.</summary>
    private static bool IsRightToLeft(Rune letter) => letter.Value is >= 0x0590 and <= 0x08FF or >= 0xFB1D and <= 0xFDFF or >= 0xFE70 and <= 0xFEFF
        or >= 0x10800 and <= 0x10FFF or >= 0x1E800 and <= 0x1EFFF;

    /// <summary>Code between backticks, citation markers and URLs.</summary>
    [GeneratedRegex(@"(?<ticks>`+)[\s\S]*?\k<ticks>|" + ChatMarkdown.CitationPattern + @"|(?:(?:https?|ftp|file)://|mailto:|www\.)[!-~]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Ignored();
}
