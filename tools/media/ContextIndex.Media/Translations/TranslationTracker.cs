// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;

namespace ContextIndex.Media.Translations;

public sealed record TranslationChange(string Key, string Language, string What);

/// <summary>What one update of the translation state found.</summary>
public sealed class TranslationReport
{
    public List<string> NewKeys { get; } = [];
    public List<string> RemovedKeys { get; } = [];
    /// <summary>The English text changed and these translations did not: now stale.</summary>
    public List<TranslationChange> BecameStale { get; } = [];
    /// <summary>Stale translations that were re-translated or whose English text returned to the translated one.</summary>
    public List<TranslationChange> Cleared { get; } = [];
    /// <summary>The English text changed and these translations changed with it (no review needed).</summary>
    public List<TranslationChange> UpdatedWithEnglish { get; } = [];
    public List<string> EnglishChanged { get; } = [];
}

/// <summary>
/// Source-change staleness of the translations. Every key records the English text its translations were made for and a short hash of
/// each translation. When the English text changes, every translation that did not change with it becomes <c>stale</c> (with the English
/// text it was made for); it stays stale until the translation changes (re-translated), the English text returns to that text, or the
/// translation is confirmed. A translation that changes together with the English text (in the same change, or before the next update)
/// is current. A new key is current in every language that has a value; a language without a value is missing (not tracked here).
/// Deterministic: the result depends only on the recorded state and the resource files (and the date of a new stale mark).
/// </summary>
public static class TranslationTracker
{
    public static TranslationReport Update(List<TranslationEntry> entries, ResourceStrings strings, DateTime now, string? commit)
    {
        var report = new TranslationReport();
        var old = entries.GroupBy(e => e.Key, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var today = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var next = new List<TranslationEntry>(strings.English.Count);
        foreach (var (key, english) in strings.English)
        {
            old.TryGetValue(key, out var before);
            var note = before?.Note ?? strings.Comments.GetValueOrDefault(key);
            var entry = new TranslationEntry { Key = key, English = english, Note = note, Extra = before?.Extra ?? [] };
            if (before is null) report.NewKeys.Add(key);
            else if (before.English != english) report.EnglishChanged.Add(key);
            foreach (var language in strings.LanguagesOf(key))
            {
                if (strings.Value(language, key) is not { } value) continue; // missing translation
                var hash = ResourceStrings.HashOf(value);
                entry.Hashes[language] = hash;
                if (before is null || !before.Hashes.TryGetValue(language, out var oldHash)) continue; // new key or new translation: current
                if (before.Stale.TryGetValue(language, out var mark))
                {
                    if (hash != oldHash) report.Cleared.Add(new TranslationChange(key, language, "re-translated"));
                    else if (mark.EnglishWas == english) report.Cleared.Add(new TranslationChange(key, language, "English text restored"));
                    else entry.Stale[language] = mark; // the first stale mark stays: the translation was made for that English text
                    continue;
                }
                if (before.English == english) continue;
                if (hash != oldHash)
                {
                    report.UpdatedWithEnglish.Add(new TranslationChange(key, language, "translated with the English change"));
                    continue;
                }
                entry.Stale[language] = new StaleMark(before.English, today, commit);
                report.BecameStale.Add(new TranslationChange(key, language, "English changed"));
            }
            next.Add(entry);
        }
        report.RemovedKeys.AddRange(old.Keys.Where(k => !strings.English.ContainsKey(k)).Order(StringComparer.Ordinal));
        entries.Clear();
        entries.AddRange(next);
        return report;
    }

    /// <summary>Whether a key matches a pattern: the key itself, or a prefix ending in <c>*</c>.</summary>
    public static bool Matches(string key, string pattern) =>
        pattern.EndsWith('*') ? key.StartsWith(pattern[..^1], StringComparison.Ordinal) : key == pattern;

    /// <summary>
    /// Confirms stale translations (the translation still fits the new English text, checked by a person or an agent): clears the stale
    /// marks of the matching keys in the given languages (all languages when none are given). Returns the cleared (key, language) pairs.
    /// </summary>
    public static List<TranslationChange> Confirm(IEnumerable<TranslationEntry> entries, string pattern, IReadOnlyCollection<string>? languages)
    {
        var cleared = new List<TranslationChange>();
        foreach (var entry in entries.Where(e => Matches(e.Key, pattern)))
            foreach (var language in entry.Stale.Keys.ToList())
                if (languages is null || languages.Contains(language))
                {
                    entry.Stale.Remove(language);
                    cleared.Add(new TranslationChange(entry.Key, language, "confirmed"));
                }
        return cleared;
    }

    /// <summary>Counts per language: current, stale and missing translations.</summary>
    public static SortedDictionary<string, (int Current, int Stale, int Missing)> Counts(IEnumerable<TranslationEntry> entries, ResourceStrings strings)
    {
        var counts = new SortedDictionary<string, (int Current, int Stale, int Missing)>(StringComparer.Ordinal);
        foreach (var entry in entries)
            foreach (var language in strings.LanguagesOf(entry.Key))
            {
                var (c, s, m) = counts.GetValueOrDefault(language);
                counts[language] = entry.StatusOf(language) switch
                {
                    "stale" => (c, s + 1, m),
                    "current" => (c + 1, s, m),
                    _ => (c, s, m + 1),
                };
            }
        return counts;
    }
}
