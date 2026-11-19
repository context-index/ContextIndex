using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Storage;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>Knowledge id encoding, cross-database ranking merge and database names (no database needed).</summary>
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
