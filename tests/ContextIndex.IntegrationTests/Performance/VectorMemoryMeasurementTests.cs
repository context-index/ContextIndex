// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Runtime.InteropServices;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Sqlite;
using ContextIndex.IntegrationTests.Modules;
using Dapper;
using Microsoft.Data.Sqlite;

namespace ContextIndex.IntegrationTests.Performance;

/// <summary>
/// Measures the in-memory vector cache of a real SQLite project database (a copy: <c>CONTEXTINDEX_TEST_VECTOR_DB</c>, project
/// <c>CONTEXTINDEX_TEST_VECTOR_PROJECT</c>): managed memory, cold load and warm search latency with float32 and with int8 +
/// float32 re-ranking, and the agreement of the top 10 (queries: stored vectors with a little noise). Writes
/// <c>vector-memory.txt</c> to <c>CONTEXTINDEX_TEST_EVAL_REPORT_DIR</c>. Measurement only; skipped without the variables.
/// </summary>
[Collection(PerformanceCollection.Name)]
public sealed class VectorMemoryMeasurementTests
{
    [Fact]
    public async Task Measure_vector_cache_memory_and_latency_of_a_project_database()
    {
        var file = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_VECTOR_DB");
        var project = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_VECTOR_PROJECT");
        Assert.SkipWhen(file is null || project is null || !File.Exists(file), "Set CONTEXTINDEX_TEST_VECTOR_DB and CONTEXTINDEX_TEST_VECTOR_PROJECT.");
        var ct = TestContext.Current.CancellationToken;
        var connectionString = new SqliteConnectionStringBuilder { DataSource = file }.ToString();
        string model;
        List<float[]> samples;
        await using (var connection = new SqliteConnection(connectionString))
        {
            await connection.OpenAsync(ct);
            model = await connection.ExecuteScalarAsync<string>("SELECT model_key FROM kn_embeddings GROUP BY model_key ORDER BY COUNT(*) DESC LIMIT 1") ?? "";
            samples = (await connection.QueryAsync<byte[]>("SELECT vector FROM kn_embeddings WHERE model_key = @model ORDER BY random() LIMIT 50", new { model }))
                .Select(b => MemoryMarshal.Cast<byte, float>(b).ToArray()).ToList();
        }
        var random = new Random(5);
        var queries = samples.Select(v =>
        {
            var q = v.Select(x => x + (float)(random.NextDouble() - 0.5) * 0.02f).ToArray();
            var norm = MathF.Sqrt(q.Sum(x => x * x));
            return q.Select(x => x / norm).ToArray();
        }).ToList();
        var filter = new KnowledgeFilter { ProjectIds = [project!] };
        var lines = new List<string> { $"database {Path.GetFileName(file)}, model {model}, {queries.Count} queries" };
        var tops = new Dictionary<bool, List<long[]>>();
        try
        {
            foreach (var int8 in new[] { false, true })
            {
                SqliteVectorIndex.QuantizeInt8 = int8;
                var store = new SqliteKnowledgeStore(connectionString);
                GC.Collect();
                GC.WaitForPendingFinalizers();
                var before = GC.GetTotalMemory(forceFullCollection: true);
                var cold = Stopwatch.StartNew();
                await store.VectorSearchAsync(new VectorSearchRequest(model, queries[0], filter, 10), ct);
                cold.Stop();
                GC.Collect();
                var after = GC.GetTotalMemory(forceFullCollection: true);
                var latencies = new List<double>();
                var results = new List<long[]>();
                foreach (var query in queries)
                {
                    var watch = Stopwatch.StartNew();
                    var hits = await store.VectorSearchAsync(new VectorSearchRequest(model, query, filter, 10), ct);
                    latencies.Add(watch.Elapsed.TotalMilliseconds);
                    results.Add(hits.Select(h => h.ChunkId).ToArray());
                }
                tops[int8] = results;
                latencies.Sort();
                lines.Add($"{(int8 ? "int8+rerank" : "float32"),-12} vectors {store.Vectors.CachedCount(model):N0}, cache ≈{store.Vectors.CachedBytes / 1048576.0:N0} MB (estimate), " +
                    $"managed heap +{(after - before) / 1048576.0:N0} MB, cold first search {cold.Elapsed.TotalSeconds:0.00} s (load from SQLite), " +
                    $"warm search p50 {latencies[latencies.Count / 2]:0.0} ms p95 {latencies[(int)(latencies.Count * 0.95)]:0.0} ms");
                await store.DisposeAsync();
                GC.KeepAlive(store);
            }
        }
        finally
        {
            SqliteVectorIndex.QuantizeInt8 = true;
        }
        var same = tops[false].Zip(tops[true], (a, b) => a.SequenceEqual(b)).Count(x => x);
        var overlap = tops[false].Zip(tops[true], (a, b) => a.Intersect(b).Count() / (double)Math.Max(1, a.Length)).Average();
        lines.Add($"top 10 identical for {same} of {queries.Count} queries, average overlap {overlap:P1}");
        foreach (var line in lines) TestContext.Current.SendDiagnosticMessage(line);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EVAL_REPORT_DIR") is { Length: > 0 } reports)
        {
            Directory.CreateDirectory(reports);
            await File.WriteAllLinesAsync(Path.Combine(reports, "vector-memory.txt"), lines, ct);
        }
        Assert.True(overlap >= 0.99, string.Join('\n', lines));
    }
}
