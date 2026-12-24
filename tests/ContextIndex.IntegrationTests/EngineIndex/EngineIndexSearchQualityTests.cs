// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Globalization;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using static ContextIndex.IntegrationTests.EngineIndex.EngineIndexTestSupport;

namespace ContextIndex.IntegrationTests.EngineIndex;

/// <summary>
/// The search quality before and after the switch: the same queries over the four projects of <c>examples/shop-system</c>, first answered by the
/// projects' own tables, then by the engine indexes.
/// </summary>
public sealed class EngineIndexSearchQualityTests
{
    /// <summary>Queries and a part of the path of a page or file that answers them.</summary>
    private static readonly (string Query, string Path)[] Queries =
    [
        ("order status enum", "Order"), ("orders table", "database"), ("customer repository", "Customer"), ("create order endpoint", "Order"),
        ("invoice", "nvoice"), ("payment", "ayment"), ("product price", "roduct"), ("foreign key customer", "database"), ("OrderService", "OrderService"),
        ("api client", "lient"), ("stock", "tock"), ("architecture", "docs"), ("shipping address", "ddress"), ("orders", "rder"), ("login", "ogin"),
        ("discount", "iscount"), ("total amount", "rder"), ("customer email", "ustomer"), ("how does an order reach the database", "rder"), ("mobile app screen", "mobile"),
    ];

    [Fact]
    public async Task The_same_queries_find_the_same_answers_before_and_after_the_switch()
    {
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop"), gitMode: GitMode.None);
        var before = await MeasureAsync(env);
        Assert.Equal(0, before.Engine);

        foreach (var project in ShopSystemCorpus.Projects) await ActivateAsync(env, project);
        var after = await MeasureAsync(env);
        Assert.True(after.Engine > 0);

        foreach (var mode in before.Results.Keys)
        {
            double overlap = 0;
            var first = 0;
            var compared = 0;
            foreach (var (query, expected) in before.Results[mode])
            {
                var actual = after.Results[mode][query];
                if (expected.Count == 0)
                {
                    Assert.Empty(actual);
                    continue;
                }
                compared++;
                overlap += (double)expected.Intersect(actual).Count() / expected.Count;
                if (actual.Count > 0 && actual[0] == expected[0]) first++;
            }
            var (rankBefore, rankAfter) = (Mrr(before.Results[mode]), Mrr(after.Results[mode]));
            var line = string.Create(CultureInfo.InvariantCulture,
                $"{mode}: overlap@10 {overlap / compared:P1}, same first result {first} of {compared}, MRR@10 {rankBefore:0.000} before, {rankAfter:0.000} after, median {before.Median[mode]:0.0} ms before, {after.Median[mode]:0.0} ms after");
            TestContext.Current.SendDiagnosticMessage(line);
            TestContext.Current.TestOutputHelper?.WriteLine(line);
            Assert.True(overlap / compared >= 0.95, line);
            Assert.True(rankAfter >= rankBefore - 0.01, line);
        }
    }

    /// <summary>
    /// The same comparison on a larger real corpus, with the time of the rebuild, the disk use and the time per search. Measurement only: skipped
    /// unless <c>CONTEXTINDEX_MEASURE_ENGINE_INDEX=1</c> (indexes the documentation and two source projects of this repository, about a minute).
    /// </summary>
    [Fact]
    public async Task Measure_the_index_of_this_repository()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CONTEXTINDEX_MEASURE_ENGINE_INDEX") == "1", "Set CONTEXTINDEX_MEASURE_ENGINE_INDEX=1.");
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources are not available.");
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: Enabled());
        await env.CreateProjectAsync("repository", ("docs", Path.Combine(root!, "docs-site", "docs"), SourceKind.Documentation),
            ("infrastructure", Path.Combine(root!, "src", "ContextIndex.Infrastructure"), SourceKind.Code), ("web", Path.Combine(root!, "src", "ContextIndex.Web"), SourceKind.Code));
        await env.IndexAsync("repository");
        var database = await DatabaseAsync(env, "repository");
        string[] queries =
        [
            "vector cache idle eviction", "database connection pool", "restore a backup", "api key scopes", "graph explorer", "license", "KnowledgeStoreRouter", "sign in with passkey",
            "proxy headers", "docker compose postgres", "embedding model download", "sha256 hash", "background job status", "chat conversation retention", "audit log export",
            "incremental indexing", "file watcher polling", "gpu device pool", "translation resources", "project deletion", "rate limit", "mcp tools", "keyword search ranking", "git branch",
        ];
        var before = await RunAsync();
        var watch = Stopwatch.StartNew();
        var view = (await ActivateAsync(env, "repository")).Active!;
        var rebuild = watch.Elapsed;
        await RunAsync();
        var after = await RunAsync();
        var lines = new List<string>
        {
            string.Create(CultureInfo.InvariantCulture, $"{view.Documents} documents, {view.Chunks} chunks, {view.Vectors} vectors: rebuild, checks and switch {rebuild.TotalSeconds:0.0} s, project database {new FileInfo(Storage.StorageTestSupport.SqliteFile(env, database)).Length / 1048576.0:0.0} MB, index {view.SizeBytes / 1048576.0:0.0} MB"),
        };
        foreach (var mode in before.Keys)
        {
            var overlap = queries.Average(q => before[mode][q].Paths.Count == 0 ? 1 : (double)before[mode][q].Paths.Intersect(after[mode][q].Paths).Count() / before[mode][q].Paths.Count);
            double Median(Dictionary<string, (List<string> Paths, double Time)> runs) => runs.Values.Select(r => r.Time).Order().ElementAt(runs.Count / 2);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{mode}: overlap@10 {overlap:P1}, median {Median(before[mode]):0.0} ms before, {Median(after[mode]):0.0} ms after"));
        }
        foreach (var line in lines) TestContext.Current.TestOutputHelper?.WriteLine("measured " + line);

        async Task<Dictionary<string, Dictionary<string, (List<string> Paths, double Time)>>> RunAsync()
        {
            var modes = new Dictionary<string, Dictionary<string, (List<string>, double)>>();
            // The first pass fills caches and is not counted.
            for (var pass = 0; pass < 2; pass++)
            {
                foreach (var mode in new[] { SearchModes.Keyword, SearchModes.Semantic, SearchModes.Hybrid })
                {
                    var runs = modes[mode] = [];
                    foreach (var query in queries)
                    {
                        var time = Stopwatch.StartNew();
                        var response = await SearchAsync(env, query, mode, "repository");
                        runs[query] = (response.Results.Select(r => $"{r.Path}:{r.ChunkId}").ToList(), time.Elapsed.TotalMilliseconds);
                    }
                }
            }
            return modes;
        }
    }

    private static double Mrr(Dictionary<string, List<string>> results) => Queries.Average(q =>
    {
        var index = results[q.Query].FindIndex(r => r.Contains(q.Path, StringComparison.Ordinal));
        return index < 0 ? 0 : 1.0 / (index + 1);
    });

    private sealed record Measurement(Dictionary<string, Dictionary<string, List<string>>> Results, Dictionary<string, double> Median, long Engine);

    private static async Task<Measurement> MeasureAsync(TestEnvironment env)
    {
        var start = Indexes(env).Searches;
        var results = new Dictionary<string, Dictionary<string, List<string>>>();
        var median = new Dictionary<string, double>();
        foreach (var mode in new[] { SearchModes.Keyword, SearchModes.Semantic, SearchModes.Hybrid })
        {
            var timings = new List<double>();
            var found = results[mode] = [];
            foreach (var (query, _) in Queries)
            {
                var watch = Stopwatch.StartNew();
                var response = await SearchAsync(env, query, mode, ShopSystemCorpus.Projects);
                timings.Add(watch.Elapsed.TotalMilliseconds);
                found[query] = response.Results.Select(r => $"{r.ProjectId}/{r.Path}").ToList();
            }
            median[mode] = timings.Order().ElementAt(timings.Count / 2);
        }
        return new Measurement(results, median, Indexes(env).Searches - start);
    }
}
