// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Storage;
using ContextIndex.Engine.Storage;
using ContextIndex.Engine.Store.PostgreSql;
using ContextIndex.Infrastructure.Storage.EngineIndex;
using Dapper;
using Npgsql;
using Pgvector;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>The search indexes of ContextIndex Engine: what they are built from, and their schemas in the project database.</summary>
public sealed partial class PostgresKnowledgeStore : IKnowledgeIndexSource, IEngineIndexHost
{
    private const string EngineSchemaPrefix = "engine_";

    public async Task<KnowledgeIndexHead> GetIndexHeadAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT COALESCE((SELECT value FROM kn_meta WHERE key = 'generation'), '0')::bigint, COALESCE((SELECT MAX(id) FROM kn_embeddings), 0),
                   (SELECT value FROM kn_meta WHERE key = @repair), (SELECT value FROM kn_meta WHERE key = @state)
            """, connection);
        Add(command, "repair", KnowledgeIndexMeta.VectorRepair);
        Add(command, "state", KnowledgeIndexMeta.State);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        await reader.ReadAsync(cancellationToken);
        return new KnowledgeIndexHead(reader.GetInt64(0), reader.GetInt64(1), reader.IsDBNull(2) ? null : reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3));
    }

    public async Task<IReadOnlyList<IndexSourceDocument>> ListIndexDocumentsAsync(string projectId, long afterId, int limit, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT d.id, d.source_id, d.kind, COALESCE(MIN(c.id), 0), COALESCE(MAX(c.id), 0), COUNT(c.id)
            FROM kn_documents d LEFT JOIN kn_chunks c ON c.document_id = d.id
            WHERE d.project_id = @p AND d.id > @after GROUP BY d.id ORDER BY d.id LIMIT @limit
            """, connection);
        Add(command, "p", projectId);
        Add(command, "after", afterId);
        Add(command, "limit", limit);
        var rows = new List<IndexSourceDocument>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            rows.Add(new IndexSourceDocument(reader.GetInt64(0), Guid.Parse(reader.GetString(1)), reader.GetString(2), reader.GetInt64(3), reader.GetInt64(4), reader.GetInt64(5)));
        return rows;
    }

    public async Task<IReadOnlyList<IndexSourceChunk>> ReadIndexChunksAsync(IReadOnlyCollection<long> documentIds, long afterChunkId, int limit, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0) return [];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("""
            SELECT id, document_id, start_line, end_line, heading_path, text, search_text, text_hash FROM kn_chunks
            WHERE document_id = ANY(@documents) AND id > @after ORDER BY id LIMIT @limit
            """, connection);
        Add(command, "documents", documentIds.ToArray());
        Add(command, "after", afterChunkId);
        Add(command, "limit", limit);
        var rows = new List<IndexSourceChunk>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            rows.Add(new IndexSourceChunk(reader.GetInt64(0), reader.GetInt64(1), reader.GetInt32(2), reader.GetInt32(3), reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetString(5), reader.GetString(6), reader.GetString(7)));
        return rows;
    }

    public async Task<IReadOnlyList<string>> ListVectorModelsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return (await connection.QueryAsync<string>(new CommandDefinition("SELECT DISTINCT model_key FROM kn_embeddings ORDER BY model_key",
            cancellationToken: cancellationToken))).ToList();
    }

    public async Task<IReadOnlyDictionary<string, float[]>> ReadIndexVectorsAsync(string modelKey, IReadOnlyCollection<string> textHashes, CancellationToken cancellationToken)
    {
        var vectors = new Dictionary<string, float[]>(StringComparer.Ordinal);
        if (textHashes.Count == 0) return vectors;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand("SELECT text_hash, embedding FROM kn_embeddings WHERE model_key = @m AND text_hash = ANY(@hashes)", connection);
        Add(command, "m", modelKey);
        Add(command, "hashes", textHashes.ToArray());
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken)) vectors[reader.GetString(0)] = reader.GetFieldValue<Vector>(1).ToArray();
        return vectors;
    }

    public async Task<long> CountChunkVectorsAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COUNT(*) FROM kn_chunks c JOIN kn_embeddings e ON e.text_hash = c.text_hash WHERE c.project_id = @projectId", new { projectId },
            cancellationToken: cancellationToken));
    }

    // ------------------------------------------------------------------ the engine's schemas

    private static string EngineSchema(string build) => EngineSchemaPrefix + EngineIndexBuild.Require(build);

    public IndexStoreBase CreateEngineStore(string build) => new PostgreSqlIndexStore(dataSource, EngineSchema(build))
    {
        // The same limit as the product's own tables: exact search below it, an HNSW index above.
        ApproximateVectorSearchThreshold = ApproximateSearchThreshold,
    };

    /// <summary>
    /// The owner creates the schema when the runtime role is restricted: that role may not create schemas, but it creates the engine's tables in
    /// this one.
    /// </summary>
    public async Task PrepareEngineBuildAsync(string build, CancellationToken cancellationToken)
    {
        await using var connection = await schemaSource.OpenConnectionAsync(cancellationToken);
        await ExecuteAsync(connection, $"CREATE SCHEMA IF NOT EXISTS \"{EngineSchema(build)}\"", cancellationToken);
        if (ReferenceEquals(schemaSource, dataSource)) return;
        // Checked against the role names a connector accepts and rebuilt from their characters before it is quoted.
        var role = PostgreSqlEnteredConnectionString.RoleName(new NpgsqlConnectionStringBuilder(dataSource.ConnectionString).Username)
                   ?? throw new InvalidOperationException("The runtime role of the project database has an unsupported name.");
        await ExecuteAsync(connection, $"GRANT USAGE, CREATE ON SCHEMA \"{EngineSchema(build)}\" TO \"{role.Replace("\"", "\"\"", StringComparison.Ordinal)}\"", cancellationToken);
    }

    public async Task<IReadOnlyList<string>> ListEngineBuildsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var names = await connection.QueryAsync<string>(new CommandDefinition("SELECT nspname::text FROM pg_catalog.pg_namespace WHERE starts_with(nspname::text, @prefix)",
            new { prefix = EngineSchemaPrefix }, cancellationToken: cancellationToken));
        return names.Select(n => EngineIndexBuild.Parse(n[EngineSchemaPrefix.Length..])).OfType<string>().ToList();
    }

    public async Task<bool> DropEngineBuildAsync(string build, CancellationToken cancellationToken)
    {
        await using var connection = await schemaSource.OpenConnectionAsync(cancellationToken);
        await ExecuteAsync(connection, $"DROP SCHEMA IF EXISTS \"{EngineSchema(build)}\" CASCADE", cancellationToken);
        return true;
    }

    /// <summary>Nothing to release: the server ranks.</summary>
    public void TrimEngineStore(IndexStoreBase store, bool memoryPressure)
    {
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
