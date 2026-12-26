// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.TokenAnalytics;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.TokenAnalytics;

/// <summary>
/// The baseline of the savings: the tokens the embedding tokenizer counted while indexing, per document, and size / 4 for documents without
/// a count. A provider that counts words stands for the local tokenizer; the real tokenizer is covered by the embedding token count tests.
/// </summary>
public sealed class TokenBaselineTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static int Words(string text) => text.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>The words of the chunk text of a composed input (what the provider below reports).</summary>
    private static int BodyWords(string input) => Words(input[(EmbeddingText.HeaderOf(input)?.Length ?? 0)..]);

    [Fact]
    public void The_count_of_a_chunk_text_leaves_out_prefix_title_line_and_special_tokens_and_is_not_truncated()
    {
        var vocabulary = new[] { "[UNK]", "[CLS]", "[SEP]", "passage", ":", "title", "one", "two", "three" };
        var json = JsonSerializer.Serialize(new
        {
            added_tokens = vocabulary.Take(3).Select((token, id) => new { id, content = token, special = true }),
            normalizer = new { type = "BertNormalizer", lowercase = true },
            pre_tokenizer = new { type = "BertPreTokenizer" },
            post_processor = new { type = "BertProcessing", sep = new object[] { "[SEP]", 2 }, cls = new object[] { "[CLS]", 1 } },
            model = new { type = "WordPiece", unk_token = "[UNK]", continuing_subword_prefix = "##", vocab = vocabulary.Select((t, i) => (t, i)).ToDictionary(x => x.t, x => x.i) },
        });
        using var document = JsonDocument.Parse(json);
        var tokenizer = WordPieceTokenizer.FromJson(document.RootElement);
        var input = EmbeddingText.Compose("title", null, "one two three one two three");
        int? Count(string text, int max) => OnnxEmbeddingProvider.ChunkTextTokens(tokenizer, text, tokenizer.Encode("passage: " + text, max), "passage: ", max);

        Assert.Equal(6, Count(input, 512));
        Assert.Equal(6, Count(input, 6)); // the model reads six ids, the count is still that of the whole chunk
        Assert.Null(Count("one two", 512)); // not a composed input
        Assert.Null(Count(EmbeddingText.Compose("title", null, new string('a', EmbeddingText.MaxCharacters)), 512)); // the chunk text was cut
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_baseline_uses_the_stored_counts_and_falls_back_to_the_size_for_documents_without_one(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(fakeEmbeddings: false, database: database,
            configureServices: s => s.AddSingleton<IEmbeddingProviderFactory, CountingFactory>());
        await env.WithScopeAsync(async sp =>
        {
            var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
            var profile = (await profiles.GetDefaultAsync())!;
            profile.Provider = CountingFactory.Id;
            await profiles.SaveAsync(profile);
            return 0;
        });
        var folder = Path.Combine(env.Root, "sources", "baseline");
        Directory.CreateDirectory(folder);
        var orders = Path.Combine(folder, "orders.md");
        await File.WriteAllTextAsync(orders, "# Orders\n\nThe warehouse ships the orders daily and archives them.\n\n## Returns\n\nReturns go back to the warehouse.\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "stock.md"), "# Stock\n\nThe warehouse counts its stock every night.\n", Ct);
        await env.CreateProjectAsync("alpha", ("docs", folder, SourceKind.Documentation));
        await env.IndexAsync("alpha");

        // Every document: the sum of the counts of its chunk texts.
        var documents = await DocumentsAsync(env);
        Assert.Equal(2, documents.Count);
        foreach (var document in documents)
        {
            var chunks = await env.WithScopeAsync(sp => sp.GetRequiredService<IKnowledgeIndexReader>().GetDocumentChunksAsync(document.Id, Ct));
            Assert.Equal(chunks.Sum(c => Words(c.Text)), document.TokenCount);
        }

        var counted = documents.Sum(d => d.TokenCount!.Value);
        var record = await SearchAsync(env);
        Assert.Equal((counted, counted, TokenCountingMethods.Tokenizer), (record.NaiveTokens, record.NaiveCountedTokens, Method(record)));
        Assert.Equal(TokenCountingMethods.Chars4, record.CountingMethod); // the returned excerpts stay an estimate

        // A rewritten document gets its count again, also when a chunk kept its vector.
        var before = documents.Single(d => d.Path.EndsWith("orders.md", StringComparison.Ordinal));
        await File.AppendAllTextAsync(orders, "\n## Archive\n\nOld orders of the warehouse move to the archive.\n", Ct);
        await env.IndexAsync("alpha");
        var after = (await DocumentsAsync(env)).Single(d => d.Path == before.Path);
        Assert.True(after.TokenCount > before.TokenCount, $"{before.TokenCount} -> {after.TokenCount}");
    }

    [Fact]
    public async Task Documents_of_a_model_without_counts_are_estimated_from_their_size()
    {
        // The hash provider counts nothing, like a server or plugin model; documents indexed by an earlier version look the same.
        await using var env = await TestEnvironment.CreateAsync();
        var folder = Path.Combine(env.Root, "sources", "baseline");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "orders.md"), "# Orders\n\nThe warehouse ships the orders daily and archives them.\n", Ct);
        await env.CreateProjectAsync("alpha", ("docs", folder, SourceKind.Documentation));
        await env.IndexAsync("alpha");

        var document = Assert.Single(await DocumentsAsync(env));
        Assert.Null(document.TokenCount);
        var record = await SearchAsync(env);
        Assert.Equal((document.SizeBytes / 4, 0L, TokenCountingMethods.Chars4), (record.NaiveTokens, record.NaiveCountedTokens, Method(record)));
    }

    [Fact]
    public async Task A_search_over_both_kinds_adds_each_document_once_and_the_summary_and_rollup_keep_the_counted_part()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var meter = env.Services.GetRequiredService<ContextIndex.Core.Extensions.ISavingsMeter>();
        meter.Record(new ContextIndex.Core.Extensions.SavingsObservation("ui", "search-hybrid", "alpha", "local", 10, 400, 3, 2) { NaiveCountedTokens = 300 });
        meter.Record(new ContextIndex.Core.Extensions.SavingsObservation("mcp", "get_document", "alpha", "local", 10, null, 3) { NaiveCountedTokens = 300 });
        var recorder = env.Services.GetRequiredService<TokenAnalyticsRecorder>();
        await recorder.FlushAsync(Ct);
        await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().TokenUsage.ExecuteUpdateAsync(u => u.SetProperty(r => r.Day, r => r.Day - 1), Ct));
        var service = env.Services.GetRequiredService<TokenAnalyticsService>();
        await service.RollupAsync(Ct);

        var summary = await service.SummaryAsync(TestEnvironment.Admin, new TokenAnalyticsQuery(), "ui", Ct);
        Assert.Equal((400L, 300L), (summary.Totals.NaiveTokens, summary.Totals.NaiveCountedTokens));
        var daily = await service.ExportAsync(TestEnvironment.Admin, new TokenAnalyticsQuery(), TokenAnalyticsExports.Daily, TokenAnalyticsExports.Csv, Ct);
        Assert.Contains("naive_counted_tokens", daily.Content, StringComparison.Ordinal);
        Assert.Equal(TokenCountingMethods.Mixed, TokenCountingMethods.Baseline(400, 300));
    }

    private static string? Method(TokenUsageRecord record) => TokenCountingMethods.Baseline(record.NaiveTokens!.Value, record.NaiveCountedTokens);

    /// <summary>The documents of the results of a search that finds every document of the sample.</summary>
    private static Task<List<DocumentRecord>> DocumentsAsync(TestEnvironment env) => env.WithScopeAsync(async sp =>
    {
        var found = await sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "warehouse", Mode = "keyword", Projects = ["alpha"] }, Ct);
        var ids = found.Results.Select(r => r.DocumentId).Distinct().ToList();
        return (await sp.GetRequiredService<IKnowledgeIndexReader>().GetDocumentsAsync(ids, Ct)).ToList();
    });

    /// <summary>One keyword search whose results cover every document, and its record.</summary>
    private static async Task<TokenUsageRecord> SearchAsync(TestEnvironment env)
    {
        var recorder = env.Services.GetRequiredService<TokenAnalyticsRecorder>();
        await recorder.FlushAsync(Ct);
        await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().TokenUsage.ExecuteDeleteAsync(Ct));
        await env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin,
            new SearchRequest { Query = "warehouse", Mode = "keyword", Projects = ["alpha"] }, Ct));
        await recorder.FlushAsync(Ct);
        return await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().TokenUsage.AsNoTracking().SingleAsync(Ct));
    }

    /// <summary>The test hash embeddings, with the words of each chunk text as its token count.</summary>
    private sealed class CountingFactory : IEmbeddingProviderFactory
    {
        public const string Id = "counting-test";
        public string ProviderId => Id;
        public string DisplayName => "Counting embeddings (tests)";

        public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) =>
            new Provider(new HashEmbeddingProviderFactory().Create(profile, context));

        private sealed class Provider(IEmbeddingProvider inner) : ITokenCountingEmbeddingProvider
        {
            public string ModelKey => inner.ModelKey;
            public int Dimensions => inner.Dimensions;
            public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => inner.CheckAvailabilityAsync(cancellationToken);
            public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
                inner.EmbedAsync(inputs, purpose, cancellationToken);

            public async Task<EmbeddingCallResult> EmbedCountingTokensAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
                new(await inner.EmbedAsync(inputs, purpose, cancellationToken), inputs.Sum(Words), EmbeddingTokenSource.Tokenizer)
                {
                    TextTokens = inputs.Select(t => (int?)BodyWords(t)).ToList(),
                };
        }
    }
}
