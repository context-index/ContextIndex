// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web.Components.UI;

/// <summary>
/// B4 (<see cref="StreamCaret"/>): marks the words that arrived since the last render of a streamed answer, so that only they fade in
/// (<c>.ci-stream-new</c> in css/motion.css). Streamed Markdown is rendered again as a whole on every update; the previous words are no
/// longer wrapped and stay as they are. The mark is added only when the new text is plain text at the very end of the rendered markup
/// (before closing tags); anything else - Markdown syntax, citations, a new block - is left unmarked (no fade, never broken markup).
/// </summary>
public static class StreamText
{
    public const string NewClass = "ci-stream-new";

    public static string MarkNew(string html, string? fresh)
    {
        if (string.IsNullOrWhiteSpace(fresh)) return html;
        var encoded = Encode(fresh.TrimEnd());
        if (encoded.Length == 0) return html;
        var trimmed = html.TrimEnd();
        // The end of the last text: only closing tags may follow it.
        var end = trimmed.Length;
        while (end > 0)
        {
            if (char.IsWhiteSpace(trimmed[end - 1]) && end - 1 > 0 && trimmed[end - 2] == '>')
            {
                end--;
                continue;
            }
            if (trimmed[end - 1] != '>') break;
            var open = trimmed.LastIndexOf('<', end - 1);
            if (open < 0 || open + 1 >= trimmed.Length || trimmed[open + 1] != '/') break;
            end = open;
        }
        var start = end - encoded.Length;
        if (start <= 0 || string.CompareOrdinal(trimmed, start, encoded, 0, encoded.Length) != 0) return html;
        // Never inside a tag or an entity.
        var before = trimmed[..start];
        if (before.LastIndexOf('<') > before.LastIndexOf('>')) return html;
        var amp = before.LastIndexOf('&');
        if (amp >= 0 && before.LastIndexOf(';') < amp && start - amp < 10) return html;
        return string.Concat(before, "<span class=\"", NewClass, "\">", encoded, "</span>", trimmed[end..]);
    }

    /// <summary>The escaping of the Markdown renderer for text: &amp;, &lt;, &gt; and &quot; (other characters stay as they are).</summary>
    private static string Encode(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal).Replace("\"", "&quot;", StringComparison.Ordinal);
}
