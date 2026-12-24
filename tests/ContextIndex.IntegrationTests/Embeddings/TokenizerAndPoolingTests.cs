// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>Tokenizer, pooling and catalog behaviour that needs no model files (synthetic tokenizer.json files).</summary>
public sealed class TokenizerAndPoolingTests
{
    private static string Write(string json)
    {
        var path = Path.Combine(Path.GetTempPath(), "ci-tok-" + Guid.NewGuid().ToString("N")[..8] + ".json");
        File.WriteAllText(path, json, Encoding.UTF8);
        return path;
    }

    /// <summary>Byte-level BPE (GPT-2/Qwen style): " ab" is Ġ a b → merges (a,b) then (Ġ,ab); a trailing end-of-text token.</summary>
    internal const string ByteLevelJson = """
        {
          "added_tokens": [ { "id": 9, "content": "<|endoftext|>", "special": true } ],
          "normalizer": { "type": "NFC" },
          "pre_tokenizer": { "type": "Sequence", "pretokenizers": [
            { "type": "Split", "pattern": { "Regex": " ?\\p{L}+|\\s+" }, "behavior": "Isolated", "invert": false },
            { "type": "ByteLevel", "add_prefix_space": false, "trim_offsets": false, "use_regex": false } ] },
          "post_processor": { "type": "TemplateProcessing",
            "single": [ { "Sequence": { "id": "A", "type_id": 0 } }, { "SpecialToken": { "id": "<|endoftext|>", "type_id": 0 } } ],
            "special_tokens": { "<|endoftext|>": { "id": "<|endoftext|>", "ids": [9], "tokens": ["<|endoftext|>"] } } },
          "model": { "type": "BPE", "byte_fallback": false, "unk_token": null,
            "vocab": { "a": 0, "b": 1, "Ġ": 2, "ab": 3, "Ġab": 4, "c": 5 },
            "merges": [ "a b", "Ġ ab" ] }
        }
        """;

    /// <summary>SentencePiece BPE with byte fallback (Gemma style): spaces become ▁, unknown characters become byte tokens.</summary>
    internal const string SentencePieceJson = """
        {
          "added_tokens": [ { "id": 0, "content": "<bos>", "special": true }, { "id": 1, "content": "<eos>", "special": true },
                            { "id": 2, "content": "<pad>", "special": true }, { "id": 3, "content": "\n\n", "special": false } ],
          "normalizer": { "type": "Replace", "pattern": { "String": " " }, "content": "▁" },
          "pre_tokenizer": { "type": "Split", "pattern": { "String": " " }, "behavior": "MergedWithPrevious", "invert": false },
          "post_processor": { "type": "TemplateProcessing",
            "single": [ { "SpecialToken": { "id": "<bos>", "type_id": 0 } }, { "Sequence": { "id": "A", "type_id": 0 } }, { "SpecialToken": { "id": "<eos>", "type_id": 0 } } ],
            "special_tokens": { "<bos>": { "id": "<bos>", "ids": [0], "tokens": ["<bos>"] }, "<eos>": { "id": "<eos>", "ids": [1], "tokens": ["<eos>"] } } },
          "model": { "type": "BPE", "byte_fallback": true, "unk_token": "<unk>", "fuse_unk": true,
            "vocab": { "<bos>": 0, "<eos>": 1, "<pad>": 2, "\n\n": 3, "<unk>": 4, "h": 5, "i": 6, "▁": 7, "hi": 8, "▁hi": 9,
                       "<0xC3>": 10, "<0xA9>": 11 },
            "merges": [ ["h", "i"], ["▁", "hi"] ] }
        }
        """;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Byte_level_bpe_applies_merges_by_rank_and_appends_the_end_token(bool useEngine)
    {
        var path = Write(ByteLevelJson);
        try
        {
            var tokenizer = EmbeddingTokenizer.Load(path, useEngine);
            Assert.Equal(!useEngine, tokenizer is BpeTokenizer);
            Assert.Equal(9, tokenizer.PadId);
            Assert.Equal([3, 4, 5, 9], tokenizer.Encode("ab abc", 64));
            // Truncation keeps the special token.
            Assert.Equal([3, 9], tokenizer.Encode("ab abc", 2));
            // A literal special token in the text is its id.
            Assert.Equal([3, 9, 9], tokenizer.Encode("ab<|endoftext|>", 64));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SentencePiece_bpe_uses_metaspace_byte_fallback_and_added_tokens(bool useEngine)
    {
        var path = Write(SentencePieceJson);
        try
        {
            var tokenizer = EmbeddingTokenizer.Load(path, useEngine);
            Assert.Equal(2, tokenizer.PadId);
            Assert.Equal([0, 8, 9, 1], tokenizer.Encode("hi hi", 64));
            // é is not in the vocabulary: its UTF-8 bytes C3 A9 become byte tokens; "\n\n" is an added token.
            Assert.Equal([0, 8, 10, 11, 3, 8, 1], tokenizer.Encode("hié\n\nhi", 64));
            // Unknown characters without byte tokens become one (fused) <unk>.
            Assert.Equal([0, 4, 1], tokenizer.Encode("zz", 64));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Pooling_strategies_select_and_average_token_states()
    {
        // Two rows of length 3 (row 1 has 2 real tokens), 2 dimensions.
        float[] hidden = [1, 2, 3, 4, 5, 6, /* row 1 */ 7, 8, 9, 10, 0, 0];
        Assert.Equal([1f, 2f], EmbeddingPoolingMath.Pool(EmbeddingPooling.Cls, hidden, 0, 3, 3, 2));
        Assert.Equal([5f, 6f], EmbeddingPoolingMath.Pool(EmbeddingPooling.LastToken, hidden, 0, 3, 3, 2));
        Assert.Equal([9f, 10f], EmbeddingPoolingMath.Pool(EmbeddingPooling.LastToken, hidden, 1, 3, 2, 2));
        Assert.Equal([8f, 9f], EmbeddingPoolingMath.Pool(EmbeddingPooling.Mean, hidden, 1, 3, 2, 2));
        var finished = EmbeddingPoolingMath.Finish([3f, 4f, 12f], 2);
        Assert.Equal(2, finished.Length);
        Assert.Equal(0.6f, finished[0], 5);
        Assert.Equal(0.8f, finished[1], 5);
    }

    [Fact]
    public void Output_selection_follows_the_pooling_and_the_model_outputs()
    {
        Assert.Equal((EmbeddingPooling.SentenceEmbedding, "sentence_embedding"),
            OnnxEmbeddingProvider.SelectOutput(EmbeddingPooling.SentenceEmbedding, ["last_hidden_state", "sentence_embedding"]));
        Assert.Equal((EmbeddingPooling.SentenceEmbedding, "sentence_embedding"),
            OnnxEmbeddingProvider.SelectOutput(EmbeddingPooling.Auto, ["token_embeddings", "sentence_embedding"]));
        Assert.Equal((EmbeddingPooling.Mean, "last_hidden_state"), OnnxEmbeddingProvider.SelectOutput(EmbeddingPooling.Auto, ["last_hidden_state"]));
        Assert.Equal((EmbeddingPooling.Cls, "token_embeddings"),
            OnnxEmbeddingProvider.SelectOutput(EmbeddingPooling.Cls, ["token_embeddings", "sentence_embedding"]));
        Assert.Throws<InvalidDataException>(() => OnnxEmbeddingProvider.SelectOutput(EmbeddingPooling.SentenceEmbedding, ["last_hidden_state"]));
    }

    [Fact]
    public void Catalog_presets_carry_prefixes_pooling_and_matryoshka_sizes()
    {
        var gemma = ModelCatalog.Find(ModelCatalog.EmbeddingGemmaId)!;
        Assert.True(gemma.RequiresLicenseAcceptance);
        Assert.Equal(EmbeddingPooling.SentenceEmbedding, gemma.Pooling);
        var full = ModelCatalog.CreateProfile(gemma, "g", "Gemma");
        Assert.Equal(768, full.Dimensions);
        Assert.Equal(1024, full.MaxInputTokens);
        Assert.Equal("task: search result | query: ", full.QueryPrefix);
        var small = ModelCatalog.CreateProfile(gemma, "g", "Gemma", 256);
        Assert.Equal(256, small.Dimensions);
        Assert.EndsWith("-d256", small.Revision, StringComparison.Ordinal);
        // Unsupported sizes fall back to the full vector.
        Assert.Equal(768, ModelCatalog.CreateProfile(gemma, "g", "Gemma", 300).Dimensions);
        var qwen = ModelCatalog.Find(ModelCatalog.Qwen3EmbeddingId)!;
        Assert.Equal(EmbeddingPooling.LastToken, qwen.Pooling);
        Assert.Equal("", qwen.PassagePrefix);
        Assert.All(ModelCatalog.Models, m =>
        {
            Assert.Contains(m.Files, f => f.LocalName == ModelCatalog.ModelFileName);
            Assert.Contains(m.Files, f => f.LocalName == ModelCatalog.TokenizerFileName);
            Assert.StartsWith("https://", m.LicenseUrl, StringComparison.Ordinal);
            if (m.PreferGpu) return; // GPU variant of the default model: no CPU measurement, no recommendation of its own.
            Assert.NotEqual(ModelRecommendation.None, m.Recommendation);
            Assert.True(m.ReferenceChunksPerSecond > 0, $"{m.Id}: measured throughput missing");
        });
        // The default profile is unchanged by the presets.
        var defaults = ModelCatalog.CreateDefaultProfile();
        Assert.Equal((384, 512, "query: ", "passage: ", true), (defaults.Dimensions, defaults.MaxInputTokens, defaults.QueryPrefix, defaults.PassagePrefix, defaults.IsDefault));
    }
}
