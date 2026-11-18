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
/// Suitable for individual developers and small teams; PostgreSQL + pgvector (HNSW) is recommended for very large corpora.
/// </summary>
public sealed class SqliteVectorIndex
{
    private readonly ConcurrentDictionary<string, ModelVectors> models = new(StringComparer.Ordinal);

    public async Task<IReadOnlyList<(string TextHash, float Similarity)>> SearchAsync(SqliteConnection connection, string modelKey,
        float[] query, IReadOnlySet<string> allowedHashes, int limit, CancellationToken cancellationToken)
    {
        var vectors = await GetAsync(connection, modelKey, cancellationToken);
        if (vectors.Dimensions != 0 && vectors.Dimensions != query.Length) return [];
        var top = new PriorityQueue<string, float>(limit + 1);
        lock (vectors.Gate)
        {
            foreach (var (hash, vector) in vectors.Items)
            {
                if (!allowedHashes.Contains(hash)) continue;
                var similarity = TensorPrimitives.Dot(query, vector);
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

    public void Invalidate(string? modelKey = null)
    {
        if (modelKey is null) models.Clear();
        else models.TryRemove(modelKey, out _);
    }

    private async Task<ModelVectors> GetAsync(SqliteConnection connection, string modelKey, CancellationToken cancellationToken)
    {
        var vectors = models.GetOrAdd(modelKey, _ => new ModelVectors());
        var state = await connection.QuerySingleAsync<(long MaxId, long Count)>(new CommandDefinition(
            "SELECT COALESCE(MAX(id), 0), COUNT(*) FROM kn_embeddings WHERE model_key = @modelKey", new { modelKey }, cancellationToken: cancellationToken));
        if (state.MaxId == vectors.MaxId && state.Count == vectors.Items.Count) return vectors;
        await vectors.Refresh.WaitAsync(cancellationToken);
        try
        {
            if (state.MaxId == vectors.MaxId && state.Count == vectors.Items.Count) return vectors;
            var incremental = state.MaxId > vectors.MaxId && state.Count >= vectors.Items.Count;
            var fromId = incremental ? vectors.MaxId : 0;
            var rows = await connection.QueryAsync<(long Id, string TextHash, int Dimensions, byte[] Vector)>(new CommandDefinition(
                "SELECT id, text_hash, dimensions, vector FROM kn_embeddings WHERE model_key = @modelKey AND id > @fromId ORDER BY id",
                new { modelKey, fromId }, cancellationToken: cancellationToken));
            lock (vectors.Gate)
            {
                if (!incremental) vectors.Items.Clear();
                foreach (var row in rows)
                {
                    vectors.Items[row.TextHash] = MemoryMarshal.Cast<byte, float>(row.Vector).ToArray();
                    vectors.Dimensions = row.Dimensions;
                    vectors.MaxId = Math.Max(vectors.MaxId, row.Id);
                }
                if (!incremental) vectors.MaxId = state.MaxId;
            }
            return vectors;
        }
        finally
        {
            vectors.Refresh.Release();
        }
    }

    private sealed class ModelVectors
    {
        public Lock Gate { get; } = new();
        public SemaphoreSlim Refresh { get; } = new(1, 1);
        public Dictionary<string, float[]> Items { get; } = new(StringComparer.Ordinal);
        public long MaxId { get; set; }
        public int Dimensions { get; set; }
    }
}
