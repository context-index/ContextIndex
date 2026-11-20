using System.Diagnostics;
using System.Text.Json;
using ContextIndex.IntegrationTests.Explorer;
using ContextIndex.Modules.Knowledge.Explorer;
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
        async Task<ExplorerGraph> MeasureAsync(string name, string view, ExplorerRequest request, int maxMilliseconds)
        {
            // First call (cold), then the same request again (served from the cache).
            var stopwatch = Stopwatch.StartNew();
            var graph = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphExplorerService>().GetAsync(TestEnvironment.Admin, view, request, CancellationToken.None));
            var cold = stopwatch.ElapsedMilliseconds;
            stopwatch.Restart();
            await env.WithScopeAsync(sp => sp.GetRequiredService<GraphExplorerService>().GetAsync(TestEnvironment.Admin, view, request, CancellationToken.None));
            var warm = stopwatch.ElapsedMilliseconds;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(graph, new JsonSerializerOptions(JsonSerializerDefaults.Web)).Length;
            results.Add($"{name}: {graph.Nodes.Count} nodes, {graph.Edges.Count} edges, {bytes / 1024} KiB, {cold} ms (cached {warm} ms), truncated={graph.Completeness.Truncated}, scanLimit={graph.Completeness.ScanLimitReached}");
            Assert.True(graph.Nodes.Count <= graph.Completeness.NodeLimit, name);
            Assert.True(graph.Edges.Count <= graph.Completeness.EdgeLimit, name);
            Assert.True(bytes < 3 * 1024 * 1024, $"{name}: {bytes} bytes");
            Assert.True(cold < maxMilliseconds, $"{name}: {cold} ms");
            Assert.True(warm < 200, $"{name} (cached): {warm} ms");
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

    private static string TypeName(int i) => i % 10 == 0 ? $"Order{i}Service" : $"Order{i}Handler2";
}
