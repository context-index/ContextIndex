// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.InteropServices;
using ContextIndex.Core.Storage;
using ContextIndex.Engine.Storage;
using ContextIndex.Engine.Store.Sqlite;
using ContextIndex.Engine.Vectors;
using ContextIndex.Infrastructure.Storage.EngineIndex;
using Dapper;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>The search indexes of ContextIndex Engine: what they are built from, and their files beside the project database.</summary>
public sealed partial class SqliteKnowledgeStore : IKnowledgeIndexSource, IEngineIndexHost
{
    public async Task<KnowledgeIndexHead> GetIndexHeadAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT CAST(COALESCE((SELECT value FROM kn_meta WHERE key = 'generation'), '0') AS INTEGER),
                   COALESCE((SELECT MAX(id) FROM kn_embeddings), 0),
                   (SELECT value FROM kn_meta WHERE key = $repair), (SELECT value FROM kn_meta WHERE key = $state)
            """;
        command.Parameters.AddWithValue("$repair", KnowledgeIndexMeta.VectorRepair);
        command.Parameters.AddWithValue("$state", KnowledgeIndexMeta.State);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new KnowledgeIndexHead(reader.GetInt64(0), reader.GetInt64(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3));
    }

    public async Task<IReadOnlyList<IndexSourceDocument>> ListIndexDocumentsAsync(string projectId, long afterId, int limit, CancellationToken cancellationToken) =>
        await ReadInterruptiblyAsync<IReadOnlyList<IndexSourceDocument>>(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT d.id, d.source_id, d.kind, COALESCE(MIN(c.id), 0), COALESCE(MAX(c.id), 0), COUNT(c.id)
                FROM kn_documents d LEFT JOIN kn_chunks c ON c.document_id = d.id
                WHERE d.project_id = $p AND d.id > $after GROUP BY d.id ORDER BY d.id LIMIT $limit
                """;
            command.Parameters.AddWithValue("$p", projectId);
            command.Parameters.AddWithValue("$after", afterId);
            command.Parameters.AddWithValue("$limit", limit);
            var rows = new List<IndexSourceDocument>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                rows.Add(new IndexSourceDocument(reader.GetInt64(0), Guid.Parse(reader.GetString(1)), reader.GetString(2), reader.GetInt64(3), reader.GetInt64(4), reader.GetInt64(5)));
            return rows;
        }, cancellationToken);

    public async Task<IReadOnlyList<IndexSourceChunk>> ReadIndexChunksAsync(IReadOnlyCollection<long> documentIds, long afterChunkId, int limit, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0) return [];
        return await ReadInterruptiblyAsync<IReadOnlyList<IndexSourceChunk>>(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT id, document_id, start_line, end_line, heading_path, text, search_text, text_hash FROM kn_chunks WHERE document_id IN (" +
                                  AddList(command, "$d", documentIds.Cast<object>()) + ") AND id > $after ORDER BY id LIMIT $limit";
            command.Parameters.AddWithValue("$after", afterChunkId);
            command.Parameters.AddWithValue("$limit", limit);
            var rows = new List<IndexSourceChunk>();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                rows.Add(new IndexSourceChunk(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt32(2), reader.GetInt32(3), reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.GetString(5), reader.GetString(6), reader.GetString(7)));
            return rows;
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListVectorModelsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        return (await connection.QueryAsync<string>(new CommandDefinition("SELECT DISTINCT model_key FROM kn_embeddings ORDER BY model_key",
            cancellationToken: cancellationToken))).ToList();
    }

    public async Task<IReadOnlyDictionary<string, float[]>> ReadIndexVectorsAsync(string modelKey, IReadOnlyCollection<string> textHashes, CancellationToken cancellationToken)
    {
        var vectors = new Dictionary<string, float[]>(StringComparer.Ordinal);
        if (textHashes.Count == 0) return vectors;
        return await ReadInterruptiblyAsync<IReadOnlyDictionary<string, float[]>>(async connection =>
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT text_hash, vector FROM kn_embeddings WHERE model_key = $m AND text_hash IN (" + AddList(command, "$h", textHashes) + ")";
            command.Parameters.AddWithValue("$m", modelKey);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                vectors[reader.GetString(0)] = MemoryMarshal.Cast<byte, float>((byte[])reader.GetValue(1)).ToArray();
            return vectors;
        }, cancellationToken);
    }

    public async Task<long> CountChunkVectorsAsync(string projectId, CancellationToken cancellationToken) =>
        await ReadInterruptiblyAsync(connection => connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COUNT(*) FROM kn_chunks c JOIN kn_embeddings e ON e.text_hash = c.text_hash WHERE c.project_id = @projectId", new { projectId },
            cancellationToken: cancellationToken)), cancellationToken);

    // ------------------------------------------------------------------ the engine's index files

    private string RequiredDatabaseFile => DatabaseFile ?? throw new InvalidOperationException("An in-memory database has no search index files.");

    public IndexStoreBase CreateEngineStore(string build) => new SqliteIndexStore(EngineIndexFiles.FileOf(RequiredDatabaseFile, build))
    {
        VectorIndexOptions = InMemoryVectorIndexOptions.Default with
        {
            // Zero means "never" for the product's setting.
            IdleTimeout = VectorCacheSettings.IdleEviction > TimeSpan.Zero ? VectorCacheSettings.IdleEviction : TimeSpan.FromDays(3650),
        },
    };

    public Task PrepareEngineBuildAsync(string build, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<string>> ListEngineBuildsAsync(CancellationToken cancellationToken) => Task.FromResult(EngineIndexFiles.Builds(RequiredDatabaseFile));

    public Task<bool> DropEngineBuildAsync(string build, CancellationToken cancellationToken) => EngineIndexFiles.DeleteAsync(RequiredDatabaseFile, build, cancellationToken);

    public void TrimEngineStore(IndexStoreBase store, bool memoryPressure) =>
        (store as SqliteIndexStore)?.TrimVectorIndexes(memoryPressure ? VectorIndexTrimReason.MemoryPressure : VectorIndexTrimReason.Idle);
}
