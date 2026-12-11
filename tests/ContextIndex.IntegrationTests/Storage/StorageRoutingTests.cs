// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.PostgreSql;
using ContextIndex.Infrastructure.Storage;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>Knowledge id encoding, cross-database ranking merge, keyword candidate selection and database names (no database needed).</summary>
public sealed class StorageRoutingTests
{
    [Theory]
    [InlineData(0, 1L)]
    [InlineData(0, 123_456_789L)]
    [InlineData(1, 1L)]
    [InlineData(42, 987_654_321L)]
    [InlineData(KnowledgeIds.MaxSlot, KnowledgeIds.LocalMask)]
    public void Knowledge_ids_round_trip_and_stay_exact_in_json(int slot, long local)
    {
        var id = KnowledgeIds.Encode(slot, local);
        Assert.Equal(slot, KnowledgeIds.SlotOf(id));
        Assert.Equal(local, KnowledgeIds.LocalOf(id));
        Assert.True(id < 1L << 53);
        if (slot == 0) Assert.Equal(local, id); // ids of the shared tables are unchanged
        Assert.Throws<InvalidOperationException>(() => KnowledgeIds.Encode(1, KnowledgeIds.LocalMask + 1));
    }

    [Fact]
    public void Rankings_of_the_same_engine_merge_by_score_and_different_engines_by_rank()
    {
        IReadOnlyList<ChunkScore> a = [new(1, 1, 9.0), new(2, 2, 1.0)];
        IReadOnlyList<ChunkScore> b = [new(3, 3, 5.0), new(4, 4, 4.0)];
        // Same scale (e.g. two SQLite FTS5 databases): ordered by score.
        Assert.Equal([1L, 3, 4, 2], KnowledgeStoreRouter.Merge([("sqlite", a), ("sqlite", b)], 10).Select(h => h.ChunkId));
        // Different engines: never compared by score — interleaved by rank (RRF), so b's best beats a's second.
        IReadOnlyList<ChunkScore> pg = [new(5, 5, 0.01), new(6, 6, 0.005)];
        var mixed = KnowledgeStoreRouter.Merge([("sqlite", a), ("postgresql", pg)], 10).Select(h => h.ChunkId).ToList();
        Assert.Equal([1L, 5, 2, 6], mixed);
        Assert.Equal(2, KnowledgeStoreRouter.Merge([("sqlite", a), ("postgresql", pg)], 2).Count);
    }

    [Fact]
    public void Keyword_candidates_are_the_rarest_terms_within_the_budget_and_always_enough_for_the_limit()
    {
        // 100,000 chunks: budget 5,000; rarest first while they fit, the frequent ones are only scored.
        Assert.Equal([3, 1, 2], PostgresKnowledgeStore.CandidateTerms([40_000, 300, 1_200, 5, 30_000], 100_000, 60));
        // Only frequent terms: the rarest one alone is enough for the limit.
        Assert.Equal([1], PostgresKnowledgeStore.CandidateTerms([40_000, 20_000], 100_000, 60));
        // Rare terms that cannot fill the limit pull in more terms, even beyond the budget.
        Assert.Equal([0, 1, 2], PostgresKnowledgeStore.CandidateTerms([10, 20, 9_000], 100_000, 60));
        // Small databases: at least 2,000 candidates, so every term of a small project is ranked.
        Assert.Equal([2, 0, 1], PostgresKnowledgeStore.CandidateTerms([300, 900, 150], 3_000, 60));
        Assert.Equal(2_000, PostgresKnowledgeStore.KeywordCandidateBudget(10));
        Assert.Equal(10_000, PostgresKnowledgeStore.KeywordCandidateBudget(10_000_000));
        Assert.Equal(["'orders':*", "'xy'"], PostgresKnowledgeStore.BuildTsQueryTerms("orders' & !(xy:*) <-> '"));
    }

    [Theory]
    [InlineData("orders", 1)]
    [InlineData("Orders-API_v2", 3)]
    [InlineData("a-very-long-project-identifier-that-exceeds-forty-characters-by-far", 1)]
    public void Database_names_are_deterministic_safe_and_collision_resistant(string projectId, int generation)
    {
        var name = DatabaseNames.PostgresDatabase("install-1", projectId, generation);
        Assert.Matches("^ci_[a-z0-9_]+_[0-9a-f]{10}$", name);
        Assert.True(name.Length <= 63);
        Assert.Equal(name, DatabaseNames.PostgresDatabase("install-1", projectId, generation));
        Assert.NotEqual(name, DatabaseNames.PostgresDatabase("install-2", projectId, generation));
        Assert.NotEqual(name, DatabaseNames.PostgresDatabase("install-1", projectId, generation + 1));
        Assert.Matches("^[a-z0-9-]+-[0-9a-f]{8}\\.db$", DatabaseNames.SqliteFile("install-1", projectId, generation));
    }
}
