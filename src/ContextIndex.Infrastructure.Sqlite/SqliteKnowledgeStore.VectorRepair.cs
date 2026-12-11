// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Storage;
using Dapper;

namespace ContextIndex.Infrastructure.Sqlite;

public sealed partial class SqliteKnowledgeStore : IEmbeddingVectorRepair
{
    public async Task<int> DeleteEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> textHashes, CancellationToken cancellationToken)
    {
        if (textHashes.Count == 0) return 0;
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            var removed = 0;
            foreach (var slice in textHashes.Chunk(500))
            {
                removed += await connection.ExecuteAsync(new CommandDefinition(
                    "DELETE FROM kn_embeddings WHERE model_key = @modelKey AND text_hash IN @hashes",
                    new { modelKey, hashes = slice }, cancellationToken: cancellationToken));
            }
            if (removed > 0) vectors.Invalidate();
            return removed;
        }
        finally
        {
            ReleaseWrite();
        }
    }
}
