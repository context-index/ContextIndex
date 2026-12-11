// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.IntegrationTests.Performance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>The examples corpus (legacy docs and the shop system, five projects) indexed twice: SQLite and PostgreSQL project databases.</summary>
public sealed class EngineParityCorpus : IAsyncLifetime
{
    public TestEnvironment Sqlite { get; private set; } = null!;
    public TestEnvironment Postgres { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        if (!PostgresTestDatabase.IsConfigured) return;
        Sqlite = await IndexAsync(postgres: false);
        Postgres = await IndexAsync(postgres: true);
    }

    private static async Task<TestEnvironment> IndexAsync(bool postgres)
    {
        var env = await TestEnvironment.CreateAsync();
        if (postgres) await MultiProjectBenchmark.UsePostgresProjectStorageAsync(env, PostgresTestDatabase.ServerConnectionString!);
        await ShopSystemCorpus.CreateAndIndexAsync(env.Services, Path.Combine(env.Root, "sources", "shop-system"));
        await env.CreateProjectAsync("legacy", ("docs", env.CopyExamples("legacy-docs"), SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("legacy")).Status);
        // Every project has its own database of the engine under test.
        var providers = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().ProjectDatabases
            .Select(d => d.Provider).ToListAsync());
        Assert.True(providers.Count >= 5, string.Join(", ", providers));
        Assert.All(providers, p => Assert.Equal(postgres ? StorageProviderKind.PostgreSql : StorageProviderKind.Sqlite, p));
        return env;
    }

    public async ValueTask DisposeAsync()
    {
        if (!PostgresTestDatabase.IsConfigured) return;
        await Sqlite.DisposeAsync();
        await MultiProjectBenchmark.DropPostgresProjectDatabasesAsync(Postgres);
        await Postgres.DisposeAsync();
    }
}

/// <summary>
/// The search service returns the same results whether the projects live in SQLite or in PostgreSQL databases: keyword mode
/// (identical tokens and BM25, corpus-wide re-scoring across the five project databases) and hybrid mode (keyword fused with the
/// semantic ranking of the same hash embeddings).
/// </summary>
public sealed class SearchEngineParityTests(EngineParityCorpus corpus) : IClassFixture<EngineParityCorpus>
{
    public static TheoryData<string, string> Scenarios => new()
    {
        { SearchModes.Keyword, "inventory decreases" },
        { SearchModes.Keyword, "SQL Server databases integrations" },
        { SearchModes.Keyword, "TR_Orders_Audit trigger" },
        { SearchModes.Keyword, "usp_CloseOrder" },
        { SearchModes.Keyword, "OrderRepository" },
        { SearchModes.Keyword, "closeOrder" },
        { SearchModes.Keyword, "Order Management" },
        { SearchModes.Keyword, "TR_OrderLines_Stock" },
        { SearchModes.Keyword, "orders table trigger" },
        { SearchModes.Keyword, "sales.Orders status" },
        { SearchModes.Keyword, "orders_api.dart" },
        { SearchModes.Hybrid, "inventory decreases after confirmed orders" },
        { SearchModes.Hybrid, "order workflow updates inventory" },
        { SearchModes.Hybrid, "REST client of the shop backend used by the mobile app" },
        { SearchModes.Hybrid, "closing an order sets the status" },
        { SearchModes.Hybrid, "data access for orders raw SQL" },
        { SearchModes.Hybrid, "TR_Orders_Audit trigger" },
    };

    [PostgresTheory]
    [MemberData(nameof(Scenarios))]
    public async Task Results_equal_sqlite_in_keyword_and_hybrid_mode(string mode, string query)
    {
        var expected = await SearchAsync(corpus.Sqlite, mode, query);
        var actual = await SearchAsync(corpus.Postgres, mode, query);
        Assert.NotEmpty(expected);
        Assert.Equal(expected, actual);
    }

    private static Task<List<string>> SearchAsync(TestEnvironment env, string mode, string query) =>
        env.WithScopeAsync(async sp =>
        {
            var result = await sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = query, Mode = mode, PageSize = 10 }, CancellationToken.None);
            Assert.Equal(mode, result.ModeUsed);
            Assert.Empty(result.FailedProjects);
            return result.Results.Select(r => $"{r.ProjectId}:{r.Path}:{r.StartLine}").ToList();
        });
}
