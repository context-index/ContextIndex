// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Storage;

namespace ContextIndex.Infrastructure.Storage;

public sealed partial class KnowledgeStoreRouter : IVectorExport
{
    /// <summary>A page of a project's vectors from the project's database (empty when its store cannot export).</summary>
    public async Task<IReadOnlyList<VectorExportRow>> ReadVectorPageAsync(string projectId, string modelKey, long afterId, int limit, CancellationToken cancellationToken)
    {
        var pages = await FanOutAsync<IReadOnlyList<VectorExportRow>>([projectId], null,
            (store, _, ct) => store is IVectorExport export ? export.ReadVectorPageAsync(projectId, modelKey, afterId, limit, ct) : Task.FromResult<IReadOnlyList<VectorExportRow>>([]),
            cancellationToken);
        return pages.SelectMany(p => p.Result).ToList();
    }

    /// <summary>Maps text-hash hits to chunks in every database of the request's projects (filters applied there), merged by score.</summary>
    public async Task<IReadOnlyList<ChunkScore>> MapVectorHitsAsync(VectorSearchRequest request, IReadOnlyDictionary<string, double> scores, CancellationToken cancellationToken)
    {
        var lists = await FanOutAsync(request.Filter.ProjectIds, request.Failures,
            (store, group, ct) => store is IVectorExport export
                ? export.MapVectorHitsAsync(request with { Filter = request.Filter with { ProjectIds = group.Projects }, Failures = null }, scores, ct)
                : Task.FromResult<IReadOnlyList<ChunkScore>>([]),
            cancellationToken);
        // Cosine similarities of one model are comparable across databases.
        return lists.SelectMany(l => l.Result.Select(h => Encode(l.Group.Slot, h))).OrderByDescending(h => h.Score).ThenBy(h => h.ChunkId).Take(request.Limit).ToList();
    }
}
