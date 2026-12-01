// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Hierarchy;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

public sealed class EndToEndIndexingTests
{
    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Indexes_documentation_and_supports_search_graph_hierarchy_and_incremental_updates(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var docs = env.CopyExamples("legacy-docs");
        await env.CreateProjectAsync("legacy", ("docs", docs, SourceKind.Documentation));

        var run = await env.IndexAsync("legacy");
        Assert.True(run.Status == IndexRunStatus.Succeeded, run.Summary + " " + run.Error);
        Assert.Equal(3, run.FilesAdded);
        Assert.True(run.ChunksEmbedded > 0);

        // Keyword search with source attribution.
        var keyword = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "Orders trigger", Mode = SearchModes.Keyword }, CancellationToken.None));
        Assert.Contains(keyword.Results, r => r.Path == "1.2.3 Orders.md" && r.StartLine >= 1);
        // Hybrid uses both rankings when embeddings are available.
        var hybrid = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "inventory decreases after orders", Mode = SearchModes.Hybrid }, CancellationToken.None));
        Assert.Equal(SearchModes.Hybrid, hybrid.ModeUsed);
        Assert.NotEmpty(hybrid.Results);

        // Documented DDL in a fenced SQL block becomes documented entities and relations.
        var table = await env.WithScopeAsync(sp => sp.GetRequiredService<TableDetailsService>().GetAsync(TestEnvironment.Admin, "sales.Orders", null, false, CancellationToken.None));
        Assert.Equal("table:sales.orders", table.Table.Key);
        Assert.Equal("documented", table.Table.Certainty);
        Assert.Contains(table.Columns, c => c.Name.Equals("CustomerId", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(table.Triggers, t => t.OtherKey == "trigger:tr_orders_audit");
        Assert.Contains(table.Indexes, i => i.OtherKey.StartsWith("index:sales.orders.", StringComparison.Ordinal));

        // Impact analysis lists the trigger and index (documented) with provenance.
        var impact = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(TestEnvironment.Admin,
            new ImpactRequest { Key = "table:sales.orders", IncludeDiagram = true }, CancellationToken.None));
        var affected = impact.Groups.SelectMany(g => g.Items).Select(i => i.Entity.Key).ToList();
        Assert.Contains("trigger:tr_orders_audit", affected);
        Assert.Contains("flowchart LR", impact.Mermaid);

        // Hierarchy: 1.2.3 and 1.2.4 exist, their parent 1.2 is missing.
        var hierarchy = await env.WithScopeAsync(sp => sp.GetRequiredService<HierarchyService>().GetAsync(TestEnvironment.Admin,
            new HierarchyRequest { ProjectId = "legacy" }, CancellationToken.None));
        Assert.Contains(hierarchy.Issues, i => i.Type == "missing-parent" && i.Numbering == "1.2.3");

        // Incremental: nothing changed.
        var second = await env.IndexAsync("legacy");
        Assert.Equal(3, second.FilesUnchanged);
        Assert.Equal(0, second.FilesAdded + second.FilesChanged);
        Assert.Equal(0, second.ChunksEmbedded);

        // Change, rename and delete are detected; the original files are only read.
        File.AppendAllText(Path.Combine(docs, "Independent.md"), "\nThe Billing module reads the Orders table.\n");
        File.Move(Path.Combine(docs, "1.2.4 Inventory.md"), Path.Combine(docs, "1.2.4 Stock.md"));
        var third = await env.IndexAsync("legacy");
        Assert.Equal(1, third.FilesChanged);
        Assert.Equal(1, third.FilesRenamed);
        File.Delete(Path.Combine(docs, "Independent.md"));
        var fourth = await env.IndexAsync("legacy");
        Assert.Equal(1, fourth.FilesDeleted);
    }
}
