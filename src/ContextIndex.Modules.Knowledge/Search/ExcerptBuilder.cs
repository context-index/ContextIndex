// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Knowledge.Search;

/// <summary>Builds compact, line-accurate excerpts around query terms (token-efficient search results).</summary>
public static partial class ExcerptBuilder
{
    public const int MaxCharacters = 480;
    public const int MaxLines = 8;

    [GeneratedRegex(@"[\p{L}\p{N}_]{2,}")]
    private static partial Regex TermRegex();

    /// <summary>The query's words, compared with the lines without Arabic marks and tatweel like keyword search (<see cref="KeywordText"/>).</summary>
    public static IReadOnlyList<string> Terms(string query) =>
        TermRegex().Matches(KeywordText.Normalize(query)).Select(m => m.Value.ToLowerInvariant()).Distinct(StringComparer.Ordinal).Take(16).ToList();

    /// <summary>Returns the excerpt text and its 1-based line range inside the document.</summary>
    public static (string Text, int StartLine, int EndLine) Build(string chunkText, int chunkStartLine, IReadOnlyList<string> terms)
    {
        var lines = TextUtilities.SplitLines(chunkText);
        if (lines.Length == 0) return ("", chunkStartLine, chunkStartLine);
        var best = 0;
        var bestScore = -1;
        if (terms.Count > 0)
        {
            for (var i = 0; i < lines.Length; i++)
            {
                var lower = KeywordText.Normalize(lines[i]).ToLowerInvariant();
                var score = 0;
                foreach (var term in terms) if (lower.Contains(term, StringComparison.Ordinal)) score++;
                if (score > bestScore) { bestScore = score; best = i; }
            }
        }
        if (bestScore <= 0) best = 0;
        // Window: one line of context before the best line, then forward until limits are reached.
        var start = Math.Max(0, best - (best > 0 && bestScore > 0 ? 1 : 0));
        while (start < best && string.IsNullOrWhiteSpace(lines[start])) start++;
        var end = start;
        var length = lines[start].Length;
        while (end + 1 < lines.Length && end - start + 1 < MaxLines && length + lines[end + 1].Length + 1 <= MaxCharacters)
        {
            end++;
            length += lines[end].Length + 1;
        }
        while (end > start && string.IsNullOrWhiteSpace(lines[end])) end--;
        var text = string.Join('\n', lines[start..(end + 1)]);
        if (text.Length > MaxCharacters) text = text[..MaxCharacters].TrimEnd() + " …";
        return (text, chunkStartLine + start, chunkStartLine + end);
    }
}
