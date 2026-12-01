// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge.Search;

namespace ContextIndex.IntegrationTests.Modules;

/// <summary>Reciprocal-rank fusion (k = 60) of keyword and semantic rankings.</summary>
public sealed class SearchFusionTests
{
    private static ChunkScore Hit(long chunk, long document) => new(chunk, document, 1);

    [Fact]
    public void Scores_are_reciprocal_ranks_and_hits_in_both_lists_are_hybrid()
    {
        var keyword = new[] { Hit(1, 10), Hit(2, 20), Hit(3, 30) };
        var semantic = new[] { Hit(3, 30), Hit(4, 40) };
        var fused = SearchService.Fuse(keyword, [semantic]);

        Assert.Equal(4, fused.Count);
        Assert.Equal(1.0 / 61, fused[1].Score, 12);
        Assert.Equal(1.0 / 62, fused[2].Score, 12);
        Assert.Equal(1.0 / 63 + 1.0 / 61, fused[3].Score, 12);
        Assert.Equal(1.0 / 62, fused[4].Score, 12);
        Assert.True(fused[3].Keyword && fused[3].Semantic);
        Assert.True(fused[1].Keyword && !fused[1].Semantic);
        Assert.True(!fused[4].Keyword && fused[4].Semantic);
        // A chunk found by both rankings outranks the top hit of a single ranking.
        Assert.True(fused[3].Score > fused[1].Score);
    }

    [Fact]
    public void Several_semantic_lists_add_up_and_raw_scores_are_ignored()
    {
        var a = new[] { new ChunkScore(7, 1, 0.01) };
        var b = new[] { new ChunkScore(7, 1, 0.99) };
        var fused = SearchService.Fuse([], [a, b]);
        Assert.Equal(2.0 / 61, Assert.Single(fused.Values).Score, 12);
    }

    [Fact]
    public void Fusion_is_deterministic_regardless_of_list_order_of_equal_scores()
    {
        var keyword = Enumerable.Range(1, 50).Select(i => Hit(i, i % 7)).ToArray();
        var semantic = Enumerable.Range(25, 50).Reverse().Select(i => Hit(i, i % 7)).ToArray();
        var first = SearchService.Fuse(keyword, [semantic]).OrderBy(p => p.Key).Select(p => (p.Key, p.Value.Score)).ToList();
        var second = SearchService.Fuse(keyword, [semantic]).OrderBy(p => p.Key).Select(p => (p.Key, p.Value.Score)).ToList();
        Assert.Equal(first, second);
    }

    [Fact]
    public void Empty_inputs_produce_no_hits()
    {
        Assert.Empty(SearchService.Fuse([], []));
        Assert.Empty(SearchService.Fuse([], [[]]));
    }
}
