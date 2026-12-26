// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.IntegrationTests.Relevance;
using ContextIndex.Modules.Indexing.Embedding;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The tokens sent to the embedding model (<see cref="IndexRun.TokensEmbedded"/>, reported as <c>embedding.tokens_embedded</c>): local
/// ONNX models count the token ids after truncation exactly, providers without a count (plugins) are estimated. The HTTP providers'
/// usage fields are covered by <see cref="HttpEmbeddingProviderTests"/>. The ONNX tests need the real model: set CONTEXTINDEX_TEST_MODEL_DIR.
/// </summary>
public sealed class EmbeddingTokenCountTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string RequireModel()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        return dir!;
    }

    private static EmbeddingProfile Profile(string dir)
    {
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        return profile;
    }

    /// <summary>The token ids the model receives for <paramref name="texts"/>: the reference the provider's count must equal.</summary>
    private static long ExpectedTokens(string dir, EmbeddingProfile profile, IEnumerable<string> texts, string? prefix)
    {
        var tokenizer = EmbeddingTokenizer.Load(Path.Combine(dir, ModelCatalog.TokenizerFileName));
        var maxTokens = Math.Clamp(profile.MaxInputTokens, 16, ModelCatalog.Find(profile.Model)?.MaxTokens ?? 8192);
        return texts.Sum(t => (long)tokenizer.Encode((prefix ?? "") + t, maxTokens).Length);
    }

    [Fact]
    public async Task Local_onnx_models_count_the_token_ids_after_truncation_in_every_execution_path()
    {
        var dir = RequireModel();
        var profile = Profile(dir);
        var models = Path.GetDirectoryName(dir)!;
        var longText = string.Join(' ', Enumerable.Range(0, 3000).Select(i => $"Bestellung{i} archiviert"));
        var texts = new List<string> { "Orders", "Die Tabelle Bestellungen speichert alle Kundenaufträge.", longText };
        texts.AddRange(OnnxEmbeddingEquivalenceTests.Passages().Take(20));

        var tokenizer = EmbeddingTokenizer.Load(Path.Combine(dir, ModelCatalog.TokenizerFileName));
        Assert.Equal(profile.MaxInputTokens, tokenizer.Encode(profile.PassagePrefix + longText, profile.MaxInputTokens).Length); // truncated
        var expected = ExpectedTokens(dir, profile, texts, profile.PassagePrefix);
        Assert.True(expected > texts.Count * 3, "special tokens and words");

        using var parallel = new OnnxEmbeddingProvider(profile, models);
        using var sequential = new OnnxEmbeddingProvider(profile, models, parallelism: 1);
        var counted = await parallel.EmbedCountingTokensAsync(texts, EmbeddingPurpose.Passage, Ct);
        Assert.Equal(EmbeddingTokenSource.Tokenizer, counted.TokenSource);
        Assert.Equal(expected, counted.Tokens);
        Assert.Equal(expected, (await sequential.EmbedCountingTokensAsync(texts, EmbeddingPurpose.Passage, Ct)).Tokens);
        Assert.Equal(ExpectedTokens(dir, profile, ["Orders"], profile.PassagePrefix),
            (await parallel.EmbedCountingTokensAsync(["Orders"], EmbeddingPurpose.Passage, Ct)).Tokens);
        // Queries carry their own prefix.
        Assert.Equal(ExpectedTokens(dir, profile, ["where are orders archived"], profile.QueryPrefix),
            (await parallel.EmbedCountingTokensAsync(["where are orders archived"], EmbeddingPurpose.Query, Ct)).Tokens);
        Assert.Equal(0, (await parallel.EmbedCountingTokensAsync([], EmbeddingPurpose.Passage, Ct)).Tokens);

        // The stored counts are those of the chunk text alone: no prefix, title line or special tokens, and not truncated.
        const string body = "Orders are archived nightly by the archive job.";
        var composed = EmbeddingText.Compose("Orders", "Orders > Archive", body);
        var dense = string.Join(' ', Enumerable.Range(0, 1000).Select(i => $"a{i}"))[..3000];
        var longComposed = EmbeddingText.Compose("Long", null, dense);
        var bodies = await parallel.EmbedCountingTokensAsync([composed, longComposed, "no header line"], EmbeddingPurpose.Passage, Ct);
        var specials = tokenizer.Encode("", 512).Length;
        Assert.InRange(bodies.TextTokens![0]!.Value, tokenizer.Encode(body, 512).Length - specials - 1, tokenizer.Encode(body, 512).Length - specials + 1);
        var longBody = tokenizer.Encode(dense, 1 << 16).Length - specials;
        Assert.True(longBody > profile.MaxInputTokens, "longer than the model reads");
        Assert.InRange(bodies.TextTokens[1]!.Value, longBody - 2, longBody + 2);
        Assert.Null(bodies.TextTokens[2]);
        Assert.Null((await parallel.EmbedCountingTokensAsync([composed], EmbeddingPurpose.Query, Ct)).TextTokens);

        // Counting does not change the vectors.
        var plain = await parallel.EmbedAsync(texts, EmbeddingPurpose.Passage, Ct);
        for (var i = 0; i < texts.Count; i++) Assert.Equal(plain[i], counted.Vectors[i]);
    }

    [Fact]
    public async Task An_index_run_with_a_local_onnx_model_records_the_exact_tokens_and_a_second_run_none()
    {
        var dir = RequireModel();
        await using var env = await TestEnvironment.CreateAsync(fakeEmbeddings: false,
            configureServices: s => s.AddSingleton<IEmbeddingProviderFactory>(new MultilingualRelevanceTests.LocalModelFactory(Path.GetDirectoryName(dir)!)));
        var profile = await env.WithScopeAsync(async sp =>
        {
            var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
            var p = (await profiles.GetDefaultAsync())!;
            p.Provider = MultilingualRelevanceTests.LocalModelFactory.Id;
            p.Model = Path.GetFileName(dir);
            await profiles.SaveAsync(p);
            return p;
        });
        await CreateSampleAsync(env);
        var run = await env.IndexAsync("tokens");
        var texts = await EmbeddedTextsAsync(env);

        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        Assert.Equal(texts.Count, run.ChunksEmbedded);
        Assert.Equal(ExpectedTokens(dir, profile, texts, profile.PassagePrefix), run.TokensEmbedded);
        Assert.Equal(run.TokensEmbedded, await StoredTokensAsync(env, run.Id));

        var again = await env.IndexAsync("tokens");
        Assert.Equal((0, 0L), (again.ChunksEmbedded, again.TokensEmbedded)); // cached vectors are not embedded again
    }

    [Fact]
    public async Task Providers_without_a_token_count_are_estimated_from_the_texts()
    {
        // The test environment's hash provider stands for a plugin provider: it does not implement ITokenCountingEmbeddingProvider.
        await using var env = await TestEnvironment.CreateAsync();
        await CreateSampleAsync(env);
        var run = await env.IndexAsync("tokens");
        var texts = await EmbeddedTextsAsync(env);

        Assert.Equal(texts.Count, run.ChunksEmbedded);
        Assert.Equal(texts.Sum(t => (long)EmbeddingText.EstimateTokens(t)), run.TokensEmbedded);
        Assert.Equal(run.TokensEmbedded, await StoredTokensAsync(env, run.Id));

        // The service wraps every provider for its metrics; the wrapper passes the inner provider's count on (here: the estimate).
        var provider = await env.WithScopeAsync(sp => sp.GetRequiredService<IEmbeddingService>().GetProviderForProjectAsync("tokens", Ct));
        Assert.IsNotAssignableFrom<ITokenCountingEmbeddingProvider>(MeteredEmbeddingProvider.Unwrap(provider));
        foreach (var candidate in new[] { provider!, MeteredEmbeddingProvider.Unwrap(provider)! })
        {
            var call = await EmbeddingIndexer.EmbedBatchAsync(candidate, ["abcdefgh", "abc"], Ct);
            Assert.Equal((EmbeddingTokenSource.Estimate, 2L + 1), (call.TokenSource, call.Tokens));
            Assert.Equal(2, call.Vectors.Count);
        }
    }

    /// <summary>Creates project <c>tokens</c> with short and long documents.</summary>
    private static async Task CreateSampleAsync(TestEnvironment env)
    {
        var folder = Path.Combine(env.Root, "sources", "tokens");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "orders.md"), "# Orders\n\nOrders are archived nightly by the archive job.\n", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "bestellungen.md"),
            "# Bestellungen\n\n" + string.Join("\n\n", Enumerable.Range(0, 40).Select(i => $"## Abschnitt {i}\n\nDie Bestellung {i} wird nach {i * 3} Tagen archiviert und danach gelöscht.")), Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "long.md"), "# Long\n\n" + string.Join(' ', Enumerable.Range(0, 1500).Select(i => $"word{i}")), Ct);
        await env.CreateProjectAsync("tokens", ("docs", folder, SourceKind.Documentation));
    }

    /// <summary>The distinct texts of the project's chunks as the indexer embeds them (all chunks lack a vector of an unknown model).</summary>
    private static async Task<List<string>> EmbeddedTextsAsync(TestEnvironment env)
    {
        var work = await env.WithScopeAsync(sp => sp.GetRequiredService<IKnowledgeIndexWriter>().GetPendingEmbeddingsAsync("none:none@default", ["tokens"], 100_000, Ct));
        Assert.True(work.Count > 40, $"{work.Count} chunks");
        return work.Select(w => w.Text).ToList();
    }

    private static Task<long> StoredTokensAsync(TestEnvironment env, Guid runId) => env.WithScopeAsync(async sp =>
        (await sp.GetRequiredService<ContextIndex.Modules.Indexing.IIndexingDb>().IndexRuns.FindAsync([runId], Ct))!.TokensEmbedded);
}
