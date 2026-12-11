// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>The full pipeline on PostgreSQL under concurrency (skipped unless CONTEXTINDEX_TEST_POSTGRES is set).</summary>
public sealed class PostgresPipelineTests
{
    [PostgresFact]
    public async Task Concurrent_indexing_of_several_projects_and_searching_is_consistent()
    {
        await using var env = await TestEnvironment.CreateAsync(database: TestDatabase.PostgreSql);
        var legacy = env.CopyExamples("legacy-docs");
        var shop = TestPaths.CopyExamples("shop-system", Path.Combine(env.Root, "sources", "shop-system"));
        await env.CreateProjectAsync("legacy", ("docs", legacy, SourceKind.Documentation));
        await env.CreateProjectAsync("shop-db", ("schema", Path.Combine(shop, "database"), SourceKind.Code));
        await env.CreateProjectAsync("shop-backend", ("src", Path.Combine(shop, "backend"), SourceKind.Code));
        await env.CreateProjectAsync("shop-docs", ("docs", Path.Combine(shop, "docs"), SourceKind.Documentation));

        using var stop = new CancellationTokenSource();
        var searchErrors = new List<Exception>();
        var searches = 0;
        var searchLoop = Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                        new SearchRequest { Query = "orders", Mode = SearchModes.Hybrid }, CancellationToken.None));
                    Interlocked.Increment(ref searches);
                }
                catch (Exception ex)
                {
                    lock (searchErrors) searchErrors.Add(ex);
                }
            }
        });

        // Four projects indexed at the same time (separate scopes/connections), while searches run.
        var runs = await Task.WhenAll(new[] { "legacy", "shop-db", "shop-backend", "shop-docs" }.Select(p => Task.Run(() => env.IndexAsync(p))));
        await stop.CancelAsync();
        await searchLoop;

        Assert.Empty(searchErrors);
        Assert.True(searches > 0);
        Assert.All(runs, r => Assert.True(r.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors, $"{r.ProjectId}: {r.Status} {r.Error}"));
        Assert.Equal(3, runs.Single(r => r.ProjectId == "legacy").FilesAdded);

        // After all runs, search sees every project, with embeddings for all chunks.
        var result = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "orders", Mode = SearchModes.Hybrid, PageSize = 50 }, CancellationToken.None));
        Assert.Equal(SearchModes.Hybrid, result.ModeUsed);
        Assert.Contains(result.Results, r => r.ProjectId == "legacy");
        Assert.Contains(result.Results, r => r.ProjectId == "shop-db");
        Assert.Contains(result.Results, r => r.ProjectId == "shop-docs");

        // Re-indexing everything concurrently again is a no-op (incremental), not a duplicate insert.
        var again = await Task.WhenAll(new[] { "legacy", "shop-db", "shop-backend", "shop-docs" }.Select(p => Task.Run(() => env.IndexAsync(p))));
        Assert.All(again, r => Assert.Equal(0, r.FilesAdded + r.FilesChanged + r.FilesDeleted));
    }
}
