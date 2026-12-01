// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Git;

/// <summary>
/// A Git working tree with committed SQL, an untracked (uncommitted) view and a duplicated procedure (committed and
/// uncommitted evidence for the same relation), plus a plain approved folder with the reviewed schema.
/// </summary>
public sealed class GraphEvidenceFixture : IAsyncLifetime
{
    public const string Schema = """
        CREATE TABLE dbo.Customers (
            Id INT NOT NULL PRIMARY KEY,
            Name NVARCHAR(100) NOT NULL
        );

        CREATE TABLE dbo.Orders (
            Id INT NOT NULL PRIMARY KEY,
            CustomerId INT NOT NULL
        );
        """;

    public const string Report = """
        CREATE PROCEDURE dbo.OrderReport
        AS
        BEGIN
            SELECT o.Id, o.CustomerId FROM dbo.Orders o;
        END
        """;

    public string Root { get; } = TestPaths.NewTempDirectory("ci-graph-evidence-");
    public string Repository => Path.Combine(Root, "app");
    public string Approved => Path.Combine(Root, "approved");

    public ValueTask InitializeAsync()
    {
        if (!GitFixture.GitAvailable) return ValueTask.CompletedTask;
        Directory.CreateDirectory(Repository);
        GitFixture.Run(Repository, "init", "-q", "-b", "main");
        GitFixture.Write(Repository, "db/schema.sql", Schema);
        GitFixture.Write(Repository, "db/report.sql", Report);
        GitFixture.Run(Repository, "add", "-A");
        GitFixture.Run(Repository, "commit", "-q", "-m", "schema and report");

        // Local work in progress: an untracked view (a new relation) and an untracked copy of the committed procedure
        // (the same relation with committed and uncommitted evidence).
        GitFixture.Write(Repository, "db/summary.sql", """
            CREATE VIEW dbo.OrderSummary
            AS
            SELECT o.Id, c.Name FROM dbo.Orders o JOIN dbo.Customers c ON c.Id = o.CustomerId;
            """);
        GitFixture.Write(Repository, "db/report-draft.sql", Report);

        Directory.CreateDirectory(Path.Combine(Approved, "db"));
        File.WriteAllText(Path.Combine(Approved, "db", "schema.sql"), Schema);
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        TestPaths.TryDeleteDirectory(Root);
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Graph, entity and table queries keep local/uncommitted and approved knowledge apart: evidence carries scope, branch,
/// commit and the uncommitted flag, results backed only by uncommitted changes are labelled, and approvedOnly,
/// committedOnly and branch filter facts by their evidence documents — on SQLite and PostgreSQL.
/// </summary>
public sealed class GraphEvidenceFilterTests(GraphEvidenceFixture repo) : IClassFixture<GraphEvidenceFixture>
{
    private const string Orders = "table:dbo.orders";
    private const string View = "view:dbo.ordersummary";
    private const string Procedure = "procedure:dbo.orderreport";

    private async Task<TestEnvironment> CreateAsync(TestDatabase database)
    {
        Assert.SkipUnless(GitFixture.GitAvailable, "The git CLI is not installed.");
        var env = await TestEnvironment.CreateAsync(database: database);
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = "evidence", Name = "evidence", IndexingMode = IndexingMode.Manual,
            Folders =
            [
                new SourceFolder { Name = "app", Path = repo.Repository, Kind = SourceKind.Code, GitMode = GitMode.Auto },
                new SourceFolder { Name = "central", Path = repo.Approved, Kind = SourceKind.Code, GitMode = GitMode.None, Scope = KnowledgeScope.Approved },
            ],
        }, CancellationToken.None));
        var run = await env.IndexAsync("evidence");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        return env;
    }

    private static Task<GraphResult> TraceAsync(TestEnvironment env, TraceRequest request) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().TraceAsync(TestEnvironment.Admin, request, CancellationToken.None));

    private static TraceRequest Upstream(bool committedOnly = false, bool approvedOnly = false, string? branch = null) => new()
    {
        Key = Orders, Direction = TraversalDirection.Upstream, Depth = 2, Projects = ["evidence"],
        CommittedOnly = committedOnly, ApprovedOnly = approvedOnly, Branch = branch,
    };

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Uncommitted_relation_is_visible_and_labelled_by_default_and_excluded_with_committedOnly(TestDatabase database)
    {
        await using var env = await CreateAsync(database);

        var all = await TraceAsync(env, Upstream());
        var viewEdge = Assert.Single(all.Edges, e => e.From == View && e.To == Orders);
        Assert.True(viewEdge.UncommittedOnly);
        Assert.True(viewEdge.LocalOnly);
        Assert.True(viewEdge.Evidence.Uncommitted);
        Assert.Equal("local", viewEdge.Evidence.Scope);
        Assert.Equal("main", viewEdge.Evidence.Branch);
        Assert.False(string.IsNullOrEmpty(viewEdge.Evidence.Commit));
        Assert.Equal("db/summary.sql", viewEdge.Evidence.Path);
        Assert.True(Assert.Single(all.Nodes, n => n.Key == View).UncommittedOnly);
        Assert.Contains(all.Completeness.Notes, n => n.Contains("uncommitted", StringComparison.Ordinal));

        // Mixed evidence: the procedure's read of dbo.Orders is committed (report.sql) and uncommitted (report-draft.sql).
        var procedureEdges = all.Edges.Where(e => e.From == Procedure && e.To == Orders).ToList();
        Assert.Equal(2, procedureEdges.Count);
        Assert.All(procedureEdges, e => Assert.False(e.UncommittedOnly));
        Assert.Contains(procedureEdges, e => e.Evidence.Uncommitted);

        var committed = await TraceAsync(env, Upstream(committedOnly: true));
        Assert.DoesNotContain(committed.Nodes, n => n.Key == View);
        Assert.DoesNotContain(committed.Edges, e => e.From == View);
        var committedProcedure = Assert.Single(committed.Edges, e => e.From == Procedure && e.To == Orders);
        Assert.Equal("db/report.sql", committedProcedure.Evidence.Path);
        Assert.False(committedProcedure.Evidence.Uncommitted);
        Assert.All(committed.Edges, e => Assert.False(e.Evidence.Uncommitted));
        Assert.Contains(committed.Completeness.Notes, n => n.Contains("committed content only", StringComparison.Ordinal));

        // Impact analysis labels dependents reached only through uncommitted relations.
        var impact = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(TestEnvironment.Admin,
            new ImpactRequest { Key = Orders, Projects = ["evidence"] }, CancellationToken.None));
        var items = impact.Groups.SelectMany(g => g.Items).ToList();
        Assert.True(Assert.Single(items, i => i.Entity.Key == View).PathUncommitted);
        Assert.False(Assert.Single(items, i => i.Entity.Key == Procedure).PathUncommitted);
        var committedImpact = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(TestEnvironment.Admin,
            new ImpactRequest { Key = Orders, Projects = ["evidence"], CommittedOnly = true }, CancellationToken.None));
        Assert.DoesNotContain(committedImpact.Groups.SelectMany(g => g.Items), i => i.Entity.Key == View);

        // Entities defined only in uncommitted files: labelled, and not found with committedOnly.
        using var scope = env.Services.CreateScope();
        var graph = scope.ServiceProvider.GetRequiredService<GraphService>();
        var (found, _) = await graph.FindEntitiesAsync(TestEnvironment.Admin, new EntitySearchRequest { Name = "OrderSummary", Projects = ["evidence"] }, CancellationToken.None);
        var summary = Assert.Single(found, e => e.Key == View);
        Assert.True(summary.UncommittedOnly);
        Assert.True(summary.PrimaryLocation.Uncommitted);
        var (none, _) = await graph.FindEntitiesAsync(TestEnvironment.Admin,
            new EntitySearchRequest { Name = "OrderSummary", Projects = ["evidence"], CommittedOnly = true }, CancellationToken.None);
        Assert.DoesNotContain(none, e => e.Key == View);
        await Assert.ThrowsAsync<ContextIndex.Core.Security.NotFoundException>(() =>
            graph.GetEntityAsync(TestEnvironment.Admin, View, ["evidence"], new GraphFilter { CommittedOnly = true }, 50, CancellationToken.None));

        // Direct relationships of the table: the view's read is labelled and filtered.
        var details = await graph.GetEntityAsync(TestEnvironment.Admin, Orders, ["evidence"], GraphFilter.Default, 50, CancellationToken.None);
        Assert.True(Assert.Single(details.Incoming, r => r.OtherKey == View).UncommittedOnly);
        var committedDetails = await graph.GetEntityAsync(TestEnvironment.Admin, Orders, ["evidence"], new GraphFilter { CommittedOnly = true }, 50, CancellationToken.None);
        Assert.DoesNotContain(committedDetails.Incoming, r => r.OtherKey == View);
        Assert.Contains(committedDetails.Incoming, r => r.OtherKey == Procedure && !r.Evidence.Uncommitted);

        // Table details: usages are filtered the same way.
        var tables = scope.ServiceProvider.GetRequiredService<TableDetailsService>();
        var table = await tables.GetAsync(TestEnvironment.Admin, "dbo.Orders", ["evidence"], GraphFilter.Default, CancellationToken.None);
        Assert.Contains(table.UsedBy, u => u.OtherKey == View && u.UncommittedOnly);
        var committedTable = await tables.GetAsync(TestEnvironment.Admin, "dbo.Orders", ["evidence"], new GraphFilter { CommittedOnly = true }, CancellationToken.None);
        Assert.DoesNotContain(committedTable.UsedBy, u => u.OtherKey == View);
        Assert.Contains(committedTable.UsedBy, u => u.OtherKey == Procedure);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task ApprovedOnly_and_branch_restrict_facts_to_matching_evidence(TestDatabase database)
    {
        await using var env = await CreateAsync(database);
        using var scope = env.Services.CreateScope();
        var graph = scope.ServiceProvider.GetRequiredService<GraphService>();

        // The table is defined in the local working tree and in the approved folder.
        var orders = await graph.GetEntityAsync(TestEnvironment.Admin, Orders, ["evidence"], GraphFilter.Default, 50, CancellationToken.None);
        Assert.False(orders.Entity.LocalOnly);
        Assert.Contains(orders.Definitions, d => d.Location.Scope == "approved" && d.Location.Branch is null);
        Assert.Contains(orders.Definitions, d => d.Location.Scope == "local" && d.Location.Branch == "main");

        // The procedure exists only locally (committed): visible by default and labelled local, excluded with approvedOnly.
        var all = await TraceAsync(env, Upstream());
        var procedureEdge = all.Edges.First(e => e.From == Procedure);
        Assert.True(procedureEdge.LocalOnly);
        Assert.False(procedureEdge.UncommittedOnly);

        var approved = await TraceAsync(env, Upstream(approvedOnly: true));
        Assert.Equal(Orders, approved.Root.Key);
        Assert.Equal("approved", approved.Root.Location!.Scope);
        Assert.False(approved.Root.LocalOnly);
        Assert.DoesNotContain(approved.Nodes, n => n.Key is View or Procedure);
        Assert.All(approved.Edges, e => Assert.Equal("approved", e.Evidence.Scope));
        var approvedDefinitions = await graph.GetEntityAsync(TestEnvironment.Admin, Orders, ["evidence"], new GraphFilter { ApprovedOnly = true }, 50, CancellationToken.None);
        Assert.All(approvedDefinitions.Definitions, d => Assert.Equal("approved", d.Location.Scope));
        var (approvedEntities, _) = await graph.FindEntitiesAsync(TestEnvironment.Admin,
            new EntitySearchRequest { Name = "Order", Projects = ["evidence"], ApprovedOnly = true }, CancellationToken.None);
        Assert.Contains(approvedEntities, e => e.Key == Orders);
        Assert.DoesNotContain(approvedEntities, e => e.Key is View or Procedure);

        // Branch: the working tree is on main; the plain approved folder has no branch.
        var main = await TraceAsync(env, Upstream(branch: "main"));
        Assert.Contains(main.Nodes, n => n.Key == Procedure);
        Assert.All(main.Edges, e => Assert.Equal("main", e.Evidence.Branch));
        Assert.Equal("local", main.Root.Location!.Scope);
        await Assert.ThrowsAsync<ContextIndex.Core.Security.NotFoundException>(() => TraceAsync(env, Upstream(branch: "release")));

        // minimumCertainty=verified keeps only verified relations (the SQL extractor's DDL facts are verified in code folders).
        var verified = await TraceAsync(env, Upstream() with { MinimumCertainty = "verified" });
        Assert.Equal("verified", verified.IncludedCertainty);
        Assert.All(verified.Edges, e => Assert.Equal("verified", e.Certainty));
        await Assert.ThrowsAsync<ArgumentException>(() => TraceAsync(env, Upstream() with { MinimumCertainty = "maybe" }));
    }
}

/// <summary>The MCP graph tools accept the evidence filters (stdio server of the command-line tool on the SQLite index).</summary>
public sealed class GraphEvidenceMcpTests(GraphEvidenceFixture repo) : IClassFixture<GraphEvidenceFixture>
{
    [Fact]
    public async Task Mcp_graph_tools_accept_evidence_filters_and_return_labelled_evidence()
    {
        Assert.SkipUnless(GitFixture.GitAvailable, "The git CLI is not installed.");
        await using var env = await TestEnvironment.CreateAsync();
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = "evidence", Name = "evidence", IndexingMode = IndexingMode.Manual,
            Folders =
            [
                new SourceFolder { Name = "app", Path = repo.Repository, Kind = SourceKind.Code, GitMode = GitMode.Auto },
                new SourceFolder { Name = "central", Path = repo.Approved, Kind = SourceKind.Code, GitMode = GitMode.None, Scope = KnowledgeScope.Approved },
            ],
        }, CancellationToken.None));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("evidence")).Status);

        var transport = new ModelContextProtocol.Client.StdioClientTransport(new ModelContextProtocol.Client.StdioClientTransportOptions
        {
            Name = "contextindex-cli", Command = "dotnet",
            Arguments = [Mcp.McpStdioFixture.CliAssembly(), "mcp", "--data", env.DataDirectory],
            ShutdownTimeout = TimeSpan.FromSeconds(10),
        });
        await using var client = await ModelContextProtocol.Client.McpClient.CreateAsync(transport, cancellationToken: Mcp.McpTestSupport.Ct);

        var all = await Mcp.McpTestSupport.CallOkAsync(client, "trace_dependencies", new()
        {
            ["entity"] = "table:dbo.orders", ["direction"] = "upstream", ["projectIds"] = new[] { "evidence" },
        });
        var viewEdges = all.GetProperty("edges").EnumerateArray().Where(e => e.GetProperty("from").GetString() == "view:dbo.ordersummary").ToList();
        Assert.True(viewEdges.Count == 1, all.GetProperty("edges").ToString());
        var viewEdge = viewEdges[0];
        Assert.True(viewEdge.GetProperty("uncommittedOnly").GetBoolean());
        var evidence = viewEdge.GetProperty("evidence");
        Assert.True(evidence.GetProperty("uncommitted").GetBoolean());
        Assert.Equal("local", evidence.GetProperty("scope").GetString());
        Assert.Equal("main", evidence.GetProperty("branch").GetString());

        var committed = await Mcp.McpTestSupport.CallOkAsync(client, "trace_dependencies", new()
        {
            ["entity"] = "table:dbo.orders", ["direction"] = "upstream", ["projectIds"] = new[] { "evidence" }, ["committedOnly"] = true,
        });
        Assert.DoesNotContain(committed.GetProperty("edges").EnumerateArray(), e => e.GetProperty("from").GetString() == "view:dbo.ordersummary");

        var approved = await Mcp.McpTestSupport.CallOkAsync(client, "analyze_impact", new()
        {
            ["entity"] = "table:dbo.orders", ["projectIds"] = new[] { "evidence" }, ["approvedOnly"] = true,
        });
        Assert.Empty(approved.GetProperty("groups").EnumerateArray());

        var entities = await Mcp.McpTestSupport.CallOkAsync(client, "find_entities", new() { ["name"] = "OrderSummary", ["committedOnly"] = true });
        Assert.DoesNotContain(entities.GetProperty("entities").EnumerateArray(), e => e.GetProperty("key").GetString() == "view:dbo.ordersummary");
        var labelled = await Mcp.McpTestSupport.CallOkAsync(client, "find_entities", new() { ["name"] = "OrderSummary" });
        Assert.True(labelled.GetProperty("entities").EnumerateArray().Single(e => e.GetProperty("key").GetString() == "view:dbo.ordersummary").GetProperty("uncommittedOnly").GetBoolean());

        var relationships = await Mcp.McpTestSupport.CallOkAsync(client, "get_entity_relationships", new()
        {
            ["entity"] = "table:dbo.orders", ["branch"] = "main", ["minimumCertainty"] = "verified",
        });
        Assert.All(relationships.GetProperty("incoming").EnumerateArray(), r => Assert.Equal("main", r.GetProperty("evidence").GetProperty("branch").GetString()));

        var table = await Mcp.McpTestSupport.CallOkAsync(client, "get_table_details", new() { ["table"] = "dbo.Orders", ["committedOnly"] = true });
        Assert.DoesNotContain(table.GetProperty("usedBy").EnumerateArray(), u => u.GetProperty("otherKey").GetString() == "view:dbo.ordersummary");

        var diagram = await Mcp.McpTestSupport.CallOkAsync(client, "get_impact_diagram", new() { ["entity"] = "table:dbo.orders", ["approvedOnly"] = true });
        Assert.DoesNotContain("ordersummary", diagram.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>The HTTP graph, entity and table routes accept the evidence filters and return labelled evidence.</summary>
public sealed class GraphEvidenceHttpTests(GraphEvidenceFixture repo) : IClassFixture<GraphEvidenceFixture>
{
    [Fact]
    public async Task Http_graph_routes_accept_evidence_filters()
    {
        Assert.SkipUnless(GitFixture.GitAvailable, "The git CLI is not installed.");
        await using var factory = new WebTestFactory();
        var admin = await factory.EnsureAdminAsync();
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(WebTestFactory.Admin, new Project
            {
                Id = "evidence", Name = "evidence", IndexingMode = IndexingMode.Manual,
                Folders =
                [
                    new SourceFolder { Name = "app", Path = repo.Repository, Kind = SourceKind.Code, GitMode = GitMode.Auto },
                    new SourceFolder { Name = "central", Path = repo.Approved, Kind = SourceKind.Code, GitMode = GitMode.None, Scope = KnowledgeScope.Approved },
                ],
            }, CancellationToken.None);
        }
        Assert.Equal(IndexRunStatus.Succeeded, (await factory.IndexAsync("evidence")).Status);
        using var client = factory.CreateKeyClient(await factory.CreateKeyAsync(admin));

        static async Task<System.Text.Json.JsonElement> GetAsync(HttpClient client, string url)
        {
            using var response = await client.GetAsync(url, TestContext.Current.CancellationToken);
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(response.IsSuccessStatusCode, $"{url}: {(int)response.StatusCode} {body}");
            return System.Text.Json.JsonDocument.Parse(body).RootElement.Clone();
        }
        static bool FromView(System.Text.Json.JsonElement e) => e.GetProperty("from").GetString() == "view:dbo.ordersummary";

        var trace = await GetAsync(client, "/api/v1/graph/trace?key=table:dbo.orders&direction=upstream&project=evidence");
        var viewEdge = trace.GetProperty("edges").EnumerateArray().First(FromView);
        Assert.True(viewEdge.GetProperty("uncommittedOnly").GetBoolean());
        Assert.True(viewEdge.GetProperty("evidence").GetProperty("uncommitted").GetBoolean());
        Assert.Equal("main", viewEdge.GetProperty("evidence").GetProperty("branch").GetString());

        var committed = await GetAsync(client, "/api/v1/graph/trace?key=table:dbo.orders&direction=upstream&project=evidence&committedOnly=true");
        Assert.DoesNotContain(committed.GetProperty("edges").EnumerateArray(), FromView);
        var approved = await GetAsync(client, "/api/v1/graph/impact?key=table:dbo.orders&project=evidence&approvedOnly=true");
        Assert.Empty(approved.GetProperty("groups").EnumerateArray());
        var verified = await GetAsync(client, "/api/v1/graph/trace?key=table:dbo.orders&direction=upstream&minimumCertainty=verified&branch=main");
        Assert.Equal("verified", verified.GetProperty("includedCertainty").GetString());

        var entities = await GetAsync(client, "/api/v1/entities?name=OrderSummary&committedOnly=true");
        Assert.DoesNotContain(entities.GetProperty("items").EnumerateArray(), e => e.GetProperty("key").GetString() == "view:dbo.ordersummary");
        var details = await GetAsync(client, "/api/v1/entities/details?key=table:dbo.orders&committedOnly=true");
        Assert.DoesNotContain(details.GetProperty("incoming").EnumerateArray(), r => r.GetProperty("otherKey").GetString() == "view:dbo.ordersummary");
        var table = await GetAsync(client, "/api/v1/tables/dbo.Orders?approvedOnly=true");
        Assert.All(table.GetProperty("definitions").EnumerateArray(), d => Assert.Equal("approved", d.GetProperty("location").GetProperty("scope").GetString()));
        var mermaid = await client.GetStringAsync("/api/v1/graph/mermaid?key=table:dbo.orders&committedOnly=true", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("ordersummary", mermaid, StringComparison.OrdinalIgnoreCase);

        using var invalid = await client.GetAsync("/api/v1/graph/trace?key=table:dbo.orders&minimumCertainty=maybe", TestContext.Current.CancellationToken);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, invalid.StatusCode);
    }
}
