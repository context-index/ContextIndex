// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Text;

namespace ContextIndex.UnitTests.Indexing;

/// <summary>
/// The token estimate shared by the chunks (<c>TokenEstimate</c>) and the embedding token count of servers without a usage field and of
/// plugin providers (<see cref="EmbeddingTokenSource.Estimate"/>).
/// </summary>
public sealed class EmbeddingTextTests
{
    [Theory]
    [InlineData("", 1)]
    [InlineData("abc", 1)]
    [InlineData("abcd", 1)]
    [InlineData("abcdefgh", 2)]
    [InlineData("passage: Orders are archived nightly.", 9)]
    public void Estimate_is_about_four_characters_per_token_and_at_least_one(string text, int expected) =>
        Assert.Equal(expected, EmbeddingText.EstimateTokens(text));

    [Fact]
    public void A_composed_chunk_is_estimated_from_its_embedded_text()
    {
        var composed = EmbeddingText.Compose("Orders", "Archive", new string('x', 10_000));
        Assert.Equal(EmbeddingText.MaxCharacters, composed.Length); // cut like the embedded text
        Assert.Equal(EmbeddingText.MaxCharacters / 4, EmbeddingText.EstimateTokens(composed));
    }
}
