using System.Collections.Concurrent;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using Dapper;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>
/// Exact in-process vector search for SQLite: vectors per model are cached in memory and scored with SIMD dot
/// products (vectors are L2-normalized, so dot product = cosine similarity). The cache is refreshed incrementally
/// from the database (also picking up vectors written by other processes) and fully reloaded after deletions.
/// Searches read an immutable snapshot without taking locks, so concurrent queries score in parallel; a refresh
/// builds a new snapshot (appending a segment for new rows) and publishes it atomically.
/// Suitable for individual developers and small teams; PostgreSQL + pgvector (HNSW) is recommended for very large corpora.
/// </summary>
public sealed class SqliteVectorIndex
{
    /// <summary>Incremental refreshes append segments; beyond this many they are merged into one.</summary>
    internal const int MaxSegments = 16;
    /// <summary>How often the row count is re-checked to notice deletions made by other processes.</summary>
    internal static readonly TimeSpan CountCheckInterval = TimeSpan.FromSeconds(60);

    private readonly ConcurrentDictionary<string, ModelState> models = new(StringComparer.Ordinal);
    private readonly TimeProvider time;

    public SqliteVectorIndex(TimeProvider? time = null) => this.time = time ?? TimeProvider.System;

    public async Task<IReadOnlyList<(string TextHash, float Similarity)>> SearchAsync(SqliteConnection connection, string modelKey,
        float[] query, IReadOnlySet<string> allowedHashes, int limit, CancellationToken cancellationToken)
    {
        var snapshot = await GetAsync(connection, modelKey, cancellationToken);
        return snapshot.Search(query, allowedHashes, limit);
    }

    public void Invalidate(string? modelKey = null)
    {
        if (modelKey is null) models.Clear();
        else models.TryRemove(modelKey, out _);
    }

    /// <summary>Number of cached vectors for a model (diagnostics and tests).</summary>
    internal int CachedCount(string modelKey) => models.TryGetValue(modelKey, out var state) ? state.Snapshot.Count : 0;

    private async Task<VectorSnapshot> GetAsync(SqliteConnection connection, string modelKey, CancellationToken cancellationToken)
    {
        var state = models.GetOrAdd(modelKey, _ => new ModelState());
        // MAX(id) is a single seek on ix_kn_embeddings_model_id; COUNT(*) walks the whole index range and only matters for
        // deletions, which this process handles via Invalidate. Deletions by other processes are noticed periodically.
        var maxId = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COALESCE(MAX(id), 0) FROM kn_embeddings WHERE model_key = @modelKey", new { modelKey }, cancellationToken: cancellationToken));
        var current = state.Snapshot;
        if (current.Loaded && maxId == current.MaxId && !state.CountDue(time)) return current;
        if (current.Loaded)
        {
            // Another request is already refreshing: keep serving the current snapshot instead of queueing behind it.
            if (!await state.Refresh.WaitAsync(0, cancellationToken)) return current;
        }
        else await state.Refresh.WaitAsync(cancellationToken);
        try
        {
            current = state.Snapshot;
            if (current.Loaded && maxId <= current.MaxId && !state.CountDue(time)) return current;
            if (current.Loaded) maxId = Math.Max(maxId, current.MaxId);
            var count = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                "SELECT COUNT(*) FROM kn_embeddings WHERE model_key = @modelKey AND id <= @maxId", new { modelKey, maxId }, cancellationToken: cancellationToken));
            state.MarkCountChecked(time);
            if (current.Loaded && maxId == current.MaxId && count == current.Count) return current;
            // Rows were only appended (ids are monotonic): load just the new ones. Otherwise something was deleted: reload.
            var incremental = current.Loaded && maxId >= current.MaxId && count >= current.Count;
            var fromId = incremental ? current.MaxId : 0;
            var rows = (await connection.QueryAsync<(long Id, string TextHash, int Dimensions, byte[] Vector)>(new CommandDefinition(
                "SELECT id, text_hash, dimensions, vector FROM kn_embeddings WHERE model_key = @modelKey AND id > @fromId AND id <= @maxId ORDER BY id",
                new { modelKey, fromId, maxId }, cancellationToken: cancellationToken))).ToList();
            var next = incremental ? current.Append(rows, maxId, state.KnownHashes) : null;
            if (next is null)
            {
                if (incremental)
                {
                    // A hash re-appeared (deleted and re-embedded elsewhere): rebuild from scratch.
                    rows = (await connection.QueryAsync<(long Id, string TextHash, int Dimensions, byte[] Vector)>(new CommandDefinition(
                        "SELECT id, text_hash, dimensions, vector FROM kn_embeddings WHERE model_key = @modelKey AND id <= @maxId ORDER BY id",
                        new { modelKey, maxId }, cancellationToken: cancellationToken))).ToList();
                }
                state.KnownHashes.Clear();
                next = VectorSnapshot.Empty.Append(rows, maxId, state.KnownHashes)!;
            }
            state.Snapshot = next;
            return next;
        }
        finally
        {
            state.Refresh.Release();
        }
    }

    private sealed class ModelState
    {
        public SemaphoreSlim Refresh { get; } = new(1, 1);
        /// <summary>Hashes contained in <see cref="Snapshot"/>; only touched while holding <see cref="Refresh"/>.</summary>
        public HashSet<string> KnownHashes { get; } = new(StringComparer.Ordinal);
        public volatile VectorSnapshot Snapshot = VectorSnapshot.Empty;
        private long countCheckedAtTicks;

        public bool CountDue(TimeProvider time) =>
            time.GetUtcNow().UtcTicks - Interlocked.Read(ref countCheckedAtTicks) >= CountCheckInterval.Ticks;

        public void MarkCountChecked(TimeProvider time) => Interlocked.Exchange(ref countCheckedAtTicks, time.GetUtcNow().UtcTicks);
    }
}

/// <summary>Immutable set of vectors of one model, stored as contiguous segments (hash per row + row-major floats).</summary>
internal sealed class VectorSnapshot
{
    public static readonly VectorSnapshot Empty = new([], 0, 0, 0, loaded: false);

    private readonly Segment[] segments;

    private VectorSnapshot(Segment[] segments, long maxId, int count, int dimensions, bool loaded)
    {
        this.segments = segments;
        MaxId = maxId;
        Count = count;
        Dimensions = dimensions;
        Loaded = loaded;
    }

    public long MaxId { get; }
    public int Count { get; }
    public int Dimensions { get; }
    public bool Loaded { get; }
    public int SegmentCount => segments.Length;

    /// <summary>
    /// Returns a snapshot with <paramref name="rows"/> appended, or null when a row repeats a hash that is already present
    /// (the caller then reloads everything). <paramref name="knownHashes"/> is updated with the appended hashes.
    /// </summary>
    public VectorSnapshot? Append(IReadOnlyList<(long Id, string TextHash, int Dimensions, byte[] Vector)> rows, long maxId, HashSet<string> knownHashes)
    {
        var dimensions = Dimensions;
        var hashes = new List<string>(rows.Count);
        var data = new List<float[]>(rows.Count);
        var added = new List<string>(rows.Count);
        foreach (var row in rows)
        {
            var vector = MemoryMarshal.Cast<byte, float>(row.Vector);
            if (dimensions == 0) dimensions = vector.Length;
            if (vector.Length != dimensions) continue; // a different vector space can never be compared; skip defensively
            if (!knownHashes.Add(row.TextHash))
            {
                foreach (var hash in added) knownHashes.Remove(hash);
                return null;
            }
            added.Add(row.TextHash);
            hashes.Add(row.TextHash);
            data.Add(vector.ToArray());
        }
        if (hashes.Count == 0) return new VectorSnapshot(segments, maxId, Count, dimensions, loaded: true);
        var segment = Segment.Create(hashes, data, dimensions);
        Segment[] next;
        if (segments.Length + 1 > MaxSegmentsBeforeMerge) next = [Segment.Merge([.. segments, segment], dimensions)];
        else next = [.. segments, segment];
        return new VectorSnapshot(next, maxId, Count + hashes.Count, dimensions, loaded: true);
    }

    private static int MaxSegmentsBeforeMerge => SqliteVectorIndex.MaxSegments;

    /// <summary>Exact top-<paramref name="limit"/> by dot product among vectors whose hash is allowed (best first).</summary>
    public List<(string TextHash, float Similarity)> Search(float[] query, IReadOnlySet<string> allowedHashes, int limit)
    {
        if (Count == 0 || limit <= 0 || allowedHashes.Count == 0 || (Dimensions != 0 && Dimensions != query.Length)) return [];
        var top = new PriorityQueue<string, float>(limit + 1);
        var dims = Dimensions;
        foreach (var segment in segments)
        {
            var data = segment.Data;
            for (var i = 0; i < segment.Hashes.Length; i++)
            {
                var hash = segment.Hashes[i];
                if (!allowedHashes.Contains(hash)) continue;
                var similarity = TensorPrimitives.Dot(query, new ReadOnlySpan<float>(data, i * dims, dims));
                if (top.Count < limit) top.Enqueue(hash, similarity);
                else if (top.TryPeek(out _, out var lowest) && similarity > lowest)
                {
                    top.Dequeue();
                    top.Enqueue(hash, similarity);
                }
            }
        }
        var results = new List<(string, float)>(top.Count);
        while (top.TryDequeue(out var hash, out var similarity)) results.Add((hash, similarity));
        results.Reverse();
        return results;
    }

    private sealed class Segment(string[] hashes, float[] data)
    {
        public string[] Hashes { get; } = hashes;
        public float[] Data { get; } = data;

        public static Segment Create(List<string> hashes, List<float[]> vectors, int dimensions)
        {
            var data = new float[vectors.Count * dimensions];
            for (var i = 0; i < vectors.Count; i++) vectors[i].CopyTo(data, i * dimensions);
            return new Segment([.. hashes], data);
        }

        public static Segment Merge(IReadOnlyList<Segment> parts, int dimensions)
        {
            var total = parts.Sum(p => p.Hashes.Length);
            var hashes = new string[total];
            var data = new float[total * dimensions];
            var offset = 0;
            foreach (var part in parts)
            {
                part.Hashes.CopyTo(hashes, offset);
                part.Data.CopyTo(data, offset * dimensions);
                offset += part.Hashes.Length;
            }
            return new Segment(hashes, data);
        }
    }
}
