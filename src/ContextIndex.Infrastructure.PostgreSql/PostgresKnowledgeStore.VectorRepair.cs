// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Storage;
using Dapper;

namespace ContextIndex.Infrastructure.PostgreSql;

public sealed partial class PostgresKnowledgeStore : IEmbeddingVectorRepair
{
    public async Task<int> DeleteEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> textHashes, CancellationToken cancellationToken)
    {
        if (textHashes.Count == 0) return 0;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var removed = 0;
        foreach (var slice in textHashes.Chunk(500))
        {
            removed += await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM kn_embeddings WHERE model_key = @modelKey AND text_hash = ANY(@hashes)",
                new { modelKey, hashes = slice }, cancellationToken: cancellationToken));
        }
        Interlocked.Increment(ref localWrites);
        modelStats.Clear();
        return removed;
    }
}
