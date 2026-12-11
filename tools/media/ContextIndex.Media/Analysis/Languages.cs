// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Analysis;

public sealed record UiLanguage(string Code, bool RightToLeft)
{
    public string Direction => RightToLeft ? "rtl" : "ltr";
}

/// <summary>
/// The UI languages, discovered from the application (never a list in this tool): the <c>new("de", "Deutsch", "ch.svg", false)</c>
/// entries of <c>UiLanguages.cs</c> (code and writing direction, in the picker's order), else the suffixes of the resource files
/// (<c>SharedResource.de.resx</c>; the neutral file is English, Arabic, Hebrew, Persian and Urdu are right-to-left).
/// </summary>
public static partial class LanguageCatalog
{
    [GeneratedRegex("""new\("(?<code>[a-z]{2,3})",\s*"[^"]*",\s*"[^"]*",\s*(?<rtl>true|false)\)""")]
    private static partial Regex Entry();

    public static IReadOnlyList<UiLanguage> Discover(IRepoFiles files, MediaConfig config)
    {
        if (files.ReadText(config.Web.Languages) is { } source)
        {
            var found = Entry().Matches(source).Select(m => new UiLanguage(m.Groups["code"].Value, m.Groups["rtl"].Value == "true")).ToList();
            if (found.Count > 0) return found;
        }
        var codes = new List<string> { "en" };
        foreach (var file in files.List(config.Web.Resources))
        {
            var name = Path.GetFileName(file);
            foreach (var set in config.Web.ResourceSets)
                if (name.StartsWith(set + ".", StringComparison.Ordinal) && name.EndsWith(".resx", StringComparison.Ordinal) && name.Length > set.Length + 6)
                {
                    var middle = name[(set.Length + 1)..^5];
                    if (middle.Length is >= 2 and <= 3 && !codes.Contains(middle)) codes.Add(middle);
                }
        }
        return codes.Select(c => new UiLanguage(c, c is "ar" or "he" or "fa" or "ur")).ToList();
    }
}
