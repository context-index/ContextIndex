// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Catalog.Viewer;
using ContextIndex.Media.Cli;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Screenshots;
using ContextIndex.Media.Translations;
using Microsoft.Data.Sqlite;
using static ContextIndex.UnitTests.Media.MediaFixture;

namespace ContextIndex.UnitTests.Media;

/// <summary>The catalog viewer (media catalog view): its queries on the database, the page, the local server and the command.</summary>
public sealed class CatalogViewerTests
{
    private const string Inventory = """
        {"id":"overview","kind":"page","title":"Overview","route":"/","sources":["src/ContextIndex.Web/Components/Pages/Home.razor"],"resx":["Overview"]}
        {"id":"overview.stats","parent":"overview","kind":"section","title":"Statistics","route":"/","sources":["src/ContextIndex.Web/Components/Shared/StatsCard.razor"],"resx":["StatsTitle"],"related":["overview.activity"],"tutorial_notes":"Point at the numbers."}
        {"id":"overview.activity","parent":"overview","kind":"section","title":"Activity","route":"/","resx":["ActivityTitle"]}
        {"id":"settings.compact","kind":"setting","title":"Compact tables","settings":["ContextIndex:Ui:Compact"]}
        """;

    private readonly MemoryFiles repo = Repository();

    private CatalogSet Set(string? title = null)
    {
        var registry = Registry(repo);
        Generate(registry, repo);
        var features = CatalogText.ReadLines(Inventory, "features.jsonl").Select(CatalogText.ToFeature).ToList();
        if (title is not null) features[0] = features[0] with { Title = title };
        var set = new CatalogSet
        {
            Features = features,
            Tutorials = [new Tutorial { Id = "dashboard", Title = "The dashboard", Status = "recorded", Features = ["overview.stats"] }],
            Screenshots = registry,
            Translations =
            [
                new TranslationEntry { Key = "Save", English = "Save", Hashes = { ["de"] = "11111111", ["ar"] = "22222222" },
                    Stale = { ["de"] = new StaleMark("Store", "2026-11-26", "abc123") }, Note = "Button of the statistics card." },
                new TranslationEntry { Key = "Overview", English = "Overview", Hashes = { ["de"] = "33333333" } },
            ],
            TranslationContexts = [new TranslationContext { Key = "Save", Components = ["StatsCard"], Features = ["overview.stats"], Screenshots = ["overview/page"], ScreenshotsTotal = 1, Terms = ["save"] }],
            Glossary = [new GlossaryTerm { Id = "save", English = ["save"], Translations = new(StringComparer.Ordinal) { ["de"] = ["Sichern"] } }],
        };
        var shots = new ShotSet(Model(repo, registry), registry);
        CatalogPropagation.LinkAutomatically(set, id => shots.Deps[id].Keys);
        set.Flags.Add(new AssetFlag(CatalogSet.ScreenshotAsset(registry.Shots[0].Id), "overview.stats", "overview.stats changed (sources: StatsCard.razor) -> shown by screenshot", "2026-11-26", "abc123"));
        return set;
    }

    private CatalogViewData Load(CatalogSet set, bool strings = true)
    {
        using var connection = CatalogStore.Open(null);
        CatalogStore.Build(connection, set);
        return CatalogViewData.Load(connection, new CatalogViewExtras
        {
            UiIds = new Dictionary<string, List<string>>(StringComparer.Ordinal) { ["overview"] = ["src/ContextIndex.Web/Components/Pages/Home.razor"] },
            Strings = strings ? new ResourceStrings(repo, Config(), LanguageCatalog.Discover(repo, Config())) : null,
            Commit = "0123456789abcdef",
            ImageBase = CatalogViewServer.ImagePrefix,
        });
    }

    [Fact]
    public void The_data_summarizes_features_coverage_assets_flags_and_translations_from_the_database()
    {
        var set = Set();
        var data = Load(set);
        var s = data.Summary;

        Assert.Equal(4, s["features"]!.GetValue<int>());
        Assert.Equal(1, s["kinds"]!["page"]!["total"]!.GetValue<int>());
        Assert.Equal(2, s["kinds"]!["section"]!["total"]!.GetValue<int>());
        // Only the tutorial "dashboard" explains a feature (overview.stats).
        Assert.Equal(1, s["kinds"]!["section"]!["tutorials"]!.GetValue<int>());
        Assert.Equal(3, s["coverage"]!["withoutTutorial"]!.GetValue<int>());
        // Pages, sections, elements, dialogs and actions are expected to carry a data-ui-id; settings are not.
        Assert.Equal(3, s["coverage"]!["markupFeatures"]!.GetValue<int>());
        Assert.Equal(1, s["coverage"]!["withUiId"]!.GetValue<int>());
        Assert.Equal(2, s["coverage"]!["withoutUiId"]!.GetValue<int>());
        Assert.Equal(set.Screenshots.Shots.Count, s["assets"]!["screenshot"]!.AsObject().Sum(p => p.Value!.GetValue<int>()));
        Assert.Equal(1, s["assets"]!["screenshot"]!["needs-regeneration"]!.GetValue<int>());
        Assert.Equal(1, s["assets"]!["tutorial"]!["recorded"]!.GetValue<int>());
        Assert.Equal(1, s["flags"]!["open"]!.GetValue<int>());
        Assert.Equal(set.AllLinks().Count(), s["links"]!.GetValue<int>());

        // Translations: de is stale for Save and current for Overview; ar has Save only, so Overview is missing in ar.
        var languages = s["translations"]!["languages"]!;
        Assert.Equal((1, 1, 0), (languages["de"]!["current"]!.GetValue<int>(), languages["de"]!["stale"]!.GetValue<int>(), languages["de"]!["missing"]!.GetValue<int>()));
        Assert.Equal((1, 0, 1), (languages["ar"]!["current"]!.GetValue<int>(), languages["ar"]!["stale"]!.GetValue<int>(), languages["ar"]!["missing"]!.GetValue<int>()));
        Assert.Equal(1, s["translations"]!["notes"]!.GetValue<int>());

        var features = data.Core["features"]!.AsArray();
        var stats = features.Single(f => f!["id"]!.GetValue<string>() == "overview.stats")!;
        Assert.Equal(0, stats["p"]!.GetValue<int>());
        Assert.Equal(1, stats["cov"]![2]!.GetValue<int>());
        Assert.False(stats["ui"]!.GetValue<bool>());
        Assert.True(features[0]!["ui"]!.GetValue<bool>());

        var key = data.Core["translations"]!.AsArray().Single(t => t!["key"]!.GetValue<string>() == "Save")!;
        Assert.Equal("ar,de", key["has"]!.GetValue<string>());
        Assert.Equal("Store", key["stale"]!["de"]!["was"]!.GetValue<string>());
        Assert.Equal(1, data.Core["glossary"]![0]!["keys"]!.GetValue<int>());
    }

    [Fact]
    public void The_parts_hold_details_chains_context_texts_and_glossary_findings()
    {
        var data = Load(Set());
        var details = data.Parts["details"].AsObject();
        Assert.Equal(["src/ContextIndex.Web/Components/Shared/StatsCard.razor"], details["overview.stats"]!["sources"]!.AsArray().Select(v => v!.GetValue<string>()));
        Assert.Equal("Point at the numbers.", details["overview.stats"]!["notes"]!.GetValue<string>());
        Assert.Equal(["ContextIndex:Ui:Compact"], details["settings.compact"]!["settings"]!.AsArray().Select(v => v!.GetValue<string>()));
        Assert.Equal(["src/ContextIndex.Web/Components/Pages/Home.razor"], details["overview"]!["uiFiles"]!.AsArray().Select(v => v!.GetValue<string>()));
        Assert.Contains("-> shown by screenshot", Assert.Single(data.Parts["chains"].AsArray())!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(["StatsCard"], data.Parts["context"]["Save"]!["components"]!.AsArray().Select(v => v!.GetValue<string>()));
        Assert.Equal("Speichern", data.Parts["strings"]["Save"]!["de"]!.GetValue<string>());
        Assert.Equal("حفظ", data.Parts["strings"]["Save"]!["ar"]!.GetValue<string>());
        // The German "Speichern" uses none of the approved forms of the term (Sichern); Arabic has no approved forms, so it is not checked.
        var finding = Assert.Single(data.Parts["glossary"].AsArray())!;
        Assert.Equal(("save", "de", "Save"), (finding["term"]!.GetValue<string>(), finding["lang"]!.GetValue<string>(), finding["key"]!.GetValue<string>()));
        Assert.Equal(1, data.Summary["translations"]!["glossaryFindings"]!.GetValue<int>());

        var withoutStrings = Load(Set(), strings: false);
        Assert.False(withoutStrings.Parts.ContainsKey("strings"));
        Assert.False(withoutStrings.Parts.ContainsKey("glossary"));
        Assert.Null(withoutStrings.Summary["translations"]!["glossaryFindings"]);
    }

    [Fact]
    public void The_page_is_self_contained_and_never_lets_catalog_text_out_of_its_data_block()
    {
        var data = Load(Set(title: "</script><img src=x onerror=alert(1)> /*JS*/"));
        var page = CatalogViewPage.Render(data, served: false);

        Assert.StartsWith("<!doctype html>", page, StringComparison.Ordinal);
        Assert.Contains("data-mode=\"static\"", page, StringComparison.Ordinal);
        foreach (var part in data.Parts.Keys) Assert.Contains($"<script type=\"application/json\" id=\"part-{part}\">", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<img src=x", page, StringComparison.Ordinal);
        Assert.Contains("\\u003C/script\\u003E", page, StringComparison.Ordinal);
        // The placeholder inside the data is data, not the script.
        Assert.Contains("/*JS*/", page, StringComparison.Ordinal);
        Assert.Contains("'use strict'", page, StringComparison.Ordinal);
        // No external resource: no linked style sheet or script, no remote URL in an attribute, a policy that forbids the rest.
        Assert.DoesNotContain("<link", page, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<script src", page, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch("(src|href)=\"https?:", page);
        Assert.Contains("default-src 'none'", page, StringComparison.Ordinal);
        Assert.Contains("prefers-color-scheme: dark", page, StringComparison.Ordinal);
        Assert.Contains("@media (max-width: 860px)", page, StringComparison.Ordinal);
        // Arabic text stays readable (not \u-escaped).
        Assert.Contains("حفظ", page, StringComparison.Ordinal);

        var served = CatalogViewPage.Render(data, served: true);
        Assert.Contains("data-mode=\"served\"", served, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"part-", served, StringComparison.Ordinal);
        Assert.True(served.Length < page.Length);
    }

    [Fact]
    public void The_server_answers_the_page_parts_and_images_only()
    {
        var data = Load(Set());
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["img/docs/overview/page.en.light.webp"] = [1, 2, 3] };
        using var server = new CatalogViewServer(() => data, path => images.GetValueOrDefault(path), 0);

        var page = server.Respond("GET", "/");
        Assert.Equal(200, page.Status);
        Assert.StartsWith("text/html", page.ContentType, StringComparison.Ordinal);
        Assert.Same(page.Body, server.Respond("GET", "/index.html").Body);
        var chains = server.Respond("GET", "/data/chains.json");
        Assert.Equal(200, chains.Status);
        Assert.IsType<JsonArray>(JsonNode.Parse(chains.Body));
        Assert.Equal(404, server.Respond("GET", "/data/secrets.json").Status);
        Assert.Equal(404, server.Respond("GET", "/data/../core.json").Status);
        var image = server.Respond("GET", "/media/img/docs/overview/page.en.light.webp");
        Assert.Equal((200, "image/webp"), (image.Status, image.ContentType));
        Assert.Equal(404, server.Respond("GET", "/media/img/docs/overview/missing.en.light.webp").Status);
        Assert.Equal(404, server.Respond("GET", "/media/img/../../appsettings.json").Status);
        Assert.Equal(404, server.Respond("GET", "/media/img/%2e%2e/%2e%2e/x.webp").Status);
        Assert.Equal(404, server.Respond("GET", "/media/other/x.webp").Status);
        Assert.Equal(405, server.Respond("POST", "/").Status);
        Assert.Equal(405, server.Respond("DELETE", "/data/chains.json").Status);

        Assert.True(CatalogViewServer.IsLoopbackHost("127.0.0.1:5317"));
        Assert.True(CatalogViewServer.IsLoopbackHost("LOCALHOST:80"));
        Assert.True(CatalogViewServer.IsLoopbackHost("[::1]:5317"));
        Assert.False(CatalogViewServer.IsLoopbackHost("evil.example:5317"));
        Assert.False(CatalogViewServer.IsLoopbackHost("127.0.0.1.evil.example"));
        Assert.False(CatalogViewServer.IsLoopbackHost(null));
    }

    [Fact]
    public async Task The_server_listens_on_the_loopback_address_and_refuses_other_host_names()
    {
        var data = Load(Set());
        using var server = new CatalogViewServer(() => data, null, 0);
        server.Start();
        Assert.Equal("127.0.0.1", server.Address.Host);
        using var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.GZip });
        var page = await client.GetAsync(server.Address);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("default-src 'none'", page.Headers.GetValues("Content-Security-Policy").Single(), StringComparison.Ordinal);
        Assert.Contains("Media catalog", await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(new Uri(server.Address, "media/img/docs/x.webp"))).StatusCode);

        using var rebound = new HttpRequestMessage(HttpMethod.Get, server.Address);
        rebound.Headers.Host = "evil.example";
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(rebound)).StatusCode);
    }

    [Fact]
    public void The_viewer_opens_the_database_read_only()
    {
        var dir = Directory.CreateTempSubdirectory("media-viewer-").FullName;
        try
        {
            var file = Path.Combine(dir, "media-catalog.sqlite");
            CatalogSync.Build(file, Set());
            var before = File.ReadAllBytes(file);
            using (var connection = CatalogViewData.OpenReadOnly(file))
            {
                Assert.Equal(4, CatalogViewData.Load(connection).Summary["features"]!.GetValue<int>());
                using var write = connection.CreateCommand();
                write.CommandText = "DELETE FROM features";
                Assert.Throws<SqliteException>(() => write.ExecuteNonQuery());
            }
            Assert.Equal(before, File.ReadAllBytes(file));
            Assert.Throws<InvalidOperationException>(() => CatalogViewData.OpenReadOnly(Path.Combine(dir, "none.sqlite")));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Relative_image_urls_are_escaped_and_end_with_a_slash()
    {
        var root = Path.Combine(Path.GetTempPath(), "viewer-root");
        Assert.Equal("../shots%20dir/", MediaCli.RelativeUrl(Path.Combine(root, "out"), Path.Combine(root, "shots dir")));
        Assert.Equal("shots/", MediaCli.RelativeUrl(root, Path.Combine(root, "shots")));
        Assert.Equal("", MediaCli.RelativeUrl(root, root));
    }

    [Fact]
    public void The_command_writes_a_report_and_serves_the_catalog()
    {
        var root = Path.Combine(Path.GetTempPath(), "ci-viewer-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            foreach (var path in repo.List("src/", "tools/"))
            {
                var target = Path.Combine(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllText(target, repo.Get(path)!);
            }
            File.WriteAllText(Path.Combine(root, "ContextIndex.sln"), "");
            Registry(repo).Save(Path.Combine(root, Config().Screenshots.Registry));
            var output = new List<string>();
            var report = Path.Combine(root, "out", "catalog.html");

            // Without a database the viewer builds one in memory from the text and writes nothing into the catalog.
            Assert.Equal(0, new MediaCli(["catalog", "view", "--out", report], root, output.Add).Run());
            Assert.False(File.Exists(Path.Combine(root, Config().Catalog.Database)));
            Assert.Contains(output, l => l.StartsWith("written ", StringComparison.Ordinal) && l.Contains("no screenshot images", StringComparison.Ordinal));
            Assert.Contains("built in memory from the text", File.ReadAllText(report), StringComparison.Ordinal);

            Assert.Equal(0, new MediaCli(["translations", "check"], root, output.Add).Run());
            var database = Path.Combine(root, Config().Catalog.Database);
            var bytes = File.ReadAllBytes(database);
            Directory.CreateDirectory(Path.Combine(root, "shots", "img"));
            Assert.Equal(0, new MediaCli(["catalog", "view", "--out", report, "--images", Path.Combine(root, "shots")], root, output.Add).Run());
            var html = File.ReadAllText(report);
            Assert.Contains("tools/media/catalog/media-catalog.sqlite", html, StringComparison.Ordinal);
            Assert.Contains("\"images\":\"../shots/\"", html, StringComparison.Ordinal);

            string? served = null;
            var cli = new MediaCli(["catalog", "view", "--port", "0", "--no-images"], root, output.Add)
            {
                ViewerStarted = server =>
                {
                    using var client = new HttpClient();
                    served = client.GetStringAsync(server.Address).GetAwaiter().GetResult();
                },
            };
            Assert.Equal(0, cli.Run());
            Assert.Contains("data-mode=\"served\"", served, StringComparison.Ordinal);
            Assert.Contains(output, l => l.StartsWith("catalog viewer: http://127.0.0.1:", StringComparison.Ordinal));
            Assert.Equal(bytes, File.ReadAllBytes(database));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
