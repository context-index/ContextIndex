// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Analyzers.Text;

/// <summary>
/// Tiny stop-word heuristic that distinguishes German from English documentation.
/// Returns null when the evidence is weak or mixed.
/// </summary>
internal static partial class LanguageHeuristics
{
    private const int MaxWords = 20000;
    private const int MinimumHits = 3;
    private const double DominanceRatio = 1.5;

    // Words that exist in both languages ("in", "an", "so", "was", "will") are deliberately excluded.
    private static readonly HashSet<string> German = new(StringComparer.Ordinal)
    {
        "der", "die", "das", "und", "nicht", "ist", "mit", "für", "fuer", "ein", "eine", "einen", "einer", "dem", "den",
        "des", "wird", "werden", "sind", "auf", "auch", "oder", "wenn", "bei", "zum", "zur", "nur", "noch", "über",
        "sich", "durch", "wie", "dass", "kann", "können", "aus", "vom", "beim", "wurde", "diese", "dieser", "dieses",
    };

    private static readonly HashSet<string> English = new(StringComparer.Ordinal)
    {
        "the", "and", "is", "with", "for", "not", "are", "this", "that", "of", "to", "be", "it", "on", "by", "from",
        "or", "when", "can", "which", "each", "has", "have", "been", "were", "these", "those", "into", "its", "their",
    };

    [GeneratedRegex(@"\p{L}+", RegexOptions.CultureInvariant)]
    private static partial Regex WordRegex();

    /// <summary>Returns "de", "en" or null.</summary>
    public static string? Detect(IEnumerable<string> texts)
    {
        int german = 0, english = 0, words = 0;
        foreach (var text in texts)
        {
            if (string.IsNullOrEmpty(text)) continue;
            foreach (Match match in WordRegex().Matches(text))
            {
                var word = match.Value.ToLowerInvariant();
                if (German.Contains(word)) german++;
                else if (English.Contains(word)) english++;
                if (++words >= MaxWords) return Decide(german, english);
            }
        }
        return Decide(german, english);
    }

    private static string? Decide(int german, int english)
    {
        if (german >= MinimumHits && german > english * DominanceRatio) return "de";
        if (english >= MinimumHits && english > german * DominanceRatio) return "en";
        return null;
    }
}
