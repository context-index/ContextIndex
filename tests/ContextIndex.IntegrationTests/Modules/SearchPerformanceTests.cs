// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Modules;

/// <summary>
/// A synthetic corpus written straight into the knowledge store (no analyzers): documents with chunks drawn from a skewed
/// vocabulary (common words match most chunks, rare ones a few), one class entity per document with relations to other
/// documents, and hash embeddings for every chunk.
/// </summary>
internal sealed class SyntheticCorpus
{
    public const string Project = "perf";

    public static async Task<IReadOnlyList<long>> WriteAsync(TestEnvironment env, int documents, int chunksPerDocument, string projectId = Project,
        Func<int, string>? branch = null)
    {
        var sourceFolder = Path.Combine(env.Root, "sources", projectId);
        Directory.CreateDirectory(sourceFolder);
        await env.CreateProjectAsync(projectId, ("docs", sourceFolder, SourceKind.Documentation));
        var writer = env.Services.GetRequiredService<IKnowledgeIndexWriter>();
        var provider = (await env.Services.GetRequiredService<IEmbeddingService>().GetProviderForProjectAsync(projectId, CancellationToken.None))!;
        var random = new Random(1234 + projectId.Length);
        var sourceId = Guid.NewGuid();
        var ids = new List<long>();
        var embeddings = new List<(string, float[])>();
        for (var d = 0; d < documents; d++)
        {
            var chunks = new List<ChunkWrite>();
            var content = new StringBuilder();
            for (var c = 0; c < chunksPerDocument; c++)
            {
                var words = Enumerable.Range(0, 40).Select(_ => Word(random)).ToList();
                if (c == 0) words.Add($"Service{d}");
                var text = string.Join(' ', words);
                var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(projectId + "/" + d + "/" + c + "/" + text)));
                chunks.Add(new ChunkWrite(c, c * 3 + 1, c * 3 + 3, text, text, hash, $"Doc {d} > Part {c}", 60));
                content.AppendLine(text);
            }
            var key = $"type:{projectId}.Service{d}";
            var id = await writer.UpsertDocumentAsync(new DocumentWrite
            {
                ProjectId = projectId, SourceId = sourceId, SourceName = "docs", Path = $"area{d % 10}/doc{d:D4}.md", DocumentKey = $"doc:{projectId}/{d}",
                Title = $"Document {d}", Kind = d % 5 == 0 ? "markdown" : "text", Content = content.ToString(), ContentHash = $"c{d}", LineCount = chunksPerDocument * 3,
                GitBranch = branch?.Invoke(d) ?? "main", AnalyzerFingerprint = "synthetic", Chunks = chunks,
                Entities = [new ExtractedEntity { Key = key, Kind = EntityKinds.Class, Name = $"Service{d}", StartLine = 1, EndLine = 3 }],
                Relations = Enumerable.Range(1, 8).Select(i => new ExtractedRelation
                {
                    FromKey = key, ToKey = $"type:{projectId}.Service{(d + i * 7) % documents}", Kind = RelationKinds.References, Line = i,
                }).ToList(),
            }, CancellationToken.None);
            ids.Add(id);
            var vectors = await provider.EmbedAsync(chunks.Select(c => c.Text).ToList(), EmbeddingPurpose.Passage, CancellationToken.None);
            embeddings.AddRange(chunks.Select((c, i) => (c.TextHash, vectors[i])));
        }
        foreach (var batch in embeddings.Chunk(500))
            await writer.StoreEmbeddingsAsync(projectId, provider.ModelKey, provider.Dimensions, batch, CancellationToken.None);
        return ids;
    }

    /// <summary>Zipf-like: "common0".."common9" appear in most chunks, "termNNNN" spread over 3000 rare words.</summary>
    private static string Word(Random random) =>
        random.NextDouble() < 0.3 ? "common" + random.Next(10) : "term" + (int)Math.Pow(3000, random.NextDouble());
}

/// <summary>Store-level behaviour of the SQLite search optimisations (windowed keyword ranking, cached filter sets).</summary>
public sealed class SqliteSearchOptimizationTests
{
    private static KnowledgeFilter Filter(params string[] projects) => new() { ProjectIds = projects };

    [Fact]
    public async Task Windowed_keyword_ranking_matches_the_exact_ranking_and_falls_back_for_selective_filters()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await SyntheticCorpus.WriteAsync(env, documents: 60, chunksPerDocument: 10);
        // A second project whose chunks also match, but rank lower (one occurrence among many other words).
        await SyntheticCorpus.WriteAsync(env, documents: 5, chunksPerDocument: 2, projectId: "small");
        var reader = env.Services.GetRequiredService<IKnowledgeIndexReader>();

        // Small limit (windowed) == prefix of a limit whose window covers every match (exact).
        var top = await reader.KeywordSearchAsync(new KeywordSearchRequest("common3 common7", Filter(SyntheticCorpus.Project), 10), CancellationToken.None);
        var all = await reader.KeywordSearchAsync(new KeywordSearchRequest("common3 common7", Filter(SyntheticCorpus.Project), 2000), CancellationToken.None);
        Assert.Equal(10, top.Count);
        Assert.True(all.Count > 100);
        Assert.Equal(all.Take(10).Select(r => r.ChunkId), top.Select(r => r.ChunkId));
        Assert.True(all.Zip(all.Skip(1)).All(p => p.First.Score >= p.Second.Score));

        // Both projects requested, but the filter keeps only the low-ranked one: the window holds no passing rows,
        // so the exact query must still return every matching chunk of "small".
        var small = await reader.KeywordSearchAsync(new KeywordSearchRequest("common3 common7", Filter("small"), 10), CancellationToken.None);
        var smallChunks = await reader.KeywordSearchAsync(new KeywordSearchRequest("common3 common7", Filter("small"), 2000), CancellationToken.None);
        Assert.NotEmpty(small);
        Assert.Equal(Math.Min(10, smallChunks.Count), small.Count);
        var documents = await reader.GetDocumentsAsync(small.Select(s => s.DocumentId).Distinct().ToList(), CancellationToken.None);
        Assert.All(documents, d => Assert.Equal("small", d.ProjectId));
    }

    [Fact]
    public async Task Cached_vector_filter_sets_follow_every_write_that_changes_filter_attributes()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var ids = await SyntheticCorpus.WriteAsync(env, documents: 20, chunksPerDocument: 3);
        var reader = env.Services.GetRequiredService<IKnowledgeIndexReader>();
        var writer = env.Services.GetRequiredService<IKnowledgeIndexWriter>();
        var provider = (await env.Services.GetRequiredService<IEmbeddingService>().GetProviderForProjectAsync(SyntheticCorpus.Project, CancellationToken.None))!;
        var vector = (await provider.EmbedAsync(["common1 Service3 term17"], EmbeddingPurpose.Query, CancellationToken.None))[0];

        async Task<HashSet<long>> Documents(KnowledgeFilter filter) =>
            (await reader.VectorSearchAsync(new VectorSearchRequest(provider.ModelKey, vector, filter, 500), CancellationToken.None))
            .Select(r => r.DocumentId).ToHashSet();

        var main = Filter(SyntheticCorpus.Project) with { Branch = "main" };
        Assert.Contains(ids[3], await Documents(main));
        Assert.Contains(ids[3], await Documents(main)); // served from the cache

        // Revision-only update (branch switch) must invalidate the cached set.
        await writer.UpdateDocumentRevisionAsync(ids[3], null, null, "feature", "abc", uncommitted: true, CancellationToken.None);
        Assert.DoesNotContain(ids[3], await Documents(main));
        Assert.Contains(ids[3], await Documents(main with { Branch = "feature" }));
        Assert.DoesNotContain(ids[3], await Documents(Filter(SyntheticCorpus.Project) with { CommittedOnly = true }));

        // Deletion and re-creation.
        await writer.DeleteDocumentsAsync([ids[4]], CancellationToken.None);
        Assert.DoesNotContain(ids[4], await Documents(main));
        var added = await SyntheticCorpus.WriteAsync(env, documents: 2, chunksPerDocument: 2, projectId: "later");
        var later = await Documents(Filter(SyntheticCorpus.Project, "later"));
        Assert.Contains(added[0], later);
        Assert.Contains(ids[5], later);
        // Another project's documents never leak into a filter without it.
        Assert.DoesNotContain(added[0], await Documents(main));
    }
}

/// <summary>
/// Performance smoke test: a few thousand chunks with hash embeddings. Bounds are generous (an order of magnitude above
/// typical timings) so the test only catches gross regressions such as per-request reloads, full-table scans per result or
/// serialized searches. Excluded with <c>--filter-not-trait "Category=Performance"</c> when needed. Runs in a
/// non-parallel collection: other test classes must not compete for the CPUs while timings are taken.
/// </summary>
[Trait("Category", "Performance")]
[Collection(PerformanceCollection.Name)]
public sealed class SearchPerformanceSmokeTests
{
    private static readonly string[] Queries =
    [
        "common1 common2", "term42 common5", "term2999", "Service17 references", "how does Service5 use term7", "common0",
        "term123 term1234 term512", "Service42", "zzz-no-match",
    ];

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Searches_stay_fast_and_run_in_parallel(TestDatabase database)
    {
        var overlap = new ConcurrentVectorSearchProbe();
        await using var env = await TestEnvironment.CreateAsync(database: database,
            configureServices: services => services.AddSingleton<IVectorSearchDispatcher>(overlap));
        await SyntheticCorpus.WriteAsync(env, documents: 250, chunksPerDocument: 16); // 4,000 chunks, 2,000 relations
        var requests = Queries.SelectMany(q => new[] { SearchModes.Hybrid, SearchModes.Keyword, SearchModes.Semantic }
            .Select(m => new SearchRequest { Query = q, Mode = m, Projects = [SyntheticCorpus.Project], PageSize = 10 })).ToList();

        async Task<(SearchResponse Response, double Ms)> RunAsync(SearchRequest request)
        {
            using var scope = env.Services.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<SearchService>();
            var stopwatch = Stopwatch.StartNew();
            var response = await service.SearchAsync(TestEnvironment.Admin, request, CancellationToken.None);
            return (response, stopwatch.Elapsed.TotalMilliseconds);
        }

        foreach (var request in requests) await RunAsync(request); // warm-up: caches, JIT, connection pools

        var sequentialResults = new List<(SearchResponse Response, double Ms)>();
        foreach (var request in requests) sequentialResults.Add(await RunAsync(request));
        var median = sequentialResults.Select(r => r.Ms).Order().ElementAt(sequentialResults.Count / 2);
        Assert.True(median < 250, $"Median search took {median:n0} ms (expected well below 250 ms).");
        Assert.True(sequentialResults.Max(r => r.Ms) < 3000, $"Slowest search took {sequentialResults.Max(r => r.Ms):n0} ms.");
        Assert.Contains(sequentialResults, r => r.Response.Results.Count == 10 && r.Response.ModeUsed == SearchModes.Hybrid);
        Assert.Contains(sequentialResults, r => r.Response.RelatedEntities.Count > 0);

        // Two independent requests must reach vector retrieval before either can finish. Measuring a
        // speedup cannot distinguish serialization from CPU contention on a shared runner.
        overlap.Enabled = true;
        var results = new (SearchResponse Response, double Ms)[requests.Count];
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8),
            CancellationToken = TestContext.Current.CancellationToken,
        };
        var parallel = Parallel.ForEachAsync(Enumerable.Range(0, requests.Count), options,
            async (i, _) => results[i] = await RunAsync(requests[i]));
        try
        {
            await overlap.BothEntered.Task.WaitAsync(TimeSpan.FromSeconds(30), options.CancellationToken);
        }
        finally
        {
            overlap.Release.TrySetResult();
            await parallel;
        }
        for (var i = 0; i < requests.Count; i++)
        {
            Assert.Equal(sequentialResults[i].Response.Results.Select(r => r.ChunkId), results[i].Response.Results.Select(r => r.ChunkId));
            Assert.Equal(sequentialResults[i].Response.RelatedEntities.Select(r => r.Key), results[i].Response.RelatedEntities.Select(r => r.Key));
        }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PerformanceCollection
{
    public const string Name = "Performance (not parallel)";
}
