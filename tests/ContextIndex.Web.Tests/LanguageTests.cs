// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using static ContextIndex.Web.Tests.Dom;
using AngleSharp.Dom;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ContextIndex.Core.Text;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Tests;

/// <summary>
/// UI languages (docs/LOCALIZATION.md): every resource file has every key (or the key is pending: PendingTranslations) with the same placeholders, format strings render
/// in every culture, service messages are translated, the language picker lists every language with flag and native name,
/// and Arabic is rendered right-to-left with Latin digits.
/// </summary>
public sealed partial class LanguageTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private readonly CultureInfo previousUi = CultureInfo.CurrentUICulture;
    private readonly CultureInfo previous = CultureInfo.CurrentCulture;

    private static string WebRoot => Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web");

    public static TheoryData<string> Translations() => new(UiLanguages.All.Where(l => l.Code != UiLanguages.DefaultCode).Select(l => l.Code));

    public static TheoryData<string> Languages() => new(UiLanguages.All.Select(l => l.Code));

    private static Dictionary<string, string> Resources(string code) =>
        XDocument.Load(Path.Combine(WebRoot, "Resources", code == UiLanguages.DefaultCode ? "SharedResource.resx" : $"SharedResource.{code}.resx"))
            .Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal);

    /// <summary>
    /// The arguments a text uses, as "{0}", "{1}" …: plain placeholders and plural arguments (<c>{0, plural, …}</c>, whose forms may repeat
    /// other placeholders, so each argument counts once).
    /// </summary>
    private static List<string> Placeholders(string text) =>
        ArgumentPattern().Matches(text).Select(m => "{" + m.Groups[1].Value + "}").Distinct().Order(StringComparer.Ordinal).ToList();

    [Fact]
    public void Nine_languages_with_flags_and_native_names_and_a_resource_file_each()
    {
        Assert.Equal(["en", "de", "ar", "tr", "fr", "es", "it", "pt", "el"], UiLanguages.All.Select(l => l.Code));
        Assert.Equal(["English", "Deutsch", "العربية", "Türkçe", "Français", "Español", "Italiano", "Português", "Ελληνικά"], UiLanguages.All.Select(l => l.NativeName));
        // English: USA, German: Switzerland, Arabic: Syria, Greek: Greece.
        Assert.Equal(["us.svg", "ch.svg", "sy.svg", "tr.svg", "fr.svg", "es.svg", "it.svg", "pt.svg", "gr.svg"], UiLanguages.All.Select(l => l.Flag));
        foreach (var language in UiLanguages.All)
            Assert.True(File.Exists(Path.Combine(WebRoot, "wwwroot", language.FlagUrl)), language.FlagUrl);
        var files = Directory.GetFiles(Path.Combine(WebRoot, "Resources"), "SharedResource*.resx")
            .Select(f => Path.GetFileName(f) is var n && n == "SharedResource.resx" ? "en" : n.Split('.')[1]).Order(StringComparer.Ordinal);
        Assert.Equal(UiLanguages.All.Select(l => l.Code).Order(StringComparer.Ordinal), files);
        Assert.Equal(["ar"], UiLanguages.All.Where(l => l.RightToLeft).Select(l => l.Code));
        Assert.Equal("rtl", UiLanguages.For(CultureInfo.GetCultureInfo("ar-SY")).Direction);
        Assert.Equal("ltr", UiLanguages.For(CultureInfo.GetCultureInfo("de-CH")).Direction);
        // Unsupported cultures fall back to English.
        Assert.Equal("en", UiLanguages.For(CultureInfo.GetCultureInfo("ja")).Code);
        Assert.Null(UiLanguages.Find("xx"));
    }

    [Fact]
    public void The_syrian_flag_is_the_current_one()
    {
        // Green-white-black horizontal tricolour with three red stars (adopted 2025), not the former red-white-black flag.
        var svg = File.ReadAllText(Path.Combine(WebRoot, "wwwroot", "lib", "flag-icons", "flags", "4x3", "sy.svg"));
        Assert.Contains("#007a3d", svg, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("#ce1126", svg, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, Regex.Matches(svg, "39-120 39 120").Count);
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Every_resource_is_translated_with_the_same_placeholders(string code)
    {
        var english = Resources("en");
        var translated = Resources(code);
        // A key the language lacks is pending (the UI shows the English text); a key English lacks is a leftover and an error.
        Assert.Empty(translated.Keys.Except(english.Keys).Order(StringComparer.Ordinal));
        PendingTranslations.Report($"{code}: SharedResource", PendingTranslations.MissingKeys(english, translated));
        foreach (var (key, value) in english)
        {
            if (!translated.TryGetValue(key, out var text)) continue;
            Assert.False(string.IsNullOrWhiteSpace(text), $"{code}: empty value for {key}");
            Assert.True(Placeholders(value).SequenceEqual(Placeholders(text)), $"{code}: placeholders of {key} differ: '{text}'");
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_format_string_renders_with_sample_arguments(string code)
    {
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = UiLanguages.FormattingCulture(code);
        var localizer = context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        foreach (var (key, value) in Resources("en"))
        {
            var used = ArgumentPattern().Matches(value).Select(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToHashSet();
            var arguments = Enumerable.Range(0, used.Count == 0 ? 0 : used.Max() + 1).Select(i => (object)$"«arg{i}»").ToArray();
            var text = localizer[key, arguments];
            Assert.False(text.ResourceNotFound, $"{code}: {key} not found");
            foreach (var index in used) Assert.Contains($"«arg{index}»", text.Value, StringComparison.Ordinal);
            Assert.DoesNotMatch(PlaceholderPattern(), text.Value);
            if (!PluralFormat.HasPlural(value)) continue;
            // Plural texts render for counts of every category (Arabic: zero, one, two, few, many, other) without leftovers.
            foreach (var count in new[] { 0, 1, 2, 3, 11, 100, 1234 })
            {
                var numbers = Enumerable.Range(0, used.Max() + 1).Select(_ => (object)count).ToArray();
                var shown = localizer[key, numbers].Value;
                Assert.DoesNotContain("plural", shown, StringComparison.Ordinal);
                Assert.DoesNotContain("#", shown, StringComparison.Ordinal);
                Assert.DoesNotMatch(PlaceholderPattern(), shown);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Plural_texts_give_a_form_for_every_plural_category_of_the_language(string code)
    {
        var categories = PluralRules.Categories(code).Order(StringComparer.Ordinal).ToList();
        var english = Resources("en");
        var plural = 0;
        foreach (var (key, text) in Resources(code))
        {
            if (!PluralFormat.HasPlural(text)) continue;
            plural++;
            // Service messages must keep the server's text, and the diagnostics report formats its texts itself (string.Format).
            Assert.False(key.StartsWith(ServiceMessageLocalizer.ResourcePrefix, StringComparison.Ordinal) || key.StartsWith("DiagRpt", StringComparison.Ordinal),
                $"{code}: {key} must stay a plain format string");
            var arguments = PluralFormat.Arguments(text);
            Assert.True(arguments.Count > 0, $"{code}: {key} has a malformed plural argument: '{text}'");
            foreach (var (index, forms) in arguments)
            {
                Assert.True(forms.Keys.Where(k => !k.StartsWith('=')).Order(StringComparer.Ordinal).SequenceEqual(categories),
                    $"{code}: {key} {{{index}}} has the forms [{string.Join(", ", forms.Keys)}], expected [{string.Join(", ", categories)}]");
                // The number is shown in every form; Arabic writes one and two (and may write zero) as words: "مشروع واحد", "مشروعان".
                foreach (var (category, form) in forms)
                    Assert.True(form.Contains('#', StringComparison.Ordinal) || (code == "ar" && category is PluralRules.Zero or PluralRules.One or PluralRules.Two),
                        $"{code}: {key} {{{index}}} form '{category}' does not show the number: '{form}'");
            }
        }
        // English counts are plural texts too (one form per category), so no language falls back to "1 projects".
        Assert.True(plural >= 150, $"{code}: only {plural} plural texts");
        // A pending translation shows the English plural text, which falls back to its "other" form for the language's other categories.
        var translated = Resources(code);
        Assert.All(english.Where(e => PluralFormat.HasPlural(e.Value) && (translated.ContainsKey(e.Key) || PendingTranslations.Strict)),
            e => Assert.True(translated.TryGetValue(e.Key, out var text) && PluralFormat.HasPlural(text),
                $"{code}: {e.Key} is a plural text in English but not in this language"));
    }

    [Theory]
    [MemberData(nameof(Translations))]
    public void Service_messages_are_translated_in_every_language(string code)
    {
        var translated = Resources(code);
        var pending = new List<string>();
        foreach (var (messageCode, template) in ServiceMessages.All)
        {
            var key = ServiceMessageLocalizer.ResourcePrefix + messageCode;
            // A message without a translation is pending: the UI shows the server's English text.
            if (!translated.TryGetValue(key, out var text))
            {
                pending.Add(key);
                continue;
            }
            Assert.True(Placeholders(template).SequenceEqual(Placeholders(text)), $"{code}: placeholders of {key} differ");
            // Translated unless the message is only names and placeholders (e.g. "PostgreSQL: {0}").
            if (ProseWords().Matches(template).Count >= 2) Assert.NotEqual(template, text);
        }
        PendingTranslations.Report($"{code}: service messages", pending);

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        PendingTranslations.SkipIfUiTextPending(code, ServiceMessageLocalizer.ResourcePrefix + "ProjectIdExists");
        var localizer = context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        var shown = localizer.Localize(ServiceMessages.Format(ServiceMessages.ProjectIdExists, "shop"));
        // Italian, Spanish and Portuguese quote values with guillemets, like the rest of their interface.
        Assert.Contains(code is "it" or "es" or "pt" ? "«shop»" : "'shop'", shown, StringComparison.Ordinal);
        Assert.NotEqual("A project with id 'shop' already exists.", shown);
        Assert.Equal(translated[ServiceMessageLocalizer.ResourcePrefix + "ProjectIdExists"].Replace("{0}", "shop", StringComparison.Ordinal), shown);
    }

    [Fact]
    public void German_uses_the_informal_address_and_swiss_spelling()
    {
        // The German UI says "du" (informal) and follows Swiss Standard German (no "ß"). Capitalised Sie/Ihr/Ihnen are not
        // allowed anywhere: mid-sentence they are the formal address, and at the start of a sentence ("Sie werden …" = they)
        // they read as formal in a du-UI, so such sentences name the subject instead ("Diese Ordner werden …").
        // The same rules hold for the API reference, the CLI reference and the documentation site (GermanStyle).
        var german = Resources("de");
        var findings = new List<string>();
        foreach (var (key, value) in german) GermanStyle(key, value, findings);
        Assert.True(findings.Count == 0, "German style:\n" + string.Join("\n", findings));
        Assert.True(german.Values.Count(v => InformalAddress().IsMatch(v)) >= 50, "The German texts address the user with du.");
        Assert.Equal("Mit Liebe in der Schweiz gemacht", german["MadeInSwitzerland"]);
    }

    [Fact]
    public void German_api_reference_cli_reference_and_documentation_use_the_informal_address()
    {
        // The German API reference (ApiDocs.de.resx, also the generated reference pages), the CLI reference texts
        // (CliReference/Translations/de.json) and the documentation site (docs-site/i18n/de: pages with their front matter, code.json,
        // the navbar, footer and sidebar labels) follow the rules of the UI: lowercase du, never Sie/Ihr/Ihnen, no ß.
        var root = TestHost.RepositoryRoot();
        var findings = new List<string>();
        foreach (var data in XDocument.Load(Path.Combine(WebRoot, "Resources", "ApiDocs.de.resx")).Root!.Elements("data"))
            GermanStyle("ApiDocs " + (string)data.Attribute("name")!, (string?)data.Element("value") ?? "", findings);
        var cli = Path.Combine(root, "tests", "ContextIndex.IntegrationTests", "CliReference", "Translations", "de.json");
        var cliTexts = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(cli))!;
        foreach (var (english, text) in cliTexts) GermanStyle($"CLI '{english[..Math.Min(50, english.Length)]}'", text, findings);
        var pages = 0;
        // The generated release-notes page (not committed) quotes the changelog verbatim: skipped (GeneratedDocsPages). So are the cut
        // versions of the documentation (version-<name> below docusaurus-plugin-content-docs): frozen copies of pages that were checked
        // when they were cut, which a later rule must not fail.
        var site = Path.Combine(root, "docs-site");
        foreach (var file in Directory.EnumerateFiles(Path.Combine(site, "i18n", "de"), "*", SearchOption.AllDirectories)
            .Where(f => !GeneratedDocsPages.IsGenerated(site, f) && !f.Replace('\\', '/').Contains("/docusaurus-plugin-content-docs/version-", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal))
        {
            var shown = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                foreach (var (key, message) in DocusaurusMessages(JsonNode.Parse(File.ReadAllText(file)), "")) GermanStyle($"{shown} {key}", message, findings);
            else if (file.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".mdx", StringComparison.OrdinalIgnoreCase))
            {
                GermanStyle(shown, File.ReadAllText(file), findings);
                pages++;
            }
        }
        Assert.True(cliTexts.Count >= 100 && pages >= 100, $"German CLI texts ({cliTexts.Count}) and documentation pages ({pages}) were found.");
        Assert.True(findings.Count == 0, "German style:\n" + string.Join("\n", findings));
    }

    [Fact]
    public void Missing_keys_fall_back_to_english()
    {
        // The neutral (English) resources are the fallback of every culture: a key that only exists in English, e.g. one
        // added by a later change before it is translated, shows the English text instead of the key.
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("el");
        var localizer = context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        Assert.Equal("Γλώσσα", localizer["Language"].Value);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("el-GR");
        Assert.Equal("Γλώσσα", localizer["Language"].Value);
        Assert.True(localizer["NoSuchKeyAnywhere"].ResourceNotFound);
    }

    [Fact]
    public void Arabic_formats_technical_data_with_latin_digits_and_the_gregorian_calendar()
    {
        var arabic = UiLanguages.FormattingCulture("ar");
        Assert.IsType<GregorianCalendar>(arabic.DateTimeFormat.Calendar);
        Assert.Equal("1,234,567.89", 1234567.891.ToString("N2", arabic));
        Assert.Equal("-5", (-5).ToString(arabic));
        Assert.Equal("20/11/2026 18:05", new DateTime(2026, 11, 20, 18, 5, 0).ToString("g", arabic));
        Assert.DoesNotMatch("[٠-٩۰-۹٫٬]", 0.955.ToString("P1", arabic));
        // Every supported formatting culture is the culture of a UI language.
        Assert.Equal(UiLanguages.All.Select(l => l.Code), UiLanguages.FormattingCultures().Select(c => c.Name));
        Assert.Equal(UiLanguages.All.Select(l => l.Code), UiLanguages.UiCultures().Select(c => c.Name));
    }

    [Fact]
    public void Language_picker_lists_every_language_with_flag_and_native_name()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/projects?x=1");
        var cut = context.Render<LanguageSwitch>();

        // A disclosure: <summary> is a native button (Enter/Space toggle it); ci.js adds arrow keys, Home/End and Escape.
        var picker = One(cut, "details[data-ci-langpick]");
        var trigger = One(cut, "details > summary");
        Assert.Equal("Language: English", trigger.GetAttribute("aria-label"));
        Assert.Equal("EN", One(cut, ".ci-langpick-code").TextContent);
        Assert.Equal("true", One(cut, ".ci-langpick-code").GetAttribute("aria-hidden"));
        var triggerFlag = One(cut, "summary img.ci-flag");
        Assert.Equal("lib/flag-icons/flags/4x3/us.svg", triggerFlag.GetAttribute("src"));
        Assert.Equal("", triggerFlag.GetAttribute("alt"));
        Assert.Equal("Language", One(cut, "ul.ci-langpick-list").GetAttribute("aria-label"));

        var options = All(cut, "a[data-ci-langpick-item]");
        Assert.Equal(9, options.Count);
        Assert.Equal(UiLanguages.All.Select(l => l.NativeName), options.Select(o => o.TextContent.Trim()));
        for (var i = 0; i < options.Count; i++)
        {
            var language = UiLanguages.All[i];
            var option = options[i];
            Assert.Equal($"/culture/set?culture={language.Code}&returnUrl=%2Fprojects%3Fx%3D1", option.GetAttribute("href"));
            Assert.Equal(language.Code, option.GetAttribute("hreflang"));
            Assert.Equal(language.Code, option.GetAttribute("lang"));
            Assert.Equal(language.NativeName, option.QuerySelector("bdi")!.TextContent);
            Assert.Equal("false", option.GetAttribute("data-enhance-nav"));
            var flag = option.QuerySelector("img.ci-flag")!;
            Assert.Equal(language.FlagUrl, flag.GetAttribute("src"));
            // Decorative: the name next to it is the accessible name.
            Assert.Equal("", flag.GetAttribute("alt"));
        }
        var current = Assert.Single(options, o => o.GetAttribute("aria-current") == "true");
        Assert.Equal("English", current.TextContent.Trim());
        Assert.NotNull(current.QuerySelector("svg"));
        Assert.Null(picker.GetAttribute("open"));
    }

    [Fact]
    public void Language_picker_shows_the_current_language()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var cut = context.Render<LanguageSwitch>();
        Assert.Equal("اللغة: العربية", One(cut, "summary").GetAttribute("aria-label"));
        Assert.Equal("AR", One(cut, ".ci-langpick-code").TextContent);
        Assert.Equal("lib/flag-icons/flags/4x3/sy.svg", One(cut, "summary img").GetAttribute("src"));
        var current = Assert.Single(All(cut, "a[data-ci-langpick-item]"), o => o.GetAttribute("aria-current") == "true");
        Assert.Equal("ar", current.GetAttribute("hreflang"));
        Assert.Equal("ar", current.GetAttribute("lang"));

        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("el");
        cut = context.Render<LanguageSwitch>();
        Assert.Equal("Γλώσσα: Ελληνικά", One(cut, "summary").GetAttribute("aria-label"));
        Assert.Equal("EL", One(cut, ".ci-langpick-code").TextContent);
        Assert.Equal("lib/flag-icons/flags/4x3/gr.svg", One(cut, "summary img").GetAttribute("src"));
    }

    [Fact]
    public void Language_picker_keyboard_support_is_wired()
    {
        // Keyboard behaviour itself runs in the browser (E2E: LanguageE2ETests); here the hooks it relies on.
        var script = File.ReadAllText(Path.Combine(WebRoot, "wwwroot", "js", "ci.js"));
        foreach (var hook in new[] { "[data-ci-langpick]", "[data-ci-langpick-item]", "ArrowDown", "ArrowUp", "Home", "End", "Escape" })
            Assert.Contains(hook, script, StringComparison.Ordinal);
        var cut = context.Render<LanguageSwitch>();
        Assert.All(All(cut, "a[data-ci-langpick-item]"), a => Assert.False(string.IsNullOrEmpty(a.GetAttribute("href"))));
    }

    [Theory]
    [InlineData("en", "Made with love in Switzerland", "Made with", "in Switzerland")]
    [InlineData("de", "Mit Liebe in der Schweiz gemacht", "Mit", "in der Schweiz gemacht")]
    [InlineData("ar", "صُنع بحبّ في سويسرا", "صُنع بـ", "في سويسرا")]
    [InlineData("el", "Φτιαγμένο με αγάπη στην Ελβετία", "Φτιαγμένο με", "στην Ελβετία")]
    public void Made_in_switzerland_shows_heart_and_swiss_flag_with_an_accessible_sentence(string code, string sentence, string before, string after)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        var cut = context.Render<MadeInSwitzerland>();
        var line = One(cut, "[data-testid=made-in-switzerland]");
        Assert.Equal(sentence, One(cut, ".ci-sr-only").TextContent);
        var visual = One(cut, ".ci-madein-visual");
        Assert.Equal("true", visual.GetAttribute("aria-hidden"));
        Assert.Equal([before, after], visual.QuerySelectorAll(":scope > span").Select(s => s.TextContent));
        Assert.NotNull(visual.QuerySelector("svg.ci-madein-heart"));
        // The square Swiss flag, drawn inline: red field, white cross with arms 6 units wide and 7 long on a 32-unit grid.
        var flag = One(cut, "svg.ci-madein-flag");
        Assert.Equal("0 0 32 32", flag.GetAttribute("viewBox"));
        Assert.Equal(["#DA291C", "#fff"], flag.QuerySelectorAll("path").Select(p => p.GetAttribute("fill")));
        Assert.Equal("M13 6h6v7h7v6h-7v7h-6v-7H6v-6h7z", flag.QuerySelectorAll("path")[1].GetAttribute("d"));
        Assert.Null(line.GetAttribute("title"));

        // Collapsed sidebar: heart and flag only; the sentence stays the accessible text and becomes the tooltip.
        var compact = context.Render<MadeInSwitzerland>(p => p.Add(c => c.Compact, true));
        Assert.Equal(sentence, One(compact, ".ci-sr-only").TextContent);
        Assert.Equal(sentence, One(compact, "[data-testid=made-in-switzerland]").GetAttribute("title"));
        Assert.Empty(compact.Nodes.QuerySelectorAll(".ci-madein-visual > span"));
        Assert.NotNull(compact.Nodes.QuerySelector(".ci-madein-visual svg"));
        Assert.NotNull(compact.Nodes.QuerySelector(".ci-madein-visual svg.ci-madein-flag"));
    }

    [Fact]
    public void Made_in_switzerland_is_in_the_sidebar_also_when_collapsed_and_on_the_sign_in_layout()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        var expanded = context.Render<SideNav>(p => p.Add(c => c.Collapsed, false));
        Assert.Equal("Made with love in Switzerland", One(expanded, "[data-testid=made-in-switzerland] .ci-sr-only").TextContent);
        var collapsed = context.Render<SideNav>(p => p.Add(c => c.Collapsed, true));
        Assert.Contains("ci-madein-compact", One(collapsed, "[data-testid=made-in-switzerland]").ClassName, StringComparison.Ordinal);
        var layout = File.ReadAllText(Path.Combine(WebRoot, "Components", "Layout", "AuthLayout.razor"));
        Assert.Contains("<footer class=\"ci-auth-footer\"><MadeInSwitzerland /></footer>", layout, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ar", "rtl")]
    [InlineData("en", "ltr")]
    [InlineData("el", "ltr")]
    public void Html_element_has_the_language_and_direction_of_the_ui_culture(string code, string direction)
    {
        // App.razor renders <html lang dir> from UiLanguages.Current.
        var app = File.ReadAllText(Path.Combine(WebRoot, "Components", "App.razor"));
        Assert.Contains("<html lang=\"@UiLanguages.Current.Code\" dir=\"@UiLanguages.Current.Direction\" ", app, StringComparison.Ordinal);
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(code);
        Assert.Equal(code, UiLanguages.Current.Code);
        Assert.Equal(direction, UiLanguages.Current.Direction);
    }

    [Fact]
    public void Directional_icons_are_mirrored_in_right_to_left_layouts()
    {
        var arrow = context.Render<Icon>(p => p.Add(c => c.Path, Icons.ArrowRight));
        Assert.Contains("ci-icon-flip", One(arrow, "svg").ClassName, StringComparison.Ordinal);
        var search = context.Render<Icon>(p => p.Add(c => c.Path, Icons.Search));
        Assert.DoesNotContain("ci-icon-flip", One(search, "svg").ClassName, StringComparison.Ordinal);
        var rtl = File.ReadAllText(Path.Combine(WebRoot, "wwwroot", "css", "rtl.css"));
        Assert.Contains("[dir=\"rtl\"] .ci-icon-flip { transform: scaleX(-1); }", rtl, StringComparison.Ordinal);
    }

    [Fact]
    public void Self_hosted_fonts_cover_greek_and_arabic()
    {
        var fonts = File.ReadAllText(Path.Combine(WebRoot, "wwwroot", "css", "fonts.css"));
        foreach (Match url in Regex.Matches(fonts, @"url\(""\.\./fonts/([^""]+)""\)"))
            Assert.True(File.Exists(Path.Combine(WebRoot, "wwwroot", "fonts", url.Groups[1].Value)), url.Groups[1].Value);
        Assert.Contains("inter-greek.woff2", fonts, StringComparison.Ordinal);
        Assert.Contains("noto-sans-arabic.woff2", fonts, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(WebRoot, "wwwroot", "fonts", "OFL-NotoSansArabic.txt")));
        var tokens = File.ReadAllText(Path.Combine(WebRoot, "wwwroot", "css", "tokens.css"));
        Assert.Contains("--ci-font-ui: \"Inter\", \"Noto Sans Arabic\"", tokens, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\{\d+\}")]
    private static partial Regex PlaceholderPattern();

    /// <summary>A placeholder or the start of a plural argument: "{1}" or "{0, plural,".</summary>
    [GeneratedRegex(@"\{(\d+)(?:\}|\s*,\s*plural\s*,)")]
    private static partial Regex ArgumentPattern();

    [GeneratedRegex(@"\b[a-z]{3,}\b")]
    private static partial Regex ProseWords();

    [GeneratedRegex(@"\b(?:Sie|Ihr|Ihre|Ihren|Ihrem|Ihres|Ihrer|Ihnen)\b")]
    private static partial Regex FormalAddress();

    [GeneratedRegex(@"\b(?:Du|Dein|Deine|Deinen|Deinem|Deines|Deiner|Dir|Dich)\b")]
    private static partial Regex CapitalisedInformal();

    [GeneratedRegex(@"\b(?:du|dein|deine|deinen|deinem|deines|deiner|dir|dich|Du|Dein|Deine)\b")]
    private static partial Regex InformalAddress();

    /// <summary>
    /// Text before a word that starts a sentence: nothing, or a sentence end, colon, quote, bracket or the start of a plural form; in
    /// Markdown also a link text, a tag, a table cell, emphasis, a heading, a list item, a paragraph and an arrow ("Schnellstart → Deinen …").
    /// </summary>
    [GeneratedRegex(@"(?:^|[.!?:;]\s+|[„“""'(«–—{\[→>|*#]\s*|\n\s*\n\s*|\n\s*(?:[-+]|\d+\.)\s+)$")]
    private static partial Regex SentenceStart();

    /// <summary>What is not German prose in a text: fenced code blocks, code spans, URLs and HTML comments.</summary>
    [GeneratedRegex(@"```[\s\S]*?```|`[^`\n]*`|https?://[^\s)\]>""']+|<!--[\s\S]*?-->")]
    private static partial Regex NotGermanProse();

    /// <summary>
    /// The German style rules (docs/LOCALIZATION.md, "Translation rules"): the user is addressed with the informal, lowercase du
    /// (du, dein, dir, dich; capitalised only at the start of a sentence, as in the Duden), capitalised Sie/Ihr/Ihnen are not allowed
    /// (mid-sentence they are the formal address; a sentence that starts with "Sie" meaning "they" names its subject instead), and
    /// Swiss spelling never writes "ß". Lowercase "sie"/"ihr" (they, her, its) are fine. Code, URLs and a word quoted as a word
    /// („Sie“) are not checked.
    /// </summary>
    private static void GermanStyle(string source, string value, List<string> findings)
    {
        var text = NotGermanProse().Replace(value.ReplaceLineEndings("\n"), m => m.Value.StartsWith("```", StringComparison.Ordinal) ? "\n\n" : "0");
        string Excerpt(int index) => text[Math.Max(0, index - 60)..Math.Min(text.Length, index + 60)].ReplaceLineEndings(" ");
        if (text.IndexOf('ß', StringComparison.Ordinal) is var eszett and >= 0) findings.Add($"{source}: ß in '…{Excerpt(eszett)}…'");
        foreach (Match formal in FormalAddress().Matches(text))
        {
            var end = formal.Index + formal.Length;
            if (formal.Index > 0 && text[formal.Index - 1] == '„' && end < text.Length && text[end] == '“') continue;
            findings.Add($"{source}: formal '{formal.Value}' in '…{Excerpt(formal.Index)}…'");
        }
        foreach (Match informal in CapitalisedInformal().Matches(text))
            if (!SentenceStart().IsMatch(text[..informal.Index])) findings.Add($"{source}: capitalised '{informal.Value}' in '…{Excerpt(informal.Index)}…'");
    }

    /// <summary>The translated texts of a Docusaurus translation file: every "message" value with its key.</summary>
    private static IEnumerable<(string Key, string Message)> DocusaurusMessages(JsonNode? node, string key)
    {
        switch (node)
        {
            case JsonObject entry:
                foreach (var (name, child) in entry)
                {
                    if (name == "message" && child is JsonValue message) yield return (key, (string?)message ?? "");
                    else if (name != "description") foreach (var nested in DocusaurusMessages(child, name)) yield return nested;
                }
                break;
            case JsonArray items:
                foreach (var item in items) foreach (var nested in DocusaurusMessages(item, key)) yield return nested;
                break;
        }
    }

    public async ValueTask DisposeAsync()
    {
        CultureInfo.CurrentUICulture = previousUi;
        CultureInfo.CurrentCulture = previous;
        await context.DisposeAsync();
    }
}
