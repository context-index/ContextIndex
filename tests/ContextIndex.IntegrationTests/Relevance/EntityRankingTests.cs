// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.IntegrationTests.Performance;
using ContextIndex.IntegrationTests.PostgreSql;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Relevance;

/// <summary>
/// A small library laid out like large .NET repositories (TestData/entity-ranking): the type <c>StockLedger</c> is declared in a
/// reference-assembly source (<c>src/Inventory/ref/</c>, sorted before the implementation), implemented in <c>src/Inventory/src/</c>, and has
/// namesakes in a sample and a test project, a constructor of that name, a prefix match (<c>StockLedgerFactory</c>) and a substring match
/// (<c>ConcurrentStockLedger</c>); a design document lives in <c>docs/design/</c> of the folder indexed as code. Indexed into SQLite, and into
/// PostgreSQL when <c>CONTEXTINDEX_TEST_POSTGRES</c> is set.
/// </summary>
public sealed class EntityRankingCorpus : IAsyncLifetime
{
    public TestEnvironment Sqlite { get; private set; } = null!;
    public TestEnvironment? Postgres { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Sqlite = await IndexAsync(postgres: false);
        if (PostgresTestDatabase.IsConfigured) Postgres = await IndexAsync(postgres: true);
    }

    private static async Task<TestEnvironment> IndexAsync(bool postgres)
    {
        var env = await TestEnvironment.CreateAsync();
        if (postgres) await MultiProjectBenchmark.UsePostgresProjectStorageAsync(env, PostgresTestDatabase.ServerConnectionString!);
        var source = Path.Combine(AppContext.BaseDirectory, "TestData", "entity-ranking");
        var folder = Path.Combine(env.Root, "sources", "inventory");
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(folder, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        await env.CreateProjectAsync("inventory", ("code", folder, SourceKind.Code));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("inventory")).Status);
        return env;
    }

    public async ValueTask DisposeAsync()
    {
        await Sqlite.DisposeAsync();
        if (Postgres is not null)
        {
            await MultiProjectBenchmark.DropPostgresProjectDatabasesAsync(Postgres);
            await Postgres.DisposeAsync();
        }
    }
}

/// <summary>
/// find_entities ranks the real implementation of an exact name first (general signals: name match, definitions before members, file role
/// from the path, visibility), on SQLite and PostgreSQL alike; <c>documentKinds=documentation</c> finds Markdown inside a folder indexed as code.
/// </summary>
public sealed class EntityRankingTests(EntityRankingCorpus corpus) : IClassFixture<EntityRankingCorpus>
{
    private const string Implementation = "src/Inventory/src/StockLedger.cs";

    [Fact]
    public Task Sqlite_the_implementation_of_an_exact_name_ranks_first() => The_implementation_of_an_exact_name_ranks_first(corpus.Sqlite);

    [PostgresFact]
    public Task Postgres_the_implementation_of_an_exact_name_ranks_first() => The_implementation_of_an_exact_name_ranks_first(corpus.Postgres!);

    [Fact]
    public Task Sqlite_exact_lookups_and_qualified_names_rank_the_same_way() => Exact_lookups_and_qualified_names_rank_the_same_way(corpus.Sqlite);

    [PostgresFact]
    public Task Postgres_exact_lookups_and_qualified_names_rank_the_same_way() => Exact_lookups_and_qualified_names_rank_the_same_way(corpus.Postgres!);

    [Fact]
    public Task Sqlite_the_documentation_group_finds_markdown_in_a_code_folder() => The_documentation_group_finds_markdown_in_a_code_folder(corpus.Sqlite);

    [PostgresFact]
    public Task Postgres_the_documentation_group_finds_markdown_in_a_code_folder() => The_documentation_group_finds_markdown_in_a_code_folder(corpus.Postgres!);

    [PostgresFact]
    public async Task Sqlite_and_postgres_return_the_same_ranking()
    {
        foreach (var name in new[] { "StockLedger", "StockSpan", "stock", "TryReserve", "Inventory.StockLedger" })
        {
            var sqlite = (await FindAsync(corpus.Sqlite, name)).Select(e => (e.Key, e.PrimaryLocation.Path)).ToList();
            var postgres = (await FindAsync(corpus.Postgres!, name)).Select(e => (e.Key, e.PrimaryLocation.Path)).ToList();
            Assert.Equal(sqlite, postgres);
        }
    }

    private static async Task The_implementation_of_an_exact_name_ranks_first(TestEnvironment env)
    {
        var found = await FindAsync(env, "StockLedger");
        var describe = Describe(found);

        // The real type comes first, located at its implementation although the reference-assembly source sorts before it.
        Assert.Equal("type:acme.inventory.stockledger", found[0].Key);
        Assert.Equal(Implementation, found[0].PrimaryLocation.Path);
        Assert.Equal(2, found[0].Definitions);
        // Namesakes in samples and tests follow; the constructor (a member) after the types of that name, the files named so last.
        var sample = Index(found, "Demo", "samples/Demo/StockLedger.cs");
        var test = Index(found, "tests.stockledger", "tests/Inventory.Tests/StockLedgerTests.cs");
        Assert.True(0 < sample && sample < test, describe);
        var constructor = found.FindIndex(e => e.Kind == "constructor" && e.Name == "StockLedger");
        Assert.True(constructor > test, describe);
        Assert.True(found.FindIndex(e => e.Kind == "document") > constructor, describe);
        // Exact names before prefixes, prefixes before substrings.
        var lastExact = found.FindLastIndex(e => string.Equals(e.Name, "StockLedger", StringComparison.OrdinalIgnoreCase));
        var factory = found.FindIndex(e => e.Name == "StockLedgerFactory");
        var concurrent = found.FindIndex(e => e.Name == "ConcurrentStockLedger");
        Assert.True(lastExact < factory && factory < concurrent, describe);
        // A plain name matches names, not the keys of the type's members (TryReserve is not "StockLedger").
        Assert.DoesNotContain(found, e => e.Name == "TryReserve");

        // The struct declared in the reference-assembly source and implemented in src/: the implementation.
        var span = await FindAsync(env, "StockSpan");
        Assert.Equal(("type:acme.inventory.stockspan", "src/Inventory/src/StockSpan.cs"), (span[0].Key, span[0].PrimaryLocation.Path));
    }

    private static async Task Exact_lookups_and_qualified_names_rank_the_same_way(TestEnvironment env)
    {
        var exact = await FindAsync(env, "stockledger", exact: true);
        Assert.All(exact, e => Assert.Equal("stockledger", e.Name.ToLowerInvariant()));
        Assert.Equal(("type:acme.inventory.stockledger", Implementation), (exact[0].Key, exact[0].PrimaryLocation.Path));
        // Classes only: the types of that name, implementation first.
        var classes = await FindAsync(env, "StockLedger", kinds: ["class"]);
        Assert.All(classes, e => Assert.Equal("class", e.Kind));
        Assert.Equal(Implementation, classes[0].PrimaryLocation.Path);
        // A qualified name also matches keys: the type's members are found (after the names that match).
        var qualified = await FindAsync(env, "Inventory.StockLedger");
        Assert.Contains(qualified, e => e.Name == "TryReserve");
        // Pages continue the same order.
        var first = await FindAsync(env, "StockLedger", pageSize: 3);
        var second = await FindAsync(env, "StockLedger", pageSize: 3, page: 2);
        var all = await FindAsync(env, "StockLedger");
        Assert.Equal(all.Take(6).Select(e => e.Key), first.Concat(second).Select(e => e.Key));
    }

    private static async Task The_documentation_group_finds_markdown_in_a_code_folder(TestEnvironment env)
    {
        foreach (var kinds in new[] { new[] { "documentation" }, ["Documentation"], ["docs"], ["markdown"] })
        {
            foreach (var mode in new[] { SearchModes.Keyword, SearchModes.Hybrid })
            {
                var response = await SearchAsync(env, "two-phase reservation protocol", mode, kinds);
                Assert.Contains(response.Results, r => r.Path == "docs/design/stock-ledger.md");
                Assert.All(response.Results, r => Assert.Contains(r.Kind, ContextIndex.Core.Text.DocumentKindGroups.Documentation));
            }
        }
        // The code group excludes the documentation of the same folder.
        var code = await SearchAsync(env, "two-phase reservation protocol", SearchModes.Keyword, ["code"]);
        Assert.Contains(code.Results, r => r.Path == Implementation);
        Assert.DoesNotContain(code.Results, r => r.Kind == "markdown");
    }

    private static int Index(List<EntitySummary> found, string keyPart, string path) =>
        found.FindIndex(e => e.Key.Contains(keyPart, StringComparison.OrdinalIgnoreCase) && e.PrimaryLocation.Path == path);

    private static string Describe(IEnumerable<EntitySummary> found) =>
        string.Join(" | ", found.Select(e => $"{e.Kind} {e.Name} {e.Key} @ {e.PrimaryLocation.Path}"));

    private static Task<List<EntitySummary>> FindAsync(TestEnvironment env, string name, bool exact = false, string[]? kinds = null, int page = 1,
        int pageSize = 50) =>
        env.WithScopeAsync(async sp => (await sp.GetRequiredService<GraphService>().FindEntitiesAsync(TestEnvironment.Admin, new EntitySearchRequest
        {
            Name = name, Exact = exact, Kinds = kinds, Projects = ["inventory"], Page = page, PageSize = pageSize,
        }, CancellationToken.None)).Items.ToList());

    private static Task<SearchResponse> SearchAsync(TestEnvironment env, string query, string mode, string[] kinds) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = query, Mode = mode, Projects = ["inventory"], DocumentKinds = kinds, PageSize = 20 }, CancellationToken.None));
}
