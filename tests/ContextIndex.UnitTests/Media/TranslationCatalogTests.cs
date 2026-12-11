// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Cli;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Translations;
using static ContextIndex.UnitTests.Media.MediaFixture;

namespace ContextIndex.UnitTests.Media;

/// <summary>
/// The translation catalog: source-change staleness per language (raised, kept, cleared by re-translation, by the English text returning
/// and by confirmation), the lossless text and SQLite round trip, the context of every key (components, data-ui-id, features,
/// screenshots, docs, placeholders, plurals, glossary terms), the glossary check, the keyed documentation quotes and their annotation,
/// the validation and the in-place resx edit of an import.
/// </summary>
public sealed class TranslationCatalogTests
{
    private static readonly DateTime Day1 = new(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Day2 = new(2026, 11, 27, 12, 0, 0, DateTimeKind.Utc);

    private const string ApiDocs = Web + "Resources/ApiDocs";

    /// <summary>The fixture plus a second resource set (ApiDocs) that only English and German have.</summary>
    private static MemoryFiles Repo() => Repository()
        .With(ApiDocs + ".resx", ApiResx("List the projects", "A project with {0} files"))
        .With(ApiDocs + ".de.resx", ApiResx("Projekte auflisten", "Ein Projekt mit {0} Dateien"));

    private static string ApiResx(string list, string files) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <root>
          <data name="ListProjects" xml:space="preserve"><value>{list}</value></data>
          <data name="ProjectFiles" xml:space="preserve"><value>{files}</value><comment>Shown in the API reference.</comment></data>
        </root>
        """;

    private static ResourceStrings Strings(IRepoFiles files) => new(files, Config(), LanguageCatalog.Discover(files, Config()));

    private static MemoryFiles SetValue(MemoryFiles files, string language, string key, string value)
    {
        var path = Resx + (language == "en" ? "" : "." + language) + ".resx";
        return files.With(path, ResxEdit.SetValue(files.Get(path)!, key, value));
    }

    private static List<TranslationEntry> Seeded(IRepoFiles files)
    {
        var entries = new List<TranslationEntry>();
        TranslationTracker.Update(entries, Strings(files), Day1, "c1");
        return entries;
    }

    [Fact]
    public void Seeding_records_every_key_as_current_in_the_languages_of_its_resource_set()
    {
        var files = Repo();
        var entries = new List<TranslationEntry>();
        var report = TranslationTracker.Update(entries, Strings(files), Day1, "c1");
        Assert.Equal(8, report.NewKeys.Count);
        Assert.Empty(report.BecameStale);
        var save = entries.Single(e => e.Key == "Save");
        Assert.Equal("Save", save.English);
        Assert.Equal(["ar", "de"], save.Hashes.Keys);
        Assert.Equal("current", save.StatusOf("de"));
        // Keys of further sets are Set:Key; Arabic has no ApiDocs file, so it is not a language of that set.
        var api = entries.Single(e => e.Key == "ApiDocs:ProjectFiles");
        Assert.Equal(["de"], api.Hashes.Keys);
        Assert.Equal("Shown in the API reference.", api.Note);
        Assert.Equal(["de"], Strings(files).LanguagesOf("ApiDocs:ListProjects"));
    }

    [Fact]
    public void A_changed_English_text_makes_the_unchanged_translations_stale_and_not_those_translated_with_it()
    {
        var before = Repo();
        var entries = Seeded(before);
        // English changes; German is re-translated in the same change, Arabic is not.
        var after = SetValue(SetValue(before, "en", "Save", "Save changes"), "de", "Save", "Änderungen speichern");
        var report = TranslationTracker.Update(entries, Strings(after), Day2, "c2");
        Assert.Equal(["Save"], report.EnglishChanged);
        Assert.Equal([("Save", "ar")], report.BecameStale.Select(c => (c.Key, c.Language)));
        Assert.Equal([("Save", "de")], report.UpdatedWithEnglish.Select(c => (c.Key, c.Language)));
        var save = entries.Single(e => e.Key == "Save");
        Assert.Equal("Save changes", save.English);
        Assert.Equal("stale", save.StatusOf("ar"));
        Assert.Equal("current", save.StatusOf("de"));
        Assert.Equal(new StaleMark("Save", "2026-11-27", "c2"), save.Stale["ar"]);
        // Nothing else changed.
        Assert.All(entries.Where(e => e.Key != "Save"), e => Assert.Empty(e.Stale));
    }

    [Fact]
    public void A_stale_translation_stays_stale_with_its_first_English_text_until_it_is_re_translated()
    {
        var files = Repo();
        var entries = Seeded(files);
        files = SetValue(files, "en", "Save", "Save changes");
        TranslationTracker.Update(entries, Strings(files), Day1, null);
        // A second English change: the translation was still made for "Save".
        files = SetValue(files, "en", "Save", "Save all changes");
        var report = TranslationTracker.Update(entries, Strings(files), Day2, null);
        Assert.Empty(report.BecameStale);
        Assert.Equal("Save", entries.Single(e => e.Key == "Save").Stale["ar"].EnglishWas);
        Assert.Equal("2026-11-26", entries.Single(e => e.Key == "Save").Stale["ar"].Since);
        // Unrelated runs keep it.
        TranslationTracker.Update(entries, Strings(files), Day2, null);
        Assert.Equal("stale", entries.Single(e => e.Key == "Save").StatusOf("ar"));
        // Re-translated: cleared.
        files = SetValue(files, "ar", "Save", "حفظ كل التغييرات");
        report = TranslationTracker.Update(entries, Strings(files), Day2, null);
        Assert.Equal([("Save", "ar", "re-translated")], report.Cleared.Select(c => (c.Key, c.Language, c.What)));
        Assert.Equal("current", entries.Single(e => e.Key == "Save").StatusOf("ar"));
    }

    [Fact]
    public void A_stale_mark_clears_when_the_English_text_returns_to_the_translated_one()
    {
        var files = Repo();
        var entries = Seeded(files);
        TranslationTracker.Update(entries, Strings(SetValue(files, "en", "Save", "Store")), Day1, null);
        Assert.Equal(2, entries.Single(e => e.Key == "Save").Stale.Count);
        var report = TranslationTracker.Update(entries, Strings(files), Day2, null);
        Assert.Equal(2, report.Cleared.Count(c => c.What == "English text restored"));
        Assert.Empty(entries.Single(e => e.Key == "Save").Stale);
    }

    [Fact]
    public void A_translation_edited_without_an_English_change_stays_current_and_keys_follow_the_resource_files()
    {
        var files = Repo();
        var entries = Seeded(files);
        files = SetValue(files, "de", "Save", "Sichern");
        files = files.With(Resx + ".resx", files.Get(Resx + ".resx")!.Replace("""<data name="Save" xml:space="preserve"><value>Save</value></data>""", "", StringComparison.Ordinal));
        files = SetValue(files, "en", "NewKey", "New text");
        var report = TranslationTracker.Update(entries, Strings(files), Day2, null);
        Assert.Equal(["Save"], report.RemovedKeys);
        Assert.Equal(["NewKey"], report.NewKeys);
        Assert.Empty(report.BecameStale);
        // A new key without translations: missing in every language (not tracked as stale).
        Assert.Equal("missing", entries.Single(e => e.Key == "NewKey").StatusOf("de"));
        Assert.DoesNotContain(entries, e => e.Key == "Save");
    }

    [Fact]
    public void Confirm_clears_the_stale_marks_of_a_key_or_a_prefix_in_the_given_languages()
    {
        var files = Repo();
        var entries = Seeded(files);
        files = SetValue(SetValue(files, "en", "Save", "Store"), "en", "SettingsTitle", "Preferences");
        TranslationTracker.Update(entries, Strings(files), Day2, null);
        Assert.Equal(4, entries.Sum(e => e.Stale.Count));
        Assert.Equal([("Save", "de")], TranslationTracker.Confirm(entries, "Save", ["de"]).Select(c => (c.Key, c.Language)));
        Assert.Single(TranslationTracker.Confirm(entries, "Sa*", null));
        Assert.Equal(2, TranslationTracker.Confirm(entries, "Settings*", null).Count);
        Assert.All(entries, e => Assert.Empty(e.Stale));
        // A confirmed translation stays current at the next update.
        Assert.Empty(TranslationTracker.Update(entries, Strings(files), Day2, null).BecameStale);
    }

    private static CatalogSet Catalog(MemoryFiles files)
    {
        var registry = Registry(files);
        Generate(registry, files);
        var set = new CatalogSet
        {
            Features = CatalogText.ReadLines("""
                {"id":"overview","kind":"page","title":"Overview","route":"/","sources":["src/ContextIndex.Web/Components/Pages/Home.razor"],"resx":["Overview"]}
                {"id":"overview.stats","parent":"overview","kind":"section","title":"Statistics","route":"/","sources":["src/ContextIndex.Web/Components/Shared/StatsCard.razor"]}
                {"id":"overview.stats.save","parent":"overview.stats","kind":"action","title":"Save","route":"/","sources":["src/ContextIndex.Web/Components/Shared/StatsCard.razor"]}
                """, "features.jsonl").Select(CatalogText.ToFeature).ToList(),
            Screenshots = registry,
            Glossary =
            [
                new GlossaryTerm { Id = "project", English = ["project", "projects"], Note = "A ContextIndex project.", Translations = new(StringComparer.Ordinal) { ["de"] = ["Projekt"] } },
                new GlossaryTerm { Id = "statistics", English = ["statistics"], Translations = new(StringComparer.Ordinal) { ["de"] = ["Statistik"], ["ar"] = ["إحصاء"] } },
            ],
        };
        TranslationTracker.Update(set.Translations, Strings(files), Day1, "c1");
        return set;
    }

    private static MemoryFiles WithUiIds(MemoryFiles files) => Edit(files, Components + "Shared/StatsCard.razor",
        """<Button>@L["Save"]</Button>""", """<div data-ui-id="overview.stats.save"><Button>@L["Save"]</Button></div><Button data-ui-id="overview.stats.other" />""");

    [Fact]
    public void The_context_lists_components_ui_ids_features_screenshots_docs_placeholders_plurals_and_terms()
    {
        var files = WithUiIds(Repo()).With("docs-site/docs/guide/overview.mdx", """<span class="ci-ui" data-key="StatsTitle">Statistics</span>""");
        files = SetValue(files, "en", "ProjectCount", "{0, plural, one {# project} other {# projects}} in {1}");
        var set = Catalog(files);
        var registry = Registry(files);
        var model = Model(files, registry);
        var shots = new ShotSet(model, registry);
        var strings = Strings(files);
        var quotes = DocsQuotes.Scan(files, Config().Translations, strings.Languages);
        var contexts = TranslationContextBuilder.Build(strings, model, shots.Deps.ToDictionary(p => p.Key, p => (IReadOnlySet<string>)p.Value.Keys),
            set.Features, quotes, new Glossary(set.Glossary), 8).ToDictionary(c => c.Key);

        var save = contexts["Save"];
        Assert.Equal(["Settings", "StatsCard"], save.Components);
        // The innermost element with a data-ui-id around L["Save"] (not the sibling's id); its catalog feature.
        Assert.Equal(["overview.stats.save"], save.UiIds);
        Assert.Equal(["overview.stats.save"], save.Features);
        Assert.Contains("overview/stats", save.Screenshots);
        Assert.Contains("settings/page", save.Screenshots);
        Assert.Equal(save.Screenshots.Count, save.ScreenshotsTotal);

        var overview = contexts["Overview"];
        Assert.Equal(["Home"], overview.Components);
        Assert.Empty(overview.UiIds);
        Assert.Equal(["overview"], overview.Features); // listed in the feature's resx
        // Without a ui id or resx entry: the most specific features that list a component of the key (not their parents).
        Assert.Equal(["overview.stats.save"], contexts["StatsTitle"].Features);
        Assert.Equal(["guide/overview"], contexts["StatsTitle"].Docs);
        Assert.Equal(["statistics"], contexts["StatsTitle"].Terms);

        var count = contexts["ProjectCount"];
        Assert.Equal(["{0}", "{1}"], count.Placeholders);
        Assert.Equal(["{0}"], count.Plural);
        Assert.Equal(["project"], count.Terms);
        Assert.Empty(count.Components);
        Assert.Equal(["{0}"], contexts["ApiDocs:ProjectFiles"].Placeholders);
    }

    [Fact]
    public void The_markup_scanner_gives_each_literal_the_innermost_ui_id_around_it()
    {
        var literals = MarkupScanner.Literals("""
            <section data-ui-id="page.a">
              <input data-ui-id="page.a.field" placeholder="@L["Hint"]">
              <span>@L["Outer"]</span>
              <Card data-ui-id="page.a.card" Title="@L["CardTitle"]">
                <p>@L[$"Status{state}"]</p>
                <Icon data-ui-id="page.a.card.icon" />
                <b>@L["Inner"]</b>
              </Card>
              <i>@L["After"]</i>
            </section>
            @code { private string x = "Code"; }
            """);
        var map = literals.ToDictionary(l => l.Literal, l => l.UiId);
        Assert.Equal("page.a.field", map["Hint"]);
        Assert.Equal("page.a", map["Outer"]);
        Assert.Equal("page.a.card", map["CardTitle"]);
        Assert.Equal("page.a.card", map["Status"]);
        Assert.True(literals.Single(l => l.Literal == "Status").IsPrefix);
        Assert.Equal("page.a.card", map["Inner"]);
        Assert.Equal("page.a", map["After"]);
        Assert.Null(map["Code"]);
    }

    [Fact]
    public void The_text_and_the_database_round_trip_without_loss_and_the_views_answer_questions()
    {
        var files = WithUiIds(Repo());
        var set = Catalog(files);
        TranslationTracker.Update(set.Translations, Strings(SetValue(files, "en", "Save", "Store")), Day2, "c2");
        set.Translations.Single(e => e.Key == "Overview").Note = "The dashboard's title | short.";
        set.Translations.Single(e => e.Key == "Overview").Extra["reviewed_by"] = "owner";
        set.TranslationContexts = [new TranslationContext { Key = "Save", Components = ["StatsCard"], UiIds = ["overview.stats.save"], Features = ["overview.stats.save"],
            Screenshots = ["overview/stats"], ScreenshotsTotal = 3, Placeholders = ["{0}"], Terms = ["project"] }];
        var texts = set.Texts();
        Assert.StartsWith("{\"key\": \"ActivityTitle\", \"en\": \"Activity\", \"hashes\": {\"ar\":", texts[CatalogSet.TranslationsFile], StringComparison.Ordinal);
        Assert.Contains("\"stale\": {\"ar\":{\"en_was\":\"Save\",\"since\":\"2026-11-27\",\"commit\":\"c2\"}", texts[CatalogSet.TranslationsFile], StringComparison.Ordinal);
        Assert.Contains("\"screenshots_total\": 3", texts[CatalogSet.TranslationContextFile], StringComparison.Ordinal);
        Assert.StartsWith("{\"id\": \"project\", \"en\": [\"project\",\"projects\"]", texts[CatalogSet.GlossaryFile], StringComparison.Ordinal);

        // Text -> objects -> text gives the same bytes.
        var reread = new CatalogSet
        {
            Translations = CatalogText.ReadLines(texts[CatalogSet.TranslationsFile], "t").Select(TranslationText.ToEntry).ToList(),
            TranslationContexts = CatalogText.ReadLines(texts[CatalogSet.TranslationContextFile], "c").Select(TranslationText.ToContext).ToList(),
            Glossary = CatalogText.ReadLines(texts[CatalogSet.GlossaryFile], "g").Select(TranslationText.ToTerm).ToList(),
        };
        foreach (var file in new[] { CatalogSet.TranslationsFile, CatalogSet.TranslationContextFile, CatalogSet.GlossaryFile })
            Assert.Equal(texts[file], reread.Texts()[file]);

        using var connection = CatalogStore.Open(null);
        CatalogStore.Build(connection, set);
        Assert.Equal(texts, CatalogStore.Export(connection).Texts());
        var (_, stale) = CatalogStore.Select(connection, "SELECT key, language, english_was, english FROM stale_translations ORDER BY language");
        Assert.Equal([["Save", "ar", "Save", "Store"], ["Save", "de", "Save", "Store"]], stale.Select(r => r.Select(v => v!.ToString()!).ToArray()));
        var (_, status) = CatalogStore.Select(connection, "SELECT language, current, stale FROM translation_status ORDER BY language");
        Assert.Equal([["ar", "5", "1"], ["de", "7", "1"]], status.Select(r => r.Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)!).ToArray()));
        var (_, usage) = CatalogStore.Select(connection, "SELECT key FROM translation_usage WHERE kind = 'ui-id' AND value = 'overview.stats.save'");
        Assert.Equal("Save", Assert.Single(usage)[0]);
        var (_, forms) = CatalogStore.Select(connection, "SELECT form FROM glossary_forms WHERE term_id = 'statistics' AND language = 'ar'");
        Assert.Equal("إحصاء", Assert.Single(forms)[0]);
        Assert.DoesNotContain(CatalogValidator.Validate(set, files), f => f.Severity == "error");
    }

    [Fact]
    public void The_markdown_lists_languages_stale_translations_glossary_and_notes()
    {
        var files = Repo();
        var set = Catalog(files);
        TranslationTracker.Update(set.Translations, Strings(SetValue(files, "en", "Save", "Store | keep")), Day2, "c2");
        set.Translations.Single(e => e.Key == "Overview").Note = "The dashboard's title.";
        var markdown = TranslationCatalog.Markdown(set);
        Assert.Contains("8 keys (SharedResource 6, ApiDocs 2); 2 stale and 0 pending translations; 2 keys with a translator note; 2 glossary terms.", markdown, StringComparison.Ordinal);
        Assert.Contains("| `ar` | 5 | 1 | 0 |", markdown, StringComparison.Ordinal);
        Assert.Contains("| `de` | 7 | 1 | 0 |", markdown, StringComparison.Ordinal);
        Assert.Contains("| `Save` | ar, de | Save | Store \\| keep | 2026-11-27 (c2) |", markdown, StringComparison.Ordinal);
        Assert.Contains("| `statistics` | statistics | إحصاء | Statistik |  |", markdown, StringComparison.Ordinal);
        Assert.Contains("| `Overview` | Overview | The dashboard's title. |", markdown, StringComparison.Ordinal);
        Assert.Equal(markdown, TranslationCatalog.Markdown(set));
    }

    [Fact]
    public void Validation_finds_broken_entries_and_a_state_behind_the_resource_files()
    {
        var files = Repo();
        var set = Catalog(files);
        set.Translations.Add(new TranslationEntry { Key = "Save", English = "Save" });
        set.Translations.Single(e => e.Key == "Overview").Stale["fr"] = new StaleMark("Old", "2026-11-26", null);
        set.Translations.Single(e => e.Key == "StatsTitle").Stale["de"] = new StaleMark("Statistics", "2026-11-26", null);
        set.Glossary.Add(new GlossaryTerm { Id = "Vector Space", Exceptions = ["NoSuchKey"] });
        set.TranslationContexts = [new TranslationContext { Key = "Gone", Features = ["nope"], Screenshots = ["no/shot"], Terms = ["nope"] }];
        var errors = TranslationCatalog.Validate(set).Select(f => f.Message).ToList();
        Assert.Contains("translation Save: duplicate key", errors);
        Assert.Contains("translation Overview: stale in fr, which has no recorded translation", errors);
        Assert.Contains("translation StatsTitle: stale in de although the English text did not change", errors);
        Assert.Contains("glossary term Vector Space: id is not lower case with dashes (vector-space)", errors);
        Assert.Contains("glossary term Vector Space: no English form", errors);
        Assert.Contains("glossary term Vector Space: exception NoSuchKey is not a key", errors);
        Assert.Contains("translation context Gone: not a key of translations.jsonl (run media sync)", errors);
        Assert.Contains("translation context Gone: unknown feature nope (run media sync)", errors);
        Assert.Contains("translation context Gone: unknown screenshot no/shot (run media sync)", errors);
        Assert.Contains("translation context Gone: unknown glossary term nope (run media sync)", errors);

        // The state against the resource files: a changed English text or translation without media sync is a warning.
        var clean = Catalog(files);
        Assert.Empty(TranslationCatalog.Check(clean, Strings(files), []));
        var warning = Assert.Single(TranslationCatalog.Check(clean, Strings(SetValue(SetValue(files, "en", "Save", "Store"), "ar", "Overview", "x")), []));
        Assert.Equal("warning", warning.Severity);
        Assert.StartsWith("translations.jsonl is behind the resource files for 2 key(s) (Overview, Save): run media sync", warning.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_glossary_finds_terms_as_whole_words_and_translations_without_an_approved_form()
    {
        var glossary = new Glossary([
            new GlossaryTerm { Id = "plugin", English = ["plugin", "plugins"], Translations = new(StringComparer.Ordinal) { ["de"] = ["Plugin"], ["ar"] = ["مكوّن"] }, Exceptions = ["Allowed"] },
            new GlossaryTerm { Id = "vector-space", English = ["vector space", "vector spaces"] },
        ]);
        Assert.Equal(["plugin"], glossary.TermsOf("Install Plugins now"));
        Assert.Equal(["plugin", "vector-space"], glossary.TermsOf("The plugin builds vector spaces."));
        // Paths and identifiers are not the term; neither is a longer word.
        Assert.Empty(glossary.TermsOf("GET /api/v1/admin/plugins or vector-space-builder"));
        Assert.Empty(glossary.TermsOf("Pluginless mode"));

        var files = new MemoryFiles(new Dictionary<string, string>
        {
            [Web + "UiLanguages.cs"] = """new("en", "English", "us.svg", false), new("de", "Deutsch", "ch.svg", false), new("ar", "العربية", "sy.svg", true),""",
            [Resx + ".resx"] = Resx2(("A", "Install the plugin"), ("B", "Remove plugins"), ("Allowed", "A plugin")),
            [Resx + ".de.resx"] = Resx2(("A", "Das Plugin installieren"), ("B", "Erweiterungen entfernen"), ("Allowed", "Eine Erweiterung")),
            [Resx + ".ar.resx"] = Resx2(("A", "تثبيت المكوّن الإضافي"), ("B", "إزالة الإضافات"), ("Allowed", "إضافة")),
        });
        var findings = glossary.Check(Strings(files));
        Assert.Equal([("B", "ar"), ("B", "de")], findings.Select(f => (f.Key, f.Language)).Order());
        Assert.Equal(["Plugin"], findings.Single(f => f.Language == "de").Approved);
    }

    private static string Resx2(params (string Key, string Value)[] entries) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<root>\n"
        + string.Concat(entries.Select(e => $"  <data name=\"{e.Key}\" xml:space=\"preserve\"><value>{e.Value}</value></data>\n")) + "</root>\n";

    [Fact]
    public void Docs_quotes_are_parsed_with_their_key_language_page_and_line()
    {
        const string page = """
            ---
            title: Overview
            ---
            Open <span class="ci-ui" data-key="Overview">Overview</span> and read
            <span class="ci-msg">A long message that
            wraps a line</span>, then <span class="other">no quote</span> and
            <span class="ci-ui" data-quote="partial" data-key="Save">Sa</span>.
            """;
        var quotes = DocsQuotes.Parse(page, "de", "guide/overview", "docs-site/i18n/de/x/guide/overview.mdx").ToList();
        Assert.Equal(3, quotes.Count);
        Assert.Equal(("ci-ui", "Overview", "Overview", 4, false), (quotes[0].Class, quotes[0].Key, quotes[0].Text, quotes[0].Line, quotes[0].Partial));
        Assert.Equal(("ci-msg", (string?)null, "A long message that wraps a line", 5), (quotes[1].Class, quotes[1].Key, quotes[1].Text, quotes[1].Line));
        Assert.True(quotes[2].Partial);
        Assert.Equal("de", quotes[0].Language);
    }

    [Theory]
    [InlineData("Save", "Save", false, true)]
    [InlineData("Save now", "Save", false, false)]
    [InlineData("Indexed 12 of 40 files", "Indexed {0} of {1:N0} files", false, true)]
    [InlineData("Indexed of files", "Indexed {0} of {1} files", false, false)]
    [InlineData("1 project", "{0, plural, one {# project} other {# projects}}", false, true)]
    [InlineData("12 projects in main", "{0, plural, one {# project} other {# projects}} in {1}", false, true)]
    [InlineData("12 project", "{0, plural, one {# project} other {# projects}}", false, true)]
    [InlineData("12 repos", "{0, plural, one {# project} other {# projects}}", false, false)]
    [InlineData("C# files", "C# files", false, true)]
    [InlineData("C files", "C# files", false, false)]
    [InlineData("Test connection", "Test connection and save", true, true)]
    [InlineData("Save <strong>now</strong>", "Save &lt;b&gt;", false, false)]
    [InlineData("A &amp; B", "A & B", false, true)]
    public void A_quote_matches_its_resource_text_with_placeholders_plural_forms_and_parts(string quote, string value, bool partial, bool matches) =>
        Assert.Equal(matches, DocsQuotes.Matches(DocsQuotes.Normalize(quote), value, partial));

    [Fact]
    public void A_keyed_quote_that_drifted_from_its_resource_text_is_an_error_and_an_unknown_key_too()
    {
        var files = Repo()
            .With("docs-site/docs/guide/a.mdx", """<span class="ci-ui" data-key="Save">Save</span> <span class="ci-ui" data-key="Nope">X</span>""")
            .With("docs-site/i18n/de/docusaurus-plugin-content-docs/current/guide/a.mdx",
                """<span class="ci-ui" data-key="Save">Sichern</span> <span class="ci-ui">Speichern</span>""");
        var strings = Strings(files);
        var quotes = DocsQuotes.Scan(files, Config().Translations, strings.Languages);
        Assert.Equal(4, quotes.Count);
        var findings = DocsQuotes.Check(quotes, strings);
        Assert.Equal([("en", "Nope", "unknown resource key"), ("de", "Save", "differs from the resource text")],
            findings.Select(f => (f.Quote.Language, f.Quote.Key!, f.Problem)));
        Assert.Equal("Speichern", findings[1].Expected);
        // The English page quotes Save by key; the German one does not (its keyed quote is there, so nothing is reported for it).
        Assert.DoesNotContain(DocsQuotes.NotQuotedInTranslation(quotes, "en"), u => u.Key == "Save");
        Assert.Equal([("de", "guide/a", "Nope")], DocsQuotes.NotQuotedInTranslation(quotes, "en"));
        var set = Catalog(files);
        Assert.Equal(2, TranslationCatalog.Check(set, strings, quotes).Count(f => f.Severity == "error"));
    }

    [Fact]
    public void Annotate_keys_quotes_whose_text_is_exactly_one_resource_text_and_keeps_line_ends()
    {
        var files = Repo()
            .With(Resx + ".resx", Resx2(("Save", "Save"), ("SaveButton", "Save"), ("Open", "Open"), ("OpenFile", "Open file"), ("Count", "{0} files")))
            .With(Resx + ".de.resx", Resx2(("Save", "Speichern"), ("SaveButton", "Speichern"), ("Open", "Öffnen"), ("OpenFile", "Öffnen"), ("Count", "{0} Dateien")))
            .With("docs-site/docs/a.md", "<span class=\"ci-ui\">Save</span>, <span class=\"ci-ui\">Open file</span>,\r\n<span class=\"ci-ui\">3 files</span> <span class=\"ci-ui\" data-key=\"Open\">Open</span>\r\n")
            .With("docs-site/i18n/de/docusaurus-plugin-content-docs/current/a.md", "﻿<span class=\"ci-ui\">Speichern</span> <span class=\"ci-ui\">Öffnen</span>\n");
        var strings = Strings(files);
        var quotes = DocsQuotes.Scan(files, Config().Translations, strings.Languages);
        var result = DocsQuotes.Annotate(files, quotes, strings).ToDictionary(a => a.File);
        // English: Save and SaveButton have the same English text (the first set's first key wins); "Open file" is unique; texts with
        // placeholders are not annotated; a keyed quote stays as it is. CRLF stays CRLF.
        Assert.Equal("<span class=\"ci-ui\" data-key=\"Save\">Save</span>, <span class=\"ci-ui\" data-key=\"OpenFile\">Open file</span>,\r\n"
                     + "<span class=\"ci-ui\">3 files</span> <span class=\"ci-ui\" data-key=\"Open\">Open</span>\r\n", result["docs-site/docs/a.md"].Text);
        Assert.False(result["docs-site/docs/a.md"].ByteOrderMark);
        // German: "Öffnen" is the text of Open and OpenFile, whose English texts differ: the key the English page quotes wins (both are
        // quoted there, so the first by name).
        var german = result["docs-site/i18n/de/docusaurus-plugin-content-docs/current/a.md"];
        Assert.Equal("<span class=\"ci-ui\" data-key=\"Save\">Speichern</span> <span class=\"ci-ui\" data-key=\"Open\">Öffnen</span>\n", german.Text);
        Assert.True(german.ByteOrderMark);
        Assert.Equal(2, german.Added);

        // Without an English page that decides, an ambiguous translation stays unkeyed.
        var alone = files.With("docs-site/docs/a.md", "nothing quoted\n");
        var again = DocsQuotes.Annotate(alone, DocsQuotes.Scan(alone, Config().Translations, strings.Languages), strings).Single();
        Assert.Equal("<span class=\"ci-ui\" data-key=\"Save\">Speichern</span> <span class=\"ci-ui\">Öffnen</span>\n", again.Text);
    }

    [Fact]
    public void An_unkeyed_quote_of_a_translated_page_is_checked_against_the_key_of_the_English_quote_it_stands_for()
    {
        var files = Repo()
            .With(Resx + ".resx", Resx2(("Save", "Save"), ("Open", "Open"), ("Range", "Custom"), ("Value", "Custom"), ("Hint", "By exact identifiers."), ("Done", "Done")))
            .With(Resx + ".de.resx", Resx2(("Save", "Speichern"), ("Open", "Öffnen"), ("Range", "Eigener Zeitraum"), ("Value", "Eigener Wert"), ("Hint", "Nach exakten Bezeichnern."), ("Done", "Fertig")))
            .With(Resx + ".ar.resx", Resx2(("Save", "حفظ"), ("Open", "فتح"), ("Range", "نطاق مخصص"), ("Value", "قيمة مخصصة"), ("Hint", "بالمعرّفات المطابقة."), ("Done", "تم")))
            .With("docs-site/docs/guide/a.mdx",
                """<span class="ci-ui" data-key="Save">Save</span> <span class="ci-ui" data-key="Value">Custom</span> <span class="ci-ui" data-key="Open">Open</span> <span class="ci-ui" data-key="Hint">By exact identifiers.</span> <span class="ci-ui" data-key="Done">Done</span>""")
            // German: Save is right without a key, "Custom" means the time range (the other key with the same English text), Open drifted,
            // the hint is right, "Projekte auflisten" is another text of the product.
            .With("docs-site/i18n/de/docusaurus-plugin-content-docs/current/guide/a.mdx",
                """<span class="ci-ui">Speichern</span> <span class="ci-ui">Eigener Zeitraum</span> <span class="ci-ui">Aufmachen</span> <span class="ci-ui" data-key="Hint">Nach exakten Bezeichnern.</span> <span class="ci-ui">Projekte auflisten</span>""")
            // Arabic: the hint is quoted without its preposition (a part of the text).
            .With("docs-site/i18n/ar/docusaurus-plugin-content-docs/current/guide/a.mdx",
                """<span class="ci-ui">حفظ</span> <span class="ci-ui">نطاق مخصص</span> <span class="ci-ui">فتح</span> <span class="ci-ui">المعرّفات المطابقة.</span> <span class="ci-ui">تم</span>""")
            // A page with fewer quotes than the English one: nothing pairs by position.
            .With("docs-site/docs/guide/c.mdx", """<span class="ci-ui" data-key="Save">Save</span> <span class="ci-ui" data-key="Open">Open</span>""")
            .With("docs-site/i18n/ar/docusaurus-plugin-content-docs/current/guide/c.mdx", """<span class="ci-ui">X</span>""");
        var strings = Strings(files);
        var quotes = DocsQuotes.Scan(files, Config().Translations, strings.Languages);
        // Every translated language is scanned, not only English.
        Assert.Equal(["ar", "de", "en"], quotes.Select(q => q.Language).Distinct().Order(StringComparer.Ordinal));
        Assert.Empty(DocsQuotes.Check(quotes, strings));
        var alignment = DocsQuotes.Align(quotes, strings);
        var german = alignment.Quotes.Where(a => a.Quote.Language == "de").ToDictionary(a => a.Quote.Index);
        Assert.Equal(("Save", false), (german[0].Key, german[0].Drift));
        Assert.Equal(("Range", false), (german[1].Key, german[1].Drift));
        Assert.Equal(("Open", true, "Öffnen"), (german[2].Key, german[2].Drift, german[2].Expected));
        Assert.True(german[2].Fixable);
        Assert.False(german.ContainsKey(3));
        Assert.Equal(("Done", true), (german[4].Key, german[4].Drift));
        Assert.True(german[4].QuotesOtherText);
        Assert.False(german[4].Fixable);
        // Arabic: the quotes match by text, the hint without its preposition is drift that becomes a partial quote.
        var arabic = alignment.Quotes.Where(a => a.Quote.Language == "ar" && a.Quote.Page == "guide/a").OrderBy(a => a.Quote.Index).ToList();
        Assert.Equal(["Save", "Range", "Open", "Hint", "Done"], arabic.Select(a => a.Key));
        Assert.Equal([false, false, false, true, false], arabic.Select(a => a.Drift));
        Assert.True(arabic[3].Fixable);
        Assert.Equal([("ar", "guide/c", "Save"), ("ar", "guide/c", "Open")], alignment.Unpaired);
        // media validate reports the drifted quotes as errors in every language.
        var set = Catalog(files);
        var errors = TranslationCatalog.Check(set, strings, quotes).Where(f => f.Severity == "error").Select(f => f.Message).ToList();
        Assert.Equal(3, errors.Count);
        Assert.Contains(errors, e => e.Contains("(de) stands for Open", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("(ar) stands for Hint", StringComparison.Ordinal));

        // Annotation keys the matching quotes and, with fix, rewrites the drifted ones (never the one that quotes another text).
        var written = DocsQuotes.AnnotateAligned(files, alignment.Quotes, fix: true).ToDictionary(a => a.File);
        Assert.Equal("""<span class="ci-ui" data-key="Save">Speichern</span> <span class="ci-ui" data-key="Range">Eigener Zeitraum</span> <span class="ci-ui" data-key="Open">Öffnen</span> <span class="ci-ui" data-key="Hint">Nach exakten Bezeichnern.</span> <span class="ci-ui">Projekte auflisten</span>""",
            written["docs-site/i18n/de/docusaurus-plugin-content-docs/current/guide/a.mdx"].Text);
        Assert.Equal("""<span class="ci-ui" data-key="Save">حفظ</span> <span class="ci-ui" data-key="Range">نطاق مخصص</span> <span class="ci-ui" data-key="Open">فتح</span> <span class="ci-ui" data-key="Hint" data-quote="partial">المعرّفات المطابقة.</span> <span class="ci-ui" data-key="Done">تم</span>""",
            written["docs-site/i18n/ar/docusaurus-plugin-content-docs/current/guide/a.mdx"].Text);
        var fixedFiles = written.Values.Aggregate(files, (f, a) => f.With(a.File, a.Text));
        var after = DocsQuotes.Scan(fixedFiles, Config().Translations, strings.Languages);
        Assert.Empty(DocsQuotes.Check(after, strings));
        Assert.Equal(["Done"], DocsQuotes.Align(after, strings).Drifted.Select(a => a.Key));
        // Without fix only the matching quotes get their key.
        var keyedOnly = DocsQuotes.AnnotateAligned(files, alignment.Quotes, fix: false).Single(a => a.File.Contains("/de/", StringComparison.Ordinal));
        Assert.Contains("""<span class="ci-ui">Aufmachen</span>""", keyedOnly.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_real_documentation_quotes_the_product_in_every_language()
    {
        var root = RealRoot();
        var files = new WorkingTreeFiles(root);
        var config = ContextIndex.Media.MediaConfig.LoadFrom(root);
        var strings = new ResourceStrings(files, config, LanguageCatalog.Discover(files, config));
        var quotes = DocsQuotes.Scan(files, config.Translations, strings.Languages);
        // The check reads the pages of all nine languages, and each translated language has its keyed quotes.
        Assert.Equal(["ar", "de", "el", "en", "es", "fr", "it", "pt", "tr"], quotes.Select(q => q.Language).Distinct().Order(StringComparer.Ordinal));
        foreach (var language in strings.Languages)
            Assert.True(quotes.Count(q => q.Language == language && q.Key is not null) > 1000, $"{language}: too few keyed quotes");
        Assert.Empty(DocsQuotes.Check(quotes, strings).Select(f => $"{f.Quote.File}:{f.Quote.Line} {f.Quote.Key}: {f.Problem}"));
        Assert.Empty(DocsQuotes.Align(quotes, strings).Drifted.Select(a => $"{a.Quote.File}:{a.Quote.Line} {a.Key}: \"{a.Quote.Text}\" (expected \"{a.Expected}\")"));
    }

    [Fact]
    public void An_import_changes_one_value_in_place_and_adds_a_missing_entry()
    {
        const string resx = "﻿<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<root>\r\n  <data name=\"A\" xml:space=\"preserve\"><value>Alt</value></data>\r\n"
                            + "  <data name=\"AB\" xml:space=\"preserve\">\r\n    <value>Other</value>\r\n    <comment>keep</comment>\r\n  </data>\r\n</root>\r\n";
        var changed = ResxEdit.SetValue(resx, "AB", "Neu <b> & \"x\"");
        Assert.Equal(resx.Replace("<value>Other</value>", "<value>Neu &lt;b&gt; &amp; \"x\"</value>", StringComparison.Ordinal), changed);
        var added = ResxEdit.SetValue(resx, "C", "Drei");
        Assert.EndsWith("  <data name=\"C\" xml:space=\"preserve\"><value>Drei</value></data>\r\n</root>\r\n", added, StringComparison.Ordinal);
        Assert.Equal(["Alt", "Other", "Drei"], ResourceStrings.Parse(added.TrimStart('﻿')).Select(e => e.Value));
    }

    [Fact]
    public void The_real_repository_has_a_current_translation_catalog()
    {
        var root = RealRoot();
        var files = new WorkingTreeFiles(root);
        var config = ContextIndex.Media.MediaConfig.LoadFrom(root);
        var set = CatalogSet.Load(root, config);
        var strings = new ResourceStrings(files, config, LanguageCatalog.Discover(files, config));
        Assert.True(strings.English.Count > 5000);
        Assert.Equal(["ar", "de", "el", "es", "fr", "it", "pt", "tr"], strings.LanguagesOf(strings.English.Keys.First(k => !k.Contains(':'))).Order(StringComparer.Ordinal));
        Assert.Equal(["el", "it", "tr"], strings.LanguagesOf(strings.English.Keys.First(k => k.StartsWith("ScalarUi:", StringComparison.Ordinal))).Order(StringComparer.Ordinal));
        Assert.Empty(TranslationCatalog.Validate(set));
        // The keys are recorded (media sync keeps them so; a change since then is a warning of media validate); the files are canonical.
        Assert.True(set.Translations.Count(e => strings.English.ContainsKey(e.Key)) > 5000);
        foreach (var file in new[] { CatalogSet.TranslationsFile, CatalogSet.TranslationContextFile, CatalogSet.GlossaryFile })
            Assert.Equal(File.ReadAllText(Path.Combine(root, config.Catalog.Directory, file)).Replace("\r\n", "\n", StringComparison.Ordinal), set.Texts()[file]);
    }

    private static string RealRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ContextIndex.sln"))) return dir.FullName;
        throw new InvalidOperationException("repository root not found");
    }

    [Fact]
    public void The_command_line_records_confirms_and_exports_in_a_repository()
    {
        var root = Path.Combine(Path.GetTempPath(), "ci-translations-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            foreach (var path in Repo().List("src/", "tools/"))
            {
                var target = Path.Combine(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, Repo().Get(path)!);
            }
            File.WriteAllText(Path.Combine(root, "ContextIndex.sln"), "");
            Registry(Repo()).Save(Path.Combine(root, Config().Screenshots.Registry));
            var output = new List<string>();
            int Run(params string[] a) => new MediaCli(a, root, output.Add).Run();
            Assert.Equal(0, Run("translations", "check"));
            var catalog = Path.Combine(root, "tools", "media", "catalog");
            Assert.True(File.Exists(Path.Combine(catalog, CatalogSet.TranslationsFile)));
            Assert.True(File.Exists(Path.Combine(catalog, TranslationCatalog.MarkdownFile)));
            Assert.True(File.Exists(Path.Combine(catalog, "media-catalog.sqlite")));

            var resx = Path.Combine(root, Resx + ".resx");
            File.WriteAllText(resx, File.ReadAllText(resx).Replace("<value>Save</value>", "<value>Save all</value>", StringComparison.Ordinal));
            Assert.Equal(0, Run("translations", "check"));
            Assert.Contains(output, l => l.Contains("English changed Save: stale in de,ar", StringComparison.Ordinal));
            output.Clear();
            Assert.Equal(0, Run("translations", "stale", "--lang", "ar"));
            Assert.Contains("  English was: Save", output);
            Assert.Contains("  ar: حفظ", output);

            var export = Path.Combine(root, "export.jsonl");
            Assert.Equal(0, Run("translations", "export", "--stale", "--lang", "de", "--out", export));
            var line = Assert.Single(File.ReadAllLines(export));
            Assert.Contains("\"en\":\"Save all\"", line, StringComparison.Ordinal);
            Assert.Contains("\"en_was\":\"Save\"", line, StringComparison.Ordinal);
            File.WriteAllText(export, line.Replace("\"de\":\"Speichern\"", "\"de\":\"Alles speichern\"", StringComparison.Ordinal));
            Assert.Equal(0, Run("translations", "import", export));
            Assert.Contains("<value>Alles speichern</value>", File.ReadAllText(Path.Combine(root, Resx + ".de.resx")), StringComparison.Ordinal);

            Assert.Equal(0, Run("translations", "confirm", "Save", "--lang", "ar"));
            Assert.Equal(0, Run("translations", "note", "Save", "Button of the statistics card."));
            var set = CatalogSet.Load(root, ContextIndex.Media.MediaConfig.LoadFrom(root));
            var save = set.Translations.Single(e => e.Key == "Save");
            Assert.Empty(save.Stale);
            Assert.Equal("Button of the statistics card.", save.Note);
            output.Clear();
            Assert.Equal(0, Run("catalog", "validate"));
            Assert.Contains(output, l => l.StartsWith("catalog validate: 0 error(s)", StringComparison.Ordinal));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    [Fact]
    public void Documentation_pages_only_english_has_are_pending_per_language()
    {
        var files = Repo()
            .With("docs-site/docs/intro.md", "# Intro")
            .With("docs-site/docs/guide/new-feature.mdx", "# New feature")
            .With("docs-site/i18n/de/docusaurus-plugin-content-docs/current/intro.md", "# Einführung")
            .With("docs-site/i18n/de/docusaurus-plugin-content-docs/current/guide/new-feature.md", "# Neue Funktion")
            .With("docs-site/i18n/ar/docusaurus-plugin-content-docs/current/intro.mdx", "# مقدمة");
        var pending = PendingWork.PendingDocsPages(files, Config().Translations, ["en", "de", "ar"]);
        Assert.Equal(["ar", "de"], pending.Keys);
        Assert.Empty(pending["de"]);
        Assert.Equal(["guide/new-feature"], pending["ar"]);
        Assert.True(PendingWork.IsStrict("1"));
        Assert.True(PendingWork.IsStrict("true"));
        Assert.False(PendingWork.IsStrict("0"));
        Assert.False(PendingWork.IsStrict(null));
    }

    /// <summary>
    /// A key only English has (a ticket writes English only) is pending: <c>media sync</c> lists it as a pending translation and succeeds,
    /// <c>media translations status</c> counts it, <c>media translations export --pending</c> lists it for the pre-public translation pass,
    /// and only the gate (<c>translations status --strict</c>, or CONTEXTINDEX_STRICT_TRANSLATIONS=1) fails on it.
    /// </summary>
    [Fact]
    public void A_key_only_english_has_is_a_pending_translation_until_the_pre_public_gate()
    {
        var root = Path.Combine(Path.GetTempPath(), "ci-pending-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            foreach (var path in Repo().List("src/", "tools/"))
            {
                var target = Path.Combine(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, Repo().Get(path)!);
            }
            File.WriteAllText(Path.Combine(root, "ContextIndex.sln"), "");
            Registry(Repo()).Save(Path.Combine(root, Config().Screenshots.Registry));
            var output = new List<string>();
            int Run(params string[] a) => new MediaCli(a, root, output.Add).Run();
            Assert.Equal(0, Run("translations", "check"));

            // A new English string without its German translation (Arabic has it).
            var de = Path.Combine(root, Resx + ".de.resx");
            File.WriteAllText(de, File.ReadAllText(de).Replace("<data name=\"Save\" xml:space=\"preserve\"><value>Speichern</value></data>", "", StringComparison.Ordinal));
            Assert.Equal(0, Run("translations", "check"));
            output.Clear();
            Assert.Equal(PendingWork.Strict ? 1 : 0, Run("translations", "status"));
            Assert.Contains("language  current  stale  pending  docs pages pending", output);
            Assert.Contains(output, l => l.StartsWith("de ", StringComparison.Ordinal) && l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[3] == "1");
            Assert.Contains(output, l => l.StartsWith("pre-public translation pass: 1 pending and 0 stale translation(s)", StringComparison.Ordinal));
            Assert.Equal(1, Run("translations", "status", "--strict"));

            var export = Path.Combine(root, "pending.jsonl");
            Assert.Equal(0, Run("translations", "export", "--pending", "--out", export));
            var line = Assert.Single(File.ReadAllLines(export));
            Assert.Contains("\"key\":\"Save\"", line, StringComparison.Ordinal);
            Assert.Contains("\"status\":{\"de\":\"missing\"}", line, StringComparison.Ordinal);
            Assert.DoesNotContain("\"ar\"", line, StringComparison.Ordinal);
            var markdown = File.ReadAllText(Path.Combine(root, "tools", "media", "catalog", TranslationCatalog.MarkdownFile));
            Assert.Contains("| `de` | ", markdown, StringComparison.Ordinal);
            Assert.Contains("| Language | Current | Stale | Pending |", markdown, StringComparison.Ordinal);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
