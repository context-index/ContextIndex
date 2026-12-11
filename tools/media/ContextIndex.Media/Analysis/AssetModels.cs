// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text.RegularExpressions;

namespace ContextIndex.Media.Analysis;

/// <summary>An <c>@font-face</c> rule: its family, its files and the characters it covers (<c>unicode-range</c>; none: all).</summary>
public sealed partial class FontFace
{
    public FontFace(CssRule rule, string cssFile)
    {
        Rule = rule;
        var body = rule.AtBody ?? "";
        Family = FamilyPattern().Match(body) is { Success: true } f ? f.Groups[1].Value.Trim('"', '\'', ' ') : "";
        var folder = cssFile.Contains('/') ? cssFile[..cssFile.LastIndexOf('/')] : "";
        foreach (Match m in UrlPattern().Matches(body))
        {
            var url = m.Groups[1].Value.Trim('"', '\'').Split('?', '#')[0];
            Files.Add(Resolve(folder, url));
        }
        if (RangePattern().Match(body) is { Success: true } r)
            foreach (var part in r.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var p = part.StartsWith("U+", StringComparison.OrdinalIgnoreCase) ? part[2..] : part;
                if (p.Contains('?', StringComparison.Ordinal))
                    Ranges.Add((int.Parse(p.Replace('?', '0'), NumberStyles.HexNumber, CultureInfo.InvariantCulture), int.Parse(p.Replace('?', 'F'), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
                else if (p.Split('-') is [var a, var b])
                    Ranges.Add((int.Parse(a, NumberStyles.HexNumber, CultureInfo.InvariantCulture), int.Parse(b.Replace("U+", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
                else Ranges.Add((int.Parse(p, NumberStyles.HexNumber, CultureInfo.InvariantCulture), int.Parse(p, NumberStyles.HexNumber, CultureInfo.InvariantCulture)));
            }
    }

    public CssRule Rule { get; }
    public string Family { get; }
    public List<string> Files { get; } = [];
    public List<(int From, int To)> Ranges { get; } = [];

    /// <summary>Whether text with these characters uses this face (no range: every character).</summary>
    public bool Covers(IEnumerable<int> characters) => Ranges.Count == 0 || characters.Any(c => Ranges.Any(r => c >= r.From && c <= r.To));

    private static string Resolve(string folder, string url)
    {
        var parts = (folder.Length > 0 ? folder.Split('/') : []).ToList();
        foreach (var segment in url.Split('/'))
        {
            if (segment == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (segment != "." && segment.Length > 0) parts.Add(segment);
        }
        return string.Join('/', parts);
    }

    [GeneratedRegex(@"font-family\s*:\s*([^;]+)")]
    private static partial Regex FamilyPattern();

    [GeneratedRegex(@"url\(([^)]+)\)")]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"unicode-range\s*:\s*([^;]+)")]
    private static partial Regex RangePattern();
}

/// <summary>
/// A top-level block of a page script (a function, an object, an event handler) with the DOM hooks it reacts to: data attributes
/// (also <c>dataset.camelCase</c>), <c>ci-</c> classes, and the names of the <c>window.ci</c> APIs it defines. A block without any hook is
/// global: a change to it may affect every page.
/// </summary>
public sealed record ScriptBlock(string File, int Line, string Text, IReadOnlySet<string> Hooks, IReadOnlySet<string> Apis)
{
    public bool IsGlobal => Hooks.Count == 0 && Apis.Count == 0;
}

public static partial class ScriptModel
{
    /// <summary>Splits a script into top-level blocks: a block ends where the brace depth returns to zero at the end of a line.</summary>
    public static IReadOnlyList<ScriptBlock> Split(string file, string text)
    {
        var blocks = new List<ScriptBlock>();
        var lines = text.Split('\n');
        var depth = 0;
        var start = 0;
        var current = new List<string>();
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            current.Add(line);
            depth += Braces(line);
            var next = i + 1 < lines.Length ? lines[i + 1] : "";
            var startsNew = next.Length > 0 && !char.IsWhiteSpace(next[0]) && next[0] is not ('}' or ')' or ']' or '.');
            if (depth <= 0 && (startsNew || i + 1 == lines.Length) && current.Any(l => l.Trim().Length > 0 && !l.TrimStart().StartsWith("//", StringComparison.Ordinal)))
            {
                var blockText = string.Join("\n", current);
                blocks.Add(new ScriptBlock(file, start + 1, blockText, HooksOf(blockText), ApisOf(blockText)));
                current = [];
                start = i + 1;
                depth = 0;
            }
        }
        if (current.Count > 0 && current.Any(l => l.Trim().Length > 0))
        {
            var blockText = string.Join("\n", current);
            blocks.Add(new ScriptBlock(file, start + 1, blockText, HooksOf(blockText), ApisOf(blockText)));
        }
        return blocks;
    }

    private static int Braces(string line)
    {
        var depth = 0;
        var code = LineComment().Replace(StringLiteral().Replace(line, "\"\""), "");
        foreach (var c in code)
        {
            if (c == '{') depth++;
            else if (c == '}') depth--;
        }
        return depth;
    }

    private static HashSet<string> HooksOf(string text)
    {
        var code = LineComment().Replace(text, "");
        var hooks = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in DataAttribute().Matches(code)) hooks.Add(m.Value);
        foreach (Match m in Dataset().Matches(code)) hooks.Add("data-" + Kebab(m.Groups[1].Value));
        foreach (Match m in CiClass().Matches(code)) hooks.Add(m.Value);
        return hooks;
    }

    private static HashSet<string> ApisOf(string text)
    {
        var apis = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in TopLevelObject().Matches(text)) apis.Add(m.Groups[1].Value);
        foreach (Match m in TopLevelFunction().Matches(text)) apis.Add(m.Groups[1].Value);
        return apis;
    }

    private static string Kebab(string camel) => KebabBoundary().Replace(camel, "$1-$2").ToLowerInvariant();

    [GeneratedRegex(@"""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*'|`(?:[^`\\]|\\.)*`")]
    private static partial Regex StringLiteral();

    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex LineComment();

    [GeneratedRegex(@"\bdata-[a-z0-9][a-z0-9-]*[a-z0-9]")]
    private static partial Regex DataAttribute();

    [GeneratedRegex(@"\.dataset\.([a-zA-Z]+)")]
    private static partial Regex Dataset();

    [GeneratedRegex(@"\bci-[a-z0-9][a-z0-9-]*[a-z0-9]")]
    private static partial Regex CiClass();

    [GeneratedRegex(@"(?m)^(?:export\s+)?(?:const|let|var)\s+([a-zA-Z_]\w*)\s*=\s*\{")]
    private static partial Regex TopLevelObject();

    [GeneratedRegex(@"(?m)^(?:export\s+)?(?:async\s+)?function\s+([a-zA-Z_]\w*)")]
    private static partial Regex TopLevelFunction();

    [GeneratedRegex("([a-z0-9])([A-Z])")]
    private static partial Regex KebabBoundary();
}
