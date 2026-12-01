// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>Text helpers shared by the Mermaid parsers (labels, keywords, identifiers).</summary>
internal static partial class MermaidText
{
    [GeneratedRegex(@"<br\s*/?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LineBreak();

    [GeneratedRegex(@"#(?<code>[A-Za-z][A-Za-z0-9]{1,31}|\d{1,7});", RegexOptions.CultureInvariant)]
    private static partial Regex EntityCode();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"(\*\*|__)(?<text>.+?)\1", RegexOptions.CultureInvariant)]
    private static partial Regex StrongEmphasis();

    [GeneratedRegex(@"(?<![\p{L}\p{N}*_])([*_])(?<text>\S(?:.*?\S)?)\1(?![\p{L}\p{N}*_])", RegexOptions.CultureInvariant)]
    private static partial Regex Emphasis();

    /// <summary>
    /// Turns a raw Mermaid label into readable text: removes surrounding quotes and markdown-string backticks,
    /// replaces <c>&lt;br/&gt;</c> with spaces, decodes Mermaid entity codes (<c>#quot;</c>, <c>#35;</c>) and collapses whitespace.
    /// </summary>
    public static string CleanLabel(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var s = raw.Trim();
        if (s.Length >= 2 && s[0] == '"' && s[^1] == '"') s = s[1..^1].Trim();
        if (s.Length >= 2 && s[0] == '`' && s[^1] == '`')
        {
            // Markdown string: drop the backticks and **strong** / _emphasis_ markers.
            s = StrongEmphasis().Replace(s[1..^1], "${text}");
            s = Emphasis().Replace(s, "${text}");
        }
        s = LineBreak().Replace(s, " ");
        s = EntityCode().Replace(s, DecodeEntity);
        return Whitespace().Replace(s, " ").Trim();
    }

    /// <summary>Removes one pair of surrounding double or single quotes.</summary>
    public static string Unquote(string value)
    {
        var s = value.Trim();
        if (s.Length >= 2 && ((s[0] == '"' && s[^1] == '"') || (s[0] == '\'' && s[^1] == '\''))) s = s[1..^1];
        return s.Trim();
    }

    public static bool IsIdentifierChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>The leading run of letters, digits and underscores (a keyword candidate).</summary>
    public static string LeadingWord(string text)
    {
        var n = 0;
        while (n < text.Length && IsIdentifierChar(text[n])) n++;
        return text[..n];
    }

    /// <summary>True when <paramref name="text"/> starts with the keyword <paramref name="word"/> followed by a non-identifier character.</summary>
    public static bool StartsWithKeyword(string text, string word, StringComparison comparison = StringComparison.Ordinal) =>
        text.StartsWith(word, comparison) && (text.Length == word.Length || !IsIdentifierChar(text[word.Length]));

    public static string Truncate(string value, int max = 60)
    {
        var s = value.Trim();
        return s.Length <= max ? s : s[..max] + "…";
    }

    private static string DecodeEntity(Match match)
    {
        var code = match.Groups["code"].Value;
        if (char.IsDigit(code[0]))
        {
            return int.TryParse(code, NumberStyles.None, CultureInfo.InvariantCulture, out var codePoint)
                && codePoint is > 0 and <= 0x10FFFF && codePoint is < 0xD800 or > 0xDFFF
                ? char.ConvertFromUtf32(codePoint)
                : match.Value;
        }
        var entity = "&" + code + ";";
        var decoded = WebUtility.HtmlDecode(entity);
        return string.Equals(decoded, entity, StringComparison.Ordinal) ? match.Value : decoded;
    }
}
