// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Storage;
using Npgsql;
using Pgvector;

namespace ContextIndex.Infrastructure.PostgreSql;

public sealed partial class PostgresKnowledgeStore : IVectorExport
{
    public async Task<IReadOnlyList<VectorExportRow>> ReadVectorPageAsync(string projectId, string modelKey, long afterId, int limit, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT e.id, e.text_hash, e.embedding FROM kn_embeddings e
            WHERE e.model_key = @m AND e.id > @after AND EXISTS (SELECT 1 FROM kn_chunks c WHERE c.text_hash = e.text_hash AND c.project_id = @p)
            ORDER BY e.id LIMIT @limit
            """, connection);
        Add(command, "m", modelKey);
        Add(command, "after", afterId);
        Add(command, "p", projectId);
        Add(command, "limit", Math.Clamp(limit, 1, 10_000));
        var rows = new List<VectorExportRow>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            rows.Add(new VectorExportRow(reader.GetInt64(0), reader.GetString(1), reader.GetFieldValue<Vector>(2).ToArray()));
        return rows;
    }

    public async Task<IReadOnlyList<ChunkScore>> MapVectorHitsAsync(VectorSearchRequest request, IReadOnlyDictionary<string, double> scores, CancellationToken cancellationToken)
    {
        if (request.Filter.ProjectIds.Count == 0 || scores.Count == 0) return [];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand { Connection = connection };
        var sql = new StringBuilder("SELECT c.id, c.document_id, c.text_hash FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id WHERE c.text_hash = ANY(@hashes)");
        Add(command, "hashes", scores.Keys.ToArray());
        AppendFilter(sql, command, request.Filter);
        command.CommandText = sql.ToString();
        var results = new List<ChunkScore>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            results.Add(new ChunkScore(reader.GetInt64(0), reader.GetInt64(1), scores[reader.GetString(2)]));
        return results.OrderByDescending(r => r.Score).ThenBy(r => r.ChunkId).Take(request.Limit).ToList();
    }
}
