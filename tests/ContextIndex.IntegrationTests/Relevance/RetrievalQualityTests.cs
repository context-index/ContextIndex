// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Embeddings;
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
    [Fact]
    public async Task Recall_and_MRR_stay_within_one_point_of_the_baseline()
    {
        var modelDir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        var efcore = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EFCORE_DIR");
        Assert.SkipWhen(modelDir is null || !File.Exists(Path.Combine(modelDir, "model.onnx")) || !File.Exists(Path.Combine(modelDir, "tokenizer.json")),
            "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        RetrievalEvaluation.RequireEfCore(efcore);

        var result = await RetrievalEvaluation.RunAsync(efcore!, Path.GetDirectoryName(modelDir!)!, profile => profile.Model = Path.GetFileName(modelDir!), throughputSample: 0);
        foreach (var line in result.Lines) TestContext.Current.SendDiagnosticMessage(line);
        var reportPath = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT");
        if (!string.IsNullOrWhiteSpace(reportPath))
            await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(new { model = Path.GetFileName(modelDir), summary = result.Lines, result.Measured, result.Report }, RetrievalEvaluation.Json),
                TestContext.Current.CancellationToken);

        var data = Path.Combine(AppContext.BaseDirectory, "TestData", "retrieval-eval");
        var baseline = JsonSerializer.Deserialize<Dictionary<string, RetrievalEvaluation.Metrics>>(File.ReadAllText(Path.Combine(data, "baseline.json")), RetrievalEvaluation.Json)!;
        foreach (var (mode, expected) in baseline)
        {
            var actual = result.Measured[mode];
            Assert.True(actual.Recall >= expected.Recall - 0.01,
                $"{mode}: Recall@10 {actual.Recall:P2} is more than one point below the baseline {expected.Recall:P2}.\n{string.Join('\n', result.Lines)}");
            Assert.True(actual.Mrr >= expected.Mrr - 0.01,
                $"{mode}: MRR@10 {actual.Mrr:0.0000} is more than 0.01 below the baseline {expected.Mrr:0.0000}.\n{string.Join('\n', result.Lines)}");
        }
    }
}

/// <summary>
/// The retrieval-quality evaluation with the projects in PostgreSQL + pgvector project databases (measurement against the SQLite
/// baseline: keyword ranking and approximate HNSW vector search differ by engine). Opt-in: <c>CONTEXTINDEX_TEST_EVAL_POSTGRES=1</c>
/// plus the variables of <see cref="RetrievalQualityTests"/> and <c>CONTEXTINDEX_TEST_POSTGRES</c>; the per-query report goes to
/// <c>CONTEXTINDEX_TEST_EVAL_REPORT</c> when set.
/// </summary>
public sealed class PostgresRetrievalQualityTests
{
    [Fact]
    public async Task Recall_and_MRR_on_PostgreSQL_stay_close_to_the_SQLite_baseline()
    {
        var modelDir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        var efcore = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EFCORE_DIR");
        Assert.SkipWhen(Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_POSTGRES") != "1" || modelDir is null,
            "Set CONTEXTINDEX_TEST_EVAL_POSTGRES=1 and CONTEXTINDEX_TEST_MODEL_DIR to measure retrieval quality on PostgreSQL.");
        Assert.SkipWhen(!PostgreSql.PostgresTestDatabase.IsConfigured, PostgreSql.PostgresTestDatabase.SkipReason);
        RetrievalEvaluation.RequireEfCore(efcore);

        var result = await RetrievalEvaluation.RunAsync(efcore!, Path.GetDirectoryName(modelDir!)!, profile => profile.Model = Path.GetFileName(modelDir!),
            throughputSample: 0, postgres: true);
        foreach (var line in result.Lines) TestContext.Current.SendDiagnosticMessage("postgresql: " + line);
        var reportPath = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT");
        if (!string.IsNullOrWhiteSpace(reportPath))
            await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(new { storage = "postgresql", summary = result.Lines, result.Measured, result.Report }, RetrievalEvaluation.Json),
                TestContext.Current.CancellationToken);
        var data = Path.Combine(AppContext.BaseDirectory, "TestData", "retrieval-eval");
        var baseline = JsonSerializer.Deserialize<Dictionary<string, RetrievalEvaluation.Metrics>>(File.ReadAllText(Path.Combine(data, "baseline.json")), RetrievalEvaluation.Json)!;
        foreach (var (mode, expected) in baseline)
        {
            var actual = result.Measured[mode];
            Assert.True(actual.Recall >= expected.Recall - PostgresRecallTolerance && actual.Mrr >= expected.Mrr - PostgresMrrTolerance,
                $"{mode} on PostgreSQL: Recall@10 {actual.Recall:P2} / MRR@10 {actual.Mrr:0.0000} vs SQLite baseline {expected.Recall:P2} / {expected.Mrr:0.0000}.\n{string.Join('\n', result.Lines)}");
        }
    }

    /// <summary>
    /// Measured with knowledge schema version 1, when PostgreSQL ranked keywords with IDF-weighted ts_rank (an approximation of FTS5's
    /// BM25): semantic equal to SQLite (Recall@10 91.9 %, MRR@10 0.68), hybrid Recall@10 94.6 % / MRR@10 0.63 against 95.5 % / 0.69 on
    /// SQLite (docs/DATABASE.md). Since version 2 keyword ranking equals SQLite's (KeywordSearchParityTests); HNSW vector search remains
    /// the difference. The bounds keep the gap from growing (ts_rank_cd over all terms scored hybrid far lower).
    /// </summary>
    private const double PostgresRecallTolerance = 0.03, PostgresMrrTolerance = 0.07;
}

/// <summary>
/// Compares catalog models on the retrieval-quality evaluation set (same corpus and queries as <see cref="RetrievalQualityTests"/>):
/// Recall@10 / MRR@10 in semantic and hybrid mode, per query language and for code and documentation targets, and the
/// passage throughput of the built-in ONNX provider on a fixed sample of 2,000 corpus chunks (CPU). Each model runs with its
/// catalog preset (prefixes, pooling, input tokens). Only runs when <c>CONTEXTINDEX_TEST_COMPARE_MODELS</c> lists catalog model ids
/// (comma-separated, measured one after the other; a single id measures one model), <c>CONTEXTINDEX_TEST_MODELS_ROOT</c> contains
/// them and <c>CONTEXTINDEX_TEST_EFCORE_DIR</c> is set; writes one JSON report per model (<c>eval-&lt;id&gt;.json</c>) and appends
/// throughput lines to <c>throughput.txt</c> in <c>CONTEXTINDEX_TEST_EVAL_REPORT_DIR</c> (default: the temporary directory).
/// Measurement only, no thresholds: the numbers are documented in docs/EMBEDDINGS.md. Run each test method on its own (and
/// nothing else CPU-heavy at the same time) for meaningful throughput numbers.
/// </summary>
public sealed class EmbeddingModelComparisonTests
{
    [Fact]
    public async Task Measure_retrieval_quality_of_catalog_models()
    {
        var list = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_COMPARE_MODELS");
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        var efcore = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EFCORE_DIR");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(list) || root is null, "Set CONTEXTINDEX_TEST_COMPARE_MODELS and CONTEXTINDEX_TEST_MODELS_ROOT to compare catalog models.");
        RetrievalEvaluation.RequireEfCore(efcore);
        var reports = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT_DIR") is { Length: > 0 } dir ? dir : Path.GetTempPath();
        Directory.CreateDirectory(reports);
        foreach (var id in list!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var model = ModelCatalog.Find(id) ?? throw new ArgumentException($"Unknown catalog model '{id}'.");
            Assert.True(model.Files.All(f => File.Exists(Path.Combine(root!, id, f.LocalName))), $"{id} is not installed in {root}.");
            var preset = ModelCatalog.CreateProfile(model, "compare", id);
            var result = await RetrievalEvaluation.RunAsync(efcore!, root!, profile =>
            {
                profile.Model = preset.Model;
                profile.Dimensions = preset.Dimensions;
                profile.MaxInputTokens = preset.MaxInputTokens;
                profile.QueryPrefix = preset.QueryPrefix;
                profile.PassagePrefix = preset.PassagePrefix;
                profile.Revision = preset.Revision;
            }, throughputSample: 0);
            foreach (var line in result.Lines) TestContext.Current.SendDiagnosticMessage($"{id}: {line}");
            await File.WriteAllTextAsync(Path.Combine(reports, $"eval-{id}.json"),
                JsonSerializer.Serialize(new { model = id, variant = model.Variant, summary = result.Lines, result.Measured, result.Groups, result.Report }, RetrievalEvaluation.Json),
                TestContext.Current.CancellationToken);
            Assert.True(result.Measured[SearchModes.Hybrid].Recall > 0.5, $"{id}: implausible hybrid recall.");
        }
    }

    [Fact]
    public async Task Measure_passage_throughput_of_catalog_models()
    {
        var list = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_COMPARE_MODELS");
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        var efcore = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EFCORE_DIR");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(list) || root is null, "Set CONTEXTINDEX_TEST_COMPARE_MODELS and CONTEXTINDEX_TEST_MODELS_ROOT to compare catalog models.");
        RetrievalEvaluation.RequireEfCore(efcore);
        var sample = await RetrievalEvaluation.CorpusSampleAsync(efcore!, 2000);
        var lines = new List<string> { $"sample: {sample.Count} chunks, {sample.Average(s => s.Length):n0} characters on average" };
        foreach (var id in list!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var model = ModelCatalog.Find(id) ?? throw new ArgumentException($"Unknown catalog model '{id}'.");
            using var provider = new OnnxEmbeddingProvider(ModelCatalog.CreateProfile(model, "throughput", id), root!, OnnxEmbeddingProvider.DefaultParallelism);
            var throughput = await RetrievalEvaluation.MeasureThroughputAsync(provider, sample);
            lines.Add($"{id,-32} {throughput.ChunksPerSecond,7:n1} chunks/s  ({throughput.Seconds:n1} s, {throughput.Parallelism} workers, {throughput.ProcessorCount} logical processors)");
            TestContext.Current.SendDiagnosticMessage(lines[^1]);
        }
        var reports = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT_DIR") is { Length: > 0 } dir ? dir : Path.GetTempPath();
        Directory.CreateDirectory(reports);
        await File.AppendAllLinesAsync(Path.Combine(reports, "throughput.txt"), lines, TestContext.Current.CancellationToken);
    }
}

/// <summary>Builds the evaluation corpus with a given model, indexes it and measures retrieval quality (and optionally throughput).</summary>
internal static class RetrievalEvaluation
{
    /// <summary>Projects of dotnet/efcore that form the evaluation corpus (with README.md and docs/).</summary>
    private static readonly string[] EfCoreProjects =
    [
        "dotnet-ef", "ef", "EFCore.Abstractions", "EFCore.Analyzers", "EFCore.Cosmos", "EFCore.Design", "EFCore.InMemory",
        "EFCore.Proxies", "EFCore.Relational", "EFCore.Sqlite.Core", "EFCore.Sqlite.NTS", "EFCore.SqlServer",
        "EFCore.SqlServer.HierarchyId", "EFCore.SqlServer.NTS", "Microsoft.Data.Sqlite.Core",
    ];

    public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public sealed record Metrics(double Recall, double Mrr);

    public sealed record Throughput(int Chunks, double Seconds, double ChunksPerSecond, int Parallelism, int ProcessorCount);

    public sealed record Result(List<string> Lines, Dictionary<string, Metrics> Measured, Dictionary<string, Dictionary<string, Metrics>> Groups,
        Throughput? Throughput, List<object> Report);

    public static void RequireEfCore(string? efcore) =>
        Assert.SkipWhen(efcore is null || !Directory.Exists(Path.Combine(efcore, "src", "EFCore.Relational")),
            "Set CONTEXTINDEX_TEST_EFCORE_DIR to a checkout of dotnet/efcore.");

    /// <param name="efcore">Checkout of dotnet/efcore.</param>
    /// <param name="modelsDirectory">Folder with one sub-folder per model.</param>
    /// <param name="configure">Adjusts the default profile (model, prefixes, dimensions).</param>
    /// <param name="throughputSample">Chunks of the corpus embedded again to measure passage throughput (0: skip).</param>
    /// <param name="postgres">Store the projects in PostgreSQL project databases (CONTEXTINDEX_TEST_POSTGRES) instead of SQLite.</param>
    public static async Task<Result> RunAsync(string efcore, string modelsDirectory, Action<EmbeddingProfile> configure, int throughputSample, bool postgres = false)
    {
        var data = Path.Combine(AppContext.BaseDirectory, "TestData", "retrieval-eval");
        var queries = JsonSerializer.Deserialize<List<EvalQuery>>(File.ReadAllText(Path.Combine(data, "queries.json")), Json)!;
        Assert.True(queries.Count >= 60);

        await using var env = await TestEnvironment.CreateAsync(fakeEmbeddings: false,
            configureServices: s => s.AddSingleton<IEmbeddingProviderFactory>(new MultilingualRelevanceTests.LocalModelFactory(modelsDirectory)));
        await env.WithScopeAsync(async sp =>
        {
            var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
            var profile = (await profiles.GetDefaultAsync())!;
            profile.Provider = MultilingualRelevanceTests.LocalModelFactory.Id;
            configure(profile);
            await profiles.SaveAsync(profile);
            return 0;
        });
        if (postgres) await Performance.MultiProjectBenchmark.UsePostgresProjectStorageAsync(env, PostgreSql.PostgresTestDatabase.ServerConnectionString!);
        try
        {
            return await EvaluateAsync(env, efcore, queries, throughputSample);
        }
        finally
        {
            if (postgres) await Performance.MultiProjectBenchmark.DropPostgresProjectDatabasesAsync(env);
        }
    }

    private static async Task<Result> EvaluateAsync(TestEnvironment env, string efcore, List<EvalQuery> queries, int throughputSample)
    {
        var sources = Path.Combine(env.Root, "sources");
        var efcoreCopy = CopyEfCoreSubset(efcore, Path.Combine(sources, "efcore"));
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
            Assert.True(run.EmbeddingsPending == 0, $"{project}: {run.EmbeddingsPending} chunks were not embedded ({run.Summary}).");
            embedded += run.ChunksEmbedded;
        }
        var provider = await env.Services.GetRequiredService<IEmbeddingService>().GetProviderForProjectAsync("efcore", CancellationToken.None);
        var execution = (provider as Infrastructure.Embeddings.OnnxEmbeddingProvider)?.ExecutionStatus ?? "?";
        var lines = new List<string> { $"{provider?.ModelKey} on {execution}: indexed and embedded {embedded} chunks in {watch.Elapsed.TotalSeconds:n1} s" };

        var report = new List<object>();
        var measured = new Dictionary<string, Metrics>();
        var groupsByMode = new Dictionary<string, Dictionary<string, Metrics>>();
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
                foreach (var group in new[] { "all", query.Lang, Target(query) })
                {
                    var current = groups.GetValueOrDefault(group);
                    groups[group] = (current.N + 1, current.Hits + (rank > 0 ? 1 : 0), current.ReciprocalRanks + (rank > 0 ? 1.0 / rank : 0));
                }
                report.Add(new { mode, query.Id, query.Lang, rank, top = top.Take(3) });
            }
            foreach (var (group, value) in groups)
                lines.Add($"{mode,-8} {group,-4} n={value.N,3}  Recall@10 {100.0 * value.Hits / value.N,6:n2}%  MRR@10 {value.ReciprocalRanks / value.N:0.0000}");
            groupsByMode[mode] = groups.ToDictionary(g => g.Key, g => new Metrics((double)g.Value.Hits / g.Value.N, g.Value.ReciprocalRanks / g.Value.N));
            measured[mode] = groupsByMode[mode]["all"];
        }

        Throughput? throughput = null;
        if (throughputSample > 0)
        {
            var work = await env.WithScopeAsync(sp => SampleAsync(sp, throughputSample));
            throughput = await MeasureThroughputAsync(provider!, work);
            lines.Add($"throughput {throughput.ChunksPerSecond:n1} chunks/s ({throughput.Chunks} chunks in {throughput.Seconds:n1} s, {throughput.Parallelism} workers, {throughput.ProcessorCount} logical processors)");
        }
        return new Result(lines, measured, groupsByMode, throughput, report);
    }

    /// <summary>A fixed sample of the efcore corpus chunks as embedded texts: the first <paramref name="count"/> by text hash (independent of the model).</summary>
    private static async Task<List<string>> SampleAsync(IServiceProvider services, int count)
    {
        var all = await services.GetRequiredService<IKnowledgeIndexWriter>().GetPendingEmbeddingsAsync("throughput:none", ["efcore"], 1_000_000, CancellationToken.None);
        return all.OrderBy(w => w.TextHash, StringComparer.Ordinal).Take(count).Select(w => w.Text).ToList();
    }

    /// <summary>Indexes the efcore part of the corpus with hash embeddings (fast) and returns the fixed chunk sample.</summary>
    public static async Task<List<string>> CorpusSampleAsync(string efcore, int count)
    {
        await using var env = await TestEnvironment.CreateAsync();
        var copy = CopyEfCoreSubset(efcore, Path.Combine(env.Root, "sources", "efcore"));
        await env.CreateProjectAsync("efcore", ("src", copy, SourceKind.Code));
        var run = await env.IndexAsync("efcore");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        return await env.WithScopeAsync(sp => SampleAsync(sp, count));
    }

    /// <summary>Embeds <paramref name="work"/> as passages in calls of the provider's preferred size, after one warm-up call.</summary>
    public static async Task<Throughput> MeasureThroughputAsync(IEmbeddingProvider provider, IReadOnlyList<string> work)
    {
        await provider.EmbedAsync(["warm-up"], EmbeddingPurpose.Passage, CancellationToken.None);
        var watch = Stopwatch.StartNew();
        foreach (var batch in work.Chunk(Math.Max(1, provider.PreferredBatchSize)))
            await provider.EmbedAsync(batch, EmbeddingPurpose.Passage, CancellationToken.None);
        watch.Stop();
        return new Throughput(work.Count, watch.Elapsed.TotalSeconds, work.Count / watch.Elapsed.TotalSeconds,
            OnnxEmbeddingProvider.DefaultParallelism, Environment.ProcessorCount);
    }

    /// <summary>"code" when every relevant document is source code, "doc" otherwise.</summary>
    private static string Target(EvalQuery query) =>
        query.Relevant.All(r => r.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || r.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)) ? "code" : "doc";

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
}

/// <summary>
/// Compares the in-memory vector precision of SQLite on the retrieval-quality evaluation set: float32 vectors against int8
/// vectors (per-vector scale) with float32 re-ranking of the candidates. Measurement with a check: Recall@10 and MRR@10 must
/// stay within one point (MRR: 0.01) of float32. Needs the same environment as <see cref="RetrievalQualityTests"/>
/// (<c>CONTEXTINDEX_TEST_MODEL_DIR</c>, <c>CONTEXTINDEX_TEST_EFCORE_DIR</c>) plus <c>CONTEXTINDEX_TEST_COMPARE_PRECISION=1</c>.
/// </summary>
[Collection(ContextIndex.IntegrationTests.Modules.PerformanceCollection.Name)]
public sealed class VectorPrecisionComparisonTests
{
    [Fact]
    public async Task Int8_vectors_with_float32_reranking_keep_retrieval_quality()
    {
        var modelDir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        var efcore = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EFCORE_DIR");
        Assert.SkipWhen(Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_COMPARE_PRECISION") != "1" || modelDir is null,
            "Set CONTEXTINDEX_TEST_COMPARE_PRECISION=1 and CONTEXTINDEX_TEST_MODEL_DIR to compare vector precisions.");
        RetrievalEvaluation.RequireEfCore(efcore);
        var measured = new Dictionary<string, Dictionary<string, RetrievalEvaluation.Metrics>>();
        try
        {
            foreach (var int8 in new[] { false, true })
            {
                ContextIndex.Infrastructure.Sqlite.SqliteVectorIndex.QuantizeInt8 = int8;
                var result = await RetrievalEvaluation.RunAsync(efcore!, Path.GetDirectoryName(modelDir!)!, profile => profile.Model = Path.GetFileName(modelDir!), throughputSample: 0);
                var name = int8 ? "int8+rerank" : "float32";
                foreach (var line in result.Lines) TestContext.Current.SendDiagnosticMessage($"{name}: {line}");
                measured[name] = result.Measured;
            }
        }
        finally
        {
            ContextIndex.Infrastructure.Sqlite.SqliteVectorIndex.QuantizeInt8 = true;
        }
        var summary = measured["float32"].Select(m => (Mode: m.Key, Exact: m.Value, Quantized: measured["int8+rerank"][m.Key]))
            .Select(m => $"{m.Mode}: float32 Recall@10 {m.Exact.Recall:P2} MRR@10 {m.Exact.Mrr:0.0000} | int8+rerank Recall@10 {m.Quantized.Recall:P2} MRR@10 {m.Quantized.Mrr:0.0000}")
            .ToList();
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT_DIR") is { Length: > 0 } reports)
        {
            Directory.CreateDirectory(reports);
            await File.WriteAllLinesAsync(Path.Combine(reports, "vector-precision.txt"), summary, TestContext.Current.CancellationToken);
        }
        foreach (var (mode, exact) in measured["float32"])
        {
            var quantized = measured["int8+rerank"][mode];
            TestContext.Current.SendDiagnosticMessage(summary.First(s => s.StartsWith(mode + ":", StringComparison.Ordinal)));
            Assert.True(quantized.Recall >= exact.Recall - 0.01, $"{mode}: Recall@10 {quantized.Recall:P2} vs float32 {exact.Recall:P2}.");
            Assert.True(quantized.Mrr >= exact.Mrr - 0.01, $"{mode}: MRR@10 {quantized.Mrr:0.0000} vs float32 {exact.Mrr:0.0000}.");
        }
    }
}
