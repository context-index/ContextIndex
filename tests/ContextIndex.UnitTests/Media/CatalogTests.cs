// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json.Nodes;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Videos;
using static ContextIndex.UnitTests.Media.MediaFixture;

namespace ContextIndex.UnitTests.Media;

/// <summary>The feature catalog: lossless text and SQLite round trip, validation, automatic links, change propagation and flags.</summary>
public sealed class CatalogTests
{
    private const string OptionsFile = "src/ContextIndex.Web/Options/UiOptions.cs";

    private const string Options = """
        namespace ContextIndex.Web.Options;

        public sealed class ContextIndexOptions
        {
            public const string SectionName = "ContextIndex";
            public UiOptions Ui { get; set; } = new();
        }

        public sealed class UiOptions
        {
            /// <summary>Compact tables.</summary>
            public bool Compact { get; set; }
        }
        """;

    private readonly MemoryFiles repo = Repository().With(OptionsFile, Options);

    private const string Inventory = """
        {"id":"overview","kind":"page","title":"Overview","route":"/","sources":["src/ContextIndex.Web/Components/Pages/Home.razor"],"resx":["Overview"],"owner_note":"kept"}
        {"id":"overview.stats","parent":"overview","kind":"section","title":"Statistics","route":"/","sources":["src/ContextIndex.Web/Components/Shared/StatsCard.razor"],"resx":["StatsTitle"],"related":["overview.activity"],"tutorial_notes":"Point at the numbers."}
        {"id":"overview.activity","parent":"overview","kind":"section","title":"Activity","route":"/","sources":["src/ContextIndex.Web/Components/Shared/ActivityList.razor"],"resx":["ActivityTitle"]}
        {"id":"settings","kind":"page","title":"Settings","route":"/settings","sources":["src/ContextIndex.Web/Components/Pages/Settings.razor"],"settings":["ContextIndex:Ui:Compact"],"api":["PUT /api/v1/settings"],"cli":["contextindex settings set"],"permission":"Administrator"}
        """;

    private CatalogSet Set()
    {
        var registry = Registry(repo);
        Generate(registry, repo);
        var set = new CatalogSet
        {
            Features = CatalogText.ReadLines(Inventory, "features.jsonl").Select(CatalogText.ToFeature).ToList(),
            Tutorials = [new Tutorial { Id = "dashboard", Title = "The dashboard", Status = "recorded", Features = ["overview.stats"] }],
            Screenshots = registry,
            Videos = new VideoRegistry
            {
                Projects = [new VideoProject { Id = "remotion", Renderer = "remotion", Path = "tools/media/remotion/", Entry = "src/index.ts" }],
                Compositions = [new VideoComposition { Id = "clip", Project = "remotion", CompositionId = "Clip", Source = "tools/media/remotion/src/compositions/a/index.tsx",
                    Languages = ["en"], Width = 1920, Height = 1080, Fps = 30, Scenes = [new VideoScene { Id = "s", Screenshots = [new SceneScreenshot { Id = "overview/stats" }] }] }],
            },
        };
        var shots = new ShotSet(Model(repo, registry), registry);
        CatalogPropagation.LinkAutomatically(set, id => shots.Deps[id].Keys);
        return set;
    }

    private (ResxIndex, IReadOnlyList<string>, SettingsIndex) Context(IRepoFiles files)
    {
        var languages = LanguageCatalog.Discover(files, Config());
        return (new ResxIndex(files, Config(), languages), languages.Select(l => l.Code).ToList(), new SettingsIndex(files));
    }

    [Fact]
    public void The_text_and_the_database_round_trip_without_loss()
    {
        var set = Set();
        var texts = set.Texts();
        Assert.Contains("\"owner_note\": \"kept\"", texts[CatalogSet.FeaturesFile], StringComparison.Ordinal);
        Assert.StartsWith("{\"id\": \"overview\", \"kind\": \"page\"", texts[CatalogSet.FeaturesFile], StringComparison.Ordinal);
        using var connection = CatalogStore.Open(null);
        CatalogStore.Build(connection, set);
        var back = CatalogStore.Export(connection);
        Assert.Equal(texts, back.Texts());
        Assert.Equal(set.Screenshots.ToJson(), back.Screenshots.ToJson());
        Assert.Equal(set.Videos.ToJson(), back.Videos.ToJson());
        // Reading the canonical text again gives the same text.
        var reread = CatalogText.Join(CatalogText.ReadLines(texts[CatalogSet.FeaturesFile], "f").Select(CatalogText.ToFeature).Select(CatalogText.Line));
        Assert.Equal(texts[CatalogSet.FeaturesFile], reread);
        Assert.Empty(CatalogValidator.Validate(set, repo));
    }

    [Fact]
    public void Queries_are_read_only_sql_over_the_schema()
    {
        var set = Set();
        using var connection = CatalogStore.Open(null);
        CatalogStore.Build(connection, set);
        var (columns, rows) = CatalogStore.Select(connection, "SELECT id, screenshots, videos, tutorials FROM feature_coverage ORDER BY id");
        Assert.Equal(["id", "screenshots", "videos", "tutorials"], columns);
        var stats = rows.Single(r => (string)r[0]! == "overview.stats");
        Assert.Equal(1L, stats[3]);
        Assert.True((long)stats[1]! >= 1);
        Assert.Throws<ArgumentException>(() => CatalogStore.Select(connection, "DELETE FROM features"));
    }

    [Fact]
    public void Automatic_links_follow_routes_and_the_features_strings()
    {
        var set = Set();
        Assert.Contains(set.Links, l => l.Asset == "screenshot:overview/page" && l.Feature == "overview" && l.Rule == "route /");
        Assert.Contains(set.Links, l => l.Asset == "screenshot:overview/stats" && l.Feature == "overview.stats" && l.Rule == "string StatsTitle");
        Assert.DoesNotContain(set.Links, l => l.Asset == "screenshot:overview/stats" && l.Feature == "overview.activity");
        Assert.Contains(set.Links, l => l.Asset == "video:clip" && l.Feature == "overview.stats" && l.Rule == "via screenshot:overview/stats");
        Assert.Contains(set.AllLinks(), l => l.Asset == "tutorial:dashboard" && l.Feature == "overview.stats" && l.Relation == "explains");
    }

    [Fact]
    public void A_route_with_parameters_is_the_page_of_every_address_it_matches_except_a_literal_one()
    {
        var set = new CatalogSet
        {
            Features =
            [
                new Feature { Id = "projects.id", Kind = "page", Title = "Project", Route = "/projects/{id}" },
                new Feature { Id = "projects.id.statistics", Kind = "page", Title = "Statistics", Route = "/projects/{id}/statistics" },
                new Feature { Id = "projects.new", Kind = "page", Title = "New project", Route = "/projects/new" },
            ],
            Screenshots = new ScreenshotRegistry
            {
                Shots =
                [
                    new ShotEntry { Id = "projects/detail", Kind = "page", Route = "/projects/fastapi" },
                    new ShotEntry { Id = "projects/statistics", Kind = "page", Route = "/projects/eshop/statistics?tab=quality" },
                    new ShotEntry { Id = "projects/wizard", Kind = "page", Route = "/projects/new" },
                ],
            },
        };
        CatalogPropagation.LinkAutomatically(set);
        Assert.Contains(set.Links, l => l.Asset == "screenshot:projects/detail" && l.Feature == "projects.id" && l.Rule == "route /projects/{id}");
        Assert.Contains(set.Links, l => l.Asset == "screenshot:projects/statistics" && l.Feature == "projects.id.statistics");
        Assert.DoesNotContain(set.Links, l => l.Asset == "screenshot:projects/statistics" && l.Feature == "projects.id");
        Assert.Contains(set.Links, l => l.Asset == "screenshot:projects/wizard" && l.Feature == "projects.new");
        Assert.DoesNotContain(set.Links, l => l.Asset == "screenshot:projects/wizard" && l.Feature == "projects.id");
    }

    [Fact]
    public void Validation_reports_bad_ids_kinds_references_and_cycles()
    {
        var set = Set();
        set.Features.Add(new Feature { Id = "Bad Id", Kind = "widget", Title = "x" });
        set.Features.Add(new Feature { Id = "a", Parent = "b", Kind = "section", Title = "a" });
        set.Features.Add(new Feature { Id = "b", Parent = "a", Kind = "section", Title = "b", Related = ["missing"], Sources = ["src/nowhere.razor"] });
        set.Tutorials.Add(new Tutorial { Id = "t", Title = "t", Composition = "no-such-video", Features = ["missing-too"] });
        var findings = CatalogValidator.Validate(set, repo).Select(f => f.ToString()).ToList();
        Assert.Contains(findings, f => f.Contains("Bad Id: id is not dotted lower case", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Contains("kind 'widget'", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Contains("their parents form a cycle", StringComparison.Ordinal) || f.Contains("its parents form a cycle", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Contains("unknown related feature missing", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.StartsWith("warning: feature b: source src/nowhere.razor does not exist", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Contains("unknown video composition no-such-video", StringComparison.Ordinal));
        Assert.Contains(findings, f => f.Contains("-> missing-too: unknown feature", StringComparison.Ordinal));
    }

    [Fact]
    public void A_changed_feature_flags_its_assets_those_of_its_parents_and_related_features_until_confirmed()
    {
        var set = Set();
        set.Tutorials.Add(new Tutorial { Id = "later", Title = "Not made yet", Status = "planned", Features = ["overview.activity"] });
        var (resx, languages, settings) = Context(repo);
        var first = CatalogPropagation.Check(set, repo, resx, languages, settings, "c1", new DateTime(2026, 11, 25));
        Assert.Equal(4, first.New.Count);
        Assert.Empty(first.Raised);

        // The activity list changes: its own assets, the page it is shown in, and the statistics (related to it) are flagged.
        var changed = Edit(repo, Components + "Shared/ActivityList.razor", "ci-activity", "ci-activity ci-activity-x");
        var (resx2, _, settings2) = Context(changed);
        var report = CatalogPropagation.Check(set, changed, resx2, languages, settings2, "c2", new DateTime(2026, 11, 26));
        Assert.Equal("overview.activity", Assert.Single(report.Changed).Feature);
        Assert.Equal(["sources"], report.Changed[0].Parts);
        var flagged = set.Flags.Select(f => f.Asset).Distinct().ToHashSet();
        Assert.Contains("screenshot:overview/activity", flagged);
        Assert.Contains("screenshot:overview/page", flagged);
        Assert.Contains("tutorial:dashboard", flagged);
        Assert.DoesNotContain("screenshot:settings/page", flagged);
        var tutorialFlag = set.Flags.Single(f => f.Asset == "tutorial:dashboard");
        Assert.StartsWith("overview.activity changed (sources: src/ContextIndex.Web/Components/Shared/ActivityList.razor) -> related to overview.stats -> explained by tutorial:dashboard", tutorialFlag.Chain);

        // The flags persist: a later check without changes keeps them, the feature stays changed.
        var again = CatalogPropagation.Check(set, changed, resx2, languages, settings2, "c3", new DateTime(2026, 11, 27));
        Assert.Empty(again.Changed);
        Assert.Contains(set.Flags, f => f.Asset == "tutorial:dashboard");
        Assert.Equal("changed", set.States.Single(s => s.Feature == "overview.activity").Status);

        // Confirmed after re-recording: the tutorial's flags are cleared, the others stay.
        Assert.DoesNotContain(set.Flags, f => f.Asset == "tutorial:later");
        Assert.Equal(1, CatalogPropagation.Confirm(set, "tutorial:dashboard", null));
        Assert.DoesNotContain(set.Flags, f => f.Asset == "tutorial:dashboard");
        Assert.Contains(set.Flags, f => f.Asset == "screenshot:overview/activity");
        using var connection = CatalogStore.Open(null);
        CatalogStore.Build(connection, set);
        var (_, rows) = CatalogStore.Select(connection, "SELECT status FROM assets WHERE id = 'screenshot:overview/activity'");
        Assert.Equal("needs-regeneration", rows.Single()[0]);
    }

    [Fact]
    public void Strings_and_settings_changes_reach_the_features_that_use_them()
    {
        var set = Set();
        var (resx, languages, settings) = Context(repo);
        CatalogPropagation.Check(set, repo, resx, languages, settings, "c1", DateTime.UtcNow);
        var arabic = Edit(repo, Resx + ".ar.resx", "إحصاءات", "الإحصاءات")
            .With(OptionsFile, Options.Replace("public bool Compact { get; set; }", "public bool Compact { get; set; } = true;", StringComparison.Ordinal));
        var (resx2, _, settings2) = Context(arabic);
        var report = CatalogPropagation.Check(set, arabic, resx2, languages, settings2, "c2", DateTime.UtcNow);
        Assert.Equal(["overview.stats", "settings"], report.Changed.Select(c => c.Feature).Order(StringComparer.Ordinal));
        Assert.Equal(["strings"], report.Changed.Single(c => c.Feature == "overview.stats").Parts);
        Assert.Equal(["settings"], report.Changed.Single(c => c.Feature == "settings").Parts);
    }

    [Fact]
    public void A_new_property_with_a_common_name_elsewhere_changes_no_setting()
    {
        // The change of a licensing branch: an Enabled switch and an unrelated Compact property in other classes, a reader of them, a
        // new section next to Ui, and a comment that names the used key. None of it defines or reads ContextIndex:Ui:Compact.
        var set = Set();
        var (resx, languages, settings) = Context(repo);
        CatalogPropagation.Check(set, repo, resx, languages, settings, "c1", DateTime.UtcNow);
        var licensing = repo
            .With(OptionsFile, Options
                .Replace("public UiOptions Ui { get; set; } = new();", "public UiOptions Ui { get; set; } = new();\n    public LicensingOptions Licensing { get; set; } = new();", StringComparison.Ordinal)
                .Replace("/// <summary>Compact tables.</summary>", "/// <summary>Compact tables (ContextIndex:Ui:Compact), also for licences.</summary>", StringComparison.Ordinal))
            .With("src/ContextIndex.Web/Licensing/LicensingOptions.cs", """
                namespace ContextIndex.Web.Licensing;

                public sealed class LicensingOptions
                {
                    public bool Enabled { get; set; } = true;
                    public bool Compact { get; set; } = true;
                    public string? Email { get; set; }
                }

                public sealed class LicenseCheck(LicensingOptions options)
                {
                    public bool Active => options.Enabled && options.Compact;
                }
                """);
        var (resx2, _, settings2) = Context(licensing);
        var report = CatalogPropagation.Check(set, licensing, resx2, languages, settings2, "c2", DateTime.UtcNow);
        Assert.Empty(report.Changed);
        Assert.Empty(report.Raised);
        Assert.Equal(settings.HashOf("ContextIndex:Ui:Compact"), settings2.HashOf("ContextIndex:Ui:Compact"));
    }

    [Fact]
    public void A_changed_default_or_configured_value_of_a_used_setting_flags_its_assets()
    {
        var set = Set();
        var (resx, languages, settings) = Context(repo);
        CatalogPropagation.Check(set, repo, resx, languages, settings, "c1", DateTime.UtcNow);
        var changed = repo.With(OptionsFile, Options.Replace("public bool Compact { get; set; }", "[Obsolete] public bool? Compact { get; set; } = false;", StringComparison.Ordinal));
        var (resx2, _, settings2) = Context(changed);
        var report = CatalogPropagation.Check(set, changed, resx2, languages, settings2, "c2", DateTime.UtcNow);
        Assert.Equal("settings", Assert.Single(report.Changed).Feature);
        Assert.Equal(["settings"], report.Changed[0].Parts);
        Assert.NotEmpty(report.Raised);
        Assert.All(report.Raised, f => Assert.StartsWith("settings changed (settings)", f.Chain, StringComparison.Ordinal));

        // The configured value of exactly this path in a JSON file is part of it; the same name under another section is not.
        var other = changed.With("src/ContextIndex.Web/appsettings.json", """{ "ContextIndex": { "Other": { "Compact": true } } }""");
        Assert.Equal(new SettingsIndex(changed).HashOf("ContextIndex:Ui:Compact"), new SettingsIndex(other).HashOf("ContextIndex:Ui:Compact"));
        var configured = changed.With("src/ContextIndex.Web/appsettings.json", """{ "ContextIndex": { "Ui": { "Compact": true } } }""");
        Assert.NotEqual(new SettingsIndex(changed).HashOf("ContextIndex:Ui:Compact"), new SettingsIndex(configured).HashOf("ContextIndex:Ui:Compact"));
    }

    [Fact]
    public void A_settings_fingerprint_of_the_older_rule_is_recorded_again_not_reported()
    {
        var set = Set();
        var (resx, languages, settings) = Context(repo);
        CatalogPropagation.Check(set, repo, resx, languages, settings, "c1", DateTime.UtcNow);
        // The fingerprints as the word-matching rule wrote them: 12 hex characters without the version mark.
        set.States = set.States.Select(s => s with { Fingerprint = string.Join('.', s.Fingerprint.Split('.') is var p ? [p[0], p[1], "0123456789ab", p[3]] : []) }).ToList();
        var report = CatalogPropagation.Check(set, repo, resx, languages, settings, "c2", DateTime.UtcNow);
        Assert.Empty(report.Changed);
        Assert.Empty(report.Raised);
        Assert.All(set.States, s => Assert.StartsWith(SettingsIndex.Version, s.Fingerprint.Split('.')[2], StringComparison.Ordinal));
    }

    [Fact]
    public void The_schema_is_a_superset_of_the_inventory_format()
    {
        var schema = CatalogStore.Schema();
        foreach (var field in new[] { "id", "parent", "kind", "title", "route", "description", "permission", "tutorial_notes", "extra" })
            Assert.Contains(field, schema, StringComparison.Ordinal);
        foreach (var table in new[] { "feature_sources", "feature_resx", "feature_settings", "feature_api", "feature_cli", "feature_related", "asset_features", "asset_flags" })
            Assert.Contains($"CREATE TABLE {table}", schema, StringComparison.Ordinal);
        var feature = CatalogText.ToFeature(JsonNode.Parse("""{"id":"x","kind":"action","title":"X","sources":"single.razor","unknown":{"a":1}}""")!.AsObject());
        Assert.Equal(["single.razor"], feature.Sources);
        Assert.Equal("""{"id": "x", "kind": "action", "title": "X", "sources": ["single.razor"], "unknown": {"a":1}}""", CatalogText.Line(feature));
    }
    [Fact]
    public void Page_ids_come_from_the_route_and_ui_ids_map_selectors_to_components()
    {
        Assert.Equal("admin.ai-models", UiIdConvention.PageId("/admin/ai-models?tab=x"));
        Assert.Equal("home", UiIdConvention.PageId("/"));
        Assert.Equal("projects.id", UiIdConvention.PageId("/projects/{Id}"));
        Assert.Equal("indexing.runs.run-id", UiIdConvention.PageId("/indexing/runs/{runId:long}"));
        Assert.True(UiIdConvention.IsUnder("admin.ai-models.loaded-card.eject", "admin.ai-models"));
        Assert.False(UiIdConvention.IsUnder("admin.ai-models-old", "admin.ai-models"));
        var files = repo.With(Components + "Shared/ActivityList.razor",
            "<section class=\"ci-activity\" data-testid=\"activity\" data-ui-id=\"home.activity\" data-ui-key=\"@Key\">x</section>");
        var model = Model(files);
        var (units, how) = model.Graph.Resolve("[data-ui-id='home.activity']");
        Assert.Equal("ui-id", how);
        Assert.Equal(["ActivityList"], units.Select(u => u.Name));
        var deps = ShotResolver.Resolve(model, "overview/page", model.Captures.Calls["overview/page"]);
        Assert.Contains("home.activity", deps.UiIds);
    }

    [Fact]
    public void The_committed_database_and_markdown_follow_the_text_deterministically()
    {
        var dir = Directory.CreateTempSubdirectory("media-catalog-").FullName;
        try
        {
            var set = Set();
            CatalogSync.Build(Path.Combine(dir, "a.sqlite"), set);
            CatalogSync.Build(Path.Combine(dir, "b.sqlite"), set);
            Assert.Equal(File.ReadAllBytes(Path.Combine(dir, "a.sqlite")), File.ReadAllBytes(Path.Combine(dir, "b.sqlite")));
            Assert.True(CatalogSync.SameContent(Path.Combine(dir, "a.sqlite"), set));
            var back = CatalogSync.Read(Path.Combine(dir, "a.sqlite"))!;
            Assert.Empty(CatalogSync.Differences(set, back));
            set.Tutorials.Add(new Tutorial { Id = "more", Title = "More" });
            Assert.Equal([CatalogSet.TutorialsFile], CatalogSync.Differences(set, back));
            var markdown = CatalogSync.Markdown(set);
            Assert.Contains("- Overview `overview` (page, /): ", markdown, StringComparison.Ordinal);
            Assert.Contains("  - Statistics `overview.stats` (section): ", markdown, StringComparison.Ordinal);
            Assert.Contains("| `dashboard` | The dashboard |", markdown, StringComparison.Ordinal);
            Assert.Equal(markdown, CatalogSync.Markdown(set));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dir, recursive: true);
        }
    }
    [Fact]
    public void Sync_reports_uncatalogued_ui_ids_components_and_missing_translations()
    {
        var set = Set();
        var changed = repo
            .With(Components + "Shared/ActivityList.razor", "<section class=\"ci-activity\" data-ui-id=\"overview.activity\">x</section>")
            .With(Components + "Shared/StatsCard.razor", "<section class=\"ci-stats\" data-ui-id=\"overview.stats.new-chart\">x</section>")
            .With(Components + "Shared/Brand.razor", "<div class=\"ci-brand\">x</div>");
        changed = Edit(changed, Resx + ".de.resx", "<data name=\"Save\" xml:space=\"preserve\"><value>Speichern</value></data>", "");
        var gaps = CatalogCoverage.Find(set, changed, Config(),
            [Components + "Shared/ActivityList.razor", Components + "Shared/StatsCard.razor", Components + "Shared/Brand.razor", Resx + ".de.resx"]);
        Assert.Equal(["overview.stats.new-chart"], gaps.UiIdsWithoutEntry);
        Assert.Equal([Components + "Shared/Brand.razor"], gaps.ComponentsWithoutFeature);
        Assert.Equal([Components + "Shared/Brand.razor"], gaps.ComponentsWithoutUiId);
        Assert.Equal(["Save"], gaps.MissingTranslations["de"]);
        Assert.False(gaps.MissingTranslations.ContainsKey("ar"));
        var errors = CatalogCoverage.UncataloguedUiIds(set, changed, Config()).ToList();
        Assert.Contains(errors, f => f.Severity == "error" && f.Message.Contains("\"overview.stats.new-chart\"", StringComparison.Ordinal));
        Assert.DoesNotContain(errors, f => f.Message.Contains("\"overview.activity\"", StringComparison.Ordinal));
    }
}
