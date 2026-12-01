// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Media.Infrastructure;

namespace ContextIndex.Media.Translations;

/// <summary>
/// The work of the pre-public translation pass (AGENTS.md, "Translations: English only per ticket"). Tickets write new UI strings and
/// documentation pages in English only, so a key a language lacks (status <c>missing</c> in the catalog) and an English documentation
/// page without a page of the language are <b>pending</b>: the product and the documentation site show the English text or page there.
/// They are reported (<c>media sync</c>, <c>media translations status</c>) but are no error, until the pre-public gate sets
/// <see cref="StrictVariable"/>: then pending and stale translations fail <c>media sync</c> and <c>media translations status</c>, like the
/// tests (<c>tests/Shared/PendingTranslations.cs</c>).
/// </summary>
public static class PendingWork
{
    /// <summary>The environment variable of the strict mode, shared with the tests: <c>1</c> (or <c>true</c>) makes pending translations fail.</summary>
    public const string StrictVariable = "CONTEXTINDEX_STRICT_TRANSLATIONS";

    public static bool IsStrict(string? value) =>
        value?.Trim() is { } v && (v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("yes", StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the strict mode is on in this process.</summary>
    public static bool Strict => IsStrict(Environment.GetEnvironmentVariable(StrictVariable));

    private static bool IsPage(string file) => file.EndsWith(".md", StringComparison.Ordinal) || file.EndsWith(".mdx", StringComparison.Ordinal);

    /// <summary>
    /// Per translated language the English documentation pages (paths below <see cref="TranslationConfig.Docs"/>) that have no page of that
    /// language (the same path below <see cref="TranslationConfig.TranslatedDocs"/>, as <c>.md</c> or <c>.mdx</c>).
    /// </summary>
    public static SortedDictionary<string, List<string>> PendingDocsPages(IRepoFiles files, TranslationConfig config, IReadOnlyList<string> languages)
    {
        var result = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        if (languages.Count == 0) return result;
        var english = files.List(config.Docs).Where(IsPage).Select(f => Stem(f[config.Docs.Length..])).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        foreach (var language in languages.Skip(1))
        {
            var root = DocsQuotes.PageRoot(config, language, languages[0]);
            var translated = files.List(root).Where(IsPage).Select(f => Stem(f[root.Length..])).ToHashSet(StringComparer.Ordinal);
            result[language] = english.Where(p => !translated.Contains(p)).ToList();
        }
        return result;

        static string Stem(string page) => page.EndsWith(".mdx", StringComparison.Ordinal) ? page[..^4] : page.EndsWith(".md", StringComparison.Ordinal) ? page[..^3] : page;
    }
}
