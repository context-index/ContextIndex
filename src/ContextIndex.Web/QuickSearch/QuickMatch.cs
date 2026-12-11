// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;

namespace ContextIndex.Web.QuickSearch;

/// <summary>
/// Matching and ranking of the global search's in-memory candidates (page and setting labels, project names, conversation
/// titles): case- and accent-insensitive, every query word must occur. Exact names rank before prefixes, prefixes before
/// word starts, word starts before matches inside a word; shorter texts rank before longer ones.
/// </summary>
public static class QuickMatch
{
    private const CompareOptions Options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace | CompareOptions.IgnoreWidth;
    private static readonly CompareInfo Compare = CultureInfo.InvariantCulture.CompareInfo;

    /// <summary>The words of a query (at most 8, each at most 64 characters).</summary>
    public static IReadOnlyList<string> Tokens(string? query) =>
        (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.Length > 64 ? t[..64] : t).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToList();

    /// <summary>Lower-case text without diacritics (for comparisons).</summary>
    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Relevance of a candidate (0: no match). <paramref name="primary"/> are the names shown (in the UI language and in
    /// English); <paramref name="secondary"/> are texts that may also contain the query words (section, hint, keywords) and
    /// rank below a name match.
    /// </summary>
    public static double Score(string query, IEnumerable<string?> primary, IEnumerable<string?>? secondary = null)
    {
        var tokens = Tokens(query).Select(Normalize).Where(t => t.Length > 0).ToList();
        if (tokens.Count == 0) return 0;
        var whole = Normalize(string.Join(' ', tokens));
        var best = 0d;
        var names = primary.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => Normalize(p!)).ToList();
        foreach (var name in names) best = Math.Max(best, ScoreName(name, whole, tokens));
        if (best > 0 || secondary is null) return best;
        var combined = string.Join(" • ", names.Concat(secondary.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => Normalize(s!))));
        return tokens.All(t => combined.Contains(t, StringComparison.Ordinal)) ? 100 + tokens.Sum(t => WordStart(combined, t) ? 5 : 0) : 0;
    }

    private static double ScoreName(string name, string whole, IReadOnlyList<string> tokens)
    {
        if (name.Length == 0) return 0;
        if (name == whole) return 1000;
        // Shorter names first among equal kinds of match (at most 50 points).
        var brevity = 50.0 * whole.Length / Math.Max(whole.Length, name.Length);
        if (name.StartsWith(whole, StringComparison.Ordinal)) return 800 + brevity;
        if (!tokens.All(t => name.Contains(t, StringComparison.Ordinal))) return 0;
        var starts = tokens.Count(t => WordStart(name, t));
        return 400 + 100.0 * starts / tokens.Count + brevity;
    }

    private static bool WordStart(string text, string token)
    {
        var index = text.IndexOf(token, StringComparison.Ordinal);
        while (index >= 0)
        {
            if (index == 0 || !char.IsLetterOrDigit(text[index - 1])) return true;
            index = text.IndexOf(token, index + 1, StringComparison.Ordinal);
        }
        return false;
    }

    /// <summary>
    /// Ranges of <paramref name="text"/> that match a query word (case- and accent-insensitive), sorted and merged, for
    /// highlighting.
    /// </summary>
    public static IReadOnlyList<(int Start, int Length)> Ranges(string? text, string? query)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var ranges = new List<(int Start, int End)>();
        foreach (var token in Tokens(query))
        {
            var from = 0;
            while (from < text.Length && ranges.Count < 64)
            {
                var found = Compare.IndexOf(text.AsSpan(from), token, Options, out var length);
                if (found < 0 || length <= 0) break;
                var index = from + found;
                ranges.Add((index, index + length));
                from = index + length;
            }
        }
        if (ranges.Count == 0) return [];
        ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
        var merged = new List<(int Start, int Length)>();
        var (start, end) = ranges[0];
        foreach (var (s, e) in ranges.Skip(1))
        {
            if (s <= end) { end = Math.Max(end, e); continue; }
            merged.Add((start, end - start));
            (start, end) = (s, e);
        }
        merged.Add((start, end - start));
        return merged;
    }
}
