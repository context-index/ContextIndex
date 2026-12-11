// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.InteropServices;
using System.Text;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Storage;

namespace ContextIndex.Infrastructure.Sqlite;

public sealed partial class SqliteKnowledgeStore : IVectorExport
{
    public async Task<IReadOnlyList<VectorExportRow>> ReadVectorPageAsync(string projectId, string modelKey, long afterId, int limit, CancellationToken cancellationToken) =>
        await ReadInterruptiblyAsync<IReadOnlyList<VectorExportRow>>(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT e.id, e.text_hash, e.vector FROM kn_embeddings e
                WHERE e.model_key = $m AND e.id > $after AND EXISTS (SELECT 1 FROM kn_chunks c WHERE c.text_hash = e.text_hash AND c.project_id = $p)
                ORDER BY e.id LIMIT $limit
                """;
            command.Parameters.AddWithValue("$m", modelKey);
            command.Parameters.AddWithValue("$after", afterId);
            command.Parameters.AddWithValue("$p", projectId);
            command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 10_000));
            var rows = new List<VectorExportRow>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                rows.Add(new VectorExportRow(reader.GetInt64(0), reader.GetString(1), MemoryMarshal.Cast<byte, float>((byte[])reader.GetValue(2)).ToArray()));
            return rows;
        }, cancellationToken);

    public async Task<IReadOnlyList<ChunkScore>> MapVectorHitsAsync(VectorSearchRequest request, IReadOnlyDictionary<string, double> scores, CancellationToken cancellationToken)
    {
        if (request.Filter.ProjectIds.Count == 0 || scores.Count == 0) return [];
        return await ReadInterruptiblyAsync<IReadOnlyList<ChunkScore>>(async connection =>
        {
            var results = new List<ChunkScore>();
            await using var command = connection.CreateCommand();
            var sql = new StringBuilder("SELECT c.id, c.document_id, c.text_hash FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id WHERE c.text_hash IN (");
            sql.Append(AddList(command, "$h", scores.Keys)).Append(')');
            AppendFilter(sql, command, request.Filter);
            command.CommandText = sql.ToString();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                results.Add(new ChunkScore(reader.GetInt64(0), reader.GetInt64(1), scores[reader.GetString(2)]));
            return results.OrderByDescending(r => r.Score).ThenBy(r => r.ChunkId).Take(request.Limit).ToList();
        }, cancellationToken);
    }
}
