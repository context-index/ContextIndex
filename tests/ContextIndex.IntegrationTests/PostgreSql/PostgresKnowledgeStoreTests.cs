// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>PostgreSQL + pgvector knowledge store against a real server (skipped unless CONTEXTINDEX_TEST_POSTGRES is set).</summary>
public sealed class PostgresKnowledgeStoreTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    private const int Dimensions = 8;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [PostgresFact]
    public async Task Migrations_apply_on_an_empty_database_and_initialization_is_idempotent()
    {
        Assert.Contains(database.PendingBeforeMigration, m => m.EndsWith("_InitialCreate", StringComparison.Ordinal));
        Assert.Contains(database.PendingBeforeMigration, m => m.EndsWith("_KnowledgeSchemaV1", StringComparison.Ordinal));
        Assert.Equal(database.PendingBeforeMigration, database.AppliedMigrations);

        await using (var db = database.CreateDbContext())
        {
            Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
            // Management tables work with timestamptz (UTC DateTimeOffset values).
            var id = "p" + Guid.NewGuid().ToString("N")[..10];
            db.Projects.Add(new Project { Id = id, Name = id });
            await db.SaveChangesAsync(Ct);
            var saved = await db.Projects.AsNoTracking().SingleAsync(p => p.Id == id, Ct);
            Assert.Equal(TimeSpan.Zero, saved.CreatedAt.Offset);
        }

        await using var store = await database.CreateStoreAsync();
        await store.InitializeAsync(Ct);
        Assert.Equal(KnowledgeSchemaVersion.Current.ToString(System.Globalization.CultureInfo.InvariantCulture), await store.GetMetaAsync("test", "schema_version", Ct));
        // The EF Core migrations bring the shared knowledge tables to the current version, keyword index included.
        Assert.Equal("done", await store.GetMetaAsync("test", "search_vector_backfill", Ct));
        await store.SetMetaAsync("test", "test.key", "a", Ct);
        await store.SetMetaAsync("test", "test.key", "b", Ct);
        Assert.Equal("b", await store.GetMetaAsync("test", "test.key", Ct));
        Assert.Null(await store.GetMetaAsync("test", "test.missing", Ct));

        await using var connection = await store.DataSource.OpenConnectionAsync(Ct);
        Assert.Equal("t", await Scalar<string>(connection, "SELECT CASE WHEN EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'vector') THEN 't' ELSE 'f' END"));
        Assert.Equal(1L, await Scalar<long>(connection,
            "SELECT COUNT(*) FROM information_schema.columns WHERE table_name = 'kn_chunks' AND column_name = 'tsv' AND is_generated = 'ALWAYS'"));
        Assert.Equal(1L, await Scalar<long>(connection, "SELECT COUNT(*) FROM pg_indexes WHERE indexname = 'ix_kn_relations_target'"));
        Assert.Equal(1L, await Scalar<long>(connection, "SELECT COUNT(*) FROM pg_indexes WHERE indexname = 'ix_kn_chunks_search_vector'"));

        var info = await store.GetStorageInfoAsync(Ct);
        Assert.Equal("PostgreSQL", info.Provider);
        Assert.True(info.DatabaseSizeBytes > 0);
        Assert.Contains("pgvector", info.Description, StringComparison.Ordinal);

        var (success, message) = await new PostgreSqlProviderModule().TestConnectionAsync(database.ConnectionString!, Ct);
        Assert.True(success, message);
        Assert.Contains("pgvector", message, StringComparison.Ordinal);
        var (failed, _) = await new PostgreSqlProviderModule().TestConnectionAsync("Host=127.0.0.1;Port=1;Timeout=2", Ct);
        Assert.False(failed);
    }

    [PostgresFact]
    public async Task Upsert_document_round_trips_chunks_sections_entities_and_relations()
    {
        await using var store = await database.CreateStoreAsync();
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
        Assert.Contains("�", document.Content, StringComparison.Ordinal); // NUL is not storable in PostgreSQL text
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

    [PostgresFact]
    public async Task Concurrent_document_upserts_are_isolated_transactions()
    {
        await using var store = await database.CreateStoreAsync();
        var project = NewProject();
        var source = Guid.NewGuid();
        var generation = await store.GetGenerationAsync(Ct);
        var ids = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => store.UpsertDocumentAsync(
            Document(project, source, $"doc{i}.md", [($"Concurrent text {i}", $"h-c{i}")], entities: [Entity($"entity:{i}", "concept", $"Entity{i}")]), Ct)));
        Assert.Equal(8, ids.Distinct().Count());
        Assert.True(await store.GetGenerationAsync(Ct) >= generation + 8);
        Assert.Equal(8, (await store.GetStatisticsAsync([project], Ct))[0].Chunks);
    }

    [PostgresFact]
    public async Task Keyword_search_matches_terms_prefixes_and_identifiers_within_filters()
    {
        await using var store = await database.CreateStoreAsync();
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
        Assert.Equal("'orders':* | 'xy'", PostgresKnowledgeStore.BuildTsQuery("orders' & !(xy:*) <-> '"));
    }

    [PostgresFact]
    public async Task Vector_search_returns_the_nearest_chunk_first_and_respects_filters()
    {
        await using var store = await database.CreateStoreAsync();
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

    [PostgresFact]
    public async Task Large_models_use_the_hnsw_index_and_match_exact_search()
    {
        await using var store = await database.CreateStoreAsync();
        await using var exactStore = await database.CreateStoreAsync();
        store.ApproximateSearchThreshold = 0;
        var model = NewModel();
        var a = NewProject();
        var b = NewProject();
        var source = Guid.NewGuid();
        var random = new Random(42);
        var vectors = new List<(string TextHash, float[] Vector)>();
        foreach (var (project, prefix) in new[] { (a, "ha"), (b, "hb") })
        {
            var chunks = Enumerable.Range(0, 120).Select(i => ($"chunk {prefix} {i}", $"{prefix}{i}")).ToArray();
            await store.UpsertDocumentAsync(Document(project, source, prefix + ".md", chunks), Ct);
            vectors.AddRange(chunks.Select(c => (c.Item2, Normalize(Enumerable.Range(0, Dimensions).Select(_ => (float)(random.NextDouble() * 2 - 1)).ToArray()))));
        }
        await store.StoreEmbeddingsAsync("test", model, Dimensions, vectors, Ct);

        var indexName = PostgresKnowledgeStore.VectorIndexName(model, Dimensions);
        await using (var connection = await store.DataSource.OpenConnectionAsync(Ct))
        {
            var definition = await Scalar<string>(connection, $"SELECT indexdef FROM pg_indexes WHERE indexname = '{indexName}'");
            Assert.Contains("hnsw", definition, StringComparison.Ordinal);
            Assert.Contains("vector(8)", definition, StringComparison.Ordinal);
            Assert.Contains("vector_cosine_ops", definition, StringComparison.Ordinal);

            // The approximate query shape can be served by the partial expression index.
            await using var tx = await connection.BeginTransactionAsync(Ct);
            await using (var settings = new NpgsqlCommand("SET LOCAL enable_seqscan = off", connection, tx)) await settings.ExecuteNonQueryAsync(Ct);
            await using var explain = PostgresKnowledgeStore.CreateVectorSearchCommand(connection, tx,
                new VectorSearchRequest(model, vectors[0].Vector, Filter(a, b), 10), 10, approximate: true);
            explain.CommandText = "EXPLAIN " + explain.CommandText;
            var plan = new List<string>();
            await using (var reader = await explain.ExecuteReaderAsync(Ct))
                while (await reader.ReadAsync(Ct)) plan.Add(reader.GetString(0));
            Assert.Contains(plan, line => line.Contains(indexName, StringComparison.Ordinal));
            await tx.RollbackAsync(Ct);
        }

        foreach (var probe in new[] { 0, 7, 130, 239 })
        {
            var request = new VectorSearchRequest(model, vectors[probe].Vector, Filter(a, b), 10);
            var approximate = await store.VectorSearchAsync(request, Ct);
            var exact = await exactStore.VectorSearchAsync(request, Ct);
            Assert.Equal(10, approximate.Count);
            Assert.Equal(exact[0].ChunkId, approximate[0].ChunkId);
            Assert.InRange(approximate[0].Score, 0.999, 1.0001);
            Assert.True(approximate.Select(r => r.ChunkId).Intersect(exact.Select(r => r.ChunkId)).Count() >= 9);
        }
        var onlyB = await store.VectorSearchAsync(new VectorSearchRequest(model, vectors[0].Vector, Filter(b), 10), Ct);
        var exactB = await exactStore.VectorSearchAsync(new VectorSearchRequest(model, vectors[0].Vector, Filter(b), 10), Ct);
        Assert.Equal(10, onlyB.Count);
        Assert.Equal(exactB[0].ChunkId, onlyB[0].ChunkId);
        var documentB = (await store.FindDocumentByPathAsync(b, "hb.md", false, Ct))!.Id;
        Assert.All(onlyB, r => Assert.Equal(documentB, r.DocumentId));
        Assert.Equal(5, store.ApproximateSearches);
        Assert.Equal(0, exactStore.ApproximateSearches);
    }

    [PostgresFact]
    public async Task ReplaceAnalysis_leaves_unchanged_facts_untouched_when_asked()
    {
        await using var store = await database.CreateStoreAsync();
        await ContextIndex.IntegrationTests.Storage.AnalysisReplacementScenario.RunAsync(store);
    }

    [PostgresFact]
    public async Task ReplaceAnalysis_replaces_facts_of_the_same_origin_only()
    {
        await using var store = await database.CreateStoreAsync();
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

    [PostgresFact]
    public async Task Resolutions_update_targets_and_incoming_relations_use_the_resolved_key()
    {
        await using var store = await database.CreateStoreAsync();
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

    [PostgresFact]
    public async Task Deleting_documents_sources_and_projects_cascades()
    {
        await using var store = await database.CreateStoreAsync();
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

    [PostgresFact]
    public async Task Statistics_count_documents_chunks_facts_sections_and_embeddings()
    {
        await using var store = await database.CreateStoreAsync();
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

    [PostgresFact]
    public async Task Statistics_are_cached_until_the_knowledge_or_its_embeddings_change()
    {
        await using var store = await database.CreateStoreAsync();
        var project = NewProject();
        var model = NewModel();
        var source = Guid.NewGuid();
        await store.UpsertDocumentAsync(Document(project, source, "a.md", [("cached one", "c1"), ("cached two", "c2")]), Ct);
        var first = (await store.GetStatisticsAsync([project], Ct))[0];
        var computed = store.StatisticsComputations;
        // Repeated page loads are served from the cache.
        for (var i = 0; i < 3; i++) Assert.Equal(first, (await store.GetStatisticsAsync([project], Ct))[0]);
        Assert.Equal(computed, store.StatisticsComputations);
        // A new embedding (no generation bump) and a document write both invalidate it.
        await store.StoreEmbeddingsAsync(project, model, Dimensions, [("c1", Unit(0))], Ct);
        Assert.Equal(1, (await store.GetStatisticsAsync([project], Ct))[0].EmbeddedChunks);
        await store.UpsertDocumentAsync(Document(project, source, "b.md", [("cached three", "c3")]), Ct);
        Assert.Equal(3, (await store.GetStatisticsAsync([project], Ct))[0].Chunks);
        Assert.Equal(computed + 2, store.StatisticsComputations);
    }

    /// <summary>
    /// IDF-weighted keyword ranking: a chunk with the rare query terms beats chunks that repeat a frequent one. Plain
    /// ts_rank_cd over the OR of all terms ranked the "the"-heavy chunks first.
    /// </summary>
    [PostgresFact]
    public async Task Keyword_search_weights_rare_terms_above_frequent_ones()
    {
        await using var store = await database.CreateStoreAsync();
        var project = NewProject();
        var source = Guid.NewGuid();
        for (var i = 0; i < 30; i++)
            await store.UpsertDocumentAsync(Document(project, source, $"filler{i:D2}.md",
                [($"the the the the the of the of the check {i} the of the", $"f{i}")]), Ct);
        var target = await store.UpsertDocumentAsync(Document(project, source, "mrz.md",
            [("the passport mrz check digits are validated here", "target")]), Ct);
        var hits = await store.KeywordSearchAsync(new KeywordSearchRequest("where are the check digits of a passport MRZ validated", Filter(project), 10), Ct);
        Assert.Equal(target, hits[0].DocumentId);
        Assert.True(hits[0].Score > 2 * hits[1].Score, $"{hits[0].Score} vs {hits[1].Score}");
        Assert.Equal(hits.OrderByDescending(h => h.Score).ThenBy(h => h.ChunkId).Select(h => h.ChunkId), hits.Select(h => h.ChunkId));
        // A query of only frequent words still finds its chunks.
        Assert.Equal(10, (await store.KeywordSearchAsync(new KeywordSearchRequest("the of", Filter(project), 10), Ct)).Count);
        // The term statistics decompose the score (corpus-wide re-scoring of several PostgreSQL databases relies on it).
        var detailed = await store.KeywordSearchWithCorpusStatisticsAsync(new KeywordSearchRequest("passport mrz the", Filter(project), 10), Ct);
        Assert.Equal(3, detailed.TermRows.Count);
        Assert.True(detailed.Rows >= 31);
        foreach (var hit in detailed.Hits)
            Assert.Equal(hit.Hit.Score, hit.TermWeights.Select((w, t) => w * KeywordCorpusResult.Bm25Idf(detailed.Rows, detailed.TermRows[t])).Sum(), 1e-9);
        Assert.Equal(target, detailed.Hits[0].Hit.DocumentId);
    }


    [PostgresFact]
    public async Task Pending_embeddings_are_distinct_per_model_and_prune_removes_stale_vectors()
    {
        await using var store = await database.CreateStoreAsync();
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
        await using var connection = await store.DataSource.OpenConnectionAsync(Ct);
        var oldIndex = PostgresKnowledgeStore.VectorIndexName(oldModel, Dimensions);
        Assert.Equal(1L, await Scalar<long>(connection, $"SELECT COUNT(*) FROM pg_indexes WHERE indexname = '{oldIndex}'"));

        var removed = await store.PruneEmbeddingsAsync([model], Ct);
        Assert.True(removed >= 2);
        Assert.Equal(["p1", "p2"], await Hashes(connection, model));
        Assert.Empty(await Hashes(connection, oldModel));
        Assert.Equal(0L, await Scalar<long>(connection, $"SELECT COUNT(*) FROM pg_indexes WHERE indexname = '{oldIndex}'"));
        Assert.Equal(1L, await Scalar<long>(connection,
            $"SELECT COUNT(*) FROM pg_indexes WHERE indexname = '{PostgresKnowledgeStore.VectorIndexName(model, Dimensions)}'"));
        // Three chunks share the two remaining vectors (the text "second" occurs twice).
        Assert.Equal(3, (await store.VectorSearchAsync(new VectorSearchRequest(model, Unit(0), Filter(project), 5), Ct)).Count);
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

    private static async Task<T> Scalar<T>(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static async Task<List<string>> Hashes(NpgsqlConnection connection, string model)
    {
        await using var command = new NpgsqlCommand("SELECT text_hash FROM kn_embeddings WHERE model_key = $1 ORDER BY text_hash", connection);
        command.Parameters.Add(new NpgsqlParameter { Value = model });
        var hashes = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct)) hashes.Add(reader.GetString(0));
        return hashes;
    }

    private static async Task<long> RowsOf(PostgresKnowledgeStore store, long documentId)
    {
        await using var connection = await store.DataSource.OpenConnectionAsync(Ct);
        return await Scalar<long>(connection, $"""
            SELECT (SELECT COUNT(*) FROM kn_chunks WHERE document_id = {documentId}) + (SELECT COUNT(*) FROM kn_sections WHERE document_id = {documentId})
                 + (SELECT COUNT(*) FROM kn_entities WHERE document_id = {documentId}) + (SELECT COUNT(*) FROM kn_relations WHERE document_id = {documentId})
            """);
    }

    private static async Task<List<string>> Origins(PostgresKnowledgeStore store, string project) =>
        (await store.FindEntitiesAsync(new EntityQuery { ProjectIds = [project] }, Ct)).Select(e => e.Origin).Distinct().Order(StringComparer.Ordinal).ToList();

    private static async Task<List<string>> RelationOrigins(PostgresKnowledgeStore store, string project, params string[] keys) =>
        (await store.GetRelationsAsync(new RelationQuery { ProjectIds = [project], Keys = keys, MaxCertainty = Certainty.Unknown }, Ct))
        .Select(r => r.Origin).Distinct().Order(StringComparer.Ordinal).ToList();
}
