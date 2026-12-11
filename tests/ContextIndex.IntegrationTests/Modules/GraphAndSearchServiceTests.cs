// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Modules;

/// <summary>A synthetic corpus with an FK cycle, an FK chain, a fan-in hub, an unresolved reference and many similar documents.</summary>
public sealed class GraphCorpusFixture : IAsyncLifetime
{
    public TestEnvironment Env { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Env = await TestEnvironment.CreateAsync();
        var sql = Path.Combine(Env.Root, "sources", "graph");
        Directory.CreateDirectory(sql);
        var script = new StringBuilder();
        script.AppendLine("CREATE TABLE g.A (Id INT NOT NULL PRIMARY KEY, BId INT NULL REFERENCES g.B (Id));\nGO");
        script.AppendLine("CREATE TABLE g.B (Id INT NOT NULL PRIMARY KEY, CId INT NULL REFERENCES g.C (Id));\nGO");
        script.AppendLine("CREATE TABLE g.C (Id INT NOT NULL PRIMARY KEY, AId INT NULL REFERENCES g.A (Id));\nGO");
        script.AppendLine("CREATE TABLE c.T4 (Id INT NOT NULL PRIMARY KEY);\nGO");
        script.AppendLine("CREATE TABLE c.T3 (Id INT NOT NULL PRIMARY KEY, T4Id INT NULL REFERENCES c.T4 (Id));\nGO");
        script.AppendLine("CREATE TABLE c.T2 (Id INT NOT NULL PRIMARY KEY, T3Id INT NULL REFERENCES c.T3 (Id));\nGO");
        script.AppendLine("CREATE TABLE c.T1 (Id INT NOT NULL PRIMARY KEY, T2Id INT NULL REFERENCES c.T2 (Id));\nGO");
        script.AppendLine("CREATE TABLE f.Hub (Id INT NOT NULL PRIMARY KEY);\nGO");
        for (var i = 1; i <= 12; i++) script.AppendLine($"CREATE TABLE f.S{i:00} (Id INT NOT NULL PRIMARY KEY, HubId INT NULL REFERENCES f.Hub (Id));\nGO");
        script.AppendLine("CREATE PROCEDURE g.usp_Report AS\nBEGIN\n    SELECT Id FROM g.Missing_Table;\n    SELECT Id FROM g.A;\nEND;\nGO");
        await File.WriteAllTextAsync(Path.Combine(sql, "graph.sql"), script.ToString());

        var docs = Path.Combine(Env.Root, "sources", "widgets");
        Directory.CreateDirectory(docs);
        for (var i = 1; i <= 25; i++)
            await File.WriteAllTextAsync(Path.Combine(docs, $"widget-{i:00}.md"), $"# Widget {i}\n\nThe widget catalogue entry number {i} describes widget assembly step {i}.\n");

        await Env.CreateProjectAsync("graph", ("db", sql, SourceKind.Code));
        await Env.CreateProjectAsync("widgets", ("docs", docs, SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await Env.IndexAsync("graph")).Status);
        Assert.Equal(IndexRunStatus.Succeeded, (await Env.IndexAsync("widgets")).Status);
    }

    public Task<T> Graph<T>(Func<GraphService, Task<T>> action) => Env.WithScopeAsync(sp => action(sp.GetRequiredService<GraphService>()));

    public Task<SearchResponse> SearchAsync(SearchRequest request, AccessScope? scope = null) =>
        Env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(scope ?? TestEnvironment.Admin, request, CancellationToken.None));

    public async ValueTask DisposeAsync() => await Env.DisposeAsync();
}

public sealed class GraphServiceTests(GraphCorpusFixture corpus) : IClassFixture<GraphCorpusFixture>
{
    private static readonly AccessScope Admin = TestEnvironment.Admin;

    private Task<GraphResult> TraceAsync(TraceRequest request) => corpus.Graph(g => g.TraceAsync(Admin, request, CancellationToken.None));

    [Fact]
    public async Task Cycles_are_detected_and_each_node_appears_once()
    {
        var result = await TraceAsync(new TraceRequest { Key = "table:g.a", Depth = 6, RelationKinds = ["foreign_key"] });
        var keys = result.Nodes.Select(n => n.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.Contains("table:g.b", keys);
        Assert.Contains("table:g.c", keys);
        Assert.True(result.Completeness.CyclesDetected);
        var cycle = Assert.Single(result.Cycles);
        Assert.Contains("table:g.a", cycle);
        Assert.Contains("table:g.c", cycle);
    }

    [Fact]
    public async Task Depth_limits_the_traversal_and_distances_are_reported()
    {
        var one = await TraceAsync(new TraceRequest { Key = "table:c.t1", Depth = 1, RelationKinds = ["foreign_key"] });
        Assert.Contains(one.Nodes, n => n.Key == "table:c.t2" && n.Distance == 1);
        Assert.DoesNotContain(one.Nodes, n => n.Key == "table:c.t3");
        var three = await TraceAsync(new TraceRequest { Key = "table:c.t1", Depth = 3, RelationKinds = ["foreign_key"] });
        Assert.Contains(three.Nodes, n => n.Key == "table:c.t4" && n.Distance == 3);
        Assert.Equal(3, three.Depth);
        var upstream = await TraceAsync(new TraceRequest { Key = "table:c.t4", Direction = TraversalDirection.Upstream, Depth = 2, RelationKinds = ["foreign_key"] });
        Assert.Contains(upstream.Nodes, n => n.Key == "table:c.t2" && n.Distance == 2);
        Assert.DoesNotContain(upstream.Nodes, n => n.Key == "table:c.t1");
        // Depth is clamped to the configured maximum.
        Assert.Equal(8, (await TraceAsync(new TraceRequest { Key = "table:c.t1", Depth = 99 })).Depth);
    }

    [Fact]
    public async Task Truncation_by_max_nodes_is_reported_and_deterministic()
    {
        var request = new TraceRequest { Key = "table:f.hub", Direction = TraversalDirection.Upstream, Depth = 1, MaxNodes = 5, RelationKinds = ["foreign_key"] };
        var first = await TraceAsync(request);
        var second = await TraceAsync(request);
        Assert.True(first.Completeness.Truncated);
        Assert.False(first.Completeness.IsComplete);
        Assert.True(first.Nodes.Count(n => n.Key != "table:f.hub") <= 5);
        Assert.Equal(first.Nodes.Select(n => n.Key), second.Nodes.Select(n => n.Key));
        Assert.Equal(first.Edges.Select(e => e.From + ">" + e.To), second.Edges.Select(e => e.From + ">" + e.To));
        var all = await TraceAsync(request with { MaxNodes = 100 });
        Assert.False(all.Completeness.Truncated);
        Assert.Equal(12, all.Nodes.Count(n => n.Key.StartsWith("table:f.s", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Unresolved_references_are_reported_and_only_shown_on_request()
    {
        var hidden = await TraceAsync(new TraceRequest { Key = "procedure:g.usp_report", Depth = 1 });
        Assert.Contains(hidden.Nodes, n => n.Key == "table:g.a");
        Assert.DoesNotContain(hidden.Nodes, n => n.Key.Contains("missing_table", StringComparison.Ordinal));
        Assert.True(hidden.Completeness.UnresolvedReferences > 0);
        Assert.False(hidden.Completeness.IsComplete);
        Assert.Contains(hidden.UnresolvedEdges, e => e.To.Contains("missing_table", StringComparison.Ordinal) && e.Resolution == "unresolved");

        var shown = await TraceAsync(new TraceRequest { Key = "procedure:g.usp_report", Depth = 1, IncludeUnresolved = true });
        Assert.Contains(shown.Nodes, n => n.Key.Contains("missing_table", StringComparison.Ordinal) && !n.Resolved);
    }

    [Fact]
    public async Task Impact_lists_dependents_with_paths_and_respects_limits()
    {
        var impact = await corpus.Graph(g => g.AnalyzeImpactAsync(Admin, new ImpactRequest { Key = "table:c.t4", Depth = 3 }, CancellationToken.None));
        var items = impact.Groups.SelectMany(g => g.Items).ToDictionary(i => i.Entity.Key);
        Assert.Equal(1, items["table:c.t3"].Distance);
        Assert.Equal(3, items["table:c.t1"].Distance);
        Assert.Equal(3, items["table:c.t1"].Path.Count);
        Assert.All(items.Values, i => Assert.Equal("verified", i.PathCertainty));
        var limited = await corpus.Graph(g => g.AnalyzeImpactAsync(Admin, new ImpactRequest { Key = "table:f.hub", MaxNodes = 3 }, CancellationToken.None));
        Assert.True(limited.Completeness.Truncated);
        Assert.True(limited.Groups.Sum(g => g.Items.Count) <= 3);
    }

    [Fact]
    public async Task Entity_search_pages_without_overlap()
    {
        var page1 = await corpus.Graph(g => g.FindEntitiesAsync(Admin, new EntitySearchRequest { Name = "s", Kinds = ["table"], Projects = ["graph"], PageSize = 5, Page = 1 }, CancellationToken.None));
        var page2 = await corpus.Graph(g => g.FindEntitiesAsync(Admin, new EntitySearchRequest { Name = "s", Kinds = ["table"], Projects = ["graph"], PageSize = 5, Page = 2 }, CancellationToken.None));
        Assert.Equal(5, page1.Items.Count);
        Assert.True(page1.HasMore);
        Assert.Empty(page1.Items.Select(i => i.Key).Intersect(page2.Items.Select(i => i.Key)));
    }

    [Fact]
    public async Task Unknown_entities_and_unreadable_projects_fail()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => TraceAsync(new TraceRequest { Key = "table:g.nothing" }));
        await Assert.ThrowsAsync<NotFoundException>(() => TraceAsync(new TraceRequest { Key = "table:g.a", Projects = ["nope"] }));
        var reader = new AccessScope { IsAuthenticated = true, UserId = "u", DisplayName = "u", ReadableProjects = new HashSet<string> { "widgets" } };
        await Assert.ThrowsAsync<NotFoundException>(() => corpus.Graph(g => g.TraceAsync(reader, new TraceRequest { Key = "table:g.a" }, CancellationToken.None)));
    }
}

public sealed class SearchServiceTests(GraphCorpusFixture corpus) : IClassFixture<GraphCorpusFixture>
{
    [Fact]
    public async Task Pages_are_disjoint_complete_and_deterministic()
    {
        var seen = new List<long>();
        for (var page = 1; page <= 3; page++)
        {
            var result = await corpus.SearchAsync(new SearchRequest { Query = "widget catalogue", Mode = SearchModes.Hybrid, Projects = ["widgets"], Page = page, PageSize = 10 });
            Assert.Equal(25, result.TotalResults);
            Assert.Equal(page < 3, result.HasMore);
            Assert.Equal(page < 3 ? 10 : 5, result.Results.Count);
            seen.AddRange(result.Results.Select(r => r.DocumentId));
            var again = await corpus.SearchAsync(new SearchRequest { Query = "widget catalogue", Mode = SearchModes.Hybrid, Projects = ["widgets"], Page = page, PageSize = 10 });
            Assert.Equal(result.Results.Select(r => r.ChunkId), again.Results.Select(r => r.ChunkId));
        }
        Assert.Equal(25, seen.Distinct().Count());
    }

    [Fact]
    public async Task Scores_are_normalized_and_sorted_and_hybrid_marks_matches()
    {
        var result = await corpus.SearchAsync(new SearchRequest { Query = "widget assembly step 7", Projects = ["widgets"] });
        Assert.Equal(SearchModes.Hybrid, result.ModeUsed);
        Assert.Equal(1.0, result.Results[0].Score);
        Assert.Equal(result.Results.Select(r => r.Score).OrderByDescending(s => s), result.Results.Select(r => r.Score));
        Assert.All(result.Results, r => Assert.InRange(r.Score, 0, 1));
        Assert.Contains(result.Results, r => r.MatchedBy == SearchModes.Hybrid);
        var keyword = await corpus.SearchAsync(new SearchRequest { Query = "widget", Mode = SearchModes.Keyword, Projects = ["widgets"] });
        Assert.All(keyword.Results, r => Assert.Equal(SearchModes.Keyword, r.MatchedBy));
        var semantic = await corpus.SearchAsync(new SearchRequest { Query = "widget", Mode = SearchModes.Semantic, Projects = ["widgets"] });
        Assert.All(semantic.Results, r => Assert.Equal(SearchModes.Semantic, r.MatchedBy));
    }

    [Fact]
    public async Task Page_sizes_are_clamped_and_deep_pages_are_rejected()
    {
        Assert.Equal(50, (await corpus.SearchAsync(new SearchRequest { Query = "widget", PageSize = 5000 })).PageSize);
        Assert.Equal(1, (await corpus.SearchAsync(new SearchRequest { Query = "widget", PageSize = 0 })).PageSize);
        Assert.Equal(10, (await corpus.SearchAsync(new SearchRequest { Query = "widget" })).PageSize);
        Assert.Equal(1, (await corpus.SearchAsync(new SearchRequest { Query = "widget", Page = -3 })).Page);
        await Assert.ThrowsAsync<ArgumentException>(() => corpus.SearchAsync(new SearchRequest { Query = "widget", Page = 22, PageSize = 50 }));
    }

    [Fact]
    public async Task Invalid_requests_and_inaccessible_projects_fail()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => corpus.SearchAsync(new SearchRequest { Query = "   " }));
        await Assert.ThrowsAsync<ArgumentException>(() => corpus.SearchAsync(new SearchRequest { Query = new string('a', 1001) }));
        await Assert.ThrowsAsync<ArgumentException>(() => corpus.SearchAsync(new SearchRequest { Query = "widget", Mode = "fuzzy" }));
        await Assert.ThrowsAsync<NotFoundException>(() => corpus.SearchAsync(new SearchRequest { Query = "widget", Projects = ["unknown"] }));
        var reader = new AccessScope { IsAuthenticated = true, UserId = "u", DisplayName = "u", ReadableProjects = new HashSet<string> { "graph" } };
        await Assert.ThrowsAsync<NotFoundException>(() => corpus.SearchAsync(new SearchRequest { Query = "widget", Projects = ["widgets"] }, reader));
        var none = await corpus.SearchAsync(new SearchRequest { Query = "widget" }, reader);
        Assert.All(none.Results, r => Assert.Equal("graph", r.ProjectId));
        await Assert.ThrowsAsync<AccessDeniedException>(() => corpus.SearchAsync(new SearchRequest { Query = "widget" }, AccessScope.Anonymous));
    }

    [Fact]
    public async Task Filters_restrict_kinds_and_paths()
    {
        var sqlOnly = await corpus.SearchAsync(new SearchRequest { Query = "Id", Mode = SearchModes.Keyword, DocumentKinds = ["SQL"] });
        Assert.NotEmpty(sqlOnly.Results);
        Assert.All(sqlOnly.Results, r => Assert.Equal("sql", r.Kind));
        var prefix = await corpus.SearchAsync(new SearchRequest { Query = "widget", Mode = SearchModes.Keyword, PathPrefix = "widget-1", PageSize = 50 });
        Assert.Equal(10, prefix.TotalResults); // widget-10 … widget-19
        Assert.All(prefix.Results, r => Assert.StartsWith("widget-1", r.Path));
    }
}
