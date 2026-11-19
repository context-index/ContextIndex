using System.Diagnostics;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Relevance;

/// <summary>
/// Retrieval-quality gate for the local embedding model: 111 queries with known relevant documents (paraphrased
/// descriptions of types of dotnet/efcore, German/French/Italian translations of a subset, queries for <c>examples/</c> and
/// cross-lingual queries for small German/English/French/Italian documents). Recall@10 and MRR@10 are measured in semantic
/// and hybrid mode and must stay within one percentage point (MRR: 0.01) of the numbers recorded in
/// <c>TestData/retrieval-eval/baseline.json</c> for the int8 model on the CPU. Every change to the model, its precision, the
/// execution provider or the inference code must keep this gate green.
/// </summary>
/// <remarks>
/// Needs the real model (<c>CONTEXTINDEX_TEST_MODEL_DIR</c>) and a checkout of https://github.com/dotnet/efcore
/// (<c>CONTEXTINDEX_TEST_EFCORE_DIR</c>; the numbers were recorded at commit f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c).
/// The corpus is README.md, docs/ and 15 projects under src/ (about 1,800 files, 15,000 chunks); indexing takes a few
/// minutes. <c>CONTEXTINDEX_TEST_EVAL_REPORT</c> optionally names a file for the per-query report.
/// </remarks>
public sealed class RetrievalQualityTests
{
    /// <summary>Projects of dotnet/efcore that form the evaluation corpus (with README.md and docs/).</summary>
    private static readonly string[] EfCoreProjects =
    [
        "dotnet-ef", "ef", "EFCore.Abstractions", "EFCore.Analyzers", "EFCore.Cosmos", "EFCore.Design", "EFCore.InMemory",
        "EFCore.Proxies", "EFCore.Relational", "EFCore.Sqlite.Core", "EFCore.Sqlite.NTS", "EFCore.SqlServer",
        "EFCore.SqlServer.HierarchyId", "EFCore.SqlServer.NTS", "Microsoft.Data.Sqlite.Core",
    ];

    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    [Fact]
    public async Task Recall_and_MRR_stay_within_one_point_of_the_baseline()
    {
        var modelDir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        var efcore = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EFCORE_DIR");
        Assert.SkipWhen(modelDir is null || !File.Exists(Path.Combine(modelDir, "model.onnx")) || !File.Exists(Path.Combine(modelDir, "tokenizer.json")),
            "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        Assert.SkipWhen(efcore is null || !Directory.Exists(Path.Combine(efcore, "src", "EFCore.Relational")),
            "Set CONTEXTINDEX_TEST_EFCORE_DIR to a checkout of dotnet/efcore.");

        var data = Path.Combine(AppContext.BaseDirectory, "TestData", "retrieval-eval");
        var queries = JsonSerializer.Deserialize<List<EvalQuery>>(File.ReadAllText(Path.Combine(data, "queries.json")), Json)!;
        var baseline = JsonSerializer.Deserialize<Dictionary<string, Metrics>>(File.ReadAllText(Path.Combine(data, "baseline.json")), Json)!;
        Assert.True(queries.Count >= 60);

        await using var env = await TestEnvironment.CreateAsync(fakeEmbeddings: false,
            configureServices: s => s.AddSingleton<IEmbeddingProviderFactory>(new MultilingualRelevanceTests.LocalModelFactory(Path.GetDirectoryName(modelDir!)!)));
        await env.WithScopeAsync(async sp =>
        {
            var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
            var profile = (await profiles.GetDefaultAsync())!;
            profile.Provider = MultilingualRelevanceTests.LocalModelFactory.Id;
            profile.Model = Path.GetFileName(modelDir!);
            await profiles.SaveAsync(profile);
            return 0;
        });

        var sources = Path.Combine(env.Root, "sources");
        var efcoreCopy = CopyEfCoreSubset(efcore!, Path.Combine(sources, "efcore"));
        var multi = Path.Combine(sources, "multi");
        foreach (var (path, text) in MultilingualRelevanceTests.Documents)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(multi, path))!);
            await File.WriteAllTextAsync(Path.Combine(multi, path), text, TestContext.Current.CancellationToken);
        }
        await env.CreateProjectAsync("efcore", ("src", efcoreCopy, SourceKind.Code));
        await env.CreateProjectAsync("legacy", ("docs", env.CopyExamples("legacy-docs"), SourceKind.Documentation));
        await env.CreateProjectAsync("shop", ("src", env.CopyExamples("shop-system"), SourceKind.Code));
        await env.CreateProjectAsync("multi", ("docs", multi, SourceKind.Documentation));

        foreach (var relevant in queries.SelectMany(q => q.Relevant).Distinct())
        {
            var (project, path) = Split(relevant);
            var root = project switch { "efcore" => efcoreCopy, "multi" => multi, "legacy" => Path.Combine(sources, "legacy-docs"), _ => Path.Combine(sources, "shop-system") };
            Assert.True(File.Exists(Path.Combine(root, path)), $"Relevant document {relevant} is missing (wrong efcore checkout?).");
        }

        var watch = Stopwatch.StartNew();
        long embedded = 0;
        foreach (var project in new[] { "efcore", "legacy", "shop", "multi" })
        {
            var run = await env.IndexAsync(project);
            Assert.True(run.Status == IndexRunStatus.Succeeded, $"{project}: {run.Status} {run.Summary} {run.Error}");
            embedded += run.ChunksEmbedded;
        }
        var provider = await env.Services.GetRequiredService<IEmbeddingService>().GetProviderForProjectAsync("efcore", CancellationToken.None);
        var execution = (provider as Infrastructure.Embeddings.OnnxEmbeddingProvider)?.ExecutionStatus ?? "?";
        var lines = new List<string> { $"{Path.GetFileName(modelDir)} on {execution}: indexed and embedded {embedded} chunks in {watch.Elapsed.TotalSeconds:n1} s" };

        var report = new List<object>();
        var measured = new Dictionary<string, Metrics>();
        foreach (var mode in new[] { SearchModes.Semantic, SearchModes.Hybrid })
        {
            var groups = new SortedDictionary<string, (int N, int Hits, double ReciprocalRanks)>(StringComparer.Ordinal);
            foreach (var query in queries)
            {
                var result = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                    new SearchRequest { Query = query.Query, Mode = mode, PageSize = 10 }, CancellationToken.None));
                Assert.Equal(mode, result.ModeUsed);
                var top = result.Results.Take(10).Select(r => $"{r.ProjectId}:{r.Path.Replace('\\', '/')}").ToList();
                var rank = top.FindIndex(t => query.Relevant.Contains(t, StringComparer.OrdinalIgnoreCase)) + 1;
                foreach (var group in new[] { "all", query.Lang })
                {
                    var current = groups.GetValueOrDefault(group);
                    groups[group] = (current.N + 1, current.Hits + (rank > 0 ? 1 : 0), current.ReciprocalRanks + (rank > 0 ? 1.0 / rank : 0));
                }
                report.Add(new { mode, query.Id, query.Lang, rank, top = top.Take(3) });
            }
            foreach (var (group, value) in groups)
                lines.Add($"{mode,-8} {group,-3} n={value.N,3}  Recall@10 {100.0 * value.Hits / value.N,6:n2}%  MRR@10 {value.ReciprocalRanks / value.N:0.0000}");
            var all = groups["all"];
            measured[mode] = new Metrics((double)all.Hits / all.N, all.ReciprocalRanks / all.N);
        }

        foreach (var line in lines) TestContext.Current.SendDiagnosticMessage(line);
        var reportPath = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT");
        if (!string.IsNullOrWhiteSpace(reportPath))
            await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(new { model = Path.GetFileName(modelDir), summary = lines, measured, report }, Json), TestContext.Current.CancellationToken);

        foreach (var (mode, expected) in baseline)
        {
            var actual = measured[mode];
            Assert.True(actual.Recall >= expected.Recall - 0.01,
                $"{mode}: Recall@10 {actual.Recall:P2} is more than one point below the baseline {expected.Recall:P2}.\n{string.Join('\n', lines)}");
            Assert.True(actual.Mrr >= expected.Mrr - 0.01,
                $"{mode}: MRR@10 {actual.Mrr:0.0000} is more than 0.01 below the baseline {expected.Mrr:0.0000}.\n{string.Join('\n', lines)}");
        }
    }

    private static (string Project, string Path) Split(string relevant)
    {
        var separator = relevant.IndexOf(':', StringComparison.Ordinal);
        return (relevant[..separator], relevant[(separator + 1)..]);
    }

    private static string CopyEfCoreSubset(string efcore, string target)
    {
        var files = Directory.EnumerateFiles(Path.Combine(efcore, "docs"), "*", SearchOption.AllDirectories)
            .Concat(EfCoreProjects.SelectMany(p => Directory.EnumerateFiles(Path.Combine(efcore, "src", p), "*", SearchOption.AllDirectories)))
            .Append(Path.Combine(efcore, "README.md"));
        foreach (var file in files)
        {
            var destination = Path.Combine(target, Path.GetRelativePath(efcore, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, true);
        }
        return target;
    }

    private sealed record EvalQuery(string Id, string Query, string Lang, List<string> Relevant);

    private sealed record Metrics(double Recall, double Mrr);
}
