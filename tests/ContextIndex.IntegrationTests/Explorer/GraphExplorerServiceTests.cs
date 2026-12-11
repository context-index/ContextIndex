// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Knowledge.Explorer;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.Storage.StorageTestSupport;

namespace ContextIndex.IntegrationTests.Explorer;

/// <summary>
/// The architecture and graph explorer on real indexes: the four views on the multi-project shop corpus (SQLite and
/// PostgreSQL), provenance on every edge, limits and truncation, cycles, per-project authorization, cross-project maps
/// across SQLite and PostgreSQL databases, partial results when a project's database fails, and project-qualified nodes.
/// </summary>
public sealed class GraphExplorerServiceTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;
    private const string OrdersTable = "e:shop-db|table:sales.orders";

    private static Task<ExplorerGraph> GetAsync(TestEnvironment env, AccessScope scope, string view, ExplorerRequest request) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<GraphExplorerService>().GetAsync(scope, view, request, Ct));

    private static void AssertEvidence(ExplorerGraph graph)
    {
        foreach (var edge in graph.Edges.Where(e => !e.Declared))
        {
            Assert.NotEmpty(edge.Evidence);
            Assert.True(edge.Count >= edge.Evidence.Count, edge.Id);
            Assert.All(edge.Evidence, e =>
            {
                Assert.False(string.IsNullOrEmpty(e.Location.Path), edge.Id);
                Assert.True(e.Location.StartLine >= 1, edge.Id);
                Assert.Contains(e.Certainty, new[] { "verified", "documented", "inferred", "unknown" });
            });
        }
        var ids = graph.Nodes.Select(n => n.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(graph.Nodes.Count, ids.Count);
        Assert.All(graph.Edges, e => Assert.True(ids.Contains(e.Source) && ids.Contains(e.Target), e.Id));
        Assert.All(graph.Nodes.Where(n => n.Parent is not null), n => Assert.Contains(n.Parent!, ids));
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_four_views_cover_the_shop_corpus_with_provenance_on_every_edge(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"));

        // Knowledge graph: project-qualified nodes; the EF entity of the backend maps to the table of the database project.
        var knowledge = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = "table:sales.orders", Depth = 2 });
        Assert.Equal(OrdersTable, knowledge.FocusId);
        Assert.True(knowledge.Nodes.Single(n => n.Id == OrdersTable).Focus);
        var mapsTo = Assert.Single(knowledge.Edges, e => e.Kind == "maps_to" && e.Target == OrdersTable);
        Assert.Equal("e:shop-backend|type:shop.backend.order", mapsTo.Source);
        Assert.True(mapsTo.CrossProject);
        Assert.Contains(knowledge.Edges, e => e.Kind == "foreign_key" && e.Source == "e:shop-db|table:sales.orderlines" && e.Verified);
        Assert.Contains(knowledge.Nodes, n => n.Id == "p:shop-db" && n.IsGroup);
        AssertEvidence(knowledge);
        Assert.Equal(["shop-backend", "shop-db", "shop-docs", "shop-mobile"], knowledge.Projects.Select(p => p.Id).Order());

        // Structure: the table's columns appear only on request.
        var structure = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = "table:sales.orders", Depth = 1, IncludeStructure = true });
        Assert.Contains(structure.Nodes, n => n.Kind == "column");
        Assert.DoesNotContain(knowledge.Nodes, n => n.Kind == "column");

        // Architecture: the controller is an API host (its endpoints nested inside), calling the service.
        var architecture = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Architecture, new ExplorerRequest());
        var controller = architecture.Nodes.Single(n => n.Label == "OrdersController");
        Assert.Equal(ExplorerRoles.Api, controller.Role);
        Assert.Contains(architecture.Nodes, n => n.Kind == "endpoint" && n.Parent == controller.Id);
        Assert.Contains(architecture.Edges, e => e.Source == controller.Id && e.Kind == "calls" && architecture.Nodes.Single(n => n.Id == e.Target).Label == "OrderService");
        Assert.Contains(architecture.Nodes, n => n.Category == ExplorerCategories.Module && n.Id == "m:shop-db/schema");
        Assert.Equal("inferred", architecture.Nodes.Single(n => n.Label == "OrderService").RoleCertainty);
        Assert.DoesNotContain(architecture.Edges, e => e.Kind == GraphExplorerService.ImplementedBy);
        Assert.True(architecture.Completeness.ExcludedInferred > 0);
        AssertEvidence(architecture);

        // With inferred relations: the mobile client's endpoints match the backend's through the project link (never merged).
        var inferred = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Architecture, new ExplorerRequest { MinimumCertainty = "inferred" });
        var contract = Assert.Single(inferred.Edges, e => e.Kind == GraphExplorerService.ImplementedBy && e.Source == "e:shop-mobile|endpoint:post /api/orders/{id}/close");
        Assert.Equal("e:shop-backend|endpoint:post /api/orders/{id}/close", contract.Target);
        Assert.Equal("inferred", contract.Certainty);
        Assert.Equal(GraphExplorerService.LinkKeyResolution, contract.Resolution);
        Assert.True(contract.CrossBoundary);

        // File graph: the backend file uses the table of the database project; focus shows dependencies of one file.
        var files = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Files, new ExplorerRequest { Projects = ["shop-backend"] });
        var ordersFile = files.Nodes.Single(n => n.Label == "Orders.cs");
        Assert.Equal(ExplorerCategories.File, ordersFile.Category);
        Assert.Equal("s:shop-backend/src", ordersFile.Parent);
        Assert.Contains(files.Edges, e => e.Source == ordersFile.Id && e.Target == OrdersTable && e.Kind == "maps_to" && e.CrossProject);
        AssertEvidence(files);
        var schema = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Files, new ExplorerRequest { Projects = ["shop-db"], Focus = "schema/schema.sql" });
        Assert.Equal("f:shop-db/schema/schema.sql", schema.FocusId);
        Assert.Contains(schema.Edges, e => e.Source == "p:shop-backend" && e.Target == schema.FocusId);
        Assert.Contains(schema.Edges, e => e.Source == "p:shop-docs" && e.Target == schema.FocusId);
        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(env, TestEnvironment.Admin, ExplorerViews.Files, new ExplorerRequest { Projects = ["shop-db"], Focus = "nope.sql" }));
        await Assert.ThrowsAsync<ArgumentException>(() => GetAsync(env, TestEnvironment.Admin, ExplorerViews.Files, new ExplorerRequest()));

        // Cross-project map: every project with its database, configured links, resolved relations; details per project.
        var cross = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.CrossProject, new ExplorerRequest());
        Assert.Equal(4, cross.Nodes.Count(n => n.Category == ExplorerCategories.Project));
        Assert.All(cross.Nodes, n => Assert.False(string.IsNullOrEmpty(n.Storage)));
        Assert.Equal(4, cross.Edges.Count(e => e.Declared));
        Assert.Contains(cross.Edges, e => e.Source == "p:shop-backend" && e.Target == "p:shop-db" && e.Kind == "maps_to" && !e.Declared && e.Aggregated);
        Assert.Contains(cross.Edges, e => e.Source == "p:shop-docs" && e.Target == "p:shop-db" && e.Kind == "reads");
        AssertEvidence(cross);
        var details = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.CrossProject, new ExplorerRequest { Focus = "shop-backend" });
        Assert.Contains(details.Edges, e => e.Source == "e:shop-backend|type:shop.backend.order" && e.Target == OrdersTable);
        Assert.Equal("p:shop-backend", details.Nodes.Single(n => n.Id == "e:shop-backend|type:shop.backend.order").Parent);
        Assert.Equal("p:shop-db", details.Nodes.Single(n => n.Id == OrdersTable).Parent);

        // Mermaid export.
        var mermaid = ExplorerMermaid.Render(knowledge);
        Assert.StartsWith("flowchart LR", mermaid, StringComparison.Ordinal);
        Assert.Contains("subgraph", mermaid, StringComparison.Ordinal);
        Assert.Contains("maps_to", mermaid, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_project_is_authorized_individually()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"));
        var reader = Reader("shop-backend");

        var cross = await GetAsync(env, reader, ExplorerViews.CrossProject, new ExplorerRequest());
        Assert.Equal(["p:shop-backend"], cross.Nodes.Select(n => n.Id));
        Assert.Empty(cross.Edges);

        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(env, reader, ExplorerViews.Knowledge, new ExplorerRequest { Focus = "table:sales.orders" }));
        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(env, reader, ExplorerViews.Architecture, new ExplorerRequest { Projects = ["shop-db"] }));
        await Assert.ThrowsAsync<NotFoundException>(() => GetAsync(env, reader, ExplorerViews.Files, new ExplorerRequest { Projects = ["shop-db"] }));

        // Relations resolved into an unreadable project are shown as unresolved references, not as nodes of that project.
        var files = await GetAsync(env, reader, ExplorerViews.Files, new ExplorerRequest { Projects = ["shop-backend"] });
        Assert.DoesNotContain(files.Nodes, n => n.ProjectId == "shop-db");
        Assert.True(files.Completeness.UnresolvedReferences > 0);
        var knowledge = await GetAsync(env, reader, ExplorerViews.Knowledge, new ExplorerRequest { Focus = "type:shop.backend.order", Depth = 3 });
        Assert.All(knowledge.Nodes, n => Assert.Equal("shop-backend", n.ProjectId));
        var architecture = await GetAsync(env, reader, ExplorerViews.Architecture, new ExplorerRequest());
        Assert.All(architecture.Nodes, n => Assert.Equal("shop-backend", n.ProjectId));
        Assert.Equal(["shop-backend"], architecture.Projects.Select(p => p.Id));

        // The administrator sees the same view with the other projects.
        var admin = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = "type:shop.backend.order", Depth = 3 });
        Assert.Contains(admin.Nodes, n => n.ProjectId == "shop-db");
    }

    [Fact]
    public async Task Limits_truncate_with_warnings_and_cycles_are_detected()
    {
        await using var env = await TestEnvironment.CreateAsync();
        const string project = "cyc";
        string M(string type) => ExplorerTestData.MethodKey(project, type, "Run");
        // a.cs: A.Run → B.Run; b.cs: B.Run → C.Run; c.cs: C.Run → A.Run and → D.Run; d.cs: D (leaf).
        await ExplorerTestData.WriteProjectAsync(env, project,
        [
            new SyntheticFile("core/a.cs", [new SyntheticType("A", ["Run"], [("Run", M("B"))])]),
            new SyntheticFile("core/b.cs", [new SyntheticType("B", ["Run"], [("Run", M("C"))])]),
            new SyntheticFile("feature/c.cs", [new SyntheticType("C", ["Run"], [("Run", M("A")), ("Run", M("D"))])]),
            new SyntheticFile("feature/d.cs", [new SyntheticType("D", ["Run"], [])]),
        ]);

        var knowledge = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = M("A"), Depth = 4 });
        Assert.True(knowledge.Completeness.CyclesDetected);
        var cycle = Assert.Single(knowledge.Cycles);
        Assert.Equal(4, cycle.Count);
        Assert.Equal(cycle[0], cycle[^1]);
        Assert.Equal(3, knowledge.Edges.Count(e => e.InCycle));
        Assert.False(knowledge.Edges.Single(e => e.Target == $"e:{project}|{M("D")}").InCycle);

        // File level: a.cs → b.cs → c.cs → a.cs is a cycle of files as well (directories open automatically).
        var files = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Files, new ExplorerRequest { Projects = [project] });
        Assert.Contains(files.Edges, e => e.Source == $"f:{project}/src/core/a.cs" && e.Target == $"f:{project}/src/core/b.cs" && e.Kind == "calls" && e.Aggregated && e.InCycle);
        Assert.True(files.Completeness.CyclesDetected);
        // Collapsed directories summarize their files' dependencies.
        var collapsed = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Files, new ExplorerRequest { Projects = [project], Focus = "core/a.cs", Direction = "outgoing" });
        Assert.Contains(collapsed.Edges, e => e.Source == $"f:{project}/src/core/a.cs" && e.Target == $"f:{project}/src/core/b.cs");

        // Node and edge limits: the result is truncated and says so.
        var small = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = M("A"), Depth = 4, MaxNodes = 2 });
        Assert.True(small.Nodes.Count <= 2);
        Assert.True(small.Completeness.Truncated);
        Assert.True(small.Completeness.OmittedNodes > 0);
        Assert.Contains(small.Completeness.Notes, n => n.Contains("node limit", StringComparison.Ordinal));
        var fewEdges = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = M("A"), Depth = 4, MaxEdges = 1 });
        Assert.Single(fewEdges.Edges);
        Assert.True(fewEdges.Completeness.OmittedEdges > 0);
        // Depth 1 reaches only the direct neighbours and reports the depth limit.
        var shallow = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = M("A"), Depth = 1 });
        Assert.Equal(3, shallow.Nodes.Count);
        Assert.True(shallow.Completeness.DepthLimitReached);
        Assert.All(shallow.Nodes.Where(n => n.Distance == 1), n => Assert.True(n.Expandable));
        // Lazy expansion: one more level around B in the outgoing direction.
        var expanded = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest
        {
            Focus = M("A"), Depth = 1, Direction = "outgoing", Expand = ["out:" + $"e:{project}|{M("B")}"],
        });
        Assert.Contains(expanded.Nodes, n => n.Id == $"e:{project}|{M("C")}");
        await Assert.ThrowsAsync<ArgumentException>(() => GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge,
            new ExplorerRequest { Focus = M("A"), Expand = Enumerable.Range(0, 41).Select(i => "x" + i).ToList() }));
        await Assert.ThrowsAsync<ArgumentException>(() => GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest()));
        await Assert.ThrowsAsync<ArgumentException>(() => GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = M("A"), Direction = "sideways" }));
        await Assert.ThrowsAsync<ArgumentException>(() => GetAsync(env, TestEnvironment.Admin, "graph", new ExplorerRequest()));

        // Kind filter: methods only, the focus is always kept.
        var classes = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = M("A"), Depth = 4, EntityKinds = ["class"] });
        Assert.Single(classes.Nodes);
        Assert.True(classes.Completeness.FilteredNodes > 0);

        // Cancellation.
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<GraphExplorerService>()
            .GetAsync(TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = M("B"), Depth = 3 }, cancelled.Token)));
    }

    [Fact]
    public async Task Equal_keys_in_unlinked_projects_are_never_merged()
    {
        await using var env = await TestEnvironment.CreateAsync();
        // Two copies of the same code in two projects without a project link.
        foreach (var project in new[] { "left", "right" })
        {
            await ExplorerTestData.WriteProjectAsync(env, project,
            [
                new SyntheticFile("shared.cs", [new SyntheticType("Shared", ["Run"], [("Run", "method:common.helper.run()")])]),
                new SyntheticFile("helper.cs", [new SyntheticType("Helper", ["Run"], [])]),
            ], ns: "common");
        }
        // The same key is defined in both projects: two separate nodes, each connected only within its own project.
        var knowledge = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = "type:common.shared", Depth = 3, IncludeStructure = true });
        Assert.Contains(knowledge.Nodes, n => n.Id == "e:left|type:common.shared" && n.Focus);
        Assert.Contains(knowledge.Nodes, n => n.Id == "e:right|type:common.shared" && n.Focus);
        var projectOf = knowledge.Nodes.ToDictionary(n => n.Id, n => n.ProjectId);
        Assert.NotEmpty(knowledge.Edges);
        Assert.All(knowledge.Edges, e => Assert.Equal(projectOf[e.Source], projectOf[e.Target]));
        var single = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = "e:left|type:common.shared", Depth = 3, IncludeStructure = true });
        Assert.All(single.Nodes.Where(n => !n.IsGroup), n => Assert.Equal("left", n.ProjectId));
        var cross = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.CrossProject, new ExplorerRequest());
        Assert.Empty(cross.Edges);
    }

    [Fact]
    public async Task Cross_project_map_spans_sqlite_and_postgresql_databases()
    {
        await using var env = await TestEnvironment.CreateAsync(database: TestDatabase.PostgreSql,
            settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:Storage:AllowSharedStorage"] = "true" });
        // The database project lives in the shared PostgreSQL database, the others in their own SQLite databases.
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"),
            project => project == "shop-db" ? new ProjectStorageRequest { Provider = "shared" } : new ProjectStorageRequest { Provider = "sqlite" });

        var cross = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.CrossProject, new ExplorerRequest());
        Assert.Equal(ProjectStorageLabels.SharedPostgreSql, cross.Nodes.Single(n => n.Id == "p:shop-db").Storage);
        Assert.Equal(ProjectStorageLabels.Sqlite, cross.Nodes.Single(n => n.Id == "p:shop-backend").Storage);
        Assert.Contains(cross.Edges, e => e.Source == "p:shop-backend" && e.Target == "p:shop-db" && !e.Declared);
        Assert.Contains(cross.Edges, e => e.Source == "p:shop-docs" && e.Target == "p:shop-db" && !e.Declared);
        Assert.Empty(cross.FailedProjects);

        var knowledge = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Knowledge, new ExplorerRequest { Focus = "table:sales.orders", Depth = 2 });
        Assert.Contains(knowledge.Edges, e => e.Source == "e:shop-backend|type:shop.backend.order" && e.Target == OrdersTable && e.CrossProject);
        Assert.Equal([ProjectStorageLabels.SharedPostgreSql, ProjectStorageLabels.Sqlite],
            knowledge.Projects.Select(p => p.Storage!).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_failing_project_database_gives_a_partial_graph()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"));
        var docs = Assert.Single(await DatabasesAsync(env, "shop-docs"));
        await env.Services.GetRequiredService<KnowledgeStorePool>().CloseAsync(docs.Id);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "-wal", "-shm" }) File.Delete(SqliteFile(env, docs) + suffix);
        await File.WriteAllBytesAsync(SqliteFile(env, docs), Enumerable.Repeat((byte)0x5A, 8192).ToArray());

        var cross = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.CrossProject, new ExplorerRequest());
        Assert.True(cross.Partial);
        Assert.Equal("shop-docs", Assert.Single(cross.FailedProjects).ProjectId);
        Assert.Equal("failed", cross.Nodes.Single(n => n.Id == "p:shop-docs").Status);
        Assert.Contains(cross.Edges, e => e.Source == "p:shop-backend" && e.Target == "p:shop-db" && !e.Declared);

        var architecture = await GetAsync(env, TestEnvironment.Admin, ExplorerViews.Architecture, new ExplorerRequest());
        Assert.Contains(architecture.FailedProjects, f => f.ProjectId == "shop-docs");
        Assert.Contains(architecture.Nodes, n => n.Label == "OrdersController");
    }
}
