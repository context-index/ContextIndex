using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Sqlite;

/// <summary>
/// Keyword ranking across several SQLite project databases: FTS5 computes BM25 with the statistics of its own database, so the
/// hits of a small and a large project are re-scored with corpus-wide IDF before they are merged (regression of the per-project
/// databases: hybrid MRR@10 of the retrieval-quality gate fell from 0.6874 to 0.6683 because small projects' best matches lost
/// against weak matches of a large one).
/// </summary>
public sealed class FederatedKeywordRankingTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string directory = TestPaths.NewTempDirectory("ci-fts-corpus-");
    private static readonly string[] Filler =
        ["alpha", "beta", "gamma", "delta", "epsilon", "zeta", "theta", "kappa", "lambda", "sigma", "omega", "rho", "tau", "phi", "chi", "psi"];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        TestPaths.TryDeleteDirectory(directory);
        return ValueTask.CompletedTask;
    }

    private async Task<SqliteKnowledgeStore> StoreAsync(string name)
    {
        var store = new SqliteKnowledgeStore(new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, name + ".db") }.ToString());
        await store.InitializeAsync(Ct);
        return store;
    }

    /// <summary>Chunks of exactly eight tokens: every database has the same average chunk length, so corpus-wide BM25 is exact.</summary>
    private static List<string> SmallCorpus() =>
        Enumerable.Range(0, 6).Select(i => $"inventory reorder level {Filler[i]} {Filler[i + 1]} {Filler[i + 2]} {Filler[i + 3]} {Filler[i + 4]}").ToList();

    private static List<string> LargeCorpus()
    {
        var random = new Random(7);
        var texts = Enumerable.Range(0, 300).Select(_ => string.Join(' ', Enumerable.Range(0, 8).Select(_ => Filler[random.Next(Filler.Length)]))).ToList();
        for (var i = 0; i < 3; i++) texts[i * 50] = $"inventory {Filler[i]} {Filler[i + 1]} {Filler[i + 2]} {Filler[i + 3]} {Filler[i + 4]} {Filler[i + 5]} {Filler[i + 6]}";
        return texts;
    }

    private static async Task WriteAsync(SqliteKnowledgeStore store, string project, IReadOnlyList<string> texts)
    {
        var source = Guid.NewGuid();
        for (var i = 0; i < texts.Count; i++)
        {
            await store.UpsertDocumentAsync(new DocumentWrite
            {
                ProjectId = project, SourceId = source, SourceName = "docs", Path = $"{project}/{i:D3}.md", DocumentKey = $"doc:{project}/{i}", Title = $"{i}",
                Kind = "markdown", Content = texts[i], ContentHash = $"{project}-{i}", SizeBytes = texts[i].Length, LineCount = 1, AnalyzerFingerprint = "fp",
                Chunks = [new ChunkWrite(0, 1, 1, texts[i], texts[i], $"{project}-hash-{i}", "", 8)],
                Entities = [], Relations = [], Sections = [],
            }, Ct);
        }
    }

    private static async Task<List<string>> TextsAsync(SqliteKnowledgeStore store, IEnumerable<ChunkScore> hits)
    {
        var ids = hits.Select(h => h.ChunkId).ToList();
        var chunks = (await store.GetChunksAsync(ids, Ct)).ToDictionary(c => c.Id, c => c.Text);
        return ids.Select(id => chunks[id]).ToList();
    }

    [Fact]
    public async Task Term_statistics_reproduce_the_database_score_and_corpus_wide_scores_equal_one_shared_index()
    {
        await using var small = await StoreAsync("small");
        await using var large = await StoreAsync("large");
        await using var combined = await StoreAsync("combined");
        await WriteAsync(small, "small", SmallCorpus());
        await WriteAsync(large, "large", LargeCorpus());
        await WriteAsync(combined, "small", SmallCorpus());
        await WriteAsync(combined, "large", LargeCorpus());
        const string query = "inventory reorder level";

        var smallResult = await small.KeywordSearchWithCorpusStatisticsAsync(new KeywordSearchRequest(query, new KnowledgeFilter { ProjectIds = ["small"] }, 20), Ct);
        var largeResult = await large.KeywordSearchWithCorpusStatisticsAsync(new KeywordSearchRequest(query, new KnowledgeFilter { ProjectIds = ["large"] }, 20), Ct);
        Assert.Equal(6, smallResult.Rows);
        Assert.Equal(300, largeResult.Rows);
        Assert.Equal([6L, 6, 6], smallResult.TermRows);
        Assert.Equal(3, largeResult.TermRows[0]);
        // The term statistics decompose the database's own BM25 exactly.
        foreach (var result in new[] { smallResult, largeResult })
            foreach (var hit in result.Hits)
            {
                var local = hit.TermWeights.Select((w, t) => w * KeywordCorpusResult.Bm25Idf(result.Rows, result.TermRows[t])).Sum();
                Assert.Equal(hit.Hit.Score, local, 1e-9);
            }

        // Before: raw scores of both databases merged. The small project's terms occur in all of its chunks (IDF ≈ 0 there), so
        // the large project's single-term matches came first although every small-project chunk matches all three terms.
        var raw = KnowledgeStoreRouter.Merge([("sqlite", smallResult.Hits.Select(h => h.Hit).ToList()), ("sqlite", Offset(largeResult.Hits.Select(h => h.Hit)))], 20);
        Assert.StartsWith("inventory alpha", (await TextsAsync(large, [Unoffset(raw[0])])).Single());

        // After: corpus-wide IDF, the same order and scores as one index over both corpora.
        var rescored = KnowledgeStoreRouter.RescoreWithCorpusStatistics([smallResult, largeResult]);
        var merged = KnowledgeStoreRouter.Merge([("sqlite", rescored[0]), ("sqlite", Offset(rescored[1]))], 20);
        var mergedTexts = new List<string>();
        foreach (var hit in merged)
            mergedTexts.Add((await TextsAsync(hit.ChunkId >= OffsetBase ? large : small, [Unoffset(hit)])).Single());
        var shared = await combined.KeywordSearchAsync(new KeywordSearchRequest(query, new KnowledgeFilter { ProjectIds = ["small", "large"] }, 20), Ct);
        Assert.Equal(await TextsAsync(combined, shared), mergedTexts);
        Assert.Equal(shared.Select(h => h.Score), merged.Select(h => h.Score), (a, b) => Math.Abs(a - b) < 1e-9);
        Assert.All(mergedTexts.Take(6), t => Assert.StartsWith("inventory reorder level", t));
    }

    [Fact]
    public async Task Statistics_of_a_query_without_matches_or_terms_are_empty()
    {
        await using var store = await StoreAsync("empty");
        await WriteAsync(store, "p", SmallCorpus());
        var none = await store.KeywordSearchWithCorpusStatisticsAsync(new KeywordSearchRequest("nothingmatches", new KnowledgeFilter { ProjectIds = ["p"] }, 10), Ct);
        Assert.Empty(none.Hits);
        Assert.Equal([0L], none.TermRows);
        Assert.Same(KeywordCorpusResult.Empty, await store.KeywordSearchWithCorpusStatisticsAsync(new KeywordSearchRequest("!! *", new KnowledgeFilter { ProjectIds = ["p"] }, 10), Ct));
        Assert.Empty(KnowledgeStoreRouter.RescoreWithCorpusStatistics([]));
    }

    /// <summary>Through the search service: two projects, each in its own SQLite database, searched together.</summary>
    [Fact]
    public async Task Cross_project_keyword_search_ranks_the_small_projects_full_matches_first()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var smallFolder = Path.Combine(env.Root, "sources", "small");
        var largeFolder = Path.Combine(env.Root, "sources", "large");
        Directory.CreateDirectory(smallFolder);
        Directory.CreateDirectory(largeFolder);
        var smallTexts = SmallCorpus();
        for (var i = 0; i < smallTexts.Count; i++) await File.WriteAllTextAsync(Path.Combine(smallFolder, $"s{i}.md"), smallTexts[i], Ct);
        var largeTexts = LargeCorpus();
        for (var i = 0; i < largeTexts.Count; i++) await File.WriteAllTextAsync(Path.Combine(largeFolder, $"l{i:D3}.md"), largeTexts[i], Ct);
        await env.CreateProjectAsync("small", ("docs", smallFolder, SourceKind.Documentation));
        await env.CreateProjectAsync("large", ("docs", largeFolder, SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("small")).Status);
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("large")).Status);

        var result = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "inventory reorder level", Mode = SearchModes.Keyword, Projects = ["small", "large"], PageSize = 10 }, CancellationToken.None));
        Assert.Equal(["sqlite"], result.Results.Select(r => r.Storage).Distinct());
        Assert.All(result.Results.Take(6), r => Assert.Equal("small", r.ProjectId));
        Assert.Contains(result.Results, r => r.ProjectId == "large");
    }

    private const long OffsetBase = 1_000_000;

    /// <summary>Gives the second database's ids a distinct range (the router does this with storage slots).</summary>
    private static List<ChunkScore> Offset(IEnumerable<ChunkScore> hits) =>
        hits.Select(h => h with { ChunkId = h.ChunkId + OffsetBase, DocumentId = h.DocumentId + OffsetBase }).ToList();

    private static ChunkScore Unoffset(ChunkScore hit) =>
        hit.ChunkId >= OffsetBase ? hit with { ChunkId = hit.ChunkId - OffsetBase, DocumentId = hit.DocumentId - OffsetBase } : hit;
}
