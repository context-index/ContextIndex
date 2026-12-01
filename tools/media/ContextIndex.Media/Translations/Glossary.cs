// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Media.Translations;

public sealed record GlossaryFinding(string Key, string Language, string Term, string Translation, IReadOnlyList<string> Approved);

/// <summary>
/// The glossary's checks: which terms an English text uses (its English forms as whole words, any case), and whether a translation of
/// such a text uses an approved translation of the term (one of the approved forms anywhere in the text, any case, so inflected and
/// prefixed forms such as Arabic words with their article count). Words are not given ids of their own: grammar (plurals, cases, the
/// Arabic dual) makes word-by-word ids useless; a term is checked per text. Parts of paths and identifiers (<c>/api/v1/admin/plugins</c>,
/// <c>vector-space-builder</c>) are not the term.
/// </summary>
public sealed class Glossary
{
    private readonly List<(GlossaryTerm Term, Regex English)> terms;

    public Glossary(IEnumerable<GlossaryTerm> glossary)
    {
        terms = glossary.Where(t => t.English.Count > 0)
            .Select(t => (t, new Regex(@"(?<![\p{L}\p{N}/_-])(?:" + string.Join('|', t.English.OrderByDescending(f => f.Length).Select(Regex.Escape)) + @")(?![\p{L}\p{N}/_-])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200))))
            .OrderBy(p => p.t.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>The ids of the terms an English text uses.</summary>
    public IReadOnlyList<string> TermsOf(string english) => terms.Where(t => t.English.IsMatch(english)).Select(t => t.Term.Id).ToList();

    /// <summary>Translations of texts with a term that use none of the term's approved forms (terms without forms for a language are not checked).</summary>
    public List<GlossaryFinding> Check(ResourceStrings strings)
    {
        var findings = new List<GlossaryFinding>();
        foreach (var (key, english) in strings.English)
            foreach (var (term, pattern) in terms)
            {
                if (term.Exceptions.Contains(key) || !pattern.IsMatch(english)) continue;
                foreach (var language in strings.LanguagesOf(key))
                {
                    if (!term.Translations.TryGetValue(language, out var forms) || forms.Count == 0) continue;
                    if (strings.Value(language, key) is not { } value) continue;
                    var lower = value.ToLowerInvariant();
                    if (!forms.Any(f => lower.Contains(f.ToLowerInvariant(), StringComparison.Ordinal)))
                        findings.Add(new GlossaryFinding(key, language, term.Id, value, forms));
                }
            }
        return findings;
    }
}
