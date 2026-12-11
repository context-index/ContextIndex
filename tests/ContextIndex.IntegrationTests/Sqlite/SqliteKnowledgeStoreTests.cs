// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Sqlite;
using Microsoft.Data.Sqlite;

namespace ContextIndex.IntegrationTests.Sqlite;

/// <summary>A temporary SQLite knowledge database (schema applied by the store's initializer) per test class.</summary>
public sealed class SqliteTestDatabase : IAsyncLifetime
{
    public string Directory { get; } = TestPaths.NewTempDirectory("ci-sqlite-store-");
    public string ConnectionString => new SqliteConnectionStringBuilder { DataSource = Path.Combine(Directory, "knowledge.db") }.ToString();

    public async Task<SqliteKnowledgeStore> CreateStoreAsync()
    {
        var store = new SqliteKnowledgeStore(ConnectionString);
        await store.InitializeAsync(CancellationToken.None);
        return store;
    }

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        TestPaths.TryDeleteDirectory(Directory);
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// The SQLite knowledge store against the same contract as <see cref="PostgreSql.PostgresKnowledgeStoreTests"/>
/// (round trips, isolation, keyword and vector search with filters, analysis replacement, resolutions, cascades,
/// statistics, embeddings), plus readers during writes (WAL) and dimension mismatches.
/// </summary>
public sealed class SqliteKnowledgeStoreTests(SqliteTestDatabase database) : IClassFixture<SqliteTestDatabase>
{
    private const int Dimensions = 8;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Initialization_is_idempotent_and_enables_wal()
    {
        var store = await database.CreateStoreAsync();
        await store.InitializeAsync(Ct);
        await using var connection = Open();
        Assert.Equal("wal", await Scalar<string>(connection, "PRAGMA journal_mode"));
        foreach (var table in new[] { "kn_documents", "kn_chunks", "kn_entities", "kn_relations", "kn_sections", "kn_embeddings", "kn_meta" })
            Assert.Equal(1L, await Scalar<long>(connection, $"SELECT COUNT(*) FROM sqlite_master WHERE name = '{table}'"));
    }


    [Fact]
    public async Task Upsert_document_round_trips_chunks_sections_entities_and_relations()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var source = Guid.NewGuid();
        var generation = await store.GetGenerationAsync(Ct);
        var modified = DateTimeOffset.UtcNow.AddDays(-1);

        var id = await store.UpsertDocumentAsync(Document(project, source, "guide/Orders.md",
            [("# Orders\nThe orders table.", "h-o1"), ("Each order\0 has a customer.", "h-o2")],
            entities: [Entity("table:sales.orders", "table", "Orders"), Entity("column:sales.orders.customerid", "column", "CustomerId", "table:sales.orders")],
            relations: [Relation("table:sales.orders", "table:sales.customers", "references")],
            sections: [new ExtractedSection("1.2", "Orders", 1, 1, 2)],
            modifiedAt: modified, uncommitted: true, scope: KnowledgeScope.Approved), Ct);

        Assert.True(await store.GetGenerationAsync(Ct) > generation);
        var document = await store.GetDocumentAsync(id, includeContent: true, Ct);
        Assert.NotNull(document);
        Assert.Equal(project, document.ProjectId);
        Assert.Equal(source, document.SourceId);
        Assert.Equal("guide/Orders.md", document.Path);
        Assert.True(document.Uncommitted);
        Assert.Equal(KnowledgeScope.Approved, document.Scope);
        Assert.Equal(modified.ToUnixTimeMilliseconds(), document.ModifiedAt!.Value.ToUnixTimeMilliseconds());
        Assert.InRange(document.IndexedAt, DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(5));
        Assert.Contains("\0", document.Content, StringComparison.Ordinal); // SQLite stores NUL characters as they are (PostgreSQL replaces them)
        Assert.Null((await store.GetDocumentAsync(id, includeContent: false, Ct))!.Content);
        Assert.Equal(document.Content, await store.GetDocumentContentAsync(id, Ct));

        var state = Assert.Single(await store.GetDocumentStatesAsync(project, source, Ct));
        Assert.Equal(id, state.Id);
        Assert.Equal("hash-guide/Orders.md", state.ContentHash);
        Assert.True(state.Uncommitted);

        var chunks = await store.GetDocumentChunksAsync(id, Ct);
        Assert.Equal(["h-o1", "h-o2"], chunks.Select(c => c.TextHash));
        Assert.Equal("Orders", chunks[0].HeadingPath);
        Assert.Equal(chunks[1], Assert.Single(await store.GetChunksAsync([chunks[1].Id], Ct)));

        var section = Assert.Single(await store.GetSectionsAsync(project, id, Ct));
        Assert.Equal(("1.2", "Orders", "docs/guide/Orders.md"), (section.Numbering, section.Title, section.DocumentPath));
        Assert.Single(await store.GetSectionsAsync(project, null, Ct));

        var entities = await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project] }, Ct);
        Assert.Equal(2, entities.Count);
        Assert.All(entities, e => Assert.Equal("file", e.Origin));
        Assert.Equal("CustomerId", Assert.Single(await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project], ExactName = "customerid" }, Ct)).Name);
        Assert.Equal(2, (await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project], NameContains = "ORDERS" }, Ct)).Count);
        Assert.Single(await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project], Kinds = ["column"], ContainerKey = "table:sales.orders" }, Ct));
        Assert.Single(await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project], Keys = ["table:sales.orders"], DocumentId = id }, Ct));
        Assert.Empty(await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [NewProject()], Keys = ["table:sales.orders"] }, Ct));
        Assert.Equal(2, (await store.GetEntityCatalogAsync([project], Ct)).Count);

        var relation = Assert.Single(await store.GetRelationsAsync(new RelationQuery { ProjectIds = [project], Keys = ["table:sales.orders"], Direction = RelationDirection.Outgoing }, Ct));
        Assert.Equal(("table:sales.customers", "pending", "guide/Orders.md", "docs"), (relation.TargetKey, relation.Resolution, relation.DocumentPath, relation.SourceName));

        Assert.Equal(id, (await store.FindDocumentByPathAsync(project, "docs/guide/Orders.md", false, Ct))?.Id);
        Assert.Equal(id, (await store.FindDocumentByPathAsync(project, "guide/Orders.md", true, Ct))?.Id);
        Assert.Single(await store.ListDocumentsAsync(new DocumentListQuery { ProjectIds = [project], PathPrefix = "GUIDE/", Kind = "markdown", SourceId = source }, Ct));
        Assert.Empty(await store.ListDocumentsAsync(new DocumentListQuery { ProjectIds = [project], Kind = "sql" }, Ct));
        Assert.Equal([(id, "doc:guide/Orders.md", "markdown")], await store.ListDocumentKeysAsync(project, Ct));
        var streamed = new List<(long DocumentId, int StartLine, string Text)>();
        await foreach (var item in store.StreamChunkTextsAsync(project, [id], ["markdown"], Ct)) streamed.Add(item);
        Assert.Equal([1, 2], streamed.Select(s => s.StartLine));

        // Re-indexing by id replaces chunks, sections and file facts; inserting by path again yields the same document.
        var again = await store.UpsertDocumentAsync(Document(project, source, "guide/Orders.md", [("Only one chunk.", "h-o3")],
            entities: [Entity("table:sales.orders", "table", "Orders")], existingId: id), Ct);
        Assert.Equal(id, again);
        Assert.Equal(["h-o3"], (await store.GetDocumentChunksAsync(id, Ct)).Select(c => c.TextHash));
        Assert.Single(await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project] }, Ct));
        Assert.Empty(await store.GetSectionsAsync(project, id, Ct));
        Assert.Equal(id, await store.UpsertDocumentAsync(Document(project, source, "guide/Orders.md", [("Same path.", "h-o4")]), Ct));

        await store.UpdateDocumentRevisionAsync(id, null, "token-2", "main", "abc123", false, Ct);
        state = Assert.Single(await store.GetDocumentStatesAsync(project, source, Ct));
        Assert.Equal(("token-2", "abc123", false, (DateTimeOffset?)null), (state.ChangeToken, state.GitCommit, state.Uncommitted, state.ModifiedAt));
    }

    [Fact]
    public async Task Concurrent_document_upserts_are_isolated_transactions()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var source = Guid.NewGuid();
        var generation = await store.GetGenerationAsync(Ct);
        var ids = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => store.UpsertDocumentAsync(
            Document(project, source, $"doc{i}.md", [($"Concurrent text {i}", $"h-c{i}")], entities: [Entity($"entity:{i}", "concept", $"Entity{i}")]), Ct)));
        Assert.Equal(8, ids.Distinct().Count());
        Assert.True(await store.GetGenerationAsync(Ct) >= generation + 8);
        Assert.Equal(8, (await store.GetStatisticsAsync([project], Ct))[0].Chunks);
    }

    [Fact]
    public async Task Keyword_search_matches_terms_prefixes_and_identifiers_within_filters()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var other = NewProject();
        var source = Guid.NewGuid();
        var orders = await store.UpsertDocumentAsync(Document(project, source, "Orders.md",
            [("The Orders table stores customer orders.", "k1", "The Orders table stores customer orders customer id CustomerId")]), Ct);
        var billing = await store.UpsertDocumentAsync(Document(project, source, "Billing.md",
            [("Invoices are created by the billing module.", "k2", null)], kind: "text", uncommitted: true), Ct);
        await store.UpsertDocumentAsync(Document(other, source, "Orders.md", [("Orders of another project.", "k3", null)]), Ct);

        var hit = Assert.Single(await store.KeywordSearchAsync(new KeywordSearchRequest("orders", Filter(project), 10), Ct));
        Assert.Equal(orders, hit.DocumentId);
        Assert.True(hit.Score > 0);
        // Prefix matching from four characters on, identifier splitting and OR semantics.
        Assert.Equal(billing, Assert.Single(await store.KeywordSearchAsync(new KeywordSearchRequest("invoic", Filter(project), 10), Ct)).DocumentId);
        Assert.Equal(orders, Assert.Single(await store.KeywordSearchAsync(new KeywordSearchRequest("CustomerId", Filter(project), 10), Ct)).DocumentId);
        Assert.Equal(2, (await store.KeywordSearchAsync(new KeywordSearchRequest("orders invoices", Filter(project), 10), Ct)).Count);
        Assert.Equal(2, (await store.KeywordSearchAsync(new KeywordSearchRequest("orders", Filter(project, other), 10), Ct)).Count);
        // Filters.
        Assert.Empty(await store.KeywordSearchAsync(new KeywordSearchRequest("orders", Filter(project) with { DocumentKinds = ["text"] }, 10), Ct));
        Assert.Single(await store.KeywordSearchAsync(new KeywordSearchRequest("orders invoices", Filter(project) with { PathPrefix = "docs/BILL" }, 10), Ct));
        Assert.Single(await store.KeywordSearchAsync(new KeywordSearchRequest("orders invoices", Filter(project) with { CommittedOnly = true }, 10), Ct));
        Assert.Empty(await store.KeywordSearchAsync(new KeywordSearchRequest("orders", Filter(project) with { SourceIds = [Guid.NewGuid()] }, 10), Ct));
        Assert.Empty(await store.KeywordSearchAsync(new KeywordSearchRequest("orders", Filter(project) with { Scope = KnowledgeScope.Approved }, 10), Ct));
        Assert.Single(await store.KeywordSearchAsync(new KeywordSearchRequest("orders invoices", Filter(project), 1), Ct));
        // No tsquery syntax injection; queries without terms return nothing.
        Assert.Empty(await store.KeywordSearchAsync(new KeywordSearchRequest("!! ' : *", Filter(project), 10), Ct));
        Assert.Single(await store.KeywordSearchAsync(new KeywordSearchRequest("orders' & !(xy:*) <-> '", Filter(project), 10), Ct));
    }

    [Fact]
    public async Task Vector_search_returns_the_nearest_chunk_first_and_respects_filters()
    {
        var store = await database.CreateStoreAsync();
        var model = NewModel();
        var a = NewProject();
        var b = NewProject();
        var source = Guid.NewGuid();
        var docA = await store.UpsertDocumentAsync(Document(a, source, "a.md", [("alpha", "va1"), ("beta", "va2")]), Ct);
        var docB = await store.UpsertDocumentAsync(Document(b, source, "b.md", [("alpha like", "vb1")]), Ct);
        await store.StoreEmbeddingsAsync("test", model, Dimensions, [("va1", Unit(0)), ("va2", Unit(1)), ("vb1", Normalize([1, 0, 0.05f, 0, 0, 0, 0, 0]))], Ct);
        var chunksA = await store.GetDocumentChunksAsync(docA, Ct);
        var chunkB = Assert.Single(await store.GetDocumentChunksAsync(docB, Ct));
        var query = Normalize([0.9f, 0.1f, 0, 0, 0, 0, 0, 0]);

        var onlyA = await store.VectorSearchAsync(new VectorSearchRequest(model, query, Filter(a), 5), Ct);
        Assert.Equal(chunksA.Select(c => c.Id), onlyA.Select(r => r.ChunkId));
        Assert.All(onlyA, r => Assert.Equal(docA, r.DocumentId));
        Assert.InRange(onlyA[0].Score, 0.99, 1.0);
        Assert.True(onlyA[0].Score > onlyA[1].Score);

        var both = await store.VectorSearchAsync(new VectorSearchRequest(model, query, Filter(a, b), 5), Ct);
        Assert.Equal([chunksA[0].Id, chunkB.Id, chunksA[1].Id], both.Select(r => r.ChunkId));
        Assert.Equal([chunksA[0].Id, chunkB.Id], (await store.VectorSearchAsync(new VectorSearchRequest(model, query, Filter(a, b), 2), Ct)).Select(r => r.ChunkId));
        Assert.Equal(chunkB.Id, Assert.Single(await store.VectorSearchAsync(new VectorSearchRequest(model, query, Filter(a, b) with { PathPrefix = "docs/b" }, 5), Ct)).ChunkId);

        // Other models, other dimensions and inaccessible projects never match.
        Assert.Empty(await store.VectorSearchAsync(new VectorSearchRequest(NewModel(), query, Filter(a), 5), Ct));
        Assert.Empty(await store.VectorSearchAsync(new VectorSearchRequest(model, [1, 0, 0, 0], Filter(a), 5), Ct));
        Assert.Empty(await store.VectorSearchAsync(new VectorSearchRequest(model, query, Filter(NewProject()), 5), Ct));
        Assert.Empty(await store.VectorSearchAsync(new VectorSearchRequest(model, query, new KnowledgeFilter { ProjectIds = [] }, 5), Ct));
    }


    [Fact]
    public async Task ReplaceAnalysis_replaces_facts_of_the_same_origin_only()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var source = Guid.NewGuid();
        var id = await store.UpsertDocumentAsync(Document(project, source, "Service.cs", [("class Service {}", "r1")],
            entities: [Entity("type:Service", "class", "Service")], relations: [Relation("type:Service", "type:Repository", "calls")]), Ct);
        var generation = await store.GetGenerationAsync(Ct);

        await store.ReplaceAnalysisAsync([
            new AnalysisReplacement(id, "corpus:csharp", [Entity("method:Service.Run", "method", "Run")], [Relation("method:Service.Run", "type:Repository", "calls")]),
            new AnalysisReplacement(id, "linker:mentions", [], [Relation("type:Service", "table:orders", "mentions")]),
            new AnalysisReplacement(long.MaxValue, "corpus:csharp", [Entity("type:Ghost", "class", "Ghost")], []),
        ], Ct);
        Assert.True(await store.GetGenerationAsync(Ct) > generation);
        Assert.Equal(["corpus:csharp", "file"], await Origins(store, project));
        Assert.Equal(["corpus:csharp", "file", "linker:mentions"], await RelationOrigins(store, project, "type:Service", "method:Service.Run"));

        await store.ReplaceAnalysisAsync([new AnalysisReplacement(id, "corpus:csharp", [Entity("method:Service.Stop", "method", "Stop")], [])], Ct);
        var entities = await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project] }, Ct);
        Assert.Equal(["method:Service.Stop", "type:Service"], entities.Select(e => e.Key).Order(StringComparer.Ordinal));
        Assert.Equal(["file", "linker:mentions"], await RelationOrigins(store, project, "type:Service", "method:Service.Run"));

        // A new file analysis replaces only file facts.
        await store.UpsertDocumentAsync(Document(project, source, "Service.cs", [("class Service2 {}", "r2")],
            entities: [Entity("type:Service2", "class", "Service2")], existingId: id), Ct);
        entities = await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project] }, Ct);
        Assert.Equal(["method:Service.Stop", "type:Service2"], entities.Select(e => e.Key).Order(StringComparer.Ordinal));
        Assert.Equal(["linker:mentions"], await RelationOrigins(store, project, "type:Service", "method:Service.Run"));
        Assert.Empty(await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project], Keys = ["type:Ghost"] }, Ct));
    }

    [Fact]
    public async Task ReplaceAnalysis_leaves_unchanged_facts_untouched_when_asked() =>
        await ContextIndex.IntegrationTests.Storage.AnalysisReplacementScenario.RunAsync(await database.CreateStoreAsync());

    [Fact]
    public async Task Resolutions_update_targets_and_incoming_relations_use_the_resolved_key()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var id = await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "model.md", [("text", "s1")],
            relations:
            [
                Relation("type:Order", "name:Customer", "uses"),
                Relation("type:Order", "name:Invoice", "uses", Certainty.Inferred),
                Relation("table:orders", "column:orders.id", "contains"),
            ]), Ct);

        var targets = await store.GetRelationTargetsAsync(project, Ct);
        Assert.Equal(2, targets.Count);
        Assert.All(targets, t => Assert.Equal("pending", t.Resolution));
        var customer = targets.Single(t => t.ToKey == "name:Customer");
        var invoice = targets.Single(t => t.ToKey == "name:Invoice");

        var generation = await store.GetGenerationAsync(Ct);
        await store.UpdateResolutionsAsync([
            new RelationResolution(customer.Id, "table:sales.customers", project, "name"),
            new RelationResolution(invoice.Id, null, null, "ambiguous"),
            new RelationResolution(customer.Id, "table:sales.customer", project, "exact"),
        ], Ct);
        Assert.True(await store.GetGenerationAsync(Ct) > generation);

        var incoming = Assert.Single(await store.GetRelationsAsync(new RelationQuery
        {
            ProjectIds = [project], Keys = ["table:sales.customer"], Direction = RelationDirection.Incoming,
        }, Ct));
        Assert.Equal(("name:Customer", "table:sales.customer", "exact", "table:sales.customer", project), (incoming.ToKey, incoming.ResolvedKey, incoming.Resolution, incoming.TargetKey, incoming.ResolvedProjectId));
        Assert.Empty(await store.GetRelationsAsync(new RelationQuery { ProjectIds = [project], Keys = ["name:Customer"], Direction = RelationDirection.Incoming }, Ct));
        Assert.Single(await store.GetRelationsAsync(new RelationQuery { ProjectIds = [project], Keys = ["name:Invoice"], Direction = RelationDirection.Incoming, MaxCertainty = Certainty.Inferred }, Ct));
        Assert.Empty(await store.GetRelationsAsync(new RelationQuery { ProjectIds = [project], Keys = ["name:Invoice"], Direction = RelationDirection.Incoming }, Ct));
        Assert.Equal(2, (await store.GetRelationsAsync(new RelationQuery { ProjectIds = [project], Keys = ["type:Order"], Direction = RelationDirection.Both, MaxCertainty = Certainty.Unknown }, Ct)).Count);
        Assert.Single(await store.GetRelationsAsync(new RelationQuery { ProjectIds = [project], Keys = ["table:orders", "type:Order"], Kinds = ["contains"] }, Ct));
        Assert.Empty(await store.GetRelationsAsync(new RelationQuery { ProjectIds = [NewProject()], Keys = ["type:Order"] }, Ct));

        var statistics = (await store.GetStatisticsAsync([project], Ct))[0];
        Assert.Equal(1, statistics.UnresolvedRelations);
        Assert.Equal(id, incoming.DocumentId);
    }

    [Fact]
    public async Task Deleting_documents_sources_and_projects_cascades()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var source1 = Guid.NewGuid();
        var source2 = Guid.NewGuid();
        DocumentWrite Full(Guid source, string path) => Document(project, source, path, [("one", path + "1"), ("two", path + "2")],
            entities: [Entity("e:" + path, "concept", path)], relations: [Relation("e:" + path, "e:other", "uses")],
            sections: [new ExtractedSection(null, "Title", 1, 1, 2)]);
        var doc1 = await store.UpsertDocumentAsync(Full(source1, "one.md"), Ct);
        var doc2 = await store.UpsertDocumentAsync(Full(source1, "two.md"), Ct);
        var doc3 = await store.UpsertDocumentAsync(Full(source2, "three.md"), Ct);
        await store.ReplaceAnalysisAsync([new AnalysisReplacement(doc1, "corpus:test", [Entity("e:corpus", "concept", "corpus")], [])], Ct);
        var chunkIds = (await store.GetDocumentChunksAsync(doc1, Ct)).Select(c => c.Id).ToList();

        var generation = await store.GetGenerationAsync(Ct);
        await store.DeleteDocumentsAsync([doc1], Ct);
        Assert.True(await store.GetGenerationAsync(Ct) > generation);
        Assert.Null(await store.GetDocumentAsync(doc1, false, Ct));
        Assert.Empty(await store.GetChunksAsync(chunkIds, Ct));
        Assert.Equal(0L, await RowsOf(store, doc1));
        Assert.Equal(2, (await store.GetDocumentsAsync([doc1, doc2, doc3], Ct)).Count);

        await store.DeleteSourceAsync(project, source1, Ct);
        Assert.Equal(0L, await RowsOf(store, doc2));
        Assert.Equal(doc3, Assert.Single(await store.ListDocumentsAsync(new DocumentListQuery { ProjectIds = [project] }, Ct)).Id);

        await store.DeleteProjectAsync(project, Ct);
        Assert.Equal(0L, await RowsOf(store, doc3));
        var statistics = (await store.GetStatisticsAsync([project], Ct))[0];
        Assert.Equal((0L, 0L, 0L, 0L, 0L), (statistics.Documents, statistics.Chunks, statistics.Entities, statistics.Relations, statistics.Sections));
    }

    [Fact]
    public async Task Statistics_count_documents_chunks_facts_sections_and_embeddings()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var model = NewModel();
        var source = Guid.NewGuid();
        await store.UpsertDocumentAsync(Document(project, source, "a.md", [("a1", "sa1"), ("a2", "sa2")],
            entities: [Entity("table:t", "table", "T"), Entity("column:t.c", "column", "C", "table:t")],
            relations: [Relation("table:t", "column:t.c", "contains"), Relation("table:t", "table:u", "references", Certainty.Documented)],
            sections: [new ExtractedSection("1", "A", 1, 1, 2), new ExtractedSection("1.1", "B", 2, 2, 2)], sizeBytes: 300), Ct);
        await store.UpsertDocumentAsync(Document(project, source, "b.sql", [("b1", "sb1")], kind: "sql",
            entities: [Entity("table:u", "table", "U")], sizeBytes: 200), Ct);
        await store.StoreEmbeddingsAsync("test", model, Dimensions, [("sa1", Unit(0)), ("sb1", Unit(1))], Ct);

        var statistics = await store.GetStatisticsAsync([project, "missing-project"], Ct);
        Assert.Equal([project, "missing-project"], statistics.Select(s => s.ProjectId));
        var s = statistics[0];
        Assert.Equal((2L, 3L, 3L, 1L, 2L, 2L, 500L), (s.Documents, s.Chunks, s.Entities, s.Relations, s.Sections, s.EmbeddedChunks, s.ContentBytes));
        Assert.Equal(0, s.UnresolvedRelations);
        Assert.Equal([new CountByKey("markdown", 1), new CountByKey("sql", 1)], s.DocumentsByKind.OrderBy(c => c.Key, StringComparer.Ordinal));
        Assert.Equal(new CountByKey("table", 2), s.EntitiesByKind[0]);
        Assert.Equal([new CountByKey("documented", 1)], s.RelationsByCertainty);
        Assert.Equal([new CountByKey(model, 2)], s.EmbeddingsByModel);
        Assert.NotNull(s.LastIndexedAt);
        var empty = statistics[1];
        Assert.Equal((0L, 0L, (DateTimeOffset?)null), (empty.Documents, empty.EmbeddedChunks, empty.LastIndexedAt));
    }

    [Fact]
    public async Task Vectors_are_loaded_lazily_as_int8_scored_exactly_and_dropped_when_idle()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var model = NewModel();
        var random = new Random(11);
        var chunks = Enumerable.Range(0, 300).Select(i => ($"text {i}", $"{project}-v{i}")).ToArray();
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "vectors.md", chunks), Ct);
        var vectors = chunks.Select(c => (c.Item2, Normalize(Enumerable.Range(0, Dimensions).Select(_ => (float)(random.NextDouble() * 2 - 1)).ToArray()))).ToList();
        await store.StoreEmbeddingsAsync(project, model, Dimensions, vectors, Ct);

        // Writes, statistics and other reads never load vectors.
        await store.GetStatisticsAsync([project], Ct);
        Assert.Equal(0, store.Vectors.CachedCount(model));
        Assert.Equal(0, store.Vectors.CachedBytes);

        var query = vectors[17].Item2;
        var results = await store.VectorSearchAsync(new VectorSearchRequest(model, query, Filter(project), 10), Ct);
        Assert.Equal(300, store.Vectors.CachedCount(model));
        Assert.True(store.Vectors.CachedBytes > 0);
        // Re-ranked with the float32 vectors: the exact order and similarities.
        var expected = vectors.Select(v => (v.Item1, Score: (double)v.Item2.Zip(query, (x, y) => x * y).Sum()))
            .OrderByDescending(v => v.Score).Take(10).ToList();
        Assert.Equal(1.0, results[0].Score, 4);
        Assert.Equal(expected.Select(e => e.Score), results.Select(r => r.Score), new ToleranceComparer(1e-5));

        Assert.Equal(0, store.Vectors.EvictIdle(TimeSpan.FromHours(1)));
        Assert.Equal(1, store.Vectors.EvictIdle(TimeSpan.Zero));
        Assert.Equal(0, store.Vectors.CachedCount(model));
        Assert.Equal(results.Select(r => r.ChunkId), (await store.VectorSearchAsync(new VectorSearchRequest(model, query, Filter(project), 10), Ct)).Select(r => r.ChunkId));
        Assert.Equal(300, store.Vectors.CachedCount(model));
    }

    [Fact]
    public async Task Cancelling_a_read_interrupts_the_running_statement_and_leaves_the_pooled_connection_usable()
    {
        var store = await database.CreateStoreAsync();
        // Microsoft.Data.Sqlite alone runs this to its end (about a minute) whatever the token says.
        const string Slow = "WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM c WHERE x < 300000000) SELECT COUNT(*) FROM c";
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cancel.CancelAfter(TimeSpan.FromMilliseconds(200));
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Task.Run(() =>
            store.ReadInterruptiblyAsync(connection => ScalarAsync(connection, Slow, cancel.Token), cancel.Token), Ct));
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"The cancelled statement ran for {stopwatch.ElapsedMilliseconds} ms.");

        // The next reads (pooled connection, same native handle) are not interrupted.
        for (var i = 0; i < 3; i++)
            Assert.Equal(1000, await store.ReadInterruptiblyAsync(connection => ScalarAsync(connection,
                "WITH RECURSIVE c(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM c WHERE x < 1000) SELECT COUNT(*) FROM c", Ct), Ct));
        var project = NewProject();
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "after.md", [("interrupted queries leave no trace", "h-after")]), Ct);
        Assert.Single(await store.KeywordSearchAsync(new KeywordSearchRequest("interrupted", Filter(project), 10), Ct));

        static async Task<long> ScalarAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        }
    }

    [Fact]
    public async Task A_cancelled_query_stops_waiting_for_the_vector_load_which_completes_for_the_next_query()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var model = NewModel();
        var random = new Random(5);
        var chunks = Enumerable.Range(0, 50).Select(i => ($"text {i}", $"{project}-w{i}")).ToArray();
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "load.md", chunks), Ct);
        var vectors = chunks.Select(c => (c.Item2, Normalize(Enumerable.Range(0, Dimensions).Select(_ => (float)(random.NextDouble() * 2 - 1)).ToArray()))).ToList();
        await store.StoreEmbeddingsAsync(project, model, Dimensions, vectors, Ct);

        // The load waits (like reading the vectors of a large project) until released.
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var index = new SqliteVectorIndex(open: async ct =>
        {
            await release.Task;
            var own = new SqliteConnection(database.ConnectionString);
            await own.OpenAsync(ct);
            return own;
        });
        var allowed = vectors.Select(v => v.Item1).ToHashSet(StringComparer.Ordinal);
        await using var connection = new SqliteConnection(database.ConnectionString);
        await connection.OpenAsync(Ct);
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var search = index.SearchAsync(connection, model, vectors[3].Item2, allowed, 5, leaving.Token);
        await Task.Delay(100, Ct);
        Assert.False(search.IsCompleted);

        // The user leaves the page: the query returns at once, the load is not abandoned.
        await leaving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => search.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        release.SetResult();
        for (var i = 0; i < 200 && index.CachedCount(model) == 0; i++) await Task.Delay(25, Ct);
        Assert.Equal(50, index.CachedCount(model));
        var results = await index.SearchAsync(connection, model, vectors[3].Item2, allowed, 5, Ct);
        Assert.Equal(vectors[3].Item1, results[0].TextHash);
    }

    private sealed class ToleranceComparer(double tolerance) : IEqualityComparer<double>
    {
        public bool Equals(double x, double y) => Math.Abs(x - y) <= tolerance;
        public int GetHashCode(double obj) => 0;
    }

    [Fact]
    public async Task Statistics_are_computed_once_between_writes_and_refreshed_by_every_write()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var model = NewModel();
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "cache.md", [("one", "c1"), ("two", "c2")]), Ct);

        var computed = store.StatisticsComputations;
        // Dashboards ask several times per page and from several circuits at once: one computation serves them all.
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => store.GetStatisticsAsync([project], Ct)));
        Assert.All(concurrent, s => Assert.Equal(2, s[0].Chunks));
        Assert.Equal(computed + 1, store.StatisticsComputations);
        Assert.Equal(0, (await store.GetStatisticsAsync([project], Ct))[0].EmbeddedChunks);
        Assert.Equal(computed + 1, store.StatisticsComputations);

        // Embedding writes do not bump the generation, yet the counts are current.
        await store.StoreEmbeddingsAsync(project, model, Dimensions, [("c1", Unit(0))], Ct);
        Assert.Equal(1, (await store.GetStatisticsAsync([project], Ct))[0].EmbeddedChunks);
        await store.PruneEmbeddingsAsync(["other-model"], Ct);
        Assert.Equal(0, (await store.GetStatisticsAsync([project], Ct))[0].EmbeddedChunks);
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "more.md", [("three", "c3")]), Ct);
        Assert.Equal(3, (await store.GetStatisticsAsync([project], Ct))[0].Chunks);

        // A second store on the same file (another component of this process) sees the first store's writes.
        var other = await database.CreateStoreAsync();
        Assert.Equal(3, (await other.GetStatisticsAsync([project], Ct))[0].Chunks);
        await store.StoreEmbeddingsAsync(project, model, Dimensions, [("c2", Unit(1)), ("c3", Unit(2))], Ct);
        Assert.Equal(2, (await other.GetStatisticsAsync([project], Ct))[0].EmbeddedChunks);
    }

    /// <summary>
    /// Regression (indexing page): leaving a page while its knowledge counts were read kept the computation running to its end (a SQLite
    /// statement is not cancelled by its token), and the next page that needed the counts queued behind it. Now requests for the same
    /// projects join the running computation, it continues while one of them still waits, and it stops (interrupted, never cached) when the
    /// last one gave up; the next request computes again.
    /// </summary>
    [Fact]
    public async Task A_statistics_computation_is_shared_and_stops_when_nobody_waits_for_it_anymore()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "flight.md", [("one", "f1"), ("two", "f2")]), Ct);
        var computed = store.StatisticsComputations;
        store.AbandonedStatisticsGrace = TimeSpan.Zero;
        // Another computation holds the gate: these requests wait for theirs.
        await store.StatisticsGateForTesting.WaitAsync(Ct);
        using var first = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        using var second = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var a = store.GetStatisticsAsync([project], first.Token);
        var b = store.GetStatisticsAsync([project], second.Token);
        for (var i = 0; i < 200 && store.StatisticsComputationsRunning == 0; i++) await Task.Delay(10, Ct);
        Assert.Equal(1, store.StatisticsComputationsRunning);

        // One page is left: its request returns at once, the computation goes on for the other one.
        await first.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => a.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Equal(1, store.StatisticsComputationsRunning);
        Assert.False(b.IsCompleted);

        // The other page is left too: the computation stops before it computed anything.
        await second.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => b.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Equal(0, store.StatisticsComputationsRunning);
        store.StatisticsGateForTesting.Release();
        await Task.Delay(100, Ct);
        Assert.Equal(computed, store.StatisticsComputations);

        // Nothing was cached: the next requests compute once, together.
        var results = await Task.WhenAll(store.GetStatisticsAsync([project], Ct), store.GetStatisticsAsync([project], Ct));
        Assert.All(results, r => Assert.Equal(2, r[0].Chunks));
        Assert.Equal(computed + 1, store.StatisticsComputations);
        Assert.Equal(0, store.StatisticsComputationsRunning);

        // With the grace (the default), the page opened next joins the computation the left page started.
        store.AbandonedStatisticsGrace = TimeSpan.FromSeconds(30);
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "next.md", [("three", "f3")]), Ct);
        await store.StatisticsGateForTesting.WaitAsync(Ct);
        using var left = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var abandoned = store.GetStatisticsAsync([project], left.Token);
        for (var i = 0; i < 200 && store.StatisticsComputationsRunning == 0; i++) await Task.Delay(10, Ct);
        await left.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Equal(1, store.StatisticsComputationsRunning);
        var next = store.GetStatisticsAsync([project], Ct);
        store.StatisticsGateForTesting.Release();
        Assert.Equal(3, (await next)[0].Chunks);
        Assert.Equal(computed + 2, store.StatisticsComputations);
    }

    [Fact]
    public async Task Embedding_statistics_use_the_unique_index_instead_of_scanning_all_embeddings_per_chunk()
    {
        // Regression: joining kn_embeddings on text_hash alone made SQLite scan every embedding for every chunk of the project
        // (100 000 chunks: hours of CPU on a thread-pool thread per dashboard visit, not cancellable).
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var model = NewModel();
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "large.md", [("seed", "large-seed")]), Ct);
        const int rows = 30_000;
        await using (var connection = Open())
        {
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(Ct);
            await using var chunk = connection.CreateCommand();
            chunk.Transaction = tx;
            chunk.CommandText = """
                INSERT INTO kn_chunks (document_id, project_id, ordinal, start_line, end_line, text, search_text, text_hash, token_estimate)
                SELECT (SELECT id FROM kn_documents WHERE project_id = $p), $p, value, 1, 1, 'x', 'x', $p || '-' || value, 1 FROM generate_series(1, $n)
                """;
            chunk.Parameters.AddWithValue("$p", project);
            chunk.Parameters.AddWithValue("$n", rows);
            try
            {
                await chunk.ExecuteNonQueryAsync(Ct);
            }
            catch (SqliteException)
            {
                // SQLite builds without generate_series: a recursive CTE produces the same rows.
                chunk.CommandText = """
                    WITH RECURSIVE n(value) AS (SELECT 1 UNION ALL SELECT value + 1 FROM n WHERE value < $n)
                    INSERT INTO kn_chunks (document_id, project_id, ordinal, start_line, end_line, text, search_text, text_hash, token_estimate)
                    SELECT (SELECT id FROM kn_documents WHERE project_id = $p), $p, value, 1, 1, 'x', 'x', $p || '-' || value, 1 FROM n
                    """;
                await chunk.ExecuteNonQueryAsync(Ct);
            }
            await using var embedding = connection.CreateCommand();
            embedding.Transaction = tx;
            embedding.CommandText = """
                INSERT INTO kn_embeddings (model_key, text_hash, dimensions, vector, created_at)
                SELECT $m, text_hash, 1, x'00000000', 0 FROM kn_chunks WHERE project_id = $p AND text_hash <> 'large-seed'
                """;
            embedding.Parameters.AddWithValue("$m", model);
            embedding.Parameters.AddWithValue("$p", project);
            await embedding.ExecuteNonQueryAsync(Ct);
            await tx.CommitAsync(Ct);

            await using var plan = connection.CreateCommand();
            plan.CommandText = "EXPLAIN QUERY PLAN " + SqliteKnowledgeStore.EmbeddedChunksByModelSql.Replace("IN @projectIds", "IN ($p)", StringComparison.Ordinal);
            plan.Parameters.AddWithValue("$p", project);
            var steps = new List<string>();
            await using (var reader = await plan.ExecuteReaderAsync(Ct))
                while (await reader.ReadAsync(Ct)) steps.Add(reader.GetString(3));
            Assert.Contains(steps, s => s.Contains("SEARCH e USING COVERING INDEX sqlite_autoindex_kn_embeddings_1 (model_key=? AND text_hash=?)", StringComparison.Ordinal));
            Assert.DoesNotContain(steps, s => s.StartsWith("SCAN e", StringComparison.Ordinal));
        }

        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var statistics = (await store.GetStatisticsAsync([project], Ct))[0];
        stopwatch.Stop();
        Assert.Equal((rows + 1L, (long)rows), (statistics.Chunks, statistics.EmbeddedChunks));
        // Index lookups take milliseconds here; the nested-loop scan (9·10⁸ row visits) took minutes.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Statistics took {stopwatch.Elapsed.TotalSeconds:0.0} s.");
    }

    [Fact]
    public async Task Document_and_relation_statistics_are_read_from_covering_indexes_not_from_the_rows()
    {
        // Regression: on a project with 47 000 documents and a million relations these two counts read every document's content and every
        // relation row (15 to 40 seconds each, not cancellable), so every page with project statistics waited for them.
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "a.md", [("alpha", "a1")]), Ct);
        await using var connection = Open();
        foreach (var (sql, index) in new[]
                 {
                     (SqliteKnowledgeStore.DocumentsByKindSql, "ix_kn_documents_project_kind_stats"),
                     (SqliteKnowledgeStore.RelationsByCertaintySql, "ix_kn_relations_project_kind_certainty"),
                 })
        {
            await using var plan = connection.CreateCommand();
            plan.CommandText = "EXPLAIN QUERY PLAN " + sql.Replace("IN @projectIds", "IN ($p)", StringComparison.Ordinal);
            plan.Parameters.AddWithValue("$p", project);
            var steps = new List<string>();
            await using (var reader = await plan.ExecuteReaderAsync(Ct))
                while (await reader.ReadAsync(Ct)) steps.Add(reader.GetString(3));
            Assert.Contains(steps, s => s.Contains("USING COVERING INDEX " + index, StringComparison.Ordinal));
        }
        var statistics = (await store.GetStatisticsAsync([project], Ct))[0];
        Assert.Equal(1, statistics.Documents);
        Assert.True(statistics.ContentBytes > 0);
        Assert.NotNull(statistics.LastIndexedAt);
    }

    [Fact]
    public async Task Pending_embeddings_are_distinct_per_model_and_prune_removes_stale_vectors()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var model = NewModel();
        var oldModel = NewModel();
        var source = Guid.NewGuid();
        await store.UpsertDocumentAsync(Document(project, source, "Guide.md", [("first", "p1"), ("second", "p2"), ("second", "p2"), ("third", "p3")]), Ct);
        await store.UpsertDocumentAsync(Document(NewProject(), source, "Other.md", [("elsewhere", "p4")]), Ct);

        Assert.Equal(3, await store.CountPendingEmbeddingsAsync(model, [project], Ct));
        var pending = await store.GetPendingEmbeddingsAsync(model, [project], 2, Ct);
        Assert.Equal(["p1", "p2"], pending.Select(p => p.TextHash));
        Assert.StartsWith("Guide > Heading\nfirst", pending[0].Text, StringComparison.Ordinal);

        await store.StoreEmbeddingsAsync("test", model, Dimensions, [("p1", Unit(0)), ("p2", Unit(1))], Ct);
        await store.StoreEmbeddingsAsync("test", model, Dimensions, [("p1", Unit(2))], Ct); // existing vectors are kept
        Assert.Equal(1, await store.CountPendingEmbeddingsAsync(model, [project], Ct));
        Assert.Equal(["p3"], (await store.GetPendingEmbeddingsAsync(model, [project], 10, Ct)).Select(p => p.TextHash));
        Assert.Equal(3, await store.CountPendingEmbeddingsAsync(oldModel, [project], Ct));
        await Assert.ThrowsAsync<InvalidDataException>(() => store.StoreEmbeddingsAsync("test", model, Dimensions, [("p3", new float[3])], Ct));

        await store.StoreEmbeddingsAsync("test", oldModel, Dimensions, [("p1", Unit(0))], Ct);
        await store.StoreEmbeddingsAsync("test", model, Dimensions, [("unreferenced", Unit(3))], Ct);
        await using var connection = Open();
        Assert.Equal(["p1"], await Hashes(connection, oldModel));

        var removed = await store.PruneEmbeddingsAsync([model], Ct);
        Assert.True(removed >= 2);
        Assert.Equal(["p1", "p2"], await Hashes(connection, model));
        Assert.Empty(await Hashes(connection, oldModel));
        // Three chunks share the two remaining vectors (the text "second" occurs twice).
        Assert.Equal(3, (await store.VectorSearchAsync(new VectorSearchRequest(model, Unit(0), Filter(project), 5), Ct)).Count);
    }

    [Fact]
    public async Task Readers_are_not_blocked_by_a_concurrent_writer()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var source = Guid.NewGuid();
        var first = await store.UpsertDocumentAsync(Document(project, source, "stable.md", [("stable readable text", "w0")]), Ct);
        var writes = Task.Run(async () =>
        {
            for (var i = 1; i <= 40; i++)
                await store.UpsertDocumentAsync(Document(project, source, $"doc{i}.md", Enumerable.Range(0, 20).Select(c => ($"writer text {i} {c}", $"w{i}-{c}")).ToArray(),
                    entities: [Entity($"entity:{i}", "concept", $"Entity{i}")]), Ct);
        }, Ct);
        var reads = 0;
        while (!writes.IsCompleted)
        {
            // Every read sees a consistent snapshot: the committed document is always found completely.
            Assert.Single(await store.GetDocumentChunksAsync(first, Ct));
            Assert.NotEmpty(await store.KeywordSearchAsync(new KeywordSearchRequest("stable", Filter(project), 5), Ct));
            // Documents are written atomically: a visible document always has all of its chunks.
            foreach (var document in await store.ListDocumentsAsync(new DocumentListQuery { ProjectIds = [project], Limit = 100 }, Ct))
                Assert.Equal(document.Id == first ? 1 : 20, (await store.GetDocumentChunksAsync(document.Id, Ct)).Count);
            reads++;
        }
        await writes;
        Assert.True(reads > 0);
        Assert.Equal(41, (await store.GetStatisticsAsync([project], Ct))[0].Documents);
    }

    [Fact]
    public async Task Vectors_of_another_dimension_are_rejected_and_never_matched()
    {
        var store = await database.CreateStoreAsync();
        var project = NewProject();
        var model = NewModel();
        await store.UpsertDocumentAsync(Document(project, Guid.NewGuid(), "dims.md", [("one", "d1"), ("two", "d2")]), Ct);
        await store.StoreEmbeddingsAsync("test", model, Dimensions, [("d1", Unit(0))], Ct);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.StoreEmbeddingsAsync("test", model, Dimensions, [("d2", new float[4])], Ct));
        Assert.Equal(1, await store.CountPendingEmbeddingsAsync(model, [project], Ct));
        Assert.Empty(await store.VectorSearchAsync(new VectorSearchRequest(model, [1, 0, 0, 0], Filter(project), 5), Ct));
        Assert.Single(await store.VectorSearchAsync(new VectorSearchRequest(model, Unit(0), Filter(project), 5), Ct));
    }

    // ------------------------------------------------------------------ helpers

    private static string NewProject() => "p-" + Guid.NewGuid().ToString("N")[..12];

    private static string NewModel() => "test:model-" + Guid.NewGuid().ToString("N")[..8] + "@default";

    private static KnowledgeFilter Filter(params string[] projects) => new() { ProjectIds = projects };

    private static DocumentWrite Document(string project, Guid source, string path, (string Text, string Hash)[] chunks,
        IReadOnlyList<ExtractedEntity>? entities = null, IReadOnlyList<ExtractedRelation>? relations = null, IReadOnlyList<ExtractedSection>? sections = null,
        long? existingId = null, string kind = "markdown", DateTimeOffset? modifiedAt = null, bool uncommitted = false,
        KnowledgeScope scope = KnowledgeScope.Local, long sizeBytes = 100) =>
        Document(project, source, path, chunks.Select(c => (c.Text, c.Hash, (string?)null)).ToArray(), entities, relations, sections, existingId, kind,
            modifiedAt, uncommitted, scope, sizeBytes);

    private static DocumentWrite Document(string project, Guid source, string path, (string Text, string Hash, string? SearchText)[] chunks,
        IReadOnlyList<ExtractedEntity>? entities = null, IReadOnlyList<ExtractedRelation>? relations = null, IReadOnlyList<ExtractedSection>? sections = null,
        long? existingId = null, string kind = "markdown", DateTimeOffset? modifiedAt = null, bool uncommitted = false,
        KnowledgeScope scope = KnowledgeScope.Local, long sizeBytes = 100) => new()
    {
        ExistingId = existingId, ProjectId = project, SourceId = source, SourceName = "docs", Path = path, DocumentKey = "doc:" + path,
        Title = Path.GetFileNameWithoutExtension(path), Kind = kind, Content = string.Join("\n", chunks.Select(c => c.Text)),
        ContentHash = "hash-" + path, SizeBytes = sizeBytes, LineCount = chunks.Length, ModifiedAt = modifiedAt, Uncommitted = uncommitted,
        Scope = scope, AnalyzerFingerprint = "fp-1",
        Chunks = chunks.Select((c, i) => new ChunkWrite(i, i + 1, i + 1, c.Text, c.SearchText ?? c.Text, c.Hash, i == 0 && c.Text.StartsWith('#') ? "Orders" : "Heading", 8)).ToList(),
        Entities = entities ?? [], Relations = relations ?? [], Sections = sections ?? [],
    };

    private static ExtractedEntity Entity(string key, string kind, string name, string? container = null) =>
        new() { Key = key, Kind = kind, Name = name, ContainerKey = container, StartLine = 1, EndLine = 2, Description = "about " + name };

    private static ExtractedRelation Relation(string from, string to, string kind, Certainty certainty = Certainty.Verified) =>
        new() { FromKey = from, ToKey = to, Kind = kind, Certainty = certainty, Line = 1, Properties = new Dictionary<string, string> { ["via"] = "test" } };

    private static float[] Unit(int axis)
    {
        var vector = new float[Dimensions];
        vector[axis] = 1;
        return vector;
    }

    private static float[] Normalize(float[] vector)
    {
        var norm = MathF.Sqrt(vector.Sum(v => v * v));
        return vector.Select(v => v / norm).ToArray();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(database.ConnectionString);
        connection.Open();
        return connection;
    }

    private static async Task<T> Scalar<T>(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (T)Convert.ChangeType((await command.ExecuteScalarAsync(Ct))!, typeof(T), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<List<string>> Hashes(SqliteConnection connection, string model)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT text_hash FROM kn_embeddings WHERE model_key = $model ORDER BY text_hash";
        command.Parameters.AddWithValue("$model", model);
        var hashes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct)) hashes.Add(reader.GetString(0));
        return hashes;
    }

    private async Task<long> RowsOf(SqliteKnowledgeStore store, long documentId)
    {
        _ = store;
        await using var connection = Open();
        return await Scalar<long>(connection, $"""
            SELECT (SELECT COUNT(*) FROM kn_chunks WHERE document_id = {documentId}) + (SELECT COUNT(*) FROM kn_sections WHERE document_id = {documentId})
                 + (SELECT COUNT(*) FROM kn_entities WHERE document_id = {documentId}) + (SELECT COUNT(*) FROM kn_relations WHERE document_id = {documentId})
            """);
    }

    private static async Task<List<string>> Origins(SqliteKnowledgeStore store, string project) =>
        (await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project] }, Ct)).Select(e => e.Origin).Distinct().Order(StringComparer.Ordinal).ToList();

    private static async Task<List<string>> RelationOrigins(SqliteKnowledgeStore store, string project, params string[] keys) =>
        (await store.GetRelationsAsync(new RelationQuery { ProjectIds = [project], Keys = keys, MaxCertainty = Certainty.Unknown }, Ct))
        .Select(r => r.Origin).Distinct().Order(StringComparer.Ordinal).ToList();
}
