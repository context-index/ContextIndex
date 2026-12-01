// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Sqlite;
using Microsoft.Data.Sqlite;

namespace ContextIndex.IntegrationTests.Sqlite;

/// <summary>
/// The chunk-hash filter of SQLite's vector search on its own database file: a project database searched without document filters needs no
/// hash set (every chunk passes), and must still never return another project's chunks, vectors without a chunk, or chunks a document filter
/// excludes; a filter that matches nothing returns nothing.
/// </summary>
public sealed class SqliteVectorFilterTests : IDisposable
{
    private const int Dimensions = 4;
    private const string Model = "test:filter-model@default";
    private readonly string directory = TestPaths.NewTempDirectory("ci-sqlite-vector-filter-");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        TestPaths.TryDeleteDirectory(directory);
    }

    [Fact]
    public async Task A_single_project_database_is_searched_without_a_hash_set_and_stays_exact()
    {
        await using var store = await StoreAsync();
        var source = Guid.NewGuid();
        await store.UpsertDocumentAsync(Document("a", source, "docs/a.md", "markdown", ("alpha", "h1"), ("beta", "h2")), Ct);
        await store.UpsertDocumentAsync(Document("a", source, "src/a.cs", "csharp", ("gamma", "h3")), Ct);
        // An orphan vector (its chunk is gone, pruning comes later) is the best match of the query: it must not cost a result.
        await store.StoreEmbeddingsAsync("a", Model, Dimensions, [("h1", Unit(0)), ("h2", Unit(1)), ("h3", Mixed(0.9f, 0.1f)), ("orphan", Unit(0))], Ct);

        var query = Unit(0);
        var all = await SearchAsync(store, query, new KnowledgeFilter { ProjectIds = ["a"] }, 2);
        Assert.Equal(2, all.Count);
        Assert.Equal(await ChunkAsync(store, "h1"), all[0].ChunkId);
        Assert.Equal(await ChunkAsync(store, "h3"), all[1].ChunkId);

        // Document filters still build an exact hash set (from the document/hash index of schema version 4).
        var markdown = await SearchAsync(store, query, new KnowledgeFilter { ProjectIds = ["a"], DocumentKinds = ["markdown"] }, 5);
        Assert.Equal([await ChunkAsync(store, "h1"), await ChunkAsync(store, "h2")], markdown.Select(r => r.ChunkId));
        // A filter that matches no chunk returns nothing, also after the unfiltered search was cached.
        Assert.Empty(await SearchAsync(store, query, new KnowledgeFilter { ProjectIds = ["a"], DocumentKinds = ["sql"] }, 5));
        Assert.Equal(2, (await SearchAsync(store, query, new KnowledgeFilter { ProjectIds = ["a"] }, 2)).Count);
        Assert.Empty(await SearchAsync(store, query, new KnowledgeFilter { ProjectIds = ["missing"] }, 5));
    }

    [Fact]
    public async Task A_database_with_several_projects_never_returns_the_chunks_of_another_project()
    {
        await using var store = await StoreAsync();
        await store.UpsertDocumentAsync(Document("a", Guid.NewGuid(), "a.md", "markdown", ("alpha", "ha")), Ct);
        await store.UpsertDocumentAsync(Document("b", Guid.NewGuid(), "b.md", "markdown", ("beta", "hb")), Ct);
        await store.StoreEmbeddingsAsync("a", Model, Dimensions, [("ha", Mixed(0.5f, 0.5f)), ("hb", Unit(0))], Ct);

        var onlyA = await SearchAsync(store, Unit(0), new KnowledgeFilter { ProjectIds = ["a"] }, 5);
        Assert.Equal([await ChunkAsync(store, "ha")], onlyA.Select(r => r.ChunkId));
        var both = await SearchAsync(store, Unit(0), new KnowledgeFilter { ProjectIds = ["a", "b"] }, 5);
        Assert.Equal([await ChunkAsync(store, "hb"), await ChunkAsync(store, "ha")], both.Select(r => r.ChunkId));
    }

    [Fact]
    public async Task Preparing_a_search_loads_the_vectors_before_the_query_vector_exists()
    {
        await using var store = await StoreAsync();
        await store.UpsertDocumentAsync(Document("a", Guid.NewGuid(), "a.md", "markdown", ("alpha", "h1")), Ct);
        await store.StoreEmbeddingsAsync("a", Model, Dimensions, [("h1", Unit(2))], Ct);
        Assert.Equal(0, store.Vectors.CachedCount(Model));
        await store.PrepareVectorSearchAsync(new VectorSearchRequest(Model, [], new KnowledgeFilter { ProjectIds = ["a"] }, 5), Ct);
        Assert.Equal(1, store.Vectors.CachedCount(Model));
        Assert.Single(await SearchAsync(store, Unit(2), new KnowledgeFilter { ProjectIds = ["a"] }, 5));
    }

    private async Task<SqliteKnowledgeStore> StoreAsync()
    {
        var store = new SqliteKnowledgeStore(new SqliteConnectionStringBuilder { DataSource = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".db") }.ToString());
        await store.InitializeAsync(Ct);
        return store;
    }

    private static Task<IReadOnlyList<ChunkScore>> SearchAsync(SqliteKnowledgeStore store, float[] query, KnowledgeFilter filter, int limit) =>
        store.VectorSearchAsync(new VectorSearchRequest(Model, query, filter, limit), Ct);

    private static async Task<long> ChunkAsync(SqliteKnowledgeStore store, string hash)
    {
        foreach (var project in new[] { "a", "b" })
        {
            foreach (var document in await store.ListDocumentsAsync(new DocumentListQuery { ProjectIds = [project], Limit = 100 }, Ct))
            {
                var chunk = (await store.GetDocumentChunksAsync(document.Id, Ct)).FirstOrDefault(c => c.TextHash == hash);
                if (chunk is not null) return chunk.Id;
            }
        }
        throw new InvalidOperationException("No chunk with hash " + hash);
    }

    private static float[] Unit(int axis)
    {
        var vector = new float[Dimensions];
        vector[axis] = 1;
        return vector;
    }

    private static float[] Mixed(float x, float y)
    {
        var norm = MathF.Sqrt(x * x + y * y);
        return [x / norm, y / norm, 0, 0];
    }

    private static DocumentWrite Document(string project, Guid source, string path, string kind, params (string Text, string Hash)[] chunks) => new()
    {
        ProjectId = project, SourceId = source, SourceName = "src", Path = path, DocumentKey = "doc:" + path, Title = Path.GetFileNameWithoutExtension(path),
        Kind = kind, Content = string.Join("\n", chunks.Select(c => c.Text)), ContentHash = "hash-" + path, SizeBytes = 10, LineCount = chunks.Length,
        Scope = KnowledgeScope.Local, AnalyzerFingerprint = "fp-1",
        Chunks = chunks.Select((c, i) => new ChunkWrite(i, i + 1, i + 1, c.Text, c.Text, c.Hash, null, 2)).ToList(),
        Entities = [], Relations = [], Sections = [],
    };
}
