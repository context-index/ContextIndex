// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text.Json;
using ContextIndex.IntegrationTests.Explorer;
using ContextIndex.Modules.Knowledge.Explorer;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Performance;

/// <summary>
/// A large synthetic repository (4,000 files, 4,000 classes, 20,000 methods, 40,000 calls) through every explorer view:
/// results stay within their node limits, return in bounded time and serialize to a bounded response — nothing loads the
/// whole repository.
/// </summary>
public sealed class GraphExplorerPerformanceTests
{
    private const string Project = "big";
    private const int Files = 4000;
    private const int MethodsPerType = 5;

    [Fact]
    public async Task Views_of_a_large_repository_are_bounded_in_size_and_time()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var files = Enumerable.Range(0, Files).Select(i =>
        {
            var type = TypeName(i);
            var calls = Enumerable.Range(0, MethodsPerType).SelectMany(m => new[]
            {
                ($"M{m}", ExplorerTestData.MethodKey(Project, TypeName((i * 7 + m + 1) % Files), $"M{(m + 1) % MethodsPerType}")),
                ($"M{m}", ExplorerTestData.MethodKey(Project, TypeName((i + 31 * (m + 1)) % Files), $"M{m}")),
            }).ToList();
            return new SyntheticFile($"area{i % 20}/module{i % 7}/{type}.cs",
                [new SyntheticType(type, Enumerable.Range(0, MethodsPerType).Select(m => $"M{m}").ToList(), calls)]);
        }).ToList();
        var write = Stopwatch.StartNew();
        await ExplorerTestData.WriteProjectAsync(env, Project, files);
        write.Stop();

        var results = new List<string>();
        var cache = env.Services.GetRequiredService<IMemoryCache>();
        Task<ExplorerGraph> GetAsync(string view, ExplorerRequest request) =>
            env.WithScopeAsync(sp => sp.GetRequiredService<GraphExplorerService>().GetAsync(TestEnvironment.Admin, view, request, CancellationToken.None));
        async Task<ExplorerGraph> MeasureAsync(string name, string view, ExplorerRequest request, int maxMilliseconds)
        {
            // The sizes are deterministic and checked strictly. The times are not: in the full test run the machine is shared with
            // other test collections, and a single sample caught a garbage collection or a starved thread pool now and then (a cached
            // call over 200 ms, a cold one over its budget). Each time is therefore the median of several samples - the cold ones with
            // the explorer's cache emptied before each call, the cached ones repeated - so one stalled sample does not fail the test,
            // while a view that really scans the whole repository is slow in every sample and still fails it.
            // When the whole machine is busy for the whole test (every suite at once: one view took 10x its idle time), the budgets
            // grow with the measured slowdown of a fixed reference workload (never below the budgets of an idle machine).
            var factor = LoadFactor();
            var cold = new List<long>();
            ExplorerGraph? graph = null;
            for (var i = 0; i < Samples; i++)
            {
                if (cache is MemoryCache memory) memory.Clear();
                var stopwatch = Stopwatch.StartNew();
                graph = await GetAsync(view, request);
                cold.Add(stopwatch.ElapsedMilliseconds);
            }
            var warm = new List<long>();
            for (var i = 0; i < Samples; i++)
            {
                var stopwatch = Stopwatch.StartNew();
                await GetAsync(view, request);
                warm.Add(stopwatch.ElapsedMilliseconds);
            }
            var coldMedian = Median(cold);
            var warmMedian = Median(warm);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(graph, new JsonSerializerOptions(JsonSerializerDefaults.Web)).Length;
            results.Add($"{name}: {graph!.Nodes.Count} nodes, {graph.Edges.Count} edges, {bytes / 1024} KiB, median {coldMedian} ms [{string.Join(", ", cold)}] " +
                        $"(cached median {warmMedian} ms [{string.Join(", ", warm)}]), load factor {factor:0.0}, truncated={graph.Completeness.Truncated}, " +
                        $"scanLimit={graph.Completeness.ScanLimitReached}");
            Assert.True(graph.Nodes.Count <= graph.Completeness.NodeLimit, name);
            Assert.True(graph.Edges.Count <= graph.Completeness.EdgeLimit, name);
            Assert.True(bytes < 3 * 1024 * 1024, $"{name}: {bytes} bytes");
            Assert.True(coldMedian < maxMilliseconds * factor, $"{name}: median {coldMedian} ms of [{string.Join(", ", cold)}], budget {maxMilliseconds} ms x load {factor:0.0}");
            Assert.True(warmMedian < 200 * factor, $"{name} (cached): median {warmMedian} ms of [{string.Join(", ", warm)}], budget 200 ms x load {factor:0.0}");
            return graph;
        }

        // File graph overview: 4,000 files are summarized by directory (collapsed groups), not listed one by one.
        var overview = await MeasureAsync("files overview", ExplorerViews.Files, new ExplorerRequest { Projects = [Project] }, 15000);
        Assert.Contains(overview.Nodes, n => n.Category == ExplorerCategories.Directory && n.Collapsed && n.MemberCount > 0);
        Assert.True(overview.Edges.Any(e => e.Aggregated && e.Count > 1), string.Join(" | ", overview.Completeness.Notes) + " nodes: " + string.Join(",", overview.Nodes.Take(12).Select(n => n.Id + (n.Collapsed ? "(c)" : ""))));
        // One directory opened (200 files) and one file focused.
        var folder = await MeasureAsync("files folder", ExplorerViews.Files, new ExplorerRequest { Projects = [Project], Path = "src/area3", MaxNodes = 300 }, 15000);
        Assert.Contains(folder.Nodes, n => n.Category == ExplorerCategories.File);
        var focus = await MeasureAsync("files focus", ExplorerViews.Files, new ExplorerRequest { Projects = [Project], Focus = $"area5/module5/{TypeName(5)}.cs" }, 10000);
        Assert.Contains(focus.Edges, e => e.Source == focus.FocusId || e.Target == focus.FocusId);
        // Knowledge graph around a class (with structure) and around a method; large depth is bounded by the node limit.
        var knowledge = await MeasureAsync("knowledge depth 2", ExplorerViews.Knowledge,
            new ExplorerRequest { Focus = ExplorerTestData.MethodKey(Project, TypeName(10), "M0"), Depth = 2 }, 10000);
        Assert.NotEmpty(knowledge.Edges);
        var deep = await MeasureAsync("knowledge depth 8", ExplorerViews.Knowledge,
            new ExplorerRequest { Focus = ExplorerTestData.MethodKey(Project, TypeName(10), "M0"), Depth = 8, MaxNodes = 500 }, 15000);
        Assert.True(deep.Completeness.Truncated);
        // Architecture: naming-convention services of the whole project, modules collapsed to stay within the limit.
        var architecture = await MeasureAsync("architecture", ExplorerViews.Architecture, new ExplorerRequest { Projects = [Project] }, 15000);
        Assert.Contains(architecture.Nodes, n => n.Category == ExplorerCategories.Module);
        await MeasureAsync("cross-project", ExplorerViews.CrossProject, new ExplorerRequest(), 5000);

        var report = $"write {Files} files: {write.ElapsedMilliseconds} ms{Environment.NewLine}{string.Join(Environment.NewLine, results)}";
        TestContext.Current.SendDiagnosticMessage(report);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_PERF_REPORT") is { Length: > 0 } path) await File.WriteAllTextAsync(path, report);
    }

    /// <summary>Samples per measured time (odd, so the median is one of them).</summary>
    private const int Samples = 3;

    private static long Median(List<long> values) => values.Order().ElementAt(values.Count / 2);

    /// <summary>Time of <see cref="ReferenceWork"/> on the idle developer machine the budgets were set on (median 120-130 ms), in milliseconds.</summary>
    private const double ReferenceIdleMilliseconds = 120;

    /// <summary>
    /// How much slower than an idle machine this machine is right now: the median time of a fixed CPU and memory workload divided by
    /// its idle time, at least 1. It is measured right before each view, so it follows the load of the other test collections; a
    /// slower machine gets proportionally more time as well (the test checks that no view loads the whole repository, not the speed
    /// of the hardware).
    /// </summary>
    private static double LoadFactor()
    {
        var samples = new List<long>();
        for (var i = 0; i < Samples; i++)
        {
            var stopwatch = Stopwatch.StartNew();
            ReferenceWork();
            samples.Add(stopwatch.ElapsedMilliseconds);
        }
        return Math.Max(1, Median(samples) / ReferenceIdleMilliseconds);
    }

    /// <summary>Sorting and hashing a fixed amount of data (allocations included, like building a graph).</summary>
    private static int ReferenceWork()
    {
        var random = new Random(4000);
        var keys = new string[200_000];
        for (var i = 0; i < keys.Length; i++) keys[i] = "area" + random.Next(20) + "/module" + random.Next(7) + "/Order" + random.Next(Files) + "Handler.cs";
        Array.Sort(keys, StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var key in keys) counts[key] = counts.GetValueOrDefault(key) + 1;
        return counts.Count;
    }

    private static string TypeName(int i) => i % 10 == 0 ? $"Order{i}Service" : $"Order{i}Handler2";
}
