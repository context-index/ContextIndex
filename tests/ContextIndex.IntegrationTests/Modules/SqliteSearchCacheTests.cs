using System.Runtime.InteropServices;
using ContextIndex.Infrastructure.Sqlite;

namespace ContextIndex.IntegrationTests.Modules;

/// <summary>Unit tests of the in-memory structures behind SQLite search: the generation cache and vector snapshots.</summary>
public sealed class GenerationCacheTests
{
    [Fact]
    public void Hit_only_for_the_same_generation()
    {
        var cache = new GenerationCache<string>(capacity: 4);
        cache.Set("a", 5, "v5");
        Assert.True(cache.TryGet("a", 5, out var value));
        Assert.Equal("v5", value);
        Assert.False(cache.TryGet("a", 6, out _));
        Assert.False(cache.TryGet("a", 4, out _));
        Assert.False(cache.TryGet("b", 5, out _));
    }

    [Fact]
    public void An_older_result_never_replaces_a_newer_one()
    {
        var cache = new GenerationCache<string>(capacity: 4);
        cache.Set("a", 7, "new");
        cache.Set("a", 6, "old"); // a slow request that started before the write finishes last
        Assert.True(cache.TryGet("a", 7, out var value));
        Assert.Equal("new", value);
        cache.Set("a", 8, "newer");
        Assert.True(cache.TryGet("a", 8, out value));
        Assert.Equal("newer", value);
    }

    [Fact]
    public void Capacity_is_bounded_and_stale_generations_are_evicted_first()
    {
        var cache = new GenerationCache<string>(capacity: 3);
        cache.Set("old1", 1, "x");
        cache.Set("old2", 1, "x");
        cache.Set("cur1", 2, "x");
        cache.Set("cur2", 2, "x"); // full: generation-1 entries go first
        Assert.True(cache.Count <= 3);
        Assert.True(cache.TryGet("cur1", 2, out _));
        Assert.True(cache.TryGet("cur2", 2, out _));
        Assert.False(cache.TryGet("old1", 1, out _));
        for (var i = 0; i < 10; i++) cache.Set("k" + i, 2, "x");
        Assert.True(cache.Count <= 3);
    }

    [Fact]
    public void Filter_keys_are_order_insensitive_but_distinguish_every_field()
    {
        var a = new Core.Storage.KnowledgeFilter { ProjectIds = ["b", "a"], DocumentKinds = ["sql", "markdown"] };
        var b = new Core.Storage.KnowledgeFilter { ProjectIds = ["a", "b"], DocumentKinds = ["markdown", "sql"] };
        Assert.Equal(SqliteKnowledgeStore.FilterCacheKey(a), SqliteKnowledgeStore.FilterCacheKey(b));
        var variants = new[]
        {
            a, a with { ProjectIds = ["a"] }, a with { DocumentKinds = null }, a with { Branch = "main" }, a with { PathPrefix = "src/" },
            a with { Scope = Core.Projects.KnowledgeScope.Approved }, a with { CommittedOnly = true }, a with { SourceIds = [Guid.Empty] },
            // Values that could collide if fields were simply concatenated.
            a with { Branch = "x", PathPrefix = "y" }, a with { Branch = "y", PathPrefix = "x" },
        };
        Assert.Equal(variants.Length, variants.Select(SqliteKnowledgeStore.FilterCacheKey).Distinct().Count());
    }
}

public sealed class VectorSnapshotTests
{
    private static (long, string, int, byte[]) Row(long id, string hash, float[] vector) =>
        (id, hash, vector.Length, MemoryMarshal.AsBytes(vector.AsSpan()).ToArray());

    private static float[] Normalized(Random random, int dimensions)
    {
        var v = new float[dimensions];
        for (var i = 0; i < dimensions; i++) v[i] = (float)(random.NextDouble() * 2 - 1);
        var norm = MathF.Sqrt(v.Sum(x => x * x));
        for (var i = 0; i < dimensions; i++) v[i] /= norm;
        return v;
    }

    [Fact]
    public void Search_returns_the_exact_top_k_among_allowed_vectors_across_segments_and_merges()
    {
        var random = new Random(42);
        var known = new HashSet<string>(StringComparer.Ordinal);
        var all = new List<(string Hash, float[] Vector)>();
        var snapshot = VectorSnapshot.Empty;
        long id = 0;
        // More appends than MaxSegments, so the segments are merged at least once.
        for (var batch = 0; batch < SqliteVectorIndex.MaxSegments + 5; batch++)
        {
            var rows = new List<(long, string, int, byte[])>();
            for (var i = 0; i < 7; i++)
            {
                var vector = Normalized(random, 32);
                var hash = $"h{++id:D5}";
                all.Add((hash, vector));
                rows.Add(Row(id, hash, vector));
            }
            snapshot = snapshot.Append(rows, id, known)!;
            Assert.NotNull(snapshot);
            Assert.True(snapshot.SegmentCount <= SqliteVectorIndex.MaxSegments);
        }
        Assert.Equal(all.Count, snapshot.Count);
        Assert.Equal(id, snapshot.MaxId);

        var query = Normalized(random, 32);
        var allowed = all.Where((_, i) => i % 3 != 0).Select(a => a.Hash).ToHashSet(StringComparer.Ordinal);
        var expected = all.Where(a => allowed.Contains(a.Hash))
            .Select(a => (a.Hash, Similarity: a.Vector.Zip(query, (x, y) => x * y).Sum()))
            .OrderByDescending(a => a.Similarity).Take(10).ToList();
        var actual = snapshot.Search(query, allowed, 10);
        Assert.Equal(expected.Select(e => e.Hash), actual.Select(a => a.TextHash));
        for (var i = 0; i < expected.Count; i++) Assert.Equal(expected[i].Similarity, actual[i].Similarity, 4);
    }

    [Fact]
    public void Append_rejects_a_repeated_hash_so_the_index_reloads()
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        var snapshot = VectorSnapshot.Empty.Append([Row(1, "a", [1, 0]), Row(2, "b", [0, 1])], 2, known)!;
        Assert.Null(snapshot.Append([Row(3, "c", [1, 0]), Row(4, "a", [0, 1])], 4, known));
        Assert.Equal(new[] { "a", "b" }, known.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Mismatched_query_dimensions_or_empty_filters_return_nothing()
    {
        var snapshot = VectorSnapshot.Empty.Append([Row(1, "a", [1, 0])], 1, new HashSet<string>(StringComparer.Ordinal))!;
        Assert.Empty(snapshot.Search([1, 0, 0], new HashSet<string> { "a" }, 5));
        Assert.Empty(snapshot.Search([1, 0], new HashSet<string>(), 5));
        Assert.Single(snapshot.Search([1, 0], new HashSet<string> { "a" }, 5));
    }
}
