// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Cli;
using ContextIndex.Media.Documentation;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Translations;
using static ContextIndex.UnitTests.Media.MediaFixture;

namespace ContextIndex.UnitTests.Media;

/// <summary>
/// The documentation coverage of the feature catalog: the feature → page mapping (quotes by key, shared keys, embedded screenshots,
/// configuration keys, front matter and the mapping file, roll-up to sections), the pages whose features changed since their last edit,
/// the stored form and the <c>media docs coverage</c> command.
/// </summary>
public sealed class DocsCoverageTests
{
    private const string Docs = "docs-site/docs/";

    private const string Options = """
        namespace ContextIndex.Web.Options;
        public sealed class ContextIndexOptions
        {
            public const string SectionName = "ContextIndex";
            public int Limit { get; set; } = 5;
            public List<SponsorOptions> Sponsors { get; set; } = [];
        }
        public sealed class SponsorOptions { public string Name { get; set; } = ""; }
        """;

    private const string Inventory = """
        {"id":"overview","kind":"page","title":"Overview","route":"/","sources":["src/ContextIndex.Web/Components/Pages/Home.razor"],"resx":["Overview"]}
        {"id":"overview.stats","parent":"overview","kind":"section","title":"Statistics","sources":["src/ContextIndex.Web/Components/Shared/StatsCard.razor"],"resx":["StatsTitle"]}
        {"id":"overview.stats.save","parent":"overview.stats","kind":"action","title":"Save","resx":["Save"]}
        {"id":"settings","kind":"page","title":"Settings","route":"/settings","resx":["SettingsTitle"]}
        {"id":"settings.save","parent":"settings","kind":"action","title":"Save","resx":["Save"]}
        {"id":"other","kind":"page","title":"Other","resx":["OtherTitle"]}
        {"id":"other.a","parent":"other","kind":"action","title":"A","resx":["Save"]}
        {"id":"other.b","parent":"other","kind":"action","title":"B","resx":["Save"]}
        {"id":"other.c","parent":"other","kind":"action","title":"C","resx":["Save"]}
        {"id":"config","kind":"section","title":"Configuration"}
        {"id":"config.limit","parent":"config","kind":"setting","title":"ContextIndex:Limit","settings":["ContextIndex:Limit"]}
        {"id":"config.sponsors","parent":"config","kind":"setting","title":"ContextIndex:Sponsors","settings":["ContextIndex:Sponsors"]}
        {"id":"overview.activity","parent":"overview","kind":"section","title":"Activity","resx":["ActivityTitle"]}
        {"id":"overview.pager","parent":"overview","kind":"action","title":"Pagination"}
        {"id":"overview.badge","parent":"overview","kind":"element","title":"Badge"}
        """;

    private const string Guide = """
        ---
        title: Guide
        features: [overview.pager]
        ---

        <span class="ci-ui" data-key="StatsTitle">Statistics</span> with <span class="ci-ui" data-key="Save">Save</span>.
        """;

    private const string Reference = """
        # Reference

        `ContextIndex__Limit` and `ContextIndex:Sponsors:n:Name`.

        <Screenshot
          name="overview/activity"
          alt="Activity" />
        """;

    private static MemoryFiles Files() => Repository()
        .With("src/ContextIndex.Web/Options/Options.cs", Options)
        .With(Docs + "guide.mdx", Guide)
        .With(Docs + "reference.md", Reference)
        .With("docs-site/i18n/de/docusaurus-plugin-content-docs/current/guide.mdx", "# Anleitung")
        .With("tools/media/catalog/docs-map.jsonl", """{"page": "reference", "features": ["other.*"], "note": "by hand"}""");

    private static CatalogSet Set() => new()
    {
        Features = CatalogText.ReadLines(Inventory, "features.jsonl").Select(CatalogText.ToFeature).ToList(),
        Links = [new AssetFeature("screenshot:overview/activity", "overview.activity", "shows", "auto", "data-ui-id")],
    };

    private static DocsMappingResult Build(CatalogSet set, IRepoFiles files) =>
        DocsMapping.Build(set, files, Config(), DocsQuotes.Scan(files, Config().Translations, ["en", "de"]), "en");

    private static IReadOnlyList<string> Rules(DocsMappingResult result, string feature, string page) =>
        result.Rows.SingleOrDefault(r => r.Feature == feature && r.Page == page)?.Rules ?? [];

    [Fact]
    public void Pages_are_mapped_from_quotes_screenshots_configuration_keys_front_matter_and_the_mapping_file()
    {
        var result = Build(Set(), Files());
        Assert.Empty(result.Problems);
        Assert.Equal(["guide", "reference"], result.Pages);
        Assert.Equal(["quote StatsTitle"], Rules(result, "overview.stats", "guide"));
        // "Save" names five features: it counts only for the product page the documentation page documents anyway.
        Assert.Equal(["quote Save"], Rules(result, "overview.stats.save", "guide"));
        Assert.Empty(Rules(result, "settings.save", "guide"));
        Assert.Empty(Rules(result, "other.a", "guide"));
        Assert.Equal(["screenshot overview/activity"], Rules(result, "overview.activity", "reference"));
        Assert.Equal(["setting ContextIndex:Limit"], Rules(result, "config.limit", "reference"));
        // A key of a list entry names the list.
        Assert.Equal(["setting ContextIndex:Sponsors"], Rules(result, "config.sponsors", "reference"));
        Assert.Equal(["front matter"], Rules(result, "overview.pager", "guide"));
        Assert.Equal(["mapping file"], Rules(result, "other.a", "reference"));
        // What is documented inside a section or page documents it.
        Assert.Contains("child config.limit", Rules(result, "config", "reference"));
        Assert.Contains("child overview.stats", Rules(result, "overview", "guide"));

        var set = Set();
        set.FeatureDocs = result.Rows;
        var evidence = DocsReport.Evidence(set);
        Assert.Equal(DocsEvidence.Text, evidence["config.limit"]);
        Assert.Equal(DocsEvidence.Screenshot, evidence["overview.activity"]);
        Assert.Equal(DocsEvidence.Child, evidence["config"]);
        // Elements and behaviours need no page of their own.
        Assert.Equal(["settings", "settings.save"], DocsReport.Undocumented(set).Select(f => f.Id));
    }

    [Fact]
    public void Unknown_pages_and_features_named_by_hand_are_problems()
    {
        var files = Files()
            .With(Docs + "guide.mdx", "---\nfeatures:\n  - no.such\n---\n# Guide")
            .With("tools/media/catalog/docs-map.jsonl", """{"page": "gone", "features": ["overview"]}""");
        var problems = Build(Set(), files).Problems;
        Assert.Contains(problems, p => p.Contains("unknown feature \"no.such\"", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("unknown documentation page \"gone\"", StringComparison.Ordinal));
    }

    private sealed class History(IRepoFiles old, string? commit, params string[] changed) : IPageHistory
    {
        public string? LastCommit(string file) => commit;
        public IRepoFiles At(string c) => old;
        public IReadOnlyCollection<string> ChangedSince(string c) => changed;
    }

    [Fact]
    public void Pages_whose_features_changed_since_their_last_edit_are_stale()
    {
        var before = Files();
        var stats = Components + "Shared/StatsCard.razor";
        var options = "src/ContextIndex.Web/Options/Options.cs";
        var after = Edit(Edit(Edit(before, Resx + ".resx", "<value>Statistics</value>", "<value>Numbers</value>"), stats, "<Button>", "<Button Wide>"),
            options, "Limit { get; set; } = 5", "Limit { get; set; } = 9");
        var set = Set();
        var rows = Build(set, before).Rows;
        var english = LanguageCatalog.Discover(after, Config())[0];

        var stale = DocsStaleness.Find(set, rows, after, Config(), english, new History(before, "c1", stats, Resx + ".resx", options));
        var guide = stale["guide"].Single(s => s.Feature == "overview.stats");
        Assert.Equal(["sources", "strings"], guide.Parts);
        Assert.True(guide.Visible);
        Assert.Equal(["settings"], stale["reference"].Single(s => s.Feature == "config.limit").Parts);
        // A screenshot is no description: its change is the screenshot's matter.
        Assert.DoesNotContain(stale["reference"], s => s.Feature == "overview.activity");

        // A translation alone does not make the English page stale; a page with uncommitted changes counts as edited.
        var translated = Edit(before, Resx + ".de.resx", "<value>Statistik</value>", "<value>Zahlen</value>");
        Assert.Empty(DocsStaleness.Find(set, rows, translated, Config(), english, new History(before, "c1", Resx + ".de.resx")));
        Assert.Empty(DocsStaleness.Find(set, rows, after, Config(), english, new History(before, null, stats)));
    }

    [Fact]
    public void The_mapping_is_stored_without_loss_and_listed_in_the_catalog()
    {
        var set = Set();
        set.FeatureDocs = Build(set, Files()).Rows;
        set.DocsPages =
        [
            new DocsPageState { Page = "guide", MissingLanguages = ["ar"], Stale = ["overview.stats: strings"], SourcesChanged = ["overview"] },
            new DocsPageState { Page = "reference" },
        ];
        set.Links = []; // links to screenshots need their assets, which this set has none of
        using var connection = CatalogStore.Open(null);
        CatalogStore.Build(connection, set);
        var back = CatalogStore.Export(connection);
        Assert.Equal(set.Texts()[CatalogSet.FeatureDocsFile], back.Texts()[CatalogSet.FeatureDocsFile]);
        Assert.Equal(set.Texts()[CatalogSet.DocsPagesFile], back.Texts()[CatalogSet.DocsPagesFile]);
        var (_, rows) = CatalogStore.Select(connection, "SELECT pages, text_pages, screenshot_pages FROM docs_coverage WHERE id = 'config.limit'");
        Assert.Equal([1L, 1L, 0L], rows[0].Cast<long>());
        var markdown = CatalogSync.Markdown(set);
        Assert.Contains("## Documentation", markdown, StringComparison.Ordinal);
        Assert.Contains("### Features without a documentation page (2)", markdown, StringComparison.Ordinal);
        Assert.Contains("- `guide` (1): overview.stats: strings", markdown, StringComparison.Ordinal);
        Assert.Contains("- `guide`: ar", markdown, StringComparison.Ordinal);
    }

    [Fact]
    public void The_command_reports_gaps_and_fails_only_with_a_flag()
    {
        var root = Path.Combine(Path.GetTempPath(), "ci-docs-coverage-" + Guid.NewGuid().ToString("N"));
        try
        {
            var files = Files();
            foreach (var path in files.List("src/", "tools/", "docs-site/"))
            {
                var target = Path.Combine(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, files.Get(path)!);
            }
            File.WriteAllText(Path.Combine(root, "ContextIndex.sln"), "");
            Registry(files).Save(Path.Combine(root, Config().Screenshots.Registry));
            new CatalogSet { Features = Set().Features }.Save(root, Config());
            void Git(params string[] a) => ContextIndex.Media.Infrastructure.Git.Run(root, ["-c", "user.name=t", "-c", "user.email=t@example.org", "-c", "core.autocrlf=false", "-c", "core.hooksPath=none", .. a]);
            Git("init", "-q");
            Git("add", "-A");
            Git("commit", "-q", "-m", "first");
            var output = new List<string>();
            int Run(params string[] a) => new MediaCli(a, root, output.Add).Run();

            Assert.Equal(0, Run("docs", "coverage"));
            Assert.Contains(output, l => l.StartsWith("features without a documentation page: ", StringComparison.Ordinal));
            Assert.Contains(output, l => l == "  guide: ar");
            Assert.Contains(output, l => l.StartsWith("  reference: ", StringComparison.Ordinal) && l.Contains("de", StringComparison.Ordinal));
            Assert.Equal(1, Run("docs", "coverage", "--fail-on-missing"));
            Assert.Equal(0, Run("docs", "coverage", "--fail-on-stale"));

            // The English text changes after the page's last commit.
            var resx = Path.Combine(root, Resx + ".resx");
            File.WriteAllText(resx, File.ReadAllText(resx).Replace("<value>Statistics</value>", "<value>Numbers</value>", StringComparison.Ordinal));
            output.Clear();
            var report = Path.Combine(root, "coverage.md");
            Assert.Equal(1, Run("docs", "coverage", "--fail-on-stale", "--out", report));
            Assert.Contains(output, l => l.StartsWith("  guide (1): overview.stats: strings", StringComparison.Ordinal));
            Assert.Contains("## Documentation", File.ReadAllText(report), StringComparison.Ordinal);
            // Read only: the catalog is written by media sync.
            Assert.False(File.ReadAllText(Path.Combine(root, "tools", "media", "catalog", CatalogSet.FeatureDocsFile)).Length > 0);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try
            {
                foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
                Directory.Delete(root, recursive: true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
