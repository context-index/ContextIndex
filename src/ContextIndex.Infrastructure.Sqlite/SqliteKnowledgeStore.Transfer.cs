// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using Dapper;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>Bulk export/import of one project's knowledge (storage migrations, Method B).</summary>
public sealed partial class SqliteKnowledgeStore
{
    public async IAsyncEnumerable<KnowledgeBatch> ExportProjectAsync(string projectId, int documentsPerBatch,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        // One read transaction: a consistent WAL snapshot even if the project is written meanwhile.
        await using var tx = connection.BeginTransaction(deferred: true);
        var after = 0L;
        var batchSize = Math.Clamp(documentsPerBatch, 1, 5000);
        while (true)
        {
            var documents = await QueryRowsAsync(connection, tx,
                $"SELECT {KnowledgeTransferRows.DocumentColumns} FROM kn_documents WHERE project_id = $p AND id > $after ORDER BY id LIMIT $n",
                KnowledgeTransferRows.ReadDocument, cancellationToken, ("$p", projectId), ("$after", after), ("$n", batchSize));
            if (documents.Count == 0) break;
            after = documents[^1].Id;
            var first = documents[0].Id;
            (string, object)[] range = [("$p", projectId), ("$from", first), ("$to", after)];
            yield return new KnowledgeBatch
            {
                Documents = documents,
                Chunks = await QueryRowsAsync(connection, tx,
                    $"SELECT {KnowledgeTransferRows.ChunkColumns} FROM kn_chunks WHERE project_id = $p AND document_id BETWEEN $from AND $to ORDER BY id",
                    KnowledgeTransferRows.ReadChunk, cancellationToken, range),
                Sections = await QueryRowsAsync(connection, tx,
                    $"SELECT {KnowledgeTransferRows.SectionColumns} FROM kn_sections WHERE project_id = $p AND document_id BETWEEN $from AND $to ORDER BY id",
                    KnowledgeTransferRows.ReadSection, cancellationToken, range),
                Entities = await QueryRowsAsync(connection, tx,
                    $"SELECT {KnowledgeTransferRows.EntityColumns} FROM kn_entities WHERE project_id = $p AND document_id BETWEEN $from AND $to ORDER BY id",
                    KnowledgeTransferRows.ReadEntity, cancellationToken, range),
                Relations = await QueryRowsAsync(connection, tx,
                    $"SELECT {KnowledgeTransferRows.RelationColumns} FROM kn_relations WHERE project_id = $p AND document_id BETWEEN $from AND $to ORDER BY id",
                    KnowledgeTransferRows.ReadRelation, cancellationToken, range),
            };
        }

        var afterVector = 0L;
        while (true)
        {
            var rows = new List<(long Id, EmbeddingRow Row)>();
            await using (var command = connection.CreateCommand())
            {
                command.Transaction = tx;
                command.CommandText = """
                    SELECT e.id, e.model_key, e.text_hash, e.dimensions, e.vector, e.created_at, e.token_count FROM kn_embeddings e
                    WHERE e.id > $after AND e.text_hash IN (SELECT text_hash FROM kn_chunks WHERE project_id = $p)
                    ORDER BY e.id LIMIT 1000
                    """;
                command.Parameters.AddWithValue("$after", afterVector);
                command.Parameters.AddWithValue("$p", projectId);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                {
                    var bytes = (byte[])reader.GetValue(4);
                    var vector = MemoryMarshal.Cast<byte, float>(bytes).ToArray();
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
        if (meta.Count > 0) yield return new KnowledgeBatch { Meta = meta };
    }

    public async Task ImportAsync(KnowledgeBatch batch, CancellationToken cancellationToken)
    {
        if (batch.RowCount == 0) return;
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await using (var insert = Prepare(connection, tx, $"INSERT INTO kn_documents ({KnowledgeTransferRows.DocumentColumns}) VALUES " +
                "($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16,$17,$18,$19,$20,$21,$22,$23,$24)", Parameters(24)))
            {
                foreach (var d in batch.Documents)
                    await Execute(insert, cancellationToken, d.Id, d.ProjectId, d.SourceId, d.SourceName, d.Path, d.DocumentKey, d.Title, d.Kind, d.Numbering,
                        d.Language, d.Content, d.ContentHash, d.SizeBytes, d.LineCount, d.ModifiedAt, d.ChangeToken, d.GitBranch, d.GitCommit,
                        d.Uncommitted ? 1 : 0, d.Scope, d.AnalyzerFingerprint, d.AnalysisStatus, d.IndexedAt, d.TokenCount);
            }
            await using (var insert = Prepare(connection, tx, $"INSERT INTO kn_chunks ({KnowledgeTransferRows.ChunkColumns}) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11)",
                Parameters(11)))
            {
                foreach (var c in batch.Chunks)
                    await Execute(insert, cancellationToken, c.Id, c.DocumentId, c.ProjectId, c.Ordinal, c.StartLine, c.EndLine, c.HeadingPath, c.Text,
                        c.SearchText, c.TextHash, c.TokenEstimate);
            }
            await using (var insert = Prepare(connection, tx, $"INSERT INTO kn_sections ({KnowledgeTransferRows.SectionColumns}) VALUES ($1,$2,$3,$4,$5,$6,$7,$8,$9)",
                Parameters(9)))
            {
                foreach (var s in batch.Sections)
                    await Execute(insert, cancellationToken, s.Id, s.DocumentId, s.ProjectId, s.SourceId, s.Numbering, s.Title, s.Level, s.StartLine, s.EndLine);
            }
            await using (var insert = Prepare(connection, tx, $"INSERT INTO kn_entities ({KnowledgeTransferRows.EntityColumns}, name_lower) VALUES " +
                "($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15,$16)", Parameters(16)))
            {
                foreach (var e in batch.Entities)
                    await Execute(insert, cancellationToken, e.Id, e.DocumentId, e.ProjectId, e.Key, e.Kind, e.Name, e.QualifiedName, e.ContainerKey, e.StartLine,
                        e.EndLine, e.Certainty, e.Signature, e.Description, e.Properties, e.Origin, e.Name.ToLowerInvariant());
            }
            await using (var insert = Prepare(connection, tx, $"INSERT INTO kn_relations ({KnowledgeTransferRows.RelationColumns}) VALUES " +
                "($1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13,$14,$15)", Parameters(15)))
            {
                foreach (var r in batch.Relations)
                    await Execute(insert, cancellationToken, r.Id, r.DocumentId, r.ProjectId, r.FromKey, r.ToKey, r.Kind, r.Certainty, r.Line, r.Description,
                        r.Properties, r.Origin, r.ResolvedKey, r.ResolvedProjectId, r.Resolution, r.TargetProjectId);
            }
            await using (var insert = Prepare(connection, tx, """
                INSERT INTO kn_embeddings (model_key, text_hash, dimensions, vector, created_at, token_count) VALUES ($1,$2,$3,$4,$5,$6)
                ON CONFLICT(model_key, text_hash) DO NOTHING
                """, Parameters(6)))
            {
                foreach (var v in batch.Embeddings)
                    await Execute(insert, cancellationToken, v.ModelKey, v.TextHash, v.Dimensions, MemoryMarshal.AsBytes(v.Vector.AsSpan()).ToArray(), v.CreatedAt, v.TokenCount);
            }
            foreach (var (key, value) in batch.Meta)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO kn_meta(key, value) VALUES (@key, @value) ON CONFLICT(key) DO UPDATE SET value = excluded.value",
                    new { key, value }, tx, cancellationToken: cancellationToken));
            }
            await BumpGenerationAsync(connection, tx, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
        if (batch.Embeddings.Count > 0) vectors.Invalidate();
    }

    /// <summary>AUTOINCREMENT sequences follow explicitly inserted ids automatically; only the caches need a reset.</summary>
    public Task CompleteImportAsync(CancellationToken cancellationToken)
    {
        vectors.Invalidate();
        allowedHashes.Clear();
        return Task.CompletedTask;
    }

    public async Task<KnowledgeCounts> CountProjectAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var tx = connection.BeginTransaction(deferred: true);
        var args = new { projectId };
        Task<long> Count(string sql) => connection.ExecuteScalarAsync<long>(new CommandDefinition(sql, args, tx, cancellationToken: cancellationToken));
        var documents = await Count("SELECT COUNT(*) FROM kn_documents WHERE project_id = @projectId");
        var chunks = await Count("SELECT COUNT(*) FROM kn_chunks WHERE project_id = @projectId");
        var sections = await Count("SELECT COUNT(*) FROM kn_sections WHERE project_id = @projectId");
        var entities = await Count("SELECT COUNT(*) FROM kn_entities WHERE project_id = @projectId");
        var relations = await Count("SELECT COUNT(*) FROM kn_relations WHERE project_id = @projectId");
        var resolved = await Count("SELECT COUNT(*) FROM kn_relations WHERE project_id = @projectId AND resolution IN ('exact', 'name')");
        var bytes = await Count("SELECT COALESCE(SUM(size_bytes), 0) FROM kn_documents WHERE project_id = @projectId");
        var embeddings = (await connection.QueryAsync<(string Model, long Count)>(new CommandDefinition("""
                SELECT e.model_key, COUNT(*) FROM kn_embeddings e
                WHERE e.text_hash IN (SELECT text_hash FROM kn_chunks WHERE project_id = @projectId) GROUP BY e.model_key
                """, args, tx, cancellationToken: cancellationToken)))
            .ToDictionary(r => r.Model, r => r.Count, StringComparer.Ordinal);
        var fingerprint = KnowledgeTransferRows.Fingerprint(await connection.QueryAsync<(string, string, string)>(new CommandDefinition(
            "SELECT source_name, path, content_hash FROM kn_documents WHERE project_id = @projectId", args, tx, cancellationToken: cancellationToken)));
        return new KnowledgeCounts
        {
            Documents = documents, Chunks = chunks, Sections = sections, Entities = entities, Relations = relations, ResolvedRelations = resolved,
            EmbeddingsByModel = embeddings, ContentBytes = bytes, DocumentFingerprint = fingerprint,
        };
    }

    public async Task<long> EstimateProjectBytesAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var args = new { projectId };
        // Content is stored once in documents and roughly twice in chunks (text and search text) plus the FTS index.
        var content = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COALESCE(SUM(LENGTH(CAST(content AS BLOB))), 0) FROM kn_documents WHERE project_id = @projectId", args, cancellationToken: cancellationToken));
        var chunkText = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT COALESCE(SUM(LENGTH(CAST(text AS BLOB)) + LENGTH(CAST(search_text AS BLOB))), 0) FROM kn_chunks WHERE project_id = @projectId", args,
            cancellationToken: cancellationToken));
        var vectorBytes = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            SELECT COALESCE(SUM(LENGTH(e.vector)), 0) FROM kn_embeddings e
            WHERE e.text_hash IN (SELECT text_hash FROM kn_chunks WHERE project_id = @projectId)
            """, args, cancellationToken: cancellationToken));
        var facts = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT (SELECT COUNT(*) FROM kn_entities WHERE project_id = @projectId) + (SELECT COUNT(*) FROM kn_relations WHERE project_id = @projectId)",
            args, cancellationToken: cancellationToken));
        return content + chunkText * 2 + vectorBytes + facts * 200;
    }

    private static string[] Parameters(int count) =>
        Enumerable.Range(1, count).Select(i => "$" + i.ToString(CultureInfo.InvariantCulture)).ToArray();

    private static async Task<List<T>> QueryRowsAsync<T>(SqliteConnection connection, SqliteTransaction tx, string sql,
        Func<System.Data.Common.DbDataReader, T> map, CancellationToken cancellationToken, params (string Name, object Value)[] parameters)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<T>();
        while (await reader.ReadAsync(cancellationToken)) rows.Add(map(reader));
        return rows;
    }

    public async Task<KnowledgeKeyDigest?> GetKeyDigestAsync(int maxKeys, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var tx = connection.BeginTransaction(deferred: true);
        var generation = await ReadGenerationAsync(connection, tx, cancellationToken);
        var size = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
            "SELECT (SELECT COUNT(*) FROM kn_entities) + 3 * (SELECT COUNT(*) FROM kn_relations)", transaction: tx, cancellationToken: cancellationToken));
        if (size > maxKeys) return null;
        var keys = (await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT key FROM kn_entities UNION SELECT from_key FROM kn_relations UNION SELECT to_key FROM kn_relations
            UNION SELECT resolved_key FROM kn_relations WHERE resolved_key IS NOT NULL
            """, transaction: tx, cancellationToken: cancellationToken))).ToHashSet(StringComparer.Ordinal);
        var names = (await connection.QueryAsync<string>(new CommandDefinition("SELECT DISTINCT name_lower FROM kn_entities", transaction: tx,
            cancellationToken: cancellationToken))).ToHashSet(StringComparer.Ordinal);
        return new KnowledgeKeyDigest(generation, keys, names);
    }
}
