// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Web.Security;

namespace ContextIndex.Web.Tests;

/// <summary>Which models the setup preselects for which hardware, and which it offers.</summary>
public sealed class SetupModelRecommendationTests
{
    private const long Gi = 1L << 30;

    [Theory]
    // Unknown or weak hardware: the smallest models.
    [InlineData(null, 16, false, 0, 500, "multilingual-e5-small", "qwen2.5-0.5b-instruct-q4km")]
    [InlineData(4, 16, false, 0, 500, "multilingual-e5-small", "qwen2.5-0.5b-instruct-q4km")]
    [InlineData(64, 2, true, 24, 500, "multilingual-e5-small", "qwen2.5-0.5b-instruct-q4km")]
    // An 8 GB and a 16 GB machine.
    [InlineData(8, 8, false, 0, 500, "multilingual-e5-small", "qwen3-1.7b-q8")]
    [InlineData(16, 8, false, 0, 500, "multilingual-e5-small", "qwen3-4b-q4km")]
    [InlineData(16, 4, false, 0, 500, "multilingual-e5-small", "qwen3-1.7b-q8")]
    // A large server without a graphics card.
    [InlineData(64, 32, false, 0, 500, "snowflake-arctic-embed-l-v2.0", "qwen3-4b-q4km")]
    // Graphics cards: 8 GB of video memory takes the 8B chat model, 6 GB does not.
    [InlineData(32, 16, true, 8, 500, "multilingual-e5-small-fp16", "qwen3-8b-q4km")]
    [InlineData(32, 16, true, 6, 500, "multilingual-e5-small-fp16", "qwen3-4b-q4km")]
    // A nearly full disk: the smallest models.
    [InlineData(64, 32, true, 24, 1, "multilingual-e5-small", "qwen2.5-0.5b-instruct-q4km")]
    public void The_recommendation_follows_the_hardware(int? memory, int threads, bool gpu, int video, int disk, string embedding, string chat)
    {
        var recommendation = SetupModels.Recommend(new SetupHardware(memory * Gi, threads, gpu ? "GPU" : null, video * Gi, disk * Gi));
        Assert.Equal(embedding, recommendation.Embedding);
        Assert.Equal(chat, recommendation.Chat);
        // Never preselected: a model with license terms of its own.
        Assert.False(ModelCatalog.Find(recommendation.Embedding)!.RequiresLicenseAcceptance);
        Assert.False(ChatModelCatalog.Find(recommendation.Chat)!.SpecialLicenseTerms);
    }

    [Fact]
    public void Only_models_that_suit_the_hardware_are_offered_the_recommended_one_first()
    {
        var small = new SetupHardware(8 * Gi, 8, FreeDiskBytes: 500 * Gi);
        var embedding = SetupModels.EmbeddingChoices(small, SetupModels.SmallestEmbedding);
        Assert.Equal(SetupModels.SmallestEmbedding, embedding[0].Id);
        Assert.DoesNotContain(embedding, m => m.PreferGpu || m.TotalBytes > 1_000_000_000);
        var chat = SetupModels.ChatChoices(small, "qwen3-1.7b-q8", []);
        Assert.Equal("qwen3-1.7b-q8", chat[0].Id);
        Assert.Contains(chat, m => m.Id == SetupModels.SmallestChat);
        Assert.DoesNotContain(chat, m => m.Id == "qwen3-8b-q4km");
        // Unknown memory: every chat model is offered (the smallest one stays preselected).
        Assert.Equal(ChatModelCatalog.Models.Count, SetupModels.ChatChoices(new SetupHardware(null, 8), SetupModels.SmallestChat, []).Count);
    }
}
