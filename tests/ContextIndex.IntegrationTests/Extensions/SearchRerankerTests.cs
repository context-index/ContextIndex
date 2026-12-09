// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Diagnostics;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Extensions.SearchRerankerTests;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// The <c>search-reranker</c> extension point (plugin API 1.6) with a fake reranker plugin: after reciprocal-rank fusion the reranker re-orders
/// the top-k (with scores), the results after them keep the fused order; a slow, failing, refusing or invalid reranker falls back silently
/// to the fused order with a rate-limited fallback audit entry; pages after the top-k, single results, the typeahead and projects with
/// different rerankers are not reranked; the reranker sees the resource limits of reranking; without a reranker the overhead is near zero.
/// </summary>
public sealed class SearchRerankerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Query = "parcel";

    internal static async Task<(TestEnvironment Env, FakeExtensionResolver Resolver)> CreateAsync(int topK = SearchRerankLimits.DefaultTopK,
        int timeoutMs = SearchRerankLimits.DefaultTimeoutMs, TestDatabase database = TestDatabase.Sqlite)
    {
        var resolver = new FakeExtensionResolver();
        var env = await TestEnvironment.CreateAsync(database: database, configureServices: s =>
            // Selections come from the fake resolver; fallbacks also reach the real host (log, usage count, audit entry once an hour).
            s.AddSingleton<IExtensionPointResolver>(sp => new ReportingResolver(resolver, sp.GetRequiredService<ExtensionPointHost>())));
        // Six documents that match the query with falling keyword scores (more occurrences, shorter text first).
        var folder = Path.Combine(env.Root, "sources", "alpha");
        Directory.CreateDirectory(folder);
        for (var i = 0; i < 6; i++)
            await File.WriteAllTextAsync(Path.Combine(folder, $"doc{i}.md"),
                $"# Document {i}\n\n" + string.Join(' ', Enumerable.Repeat("parcel", 6 - i)) + " " + string.Join(' ', Enumerable.Repeat("filler words here", i + 1)) + "\n", Ct);
        await env.CreateProjectAsync("alpha", ("docs", folder, SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("alpha")).Status);
        var betaFolder = Path.Combine(env.Root, "sources", "beta");
        Directory.CreateDirectory(betaFolder);
        await File.WriteAllTextAsync(Path.Combine(betaFolder, "beta.md"), "# Beta\n\nThe parcel desk of beta.\n", Ct);
        await env.CreateProjectAsync("beta", ("docs", betaFolder, SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("beta")).Status);
        await env.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<ISettingsStore>();
            var settings = await store.GetAsync(Ct);
            settings.SearchRerankTopK = topK;
            settings.SearchRerankTimeoutMs = timeoutMs;
            await store.SaveAsync(settings, "test", Ct);
            return 0;
        });
        return (env, resolver);
    }

    internal static Task<SearchResponse> SearchAsync(TestEnvironment env, string[]? projects = null, int page = 1, int pageSize = 10, bool rerank = true,
        string mode = SearchModes.Keyword) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = Query, Mode = mode, Projects = projects ?? ["alpha"], Page = page, PageSize = pageSize, Rerank = rerank }, Ct));

    private static List<long> Ids(SearchResponse response) => response.Results.Select(r => r.ChunkId).ToList();

    [Fact]
    public async Task Without_a_reranker_the_search_reports_nothing_and_keeps_the_fused_order()
    {
        var (env, _) = await CreateAsync();
        await using (env)
        {
            var response = await SearchAsync(env);
            Assert.Equal(6, response.Results.Count);
            Assert.Null(response.Reranking);
            Assert.All(response.Results, r => Assert.Null(r.Reranked));
            Assert.All(response.Results, r => Assert.Null(r.RerankScore));
            // The fused order: the document with the most occurrences first.
            Assert.Equal("doc0.md", response.Results[0].Path);
        }
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_reranker_reorders_the_top_k_with_its_scores_and_the_rest_keeps_the_fused_order(TestDatabase database)
    {
        var (env, resolver) = await CreateAsync(topK: 4, timeoutMs: 2000, database: database);
        await using (env)
        {
            var fused = Ids(await SearchAsync(env));
            var reranker = new TestReranker(request => new SearchRerankResult(request.Candidates.Reverse()
                .Select((c, i) => new SearchRerankedCandidate(c.Id, 10 - i)).ToList()));
            resolver.Add(PluginExtensionPoints.SearchReranker, reranker);

            var response = await SearchAsync(env, mode: SearchModes.Hybrid);
            var keyword = await SearchAsync(env);
            Assert.Equal(SearchRerankStatuses.Applied, keyword.Reranking!.Status);
            Assert.Equal("test.plugin/reranker", keyword.Reranking.Reranker);
            Assert.Equal("Test reranker", keyword.Reranking.Name);
            Assert.Equal(4, keyword.Reranking.Candidates);
            Assert.Null(keyword.Reranking.Reason);
            // The top four reversed, the last two unchanged.
            Assert.Equal([fused[3], fused[2], fused[1], fused[0], fused[4], fused[5]], Ids(keyword));
            Assert.Equal([true, true, true, true, null, null], keyword.Results.Select(r => r.Reranked));
            Assert.Equal([10.0, 9.0, 8.0, 7.0], keyword.Results.Take(4).Select(r => r.RerankScore!.Value));
            // Score stays the fused relevance (normalized by the best fused score).
            Assert.Equal(1.0, keyword.Results[3].Score);
            Assert.Empty(resolver.Fallbacks);
            Assert.Equal(SearchRerankStatuses.Applied, response.Reranking!.Status);

            // What the reranker received: the query, the mode, the top-k in the fused order with their text, ranks and origin; the time limit.
            var request = reranker.Requests.Last();
            Assert.Equal(Query, request.Query);
            Assert.Equal(SearchModes.Keyword, request.Mode);
            Assert.Equal(["alpha"], request.ProjectIds);
            Assert.Equal(TimeSpan.FromMilliseconds(2000), request.TimeLimit);
            Assert.Equal(fused.Take(4), request.Candidates.Select(c => c.ChunkId));
            Assert.Equal([1, 2, 3, 4], request.Candidates.Select(c => c.FusedRank));
            Assert.All(request.Candidates, c =>
            {
                Assert.Equal("alpha", c.ProjectId);
                Assert.Equal("docs", c.Source);
                Assert.Contains("parcel", c.Text, StringComparison.Ordinal);
                Assert.True(c.MatchedByKeyword);
                Assert.True(c.FusedScore > 0);
            });
            Assert.True(request.Candidates.Zip(request.Candidates.Skip(1)).All(p => p.First.FusedScore >= p.Second.FusedScore));
        }
    }

    public static TheoryData<string, string> Failures => new()
    {
        { "slow", SearchRerankReasons.Timeout },
        { "throws", SearchRerankReasons.Failed },
        { "refuses", SearchRerankReasons.Refused },
        { "unknown-id", SearchRerankReasons.InvalidOutput },
        { "duplicate-id", SearchRerankReasons.InvalidOutput },
        { "nan-score", SearchRerankReasons.InvalidOutput },
        { "empty", SearchRerankReasons.InvalidOutput },
        { "null", SearchRerankReasons.InvalidOutput },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task A_slow_failing_refusing_or_invalid_reranker_falls_back_silently_to_the_fused_order(string behaviour, string reason)
    {
        var (env, resolver) = await CreateAsync(timeoutMs: 100);
        await using (env)
        {
            var fused = await SearchAsync(env);
            resolver.Add(PluginExtensionPoints.SearchReranker, new TestReranker(request => behaviour switch
            {
                "slow" => Slow(),
                "throws" => throw new InvalidOperationException("model crashed"),
                "refuses" => throw new PluginWorkRefusedException("no licence"),
                "unknown-id" => new SearchRerankResult([new SearchRerankedCandidate("999999")]),
                "duplicate-id" => new SearchRerankResult([new SearchRerankedCandidate(request.Candidates[0].Id), new SearchRerankedCandidate(request.Candidates[0].Id)]),
                "nan-score" => new SearchRerankResult([new SearchRerankedCandidate(request.Candidates[1].Id, double.NaN)]),
                "empty" => new SearchRerankResult([]),
                _ => null!,
            }));

            var stopwatch = Stopwatch.StartNew();
            var response = await SearchAsync(env);
            stopwatch.Stop();
            Assert.Equal(Ids(fused), Ids(response));
            Assert.Equal(fused.Warnings, response.Warnings);
            Assert.Equal(SearchRerankStatuses.Fallback, response.Reranking!.Status);
            Assert.Equal(reason, response.Reranking.Reason);
            Assert.All(response.Results, r => Assert.Null(r.Reranked));
            var fallback = Assert.Single(resolver.Fallbacks);
            Assert.Equal(PluginExtensionPoints.SearchReranker, fallback.Point);
            Assert.Equal("test.plugin/reranker", fallback.Key);
            // The time limit is kept: a reranker that never answers does not hold the search.
            if (behaviour == "slow") Assert.True(stopwatch.ElapsedMilliseconds < 10_000, $"The search took {stopwatch.ElapsedMilliseconds} ms.");
        }

        static SearchRerankResult Slow()
        {
            Thread.Sleep(TimeSpan.FromSeconds(30));
            return new SearchRerankResult([]);
        }
    }

    [Fact]
    public async Task Fallbacks_are_audited_once_an_hour_per_reranker_and_reason()
    {
        var (env, resolver) = await CreateAsync();
        await using (env)
        {
            resolver.Add(PluginExtensionPoints.SearchReranker, new TestReranker(_ => throw new InvalidOperationException("model crashed")));
            for (var i = 0; i < 3; i++) Assert.Equal(SearchRerankStatuses.Fallback, (await SearchAsync(env)).Reranking!.Status);
            Assert.Equal(3, resolver.Fallbacks.Count);
            List<AuditEvent> audit = [];
            for (var wait = 0; wait < 100 && audit.Count == 0; wait++)
            {
                audit = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
                    .Where(a => a.Action == "extension-point.fell-back").ToListAsync(Ct));
                if (audit.Count == 0) await Task.Delay(100, Ct);
            }
            var entry = Assert.Single(audit);
            Assert.Equal("search-reranker:test.plugin/reranker", entry.Target);
            Assert.Equal("system", entry.Actor);
            Assert.False(entry.Success);
            Assert.Contains("InvalidOperationException", entry.Details, StringComparison.Ordinal);
            Assert.DoesNotContain("model crashed", entry.Details, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Candidates_the_reranker_leaves_out_follow_in_the_fused_order()
    {
        var (env, resolver) = await CreateAsync(topK: 5);
        await using (env)
        {
            var fused = Ids(await SearchAsync(env));
            resolver.Add(PluginExtensionPoints.SearchReranker, new TestReranker(request => new SearchRerankResult([new SearchRerankedCandidate(request.Candidates[4].Id)])));
            var response = await SearchAsync(env);
            Assert.Equal(SearchRerankStatuses.Applied, response.Reranking!.Status);
            Assert.Equal([fused[4], fused[0], fused[1], fused[2], fused[3], fused[5]], Ids(response));
            Assert.Null(response.Results[0].RerankScore);
        }
    }

    [Fact]
    public async Task Pages_after_the_top_k_single_results_and_the_typeahead_are_not_reranked()
    {
        var (env, resolver) = await CreateAsync(topK: 2);
        await using (env)
        {
            var reranker = new TestReranker(request => new SearchRerankResult(request.Candidates.Reverse().Select(c => new SearchRerankedCandidate(c.Id)).ToList()));
            resolver.Add(PluginExtensionPoints.SearchReranker, reranker);

            // Page 1 (results 1-2) is the top-k; page 2 (results 3-4) lies after it and keeps the fused order without a call.
            var first = await SearchAsync(env, pageSize: 2);
            Assert.Equal(SearchRerankStatuses.Applied, first.Reranking!.Status);
            Assert.Equal(1, reranker.Calls);
            var second = await SearchAsync(env, page: 2, pageSize: 2);
            Assert.Equal(SearchRerankStatuses.Skipped, second.Reranking!.Status);
            Assert.Equal(SearchRerankReasons.BeyondTopK, second.Reranking.Reason);
            Assert.Equal(1, reranker.Calls);

            // One result: nothing to order.
            var single = await SearchAsync(env, projects: ["beta"]);
            Assert.Single(single.Results);
            Assert.Equal(SearchRerankReasons.TooFewResults, single.Reranking!.Reason);

            // The typeahead and the warm-up turn it off.
            Assert.Null((await SearchAsync(env, rerank: false)).Reranking);
            Assert.Equal(1, reranker.Calls);
            Assert.Empty(resolver.Fallbacks);
        }
    }

    [Fact]
    public async Task Projects_are_reranked_together_only_when_they_use_the_same_reranker()
    {
        var (env, resolver) = await CreateAsync();
        await using (env)
        {
            var reranker = new TestReranker(request => new SearchRerankResult(request.Candidates.Select(c => new SearchRerankedCandidate(c.Id)).ToList()));
            resolver.Add(PluginExtensionPoints.SearchReranker, reranker, "alpha");
            Assert.Equal(SearchRerankStatuses.Applied, (await SearchAsync(env, projects: ["alpha"])).Reranking!.Status);
            var mixed = await SearchAsync(env, projects: ["alpha", "beta"]);
            Assert.Equal(SearchRerankStatuses.Skipped, mixed.Reranking!.Status);
            Assert.Equal(SearchRerankReasons.MixedSelection, mixed.Reranking.Reason);
            Assert.Null(mixed.Reranking.Reranker);
            Assert.Equal(1, reranker.Calls);
            Assert.Null((await SearchAsync(env, projects: ["beta"])).Reranking);

            // The same reranker for every project (the installation's selection): both projects' passages are candidates.
            resolver.Clear(PluginExtensionPoints.SearchReranker);
            resolver.Add(PluginExtensionPoints.SearchReranker, reranker);
            var both = await SearchAsync(env, projects: ["alpha", "beta"]);
            Assert.Equal(SearchRerankStatuses.Applied, both.Reranking!.Status);
            Assert.Equal(["alpha", "beta"], reranker.Requests.Last().Candidates.Select(c => c.ProjectId).Distinct().Order());
        }
    }

    [Fact]
    public async Task Top_k_and_the_time_limit_are_validated()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(Ct);
        Assert.Equal((50, 1500), (settings.SearchRerankTopK, settings.SearchRerankTimeoutMs));
        settings.SearchRerankTopK = 1;
        settings.SearchRerankTimeoutMs = 40_000;
        var error = await Assert.ThrowsAsync<ValidationException>(() => store.SaveAsync(settings, "test", Ct));
        Assert.Contains(nameof(SystemSettings.SearchRerankTopK), error.Errors.Keys);
        Assert.Contains(nameof(SystemSettings.SearchRerankTimeoutMs), error.Errors.Keys);
        settings.SearchRerankTopK = 200;
        settings.SearchRerankTimeoutMs = 50;
        await store.SaveAsync(settings, "test", Ct);
        // The change is audited like every setting (old → new).
        var audit = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "settings.updated").ToListAsync(Ct));
        Assert.Contains(audit, a => a.Details!.Contains("SearchRerankTopK", StringComparison.Ordinal) && a.Details.Contains("200", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Searches_and_setting_changes_are_counted_by_outcome_and_bucket_only()
    {
        var (env, resolver) = await CreateAsync(topK: 3);
        await using (env)
        {
            var counters = env.Services.GetRequiredService<ContextIndex.Core.Usage.FeatureUsageCounters>();
            counters.Enabled = true;
            counters.Clear();
            var reranker = new TestReranker(request => new SearchRerankResult(request.Candidates.Reverse().Select(c => new SearchRerankedCandidate(c.Id)).ToList()));
            resolver.Add(PluginExtensionPoints.SearchReranker, reranker);
            await SearchAsync(env);
            await SearchAsync(env, page: 2, pageSize: 3);
            await SearchAsync(env, projects: ["beta"]);
            resolver.Clear(PluginExtensionPoints.SearchReranker);
            resolver.Add(PluginExtensionPoints.SearchReranker, new TestReranker(_ => throw new InvalidOperationException("model crashed")));
            await SearchAsync(env);
            var snapshot = counters.Snapshot();
            Assert.Equal(1, snapshot["feature:search-reranker.applied"]);
            Assert.Equal(1, snapshot["feature:search-reranker.skipped.beyond-top-k"]);
            Assert.Equal(1, snapshot["feature:search-reranker.skipped.too-few-results"]);
            Assert.Equal(1, snapshot["feature:search-reranker.fallback.failed"]);
            // Two calls (applied and failed) with three candidates each; their time in one of the duration buckets.
            Assert.Equal(2, snapshot["feature:search-reranker.candidates.2-10"]);
            Assert.Equal(2, snapshot.Where(k => k.Key.StartsWith("feature:search-reranker.duration.", StringComparison.Ordinal)).Sum(k => k.Value));
            Assert.DoesNotContain(snapshot.Keys, k => k.Contains(Query, StringComparison.OrdinalIgnoreCase) || k.Contains("test.plugin", StringComparison.Ordinal));

            // Setting changes: the bucket against the default, never the value.
            counters.Clear();
            await env.WithScopeAsync(async sp =>
            {
                var store = sp.GetRequiredService<ISettingsStore>();
                var settings = await store.GetAsync(Ct);
                settings.SearchRerankTopK = 120;
                settings.SearchRerankTimeoutMs = 500;
                await store.SaveAsync(settings, "test", Ct);
                return 0;
            });
            snapshot = counters.Snapshot();
            Assert.Equal(1, snapshot["feature:search-reranker.top-k.raised"]);
            Assert.Equal(1, snapshot["feature:search-reranker.time-limit.lowered"]);
            // Every key the reranker can count is on the allow-list of the usage report (and so in the receiver's copy).
            Assert.All(SearchRerankUsage.Names, name => Assert.True(ContextIndex.Core.Usage.FeatureUsageKeys.IsAllowed("feature:" + name), name));
            Assert.Equal(21, SearchRerankUsage.Names.Count());
        }
    }

    [Fact]
    public void The_dispatcher_validates_answers()
    {
        SearchRerankCandidate Candidate(string id) => new() { Id = id, ProjectId = "p", Source = "s", Path = id, Title = id, Kind = "markdown", Text = id };
        var candidates = new[] { Candidate("1"), Candidate("2"), Candidate("3") };
        var full = SearchRerankDispatcher.Validate(candidates, new SearchRerankResult([new("3", 0.9), new("1", -2), new("2")]));
        Assert.Equal(["3", "1", "2"], full!.Value.Order);
        Assert.Equal(new Dictionary<string, double> { ["3"] = 0.9, ["1"] = -2 }, full.Value.Scores);
        Assert.Equal(["2", "1", "3"], SearchRerankDispatcher.Validate(candidates, new SearchRerankResult([new("2")]))!.Value.Order);
        Assert.Null(SearchRerankDispatcher.Validate(candidates, new SearchRerankResult([new("4")])));
        Assert.Null(SearchRerankDispatcher.Validate(candidates, new SearchRerankResult([new("1"), new("1")])));
        Assert.Null(SearchRerankDispatcher.Validate(candidates, new SearchRerankResult([new("1", double.PositiveInfinity)])));
        Assert.Null(SearchRerankDispatcher.Validate(candidates, new SearchRerankResult([new("1"), new("2"), new("3"), new("1")])));
        Assert.Null(SearchRerankDispatcher.Validate(candidates, new SearchRerankResult([])));
        Assert.Null(SearchRerankDispatcher.Validate(candidates, null));
        Assert.Null(SearchRerankDispatcher.Validate(candidates, new SearchRerankResult([null!])));
    }

    /// <summary>
    /// The overhead without a reranker: one cached selection lookup per search. Measured with the real extension point host (no selection) and
    /// end to end (the same searches with the dispatcher and without it); the numbers go to the test output.
    /// </summary>
    [Fact]
    public async Task Without_a_reranker_the_overhead_is_near_zero()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var folder = Path.Combine(env.Root, "sources", "alpha");
        Directory.CreateDirectory(folder);
        for (var i = 0; i < 20; i++) await File.WriteAllTextAsync(Path.Combine(folder, $"doc{i}.md"), $"# Document {i}\n\nThe parcel desk {i} ships parcels.\n", Ct);
        await env.CreateProjectAsync("alpha", ("docs", folder, SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("alpha")).Status);
        var dispatcher = env.Services.GetRequiredService<ISearchRerankDispatcher>();
        Assert.IsType<SearchRerankDispatcher>(dispatcher);
        IReadOnlyList<string> projects = ["alpha"];

        // The lookup itself.
        for (var i = 0; i < 10_000; i++) Assert.Null(dispatcher.Resolve(projects));
        const int lookups = 200_000;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < lookups; i++) dispatcher.Resolve(projects);
        watch.Stop();
        var perLookupNs = watch.Elapsed.TotalNanoseconds / lookups;
        var bytesPerLookup = (GC.GetAllocatedBytesForCurrentThread() - allocated) / (double)lookups;

        // End to end: the same keyword search with the dispatcher (no selection) and with a service that has none, interleaved.
        var with = new List<double>();
        var without = new List<double>();
        var request = new SearchRequest { Query = "parcel desk", Mode = SearchModes.Keyword, Projects = projects };
        for (var round = 0; round < 260; round++)
        {
            using var scope = env.Services.CreateScope();
            var sp = scope.ServiceProvider;
            var service = sp.GetRequiredService<SearchService>();
            // The same service without the reranker dispatcher (every other dependency identical).
            var bare = new SearchService(sp.GetRequiredService<ContextIndex.Core.Storage.IKnowledgeIndexReader>(), sp.GetRequiredService<IEmbeddingService>(),
                sp.GetRequiredService<ProjectScopeService>(), sp.GetRequiredService<ISettingsStore>(), sp.GetRequiredService<ContextIndex.Core.Auditing.IUsageRecorder>(),
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<SearchService>>(), sp.GetService<ContextIndex.Core.Storage.IProjectStorageDirectory>(),
                sp.GetService<IVectorSearchDispatcher>(), sp.GetService<ISavingsMeter>(), sp.GetService<ContextIndex.Modules.Knowledge.Attachments.AttachmentLookup>(),
                sp.GetService<ContextIndex.Core.Usage.FeatureUsageCounters>(), reranking: null);
            // Alternating which one runs first, so that neither pays the warmer caches of the other.
            async Task<(SearchResponse Response, double Ms)> TimeAsync(SearchService search)
            {
                var start = Stopwatch.GetTimestamp();
                var response = await search.SearchAsync(TestEnvironment.Admin, request, Ct);
                return (response, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            var (a, b) = round % 2 == 0 ? (await TimeAsync(service), await TimeAsync(bare)) : Swap(await TimeAsync(bare), await TimeAsync(service));
            Assert.Null(a.Response.Reranking);
            Assert.Equal(Ids(b.Response), Ids(a.Response));
            if (round < 60) continue;
            with.Add(a.Ms);
            without.Add(b.Ms);
        }
        static ((SearchResponse Response, double Ms), (SearchResponse Response, double Ms)) Swap((SearchResponse Response, double Ms) bareRun,
            (SearchResponse Response, double Ms) serviceRun) => (serviceRun, bareRun);
        double Median(List<double> values) => values.Order().ElementAt(values.Count / 2);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"search-reranker overhead without a reranker: lookup {perLookupNs:0.0} ns ({bytesPerLookup:0.0} bytes) per search; " +
            $"keyword search median {Median(with):0.000} ms with the dispatcher, {Median(without):0.000} ms without (200 searches each).");
        // Two cached dictionary lookups: far below a microsecond on any machine (a generous bound against noise on shared CI hosts), and
        // nothing allocated (the selections are parsed once per change, not per search).
        Assert.True(perLookupNs < 20_000, $"The reranker lookup takes {perLookupNs:0} ns.");
        Assert.True(bytesPerLookup < 1, $"The reranker lookup allocates {bytesPerLookup:0.0} bytes.");
    }

    /// <summary>The fake reranker plugin.</summary>
    internal sealed class TestReranker : ISearchReranker
    {
        private readonly Func<SearchRerankRequest, ISearchRerankResources, CancellationToken, Task<SearchRerankResult>> rerank;
        public ConcurrentQueue<SearchRerankRequest> Requests { get; } = new();
        public int Calls => Requests.Count;

        public TestReranker(Func<SearchRerankRequest, SearchRerankResult> rerank) => this.rerank = (r, _, _) => Task.FromResult(rerank(r));

        public TestReranker(Func<SearchRerankRequest, ISearchRerankResources, CancellationToken, Task<SearchRerankResult>> rerank) => this.rerank = rerank;

        public string Id => "reranker";
        public string DisplayName => "Test reranker";

        public Task<SearchRerankResult> RerankAsync(SearchRerankRequest request, ISearchRerankResources resources, CancellationToken cancellationToken)
        {
            Requests.Enqueue(request);
            return rerank(request, resources, cancellationToken);
        }
    }

    /// <summary>Selections from the fake resolver, fallbacks recorded and reported to the real host as well (audit, rate limit).</summary>
    private sealed class ReportingResolver(FakeExtensionResolver fake, ExtensionPointHost host) : IExtensionPointResolver
    {
        public ActiveExtension<T>? Resolve<T>(string point, string? projectId = null) where T : class, IPluginExtension => fake.Resolve<T>(point, projectId);
        public IReadOnlyList<ActiveExtension<T>> ResolveAll<T>(string point) where T : class, IPluginExtension => fake.ResolveAll<T>(point);

        public void ReportFallback(string point, string key, string reason)
        {
            fake.ReportFallback(point, key, reason);
            host.ReportFallback(point, key, reason);
        }
    }
}

/// <summary>
/// The reranker sees the resource limits of reranking. Not parallel: the policy is process-wide (<see cref="ResourceLimits"/>),
/// and every other test host that reads its settings applies its own limits to it.
/// </summary>
[Collection(ContextIndex.IntegrationTests.Modules.PerformanceCollection.Name)]
public sealed class SearchRerankerResourceLimitTests
{
    [Fact]
    public async Task The_reranker_sees_the_resource_limits_of_reranking()
    {
        var (env, resolver) = await CreateAsync();
        await using (env)
        {
            var previous = ResourceLimits.Policy;
            ResourceLimits.Configure(previous with { EmbeddingCpuPercent = 50, BackgroundPriority = true });
            try
            {
                (int Percent, int Threads, bool Background, ThreadPriority Inside, ThreadPriority After)? seen = null;
                var device = new SearchRerankDevice(Name: "Reranker test GPU " + Guid.NewGuid().ToString("N")[..6]);
                resolver.Add(PluginExtensionPoints.SearchReranker, new SearchRerankerTests.TestReranker(async (request, resources, ct) =>
                {
                    using (await resources.EnterGpuAsync(device, ct)) await Task.Delay(5, ct);
                    ThreadPriority inside;
                    using (resources.EnterBackgroundPriority()) inside = Thread.CurrentThread.Priority;
                    seen = (resources.CpuLimitPercent, resources.CpuThreads(10_000), resources.BackgroundPriority, inside, Thread.CurrentThread.Priority);
                    return new SearchRerankResult([new SearchRerankedCandidate(request.Candidates[0].Id)]);
                }));
                Assert.Equal(SearchRerankStatuses.Applied, (await SearchAsync(env)).Reranking!.Status);
                Assert.NotNull(seen);
                // Reranking uses the CPU limit of embedding and the thread budget of that limit.
                Assert.Equal(50, seen.Value.Percent);
                Assert.Equal(ResourceLimits.ThreadsFor(50, Environment.ProcessorCount), seen.Value.Threads);
                Assert.True(seen.Value.Background);
                if (OperatingSystem.IsWindows()) Assert.Equal(ThreadPriority.BelowNormal, seen.Value.Inside);
                Assert.Equal(ThreadPriority.Normal, seen.Value.After);
                // The GPU call was recorded on the device by the GPU limit's controller (its share of busy time is reported per device).
                Assert.Contains(GpuBudget.Shared.Status(), d => d.Keys.Contains("name:" + device.Name, StringComparer.OrdinalIgnoreCase));
                Assert.Equal(ResourceLimits.Policy.GpuPercent(ResourceFeature.Embedding, null, null), ResourceLimits.Policy.GpuPercent(ResourceFeature.Reranking, null, null));
            }
            finally
            {
                ResourceLimits.Configure(previous);
            }
        }
    }
}
