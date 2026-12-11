// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Xml.Linq;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Translations;

/// <summary>
/// The UI strings of the tracked resource sets (<see cref="TranslationConfig.ResourceSets"/>) in every language, as the files have them:
/// the English (neutral) value and comment of every key, and each language's own values (no fallback; a missing value is a missing
/// translation). Keys of the first set keep their name, keys of further sets are <c>Set:Key</c>.
/// </summary>
public sealed class ResourceStrings
{
    private readonly Dictionary<string, Dictionary<string, string>> values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> languagesBySet = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> setOfKey = new(StringComparer.Ordinal);

    /// <summary>The neutral language (English).</summary>
    public string Neutral { get; }

    /// <summary>Every UI language, the neutral one first.</summary>
    public IReadOnlyList<string> Languages { get; }

    /// <summary>Key → English text, sorted by key.</summary>
    public SortedDictionary<string, string> English { get; } = new(StringComparer.Ordinal);

    /// <summary>Key → the comment of the English resource entry (translator notes written in the resx).</summary>
    public Dictionary<string, string> Comments { get; } = new(StringComparer.Ordinal);

    public ResourceStrings(IRepoFiles files, MediaConfig config, IReadOnlyList<UiLanguage> languages)
    {
        Neutral = languages.Count > 0 ? languages[0].Code : "en";
        Languages = languages.Select(l => l.Code).ToList();
        var sets = config.Translations.ResourceSets;
        for (var i = 0; i < sets.Count; i++)
        {
            var set = sets[i];
            var tracked = new List<string>();
            foreach (var language in Languages)
            {
                var path = FileOf(config, set, language);
                if (files.ReadText(path) is not { } text) continue;
                if (language != Neutral) tracked.Add(language);
                if (!values.TryGetValue(language, out var map)) values[language] = map = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var (name, value, comment) in Parse(text))
                {
                    var key = i == 0 ? name : set + ":" + name;
                    map[key] = value;
                    if (language != Neutral) continue;
                    English[key] = value;
                    setOfKey[key] = set;
                    if (!string.IsNullOrWhiteSpace(comment)) Comments[key] = comment.Trim();
                }
            }
            languagesBySet[set] = tracked;
        }
    }

    public string FileOf(MediaConfig config, string set, string language) =>
        config.Web.Resources + set + (language == Neutral ? "" : "." + language) + ".resx";

    /// <summary>The resource set of a key.</summary>
    public string SetOf(string key) => setOfKey.GetValueOrDefault(key) ?? (key.Contains(':') ? key[..key.IndexOf(':')] : "");

    /// <summary>The name of a key inside its resource file.</summary>
    public static string NameOf(string key) => key.Contains(':') ? key[(key.IndexOf(':') + 1)..] : key;

    /// <summary>The translated languages that have a file of the key's resource set.</summary>
    public IReadOnlyList<string> LanguagesOf(string key) => languagesBySet.GetValueOrDefault(SetOf(key)) ?? [];

    /// <summary>The language's own value (null when the language has none).</summary>
    public string? Value(string language, string key) =>
        values.TryGetValue(language, out var map) && map.TryGetValue(key, out var v) ? v : null;

    /// <summary>The value shown in a language: its own, else the English one (as at run time).</summary>
    public string? Shown(string language, string key) => Value(language, key) ?? English.GetValueOrDefault(key);

    /// <summary>The short hash of a translation recorded in the catalog.</summary>
    public static string HashOf(string value) => Hashing.Sha256(value)[..8];

    /// <summary>The entries of a resx file: name, value and comment (typed entries such as images are left out).</summary>
    public static IEnumerable<(string Name, string Value, string? Comment)> Parse(string resx)
    {
        var document = XDocument.Parse(resx);
        foreach (var data in document.Root?.Elements("data") ?? [])
        {
            if (data.Attribute("type") is not null) continue;
            var name = data.Attribute("name")?.Value;
            if (name is null) continue;
            yield return (name, data.Element("value")?.Value ?? "", data.Element("comment")?.Value);
        }
    }
}
