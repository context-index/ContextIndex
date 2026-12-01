// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Relevance;

/// <summary>Recognition of test files and test queries by the path conventions of the common languages.</summary>
public sealed class TestFileConventionTests
{
    [Theory]
    [InlineData("tests/Shop.Tests/OrderServiceTests.cs")]
    [InlineData("src/Shop.UnitTests/Orders/PlaceOrder.cs")]
    [InlineData("src/Shop.IntegrationTests/Api.cs")]
    [InlineData("OrderServiceTest.java")]
    [InlineData("src/test/java/shop/OrderService.java")]
    [InlineData("app/src/androidTest/kotlin/OrderScreen.kt")]
    [InlineData("shared/src/jvmTest/kotlin/Orders.kt")]
    [InlineData("OrderServiceIT.java")]
    [InlineData("OrderServiceSpec.scala")]
    [InlineData("order/order_service_test.go")]
    [InlineData("shop/test_cart.py")]
    [InlineData("shop/cart_test.py")]
    [InlineData("conftest.py")]
    [InlineData("src/price-calculator.spec.ts")]
    [InlineData("src/cart.test.js")]
    [InlineData("src/components/__tests__/Cart.tsx")]
    [InlineData("apps/web/orders.e2e-spec.ts")]
    [InlineData("cypress/e2e/checkout.cy.ts")]
    [InlineData("spec/models/order_spec.rb")]
    [InlineData("test/order_test.dart")]
    [InlineData("test/shop/order_test.exs")]
    [InlineData("base/order_unittest.cc")]
    [InlineData("pkg/parser/testdata/input.go")]
    [InlineData(@"tests\Shop.Tests\CartTests.cs")]
    public void Test_files_are_recognized(string path) => Assert.True(TestFiles.IsTestPath(path), path);

    [Theory]
    [InlineData("src/Orders/OrderService.cs")]
    [InlineData("order/order_service.go")]
    [InlineData("shop/cart.py")]
    [InlineData("src/price-calculator.ts")]
    [InlineData("src/Latest.cs")]
    [InlineData("src/Contest.java")]
    [InlineData("src/AUDIT.md")]
    [InlineData("docs/testing-strategy.md")]
    [InlineData("src/attestation/Verifier.cs")]
    [InlineData("src/Contests/Scoring.cs")]
    [InlineData("README.md")]
    [InlineData("")]
    public void Source_files_are_not_test_files(string path) => Assert.False(TestFiles.IsTestPath(path), path);

    [Theory]
    [InlineData("OrderService tests", true)]
    [InlineData("OrderServiceTests", true)]
    [InlineData("test_cart", true)]
    [InlineData("spec for the price calculator", true)]
    [InlineData("how is OrderService mocked", true)]
    [InlineData("OrderService", false)]
    [InlineData("where is the order total computed", false)]
    [InlineData("attestation verifier", false)]
    [InlineData("latest contest results", false)]
    public void Queries_about_tests_are_recognized(string query, bool expected) => Assert.Equal(expected, TestFiles.IsAboutTests(query));

    [Fact]
    public void Symbol_terms_prefer_identifiers_and_match_file_names()
    {
        Assert.Equal(["OrderService", "place"], TestFiles.SymbolTerms("place OrderService"));
        Assert.Equal(["order_service"], TestFiles.SymbolTerms("order_service"));
        Assert.Empty(TestFiles.SymbolTerms("a b ?"));
        Assert.Equal(TestFiles.Normalize("OrderService"), TestFiles.NormalizedStem("order/order_service.go"));
        Assert.Equal(TestFiles.Normalize("PriceCalculator"), TestFiles.NormalizedStem("src/price-calculator.ts"));
        Assert.True(TestFiles.IsProseKind("markdown"));
        Assert.False(TestFiles.IsProseKind("csharp"));
    }
}

/// <summary>
/// The test-file prior on a small corpus (TestData/test-file-prior) where every test file mentions its subject more often than the source
/// file defining it. Searched as the global search does (no related-entity lookup, so no entity boost): without the prior the tests rank
/// first, with it the definition does, in keyword and hybrid mode and for C#, Go, Python and TypeScript. Queries about tests, queries that name no defined symbol and a penalty of 0 leave the order alone; the tests stay
/// in the results.
/// </summary>
public sealed class TestFilePriorTests(TestFilePriorTests.Corpus corpus) : IClassFixture<TestFilePriorTests.Corpus>
{
    public sealed class Corpus : IAsyncLifetime
    {
        public TestEnvironment Env { get; private set; } = null!;

        public async ValueTask InitializeAsync()
        {
            Env = await TestEnvironment.CreateAsync();
            var source = Path.Combine(AppContext.BaseDirectory, "TestData", "test-file-prior");
            var folder = Path.Combine(Env.Root, "sources", "prior");
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(folder, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            await Env.CreateProjectAsync("prior", ("code", folder, SourceKind.Code));
            Assert.Equal(IndexRunStatus.Succeeded, (await Env.IndexAsync("prior")).Status);
        }

        public async ValueTask DisposeAsync() => await Env.DisposeAsync();
    }

    public static TheoryData<string, string, string, string> Symbols => new()
    {
        // mode, query, definition, test file
        { SearchModes.Keyword, "OrderService", "src/Orders/OrderService.cs", "tests/Shop.Tests/Orders/OrderServiceTests.cs" },
        { SearchModes.Hybrid, "OrderService", "src/Orders/OrderService.cs", "tests/Shop.Tests/Orders/OrderServiceTests.cs" },
        { SearchModes.Keyword, "OrderService Ship", "order/order_service.go", "order/order_service_test.go" },
        { SearchModes.Keyword, "ShoppingCart", "shop/cart.py", "tests/test_cart.py" },
        { SearchModes.Hybrid, "ShoppingCart", "shop/cart.py", "tests/test_cart.py" },
        { SearchModes.Keyword, "PriceCalculator", "web/src/price-calculator.ts", "web/src/price-calculator.spec.ts" },
    };

    [Theory]
    [MemberData(nameof(Symbols))]
    public async Task The_definition_ranks_above_its_tests(string mode, string query, string definition, string test)
    {
        await SetPenaltyAsync(10);
        var paths = await SearchAsync(mode, query);
        Assert.Contains(definition, paths);
        Assert.Contains(test, paths);
        Assert.True(paths.IndexOf(definition) < paths.IndexOf(test), $"'{query}' ({mode}): {string.Join(" | ", paths)}");
    }

    [Theory]
    [MemberData(nameof(Symbols))]
    public async Task Without_the_prior_the_tests_of_this_corpus_rank_first(string mode, string query, string definition, string test)
    {
        // The corpus reproduces the problem: every test file matches its subject better than the definition does.
        var paths = (await ResultsWithPenaltyAsync(0, mode, query)).Select(r => r.Path).ToList();
        Assert.True(paths.IndexOf(test) >= 0 && paths.IndexOf(test) < paths.IndexOf(definition), $"'{query}' ({mode}): {string.Join(" | ", paths)}");
    }

    [Theory]
    [InlineData("OrderService tests")]
    [InlineData("OrderServiceTests")]
    [InlineData("test_cart ShoppingCart")]
    [InlineData("PriceCalculator spec")]
    [InlineData("how is OrderService mocked")]
    public async Task Queries_about_tests_are_not_affected(string query)
    {
        var without = await ResultsWithPenaltyAsync(0, SearchModes.Keyword, query);
        Assert.Contains(without, r => TestFiles.IsTestPath(r.Path));
        Assert.Equal(without, await ResultsWithPenaltyAsync(10, SearchModes.Keyword, query));
    }

    [Fact]
    public async Task A_query_without_a_defined_symbol_leaves_the_order_alone()
    {
        // "orders" names no symbol of a source file (only the Markdown page orders.md and a heading): nothing is demoted.
        Assert.Equal(await ResultsWithPenaltyAsync(0, SearchModes.Keyword, "closes orders"), await ResultsWithPenaltyAsync(10, SearchModes.Keyword, "closes orders"));
    }

    [Theory]
    [InlineData(SearchModes.Keyword)]
    [InlineData(SearchModes.Hybrid)]
    public async Task With_related_entities_the_definition_ranks_first_too(string mode)
    {
        await SetPenaltyAsync(10);
        var paths = await SearchAsync(mode, "OrderService", related: true);
        Assert.True(paths.IndexOf("src/Orders/OrderService.cs") < paths.IndexOf("tests/Shop.Tests/Orders/OrderServiceTests.cs"), string.Join(" | ", paths));
    }

    [Fact]
    public async Task The_tests_stay_in_the_results()
    {
        // Mild: the test file is still found right after its definition, it is not hidden.
        await SetPenaltyAsync(10);
        var paths = await SearchAsync(SearchModes.Keyword, "OrderService");
        Assert.InRange(paths.IndexOf("tests/Shop.Tests/Orders/OrderServiceTests.cs"), 1, 3);
    }

    [Fact]
    public async Task The_penalty_is_validated()
    {
        var store = corpus.Env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(TestContext.Current.CancellationToken);
        settings.SearchTestFilePenaltyPercent = 51;
        var error = await Assert.ThrowsAsync<ContextIndex.Modules.Projects.ValidationException>(() => store.SaveAsync(settings, "test", TestContext.Current.CancellationToken));
        Assert.Contains("between 0 and 50", error.Message, StringComparison.Ordinal);
        Assert.Equal(10, new SystemSettings().SearchTestFilePenaltyPercent);
    }

    private async Task SetPenaltyAsync(int percent)
    {
        var store = corpus.Env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync(TestContext.Current.CancellationToken);
        if (settings.SearchTestFilePenaltyPercent == percent) return;
        settings.SearchTestFilePenaltyPercent = percent;
        await store.SaveAsync(settings, "test", TestContext.Current.CancellationToken);
    }

    /// <summary>Searches like the global search (no related entities) unless <paramref name="related"/> is set.</summary>
    private Task<List<string>> SearchAsync(string mode, string query, bool related = false) => corpus.Env.WithScopeAsync(async sp =>
    {
        var response = await sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = query, Mode = mode, PageSize = 10, Projects = ["prior"], IncludeRelatedEntities = related }, CancellationToken.None);
        Assert.Equal(mode, response.ModeUsed);
        return response.Results.Select(r => r.Path).ToList();
    });

    /// <summary>Paths and scores with the given penalty; the default (10 %) is restored afterwards.</summary>
    private async Task<List<(string Path, double Score)>> ResultsWithPenaltyAsync(int percent, string mode, string query)
    {
        await SetPenaltyAsync(percent);
        try
        {
            return await corpus.Env.WithScopeAsync(async sp => (await sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                    new SearchRequest { Query = query, Mode = mode, PageSize = 10, Projects = ["prior"], IncludeRelatedEntities = false }, CancellationToken.None))
                .Results.Select(r => (r.Path, r.Score)).ToList());
        }
        finally
        {
            await SetPenaltyAsync(10);
        }
    }
}
