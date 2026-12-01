// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Media.Analysis;

/// <summary>
/// A style sheet as rules: selectors with the classes and data attributes they need, the theme (<c>[data-theme="light"]</c>,
/// <c>[data-theme="dark"]</c>, <c>prefers-color-scheme</c>) and writing direction (<c>[dir="rtl"]</c>) they apply to, the media
/// conditions around them (evaluated for the capture viewport), their declarations, the design tokens (custom properties) they define
/// and use, and the keyframes they animate with. Enough to tell which screenshots, themes and directions a changed rule or token reaches.
/// </summary>
public sealed partial class CssSheet
{
    public string File { get; }
    public IReadOnlyList<CssRule> Rules { get; }

    public CssSheet(string file, string text)
    {
        File = file;
        var rules = new List<CssRule>();
        Parse(StripComments(text), [], rules, file);
        Rules = rules;
    }

    private static string StripComments(string text)
    {
        var builder = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 1;
                continue;
            }
            if (text[i] is '"' or '\'')
            {
                var quote = text[i];
                var j = i + 1;
                while (j < text.Length && text[j] != quote) j += text[j] == '\\' ? 2 : 1;
                builder.Append(text, i, Math.Min(j + 1, text.Length) - i);
                i = j;
                continue;
            }
            builder.Append(text[i]);
        }
        return builder.ToString();
    }

    private static void Parse(string text, IReadOnlyList<string> context, List<CssRule> rules, string file)
    {
        var i = 0;
        while (i < text.Length)
        {
            var open = IndexOutsideStrings(text, '{', i);
            var semicolon = IndexOutsideStrings(text, ';', i);
            if (open < 0) break;
            if (semicolon >= 0 && semicolon < open)
            {
                // A statement without a block (@import, @charset, @layer a, b;).
                i = semicolon + 1;
                continue;
            }
            var prelude = Collapse(text[i..open]);
            var close = MatchingBrace(text, open);
            var body = text[(open + 1)..close];
            i = close + 1;
            if (prelude.StartsWith("@media", StringComparison.OrdinalIgnoreCase) || prelude.StartsWith("@supports", StringComparison.OrdinalIgnoreCase)
                || prelude.StartsWith("@container", StringComparison.OrdinalIgnoreCase) || prelude.StartsWith("@layer", StringComparison.OrdinalIgnoreCase)
                || prelude.StartsWith("@scope", StringComparison.OrdinalIgnoreCase))
            {
                Parse(body, [.. context, prelude], rules, file);
                continue;
            }
            if (prelude.StartsWith('@'))
            {
                rules.Add(new CssRule(file, rules.Count, context, prelude, [], Collapse(body)));
                continue;
            }
            var declarations = new List<KeyValuePair<string, string>>();
            foreach (var part in SplitOutside(body, ';'))
            {
                var colon = part.IndexOf(':', StringComparison.Ordinal);
                if (colon <= 0) continue;
                declarations.Add(KeyValuePair.Create(part[..colon].Trim(), Collapse(part[(colon + 1)..])));
            }
            rules.Add(new CssRule(file, rules.Count, context, prelude, declarations, null));
        }
    }

    internal static int IndexOutsideStrings(string text, char c, int start)
    {
        for (var i = start; i < text.Length; i++)
        {
            if (text[i] is '"' or '\'')
            {
                var quote = text[i];
                i++;
                while (i < text.Length && text[i] != quote) i += text[i] == '\\' ? 2 : 1;
                continue;
            }
            if (text[i] == c) return i;
        }
        return -1;
    }

    private static int MatchingBrace(string text, int open)
    {
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] is '"' or '\'')
            {
                var quote = text[i];
                i++;
                while (i < text.Length && text[i] != quote) i += text[i] == '\\' ? 2 : 1;
                continue;
            }
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return i;
        }
        return text.Length - 1;
    }

    internal static IEnumerable<string> SplitOutside(string text, char separator)
    {
        var depth = 0;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '(' or '[': depth++; break;
                case ')' or ']': depth--; break;
                case '"' or '\'':
                    var quote = text[i];
                    i++;
                    while (i < text.Length && text[i] != quote) i += text[i] == '\\' ? 2 : 1;
                    break;
                default:
                    if (text[i] == separator && depth == 0)
                    {
                        yield return text[start..i];
                        start = i + 1;
                    }
                    break;
            }
        }
        if (start < text.Length) yield return text[start..];
    }

    internal static string Collapse(string text) => WhiteSpace().Replace(text, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();
}

/// <summary>A theme or direction a rule applies to: any, or only one of them.</summary>
public enum Scope { Any, Light, Dark, Rtl, Ltr }

public sealed partial class CssRule
{
    public CssRule(string file, int order, IReadOnlyList<string> context, string prelude, IReadOnlyList<KeyValuePair<string, string>> declarations, string? atBody)
    {
        File = file;
        Order = order;
        Context = context;
        Prelude = prelude;
        Declarations = declarations;
        AtBody = atBody;
        if (atBody is null)
            Selectors = CssSheet.SplitOutside(prelude, ',').Select(s => new CssSelector(CssSheet.Collapse(s), context)).ToList();
        else
            Selectors = [];
        foreach (var (name, value) in declarations)
        {
            if (name.StartsWith("--", StringComparison.Ordinal)) Defines.Add(name);
            foreach (Match m in VarUse().Matches(value)) Uses.Add(m.Groups[1].Value);
            if (name is "animation" or "animation-name")
                foreach (var word in value.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries)) Animations.Add(word);
        }
        if (atBody is not null)
            foreach (Match m in VarUse().Matches(atBody)) Uses.Add(m.Groups[1].Value);
    }

    public string File { get; }
    public int Order { get; }
    public IReadOnlyList<string> Context { get; }
    public string Prelude { get; }
    public IReadOnlyList<KeyValuePair<string, string>> Declarations { get; }
    /// <summary>The body of an at-rule without nested rules (@font-face, @keyframes, @property); null for a style rule.</summary>
    public string? AtBody { get; }
    public IReadOnlyList<CssSelector> Selectors { get; }
    public HashSet<string> Defines { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Uses { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Animations { get; } = new(StringComparer.Ordinal);

    public bool IsKeyframes => Prelude.StartsWith("@keyframes", StringComparison.OrdinalIgnoreCase) || Prelude.StartsWith("@-webkit-keyframes", StringComparison.OrdinalIgnoreCase);
    public string? KeyframesName => IsKeyframes ? Prelude.Split(' ', 2).ElementAtOrDefault(1)?.Trim() : null;
    public bool IsFontFace => Prelude.StartsWith("@font-face", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the media conditions around the rule can hold for a desktop capture (width range, light/dark, reduced motion, screen).</summary>
    public bool AppliesToViewport(int minWidth, int maxWidth) => Context.All(c => MediaApplies(c, minWidth, maxWidth));

    /// <summary>The theme the media conditions require (<c>prefers-color-scheme</c>), or any.</summary>
    public Scope MediaTheme =>
        Context.Any(c => c.Contains("prefers-color-scheme: dark", StringComparison.OrdinalIgnoreCase) || c.Contains("prefers-color-scheme:dark", StringComparison.OrdinalIgnoreCase)) ? Scope.Dark
        : Context.Any(c => c.Contains("prefers-color-scheme: light", StringComparison.OrdinalIgnoreCase) || c.Contains("prefers-color-scheme:light", StringComparison.OrdinalIgnoreCase)) ? Scope.Light
        : Scope.Any;

    private static bool MediaApplies(string condition, int minWidth, int maxWidth)
    {
        if (!condition.StartsWith("@media", StringComparison.OrdinalIgnoreCase)) return true;
        var c = condition.ToLowerInvariant();
        // The captures are screens with reduced motion (the documentation contexts set ReducedMotion.Reduce), never print.
        if (c.Contains("print", StringComparison.Ordinal) && !c.Contains("not print", StringComparison.Ordinal) && !c.Contains("screen", StringComparison.Ordinal)) return false;
        if (c.Contains("prefers-reduced-motion: no-preference", StringComparison.Ordinal)) return false;
        if (c.Contains(" or ", StringComparison.Ordinal) || c.Contains(',', StringComparison.Ordinal)) return true; // lists: assume it may hold
        foreach (Match m in WidthQuery().Matches(c))
        {
            var value = double.Parse(m.Groups["v"].Value, System.Globalization.CultureInfo.InvariantCulture);
            if (m.Groups["u"].Value == "em" || m.Groups["u"].Value == "rem") value *= 16;
            var max = m.Groups["k"].Value == "max";
            if (max && value < minWidth) return false;
            if (!max && value > maxWidth) return false;
        }
        foreach (Match m in RangeQuery().Matches(c))
        {
            var value = double.Parse(m.Groups["v"].Value, System.Globalization.CultureInfo.InvariantCulture);
            var less = m.Groups["op"].Value.StartsWith('<');
            if (less && value < minWidth) return false;
            if (!less && value > maxWidth) return false;
        }
        return true;
    }

    [GeneratedRegex(@"var\(\s*(--[\w-]+)")]
    private static partial Regex VarUse();

    [GeneratedRegex(@"(?<k>min|max)-width\s*:\s*(?<v>[\d.]+)\s*(?<u>px|em|rem)")]
    private static partial Regex WidthQuery();

    [GeneratedRegex(@"width\s*(?<op><=|>=|<|>)\s*(?<v>[\d.]+)px")]
    private static partial Regex RangeQuery();

    /// <summary>The text of the rule for a fingerprint: selectors and declarations other than token definitions (those are hashed by name).</summary>
    public string BodyText(IEnumerable<CssSelector> selectors) =>
        AtBody is not null ? Prelude + "{" + AtBody + "}"
        : string.Join(" | ", Context) + " " + string.Join(", ", selectors.Select(s => s.Text)) + "{"
          + string.Join(";", Declarations.Where(d => !d.Key.StartsWith("--", StringComparison.Ordinal)).Select(d => d.Key + ":" + d.Value)) + "}";
}

public sealed partial class CssSelector
{
    public CssSelector(string text, IReadOnlyList<string> context)
    {
        Text = text;
        // ::deep and pseudo-elements do not change which elements are needed.
        var plain = text.Replace("::deep", " ", StringComparison.Ordinal);
        // :not(.x) needs no element with x; :is(.a, .b) and :where(…) need one of them.
        plain = NotGroup().Replace(plain, " ");
        foreach (Match m in AnyGroup().Matches(plain))
        {
            var group = ClassToken().Matches(m.Groups[1].Value).Select(c => c.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
            if (group.Count > 0 && CssSheet.SplitOutside(m.Groups[1].Value, ',').All(alt => ClassToken().IsMatch(alt))) AnyOf.Add(group);
        }
        plain = AnyGroup().Replace(plain, " ");
        foreach (Match m in ClassToken().Matches(plain)) Classes.Add(m.Groups[1].Value);
        foreach (Match m in AttributeToken().Matches(plain))
        {
            var name = m.Groups["n"].Value.ToLowerInvariant();
            var value = m.Groups["v"].Value.Trim('"', '\'').ToLowerInvariant();
            if (name == "data-theme") Theme = value == "light" ? Scope.Light : value == "dark" ? Scope.Dark : Theme;
            else if (name == "dir") Direction = value == "rtl" ? Scope.Rtl : value == "ltr" ? Scope.Ltr : Direction;
            else if (name.StartsWith("data-", StringComparison.Ordinal)) DataAttributes.Add(name);
        }
        if (plain.Contains(":dir(rtl)", StringComparison.Ordinal)) Direction = Scope.Rtl;
        if (plain.Contains(":dir(ltr)", StringComparison.Ordinal)) Direction = Scope.Ltr;
        IsRoot = RootLike().IsMatch(text);
        _ = context;
    }

    public string Text { get; }
    public HashSet<string> Classes { get; } = new(StringComparer.Ordinal);
    public HashSet<string> DataAttributes { get; } = new(StringComparer.Ordinal);
    /// <summary>Groups of classes of which one is needed (<c>:is(.a, .b)</c>).</summary>
    public List<HashSet<string>> AnyOf { get; } = [];
    public Scope Theme { get; } = Scope.Any;
    public Scope Direction { get; } = Scope.Any;

    /// <summary>The document root (<c>:root</c>, <c>html</c>, <c>[data-theme=…]</c> alone): where the design tokens are defined.</summary>
    public bool IsRoot { get; }

    /// <summary>No class and no data attribute: applies on every page (an element, the root, a pseudo-class alone).</summary>
    public bool IsGlobal => Classes.Count == 0 && DataAttributes.Count == 0 && AnyOf.Count == 0;

    [GeneratedRegex(@":not\((?:[^()]|\([^()]*\))*\)")]
    private static partial Regex NotGroup();

    [GeneratedRegex(@":(?:is|where)\(((?:[^()]|\([^()]*\))*)\)")]
    private static partial Regex AnyGroup();

    [GeneratedRegex(@"\.(-?[A-Za-z_][\w-]*)")]
    private static partial Regex ClassToken();

    [GeneratedRegex(@"\[\s*(?<n>[\w-]+)\s*(?:[~|^$*]?=\s*(?<v>""[^""]*""|'[^']*'|[^\]\s]+))?\s*(?:i\s*)?\]")]
    private static partial Regex AttributeToken();

    [GeneratedRegex(@"^(?::root|html|\[data-theme=[""']?\w+[""']?\])$")]
    private static partial Regex RootLike();
}
