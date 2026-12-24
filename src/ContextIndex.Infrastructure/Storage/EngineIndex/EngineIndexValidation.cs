// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Storage;
using ContextIndex.Engine.Storage;

namespace ContextIndex.Infrastructure.Storage.EngineIndex;

/// <summary>
/// Compares an engine index with the knowledge tables it was built from, before any search uses it: the numbers, the identity of every document,
/// and the results of sample searches in both.
/// </summary>
internal static class EngineIndexValidation
{
    /// <summary>Sample searches per kind.</summary>
    internal const int Samples = 20;
    internal const int Top = 10;
    /// <summary>The share of the first results that must be the same, over all samples.</summary>
    internal const double RequiredOverlap = 0.9;

    public static async Task<IReadOnlyList<StorageValidationCheck>> RunAsync(IKnowledgeStore store, IKnowledgeIndexSource source, IndexStoreBase engine, string projectId,
        CancellationToken cancellationToken)
    {
        var checks = new List<StorageValidationCheck>();
        void Count(string name, long expected, long actual) =>
            checks.Add(new StorageValidationCheck(name, expected == actual, string.Create(CultureInfo.InvariantCulture, $"{actual} of {expected}")));

        var documents = await EngineIndexSync.ListSourceAsync(source, projectId, cancellationToken);
        var stored = await EngineIndexSync.ListEngineAsync(engine, projectId, cancellationToken);
        var statistics = await engine.GetStatisticsAsync(projectId, cancellationToken);
        Count("documents", documents.Count, statistics.Documents);
        Count("chunks", documents.Sum(d => d.Chunks), statistics.Chunks);
        Count("vectors", await source.CountChunkVectorsAsync(projectId, cancellationToken), statistics.Vectors ?? -1);
        Count("content", documents.Count, documents.Count(d => EngineIndexSync.IsSame(d, stored.GetValueOrDefault(EngineIndexSync.Key(d.Id)))));

        var samples = await SampleAsync(source, documents, cancellationToken);
        var filter = new KnowledgeFilter { ProjectIds = [projectId] };
        var keyword = new Overlap();
        foreach (var query in samples.Select(QueryOf).OfType<string>())
        {
            var request = new KeywordSearchRequest(query, filter, Top);
            keyword.Add(await store.KeywordSearchAsync(request with { Limit = Top * 3 }, cancellationToken), await EngineIndexQueries.KeywordAsync(engine, request, cancellationToken));
        }
        checks.Add(keyword.Check("keyword-search"));

        var vector = new Overlap();
        foreach (var model in await source.ListVectorModelsAsync(cancellationToken))
        {
            var vectors = await source.ReadIndexVectorsAsync(model, samples.Select(s => s.TextHash).ToHashSet(StringComparer.Ordinal), cancellationToken);
            foreach (var sample in vectors.OrderBy(v => v.Key, StringComparer.Ordinal))
            {
                var request = new VectorSearchRequest(model, sample.Value, filter, Top);
                vector.Add(await store.VectorSearchAsync(request with { Limit = Top * 3 }, cancellationToken), await EngineIndexQueries.VectorAsync(engine, request, cancellationToken));
            }
        }
        checks.Add(vector.Check("vector-search"));
        return checks;
    }

    /// <summary>One chunk of documents spread evenly over the project: the same ones every time.</summary>
    private static async Task<List<IndexSourceChunk>> SampleAsync(IKnowledgeIndexSource source, List<IndexSourceDocument> documents, CancellationToken cancellationToken)
    {
        var filled = documents.Where(d => d.Chunks > 0).ToList();
        var samples = new List<IndexSourceChunk>();
        for (var i = 0; i < Math.Min(Samples, filled.Count); i++)
        {
            var document = filled[(int)((long)i * filled.Count / Math.Min(Samples, filled.Count))];
            // A chunk in the middle: first chunks are often only a title.
            var after = document.FirstChunkId + (document.LastChunkId - document.FirstChunkId) / 2 - 1;
            samples.AddRange(await source.ReadIndexChunksAsync([document.Id], after, 1, cancellationToken));
        }
        return samples;
    }

    /// <summary>The three longest words of a chunk as a query.</summary>
    private static string? QueryOf(IndexSourceChunk chunk)
    {
        var words = Persistence.KeywordTokenizer.Tokenize(chunk.Text).Where(w => w.Length is >= 3 and <= 40).Distinct(StringComparer.Ordinal)
            .OrderByDescending(w => w.Length).ThenBy(w => w, StringComparer.Ordinal).Take(3).ToList();
        return words.Count == 0 ? null : string.Join(' ', words);
    }

    /// <summary>How many of the first results of the tables the index finds too. Results with the same score are interchangeable.</summary>
    private sealed class Overlap
    {
        private int queries;
        private int expected;
        private int found;

        public void Add(IReadOnlyList<ChunkScore> tables, IReadOnlyList<ChunkScore> index)
        {
            queries++;
            var top = Math.Min(Top, tables.Count);
            if (top == 0)
            {
                // Nothing expected: a result of the index is a difference.
                expected += index.Count;
                return;
            }
            var last = tables[top - 1].Score;
            var accepted = tables.Where((t, i) => i < top || Math.Abs(t.Score - last) <= 1e-6 * Math.Max(1, Math.Abs(last))).Select(t => t.ChunkId).ToHashSet();
            expected += top;
            found += Math.Min(top, index.Count(h => accepted.Contains(h.ChunkId)));
        }

        public StorageValidationCheck Check(string name) => new(name, found >= expected * RequiredOverlap,
            string.Create(CultureInfo.InvariantCulture, $"{found} of {expected} first results are the same in {queries} sample searches"));
    }
}
