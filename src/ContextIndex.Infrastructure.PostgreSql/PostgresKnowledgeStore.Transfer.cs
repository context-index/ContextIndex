// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Data;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using Dapper;
using Npgsql;
using NpgsqlTypes;
using Pgvector;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>Bulk export/import of one project's knowledge (storage migrations, Method B). Imports use binary COPY.</summary>
public sealed partial class PostgresKnowledgeStore
{
    public async IAsyncEnumerable<KnowledgeBatch> ExportProjectAsync(string projectId, int documentsPerBatch,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        // A consistent snapshot of the project for the whole export.
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var after = 0L;
        var batchSize = Math.Clamp(documentsPerBatch, 1, 5000);
        while (true)
        {
            var documents = await QueryRowsAsync(connection, tx,
                $"SELECT {KnowledgeTransferRows.DocumentColumns} FROM kn_documents WHERE project_id = @p AND id > @after ORDER BY id LIMIT @n",
                KnowledgeTransferRows.ReadDocument, cancellationToken, ("p", projectId), ("after", after), ("n", batchSize));
            if (documents.Count == 0) break;
            after = documents[^1].Id;
            var first = documents[0].Id;
            (string, object)[] range = [("p", projectId), ("from", first), ("to", after)];
            yield return new KnowledgeBatch
            {
                Documents = documents,
                Chunks = await QueryRowsAsync(connection, tx,
                    $"SELECT {KnowledgeTransferRows.ChunkColumns} FROM kn_chunks WHERE project_id = @p AND document_id BETWEEN @from AND @to ORDER BY id",
                    KnowledgeTransferRows.ReadChunk, cancellationToken, range),
                Sections = await QueryRowsAsync(connection, tx,
                    $"SELECT {KnowledgeTransferRows.SectionColumns} FROM kn_sections WHERE project_id = @p AND document_id BETWEEN @from AND @to ORDER BY id",
                    KnowledgeTransferRows.ReadSection, cancellationToken, range),
                Entities = await QueryRowsAsync(connection, tx,
                    $"SELECT {KnowledgeTransferRows.EntityColumns} FROM kn_entities WHERE project_id = @p AND document_id BETWEEN @from AND @to ORDER BY id",
                    KnowledgeTransferRows.ReadEntity, cancellationToken, range),
                Relations = await QueryRowsAsync(connection, tx,
                    $"SELECT {KnowledgeTransferRows.RelationColumns} FROM kn_relations WHERE project_id = @p AND document_id BETWEEN @from AND @to ORDER BY id",
                    KnowledgeTransferRows.ReadRelation, cancellationToken, range),
            };
        }

        var afterVector = 0L;
        while (true)
        {
            var rows = new List<(long Id, EmbeddingRow Row)>();
            await using (var command = new NpgsqlCommand("""
                SELECT e.id, e.model_key, e.text_hash, e.dimensions, e.embedding, e.created_at, e.token_count FROM kn_embeddings e
                WHERE e.id > @after AND e.text_hash IN (SELECT text_hash FROM kn_chunks WHERE project_id = @p)
                ORDER BY e.id LIMIT 1000
                """, connection, tx))
            {
                Add(command, "after", afterVector);
                Add(command, "p", projectId);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    var vector = reader.GetFieldValue<Vector>(4).ToArray();
                    rows.Add((reader.GetInt64(0), new EmbeddingRow(reader.GetString(1), reader.GetString(2), reader.GetInt32(3), vector, reader.GetInt64(5)) { TokenCount = reader.IsDBNull(6) ? null : reader.GetInt32(6) }));
                }
            }
            if (rows.Count == 0) break;
            afterVector = rows[^1].Id;
            yield return new KnowledgeBatch { Embeddings = rows.Select(r => r.Row).ToList() };
        }

        var sourceIds = (await connection.QueryAsync<string>(new CommandDefinition(
                "SELECT DISTINCT source_id FROM kn_documents WHERE project_id = @projectId", new { projectId }, tx, cancellationToken: cancellationToken)))
            .Select(id => Guid.TryParse(id, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
        var meta = (await connection.QueryAsync<(string Key, string Value)>(new CommandDefinition("SELECT key, value FROM kn_meta", transaction: tx,
                cancellationToken: cancellationToken)))
            .Where(m => KnowledgeTransferRows.IsProjectMetaKey(m.Key, projectId, sourceIds))
            .Select(m => new KeyValuePair<string, string>(m.Key, m.Value)).ToList();
        await tx.CommitAsync(cancellationToken);
        if (meta.Count > 0) yield return new KnowledgeBatch { Meta = meta };
    }

    public async Task ImportAsync(KnowledgeBatch batch, CancellationToken cancellationToken)
    {
        if (batch.RowCount == 0) return;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);
        if (batch.Documents.Count > 0)
        {
            await using var copy = await connection.BeginBinaryImportAsync(
                $"COPY kn_documents ({KnowledgeTransferRows.DocumentColumns}) FROM STDIN (FORMAT BINARY)", cancellationToken);
            foreach (var d in batch.Documents)
            {
                await copy.StartRowAsync(cancellationToken);
                await copy.WriteAsync(d.Id, NpgsqlDbType.Bigint, cancellationToken);
                await copy.WriteAsync(d.ProjectId, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.SourceId, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.SourceName, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.Path, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.DocumentKey, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(Clean(d.Title), NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.Kind, NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, d.Numbering, NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, d.Language, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(Clean(d.Content), NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.ContentHash, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.SizeBytes, NpgsqlDbType.Bigint, cancellationToken);
                await copy.WriteAsync(d.LineCount, NpgsqlDbType.Integer, cancellationToken);
                await WriteNullableAsync(copy, d.ModifiedAt, NpgsqlDbType.Bigint, cancellationToken);
                await WriteNullableAsync(copy, d.ChangeToken, NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, d.GitBranch, NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, d.GitCommit, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.Uncommitted, NpgsqlDbType.Boolean, cancellationToken);
                await copy.WriteAsync(d.Scope, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.AnalyzerFingerprint, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.AnalysisStatus, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(d.IndexedAt, NpgsqlDbType.Bigint, cancellationToken);
                await WriteNullableAsync(copy, d.TokenCount, NpgsqlDbType.Bigint, cancellationToken);
            }
            await copy.CompleteAsync(cancellationToken);
        }
        if (batch.Chunks.Count > 0)
        {
            // The importer keeps the connection in the COPY state until it is disposed (not merely completed): it is disposed before the
            // keyword columns are filled on the same connection.
            await using (var copy = await connection.BeginBinaryImportAsync(
                             $"COPY kn_chunks ({KnowledgeTransferRows.ChunkColumns}) FROM STDIN (FORMAT BINARY)", cancellationToken))
            {
                foreach (var c in batch.Chunks)
                {
                    await copy.StartRowAsync(cancellationToken);
                    await copy.WriteAsync(c.Id, NpgsqlDbType.Bigint, cancellationToken);
                    await copy.WriteAsync(c.DocumentId, NpgsqlDbType.Bigint, cancellationToken);
                    await copy.WriteAsync(c.ProjectId, NpgsqlDbType.Text, cancellationToken);
                    await copy.WriteAsync(c.Ordinal, NpgsqlDbType.Integer, cancellationToken);
                    await copy.WriteAsync(c.StartLine, NpgsqlDbType.Integer, cancellationToken);
                    await copy.WriteAsync(c.EndLine, NpgsqlDbType.Integer, cancellationToken);
                    await WriteNullableAsync(copy, CleanOrNull(c.HeadingPath), NpgsqlDbType.Text, cancellationToken);
                    await copy.WriteAsync(Clean(c.Text), NpgsqlDbType.Text, cancellationToken);
                    await copy.WriteAsync(Clean(c.SearchText), NpgsqlDbType.Text, cancellationToken);
                    await copy.WriteAsync(c.TextHash, NpgsqlDbType.Text, cancellationToken);
                    await copy.WriteAsync(c.TokenEstimate, NpgsqlDbType.Integer, cancellationToken);
                }
                await copy.CompleteAsync(cancellationToken);
            }
            await FillSearchVectorsAsync(connection, tx, batch.Chunks.Select(c => (c.Id, Clean(c.SearchText))).ToList(), cancellationToken);
        }
        if (batch.Sections.Count > 0)
        {
            await using var copy = await connection.BeginBinaryImportAsync(
                $"COPY kn_sections ({KnowledgeTransferRows.SectionColumns}) FROM STDIN (FORMAT BINARY)", cancellationToken);
            foreach (var s in batch.Sections)
            {
                await copy.StartRowAsync(cancellationToken);
                await copy.WriteAsync(s.Id, NpgsqlDbType.Bigint, cancellationToken);
                await copy.WriteAsync(s.DocumentId, NpgsqlDbType.Bigint, cancellationToken);
                await copy.WriteAsync(s.ProjectId, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(s.SourceId, NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, s.Numbering, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(Clean(s.Title), NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(s.Level, NpgsqlDbType.Integer, cancellationToken);
                await copy.WriteAsync(s.StartLine, NpgsqlDbType.Integer, cancellationToken);
                await copy.WriteAsync(s.EndLine, NpgsqlDbType.Integer, cancellationToken);
            }
            await copy.CompleteAsync(cancellationToken);
        }
        if (batch.Entities.Count > 0)
        {
            await using var copy = await connection.BeginBinaryImportAsync(
                $"COPY kn_entities ({KnowledgeTransferRows.EntityColumns}, name_lower) FROM STDIN (FORMAT BINARY)", cancellationToken);
            foreach (var e in batch.Entities)
            {
                await copy.StartRowAsync(cancellationToken);
                await copy.WriteAsync(e.Id, NpgsqlDbType.Bigint, cancellationToken);
                await copy.WriteAsync(e.DocumentId, NpgsqlDbType.Bigint, cancellationToken);
                await copy.WriteAsync(e.ProjectId, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(e.Key, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(e.Kind, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(Clean(e.Name), NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, CleanOrNull(e.QualifiedName), NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, e.ContainerKey, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(e.StartLine, NpgsqlDbType.Integer, cancellationToken);
                await copy.WriteAsync(e.EndLine, NpgsqlDbType.Integer, cancellationToken);
                await copy.WriteAsync(e.Certainty, NpgsqlDbType.Integer, cancellationToken);
                await WriteNullableAsync(copy, CleanOrNull(e.Signature), NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, CleanOrNull(e.Description), NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, CleanOrNull(e.Properties), NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(e.Origin, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(Clean(e.Name).ToLowerInvariant(), NpgsqlDbType.Text, cancellationToken);
            }
            await copy.CompleteAsync(cancellationToken);
        }
        if (batch.Relations.Count > 0)
        {
            await using var copy = await connection.BeginBinaryImportAsync(
                $"COPY kn_relations ({KnowledgeTransferRows.RelationColumns}) FROM STDIN (FORMAT BINARY)", cancellationToken);
            foreach (var r in batch.Relations)
            {
                await copy.StartRowAsync(cancellationToken);
                await copy.WriteAsync(r.Id, NpgsqlDbType.Bigint, cancellationToken);
                await copy.WriteAsync(r.DocumentId, NpgsqlDbType.Bigint, cancellationToken);
                await copy.WriteAsync(r.ProjectId, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(r.FromKey, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(r.ToKey, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(r.Kind, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(r.Certainty, NpgsqlDbType.Integer, cancellationToken);
                await copy.WriteAsync(r.Line, NpgsqlDbType.Integer, cancellationToken);
                await WriteNullableAsync(copy, CleanOrNull(r.Description), NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, CleanOrNull(r.Properties), NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(r.Origin, NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, r.ResolvedKey, NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, r.ResolvedProjectId, NpgsqlDbType.Text, cancellationToken);
                await copy.WriteAsync(r.Resolution, NpgsqlDbType.Text, cancellationToken);
                await WriteNullableAsync(copy, r.TargetProjectId, NpgsqlDbType.Text, cancellationToken);
            }
            await copy.CompleteAsync(cancellationToken);
        }
        foreach (var vectors in batch.Embeddings.Chunk(500))
        {
            await using var command = new NpgsqlCommand("""
                INSERT INTO kn_embeddings (model_key, text_hash, dimensions, embedding, created_at, token_count)
                SELECT u.model_key, u.text_hash, u.dimensions, u.embedding, u.created_at, u.token_count
                FROM unnest(@models, @hashes, @dims, @vectors, @created, @tokens) AS u(model_key, text_hash, dimensions, embedding, created_at, token_count)
                ON CONFLICT (model_key, text_hash) DO NOTHING
                """, connection, tx);
            Add(command, "models", vectors.Select(v => v.ModelKey).ToArray());
            Add(command, "hashes", vectors.Select(v => v.TextHash).ToArray());
            Add(command, "dims", vectors.Select(v => v.Dimensions).ToArray());
            command.Parameters.Add(new NpgsqlParameter("vectors", vectors.Select(v => new Vector(v.Vector)).ToArray()));
            Add(command, "created", vectors.Select(v => v.CreatedAt).ToArray());
            command.Parameters.Add(new NpgsqlParameter("tokens", NpgsqlDbType.Array | NpgsqlDbType.Integer) { Value = vectors.Select(v => v.TokenCount).ToArray() });
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        foreach (var (key, value) in batch.Meta)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO kn_meta(key, value) VALUES (@key, @value) ON CONFLICT (key) DO UPDATE SET value = excluded.value",
                new { key, value }, tx, cancellationToken: cancellationToken));
        }
        await BumpGenerationAsync(connection, tx, cancellationToken);
        await tx.CommitAsync(cancellationToken);
        foreach (var model in batch.Embeddings.Select(e => (e.ModelKey, e.Dimensions)).Distinct()) modelStats.TryRemove(model, out _);
    }

    /// <summary>Moves the identity sequences past the imported ids and creates the vector indexes of the imported models.</summary>
    public async Task CompleteImportAsync(CancellationToken cancellationToken)
    {
        await using (var connection = await schemaSource.OpenConnectionAsync(cancellationToken))
        {
            foreach (var table in new[] { "kn_documents", "kn_chunks", "kn_sections", "kn_entities", "kn_relations", "kn_embeddings" })
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    $"SELECT setval(pg_get_serial_sequence('{table}', 'id'), COALESCE((SELECT MAX(id) FROM {table}), 0) + 1, false)",
                    cancellationToken: cancellationToken));
            }
            await connection.ExecuteAsync(new CommandDefinition("ANALYZE kn_documents, kn_chunks, kn_entities, kn_relations, kn_embeddings",
                cancellationToken: cancellationToken));
        }
        await using var runtime = await dataSource.OpenConnectionAsync(cancellationToken);
        var models = await runtime.QueryAsync<(string ModelKey, int Dimensions)>(new CommandDefinition(
            "SELECT DISTINCT model_key, dimensions FROM kn_embeddings", cancellationToken: cancellationToken));
        foreach (var (model, dimensions) in models) await EnsureVectorIndexAsync(model, dimensions, cancellationToken);
        modelStats.Clear();
    }

    public async Task<KnowledgeCounts> CountProjectAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var args = new { projectId };
        Task<long> Count(string sql) => connection.ExecuteScalarAsync<long>(new CommandDefinition(sql, args, tx, cancellationToken: cancellationToken));
        var documents = await Count("SELECT COUNT(*) FROM kn_documents WHERE project_id = @projectId");
        var chunks = await Count("SELECT COUNT(*) FROM kn_chunks WHERE project_id = @projectId");
        var sections = await Count("SELECT COUNT(*) FROM kn_sections WHERE project_id = @projectId");
        var entities = await Count("SELECT COUNT(*) FROM kn_entities WHERE project_id = @projectId");
        var relations = await Count("SELECT COUNT(*) FROM kn_relations WHERE project_id = @projectId");
        var resolved = await Count("SELECT COUNT(*) FROM kn_relations WHERE project_id = @projectId AND resolution IN ('exact', 'name')");
        var bytes = await Count("SELECT COALESCE(SUM(size_bytes), 0)::bigint FROM kn_documents WHERE project_id = @projectId");
        var embeddings = (await connection.QueryAsync<(string Model, long Count)>(new CommandDefinition("""
                SELECT e.model_key, COUNT(*) FROM kn_embeddings e
                WHERE e.text_hash IN (SELECT text_hash FROM kn_chunks WHERE project_id = @projectId) GROUP BY e.model_key
                """, args, tx, cancellationToken: cancellationToken)))
            .ToDictionary(r => r.Model, r => r.Count, StringComparer.Ordinal);
        var fingerprint = KnowledgeTransferRows.Fingerprint(await connection.QueryAsync<(string, string, string)>(new CommandDefinition(
            "SELECT source_name, path, content_hash FROM kn_documents WHERE project_id = @projectId", args, tx, cancellationToken: cancellationToken)));
        await tx.CommitAsync(cancellationToken);
        return new KnowledgeCounts
        {
            Documents = documents, Chunks = chunks, Sections = sections, Entities = entities, Relations = relations, ResolvedRelations = resolved,
            EmbeddingsByModel = embeddings, ContentBytes = bytes, DocumentFingerprint = fingerprint,
        };
    }

    public async Task<long> EstimateProjectBytesAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var args = new { projectId };
        var content = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COALESCE(SUM(octet_length(content)), 0)::bigint FROM kn_documents WHERE project_id = @projectId", args, cancellationToken: cancellationToken));
        var chunkText = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COALESCE(SUM(octet_length(text) + octet_length(search_text)), 0)::bigint FROM kn_chunks WHERE project_id = @projectId", args,
            cancellationToken: cancellationToken));
        var vectorBytes = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            SELECT COALESCE(SUM(4 * e.dimensions + 8), 0)::bigint FROM kn_embeddings e
            WHERE e.text_hash IN (SELECT text_hash FROM kn_chunks WHERE project_id = @projectId)
            """, args, cancellationToken: cancellationToken));
        var facts = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT (SELECT COUNT(*) FROM kn_entities WHERE project_id = @projectId) + (SELECT COUNT(*) FROM kn_relations WHERE project_id = @projectId)",
            args, cancellationToken: cancellationToken));
        return content + chunkText * 2 + vectorBytes + facts * 200;
    }

    private static Task WriteNullableAsync<T>(NpgsqlBinaryImporter copy, T? value, NpgsqlDbType type, CancellationToken cancellationToken) =>
        value is null ? copy.WriteNullAsync(cancellationToken) : copy.WriteAsync(value, type, cancellationToken);

    private static Task WriteNullableAsync(NpgsqlBinaryImporter copy, long? value, NpgsqlDbType type, CancellationToken cancellationToken) =>
        value is { } v ? copy.WriteAsync(v, type, cancellationToken) : copy.WriteNullAsync(cancellationToken);

    private static async Task<List<T>> QueryRowsAsync<T>(NpgsqlConnection connection, NpgsqlTransaction tx, string sql,
        Func<System.Data.Common.DbDataReader, T> map, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, tx);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken)) rows.Add(map(reader));
        return rows;
    }

    public async Task<KnowledgeKeyDigest?> GetKeyDigestAsync(int maxKeys, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var generationText = await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT value FROM kn_meta WHERE key = 'generation'",
            transaction: tx, cancellationToken: cancellationToken));
        var generation = long.TryParse(generationText, System.Globalization.CultureInfo.InvariantCulture, out var g) ? g : 0;
        var size = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT (SELECT COUNT(*) FROM kn_entities) + 3 * (SELECT COUNT(*) FROM kn_relations)", transaction: tx, cancellationToken: cancellationToken));
        if (size > maxKeys) return null;
        var keys = (await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT key FROM kn_entities UNION SELECT from_key FROM kn_relations UNION SELECT to_key FROM kn_relations
            UNION SELECT resolved_key FROM kn_relations WHERE resolved_key IS NOT NULL
            """, transaction: tx, cancellationToken: cancellationToken))).ToHashSet(StringComparer.Ordinal);
        var names = (await connection.QueryAsync<string>(new CommandDefinition("SELECT DISTINCT name_lower FROM kn_entities", transaction: tx,
            cancellationToken: cancellationToken))).ToHashSet(StringComparer.Ordinal);
        await tx.CommitAsync(cancellationToken);
        return new KnowledgeKeyDigest(generation, keys, names);
    }

    /// <summary>
    /// Keyword index columns of imported chunks (binary COPY cannot write a tsvector built on the client, see
    /// <see cref="PostgresFullText"/>): set in the import transaction, so the moved project is searchable at once.
    /// </summary>
    private static async Task FillSearchVectorsAsync(NpgsqlConnection connection, NpgsqlTransaction tx, IReadOnlyList<(long Id, string SearchText)> chunks,
        CancellationToken cancellationToken)
    {
        var vectors = chunks.Select(c => PostgresFullText.BuildVector(c.SearchText)).ToList();
        await using var update = new NpgsqlCommand("""
            UPDATE kn_chunks c SET search_vector = u.vector::tsvector, search_tokens = u.tokens
            FROM unnest(@ids, @vectors, @tokens) AS u(id, vector, tokens)
            WHERE c.id = u.id
            """, connection, tx);
        Add(update, "ids", chunks.Select(c => c.Id).ToArray());
        Add(update, "vectors", vectors.Select(v => v.Vector).ToArray());
        Add(update, "tokens", vectors.Select(v => v.Tokens).ToArray());
        await update.ExecuteNonQueryAsync(cancellationToken);
    }
}
