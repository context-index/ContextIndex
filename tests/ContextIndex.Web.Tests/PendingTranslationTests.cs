// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Tests;

/// <summary>The resource set of the pending translation fixture (<c>Resources/PendingTranslationFixture*.resx</c> of this project).</summary>
public sealed class PendingTranslationFixture;

/// <summary>
/// Pending translations (<see cref="PendingTranslations"/>, AGENTS.md): a UI string that only English has is shown in English in every UI
/// culture (also region cultures such as pt-PT, de-CH, ar-SY and unsupported ones), never as its key and without errors, also as a plural
/// text; the tests report such a string instead of failing, and strict mode (<c>CONTEXTINDEX_STRICT_TRANSLATIONS=1</c>) fails on it. The
/// fixture resources have one key in every language and two keys in English only.
/// </summary>
public sealed partial class PendingTranslationTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private static readonly Dictionary<string, string> Save = new(StringComparer.Ordinal)
    {
        ["en"] = "Save", ["de"] = "Speichern", ["ar"] = "حفظ", ["tr"] = "Kaydet", ["fr"] = "Enregistrer", ["es"] = "Guardar", ["it"] = "Salva",
        ["pt"] = "Guardar", ["el"] = "Αποθήκευση",
    };

    private static string FixtureFile(string code) => Path.Combine(TestHost.RepositoryRoot(), "tests", "ContextIndex.Web.Tests", "Resources",
        code == UiLanguages.DefaultCode ? "PendingTranslationFixture.resx" : $"PendingTranslationFixture.{code}.resx");

    /// <summary>Every UI language, region cultures of them (the browser's Accept-Language) and a culture without a UI language.</summary>
    public static TheoryData<string> Cultures() =>
    [
        "en", "en-US", "en-GB", "de", "de-CH", "de-DE", "ar", "ar-SY", "ar-SA", "tr", "tr-TR", "fr", "fr-FR", "fr-CH", "es", "es-ES", "es-MX",
        "it", "it-IT", "pt", "pt-PT", "pt-BR", "el", "el-GR", "ja",
    ];

    [Theory]
    [MemberData(nameof(Cultures))]
    public void A_pending_text_is_shown_in_english_in_every_culture(string culture)
    {
        var language = UiLanguages.For(CultureInfo.GetCultureInfo(culture)).Code;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        CultureInfo.CurrentCulture = UiLanguages.FormattingCulture(language);
        var localizer = context.Services.GetRequiredService<IStringLocalizer<PendingTranslationFixture>>();

        // The translated key in the language of the culture (region cultures use their language's resources).
        Assert.Equal(Save[language], localizer["Translated"].Value);
        // The pending keys: the English text, never the key, also formatted and as a plural text with the language's plural categories.
        var pending = localizer["EnglishOnly", "the project"];
        Assert.False(pending.ResourceNotFound);
        Assert.Equal("New text for the project", pending.Value);
        foreach (var count in new[] { 0, 1, 2, 3, 11, 100, 1234 })
        {
            var shown = localizer["EnglishOnlyCount", count].Value;
            Assert.Matches(EnglishCount(), shown);
            Assert.Contains(count.ToString(CultureInfo.CurrentCulture), shown, StringComparison.Ordinal);
        }
        Assert.True(localizer["NoSuchKeyAnywhere"].ResourceNotFound);

        // The real UI resources resolve through the same chain (pt-PT → pt → English).
        var ui = context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        Assert.False(ui["Language"].ResourceNotFound);
        if (language != UiLanguages.DefaultCode) Assert.NotEqual("Language", ui["Language"].Value);
    }

    [Fact]
    public void A_key_only_english_has_is_reported_as_pending_and_fails_in_strict_mode()
    {
        var english = PendingTranslations.ReadResx(FixtureFile(UiLanguages.DefaultCode));
        foreach (var code in UiLanguages.All.Select(l => l.Code).Where(c => c != UiLanguages.DefaultCode))
        {
            var translated = PendingTranslations.ReadResx(FixtureFile(code));
            var pending = PendingTranslations.MissingKeys(english, translated);
            Assert.Equal(["EnglishOnly", "EnglishOnlyCount"], pending);

            // Default: a note (test output and warning), no failure (shown once, for German).
            if (code == "de") PendingTranslations.Report($"{code}: fixture", pending, strict: false);
            // Strict mode: the failure the check had before, with every missing key.
            var failure = Assert.ThrowsAny<Exception>(() => PendingTranslations.Report($"{code}: fixture", pending, strict: true));
            Assert.Contains("EnglishOnly", failure.Message, StringComparison.Ordinal);
            Assert.Contains("EnglishOnlyCount", failure.Message, StringComparison.Ordinal);
            Assert.Contains(PendingTranslations.StrictVariable, failure.Message, StringComparison.Ordinal);

            // A per-language test skips the language with its reason by default, and runs (and fails) in strict mode.
            Assert.Equal($"{code}: fixture: 2 pending translation(s) (English is shown until the pre-public translation pass): EnglishOnly, EnglishOnlyCount",
                PendingTranslations.SkipReason($"{code}: fixture", pending, strict: false));
            Assert.Null(PendingTranslations.SkipReason($"{code}: fixture", pending, strict: true));
        }
        // Nothing pending: no note, no skip, in both modes.
        PendingTranslations.Report("de: nothing", [], strict: true);
        Assert.Null(PendingTranslations.SkipReason("de: nothing", [], strict: false));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    [InlineData("1", true)]
    [InlineData(" 1 ", true)]
    [InlineData("true", true)]
    [InlineData("TRUE", true)]
    public void Strict_mode_is_switched_on_by_the_environment_variable(string? value, bool strict) =>
        Assert.Equal(strict, PendingTranslations.IsStrict(value));

    [GeneratedRegex(@"^\d[\d,.]* new files?$")]
    private static partial Regex EnglishCount();

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }
}
