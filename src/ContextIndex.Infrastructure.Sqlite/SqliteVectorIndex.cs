// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;
using System.Text;
using Dapper;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>
/// Exact in-process vector search for SQLite. Vectors of a model are loaded lazily — on the first semantic or hybrid query
/// against the database (the web host's startup warm-up runs one in the background when there is enough free memory), never for
/// pages without semantic search — and kept in memory as int8 (per-vector
/// symmetric scale, about a quarter of float32). A query scores all allowed vectors with SIMD int8 dot products, then
/// re-ranks the best candidates with the exact float32 vectors read from the database (unique index lookups), so the
/// returned order and similarities are those of float32 (vectors are L2-normalized: dot product = cosine similarity).
/// The cache is refreshed incrementally (also picking up vectors written by other processes), fully reloaded after
/// deletions, and dropped after <see cref="IdleEviction"/> without queries or under memory pressure.
/// Searches read an immutable snapshot without taking locks, so concurrent queries score in parallel; a refresh builds a new
/// snapshot (appending a segment for new rows) and publishes it atomically.
/// Suitable for individual developers and small teams; PostgreSQL + pgvector (HNSW) is recommended for very large corpora.
/// </summary>
public sealed class SqliteVectorIndex
{
    /// <summary>Incremental refreshes append segments; beyond this many they are merged into one.</summary>
    internal const int MaxSegments = 16;
    /// <summary>How often the row count is re-checked to notice deletions made by other processes.</summary>
    internal static readonly TimeSpan CountCheckInterval = TimeSpan.FromSeconds(60);
    /// <summary>Candidates re-ranked with float32 per requested result (int8 scores only pre-select).</summary>
    internal const int RerankFactor = 4;
    /// <summary>At least this many extra candidates are re-ranked (small limits).</summary>
    internal const int MinRerankCandidates = 32;

    /// <summary>Cached vectors of a model are dropped after this long without a query (host setting; default 15 minutes, zero: never).</summary>
    public static TimeSpan IdleEviction => ContextIndex.Core.Storage.VectorCacheSettings.IdleEviction;

    /// <summary>False keeps float32 vectors in memory (measurements and tests comparing precisions).</summary>
    internal static bool QuantizeInt8 { get; set; } = true;

    private static readonly List<WeakReference<SqliteVectorIndex>> Instances = [];
    private static readonly Timer Sweeper = CreateSweeper();

    private readonly ConcurrentDictionary<string, ModelState> models = new(StringComparer.Ordinal);
    private readonly TimeProvider time;
    private readonly Func<CancellationToken, Task<SqliteConnection>>? open;

    /// <param name="time">Clock for idle eviction (tests).</param>
    /// <param name="open">
    /// Opens a connection to the database. With it, loading the vectors runs on its own connection and to its end even when
    /// the query that started it is cancelled; without it (tests), loads use the query's connection and token.
    /// </param>
    public SqliteVectorIndex(TimeProvider? time = null, Func<CancellationToken, Task<SqliteConnection>>? open = null)
    {
        this.time = time ?? TimeProvider.System;
        this.open = open;
        lock (Instances)
        {
            Instances.RemoveAll(w => !w.TryGetTarget(out _));
            Instances.Add(new WeakReference<SqliteVectorIndex>(this));
        }
        GC.KeepAlive(Sweeper);
    }

    /// <summary>
    /// The process-wide sweeper, created without the execution context of the code that first used the type: a timer keeps the context it
    /// captured for as long as it runs, and that context holds whatever its asynchronous locals hold (a request, a test and its host).
    /// </summary>
    private static Timer CreateSweeper()
    {
        if (ExecutionContext.IsFlowSuppressed()) return new Timer(_ => SweepAll(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
        using (ExecutionContext.SuppressFlow()) return new Timer(_ => SweepAll(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    /// <summary>Approximate memory of all cached vector snapshots of the process (diagnostics).</summary>
    public static long TotalCachedBytes
    {
        get
        {
            long total = 0;
            foreach (var index in LiveInstances()) total += index.CachedBytes;
            return total;
        }
    }

    /// <summary>Approximate memory of this index's snapshots.</summary>
    public long CachedBytes => models.Values.Sum(m => m.Snapshot.ApproximateBytes);

    /// <param name="allowedHashes">The hashes that pass the search's filters; null when every vector of the database passes.</param>
    public async Task<IReadOnlyList<(string TextHash, float Similarity)>> SearchAsync(SqliteConnection connection, string modelKey,
        float[] query, IReadOnlySet<string>? allowedHashes, int limit, CancellationToken cancellationToken)
    {
        var snapshot = await GetAsync(connection, modelKey, cancellationToken);
        if (!snapshot.Quantized) return snapshot.Search(query, allowedHashes, limit);
        var candidates = snapshot.Search(query, allowedHashes, limit + Math.Max(MinRerankCandidates, limit * (RerankFactor - 1)));
        if (candidates.Count == 0) return [];
        return await RerankAsync(connection, modelKey, query, candidates, limit, cancellationToken);
    }

    /// <summary>Exact float32 similarities of the int8 candidates (read by the unique (model_key, text_hash) index), best first.</summary>
    private static async Task<IReadOnlyList<(string TextHash, float Similarity)>> RerankAsync(SqliteConnection connection, string modelKey, float[] query,
        IReadOnlyList<(string TextHash, float Similarity)> candidates, int limit, CancellationToken cancellationToken)
    {
        var exact = new List<(string TextHash, float Similarity)>(candidates.Count);
        foreach (var batch in candidates.Chunk(500))
        {
            await using var command = connection.CreateCommand();
            var sql = new StringBuilder("SELECT text_hash, vector FROM kn_embeddings WHERE model_key = $m AND text_hash IN (");
            command.Parameters.AddWithValue("$m", modelKey);
            for (var i = 0; i < batch.Length; i++)
            {
                if (i > 0) sql.Append(',');
                sql.Append("$h").Append(i);
                command.Parameters.AddWithValue("$h" + i, batch[i].TextHash);
            }
            command.CommandText = sql.Append(')').ToString();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                var vector = MemoryMarshal.Cast<byte, float>((byte[])reader.GetValue(1));
                if (vector.Length != query.Length) continue;
                exact.Add((reader.GetString(0), TensorPrimitives.Dot(query, vector)));
            }
        }
        return exact.OrderByDescending(e => e.Similarity).ThenBy(e => e.TextHash, StringComparer.Ordinal).Take(limit).ToList();
    }

    /// <summary>Loads (or refreshes) the cached vectors of a model without searching them.</summary>
    public Task LoadAsync(SqliteConnection connection, string modelKey, CancellationToken cancellationToken) => GetAsync(connection, modelKey, cancellationToken);

    public void Invalidate(string? modelKey = null)
    {
        if (modelKey is null) models.Clear();
        else models.TryRemove(modelKey, out _);
    }

    /// <summary>Number of cached vectors for a model (diagnostics and tests).</summary>
    internal int CachedCount(string modelKey) => models.TryGetValue(modelKey, out var state) ? state.Snapshot.Count : 0;

    /// <summary>
    /// Drops snapshots that were not queried for <paramref name="idle"/> (the next query loads them again). Snapshots that are
    /// being refreshed are left alone. Returns the number of dropped snapshots.
    /// </summary>
    internal int EvictIdle(TimeSpan idle)
    {
        var evicted = 0;
        var now = time.GetUtcNow().UtcTicks;
        foreach (var (key, state) in models)
        {
            if (!state.Snapshot.Loaded || now - state.LastUsedTicks < idle.Ticks) continue;
            if (!state.Refresh.Wait(0)) continue;
            try
            {
                if (now - state.LastUsedTicks < idle.Ticks) continue;
                models.TryRemove(key, out _);
                evicted++;
            }
            finally
            {
                state.Refresh.Release();
            }
        }
        return evicted;
    }

    private static IEnumerable<SqliteVectorIndex> LiveInstances()
    {
        lock (Instances)
        {
            var live = new List<SqliteVectorIndex>(Instances.Count);
            foreach (var reference in Instances)
                if (reference.TryGetTarget(out var index)) live.Add(index);
            return live;
        }
    }

    /// <summary>Every minute: idle snapshots are dropped; under memory pressure every snapshot idle for a minute.</summary>
    private static void SweepAll()
    {
        try
        {
            var memory = GC.GetGCMemoryInfo();
            var pressure = memory.HighMemoryLoadThresholdBytes > 0 && memory.MemoryLoadBytes >= memory.HighMemoryLoadThresholdBytes;
            var idle = pressure ? TimeSpan.FromMinutes(1) : IdleEviction;
            if (idle <= TimeSpan.Zero) return;
            foreach (var index in LiveInstances()) index.EvictIdle(idle);
        }
        catch (Exception)
        {
            // Eviction is best effort; a failure must never stop the timer.
        }
    }

    private async Task<VectorSnapshot> GetAsync(SqliteConnection connection, string modelKey, CancellationToken cancellationToken)
    {
        var state = models.GetOrAdd(modelKey, _ => new ModelState());
        state.Touch(time);
        // MAX(id) is a single seek on ix_kn_embeddings_model_id; COUNT(*) walks the whole index range and only matters for
        // deletions, which this process handles via Invalidate. Deletions by other processes are noticed periodically.
        var maxId = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COALESCE(MAX(id), 0) FROM kn_embeddings WHERE model_key = @modelKey", new { modelKey }, cancellationToken: cancellationToken));
        var current = state.Snapshot;
        if (current.Loaded && maxId == current.MaxId && !state.CountDue(time)) { VectorCacheMetrics.Lookup(hit: true); return current; }
        VectorCacheMetrics.Lookup(hit: false);
        if (current.Loaded)
        {
            // Another request is already refreshing: keep serving the current snapshot instead of queueing behind it.
            if (!await state.Refresh.WaitAsync(0, cancellationToken)) return current;
        }
        else await state.Refresh.WaitAsync(cancellationToken);
        if (open is null)
        {
            try
            {
                return await RefreshAsync(connection, state, modelKey, maxId);
            }
            finally
            {
                state.Refresh.Release();
            }
        }
        // The (re)load serves every later query, so it is not abandoned when the request that started it is cancelled (a user
        // leaving the search page, a federated query timeout): it runs to its end on its own connection, and the request only
        // stops waiting. Otherwise the next search would load the vectors of a large project from scratch again.
        var refresh = Task.Run(async () =>
        {
            try
            {
                await using var own = await open(CancellationToken.None);
                return await RefreshAsync(own, state, modelKey, maxId);
            }
            finally
            {
                state.Refresh.Release();
            }
        }, CancellationToken.None);
        try
        {
            return await refresh.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && !refresh.IsCompleted)
        {
            _ = refresh.ContinueWith(static t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            throw;
        }
    }

    /// <summary>Loads new (or, after deletions, all) vectors of a model; the caller holds <see cref="ModelState.Refresh"/>.</summary>
    private async Task<VectorSnapshot> RefreshAsync(SqliteConnection connection, ModelState state, string modelKey, long maxId)
    {
        var current = state.Snapshot;
        if (current.Loaded && maxId <= current.MaxId && !state.CountDue(time)) return current;
        if (current.Loaded) maxId = Math.Max(maxId, current.MaxId);
        var count = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COUNT(*) FROM kn_embeddings WHERE model_key = @modelKey AND id <= @maxId", new { modelKey, maxId }));
        state.MarkCountChecked(time);
        if (current.Loaded && maxId == current.MaxId && count == current.Count) return current;
        // Rows were only appended (ids are monotonic): load just the new ones. Otherwise something was deleted: reload.
        var incremental = current.Loaded && maxId >= current.MaxId && count >= current.Count && current.Quantized == QuantizeInt8;
        // Streamed: each vector is quantized as it is read (the float32 rows of a large project are 1.5 GB, read once, never held at once).
        var next = incremental ? await LoadAsync(connection, modelKey, current, current.MaxId, maxId, count - current.Count, state.KnownHashes) : null;
        if (next is null)
        {
            // A full load, or an incremental one that met a hash again (deleted and re-embedded elsewhere): rebuild from scratch.
            state.KnownHashes.Clear();
            next = open is not null && count >= ParallelLoadRows
                ? await LoadInParallelAsync(connection, modelKey, maxId, count, state.KnownHashes)
                : null;
            next ??= (await LoadAsync(connection, modelKey, VectorSnapshot.Create(QuantizeInt8), 0, maxId, count, state.KnownHashes))!;
        }
        state.Snapshot = next;
        return next;
    }

    /// <summary>
    /// Reads the vectors with <paramref name="fromId"/> &lt; id &lt;= <paramref name="maxId"/> in id order straight into a new segment of
    /// <paramref name="current"/> (int8 or float32). Null when a hash is already in the snapshot (the caller reloads everything).
    /// </summary>
    private static async Task<VectorSnapshot?> LoadAsync(SqliteConnection connection, string modelKey, VectorSnapshot current, long fromId, long maxId,
        long expected, HashSet<string> knownHashes)
    {
        var builder = await ReadAsync(connection, modelKey, current.Dimensions, current.Quantized, fromId, maxId, expected, knownHashes);
        return builder is null ? null : current.Append(builder, maxId);
    }

    /// <summary>A full load of at least this many vectors reads id ranges on several connections at once.</summary>
    internal const int ParallelLoadRows = 100_000;

    /// <summary>
    /// A full load split into id ranges read concurrently, each on its own connection (a large project's vectors are read and quantized several
    /// times faster than on one connection). The ranges become consecutive segments. Null when the ranges cannot be planned or a hash occurs
    /// twice (the caller then loads on one connection).
    /// </summary>
    private async Task<VectorSnapshot?> LoadInParallelAsync(SqliteConnection connection, string modelKey, long maxId, long count, HashSet<string> knownHashes)
    {
        var minId = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
            "SELECT MIN(id) FROM kn_embeddings WHERE model_key = @modelKey", new { modelKey }));
        if (minId is not { } first || first > maxId) return null;
        var parts = (int)Math.Clamp(Math.Min(Environment.ProcessorCount / 2, count / (ParallelLoadRows / 2)), 1, 8);
        if (parts < 2) return null;
        var span = (maxId - first + 1 + parts - 1) / parts;
        var bounds = Enumerable.Range(0, parts).Select(i => (From: first - 1 + i * span, To: Math.Min(maxId, first - 1 + (i + 1) * span))).ToList();
        var builders = await Task.WhenAll(bounds.Select(range => Task.Run(async () =>
        {
            await using var own = await open!(CancellationToken.None);
            return await ReadAsync(own, modelKey, 0, QuantizeInt8, range.From, range.To, count / parts, new HashSet<string>(StringComparer.Ordinal));
        })));
        var dimensions = builders.Select(b => b?.Dimensions ?? 0).FirstOrDefault(d => d > 0);
        if (builders.Any(b => b is null || (b.Count > 0 && b.Dimensions != dimensions))) return null;
        foreach (var builder in builders)
        {
            foreach (var hash in builder!.Hashes)
            {
                if (knownHashes.Add(hash)) continue;
                knownHashes.Clear();
                return null;
            }
        }
        var snapshot = VectorSnapshot.Create(QuantizeInt8);
        foreach (var builder in builders) snapshot = snapshot.Append(builder!, maxId);
        return snapshot;
    }

    /// <summary>
    /// Streams the vectors with <paramref name="fromId"/> &lt; id &lt;= <paramref name="toId"/> in id order into a segment builder; null when a hash
    /// is already in <paramref name="knownHashes"/> (the hashes added so far are removed again).
    /// </summary>
    private static async Task<VectorSnapshot.SegmentBuilder?> ReadAsync(SqliteConnection connection, string modelKey, int dimensions, bool quantized,
        long fromId, long toId, long expected, HashSet<string> knownHashes)
    {
        var maxId = toId;
        var builder = new VectorSnapshot.SegmentBuilder(dimensions, quantized, (int)Math.Clamp(expected, 0, int.MaxValue));
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT text_hash, vector FROM kn_embeddings WHERE model_key = $model AND id > $from AND id <= $max ORDER BY id";
        command.Parameters.AddWithValue("$model", modelKey);
        command.Parameters.AddWithValue("$from", fromId);
        command.Parameters.AddWithValue("$max", maxId);
        await using var reader = await command.ExecuteReaderAsync();
        var buffer = Array.Empty<byte>();
        while (await reader.ReadAsync())
        {
            var hash = reader.GetString(0);
            var length = (int)reader.GetBytes(1, 0, null, 0, 0);
            if (buffer.Length < length) buffer = new byte[Math.Max(length, buffer.Length * 2)];
            reader.GetBytes(1, 0, buffer, 0, length);
            var vector = MemoryMarshal.Cast<byte, float>(buffer.AsSpan(0, length));
            // A different vector space can never be compared: skipped defensively.
            if (!builder.Accepts(vector.Length)) continue;
            if (!knownHashes.Add(hash))
            {
                foreach (var added in builder.Hashes) knownHashes.Remove(added);
                return null;
            }
            builder.Add(hash, vector);
        }
        return builder;
    }

    private sealed class ModelState
    {
        public SemaphoreSlim Refresh { get; } = new(1, 1);
        /// <summary>Hashes contained in <see cref="Snapshot"/>; only touched while holding <see cref="Refresh"/>.</summary>
        public HashSet<string> KnownHashes { get; } = new(StringComparer.Ordinal);
        public volatile VectorSnapshot Snapshot = VectorSnapshot.Empty;
        private long countCheckedAtTicks;
        private long lastUsedTicks;

        public long LastUsedTicks => Interlocked.Read(ref lastUsedTicks);

        public void Touch(TimeProvider time) => Interlocked.Exchange(ref lastUsedTicks, time.GetUtcNow().UtcTicks);

        public bool CountDue(TimeProvider time) =>
            time.GetUtcNow().UtcTicks - Interlocked.Read(ref countCheckedAtTicks) >= CountCheckInterval.Ticks;

        public void MarkCountChecked(TimeProvider time) => Interlocked.Exchange(ref countCheckedAtTicks, time.GetUtcNow().UtcTicks);
    }
}

/// <summary>
/// Immutable set of vectors of one model, stored as contiguous segments (hash per row + row-major values): int8 with one
/// scale per vector (<c>value ≈ scale × int8</c>, symmetric, ±127) or float32.
/// </summary>
internal sealed class VectorSnapshot
{
    public static readonly VectorSnapshot Empty = new([], 0, 0, 0, loaded: false, quantized: true);
    private static readonly VectorSnapshot EmptyFloat = new([], 0, 0, 0, loaded: false, quantized: false);

    private readonly Segment[] segments;

    private VectorSnapshot(Segment[] segments, long maxId, int count, int dimensions, bool loaded, bool quantized)
    {
        this.segments = segments;
        MaxId = maxId;
        Count = count;
        Dimensions = dimensions;
        Loaded = loaded;
        Quantized = quantized;
    }

    /// <summary>An empty, not yet loaded snapshot with int8 or float32 storage.</summary>
    public static VectorSnapshot Create(bool quantized) => quantized ? Empty : EmptyFloat;

    public long MaxId { get; }
    public int Count { get; }
    public int Dimensions { get; }
    public bool Loaded { get; }
    public bool Quantized { get; }
    public int SegmentCount => segments.Length;

    /// <summary>Approximate managed memory: values, scales and the hash strings with their references.</summary>
    public long ApproximateBytes => (long)Count * ((Quantized ? Dimensions + sizeof(float) : Dimensions * sizeof(float)) + 2L * 64 + 48);

    /// <summary>
    /// Returns a snapshot with <paramref name="rows"/> appended, or null when a row repeats a hash that is already present
    /// (the caller then reloads everything). <paramref name="knownHashes"/> is updated with the appended hashes.
    /// </summary>
    public VectorSnapshot? Append(IReadOnlyList<(long Id, string TextHash, int Dimensions, byte[] Vector)> rows, long maxId, HashSet<string> knownHashes)
    {
        var dimensions = Dimensions;
        var hashes = new List<string>(rows.Count);
        var data = new List<byte[]>(rows.Count);
        var added = new List<string>(rows.Count);
        foreach (var row in rows)
        {
            var length = row.Vector.Length / sizeof(float);
            if (dimensions == 0) dimensions = length;
            if (length != dimensions) continue; // a different vector space can never be compared; skip defensively
            if (!knownHashes.Add(row.TextHash))
            {
                foreach (var hash in added) knownHashes.Remove(hash);
                return null;
            }
            added.Add(row.TextHash);
            hashes.Add(row.TextHash);
            data.Add(row.Vector);
        }
        if (hashes.Count == 0) return new VectorSnapshot(segments, maxId, Count, dimensions, loaded: true, Quantized);
        var segment = Segment.Create(hashes, data, dimensions, Quantized);
        Segment[] next;
        if (segments.Length + 1 > MaxSegmentsBeforeMerge) next = [Segment.Merge([.. segments, segment], dimensions)];
        else next = [.. segments, segment];
        return new VectorSnapshot(next, maxId, Count + hashes.Count, dimensions, loaded: true, Quantized);
    }

    private static int MaxSegmentsBeforeMerge => SqliteVectorIndex.MaxSegments;

    /// <summary>
    /// Top-<paramref name="limit"/> by dot product among vectors whose hash is allowed (best first): exact for float32
    /// snapshots, int8 approximations (re-ranked by the caller) for quantized ones.
    /// </summary>
    public List<(string TextHash, float Similarity)> Search(float[] query, IReadOnlySet<string>? allowedHashes, int limit)
    {
        if (Count == 0 || limit <= 0 || allowedHashes is { Count: 0 } || (Dimensions != 0 && Dimensions != query.Length)) return [];
        var dims = Dimensions;
        var quantizedQuery = Quantized ? new sbyte[dims] : null;
        var queryScale = quantizedQuery is null ? 1f : Quantize(query, quantizedQuery);
        // Ranges of rows are scored in parallel, each keeping its own best `limit`, and merged; a small snapshot is one range.
        var ranges = new List<(Segment Segment, int Start, int End)>();
        foreach (var segment in segments)
        {
            for (var start = 0; start < segment.Hashes.Length; start += SearchRangeRows)
                ranges.Add((segment, start, Math.Min(segment.Hashes.Length, start + SearchRangeRows)));
        }
        var partial = new List<(string Hash, float Similarity)>[ranges.Count];
        void Score(int r)
        {
            var (segment, start, end) = ranges[r];
            var top = new PriorityQueue<string, float>(limit + 1);
            for (var i = start; i < end; i++)
            {
                var hash = segment.Hashes[i];
                if (allowedHashes is not null && !allowedHashes.Contains(hash)) continue;
                var similarity = quantizedQuery is null
                    ? TensorPrimitives.Dot(query, new ReadOnlySpan<float>(segment.Floats, i * dims, dims))
                    : DotInt8(quantizedQuery, new ReadOnlySpan<sbyte>(segment.Bytes, i * dims, dims)) * queryScale * segment.Scales![i];
                if (top.Count < limit) top.Enqueue(hash, similarity);
                else if (top.TryPeek(out _, out var lowest) && similarity > lowest)
                {
                    top.Dequeue();
                    top.Enqueue(hash, similarity);
                }
            }
            var list = new List<(string, float)>(top.Count);
            while (top.TryDequeue(out var hash, out var similarity)) list.Add((hash, similarity));
            partial[r] = list;
        }
        if (ranges.Count <= 1)
        {
            for (var r = 0; r < ranges.Count; r++) Score(r);
        }
        else Parallel.For(0, ranges.Count, new ParallelOptions { MaxDegreeOfParallelism = SearchParallelism }, Score);
        return partial.SelectMany(p => p).OrderByDescending(p => p.Similarity).ThenBy(p => p.Hash, StringComparer.Ordinal).Take(limit).ToList();
    }

    /// <summary>Rows scored per parallel range (6 to 12 MB of int8 values at 384 to 768 dimensions).</summary>
    internal const int SearchRangeRows = 16_384;

    /// <summary>Threads of one search: at most half the processors (concurrent searches and the host keep the rest).</summary>
    private static int SearchParallelism => Math.Clamp(Environment.ProcessorCount / 2, 1, 8);

    /// <summary>A snapshot with the vectors of <paramref name="builder"/> appended as a new segment (merged beyond the segment limit).</summary>
    public VectorSnapshot Append(SegmentBuilder builder, long maxId)
    {
        var dimensions = Dimensions == 0 ? builder.Dimensions : Dimensions;
        if (builder.Count == 0) return new VectorSnapshot(segments, maxId, Count, dimensions, loaded: true, Quantized);
        var segment = builder.Build();
        Segment[] next = segments.Length + 1 > MaxSegmentsBeforeMerge ? [Segment.Merge([.. segments, segment], dimensions)] : [.. segments, segment];
        return new VectorSnapshot(next, maxId, Count + builder.Count, dimensions, loaded: true, Quantized);
    }

    /// <summary>Collects streamed vectors of one segment, quantized (int8) or as float32, in arrays grown as needed.</summary>
    internal sealed class SegmentBuilder(int dimensions, bool quantized, int expected)
    {
        private readonly List<string> hashes = new(Math.Clamp(expected, 0, 1 << 22));
        private sbyte[] bytes = [];
        private float[] floats = [];
        private float[] scales = [];
        private int capacity;

        public int Dimensions { get; private set; } = dimensions;
        public int Count => hashes.Count;
        public IReadOnlyList<string> Hashes => hashes;

        /// <summary>Whether a vector of this length belongs to the segment's vector space (the first vector sets it).</summary>
        public bool Accepts(int length)
        {
            if (Dimensions == 0 && length > 0) Dimensions = length;
            return length > 0 && length == Dimensions;
        }

        public void Add(string hash, ReadOnlySpan<float> vector)
        {
            var index = hashes.Count;
            if (index == capacity) Grow(Math.Max(index + 1, Math.Max(capacity == 0 ? expected : 0, capacity * 2)));
            if (quantized) scales[index] = Quantize(vector, bytes.AsSpan(index * Dimensions, Dimensions));
            else vector.CopyTo(floats.AsSpan(index * Dimensions, Dimensions));
            hashes.Add(hash);
        }

        private void Grow(int rows)
        {
            rows = Math.Max(rows, 16);
            if (quantized)
            {
                Array.Resize(ref bytes, rows * Dimensions);
                Array.Resize(ref scales, rows);
            }
            else Array.Resize(ref floats, rows * Dimensions);
            capacity = rows;
        }

        public Segment Build()
        {
            var count = hashes.Count;
            if (quantized)
            {
                if (bytes.Length != count * Dimensions) Array.Resize(ref bytes, count * Dimensions);
                if (scales.Length != count) Array.Resize(ref scales, count);
                return new Segment([.. hashes], null, bytes, scales);
            }
            if (floats.Length != count * Dimensions) Array.Resize(ref floats, count * Dimensions);
            return new Segment([.. hashes], floats, null, null);
        }
    }

    /// <summary>Symmetric int8 quantization (±127); returns the scale (value ≈ scale × int8). A zero vector gets scale 0.</summary>
    internal static float Quantize(ReadOnlySpan<float> vector, Span<sbyte> target)
    {
        var max = TensorPrimitives.MaxMagnitude(vector);
        max = MathF.Abs(max);
        if (max == 0 || !float.IsFinite(max))
        {
            target.Clear();
            return 0;
        }
        var factor = 127f / max;
        for (var i = 0; i < vector.Length; i++) target[i] = (sbyte)Math.Clamp(MathF.Round(vector[i] * factor), -127, 127);
        return max / 127f;
    }

    /// <summary>Integer dot product of two int8 vectors (SIMD: widened to 16-bit products, accumulated in 32 bits).</summary>
    internal static int DotInt8(ReadOnlySpan<sbyte> a, ReadOnlySpan<sbyte> b)
    {
        var i = 0;
        var sum = 0;
        if (Vector.IsHardwareAccelerated && a.Length >= Vector<sbyte>.Count)
        {
            var accumulator = Vector<int>.Zero;
            for (; i <= a.Length - Vector<sbyte>.Count; i += Vector<sbyte>.Count)
            {
                Vector.Widen(new Vector<sbyte>(a[i..]), out var a0, out var a1);
                Vector.Widen(new Vector<sbyte>(b[i..]), out var b0, out var b1);
                // |127 × 127| = 16129 fits into 16 bits.
                Vector.Widen(a0 * b0, out var p0, out var p1);
                Vector.Widen(a1 * b1, out var p2, out var p3);
                accumulator += p0 + p1 + p2 + p3;
            }
            sum = Vector.Sum(accumulator);
        }
        for (; i < a.Length; i++) sum += a[i] * b[i];
        return sum;
    }

    internal sealed class Segment(string[] hashes, float[]? floats, sbyte[]? bytes, float[]? scales)
    {
        public string[] Hashes { get; } = hashes;
        public float[]? Floats { get; } = floats;
        public sbyte[]? Bytes { get; } = bytes;
        public float[]? Scales { get; } = scales;

        public static Segment Create(List<string> hashes, List<byte[]> vectors, int dimensions, bool quantized)
        {
            if (!quantized)
            {
                var data = new float[vectors.Count * dimensions];
                for (var i = 0; i < vectors.Count; i++) MemoryMarshal.Cast<byte, float>(vectors[i]).CopyTo(data.AsSpan(i * dimensions, dimensions));
                return new Segment([.. hashes], data, null, null);
            }
            var bytes = new sbyte[vectors.Count * dimensions];
            var scales = new float[vectors.Count];
            for (var i = 0; i < vectors.Count; i++)
                scales[i] = Quantize(MemoryMarshal.Cast<byte, float>(vectors[i]), bytes.AsSpan(i * dimensions, dimensions));
            return new Segment([.. hashes], null, bytes, scales);
        }

        public static Segment Merge(IReadOnlyList<Segment> parts, int dimensions)
        {
            var total = parts.Sum(p => p.Hashes.Length);
            var hashes = new string[total];
            var quantized = parts[0].Bytes is not null;
            var floats = quantized ? null : new float[total * dimensions];
            var bytes = quantized ? new sbyte[total * dimensions] : null;
            var scales = quantized ? new float[total] : null;
            var offset = 0;
            foreach (var part in parts)
            {
                part.Hashes.CopyTo(hashes, offset);
                if (quantized)
                {
                    part.Bytes!.CopyTo(bytes!, offset * dimensions);
                    part.Scales!.CopyTo(scales!, offset);
                }
                else part.Floats!.CopyTo(floats!, offset * dimensions);
                offset += part.Hashes.Length;
            }
            return new Segment(hashes, floats, bytes, scales);
        }
    }
}

/// <summary>contextindex.embeddings.cache.*: memory of the in-process vector cache and its hits and misses (SQLite stores).</summary>
internal static class VectorCacheMetrics
{
    private static readonly System.Diagnostics.Metrics.Counter<long> Lookups = ContextIndex.Core.Diagnostics.ContextIndexTelemetry.Meter.CreateCounter<long>(
        "contextindex.embeddings.cache.lookups", "{lookup}", "Vector cache lookups of semantic searches (hit: served from memory; miss: loaded or refreshed).");

    static VectorCacheMetrics() =>
        ContextIndex.Core.Diagnostics.ContextIndexTelemetry.Meter.CreateObservableGauge("contextindex.embeddings.cache.memory", () => SqliteVectorIndex.TotalCachedBytes, "By",
            "Approximate memory of the cached vectors (SQLite stores).");

    public static void Lookup(bool hit) => Lookups.Add(1, new KeyValuePair<string, object?>("contextindex.cache.result", hit ? "hit" : "miss"));
}
