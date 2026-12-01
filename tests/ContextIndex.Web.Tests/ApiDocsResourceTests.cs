// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The translations of the API reference (<c>/api/docs</c>): the OpenAPI text (<c>ApiDocs.*.resx</c>) exists in all nine
/// languages with the keys of English (a missing one is pending: PendingTranslations) and keeps every code span, placeholder and Markdown line; Scalar's interface is built in or
/// supplied (<c>ScalarUi.*.resx</c>) for every UI language.
/// </summary>
public sealed partial class ApiDocsResourceTests
{
    private static string ResourcesDirectory => Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Resources");

    public static TheoryData<string> Translations() => new(UiLanguages.All.Where(l => l.Code != UiLanguages.DefaultCode).Select(l => l.Code));

    public static TheoryData<string> ScalarTranslations() =>
        new(UiLanguages.All.Select(l => l.Code).Where(c => !ApiReferenceLocalization.BuiltInLocales.Contains(c)));

    private static Dictionary<string, string> Load(string set, string code)
    {
        var file = Path.Combine(ResourcesDirectory, code == UiLanguages.DefaultCode ? $"{set}.resx" : $"{set}.{code}.resx");
        Assert.True(File.Exists(file), file);
        return XDocument.Load(file).Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => ((string?)e.Element("value") ?? "").ReplaceLineEndings("\n"), StringComparer.Ordinal);
    }

    private static List<string> Bag(Regex pattern, string text) => pattern.Matches(text).Select(m => m.Value).Order(StringComparer.Ordinal).ToList();

    private static string WithoutCode(string text) => CodeSpan().Replace(text, "");

    [Fact]
    public void Every_ui_language_has_an_api_docs_resource_file_and_the_keys_match_their_english_text()
    {
        var files = Directory.GetFiles(ResourcesDirectory, "ApiDocs*.resx")
            .Select(f => Path.GetFileName(f) is var n && n == "ApiDocs.resx" ? "en" : n.Split('.')[1]).Order(StringComparer.Ordinal);
        Assert.Equal(UiLanguages.All.Select(l => l.Code).Order(StringComparer.Ordinal), files);
        var english = Load("ApiDocs", UiLanguages.DefaultCode);
        Assert.True(english.Count > 400, $"only {english.Count} texts");
        // The key is derived from the English text, so a changed text gets a new key (and needs new translations).
        var stale = english.Where(e => ApiDocsLocalizer.KeyOf(e.Value) != e.Key).Select(e => e.Key).ToList();
        Assert.True(stale.Count == 0, "Keys that do not match their English text: " + string.Join(", ", stale));
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Api_docs_translations_have_every_key_and_keep_code_placeholders_and_lines(string code)
    {
        var english = Load("ApiDocs", UiLanguages.DefaultCode);
        var translated = Load("ApiDocs", code);
        // A text the language lacks is pending (the reference shows the English text); a key English lacks is a leftover and an error.
        Assert.Empty(translated.Keys.Except(english.Keys).Order(StringComparer.Ordinal));
        PendingTranslations.Report($"{code}: ApiDocs", PendingTranslations.MissingKeys(english, translated));
        foreach (var (key, source) in english)
        {
            if (!translated.TryGetValue(key, out var text)) continue;
            Assert.False(string.IsNullOrWhiteSpace(text), $"{code}: {key} is empty");
            Assert.True(Bag(CodeSpan(), source).SequenceEqual(Bag(CodeSpan(), text)), $"{code}: {key} changes a code span: {text}");
            Assert.True(Bag(Placeholder(), WithoutCode(source)).SequenceEqual(Bag(Placeholder(), WithoutCode(text))), $"{code}: {key} changes a placeholder: {text}");
            Assert.True(source.Count(c => c == '\n') == text.Count(c => c == '\n'), $"{code}: {key} changes the Markdown lines");
            Assert.True(source.Count(c => c == '|') == text.Count(c => c == '|'), $"{code}: {key} changes a Markdown table");
        }
        // The parameter descriptions are composed with these format strings.
        Assert.Contains("`1`", string.Format(CultureInfo.InvariantCulture, translated[ApiDocsLocalizer.KeyOf("Default: `{0}`.")], "1"), StringComparison.Ordinal);
        var range = string.Format(CultureInfo.InvariantCulture, translated[ApiDocsLocalizer.KeyOf("Range: {0} to {1}.")], "1", "50");
        Assert.Contains("1", range, StringComparison.Ordinal);
        Assert.Contains("50", range, StringComparison.Ordinal);
    }

    [Fact]
    public void German_api_docs_use_swiss_spelling()
    {
        var offending = Load("ApiDocs", "de").Where(e => e.Value.Contains('ß', StringComparison.Ordinal)).Select(e => e.Key).ToList();
        Assert.True(offending.Count == 0, string.Join(", ", offending));
    }

    [Fact]
    public void Scalar_ships_six_of_the_ui_languages_and_the_others_have_interface_translations()
    {
        Assert.Equal(["ar", "de", "en", "es", "fr", "pt"], ApiReferenceLocalization.BuiltInLocales.Order(StringComparer.Ordinal));
        var files = Directory.GetFiles(ResourcesDirectory, "ScalarUi.*.resx").Select(f => Path.GetFileName(f).Split('.')[1]).Order(StringComparer.Ordinal);
        Assert.Equal(["el", "it", "tr"], files);
        Assert.True(File.Exists(Path.Combine(ResourcesDirectory, "ScalarUi.resx")));
    }

    [Theory]
    [MemberData(nameof(ScalarTranslations))]
    public void Scalar_translations_cover_every_interface_text_and_keep_placeholders(string code)
    {
        var english = Load("ScalarUi", UiLanguages.DefaultCode);
        var translated = Load("ScalarUi", code);
        Assert.True(english.Count > 500, $"only {english.Count} Scalar texts");
        // A text the language lacks is pending (Scalar shows its English text); a key English lacks is a leftover and an error.
        Assert.Empty(translated.Keys.Except(english.Keys).Order(StringComparer.Ordinal));
        var pending = PendingTranslations.MissingKeys(english, translated);
        PendingTranslations.Report($"{code}: ScalarUi", pending);
        foreach (var (key, source) in english)
        {
            if (!translated.TryGetValue(key, out var text)) continue;
            Assert.False(string.IsNullOrWhiteSpace(text), $"{code}: {key} is empty");
            Assert.True(Bag(Placeholder(), source).SequenceEqual(Bag(Placeholder(), text)), $"{code}: {key} changes a placeholder: {text}");
        }
        // The overrides are nested like Scalar's translation tables; the embedded API client's texts sit under apiClient.
        var nested = ApiReferenceLocalization.TranslationsFor(code);
        Assert.Equal(translated["navigation.introduction"], (string?)nested["navigation"]?["introduction"]);
        Assert.Equal(translated["apiClient.addressBar.send"], (string?)nested["apiClient"]?["addressBar"]?["send"]);
        Assert.Equal(english.Count - pending.Count, Count(nested));

        static int Count(JsonObject node) => node.Sum(p => p.Value is JsonObject child ? Count(child) : 1);
    }

    [GeneratedRegex("`[^`]*`")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"\{[A-Za-z0-9_]+\}")]
    private static partial Regex Placeholder();
}
