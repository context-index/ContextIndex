using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>The flagship question: which applications, services, tables and triggers are affected by changing a table?</summary>
public sealed class CrossProjectImpactTests
{
    [Fact]
    public async Task Impact_of_a_shared_table_spans_database_backend_mobile_and_documentation()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var root = env.CopyExamples("shop-system");
        await env.CreateProjectAsync("shop-db", ("schema", Path.Combine(root, "database"), SourceKind.Code));
        await env.CreateProjectAsync("shop-backend", ("src", Path.Combine(root, "backend"), SourceKind.Code));
        await env.CreateProjectAsync("shop-mobile", ("app", Path.Combine(root, "mobile"), SourceKind.Code));
        await env.CreateProjectAsync("shop-docs", ("docs", Path.Combine(root, "docs"), SourceKind.Documentation));
        // Applications depend on the shared database / backend.
        foreach (var (project, linked) in new[] { ("shop-backend", "shop-db"), ("shop-mobile", "shop-backend"), ("shop-docs", "shop-db"), ("shop-docs", "shop-backend") })
        {
            await env.WithScopeAsync(async sp =>
            {
                var service = sp.GetRequiredService<ProjectService>();
                var p = (await service.GetAsync(TestEnvironment.Admin, project))!;
                p.Links.Add(new ProjectLink { ProjectId = project, LinkedProjectId = linked, Kind = ProjectLinkKind.DependsOn });
                await service.UpdateAsync(TestEnvironment.Admin, p);
                return 0;
            });
        }
        foreach (var project in new[] { "shop-db", "shop-backend", "shop-mobile", "shop-docs" })
        {
            var run = await env.IndexAsync(project);
            Assert.True(run.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors, $"{project}: {run.Status} {run.Error} {run.Summary}");
        }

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
