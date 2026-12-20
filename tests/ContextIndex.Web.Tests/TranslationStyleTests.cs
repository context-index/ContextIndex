// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Style of the translations (docs/LOCALIZATION.md) in the UI texts (<c>SharedResource</c>), the API reference (<c>ApiDocs</c>) and
/// the API reference viewer (<c>ScalarUi</c>): no English prose left untranslated, one form of address per language (with
/// <see cref="FormOfAddressTests"/>), and the
/// question marks and ellipsis of each language. <see cref="LanguageTests"/> checks keys, placeholders, plurals and German.
/// </summary>
public sealed partial class TranslationStyleTests
{
    private static readonly string[] Sets = ["SharedResource", "ApiDocs", "ScalarUi"];

    /// <summary>Values that are the same in every language although they contain lowercase words: code, examples and units.</summary>
    private static readonly HashSet<string> SameInEveryLanguage = new(StringComparer.Ordinal)
    {
        "GET /api/v1/search", "stdio (local)", "min {0} · max {1}", "Branch / tag / commit", "gen 0: {0} · gen 2: {1}",
        "{0} gen 0 · {1} gen 1 · {2} gen 2", "api, mcp-http, mcp", "bool ModelPlacementApi.IsValidSettingKey(string? key).",
        "cookie, api_key, oauth, anonymous", "4-bit K-quant", "you@example.com",
    };

    /// <summary>
    /// The informal form of address of the languages that are not converted yet (whole words): until its conversion, a language keeps
    /// its current formal register in every text (vous, the third person, εσείς, siz), so that no page mixes both. A converted language
    /// (<see cref="FormOfAddressTests.Converted"/>) is checked the other way round by <see cref="FormOfAddressTests"/>.
    /// </summary>
    private static readonly Dictionary<string, Regex> OtherAddress = new(StringComparer.Ordinal)
    {
        ["fr"] = new(@"\b(?:tu|toi|ton|tes)\b", RegexOptions.IgnoreCase),
        ["pt"] = new(@"\b(?:tu|teu|tua|teus|tuas|podes|tens|queres|você|vocês)\b", RegexOptions.IgnoreCase),
        ["el"] = new(@"(?<!\w)(?:σου|μπορείς|έχεις|θέλεις|Επίλεξε|Πάτησε)(?!\w)"),
        ["tr"] = new(@"\b(?:sen|senin|sana|seni)\b", RegexOptions.IgnoreCase),
    };

    public static TheoryData<string> Translations() => new(UiLanguages.All.Where(l => l.Code != UiLanguages.DefaultCode).Select(l => l.Code));

    public static TheoryData<string> AddressLanguages() =>
        new(OtherAddress.Keys.Where(code => !FormOfAddressTests.EnforcedLanguages().Contains(code, StringComparer.Ordinal)));

    private static Dictionary<string, string>? Load(string set, string code)
    {
        var file = Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Resources",
            code == UiLanguages.DefaultCode ? $"{set}.resx" : $"{set}.{code}.resx");
        if (!File.Exists(file)) return null;
        return XDocument.Load(file).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => ((string?)e.Element("value") ?? "").ReplaceLineEndings("\n"), StringComparer.Ordinal);
    }

    /// <summary>Every translated value of a language with its key and set (ScalarUi only exists for the languages Scalar does not ship).</summary>
    private static IEnumerable<(string Set, string Key, string English, string Text)> Values(string code)
    {
        foreach (var set in Sets)
        {
            var english = Load(set, UiLanguages.DefaultCode)!;
            var translated = Load(set, code);
            if (translated is null) continue;
            foreach (var (key, text) in translated)
                if (english.TryGetValue(key, out var source)) yield return (set, key, source, text);
        }
    }

    /// <summary>
    /// English prose: two or more lowercase words once code spans, paths, placeholders, URLs and &lt;tokens&gt; are removed
    /// (a plural text by its "other" form: "# embeddings" is one word).
    /// </summary>
    public static bool IsEnglishProse(string text)
    {
        if (SameInEveryLanguage.Contains(text)) return false;
        var prose = NotProse().Replace(PluralFormOtherThanOther().Replace(text, ""), "0");
        return ProseWord().Matches(prose).Count >= 2;
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void No_english_prose_is_left_untranslated(string code)
    {
        var untranslated = Values(code).Where(v => v.Text == v.English && IsEnglishProse(v.Text)).Select(v => $"{v.Set} {v.Key}: '{v.Text}'").ToList();
        Assert.True(untranslated.Count == 0, $"{code}: untranslated English text:\n" + string.Join("\n", untranslated));
    }

    [Theory]
    [InlineData("Delete the project", true)]
    [InlineData("{0} of {1} indexed files", true)]
    [InlineData("{0, plural, one {# embedding} other {# embeddings}}", false)]
    [InlineData("Hugging Face", false)]
    [InlineData("SHA-256", false)]
    [InlineData("Embeddings", false)]
    [InlineData("`GET /api/v1/health` · `/openapi/v1.json`", false)]
    [InlineData("GET /api/v1/search", false)]
    [InlineData("…/resolve/<revision>/<file>.gguf", false)]
    public void The_untranslated_check_finds_english_sentences_but_not_names_and_code(string text, bool prose) =>
        Assert.Equal(prose, IsEnglishProse(text));

    [Theory]
    [MemberData(nameof(AddressLanguages))]
    public void Each_language_addresses_the_user_in_one_way(string code)
    {
        var pattern = OtherAddress[code];
        var findings = Values(code).Where(v => v.Set != "ScalarUi" && pattern.IsMatch(WithoutCode(v.Text)))
            .Select(v => $"{v.Set} {v.Key}: '{pattern.Match(WithoutCode(v.Text)).Value}' in '{v.Text}'").ToList();
        Assert.True(findings.Count == 0, $"{code}: other form of address:\n" + string.Join("\n", findings));
    }

    [Fact]
    public void Spanish_questions_open_with_an_inverted_question_mark()
    {
        var findings = new List<string>();
        foreach (var (set, key, _, text) in Values("es").Where(v => v.Text != v.English))
        {
            var prose = NotProse().Replace(text, "0");
            foreach (Match question in QuestionEnd().Matches(prose))
            {
                var sentence = SentenceBoundary().Split(prose[..question.Index])[^1];
                if (!sentence.Contains('¿', StringComparison.Ordinal)) findings.Add($"{set} {key}: '{text}'");
            }
        }
        Assert.True(findings.Count == 0, "Spanish question without '¿':\n" + string.Join("\n", findings.Distinct()));
    }

    [Theory]
    [InlineData("el", @"[\p{IsGreek}\p{IsGreekExtended}][»""')]?\?(?!\w)", "Greek asks with ';'")]
    [InlineData("ar", @"\p{IsArabic}[»""')]?\s*[?;,](?!\w)", "Arabic uses ؟ ؛ ،")]
    public void Greek_and_arabic_sentences_use_their_own_punctuation(string code, string latinPunctuation, string rule)
    {
        var pattern = new Regex(latinPunctuation);
        var findings = Values(code).Where(v => pattern.IsMatch(NotProse().Replace(v.Text, "0"))).Select(v => $"{v.Set} {v.Key}: '{v.Text}'").ToList();
        Assert.True(findings.Count == 0, $"{code}: {rule}:\n" + string.Join("\n", findings));
    }

    /// <summary>
    /// Arabic says "code" as "الكود البرمجي" (later in the same text "الكود") and "source code" as "الكود المصدري", never
    /// "شيفرة" in any form (الشيفرة، شيفرته …).
    /// </summary>
    [Fact]
    public void Arabic_says_code_and_never_shifra()
    {
        var findings = Values("ar").Where(v => Shifra().IsMatch(v.Text)).Select(v => $"{v.Set} {v.Key}: '{v.Text}'").ToList();
        Assert.True(findings.Count == 0, "ar: use الكود البرمجي / الكود / الكود المصدري instead of شيفرة:\n" + string.Join("\n", findings));
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void The_ellipsis_character_is_kept(string code)
    {
        var findings = Values(code).Where(v => v.English.Contains('…', StringComparison.Ordinal) && !v.English.Contains("...", StringComparison.Ordinal)
                && v.Text.Contains("...", StringComparison.Ordinal))
            .Select(v => $"{v.Set} {v.Key}: '{v.Text}'").ToList();
        Assert.True(findings.Count == 0, $"{code}: '...' instead of '…':\n" + string.Join("\n", findings));
    }

    private static string WithoutCode(string text) => NotProse().Replace(text, "0");

    /// <summary>
    /// Never prose: code spans, URLs, &lt;tokens&gt;, placeholders ("{0}", "{1:N0}") and the syntax of plural arguments
    /// ("{0, plural,", "one {", "#"; the forms themselves are prose), and the nullable type references of the API reference's member
    /// documentation ("string? PluginNetworkPermission.Endpoint": a type, "?", then Type.Member).
    /// </summary>
    [GeneratedRegex(@"\b[A-Za-z_][\w.]*(?:&(?:amp;)?lt;[^?]*?&(?:amp;)?gt;|<[^<>]*>)?\?(?=\s+[A-Z]\w*\.[A-Z])|`[^`]*`|https?://\S+|<[^<>\s]+>|\S*[/\\]\S*|\{\d+(?:[,:][^{}]*)?\}|\{\d+\s*,\s*plural\s*,|\b(?:zero|one|two|few|many|other)\s*\{|=\d+\s*\{|#")]
    private static partial Regex NotProse();

    /// <summary>A plural form other than "other" (its text may contain placeholders such as "{1}").</summary>
    [GeneratedRegex(@"(?:\b(?:zero|one|two|few|many)|=\d+)\s*\{(?:[^{}]|\{[^{}]*\})*\}")]
    private static partial Regex PluralFormOtherThanOther();

    [GeneratedRegex(@"\b[a-z]{3,}\b")]
    private static partial Regex ProseWord();

    /// <summary>A question mark right after a word (not "?" as a symbol or in a query string).</summary>
    [GeneratedRegex(@"(?<=[\p{L}»)])\?")]
    private static partial Regex QuestionEnd();

    [GeneratedRegex(@"[.!?]\s")]
    private static partial Regex SentenceBoundary();

    /// <summary>"شيفرة" and its forms with a suffix ("شيفرته", "شيفرتها").</summary>
    [GeneratedRegex("شيفر[ةت]")]
    private static partial Regex Shifra();
}
