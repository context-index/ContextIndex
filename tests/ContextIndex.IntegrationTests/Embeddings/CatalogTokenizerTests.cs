// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The tokenizers of the catalog models produce exactly the token ids of the reference implementation (the Hugging Face
/// <c>tokenizers</c> library, which generated <c>TestData/tokenizers/&lt;model&gt;.json</c>): Gemma SentencePiece BPE with byte
/// fallback, Qwen byte-level BPE and the XLM-RoBERTa Unigram tokenizer of snowflake-arctic-embed-l-v2.0, including truncation
/// with the special tokens kept. Needs the tokenizer files: set CONTEXTINDEX_TEST_MODELS_ROOT to a folder with one sub-folder
/// per catalog model id (for example <c>&lt;root&gt;/qwen3-embedding-0.6b/tokenizer.json</c>).
/// </summary>
public sealed class CatalogTokenizerTests
{
    public static TheoryData<string> Models => new("embeddinggemma-300m", "qwen3-embedding-0.6b", "snowflake-arctic-embed-l-v2.0");

    [Theory]
    [MemberData(nameof(Models))]
    public void Tokenizer_matches_the_reference_ids(string model)
    {
        var path = TokenizerPath(model);
        IEmbeddingTokenizer[] tokenizers = [EmbeddingTokenizer.Load(path), EmbeddingTokenizer.Load(path, useEngine: false)];
        var golden = JsonSerializer.Deserialize<List<GoldenCase>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "tokenizers", model + ".json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        Assert.True(golden.Count >= 20);
        foreach (var (tokenizer, item) in tokenizers.SelectMany(t => golden.Select(g => (t, g))))
        {
            var actual = tokenizer.Encode(item.Text, item.MaxTokens);
            Assert.True(item.Ids.SequenceEqual(actual),
                $"{model}: '{item.Text[..Math.Min(60, item.Text.Length)]}' (max {item.MaxTokens}): expected [{string.Join(',', item.Ids)}], got [{string.Join(',', actual)}]");
        }
    }

    [Fact]
    public void Tokenizer_type_is_detected_from_tokenizer_json()
    {
        Assert.IsType<BpeTokenizer>(EmbeddingTokenizer.Load(TokenizerPath("qwen3-embedding-0.6b"), useEngine: false));
        Assert.IsType<BpeTokenizer>(EmbeddingTokenizer.Load(TokenizerPath("embeddinggemma-300m"), useEngine: false));
        Assert.IsType<UnigramTokenizer>(EmbeddingTokenizer.Load(TokenizerPath("snowflake-arctic-embed-l-v2.0"), useEngine: false));
    }

    internal static string TokenizerPath(string model)
    {
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        var path = root is null ? null : Path.Combine(root, model, ModelCatalog.TokenizerFileName);
        Assert.SkipWhen(path is null || !File.Exists(path), $"Set CONTEXTINDEX_TEST_MODELS_ROOT to a folder with {model}/tokenizer.json.");
        return path!;
    }

    private sealed record GoldenCase(string Text, int MaxTokens, int[] Ids);
}
