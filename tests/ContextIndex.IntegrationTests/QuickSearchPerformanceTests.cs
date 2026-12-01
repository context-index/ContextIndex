// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.IntegrationTests.Modules;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Web.QuickSearch;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Latency of the global search groups on a synthetic corpus of three projects (28,800 chunks, 1,800 class entities): the median per
/// group is reported (test output) and bounded generously; the typeahead's keyword search is compared with the hybrid search of the
/// search page, and a cancelled federated query must end within a fraction of its own duration.
/// </summary>
[Trait("Category", "Performance")]
[Collection(PerformanceCollection.Name)]
public sealed class QuickSearchPerformanceTests
{
    private static readonly string[] Queries = ["common3", "term42", "Service17", "term2999 common1", "Service4", "zzz-no-match", "term7"];

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Each_group_answers_within_its_budget_and_cancellation_is_prompt(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database, configureServices: services =>
        {
            services.AddLocalization(o => o.ResourcesPath = "Resources");
            services.AddSingleton<QuickSearchCatalog>();
            services.AddScoped<QuickSearchService>();
        });
        foreach (var project in new[] { SyntheticCorpus.Project, "perf2", "perf3" })
            await SyntheticCorpus.WriteAsync(env, documents: 600, chunksPerDocument: 16, projectId: project);

        async Task<(long Ms, int Items)> QuickAsync(string group, string query, CancellationToken cancellationToken = default)
        {
            using var scope = env.Services.CreateScope();
            var stopwatch = Stopwatch.StartNew();
            var results = await scope.ServiceProvider.GetRequiredService<QuickSearchService>()
                .SearchAsync(TestEnvironment.Admin, query, [group], QuickSearchService.DefaultLimit, cancellationToken);
            return (stopwatch.ElapsedMilliseconds, results.Sum(r => r.Items.Count));
        }

        async Task<long> HybridAsync(string query)
        {
            using var scope = env.Services.CreateScope();
            var stopwatch = Stopwatch.StartNew();
            await scope.ServiceProvider.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = query, Mode = SearchModes.Hybrid, PageSize = QuickSearchService.DefaultLimit }, CancellationToken.None);
            return stopwatch.ElapsedMilliseconds;
        }

        string[] groups = [QuickSearchGroups.Pages, QuickSearchGroups.Projects, QuickSearchGroups.Code, QuickSearchGroups.Entities, QuickSearchGroups.Conversations,
            QuickSearchGroups.Logs, QuickSearchGroups.Users, QuickSearchGroups.ApiKeys, QuickSearchGroups.Audit, QuickSearchGroups.Models];
        foreach (var group in groups) await QuickAsync(group, "warmup common1");
        await HybridAsync("warmup common1");

        var report = new List<string>();
        var medians = new Dictionary<string, long>();
        foreach (var group in groups)
        {
            var times = new List<long>();
            foreach (var query in Queries) times.Add((await QuickAsync(group, query)).Ms);
            medians[group] = Median(times);
            report.Add($"{group}: median {medians[group]} ms, max {times.Max()} ms");
        }
        var hybrid = new List<long>();
        foreach (var query in Queries) hybrid.Add(await HybridAsync(query));
        report.Add($"hybrid search (search page) for comparison: median {Median(hybrid)} ms, max {hybrid.Max()} ms");

        // Cancellation: a federated keyword query on a common word, cancelled shortly after it started.
        var uncancelled = (await QuickAsync(QuickSearchGroups.Code, "common1 common2 common3")).Ms;
        var cancelTimes = new List<long>();
        for (var i = 0; i < 5; i++)
        {
            using var cts = new CancellationTokenSource();
            var running = QuickAsync(QuickSearchGroups.Code, "common1 common2 common3", cts.Token);
            await Task.Delay(2);
            var stopwatch = Stopwatch.StartNew();
            await cts.CancelAsync();
            try { await running; } catch (OperationCanceledException) { }
            cancelTimes.Add(stopwatch.ElapsedMilliseconds);
        }
        report.Add($"code query on common words: {uncancelled} ms; after cancellation it ended within median {Median(cancelTimes)} ms, max {cancelTimes.Max()} ms");

        foreach (var line in report)
        {
            TestContext.Current.SendDiagnosticMessage($"[{database}] quick search {line}");
            TestContext.Current.TestOutputHelper?.WriteLine($"[{database}] quick search {line}");
        }
        // Generous bounds (an order of magnitude above typical timings): catches full loads and per-keystroke reloads.
        foreach (var (group, median) in medians) Assert.True(median < (QuickSearchGroups.Knowledge.Contains(group) ? 1500 : 300), $"{group}: {median} ms");
        Assert.True(Median(cancelTimes) < 1000, string.Join(", ", cancelTimes));
    }

    private static long Median(IEnumerable<long> values)
    {
        var sorted = values.Order().ToList();
        return sorted[sorted.Count / 2];
    }
}
