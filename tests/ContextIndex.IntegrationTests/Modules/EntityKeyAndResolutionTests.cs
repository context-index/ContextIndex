// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge.Graph;

namespace ContextIndex.IntegrationTests.Modules;

public sealed class EntityKeyTests
{
    [Theory]
    [InlineData("[dbo].[Orders]", "dbo.orders")]
    [InlineData("\"sales\".\"Order Lines\"", "sales.order lines")]
    [InlineData("`db`.`T`", "db.t")]
    [InlineData(" Sales . Orders ", "sales.orders")]
    [InlineData("[a.b].[c]", "a.b.c")]
    public void Sql_names_are_normalized(string input, string expected) => Assert.Equal(expected, EntityKey.SqlName(input));

    [Fact]
    public void Bracketed_parts_keep_dots_when_split() =>
        Assert.Equal(["a.b", "c"], EntityKey.SplitSqlName("[a.b].[c]"));

    [Fact]
    public void Kind_specific_keys_are_stable_and_lowercase()
    {
        Assert.Equal("table:sales.orders", EntityKey.Table("[Sales].[Orders]"));
        Assert.Equal("column:sales.orders.customerid", EntityKey.Column("Sales.Orders", "[CustomerId]"));
        Assert.Equal("index:sales.orders.ix_orders", EntityKey.Index("sales.Orders", "IX_Orders"));
        Assert.Equal("trigger:tr_x", EntityKey.Trigger("TR_X"));
        Assert.Equal("type:shop.backend.order", EntityKey.Type("Shop.Backend.Order"));
        Assert.Equal("document:docs/sub/a.md", EntityKey.Document("Docs", "sub\\A.md"));
        Assert.Equal("section:docs/a.md#l12", EntityKey.Section("document:docs/a.md", 12));
        Assert.Equal("diagram_node:docs/a.md#node1", EntityKey.DiagramNode("document:docs/a.md", "Node1"));
        Assert.Equal("feature:order management", EntityKey.Feature(" Order Management "));
        Assert.Equal("application:shop-db", EntityKey.Application("Shop-DB"));
    }

    [Theory]
    [InlineData("GET", "/api/orders/{id:int}", "endpoint:get /api/orders/{id}")]
    [InlineData("post", "api/Orders/{id?}/close/", "endpoint:post /api/orders/{id}/close")]
    [InlineData("GET", "/files/{**path}", "endpoint:get /files/{path}")]
    [InlineData("GET", "/x/{page=1}", "endpoint:get /x/{page}")]
    [InlineData("GET", "/", "endpoint:get /")]
    public void Routes_are_normalized_so_code_and_documentation_agree(string method, string route, string expected) =>
        Assert.Equal(expected, EntityKey.Endpoint(method, route));

    [Theory]
    [InlineData("table:sales.orders", "table", "orders")]
    [InlineData("method:shop.orderservice.close(int)", "method", "close")]
    [InlineData("section:docs/a.md#l12", "section", "l12")]
    [InlineData("plain", "", "plain")]
    public void Kind_prefix_and_short_name(string key, string prefix, string shortName)
    {
        Assert.Equal(prefix, EntityKey.KindPrefix(key));
        Assert.Equal(shortName, EntityKey.ShortName(key));
    }

    [Fact]
    public void Type_kinds_share_the_type_prefix() =>
        Assert.Equal("type:a.b", EntityKey.For(EntityKinds.TypeKinds.First(), "A.B"));
}

public sealed class EntityResolutionTests
{
    private static readonly string[] Projects = ["p1", "p2"];

    private static EntityRecord E(string key, string kind, string name, string project = "p1", Certainty certainty = Certainty.Verified) => new()
    {
        ProjectId = project, DocumentId = 1, DocumentPath = "schema.sql", SourceName = "db", Key = key, Kind = kind, Name = name,
        StartLine = 1, EndLine = 2, Certainty = certainty,
    };

    private static EntityResolution Resolver(params EntityRecord[] entities) => new(new FakeReader(entities));

    [Fact]
    public async Task Exact_keys_resolve_and_sql_keys_are_normalized()
    {
        var resolver = Resolver(E("table:sales.orders", "table", "Orders"), E("table:archive.orders", "table", "Orders"));
        var (key, records) = await resolver.ResolveAsync(Projects, "table:[Sales].[Orders]", null, CancellationToken.None);
        Assert.Equal("table:sales.orders", key);
        Assert.Single(records);
    }

    [Fact]
    public async Task Names_resolve_when_unique_and_qualified_names_match_the_tail()
    {
        var resolver = Resolver(E("table:sales.orders", "table", "Orders"), E("table:archive.orders", "table", "Orders"),
            E("type:shop.orderservice", "class", "OrderService"));
        Assert.Equal("type:shop.orderservice", (await resolver.ResolveAsync(Projects, "orderservice", null, CancellationToken.None)).Key);
        Assert.Equal("table:archive.orders", (await resolver.ResolveAsync(Projects, "archive.Orders", null, CancellationToken.None)).Key);
    }

    [Fact]
    public async Task Ambiguous_names_list_sorted_candidates()
    {
        var resolver = Resolver(E("table:sales.orders", "table", "Orders"), E("table:archive.orders", "table", "Orders", "p2"));
        var error = await Assert.ThrowsAsync<AmbiguousEntityException>(() => resolver.ResolveAsync(Projects, "Orders", null, CancellationToken.None));
        Assert.Equal(["table:archive.orders", "table:sales.orders"], error.Candidates.Select(c => c.Key));
        Assert.Contains("2 entities", error.Message);
    }

    [Fact]
    public async Task Preferred_kinds_and_non_diagram_definitions_break_ties()
    {
        var resolver = Resolver(E("table:sales.orders", "table", "Orders"), E("feature:orders", "feature", "Orders", certainty: Certainty.Documented));
        Assert.Equal("feature:orders", (await resolver.ResolveAsync(Projects, "Orders", ["feature"], CancellationToken.None)).Key);

        var diagram = Resolver(E("table:sales.orders", "table", "Orders"), E("diagram_node:docs/a.md#orders", EntityKinds.DiagramNode, "Orders", certainty: Certainty.Documented));
        Assert.Equal("table:sales.orders", (await diagram.ResolveAsync(Projects, "Orders", null, CancellationToken.None)).Key);
    }

    [Fact]
    public async Task Unknown_or_invalid_input_fails_clearly()
    {
        var resolver = Resolver(E("table:sales.orders", "table", "Orders"));
        await Assert.ThrowsAsync<NotFoundException>(() => resolver.ResolveAsync(Projects, "table:does.not_exist", null, CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => resolver.ResolveAsync(Projects, "Invoices", null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => resolver.ResolveAsync(Projects, "  ", null, CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => resolver.ResolveAsync(Projects, new string('x', 513), null, CancellationToken.None));
    }

    [Fact]
    public async Task Sections_and_documents_are_never_resolution_targets()
    {
        var resolver = Resolver(E("section:docs/a.md#l1", EntityKinds.Section, "Orders"), E("document:docs/orders.md", EntityKinds.Document, "Orders"));
        await Assert.ThrowsAsync<NotFoundException>(() => resolver.ResolveAsync(Projects, "Orders", null, CancellationToken.None));
    }

    [Fact]
    public void Reference_variants_cover_unresolved_spellings()
    {
        var variants = EntityResolution.ReferenceVariants("table:sales.orders");
        Assert.Contains("table:sales.orders", variants);
        Assert.Contains("any:sales.orders", variants);
        Assert.Contains("any:orders", variants);
        Assert.Contains("table:orders", variants);
        Assert.Contains("type:dart:#order", EntityResolution.ReferenceVariants("type:shop.order"));
    }

    /// <summary>In-memory entity lookup; other reader operations are not used by entity resolution.</summary>
    private sealed class FakeReader(IReadOnlyList<EntityRecord> entities) : IKnowledgeIndexReader
    {
        public Task<IReadOnlyList<EntityRecord>> FindEntitiesAsync(EntityQuery query, CancellationToken cancellationToken)
        {
            IEnumerable<EntityRecord> result = entities.Where(e => query.ProjectIds.Contains(e.ProjectId));
            if (query.Keys is { } keys) result = result.Where(e => keys.Contains(e.Key));
            if (query.ExactName is { } name) result = result.Where(e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
            if (query.Kinds is { } kinds) result = result.Where(e => kinds.Contains(e.Kind));
            return Task.FromResult<IReadOnlyList<EntityRecord>>(result.Take(query.Limit).ToList());
        }

        public Task<IReadOnlyList<ChunkScore>> KeywordSearchAsync(KeywordSearchRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ChunkScore>> VectorSearchAsync(VectorSearchRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ChunkRecord>> GetChunksAsync(IReadOnlyCollection<long> chunkIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ChunkRecord>> GetDocumentChunksAsync(long documentId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<DocumentRecord?> GetDocumentAsync(long documentId, bool includeContent, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<DocumentRecord>> GetDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<DocumentRecord?> FindDocumentByPathAsync(string projectId, string path, bool includeContent, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<DocumentRecord>> ListDocumentsAsync(DocumentListQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<RelationRecord>> GetRelationsAsync(RelationQuery query, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<SectionRecord>> GetSectionsAsync(string projectId, long? documentId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<IReadOnlyList<ProjectKnowledgeStatistics>> GetStatisticsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<StorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<long> GetGenerationAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
