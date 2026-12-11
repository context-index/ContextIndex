// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.IntegrationTests.Sqlite;
using Dapper;
using Microsoft.Data.Sqlite;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>Builders for the storage contract tests of the indexing pipeline (both providers).</summary>
internal static class PipelineStore
{
    public static string NewProject() => "p" + Guid.NewGuid().ToString("N")[..10];

    public static DocumentWrite Document(string project, Guid source, string path, IReadOnlyList<string> texts, long? existingId = null) => new()
    {
        ExistingId = existingId, ProjectId = project, SourceId = source, SourceName = "src", Path = path, DocumentKey = EntityKey.Document("src", path),
        Title = Path.GetFileName(path), Kind = "markdown", Content = string.Join("\n", texts), ContentHash = "c-" + path + texts.Count,
        AnalyzerFingerprint = "fp", Scope = KnowledgeScope.Approved,
        Chunks = texts.Select((t, i) => new ChunkWrite(i, i + 1, i + 1, t, t, "h-" + t, null, 10)).ToList(),
    };

    public static float[] Vector(int seed)
    {
        var v = new float[8];
        v[seed % 8] = 1;
        v[(seed / 8) % 8] += 0.5f;
        return v;
    }

    /// <summary>Walks a whole keyset pass and returns every page's items.</summary>
    public static async Task<(List<EmbeddingWorkPageItem> Items, int Pages)> PassAsync(IKnowledgeIndexWriter store, string modelKey, string project, int limit,
        IReadOnlyCollection<string>? excluded = null, Func<int, Task>? afterPage = null)
    {
        var items = new List<EmbeddingWorkPageItem>();
        long cursor = 0;
        var pages = 0;
        while (true)
        {
            var page = await store.GetPendingEmbeddingsPageAsync(new EmbeddingWorkQuery(modelKey, [project], cursor, limit, excluded), CancellationToken.None);
            pages++;
            Assert.True(page.Items.All(i => i.ChunkId > cursor), "a page only returns chunks after its cursor");
            items.AddRange(page.Items);
            cursor = page.NextAfterChunkId;
            if (afterPage is not null) await afterPage(pages);
            if (page.Exhausted) return (items, pages);
        }
    }
}

/// <summary>
/// The storage side of the indexing pipeline on SQLite: keyset pending fetch (every pending text once, linear, following chunks stored during
/// the pass, embedding scope exclusion), batched document writes (one transaction, ids in order, all or nothing), batched revision updates and
/// the checkpoint query.
/// </summary>
public sealed class SqlitePipelineStorageTests(SqliteTestDatabase database) : IClassFixture<SqliteTestDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Model = "test:model@1";

    [Fact]
    public async Task Keyset_pages_return_every_pending_text_once_and_skip_embedded_ones()
    {
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        var writes = Enumerable.Range(0, 30).Select(i => PipelineStore.Document(project, source, $"docs/d{i}.md", [$"text {i} a", $"text {i} b", "shared text"])).ToList();
        await store.UpsertDocumentsAsync(writes, Ct);
        // Every third document's texts already have vectors.
        await store.StoreEmbeddingsAsync(project, Model, 8, Enumerable.Range(0, 30).Where(i => i % 3 == 0)
            .SelectMany(i => new[] { ($"h-text {i} a", PipelineStore.Vector(i)), ($"h-text {i} b", PipelineStore.Vector(i + 1)) }).ToList(), Ct);

        var (items, pages) = await PipelineStore.PassAsync(store, Model, project, limit: 7);
        var expected = Enumerable.Range(0, 30).Where(i => i % 3 != 0).SelectMany(i => new[] { $"h-text {i} a", $"h-text {i} b" }).Append("h-shared text").ToHashSet();
        // A text shared by many chunks may appear once per page (the store dedups within a page; the stage dedups in flight): never a missing one.
        Assert.Equal(expected, items.Select(i => i.TextHash).ToHashSet());
        Assert.Equal(expected.Count, (int)await store.CountPendingEmbeddingsAsync(Model, [project], Ct));
        Assert.True(pages >= 7, $"{pages} pages");
        // A pass starts at the first pending chunk (the chunks of document 0 are embedded, so it is a chunk of document 1).
        var start = await store.GetPendingEmbeddingsStartAsync(new EmbeddingWorkQuery(Model, [project], 0, 1), Ct);
        Assert.Equal(items.Min(i => i.ChunkId), start.FirstPendingChunkId);
        Assert.True(start.MaxChunkId >= items.Max(i => i.ChunkId));
        Assert.Equal(items.Select(i => i.ChunkId).Order(), items.Select(i => i.ChunkId).OrderBy(i => i)); // id order
    }


    [Fact]
    public async Task A_pass_finds_chunks_stored_while_it_runs()
    {
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        await store.UpsertDocumentsAsync(Enumerable.Range(0, 5).Select(i => PipelineStore.Document(project, source, $"a{i}.md", [$"first {i}"])).ToList(), Ct);
        var added = 0;
        var (items, _) = await PipelineStore.PassAsync(store, Model, project, limit: 2, afterPage: async page =>
        {
            // The file stage stores more documents while the embedding stage pages through (overlap).
            if (page <= 3)
            {
                await store.UpsertDocumentsAsync([PipelineStore.Document(project, source, $"late{page}.md", [$"late {page}"])], Ct);
                added++;
            }
        });
        Assert.Equal(3, added);
        var hashes = items.Select(i => i.TextHash).ToHashSet();
        foreach (var i in Enumerable.Range(0, 5)) Assert.Contains($"h-first {i}", hashes);
        foreach (var page in Enumerable.Range(1, 3)) Assert.Contains($"h-late {page}", hashes);
    }

    [Fact]
    public async Task The_keyset_query_scans_the_rowid_range_not_the_whole_project()
    {
        await database.CreateStoreAsync();
        await using var connection = new SqliteConnection(database.ConnectionString);
        await connection.OpenAsync(Ct);
        var plan = string.Join("\n", (await connection.QueryAsync<(long Id, long Parent, long NotUsed, string Detail)>("""
            EXPLAIN QUERY PLAN SELECT c.id FROM kn_chunks AS c NOT INDEXED JOIN kn_documents d ON d.id = c.document_id
            WHERE c.id > 10 AND c.id <= 1000 AND c.project_id IN ('p') AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = 'm' AND e.text_hash = c.text_hash)
            ORDER BY c.id LIMIT 10
            """)).Select(r => r.Detail));
        Assert.Contains("rowid>? AND rowid<?", plan, StringComparison.Ordinal);
        Assert.DoesNotContain("TEMP B-TREE", plan, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Excluded_folders_are_skipped_and_counted_as_keyword_only()
    {
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        await store.UpsertDocumentsAsync(
        [
            PipelineStore.Document(project, source, "src/Lib.cs", ["library code"]),
            PipelineStore.Document(project, source, "src/tests/LibTests.cs", ["test code", "both places"]),
            PipelineStore.Document(project, source, "src/Other.cs", ["both places"]),
            PipelineStore.Document(project, source, "src/testsuite/Not.cs", ["not a tests folder"]),
        ], Ct);
        var (items, _) = await PipelineStore.PassAsync(store, Model, project, limit: 100, excluded: ["tests"]);
        Assert.Equal(["h-both places", "h-library code", "h-not a tests folder"], items.Select(i => i.TextHash).Distinct().Order(StringComparer.Ordinal));
        // "both places" also lives outside the excluded folder: it is embedded, so only "test code" is keyword-only.
        Assert.Equal(1, await store.CountExcludedPendingEmbeddingsAsync(Model, [project], ["tests"], Ct));
        Assert.Equal(5, await store.CountChunksAsync([project], Ct));
    }

    [Fact]
    public async Task Batched_upserts_write_in_order_in_one_transaction_or_not_at_all()
    {
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        var before = await store.GetGenerationAsync(Ct);
        var ids = await store.UpsertDocumentsAsync(Enumerable.Range(0, 10).Select(i => PipelineStore.Document(project, source, $"b{i}.md", [$"batch {i}"])).ToList(), Ct);
        Assert.Equal(ids.Order(), ids); // ids assigned in input order
        Assert.Equal(before + 1, await store.GetGenerationAsync(Ct)); // one transaction, one generation bump
        Assert.Equal(10, (await store.GetDocumentStatesAsync(project, source, Ct)).Count);

        // A batch with a failing document (it continues a document id that does not exist) leaves nothing behind.
        var failing = new[]
        {
            PipelineStore.Document(project, source, "ok.md", ["fine"]),
            PipelineStore.Document(project, source, "broken.md", ["broken"], existingId: 999_999),
        };
        await Assert.ThrowsAnyAsync<Exception>(() => store.UpsertDocumentsAsync(failing, Ct));
        Assert.Equal(10, (await store.GetDocumentStatesAsync(project, source, Ct)).Count);

        // Revision updates of unchanged documents: one batch.
        await store.UpdateDocumentRevisionsAsync(ids.Select(id => new DocumentRevisionUpdate(id, null, "token", "main", "abc", false)).ToList(), Ct);
        Assert.All(await store.GetDocumentStatesAsync(project, source, Ct), s => Assert.Equal("abc", s.GitCommit));

        // Checkpoint query: documents stored since a point in time.
        var since = DateTimeOffset.UtcNow;
        await Task.Delay(5, Ct);
        var later = await store.UpsertDocumentsAsync([PipelineStore.Document(project, source, "later.md", ["later"])], Ct);
        Assert.Equal(later, await store.GetDocumentIdsIndexedSinceAsync(project, since, Ct));
    }
}

/// <summary>
/// The same storage contract on PostgreSQL (skipped unless CONTEXTINDEX_TEST_POSTGRES is set), plus the deferred HNSW build: a large first load
/// defers the index, searches stay exact (and complete) meanwhile, the build happens at the end, and later vectors update the index.
/// </summary>
public sealed class PostgresPipelineStorageTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [PostgresFact]
    public async Task Keyset_pages_and_concurrent_inserts_and_exclusion_work_like_on_sqlite()
    {
        await using var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        var model = "pg:" + project;
        await store.UpsertDocumentsAsync(Enumerable.Range(0, 12).Select(i => PipelineStore.Document(project, source, i % 4 == 0 ? $"tests/t{i}.md" : $"src/s{i}.md", [$"pg {i}"])).ToList(), Ct);
        await store.StoreEmbeddingsAsync(project, model, 8, [("h-pg 1", PipelineStore.Vector(1))], Ct);
        var added = false;
        var (items, _) = await PipelineStore.PassAsync(store, model, project, limit: 3, afterPage: async page =>
        {
            if (added) return;
            added = true;
            await store.UpsertDocumentsAsync([PipelineStore.Document(project, source, "src/late.md", ["pg late"])], Ct);
        });
        var hashes = items.Select(i => i.TextHash).ToHashSet();
        Assert.DoesNotContain("h-pg 1", hashes);
        Assert.Contains("h-pg late", hashes);
        Assert.Equal(12, hashes.Count);
        var (scoped, _) = await PipelineStore.PassAsync(store, model, project, limit: 50, excluded: ["tests"]);
        Assert.DoesNotContain(scoped, i => i.TextHash is "h-pg 0" or "h-pg 4" or "h-pg 8");
        Assert.Equal(3, await store.CountExcludedPendingEmbeddingsAsync(model, [project], ["tests"], Ct));
        Assert.Equal(13, await store.CountChunksAsync([project], Ct));
        var start = await store.GetPendingEmbeddingsStartAsync(new EmbeddingWorkQuery(model, [project], 0, 1), Ct);
        Assert.Equal(items.Min(i => i.ChunkId), start.FirstPendingChunkId);
    }

    [PostgresFact]
    public async Task A_large_first_load_defers_the_hnsw_index_and_searches_stay_exact_until_it_is_built()
    {
        await using var store = await database.CreateStoreAsync();
        store.ApproximateSearchThreshold = 5;
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        var model = "hnsw:" + project;
        var texts = Enumerable.Range(0, 40).Select(i => $"vec {i}").ToList();
        await store.UpsertDocumentsAsync(texts.Select((t, i) => PipelineStore.Document(project, source, $"v{i}.md", [t])).ToList(), Ct);
        var options = new VectorIndexOptions(Defer: true, DeferMinVectors: 10, BuildMemoryMb: 64);

        Assert.Equal(VectorIndexStates.Deferred, await store.BeginVectorBulkLoadAsync(project, model, 8, 40, options, Ct));
        await store.StoreEmbeddingsAsync(project, model, 8, texts.Select((t, i) => ("h-" + t, PipelineStore.Vector(i))).ToList(), Ct);
        var name = PostgresKnowledgeStore.VectorIndexName(model, 8);
        Assert.False(await IndexExistsAsync(store, name), "no index while the load is deferred");
        Assert.Contains(await store.GetVectorIndexStatesAsync(project, Ct), s => s.ModelKey == model && s.State == VectorIndexStates.Deferred);

        // Exact search meanwhile: every result is correct and complete.
        var searchesBefore = store.ApproximateSearches;
        var exact = await store.VectorSearchAsync(new VectorSearchRequest(model, PipelineStore.Vector(3), new KnowledgeFilter { ProjectIds = [project] }, 40), Ct);
        Assert.Equal(40, exact.Count);
        Assert.Equal(searchesBefore, store.ApproximateSearches);

        var status = await store.CompleteVectorBulkLoadAsync(project, model, 8, options, Ct);
        Assert.Equal(VectorIndexStates.Ready, status.State);
        Assert.True(await IndexExistsAsync(store, name));

        // Incremental: a later small load keeps the index (inserts maintain it), and the approximate path answers.
        Assert.Equal(VectorIndexStates.Ready, await store.BeginVectorBulkLoadAsync(project, model, 8, 1, options, Ct));
        await store.UpsertDocumentsAsync([PipelineStore.Document(project, source, "new.md", ["vec new"])], Ct);
        await store.StoreEmbeddingsAsync(project, model, 8, [("h-vec new", PipelineStore.Vector(99))], Ct);
        var approximate = await store.VectorSearchAsync(new VectorSearchRequest(model, PipelineStore.Vector(99), new KnowledgeFilter { ProjectIds = [project] }, 5), Ct);
        Assert.Equal(5, approximate.Count);
        Assert.Contains(await store.GetVectorIndexStatesAsync(project, Ct), s => s.ModelKey == model && s.State == VectorIndexStates.Ready && s.Vectors == 41);
    }

    private static async Task<bool> IndexExistsAsync(PostgresKnowledgeStore store, string name)
    {
        await using var connection = await store.DataSource.OpenConnectionAsync(Ct);
        return await connection.ExecuteScalarAsync<bool>("SELECT to_regclass(@name::text) IS NOT NULL", new { name });
    }
}
