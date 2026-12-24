// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Storage;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Storage;

public sealed partial class KnowledgeStoreRouter : IEmbeddingVectorRepair
{
    /// <summary>Deletes the vectors in the shared tables and every active project database (a store without the operation is skipped).</summary>
    public async Task<int> DeleteEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> textHashes, CancellationToken cancellationToken)
    {
        if (textHashes.Count == 0) return 0;
        var removed = shared.Store is IEmbeddingVectorRepair sharedRepair ? await sharedRepair.DeleteEmbeddingsAsync(modelKey, textHashes, cancellationToken) : 0;
        foreach (var database in await catalog.ActiveDatabasesAsync(cancellationToken))
        {
            try
            {
                using var handle = await OpenAsync(database, cancellationToken);
                if (handle.Store is not IEmbeddingVectorRepair repair) continue;
                // A search index of the database copied these vectors. Marked first, so that it never counts as up to date with the old ones.
                if (handle.Store is IKnowledgeIndexSource source && (await source.GetIndexHeadAsync(cancellationToken)).State is { Length: > 0 })
                    await handle.Store.SetMetaAsync(database.ProjectId, KnowledgeIndexMeta.VectorRepair, Guid.NewGuid().ToString("N"), cancellationToken);
                removed += await repair.DeleteEmbeddingsAsync(modelKey, textHashes, cancellationToken);
            }
            catch (ProjectStorageUnavailableException ex)
            {
                logger.LogWarning("Skipping the vector repair of project {Project}: {Reason}", database.ProjectId, ex.Message);
            }
        }
        return removed;
    }
}
