// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Analysis;

/// <summary>
/// The UI strings of every language: key → value from the .resx files of the resource sets (the neutral file is the first language,
/// English). A key of the first set keeps its name; keys of further sets are <c>Set:Key</c>. A value missing in a language falls back to
/// the neutral value, as at run time.
/// </summary>
public sealed partial class ResxIndex
{
    private readonly Dictionary<string, Dictionary<string, string>> values = new(StringComparer.Ordinal);

    public string Neutral { get; }

    public IReadOnlySet<string> Keys { get; }

    /// <summary>The resource file of each language (for the explanation of a change).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> FilesByLanguage { get; }

    public ResxIndex(IRepoFiles files, MediaConfig config, IReadOnlyList<UiLanguage> languages)
    {
        Neutral = languages.Count > 0 ? languages[0].Code : "en";
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var byLanguage = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var language in languages)
        {
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            var list = new List<string>();
            for (var i = 0; i < config.Web.ResourceSets.Count; i++)
            {
                var set = config.Web.ResourceSets[i];
                var path = config.Web.Resources + set + (language.Code == Neutral ? "" : "." + language.Code) + ".resx";
                list.Add(path);
                if (files.ReadText(path) is not { } text) continue;
                foreach (var (key, value) in Parse(text)) map[i == 0 ? key : set + ":" + key] = value;
            }
            values[language.Code] = map;
            byLanguage[language.Code] = list;
            if (language.Code == Neutral) keys.UnionWith(map.Keys);
        }
        Keys = keys;
        FilesByLanguage = byLanguage;
    }

    public static IEnumerable<KeyValuePair<string, string>> Parse(string resx)
    {
        var document = XDocument.Parse(resx);
        foreach (var data in document.Root?.Elements("data") ?? [])
        {
            if (data.Attribute("type") is not null) continue;
            var name = data.Attribute("name")?.Value;
            if (name is null) continue;
            yield return KeyValuePair.Create(name, data.Element("value")?.Value ?? "");
        }
    }

    /// <summary>The value shown in a language (the neutral value when the language has none).</summary>
    public string? Value(string language, string key) =>
        values.TryGetValue(language, out var map) && map.TryGetValue(key, out var v) ? v
        : values.TryGetValue(Neutral, out var neutral) && neutral.TryGetValue(key, out var n) ? n : null;

    public bool HasOwnValue(string language, string key) => values.TryGetValue(language, out var map) && map.ContainsKey(key);

    public IEnumerable<string> KeysWithPrefix(string prefix) => Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal));

    /// <summary>
    /// The keys whose value, in this language, is the visible text (the whole text of one text run, trimmed; a value with placeholders
    /// <c>{0}</c> matches with any text in their place). Used for the runtime evidence of a capture.
    /// </summary>
    public IReadOnlyList<string> MatchTexts(string language, IEnumerable<string> texts)
    {
        if (!values.TryGetValue(language, out var map)) return [];
        var wanted = texts.Select(Normalize).Where(t => t.Length > 0).ToHashSet(StringComparer.Ordinal);
        var result = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var key in Keys)
        {
            var value = Value(language, key);
            if (string.IsNullOrWhiteSpace(value)) continue;
            var normal = Normalize(value);
            if (wanted.Contains(normal)) { result.Add(key); continue; }
            if (!normal.Contains('{')) continue;
            var pattern = PatternOf(normal);
            if (pattern is not null && wanted.Any(t => Matches(pattern, t))) result.Add(key);
        }
        return result.ToList();
    }

    /// <summary>A very long text run (the licence text) can exceed the match time of a pattern with placeholders: it is then no match.</summary>
    private static bool Matches(Regex pattern, string text)
    {
        try { return pattern.IsMatch(text); }
        catch (RegexMatchTimeoutException) { return false; }
    }

    private readonly Dictionary<string, Regex?> patterns = new(StringComparer.Ordinal);

    private Regex? PatternOf(string value)
    {
        lock (patterns)
        {
            if (patterns.TryGetValue(value, out var cached)) return cached;
            var parts = Placeholder().Split(value);
            // A value that is nothing but placeholders would match any text.
            Regex? pattern = parts.All(p => p.Trim().Length < 3) ? null
                : new Regex("^" + string.Join("(.+?)", parts.Select(Regex.Escape)) + "$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
            patterns[value] = pattern;
            return pattern;
        }
    }

    [GeneratedRegex(@"\{\d+(?:[,:][^}]*)?\}")]
    private static partial Regex Placeholder();

    private static string Normalize(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A stable hash of the values of these keys in a language (missing values fall back to the neutral language).</summary>
    public string HashOf(string language, IEnumerable<string> keys)
    {
        var parts = keys.Distinct().Select(k => KeyValuePair.Create(k, Value(language, k) ?? "\u0000missing"));
        return Hashing.Combine(parts);
    }

    /// <summary>The characters of the values of these keys in a language (which fonts a screenshot needs).</summary>
    public IReadOnlySet<int> CharactersOf(string language, IEnumerable<string> keys)
    {
        var set = new HashSet<int>();
        foreach (var key in keys)
            if (Value(language, key) is { } v)
                for (var i = 0; i < v.Length; i++)
                {
                    var cp = char.ConvertToUtf32(v, i);
                    if (char.IsHighSurrogate(v[i])) i++;
                    set.Add(cp);
                }
        return set;
    }

    /// <summary>The keys whose value differs between two indexes, per language (added and removed keys included).</summary>
    public static IReadOnlyDictionary<string, IReadOnlySet<string>> ChangedKeys(ResxIndex before, ResxIndex after, IEnumerable<string> languages)
    {
        var result = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var language in languages)
        {
            var a = before.values.GetValueOrDefault(language) ?? [];
            var b = after.values.GetValueOrDefault(language) ?? [];
            var changed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var key in a.Keys.Union(b.Keys))
                if (!a.TryGetValue(key, out var x) || !b.TryGetValue(key, out var y) || x != y) changed.Add(key);
            if (changed.Count > 0) result[language] = changed;
        }
        return result;
    }
}
