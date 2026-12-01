// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>The flagship question: which applications, services, tables and triggers are affected by changing a table?</summary>
public sealed class CrossProjectImpactTests
{
    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Impact_of_a_shared_table_spans_database_backend_mobile_and_documentation(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"));

        var impact = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(TestEnvironment.Admin,
            new ImpactRequest { Key = "table:sales.orders", Depth = 4, IncludeInferred = true, MaxNodes = 300 }, CancellationToken.None));
        var affected = impact.Groups.SelectMany(g => g.Items).ToDictionary(i => i.Entity.Key, i => i);

        // Verified database facts: FK from order lines, index on the table, procedure writing it.
        Assert.Contains("table:sales.orderlines", affected.Keys);
        Assert.Equal("verified", affected["table:sales.orderlines"].PathCertainty);
        Assert.Contains(impact.IncludedParts, p => p.Key.StartsWith("index:sales.orders.", StringComparison.Ordinal));
        Assert.Contains("procedure:sales.usp_closeorder", affected.Keys);
        // Backend code: the EF entity mapped to the table and the repository with SQL against it (inferred).
        Assert.Contains("type:shop.backend.order", affected.Keys);
        Assert.Contains(affected.Keys, k => k.StartsWith("method:shop.backend.orderrepository.", StringComparison.Ordinal));
        // Documentation: the feature that uses the table.
        Assert.Contains("feature:order management", affected.Keys);
        Assert.Contains("shop-backend", impact.AffectedProjects);
        Assert.Contains("shop-docs", impact.AffectedProjects);

        // Without inferred relationships, only verified/documented paths remain.
        var strict = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(TestEnvironment.Admin,
            new ImpactRequest { Key = "table:sales.orders", Depth = 4 }, CancellationToken.None));
        Assert.All(strict.Groups.SelectMany(g => g.Items), i => Assert.NotEqual("inferred", i.PathCertainty));

        // The mobile client's REST call resolves to the backend endpoint across projects.
        var endpoints = await env.WithScopeAsync(async sp => (await sp.GetRequiredService<GraphService>().FindEntitiesAsync(TestEnvironment.Admin,
            new EntitySearchRequest { Kinds = ["endpoint"], PageSize = 50 }, CancellationToken.None)).Items.Select(e => e.Key + "@" + string.Join(",", e.Projects)).ToList());
        Assert.Contains("endpoint:post /api/orders/{id}/close@shop-backend,shop-mobile", endpoints);
        var client = await env.WithScopeAsync(sp => sp.GetRequiredService<GraphService>().TraceAsync(TestEnvironment.Admin,
            new TraceRequest { Key = "endpoint:post /api/orders/{id}/close", Direction = TraversalDirection.Upstream, Depth = 2 }, CancellationToken.None));
        Assert.Contains(client.Nodes, n => n.Projects.Contains("shop-mobile"));
    }
}
