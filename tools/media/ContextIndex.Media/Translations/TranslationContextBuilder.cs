// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;

namespace ContextIndex.Media.Translations;

/// <summary>
/// Builds the context of every UI string (<see cref="TranslationContext"/>) from the static analysis of the components, the screenshots'
/// resource keys (runtime evidence where recorded), the feature catalog, the documentation's keyed quotes and the glossary.
/// </summary>
public static partial class TranslationContextBuilder
{
    public static List<TranslationContext> Build(ResourceStrings strings, UiModel? model, IReadOnlyDictionary<string, IReadOnlySet<string>>? shotKeys,
        IReadOnlyList<Feature> features, IReadOnlyList<DocsQuote> quotes, Glossary glossary, int screenshotsPerKey)
    {
        var keys = strings.English.Keys.ToList();
        var known = strings.English.Keys.ToHashSet(StringComparer.Ordinal);
        var components = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        var componentFiles = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var uiIds = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        void Add<T>(Dictionary<string, T> map, string key, string value) where T : ISet<string>, new()
        {
            if (!map.TryGetValue(key, out var set)) map[key] = set = new T();
            set.Add(value);
        }
        if (model is not null)
            foreach (var unit in model.Graph.Units.Values.Where(u => u.IsComponent).OrderBy(u => u.Name, StringComparer.Ordinal))
            {
                var used = unit.Literals.Where(known.Contains).ToList();
                foreach (var prefix in unit.LiteralPrefixes) used.AddRange(keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)));
                foreach (var key in used.Distinct(StringComparer.Ordinal))
                {
                    Add(components, key, unit.Name);
                    foreach (var file in unit.Files) Add(componentFiles, key, file);
                }
                foreach (var file in unit.Files.Where(f => f.EndsWith(".razor", StringComparison.Ordinal)))
                {
                    if (model.Files.ReadText(file) is not { } text) continue;
                    foreach (var (literal, isPrefix, uiId) in MarkupScanner.Literals(text))
                    {
                        if (uiId is null) continue;
                        if (!isPrefix) { if (known.Contains(literal)) Add(uiIds, literal, uiId); }
                        else foreach (var key in keys.Where(k => k.StartsWith(literal, StringComparison.Ordinal))) Add(uiIds, key, uiId);
                    }
                }
            }

        var byId = features.GroupBy(f => f.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var byResx = features.SelectMany(f => f.Resx.Select(k => (k, f.Id))).ToLookup(p => p.k, p => p.Id, StringComparer.Ordinal);
        var bySource = features.SelectMany(f => f.Sources.Select(s => (s, f.Id))).ToLookup(p => p.s, p => p.Id, StringComparer.Ordinal);
        bool IsAncestor(string ancestor, string id)
        {
            for (var p = byId.GetValueOrDefault(id)?.Parent; p is not null; p = byId.GetValueOrDefault(p)?.Parent)
                if (p == ancestor) return true;
            return false;
        }

        var shotsByKey = new Dictionary<string, SortedSet<string>>(StringComparer.Ordinal);
        if (shotKeys is not null)
            foreach (var (shot, set) in shotKeys)
                foreach (var key in set.Where(known.Contains)) Add(shotsByKey, key, shot);
        var docsByKey = quotes.Where(q => q.Key is not null && known.Contains(q.Key)).GroupBy(q => q.Key!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Select(q => q.Page).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(), StringComparer.Ordinal);

        var result = new List<TranslationContext>();
        foreach (var key in keys)
        {
            var english = strings.English[key];
            var ids = uiIds.GetValueOrDefault(key)?.ToList() ?? [];
            var featureIds = new SortedSet<string>(byResx[key], StringComparer.Ordinal);
            featureIds.UnionWith(ids.Where(byId.ContainsKey));
            if (featureIds.Count == 0 && componentFiles.TryGetValue(key, out var files))
            {
                // The most specific features that list a component of the key as a source.
                var candidates = files.SelectMany(f => bySource[f]).Distinct(StringComparer.Ordinal).ToList();
                featureIds.UnionWith(candidates.Where(c => !candidates.Any(o => o != c && IsAncestor(c, o))));
            }
            var shots = shotsByKey.GetValueOrDefault(key);
            var context = new TranslationContext
            {
                Key = key,
                Placeholders = Arguments(Argument(), english),
                Plural = Arguments(PluralArgument(), english),
                Components = components.GetValueOrDefault(key)?.ToList() ?? [],
                UiIds = ids,
                Features = featureIds.ToList(),
                Screenshots = shots?.Take(screenshotsPerKey).ToList() ?? [],
                ScreenshotsTotal = shots?.Count ?? 0,
                Docs = docsByKey.GetValueOrDefault(key) ?? [],
                Terms = glossary.TermsOf(english),
            };
            if (!context.IsEmpty) result.Add(context);
        }
        return result;
    }

    private static List<string> Arguments(Regex pattern, string text) =>
        pattern.Matches(text).Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Distinct().Order()
            .Select(n => "{" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}").ToList();

    /// <summary>A placeholder <c>{0}</c>, <c>{0:N0}</c>, <c>{0,5}</c> or the start of a plural argument.</summary>
    [GeneratedRegex(@"\{(\d+)\s*(?:\}|[,:])")]
    private static partial Regex Argument();

    [GeneratedRegex(@"\{(\d+)\s*,\s*plural\s*,")]
    private static partial Regex PluralArgument();
}

/// <summary>
/// A light scanner of Razor markup: the string literals of the markup and code (resource keys such as <c>L["Save"]</c> and interpolated
/// key prefixes <c>$"Prefix{…}"</c>) with the <c>data-ui-id</c> of the innermost element around them. Tags are matched by name (void and
/// self-closing elements are not containers); it does not parse C#, so a literal of a <c>@code</c> block gets the id of no element.
/// </summary>
public static partial class MarkupScanner
{
    private static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase)
        { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr" };

    public static List<(string Literal, bool IsPrefix, string? UiId)> Literals(string text)
    {
        var result = new List<(string, bool, string?)>();
        var stack = new List<(string Name, string? UiId)>();
        string? Innermost()
        {
            for (var i = stack.Count - 1; i >= 0; i--) if (stack[i].UiId is not null) return stack[i].UiId;
            return null;
        }
        void Strings(string part, string? own)
        {
            foreach (Match m in Literal().Matches(part))
                result.Add(m.Groups["pre"].Success ? (m.Groups["pre"].Value, true, own ?? Innermost()) : (m.Groups["lit"].Value, false, own ?? Innermost()));
        }
        MatchCollection tokens;
        try { tokens = Token().Matches(text); _ = tokens.Count; }
        catch (RegexMatchTimeoutException) { return result; }
        foreach (Match m in tokens)
        {
            if (!m.Groups["tag"].Success)
            {
                Strings(m.Value, null);
                continue;
            }
            var name = m.Groups["name"].Value;
            if (m.Groups["close"].Success)
            {
                var at = stack.FindLastIndex(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
                if (at >= 0) stack.RemoveRange(at, stack.Count - at);
                continue;
            }
            var body = m.Groups["body"].Value;
            var uiId = UiId().Match(body) is { Success: true } id ? id.Groups[1].Value : null;
            Strings(body, uiId);
            if (!m.Groups["self"].Success && !Void.Contains(name)) stack.Add((name, uiId));
        }
        return result;
    }

    [GeneratedRegex(@"(?<tag><(?<close>/)?(?<name>[A-Za-z][\w.:-]*)(?<body>(?:""[^""]*""|'[^']*'|[^'"">])*?)(?<self>/)?>)|\$@?""[A-Za-z][A-Za-z0-9_.]{2,80}\{|""[A-Za-z][A-Za-z0-9_.:]{1,120}""",
        RegexOptions.None, 2000)]
    private static partial Regex Token();

    [GeneratedRegex(@"\$@?""(?<pre>[A-Za-z][A-Za-z0-9_.]{2,80})\{|""(?<lit>[A-Za-z][A-Za-z0-9_.:]{1,120})""")]
    private static partial Regex Literal();

    [GeneratedRegex(@"\bdata-ui-id=""([a-z0-9][a-z0-9.-]*)""")]
    private static partial Regex UiId();
}
