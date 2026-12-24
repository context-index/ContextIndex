// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Storage;
using ContextIndex.Engine;
using ContextIndex.Engine.Storage;
using ContextIndex.Infrastructure.Persistence;

namespace ContextIndex.Infrastructure.Storage.EngineIndex;

/// <summary>Searches an engine index like the product searches its own tables, with the product's ids in the results.</summary>
internal static class EngineIndexQueries
{
    /// <summary>
    /// Whether the engine index can answer a search with this filter. Path, branch, scope and "committed only" need columns the engine does not
    /// have; such searches use the product's tables.
    /// </summary>
    public static bool Supports(KnowledgeFilter filter, string projectId, int limit) =>
        limit is >= 1 and <= IndexStoreBase.MaxSearchLimit && filter.ProjectIds.Count == 1 && filter.ProjectIds.First() == projectId
        && string.IsNullOrEmpty(filter.Branch) && string.IsNullOrEmpty(filter.PathPrefix) && filter.Scope is null && !filter.CommittedOnly;

    public static async Task<IReadOnlyList<ChunkScore>> KeywordAsync(IndexStoreBase engine, KeywordSearchRequest request, CancellationToken cancellationToken)
    {
        var words = new List<string>();
        var beginnings = new List<string>();
        foreach (var term in KnowledgeRows.QueryTerms(request.Query))
        {
            var text = string.Join(' ', KeywordTokenizer.Tokenize(term));
            // From four characters on a term also finds longer words, as in the product's own tables (German compounds).
            if (text.Length > 0) (term.Length >= 4 ? beginnings : words).Add(text);
        }
        if (words.Count + beginnings.Count == 0) return [];
        var hits = await engine.KeywordSearchAsync(new KeywordQuery(request.Query, words, Filter(request.Filter)) { PrefixTerms = beginnings, Limit = request.Limit }, cancellationToken);
        return await MapAsync(engine, hits.Select(h => (h.ChunkId, h.DocumentId, h.Score)).ToList(), cancellationToken);
    }

    public static async Task<IReadOnlyList<ChunkScore>> VectorAsync(IndexStoreBase engine, VectorSearchRequest request, CancellationToken cancellationToken)
    {
        var hits = await engine.SearchVectorsAsync(new VectorQuery(request.ModelKey, request.Vector, request.Limit, Filter(request.Filter)), cancellationToken);
        return await MapAsync(engine, hits.Select(h => (h.ChunkId, h.DocumentId, h.Score)).ToList(), cancellationToken);
    }

    /// <summary>The engine's ids become the product's: the ordinal of a chunk is its id, the key of a document its id (<see cref="EngineIndexSync"/>).</summary>
    private static async Task<IReadOnlyList<ChunkScore>> MapAsync(IndexStoreBase engine, List<(long Chunk, long Document, double Score)> hits, CancellationToken cancellationToken)
    {
        if (hits.Count == 0) return [];
        var chunks = (await engine.GetChunksAsync(hits.Select(h => h.Chunk).ToList(), cancellationToken)).ToDictionary(c => c.Id, c => (long)c.Ordinal);
        var documents = (await engine.GetDocumentsAsync(hits.Select(h => h.Document).Distinct().ToList(), cancellationToken))
            .ToDictionary(d => d.Id, d => long.Parse(d.Key, NumberStyles.None, CultureInfo.InvariantCulture));
        return hits.Where(h => chunks.ContainsKey(h.Chunk) && documents.ContainsKey(h.Document))
            .Select(h => new ChunkScore(chunks[h.Chunk], documents[h.Document], h.Score)).ToList();
    }

    private static SearchFilter Filter(KnowledgeFilter filter) => new(filter.ProjectIds.ToList())
    {
        Kinds = filter.DocumentKinds is { Count: > 0 } kinds ? kinds.ToList() : null,
        SourceIds = filter.SourceIds is { Count: > 0 } sources ? sources.ToList() : null,
    };
}
