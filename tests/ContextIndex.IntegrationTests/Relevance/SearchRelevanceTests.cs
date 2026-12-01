// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Relevance;

/// <summary>The examples corpus (legacy docs + shop system) indexed with deterministic hash embeddings.</summary>
public sealed class ExamplesCorpusFixture : IAsyncLifetime
{
    public TestEnvironment Env { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Env = await TestEnvironment.CreateAsync();
        await ShopSystemCorpus.CreateAndIndexAsync(Env.Services, Path.Combine(Env.Root, "sources", "shop-system"));
        await Env.CreateProjectAsync("legacy", ("docs", Env.CopyExamples("legacy-docs"), SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await Env.IndexAsync("legacy")).Status);
    }

    public async ValueTask DisposeAsync() => await Env.DisposeAsync();
}

/// <summary>
/// Golden queries: the expected document must be among the top-k results. Keyword and hybrid (hash embeddings) are
/// deterministic, so regressions in tokenization, ranking or fusion show up as failures.
/// </summary>
public sealed class SearchRelevanceTests(ExamplesCorpusFixture corpus) : IClassFixture<ExamplesCorpusFixture>
{
    public static TheoryData<string, string, string, string, int> Golden => new()
    {
        // mode, query, expected project, expected path, k
        // Every project has its own database, so BM25 term statistics are per project: in the small shop-db database "inventory"
        // is rarer than in the legacy documentation, and its schema script ranks first by a small margin. Cross-project searches
        // merge per-database rankings (see docs/DATABASE.md, "Federated search"); within one project the order is unchanged.
        { SearchModes.Keyword, "inventory decreases", "legacy", "1.2.4 Inventory.md", 2 },
        { SearchModes.Keyword, "SQL Server databases integrations", "legacy", "Independent.md", 1 },
        { SearchModes.Keyword, "TR_Orders_Audit trigger", "legacy", "1.2.3 Orders.md", 1 },
        { SearchModes.Keyword, "usp_CloseOrder", "shop-db", "schema.sql", 3 },
        { SearchModes.Keyword, "OrderRepository", "shop-backend", "Orders.cs", 1 },
        { SearchModes.Keyword, "closeOrder", "shop-mobile", "lib/api/orders_api.dart", 1 },
        // Entity-name boosting ranks the file defining the "Order" type first for this title query.
        { SearchModes.Keyword, "Order Management", "shop-docs", "1.1 Order Management.md", 2 },
        { SearchModes.Keyword, "TR_OrderLines_Stock", "shop-db", "schema.sql", 1 },
        // "orders" names the sales.Orders table, whose defining script is boosted; the inventory page is second.
        { SearchModes.Hybrid, "inventory decreases after confirmed orders", "legacy", "1.2.4 Inventory.md", 2 },
        { SearchModes.Hybrid, "order workflow updates inventory", "legacy", "1.2.3 Orders.md", 2 },
        { SearchModes.Hybrid, "REST client of the shop backend used by the mobile app", "shop-mobile", "lib/api/orders_api.dart", 2 },
        { SearchModes.Hybrid, "closing an order sets the status", "shop-docs", "1.1 Order Management.md", 3 },
        { SearchModes.Hybrid, "data access for orders raw SQL", "shop-backend", "Orders.cs", 2 },
        { SearchModes.Semantic, "legacy application SQL Server databases shared API integrations", "legacy", "Independent.md", 3 },
    };

    [Theory]
    [MemberData(nameof(Golden))]
    public async Task Expected_document_is_in_the_top_k(string mode, string query, string project, string path, int k)
    {
        var result = await corpus.Env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = query, Mode = mode, PageSize = 10 }, CancellationToken.None));
        Assert.Equal(mode, result.ModeUsed);
        var top = result.Results.Take(k).Select(r => $"{r.ProjectId}:{r.Path}").ToList();
        Assert.True(top.Contains($"{project}:{path}"),
            $"'{query}' ({mode}): expected {project}:{path} in top {k}, got: {string.Join(" | ", result.Results.Select(r => $"{r.ProjectId}:{r.Path} {r.Score:0.000}"))}");
    }

    [Theory]
    [InlineData(SearchModes.Keyword, "inventory decreases", "legacy", "1.2.4 Inventory.md")]
    [InlineData(SearchModes.Hybrid, "REST client of the shop backend used by the mobile app", "shop-mobile", "lib/api/orders_api.dart")]
    public async Task Within_its_project_the_expected_document_ranks_first(string mode, string query, string project, string path)
    {
        var result = await corpus.Env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = query, Mode = mode, PageSize = 10, Projects = [project] }, CancellationToken.None));
        Assert.Equal($"{project}:{path}", result.Results.Select(r => $"{r.ProjectId}:{r.Path}").First());
    }

    [Fact]
    public async Task Rankings_are_stable_across_repeated_queries()
    {
        foreach (var mode in new[] { SearchModes.Keyword, SearchModes.Hybrid, SearchModes.Semantic })
        {
            var first = await Search(mode);
            for (var i = 0; i < 3; i++) Assert.Equal(first, await Search(mode));
        }

        Task<List<string>> Search(string mode) => corpus.Env.WithScopeAsync(async sp => (await sp.GetRequiredService<SearchService>().SearchAsync(
            TestEnvironment.Admin, new SearchRequest { Query = "orders table trigger", Mode = mode, PageSize = 20 }, CancellationToken.None))
            .Results.Select(r => $"{r.ChunkId}:{r.Score}").ToList());
    }
}

/// <summary>
/// Cross-lingual retrieval with the real multilingual embedding model (multilingual-e5-small): queries in one of
/// German, English, French or Italian find the document written in another language. Skipped unless
/// <c>CONTEXTINDEX_TEST_MODEL_DIR</c> points to a folder with <c>model.onnx</c> and <c>tokenizer.json</c>.
/// </summary>
public sealed class MultilingualRelevanceTests
{
    private static string? ModelDirectory => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");

    internal static readonly (string Path, string Text)[] Documents =
    [
        ("en/cancellation.md", "# Order cancellation\n\nCustomers can cancel an order within 14 days. The refund is paid back to the original payment method.\n"),
        ("de/lagerbestand.md", "# Lagerbestand\n\nDer Lagerbestand sinkt mit jeder Auslieferung. Fällt er unter den Mindestbestand, wird beim Lieferanten automatisch Ware nachgeordert.\n"),
        ("fr/livraison.md", "# Livraison\n\nLes colis sont expédiés sous 48 heures. Le client reçoit un numéro de suivi par e-mail pour suivre son colis.\n"),
        ("it/fatturazione.md", "# Fatturazione\n\nLe fatture vengono generate alla fine di ogni mese e inviate al cliente in formato PDF.\n"),
        ("en/passwords.md", "# Password policy\n\nPasswords must contain at least twelve characters and must be changed every 90 days.\n"),
        ("de/urlaub.md", "# Urlaubsantrag\n\nMitarbeitende beantragen Urlaub über das Personalportal; die Führungskraft genehmigt den Antrag.\n"),
        ("fr/sauvegarde.md", "# Sauvegardes\n\nLa base de données est sauvegardée chaque nuit et les copies sont conservées pendant trente jours.\n"),
        ("it/riunioni.md", "# Riunioni\n\nLa riunione del team si tiene ogni lunedì mattina alle nove nella sala grande.\n"),
        ("en/parking.md", "# Parking\n\nVisitors park in the underground garage and receive a ticket at the reception desk.\n"),
        ("de/kantine.md", "# Kantine\n\nDie Kantine bietet täglich ein vegetarisches Gericht und eine Suppe an.\n"),
    ];

    // Cross-lingual pairs plus paraphrases within each language. Small multilingual models such as multilingual-e5-small
    // have a noticeable same-language bias, so cross-lingual expectations use clearly separated topics.
    public static TheoryData<string, string, string> Queries => new()
    {
        { "de→en", "Wie viele Zeichen muss ein Passwort mindestens haben?", "en/passwords.md" },
        { "fr→de", "Qui approuve les demandes de vacances des employés ?", "de/urlaub.md" },
        { "fr→it", "Quand les factures mensuelles sont-elles envoyées au client ?", "it/fatturazione.md" },
        { "en→it", "When are invoices generated?", "it/fatturazione.md" },
        { "en→fr", "How long are nightly database backups kept?", "fr/sauvegarde.md" },
        { "de→de", "Wann wird Ware beim Lieferanten nachbestellt?", "de/lagerbestand.md" },
        { "it→it", "Quando si tiene la riunione settimanale del team?", "it/riunioni.md" },
        { "fr→fr", "Combien de temps faut-il pour expédier un colis ?", "fr/livraison.md" },
        { "en→en", "Can I get my money back after cancelling a purchase?", "en/cancellation.md" },
    };

    [Theory]
    [MemberData(nameof(Queries))]
    public async Task Cross_lingual_queries_find_the_document(string direction, string query, string expected)
    {
        var dir = ModelDirectory;
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")) || !File.Exists(Path.Combine(dir, "tokenizer.json")),
            "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        await using var env = await TestEnvironment.CreateAsync(fakeEmbeddings: false,
            configureServices: s => s.AddSingleton<IEmbeddingProviderFactory>(new LocalModelFactory(Path.GetDirectoryName(dir!)!)));
        await env.WithScopeAsync(async sp =>
        {
            var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
            var profile = (await profiles.GetDefaultAsync())!;
            profile.Provider = LocalModelFactory.Id;
            profile.Model = Path.GetFileName(dir!);
            await profiles.SaveAsync(profile);
            return 0;
        });
        var folder = Path.Combine(env.Root, "sources", "multilingual");
        foreach (var (path, text) in Documents)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(folder, path))!);
            await File.WriteAllTextAsync(Path.Combine(folder, path), text, TestContext.Current.CancellationToken);
        }
        await env.CreateProjectAsync("multi", ("docs", folder, SourceKind.Documentation));
        var run = await env.IndexAsync("multi");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        Assert.True(run.ChunksEmbedded >= Documents.Length);

        foreach (var (mode, k) in new[] { (SearchModes.Semantic, 2), (SearchModes.Hybrid, 2) })
        {
            var result = await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
                new SearchRequest { Query = query, Mode = mode, PageSize = 10 }, CancellationToken.None));
            Assert.Equal(mode, result.ModeUsed);
            Assert.True(result.Results.Take(k).Any(r => r.Path == expected),
                $"{direction} ({mode}) '{query}': expected {expected} in top {k}, got: {string.Join(" | ", result.Results.Select(r => $"{r.Path} {r.Score:0.000}"))}");
        }
    }

    /// <summary>The built-in ONNX provider, reading the model from the test model folder instead of the data directory.</summary>
    /// <remarks><c>CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION</c> (Auto, Cpu, DirectML) selects the hardware; default Auto.</remarks>
    internal sealed class LocalModelFactory(string modelsDirectory) : IEmbeddingProviderFactory
    {
        public const string Id = "onnx-test";
        public string ProviderId => Id;
        public string DisplayName => "ONNX (test model folder)";

        public static Infrastructure.Configuration.EmbeddingOptions Options => new()
        {
            Acceleration = Enum.TryParse<Infrastructure.Configuration.EmbeddingAcceleration>(
                Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION"), true, out var acceleration)
                ? acceleration : Infrastructure.Configuration.EmbeddingAcceleration.Auto,
        };

        public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) =>
            new OnnxEmbeddingProvider(profile, modelsDirectory, OnnxEmbeddingProvider.DefaultParallelism, Options);
    }
}
