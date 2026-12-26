// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Persistence;
using Dapper;
using Npgsql;
using Pgvector;

namespace ContextIndex.Infrastructure.PostgreSql;

/// <summary>
/// PostgreSQL knowledge store: concurrent writers with one transaction per document update, tsvector/GIN keyword
/// search (SQLite FTS5's tokenization and BM25, see KeywordSearchAsync) and pgvector cosine search. Vector search is exact and filter-aware; per-model HNSW expression
/// indexes are created automatically and used once a model holds more than <see cref="ApproximateSearchThreshold"/> vectors.
/// Semantics (fact origins, generation counter, filters, statistics, relation resolution) mirror the SQLite store.
/// </summary>
public sealed partial class PostgresKnowledgeStore : IKnowledgeStore, IKeywordCorpusScoring, IVectorIndexMaintenance, IDisposable
{
    /// <summary>Vectors per model (and dimension) above which the HNSW index is used instead of an exact scan.</summary>
    internal const int DefaultApproximateSearchThreshold = 5000;
    /// <summary>pgvector HNSW indexes on the vector type support up to 2,000 dimensions.</summary>
    private const int MaxIndexedDimensions = 2000;
    private const int MaxWriteAttempts = 3;
    private static readonly long ModelStatsTtlMs = (long)TimeSpan.FromMinutes(2).TotalMilliseconds;

    private const string DocumentColumns = """
        d.id AS Id, d.project_id AS ProjectId, d.source_id AS SourceId, d.source_name AS SourceName, d.path AS Path,
        d.document_key AS DocumentKey, d.title AS Title, d.kind AS Kind, d.numbering AS Numbering, d.language AS Language,
        d.content_hash AS ContentHash, d.size_bytes AS SizeBytes, d.line_count AS LineCount, d.git_branch AS GitBranch,
        d.git_commit AS GitCommit, d.uncommitted AS Uncommitted, d.scope AS Scope, d.modified_at AS ModifiedAt,
        d.indexed_at AS IndexedAt, d.analysis_status AS AnalysisStatus, d.change_token AS ChangeToken, d.token_count AS TokenCount
        """;
    private const string EntityColumns = """
        e.id AS Id, e.project_id AS ProjectId, e.document_id AS DocumentId, d.path AS DocumentPath, d.source_name AS SourceName,
        e.key AS Key, e.kind AS Kind, e.name AS Name, e.qualified_name AS QualifiedName, e.container_key AS ContainerKey,
        e.start_line AS StartLine, e.end_line AS EndLine, e.certainty AS Certainty, e.signature AS Signature,
        e.description AS Description, e.properties AS Properties, e.origin AS Origin, d.git_commit AS GitCommit,
        d.git_branch AS GitBranch, d.uncommitted AS Uncommitted, d.scope AS Scope
        """;
    private const string RelationColumns = """
        r.id AS Id, r.project_id AS ProjectId, r.document_id AS DocumentId, d.path AS DocumentPath, d.source_name AS SourceName,
        r.from_key AS FromKey, r.to_key AS ToKey, r.resolved_key AS ResolvedKey, r.resolved_project_id AS ResolvedProjectId,
        r.target_project_id AS TargetProjectId,
        r.resolution AS Resolution, r.kind AS Kind, r.certainty AS Certainty, r.line AS Line, r.description AS Description,
        r.properties AS Properties, r.origin AS Origin, d.git_commit AS GitCommit,
        d.git_branch AS GitBranch, d.uncommitted AS Uncommitted, d.scope AS Scope
        """;
    private const string ChunkColumns = """
        id AS Id, document_id AS DocumentId, ordinal AS Ordinal, start_line AS StartLine, end_line AS EndLine, text AS Text,
        heading_path AS HeadingPath, text_hash AS TextHash
        """;

    private readonly NpgsqlDataSource dataSource;
    /// <summary>Connections of the schema owner for DDL (schema, vector indexes); the runtime data source when no separate owner is configured.</summary>
    private readonly NpgsqlDataSource schemaSource;
    private readonly string host;
    private readonly string database;
    private readonly ConcurrentDictionary<string, byte> ensuredIndexes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(string ModelKey, int Dimensions), ModelStats> modelStats = new();
    private long approximateSearches;

    /// <param name="connectionString">Runtime connection (reads and writes).</param>
    /// <param name="schemaConnectionString">
    /// Optional connection of the schema owner, used only for DDL (schema creation and per-model vector indexes) when the
    /// runtime role is restricted to data access. Null = the runtime connection performs DDL as well.
    /// </param>
    /// <param name="maxPoolSize">Upper bound of pooled connections for this database (project databases use small pools).</param>
    public PostgresKnowledgeStore(string connectionString, string? schemaConnectionString = null, int? maxPoolSize = null)
    {
        dataSource = BuildDataSource(connectionString, maxPoolSize, schemaOwner: false);
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        host = builder.Host ?? "";
        database = builder.Database ?? builder.Username ?? "";
        schemaSource = string.IsNullOrEmpty(schemaConnectionString) ? dataSource : BuildDataSource(schemaConnectionString, 1, schemaOwner: true);
    }

    private static NpgsqlDataSource BuildDataSource(string connectionString, int? maxPoolSize, bool schemaOwner)
    {
        var settings = EffectiveSettings(connectionString, maxPoolSize);
        var builder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
        // A distinct pool name per database (Npgsql names a pool after its Application Name otherwise, the same for every
        // project database): the pool statistics of Administration > Database connections are attributed by it.
        builder.Name = PoolName(settings, schemaOwner);
        builder.UseVector();
        return builder.Build();
    }

    /// <summary>Prefix of the pool names of knowledge stores (metrics tag db.client.connection.pool.name).</summary>
    internal const string PoolNamePrefix = "ContextIndex knowledge ";
    internal const string SchemaOwnerSuffix = " (schema owner)";

    internal static string PoolName(NpgsqlConnectionStringBuilder settings, bool schemaOwner) =>
        $"{PoolNamePrefix}{settings.Host ?? "localhost"}:{settings.Port}/{settings.Database ?? settings.Username}{(schemaOwner ? SchemaOwnerSuffix : "")}";

    /// <summary>The pool settings a store applies to its connection string (also shown under Administration → Database connections).</summary>
    internal static NpgsqlConnectionStringBuilder EffectiveSettings(string connectionString, int? maxPoolSize)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        if (string.IsNullOrEmpty(builder.ApplicationName)) builder.ApplicationName = "ContextIndex";
        if (maxPoolSize is > 0 and var size)
        {
            builder.MaxPoolSize = size;
            builder.MinPoolSize = 0;
            // Idle connections of inactive project databases are closed quickly.
            builder.ConnectionIdleLifetime = 15;
            builder.ConnectionPruningInterval = 5;
        }
        return builder;
    }

    /// <summary>Exact search is used up to this many vectors per model; above it the per-model HNSW index is used.</summary>
    internal int ApproximateSearchThreshold { get; set; } = DefaultApproximateSearchThreshold;

    internal NpgsqlDataSource DataSource => dataSource;

    /// <summary>Number of searches answered through an HNSW index (diagnostics and tests).</summary>
    internal long ApproximateSearches => Interlocked.Read(ref approximateSearches);

    /// <summary>Creates the schema of a new database or checks/repairs a current one; never upgrades (see <see cref="EnsureSchemaAsync"/>).</summary>
    public Task InitializeAsync(CancellationToken cancellationToken) => EnsureSchemaAsync(KnowledgeSchemaPolicy.NoUpgrades, cancellationToken);

    /// <summary>Applies version checks and upgrades (replaceable by tests).</summary>
    internal PostgresKnowledgeSchemaManager SchemaManager { get; set; } = PostgresKnowledgeSchemaManager.Default;

    public async Task EnsureSchemaAsync(KnowledgeSchemaPolicy policy, CancellationToken cancellationToken)
    {
        await SchemaManager.EnsureAsync(schemaSource, $"'{database}'", policy, cancellationToken);
        await using (var connection = await schemaSource.OpenConnectionAsync(cancellationToken))
        {
            // The vector type may have been created after this data source loaded its type catalog.
            await connection.ReloadTypesAsync(cancellationToken);
        }
        if (!ReferenceEquals(schemaSource, dataSource))
        {
            await using var runtime = await dataSource.OpenConnectionAsync(cancellationToken);
            await runtime.ReloadTypesAsync(cancellationToken);
        }
        // An upgraded database fills its keyword index in the background (searches use the version-1 column meanwhile).
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
            await SearchVectorsReadyAsync(connection, cancellationToken);
    }

    public ValueTask ReleaseIdleConnectionsAsync()
    {
        dataSource.Clear();
        if (!ReferenceEquals(schemaSource, dataSource)) schemaSource.Clear();
        return ValueTask.CompletedTask;
    }

    public void Dispose()
    {
        disposing.Cancel();
        dataSource.Dispose();
        if (!ReferenceEquals(schemaSource, dataSource)) schemaSource.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        await disposing.CancelAsync();
        await dataSource.DisposeAsync();
        if (!ReferenceEquals(schemaSource, dataSource)) await schemaSource.DisposeAsync();
    }

    // ------------------------------------------------------------------ writes

    public async Task<IReadOnlyList<StoredDocumentState>> GetDocumentStatesAsync(string projectId, Guid sourceId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<KnowledgeRows.StateRow>(new CommandDefinition("""
            SELECT id AS Id, path AS Path, content_hash AS ContentHash, size_bytes AS SizeBytes, modified_at AS ModifiedAt,
                   change_token AS ChangeToken, analyzer_fingerprint AS AnalyzerFingerprint, git_commit AS GitCommit, uncommitted AS Uncommitted
            FROM kn_documents WHERE project_id = @projectId AND source_id = @sourceId
            """, new { projectId, sourceId = sourceId.ToString() }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    public Task<long> UpsertDocumentAsync(DocumentWrite document, CancellationToken cancellationToken) =>
        WriteAsync(async (connection, tx) =>
        {
            var id = await UpsertInTransactionAsync(connection, tx, document, cancellationToken);
            await BumpGenerationAsync(connection, tx, cancellationToken);
            return id;
        }, cancellationToken);

    /// <summary>Several documents in order in one transaction (the batched writer of the indexing pipeline); one generation bump.</summary>
    public Task<IReadOnlyList<long>> UpsertDocumentsAsync(IReadOnlyList<DocumentWrite> documents, CancellationToken cancellationToken) =>
        WriteAsync<IReadOnlyList<long>>(async (connection, tx) =>
        {
            var ids = new List<long>(documents.Count);
            foreach (var document in documents) ids.Add(await UpsertInTransactionAsync(connection, tx, document, cancellationToken));
            if (ids.Count > 0) await BumpGenerationAsync(connection, tx, cancellationToken);
            return ids;
        }, cancellationToken);

    /// <summary>
    /// A streamed large file: the document row, sections and facts first (incomplete: empty content hash), then one transaction per chunk batch,
    /// then the content hash and a generation bump.
    /// </summary>
    public async Task<long> UpsertStreamedDocumentAsync(DocumentWrite document, IAsyncEnumerable<IReadOnlyList<ChunkWrite>> chunks, CancellationToken cancellationToken)
    {
        var header = document.AsIncomplete();
        var id = await WriteAsync((connection, tx) => UpsertInTransactionAsync(connection, tx, header, cancellationToken), cancellationToken);
        await foreach (var batch in chunks.WithCancellation(cancellationToken))
        {
            if (batch.Count == 0) continue;
            await WriteAsync(async (connection, tx) =>
            {
                await InsertChunksAsync(connection, tx, id, document.ProjectId, batch, cancellationToken);
                return true;
            }, cancellationToken);
        }
        await WriteAsync(async (connection, tx) =>
        {
            await connection.ExecuteAsync(new CommandDefinition("UPDATE kn_documents SET content_hash = @hash, analyzer_fingerprint = @fingerprint WHERE id = @id",
                new { hash = document.ContentHash, fingerprint = document.AnalyzerFingerprint, id }, tx, cancellationToken: cancellationToken));
            await BumpGenerationAsync(connection, tx, cancellationToken);
            return true;
        }, cancellationToken);
        return id;
    }

    /// <summary>Revision metadata of several unchanged documents in one transaction.</summary>
    public async Task UpdateDocumentRevisionsAsync(IReadOnlyList<DocumentRevisionUpdate> updates, CancellationToken cancellationToken)
    {
        if (updates.Count == 0) return;
        await WriteAsync(async (connection, tx) =>
        {
            foreach (var slice in updates.Chunk(500))
            {
                await using var batch = new NpgsqlBatch(connection, tx);
                foreach (var u in slice)
                {
                    var command = new NpgsqlBatchCommand(
                        "UPDATE kn_documents SET modified_at=$1, change_token=$2, git_branch=$3, git_commit=$4, uncommitted=$5 WHERE id=$6");
                    command.Parameters.Add(new NpgsqlParameter { Value = u.ModifiedAt is { } m ? KnowledgeRows.ToUnixMs(m) : DBNull.Value });
                    command.Parameters.Add(new NpgsqlParameter { Value = (object?)u.ChangeToken ?? DBNull.Value });
                    command.Parameters.Add(new NpgsqlParameter { Value = (object?)u.GitBranch ?? DBNull.Value });
                    command.Parameters.Add(new NpgsqlParameter { Value = (object?)u.GitCommit ?? DBNull.Value });
                    command.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = u.Uncommitted });
                    command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = u.DocumentId });
                    batch.BatchCommands.Add(command);
                }
                await batch.ExecuteNonQueryAsync(cancellationToken);
            }
            return true;
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<long>> GetDocumentIdsIndexedSinceAsync(string projectId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return (await connection.QueryAsync<long>(new CommandDefinition(
            "SELECT id FROM kn_documents WHERE project_id = @projectId AND indexed_at >= @since ORDER BY id",
            new { projectId, since = KnowledgeRows.ToUnixMs(since) }, cancellationToken: cancellationToken))).ToList();
    }

    private static async Task<long> UpsertInTransactionAsync(NpgsqlConnection connection, NpgsqlTransaction tx, DocumentWrite document, CancellationToken cancellationToken)
    {
            var parameters = new DynamicParameters(new
            {
                document.ProjectId, SourceId = document.SourceId.ToString(), document.SourceName, document.Path, document.DocumentKey,
                Title = Clean(document.Title), document.Kind, document.Numbering, document.Language, Content = Clean(document.Content),
                document.ContentHash, document.SizeBytes, document.LineCount,
                ModifiedAt = document.ModifiedAt is { } m ? KnowledgeRows.ToUnixMs(m) : (long?)null,
                document.ChangeToken, document.GitBranch, document.GitCommit, document.Uncommitted, Scope = document.Scope.ToString(),
                document.AnalyzerFingerprint, document.AnalysisStatus, IndexedAt = KnowledgeRows.ToUnixMs(DateTimeOffset.UtcNow),
            });
            long id;
            if (document.ExistingId is { } existing)
            {
                id = existing;
                parameters.Add("Id", id);
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE kn_documents SET project_id=@ProjectId, source_id=@SourceId, source_name=@SourceName, path=@Path,
                        document_key=@DocumentKey, title=@Title, kind=@Kind, numbering=@Numbering, language=@Language, content=@Content,
                        content_hash=@ContentHash, size_bytes=@SizeBytes, line_count=@LineCount, modified_at=@ModifiedAt,
                        change_token=@ChangeToken, git_branch=@GitBranch, git_commit=@GitCommit, uncommitted=@Uncommitted, scope=@Scope,
                        analyzer_fingerprint=@AnalyzerFingerprint, analysis_status=@AnalysisStatus, indexed_at=@IndexedAt, token_count=NULL
                    WHERE id=@Id
                    """, parameters, tx, cancellationToken: cancellationToken));
            }
            else
            {
                id = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
                    INSERT INTO kn_documents (project_id, source_id, source_name, path, document_key, title, kind, numbering, language,
                        content, content_hash, size_bytes, line_count, modified_at, change_token, git_branch, git_commit, uncommitted,
                        scope, analyzer_fingerprint, analysis_status, indexed_at)
                    VALUES (@ProjectId, @SourceId, @SourceName, @Path, @DocumentKey, @Title, @Kind, @Numbering, @Language, @Content,
                        @ContentHash, @SizeBytes, @LineCount, @ModifiedAt, @ChangeToken, @GitBranch, @GitCommit, @Uncommitted, @Scope,
                        @AnalyzerFingerprint, @AnalysisStatus, @IndexedAt)
                    ON CONFLICT (project_id, source_id, path) DO UPDATE SET document_key=excluded.document_key, title=excluded.title,
                        kind=excluded.kind, numbering=excluded.numbering, language=excluded.language, content=excluded.content,
                        content_hash=excluded.content_hash, size_bytes=excluded.size_bytes, line_count=excluded.line_count,
                        modified_at=excluded.modified_at, change_token=excluded.change_token, git_branch=excluded.git_branch,
                        git_commit=excluded.git_commit, uncommitted=excluded.uncommitted, scope=excluded.scope,
                        analyzer_fingerprint=excluded.analyzer_fingerprint, analysis_status=excluded.analysis_status, indexed_at=excluded.indexed_at,
                        token_count=NULL
                    RETURNING id
                    """, parameters, tx, cancellationToken: cancellationToken));
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                DELETE FROM kn_chunks WHERE document_id = @id;
                DELETE FROM kn_sections WHERE document_id = @id;
                DELETE FROM kn_entities WHERE document_id = @id AND origin = 'file';
                DELETE FROM kn_relations WHERE document_id = @id AND origin = 'file';
                """, new { id }, tx, cancellationToken: cancellationToken));
            await InsertChunksAsync(connection, tx, id, document.ProjectId, document.Chunks, cancellationToken);
            await InsertSectionsAsync(connection, tx, id, document.ProjectId, document.SourceId.ToString(), document.Sections, cancellationToken);
            await InsertFactsAsync(connection, tx, id, document.ProjectId, "file", document.Entities, document.Relations, cancellationToken);
            return id;
    }

    public async Task UpdateDocumentRevisionAsync(long documentId, DateTimeOffset? modifiedAt, string? changeToken, string? gitBranch, string? gitCommit,
        bool uncommitted, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE kn_documents SET modified_at=@modified, change_token=@changeToken, git_branch=@gitBranch, git_commit=@gitCommit, uncommitted=@uncommitted
            WHERE id=@documentId
            """, new
        {
            documentId, modified = modifiedAt is { } m ? KnowledgeRows.ToUnixMs(m) : (long?)null, changeToken, gitBranch, gitCommit, uncommitted,
        }, cancellationToken: cancellationToken));
    }

    public async Task ReplaceAnalysisAsync(IReadOnlyList<AnalysisReplacement> replacements, CancellationToken cancellationToken)
    {
        if (replacements.Count == 0) return;
        replacements = KnowledgeRows.LastPerDocumentAndOrigin(replacements);
        await WriteAsync(async (connection, tx) =>
        {
            // One lookup of the documents' projects, one read of the facts the skippable replacements would replace and one delete per
            // origin, instead of two round trips per document.
            var ids = replacements.Select(r => r.DocumentId).Distinct().ToArray();
            var projects = (await connection.QueryAsync<(long Id, string ProjectId)>(new CommandDefinition(
                    "SELECT id, project_id FROM kn_documents WHERE id = ANY(@ids)", new { ids }, tx, cancellationToken: cancellationToken)))
                .ToDictionary(p => p.Id, p => p.ProjectId);
            var unchanged = await FindUnchangedAnalysesAsync(connection, tx,
                replacements.Where(r => r.SkipIfUnchanged && r.Entities.Count == 0 && projects.ContainsKey(r.DocumentId)).ToList(), cancellationToken);
            var replace = replacements.Where(r => projects.ContainsKey(r.DocumentId) && !unchanged.Contains((r.DocumentId, r.Origin))).ToList();
            foreach (var group in replace.GroupBy(r => r.Origin, StringComparer.Ordinal))
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    DELETE FROM kn_entities WHERE document_id = ANY(@ids) AND origin = @origin;
                    DELETE FROM kn_relations WHERE document_id = ANY(@ids) AND origin = @origin;
                    """, new { ids = group.Select(r => r.DocumentId).ToArray(), origin = group.Key }, tx, cancellationToken: cancellationToken));
            }
            foreach (var replacement in replace)
                await InsertFactsAsync(connection, tx, replacement.DocumentId, projects[replacement.DocumentId], replacement.Origin, replacement.Entities,
                    replacement.Relations, cancellationToken);
            // Nothing replaced: the knowledge did not change and cached results stay valid.
            if (replace.Count > 0) await BumpGenerationAsync(connection, tx, cancellationToken);
            return true;
        }, cancellationToken);
    }

    /// <summary>The replacements whose stored facts already are exactly the replacement (<see cref="KnowledgeRows.UnchangedAnalyses"/>).</summary>
    private static async Task<HashSet<(long DocumentId, string Origin)>> FindUnchangedAnalysesAsync(NpgsqlConnection connection, NpgsqlTransaction tx,
        List<AnalysisReplacement> candidates, CancellationToken cancellationToken)
    {
        if (candidates.Count == 0) return [];
        var ids = candidates.Select(c => c.DocumentId).Distinct().ToArray();
        var origins = candidates.Select(c => c.Origin).Distinct(StringComparer.Ordinal).ToArray();
        var withEntities = await connection.QueryAsync<(long, string)>(new CommandDefinition(
            "SELECT DISTINCT document_id, origin FROM kn_entities WHERE document_id = ANY(@ids) AND origin = ANY(@origins)",
            new { ids, origins }, tx, cancellationToken: cancellationToken));
        var rows = await connection.QueryAsync<(long DocumentId, string Origin, string FromKey, string ToKey, string Kind, int Certainty, int Line,
            string? Description, string? Properties, string? TargetProjectId)>(new CommandDefinition("""
            SELECT document_id, origin, from_key, to_key, kind, certainty, line, description, properties, target_project_id
            FROM kn_relations WHERE document_id = ANY(@ids) AND origin = ANY(@origins)
            """, new { ids, origins }, tx, cancellationToken: cancellationToken));
        return KnowledgeRows.UnchangedAnalyses(candidates, withEntities,
            rows.Select(r => new KnowledgeRows.StoredAnalysisRelation(r.DocumentId, r.Origin, r.FromKey, r.ToKey, r.Kind, r.Certainty, r.Line, r.Description, r.Properties, r.TargetProjectId)),
            r => (CleanOrNull(Truncate(r.Description, 2000)), CleanOrNull(KnowledgeRows.SerializeProperties(r.Properties))));
    }

    public async Task DeleteDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0) return;
        var ids = documentIds.ToArray();
        await WriteAsync(async (connection, tx) =>
        {
            await connection.ExecuteAsync(new CommandDefinition("DELETE FROM kn_documents WHERE id = ANY(@ids)", new { ids }, tx, cancellationToken: cancellationToken));
            await BumpGenerationAsync(connection, tx, cancellationToken);
            return true;
        }, cancellationToken);
    }

    public Task DeleteSourceAsync(string projectId, Guid sourceId, CancellationToken cancellationToken) =>
        DeleteWhereAsync("DELETE FROM kn_documents WHERE source_id = @value AND project_id = @projectId", sourceId.ToString(), cancellationToken, projectId);

    public async Task<IReadOnlyList<Guid>> GetSourceIdsAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var ids = await connection.QueryAsync<string>(new CommandDefinition("SELECT DISTINCT source_id::text FROM kn_documents WHERE project_id = @projectId", new { projectId }, cancellationToken: cancellationToken));
        return ids.Select(id => Guid.TryParse(id, out var guid) ? guid : Guid.Empty).Where(g => g != Guid.Empty).ToList();
    }

    public Task DeleteProjectAsync(string projectId, CancellationToken cancellationToken) =>
        DeleteWhereAsync("DELETE FROM kn_documents WHERE project_id = @value", projectId, cancellationToken);

    private Task DeleteWhereAsync(string sql, string value, CancellationToken cancellationToken, string? projectId = null) =>
        WriteAsync(async (connection, tx) =>
        {
            await connection.ExecuteAsync(new CommandDefinition(sql, new { value, projectId }, tx, cancellationToken: cancellationToken));
            await BumpGenerationAsync(connection, tx, cancellationToken);
            return true;
        }, cancellationToken);

    public async Task<string?> GetDocumentContentAsync(long documentId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT content FROM kn_documents WHERE id = @documentId",
            new { documentId }, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<EmbeddingWorkItem>> GetPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, int limit,
        CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(string TextHash, string Title, string? HeadingPath, string Text)>(new CommandDefinition("""
            SELECT DISTINCT ON (c.text_hash) c.text_hash, d.title, c.heading_path, c.text
            FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id
            WHERE c.project_id = ANY(@projectIds)
              AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash)
            ORDER BY c.text_hash, c.id
            LIMIT @limit
            """, new { modelKey, projectIds = projectIds.ToArray(), limit = Math.Max(0, limit) }, cancellationToken: cancellationToken));
        return rows.Select(r => new EmbeddingWorkItem(r.TextHash, EmbeddingText.Compose(r.Title, r.HeadingPath, r.Text))).ToList();
    }

    /// <summary>
    /// Keyset page of pending embedding work: chunks above the cursor in id order (primary key range scan), without a vector of the model,
    /// outside the excluded folders. Each page costs only its own id range; the upper bound is the highest id when the page started, so chunks
    /// stored meanwhile are found by the next page.
    /// </summary>
    public async Task<EmbeddingWorkPage> GetPendingEmbeddingsPageAsync(EmbeddingWorkQuery query, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var projectIds = query.ProjectIds.ToArray();
        var maxId = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(
            "SELECT MAX(id) FROM kn_chunks", cancellationToken: cancellationToken)) ?? 0;
        if (maxId <= query.AfterChunkId) return new EmbeddingWorkPage([], query.AfterChunkId, true);
        var parameters = new DynamicParameters(new { modelKey = query.ModelKey, projectIds, after = query.AfterChunkId, maxId, limit = Math.Max(1, query.Limit) });
        var exclusion = ExclusionFilter(query.ExcludedFolders, parameters);
        var rows = (await connection.QueryAsync<(long Id, string TextHash, string Title, string? HeadingPath, string Text)>(new CommandDefinition($"""
            SELECT c.id, c.text_hash, d.title, c.heading_path, c.text
            FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id
            WHERE c.id > @after AND c.id <= @maxId AND c.project_id = ANY(@projectIds)
              AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash){exclusion}
            ORDER BY c.id
            LIMIT @limit
            """, parameters, cancellationToken: cancellationToken))).ToList();
        var exhausted = rows.Count < Math.Max(1, query.Limit);
        var next = exhausted ? maxId : rows[^1].Id;
        var items = rows.DistinctBy(r => r.TextHash, StringComparer.Ordinal)
            .Select(r => new EmbeddingWorkPageItem(r.Id, r.TextHash, EmbeddingText.Compose(r.Title, r.HeadingPath, r.Text))).ToList();
        return new EmbeddingWorkPage(items, next, exhausted);
    }

    /// <summary>The lowest pending chunk id and the highest chunk id (where a keyset pass starts).</summary>
    public async Task<EmbeddingWorkStart> GetPendingEmbeddingsStartAsync(EmbeddingWorkQuery query, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var maxId = await connection.ExecuteScalarAsync<long?>(new CommandDefinition("SELECT MAX(id) FROM kn_chunks", cancellationToken: cancellationToken)) ?? 0;
        var parameters = new DynamicParameters(new { modelKey = query.ModelKey, projectIds = query.ProjectIds.ToArray() });
        var exclusion = ExclusionFilter(query.ExcludedFolders, parameters);
        var first = await connection.ExecuteScalarAsync<long?>(new CommandDefinition($"""
            SELECT MIN(c.id) FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id
            WHERE c.project_id = ANY(@projectIds)
              AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash){exclusion}
            """, parameters, commandTimeout: 0, cancellationToken: cancellationToken));
        return new EmbeddingWorkStart(first, maxId);
    }

    /// <summary>Pending texts whose every chunk lies in an excluded folder (they stay keyword-only).</summary>
    public async Task<long> CountExcludedPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, IReadOnlyCollection<string> excludedFolders,
        CancellationToken cancellationToken)
    {
        if (excludedFolders.Count == 0) return 0;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var parameters = new DynamicParameters(new { modelKey, projectIds = projectIds.ToArray() });
        var excluded = ExcludedExpression(excludedFolders, parameters);
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition($"""
            SELECT COUNT(*) FROM (
                SELECT c.text_hash FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id
                WHERE c.project_id = ANY(@projectIds)
                  AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash)
                GROUP BY c.text_hash
                HAVING MIN(CASE WHEN {excluded} THEN 1 ELSE 0 END) = 1) s
            """, parameters, commandTimeout: 0, cancellationToken: cancellationToken));
    }

    public async Task<long> CountChunksAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT COUNT(*) FROM kn_chunks WHERE project_id = ANY(@projectIds)",
            new { projectIds = projectIds.ToArray() }, commandTimeout: 0, cancellationToken: cancellationToken));
    }

    /// <summary>"d.path lies in one of the folders" (a whole path segment) for the embedding scope.</summary>
    private static string ExcludedExpression(IReadOnlyCollection<string> folders, DynamicParameters parameters)
    {
        var terms = new List<string>();
        var i = 0;
        foreach (var folder in folders)
        {
            var name = "ex" + i++.ToString(CultureInfo.InvariantCulture);
            parameters.Add(name, "/" + folder + "/");
            terms.Add($"strpos('/' || d.path, @{name}) > 0");
        }
        return "(" + string.Join(" OR ", terms) + ")";
    }

    private static string ExclusionFilter(IReadOnlyCollection<string>? folders, DynamicParameters parameters) =>
        folders is { Count: > 0 } ? " AND NOT " + ExcludedExpression(folders, parameters) : "";

    /// <summary>
    /// Chunks without a vector of <paramref name="modelKey"/> (project page, embedding model administration): an anti-join over all
    /// chunks of the projects (about 100 ms on 70,000 chunks), cached under the same version as the statistics.
    /// </summary>
    public async Task<long> CountPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var version = await ReadStatisticsVersionAsync(connection, cancellationToken);
        var key = modelKey + "\n" + string.Join("\n", projectIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        if (pendingCounts.TryGetValue(key, out var cached) && cached.Version == version
            && Environment.TickCount64 - cached.ComputedAt <= (long)StatisticsMaxAge.TotalMilliseconds)
            return cached.Count;
        var count = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            SELECT COUNT(DISTINCT c.text_hash) FROM kn_chunks c
            WHERE c.project_id = ANY(@projectIds)
              AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash)
            """, new { modelKey, projectIds = projectIds.ToArray() }, cancellationToken: cancellationToken));
        if (pendingCounts.Count >= 256) pendingCounts.Clear();
        pendingCounts[key] = new CachedCount(version, Environment.TickCount64, count);
        return count;
    }

    private readonly ConcurrentDictionary<string, CachedCount> pendingCounts = new(StringComparer.Ordinal);

    private sealed record CachedCount(StatisticsVersion Version, long ComputedAt, long Count);

    public async Task StoreEmbeddingsAsync(string projectId, string modelKey, int dimensions, IReadOnlyList<(string TextHash, float[] Vector)> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0) return;
        foreach (var (_, vector) in items)
        {
            if (vector.Length != dimensions && dimensions != 0) throw new InvalidDataException("Vector dimension mismatch.");
        }
        var indexDimensions = dimensions != 0 ? dimensions : items[0].Vector.Length;
        // A deferred index (bulk load in progress) is built at the end of the load; otherwise every insert maintains it.
        if (!await IsDeferredAsync(modelKey, indexDimensions, cancellationToken)) await EnsureVectorIndexAsync(modelKey, indexDimensions, cancellationToken);
        var now = KnowledgeRows.ToUnixMs(DateTimeOffset.UtcNow);
        await WriteAsync(async (connection, tx) =>
        {
            foreach (var slice in items.Chunk(500))
            {
                await using var batch = new NpgsqlBatch(connection, tx);
                foreach (var (hash, vector) in slice)
                {
                    var command = new NpgsqlBatchCommand("""
                        INSERT INTO kn_embeddings (model_key, text_hash, dimensions, embedding, created_at) VALUES ($1, $2, $3, $4, $5)
                        ON CONFLICT (model_key, text_hash) DO NOTHING
                        """);
                    command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = modelKey });
                    command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = hash });
                    command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = vector.Length });
                    command.Parameters.Add(new NpgsqlParameter { Value = new Vector(vector) });
                    command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = now });
                    batch.BatchCommands.Add(command);
                }
                await batch.ExecuteNonQueryAsync(cancellationToken);
            }
            return true;
        }, cancellationToken);
        modelStats.TryRemove((modelKey, dimensions != 0 ? dimensions : items[0].Vector.Length), out _);
    }

    public async Task StoreEmbeddingTokenCountsAsync(string projectId, string modelKey, IReadOnlyList<(string TextHash, int Tokens)> counts,
        CancellationToken cancellationToken)
    {
        if (counts.Count == 0) return;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE kn_embeddings e SET token_count = u.tokens
            FROM unnest(@hashes, @tokens) AS u(text_hash, tokens)
            WHERE e.model_key = @modelKey AND e.text_hash = u.text_hash
            """, new { modelKey, hashes = counts.Select(c => c.TextHash).ToArray(), tokens = counts.Select(c => c.Tokens).ToArray() },
            cancellationToken: cancellationToken));
    }

    public async Task UpdateDocumentTokenCountsAsync(string projectId, string modelKey, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE kn_documents SET token_count = counted.tokens FROM (
                SELECT c.document_id AS id, SUM(e.token_count)::bigint AS tokens
                FROM kn_documents d
                JOIN kn_chunks c ON c.document_id = d.id
                LEFT JOIN kn_embeddings e ON e.model_key = @modelKey AND e.text_hash = c.text_hash
                WHERE d.project_id = @projectId AND d.token_count IS NULL
                GROUP BY c.document_id
                HAVING COUNT(*) = COUNT(e.token_count)) AS counted
            WHERE kn_documents.id = counted.id
            """, new { projectId, modelKey }, commandTimeout: 0, cancellationToken: cancellationToken));
    }

    public async Task<int> PruneEmbeddingsAsync(IReadOnlyCollection<string> activeModelKeys, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var active = activeModelKeys.ToArray();
        var removed = await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM kn_embeddings e
            WHERE NOT (e.model_key = ANY(@active))
               OR NOT EXISTS (SELECT 1 FROM kn_chunks c WHERE c.text_hash = e.text_hash)
            """, new { active }, commandTimeout: 0, cancellationToken: cancellationToken));
        Interlocked.Increment(ref localWrites);
        await using (var schema = await schemaSource.OpenConnectionAsync(cancellationToken))
            await DropStaleVectorIndexesAsync(schema, active, cancellationToken);
        modelStats.Clear();
        return removed;
    }

    public async Task<IReadOnlyList<EntityCatalogItem>> GetEntityCatalogAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(long Id, string ProjectId, long DocumentId, string Key, string Kind, string Name)>(new CommandDefinition(
            "SELECT id, project_id, document_id, key, kind, name FROM kn_entities WHERE project_id = ANY(@projectIds) AND kind <> 'section'",
            new { projectIds = projectIds.ToArray() }, cancellationToken: cancellationToken));
        return rows.Select(r => new EntityCatalogItem(r.Id, r.ProjectId, r.DocumentId, r.Key, r.Kind, r.Name)).ToList();
    }

    public async Task<IReadOnlyList<RelationTargetItem>> GetRelationTargetsAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(long Id, string ProjectId, string ToKey, string Kind, string? ResolvedKey, string? ResolvedProjectId, string Resolution, string? TargetProjectId, string Origin)>(
            new CommandDefinition("""
                SELECT id, project_id, to_key, kind, resolved_key, resolved_project_id, resolution, target_project_id, origin
                FROM kn_relations WHERE project_id = @projectId AND (kind <> 'contains' OR target_project_id IS NOT NULL)
                """, new { projectId }, cancellationToken: cancellationToken));
        return rows.Select(r => new RelationTargetItem(r.Id, r.ProjectId, r.ToKey, r.Kind, r.ResolvedKey, r.ResolvedProjectId, r.Resolution) { TargetProjectId = r.TargetProjectId, Origin = r.Origin }).ToList();
    }

    public async Task UpdateResolutionsAsync(IReadOnlyList<RelationResolution> resolutions, CancellationToken cancellationToken)
    {
        if (resolutions.Count == 0) return;
        // Last resolution wins for a repeated relation id (sequential update semantics).
        var unique = resolutions.GroupBy(r => r.RelationId).Select(g => g.Last()).ToList();
        await WriteAsync(async (connection, tx) =>
        {
            await using var command = new NpgsqlCommand("""
                UPDATE kn_relations r SET resolved_key = u.resolved_key, resolved_project_id = u.resolved_project_id, resolution = u.resolution
                FROM unnest(@ids, @keys, @projects, @resolutions) AS u(id, resolved_key, resolved_project_id, resolution)
                WHERE r.id = u.id
                """, connection, tx);
            Add(command, "ids", unique.Select(r => r.RelationId).ToArray());
            Add(command, "keys", unique.Select(r => r.ResolvedKey).ToArray());
            Add(command, "projects", unique.Select(r => r.ResolvedProjectId).ToArray());
            Add(command, "resolutions", unique.Select(r => r.Resolution).ToArray());
            await command.ExecuteNonQueryAsync(cancellationToken);
            await BumpGenerationAsync(connection, tx, cancellationToken);
            return true;
        }, cancellationToken);
    }

    public async IAsyncEnumerable<(long DocumentId, int StartLine, string Text)> StreamChunkTextsAsync(string projectId, IReadOnlyCollection<long>? documentIds,
        IReadOnlyCollection<string> documentKinds, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand { Connection = connection };
        var sql = new StringBuilder("""
            SELECT c.document_id, c.start_line, c.text FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id
            WHERE c.project_id = @project AND d.kind = ANY(@kinds)
            """);
        Add(command, "project", projectId);
        Add(command, "kinds", documentKinds.ToArray());
        if (documentIds is not null)
        {
            sql.Append(" AND c.document_id = ANY(@documents)");
            Add(command, "documents", documentIds.ToArray());
        }
        sql.Append(" ORDER BY c.document_id, c.ordinal");
        command.CommandText = sql.ToString();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            yield return (reader.GetInt64(0), reader.GetInt32(1), reader.GetString(2));
    }

    public async Task<IReadOnlyList<(long DocumentId, string DocumentKey, string Kind)>> ListDocumentKeysAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(long, string, string)>(new CommandDefinition(
            "SELECT id, document_key, kind FROM kn_documents WHERE project_id = @projectId", new { projectId }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<string?> GetMetaAsync(string projectId, string key, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT value FROM kn_meta WHERE key = @key", new { key }, cancellationToken: cancellationToken));
    }

    public async Task SetMetaAsync(string projectId, string key, string value, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO kn_meta(key, value) VALUES (@key, @value) ON CONFLICT (key) DO UPDATE SET value = excluded.value",
            new { key, value }, cancellationToken: cancellationToken));
    }

    // ------------------------------------------------------------------ reads

    /// <summary>
    /// Keyword search with SQLite FTS5's BM25: the same tokens (<see cref="PostgresFullText"/>: the chunk's <c>search_vector</c>
    /// and the query's terms), and per query term <c>idf · f (k1 + 1) / (f + k1 (1 − b + b · length / average length))</c> with
    /// FTS5's IDF <c>ln((N − n + 0.5) / (n + 0.5))</c> (at least 1e-6), k1 = 1.2, b = 0.75, the term's frequency f in the chunk
    /// (<c>ts_rank_cd</c> with all weights 1 counts the term's occurrences, prefix and phrase terms included) and the chunk's
    /// token count (<c>search_tokens</c>). On small databases (exact term counts) the scores equal SQLite's; larger ones take the
    /// term counts from the planner statistics. Candidates are the chunks that contain one of the rarer terms (rarest first, up
    /// to <see cref="KeywordCandidateBudget"/> rows, always enough for the limit); chunks that only contain very common terms
    /// would score lowest anyway. Until the version-2 backfill of an upgraded database is complete, the version-1 <c>tsv</c>
    /// column (PostgreSQL's parser) is searched with the same ranking.
    /// </summary>
    public async Task<IReadOnlyList<ChunkScore>> KeywordSearchAsync(KeywordSearchRequest request, CancellationToken cancellationToken) =>
        (await KeywordSearchWithCorpusStatisticsAsync(request, cancellationToken)).Hits.Select(h => h.Hit).ToList();

    /// <summary>
    /// The keyword hits with the term statistics their scores are built from (<see cref="IKeywordCorpusScoring"/>): the IDF
    /// weights come from this database, so a search over several PostgreSQL databases re-scores them with corpus-wide counts.
    /// The term weights of a hit are its BM25 term-frequency factors (FTS5's, <see cref="KeywordLengthNormalization.Bm25"/>).
    /// </summary>
    public async Task<KeywordCorpusResult> KeywordSearchWithCorpusStatisticsAsync(KeywordSearchRequest request, CancellationToken cancellationToken)
    {
        if (request.Filter.ProjectIds.Count == 0) return KeywordCorpusResult.Empty;
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var layout = await SearchVectorsReadyAsync(connection, cancellationToken) ? FullTextLayout.Current : FullTextLayout.Legacy;
        var terms = layout.Terms(request.Query);
        if (terms.Count == 0) return KeywordCorpusResult.Empty;
        var limit = Math.Clamp(request.Limit, 1, 2000);
        var (rows, averageLength) = await CorpusTotalsAsync(connection, layout, cancellationToken);
        await using var tx = await connection.BeginTransactionAsync(cancellationToken);
        // The GIN index answers which chunks contain a term exactly; a sequential scan decompresses every chunk's vector to test
        // it. The planner does not price the decompression and prefers the scan for frequent terms (about 5 times slower here).
        await connection.ExecuteAsync(new CommandDefinition("SET LOCAL enable_seqscan = off", transaction: tx, cancellationToken: cancellationToken));
        var termRows = await TermRowsAsync(connection, tx, layout, terms, rows, cancellationToken);
        var candidates = CandidateTerms(termRows, rows, limit);
        await using var command = new NpgsqlCommand { Connection = connection, Transaction = tx };
        var frequencies = new StringBuilder();
        var factors = new StringBuilder();
        var score = new StringBuilder();
        var columns = new StringBuilder();
        for (var t = 0; t < terms.Count; t++)
        {
            // Occurrences of the term (prefix and phrase terms included): every match is a cover of weight 1.
            frequencies.Append(CultureInfo.InvariantCulture,
                $", ts_rank_cd('{{1,1,1,1}}'::real[], v, {layout.Query(Name("@t", t))}, 0)::float8 AS f{t}");
            factors.Append(CultureInfo.InvariantCulture,
                $", CASE WHEN f{t} > 0 THEN f{t} * {Bm25K1Plus1} / (f{t} + {Bm25K1} * ({Bm25OneMinusB} + {Bm25B} * len / @avgdl)) ELSE 0 END AS b{t}");
            score.Append(CultureInfo.InvariantCulture, $"{(t > 0 ? " + " : "")}@w{t} * b{t}");
            columns.Append(CultureInfo.InvariantCulture, $", b{t}");
            Add(command, Name("w", t), KeywordCorpusResult.Bm25Idf(rows, termRows[t]));
            Add(command, Name("t", t), terms[t]);
        }
        Add(command, "avgdl", averageLength);
        // The innermost query selects the candidates and decompresses each one's vector once (setweight copies it unchanged: every
        // position has the default weight D; each ts_rank_cd would decompress it again otherwise), the next one evaluates each
        // term's frequency once per candidate, the one after turns the frequencies into BM25 factors, and the outer one weights
        // them with the IDFs. OFFSET 0 keeps the first two from being flattened (the planner would repeat ts_rank_cd for every
        // use of a frequency).
        var sql = new StringBuilder("SELECT id, document_id, len, ").Append(score).Append(" AS score").Append(columns)
            .Append(" FROM (SELECT id, document_id, len").Append(factors)
            .Append(" FROM (SELECT id, document_id, len").Append(frequencies)
            .Append(" FROM (SELECT c.id, c.document_id, coalesce(").Append(layout.Length).Append(", 1)::float8 AS len, setweight(").Append(layout.Vector)
            .Append(", 'D') AS v\nFROM kn_chunks c\nJOIN kn_documents d ON d.id = c.document_id\nWHERE ")
            .Append(layout.Vector).Append(" @@ ").Append(layout.Query("@candidates"));
        Add(command, "candidates", string.Join(" | ", candidates.Select(i => "(" + terms[i] + ")")));
        AppendFilter(sql, command, request.Filter);
        sql.Append(" OFFSET 0) AS c OFFSET 0) AS f) AS b ORDER BY score DESC, id LIMIT @limit");
        Add(command, "limit", limit);
        command.CommandText = sql.ToString();
        var hits = new List<KeywordTermHit>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var weights = new double[terms.Count];
            for (var t = 0; t < terms.Count; t++) weights[t] = reader.GetDouble(4 + t);
            hits.Add(new KeywordTermHit(new ChunkScore(reader.GetInt64(0), reader.GetInt64(1), reader.GetDouble(3)), weights) { Length = reader.GetDouble(2) });
        }
        await reader.DisposeAsync();
        await tx.CommitAsync(cancellationToken);
        return new KeywordCorpusResult(rows, termRows, hits) { TotalLength = averageLength * rows, Normalization = KeywordLengthNormalization.Bm25 };
    }

    private static readonly string Bm25K1 = KeywordCorpusResult.Bm25K1.ToString("R", CultureInfo.InvariantCulture);
    private static readonly string Bm25K1Plus1 = (KeywordCorpusResult.Bm25K1 + 1).ToString("R", CultureInfo.InvariantCulture);
    private static readonly string Bm25B = KeywordCorpusResult.Bm25B.ToString("R", CultureInfo.InvariantCulture);
    private static readonly string Bm25OneMinusB = (1 - KeywordCorpusResult.Bm25B).ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// Where keyword search reads lexemes, lengths and query terms: the version-2 columns (<see cref="PostgresFullText"/>, tsquery
    /// literals) or, while an upgraded database is still being filled, the version-1 <c>tsv</c> column (PostgreSQL's parser,
    /// <c>to_tsquery('simple', …)</c>; the length is the chunk's token estimate).
    /// </summary>
    internal sealed record FullTextLayout(string Name, string Vector, string Length, Func<string, List<string>> Terms, Func<string, string> Query)
    {
        public static FullTextLayout Current { get; } = new("current", "c.search_vector", "c.search_tokens", PostgresFullText.BuildQueryTerms,
            operand => operand + "::tsquery");

        public static FullTextLayout Legacy { get; } = new("legacy", "c.tsv", "c.token_estimate", BuildTsQueryTerms,
            operand => "to_tsquery('simple'::regconfig, " + operand + ")");
    }

    /// <summary>Rows of the chunk table above which term frequencies come from the planner statistics instead of an exact count.</summary>
    internal const int ExactTermStatisticsRows = 20_000;

    /// <summary>
    /// Chunks in the full-text index (BM25's N) and their average length in tokens (avgdl), cached until the knowledge changes
    /// (generation counter).
    /// </summary>
    private async Task<(long Rows, double AverageLength)> CorpusTotalsAsync(NpgsqlConnection connection, FullTextLayout layout, CancellationToken cancellationToken)
    {
        var generation = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT value FROM kn_meta WHERE key = 'generation'", cancellationToken: cancellationToken)) ?? "";
        if (corpusTotals is { } cached && cached.Generation == generation && cached.Layout == layout.Name) return (cached.Rows, cached.AverageLength);
        var (rows, average) = await connection.QuerySingleAsync<(long, double?)>(new CommandDefinition(
            $"SELECT count(*), avg({layout.Length})::float8 FROM kn_chunks c", cancellationToken: cancellationToken));
        var totals = new CorpusTotals(generation, layout.Name, rows, Math.Max(1, average ?? 1));
        corpusTotals = totals;
        return (totals.Rows, totals.AverageLength);
    }

    private sealed record CorpusTotals(string Generation, string Layout, long Rows, double AverageLength);

    private CorpusTotals? corpusTotals;

    /// <summary>
    /// Per term, the chunks that contain it (BM25's n). Below <see cref="ExactTermStatisticsRows"/> chunks they are counted exactly
    /// (one index scan per term); larger tables use the planner's estimates from the column statistics (most common elements of the
    /// tsvector column, kept current by autovacuum's ANALYZE): about 0.1 ms per term instead of a scan of every chunk that contains
    /// a frequent word. The estimates are accurate for frequent terms, which matter for the weighting, and rough only for rare ones.
    /// </summary>
    private static async Task<long[]> TermRowsAsync(NpgsqlConnection connection, NpgsqlTransaction tx, FullTextLayout layout, IReadOnlyList<string> terms,
        long rows, CancellationToken cancellationToken)
    {
        var termRows = new long[terms.Count];
        if (rows < ExactTermStatisticsRows)
        {
            await using var count = new NpgsqlCommand { Connection = connection, Transaction = tx };
            var columns = new StringBuilder();
            for (var t = 0; t < terms.Count; t++)
            {
                columns.Append(t > 0 ? ", " : "").Append(CultureInfo.InvariantCulture,
                    $"(SELECT count(*) FROM kn_chunks c WHERE {layout.Vector} @@ {layout.Query(Name("@t", t))})");
                Add(count, Name("t", t), terms[t]);
            }
            count.CommandText = $"SELECT {columns}";
            await using var reader = await count.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            for (var t = 0; t < terms.Count; t++) termRows[t] = reader.GetInt64(t);
            return termRows;
        }
        await using var batch = new NpgsqlBatch(connection, tx);
        foreach (var term in terms)
        {
            // EXPLAIN plans with the literal (parameters would get a generic estimate); the literal is quoted.
            batch.BatchCommands.Add(new NpgsqlBatchCommand(
                $"EXPLAIN (FORMAT JSON) SELECT 1 FROM kn_chunks c WHERE {layout.Vector} @@ {layout.Query(Literal(term))}"));
        }
        await using (var reader = await batch.ExecuteReaderAsync(cancellationToken))
        {
            for (var t = 0; t < terms.Count; t++)
            {
                if (t > 0) await reader.NextResultAsync(cancellationToken);
                await reader.ReadAsync(cancellationToken);
                using var plan = JsonDocument.Parse(reader.GetString(0));
                termRows[t] = (long)Math.Round(plan.RootElement[0].GetProperty("Plan").GetProperty("Plan Rows").GetDouble());
            }
        }
        for (var t = 0; t < terms.Count; t++) termRows[t] = Math.Clamp(termRows[t], 0, rows);
        return termRows;
    }

    private static string Name(string prefix, int index) => prefix + index.ToString(CultureInfo.InvariantCulture);

    /// <summary>Upper bound of candidate chunks a keyword search ranks: 5 % of the chunks, at least 2,000 and at most 10,000.</summary>
    internal static long KeywordCandidateBudget(long rows) => Math.Clamp(rows / 20, 2_000, 10_000);

    /// <summary>
    /// The terms whose chunks are ranked: rarest first while their chunks fit into <see cref="KeywordCandidateBudget"/>, and
    /// always until the candidates can fill <paramref name="limit"/> (a query of only frequent words still finds results).
    /// </summary>
    internal static List<int> CandidateTerms(IReadOnlyList<long> termRows, long rows, int limit)
    {
        var budget = KeywordCandidateBudget(rows);
        var selected = new List<int>();
        long covered = 0;
        foreach (var t in Enumerable.Range(0, termRows.Count).OrderBy(t => termRows[t]).ThenBy(t => t))
        {
            if (selected.Count > 0 && covered >= limit && covered + termRows[t] > budget) break;
            selected.Add(t);
            covered += termRows[t];
        }
        return selected;
    }

    /// <summary>
    /// Version-1 query terms (searched in the <c>tsv</c> column until the version-2 backfill is complete): the terms of
    /// <see cref="KnowledgeRows.QueryTerms"/> as <c>to_tsquery('simple', …)</c> operands, quoted, reduced to letters, digits and
    /// underscores (no tsquery syntax injection) and prefix-matched from four characters on.
    /// </summary>
    internal static List<string> BuildTsQueryTerms(string query) =>
        KnowledgeRows.QueryTerms(query)
            .Select(t => new string(t.Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray()))
            .Where(t => t.Any(char.IsLetterOrDigit))
            .Distinct(StringComparer.Ordinal)
            .Select(t => "'" + t + "'" + (t.Length >= 4 ? ":*" : ""))
            .ToList();

    /// <summary>All version-1 query terms OR-ed as one <c>to_tsquery('simple', …)</c> expression (null without terms).</summary>
    internal static string? BuildTsQuery(string query)
    {
        var terms = BuildTsQueryTerms(query);
        return terms.Count == 0 ? null : string.Join(" | ", terms);
    }

    // ------------------------------------------------------------------ search vector backfill (schema version 2)

    /// <summary>Chunks filled per backfill transaction.</summary>
    internal int SearchVectorBatchSize { get; set; } = 1000;

    /// <summary>False: the backfill only runs when <see cref="BackfillSearchVectorsAsync"/> is called (tests).</summary>
    internal bool BackfillInBackground { get; set; } = true;

    private volatile bool searchVectorsReady;
    private readonly Lock backfillGate = new();
    private Task? backfillTask;
    private long backfillRetryAt;
    private readonly CancellationTokenSource disposing = new();

    /// <summary>The running or last backfill (tests).</summary>
    internal Task? SearchVectorBackfill => backfillTask;

    /// <summary>
    /// Whether every chunk has its <c>search_vector</c> and the index exists (<c>kn_meta.search_vector_backfill = 'done'</c>);
    /// otherwise starts the backfill in the background (once per store) and keyword search uses the version-1 column meanwhile.
    /// </summary>
    private async Task<bool> SearchVectorsReadyAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        if (searchVectorsReady) return true;
        var state = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT value FROM kn_meta WHERE key = 'search_vector_backfill'", cancellationToken: cancellationToken));
        if (state == "done")
        {
            searchVectorsReady = true;
            return true;
        }
        StartSearchVectorBackfill();
        return false;
    }

    private void StartSearchVectorBackfill()
    {
        lock (backfillGate)
        {
            if (!BackfillInBackground || searchVectorsReady || disposing.IsCancellationRequested || backfillTask is { IsCompleted: false }) return;
            if (Environment.TickCount64 < Interlocked.Read(ref backfillRetryAt)) return;
            var token = disposing.Token;
            backfillTask = Task.Run(async () =>
            {
                try
                {
                    await BackfillSearchVectorsAsync(token);
                }
                catch (Exception)
                {
                    // Disposed, cancelled or failed (database unavailable, missing privileges): the next search or open retries, at
                    // most once a minute; keyword search keeps working on the version-1 column meanwhile.
                    Interlocked.Exchange(ref backfillRetryAt, Environment.TickCount64 + 60_000);
                }
            }, CancellationToken.None);
        }
    }

    /// <summary>
    /// Fills <c>search_vector</c> and <c>search_tokens</c> of the chunks of a database upgraded to schema version 2, in transactions
    /// of <see cref="SearchVectorBatchSize"/> chunks in id order (short row locks, no table lock: reads and writes continue, and
    /// several processes may run it at once). Then builds the GIN index concurrently (an index left invalid by an interrupted
    /// build is rebuilt), refreshes the planner statistics and marks the backfill done, which switches keyword search over.
    /// Idempotent: an interrupted backfill resumes with the chunks that are still empty.
    /// </summary>
    internal async Task BackfillSearchVectorsAsync(CancellationToken cancellationToken)
    {
        long after = 0;
        var rescanned = false;
        while (true)
        {
            await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
            var rows = (await connection.QueryAsync<(long Id, string Text)>(new CommandDefinition(
                "SELECT id, search_text FROM kn_chunks WHERE id > @after AND search_vector IS NULL ORDER BY id LIMIT @batch",
                new { after, batch = Math.Max(1, SearchVectorBatchSize) }, cancellationToken: cancellationToken))).ToList();
            if (rows.Count == 0)
            {
                // Chunks below the last id that are still empty (written concurrently with explicit ids): one more pass.
                if (after > 0 && !rescanned && await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
                        "SELECT EXISTS (SELECT 1 FROM kn_chunks WHERE search_vector IS NULL)", cancellationToken: cancellationToken)))
                {
                    after = 0;
                    rescanned = true;
                    continue;
                }
                break;
            }
            var vectors = rows.Select(r => PostgresFullText.BuildVector(r.Text)).ToList();
            await using (var update = new NpgsqlCommand("""
                UPDATE kn_chunks c SET search_vector = u.vector::tsvector, search_tokens = u.tokens
                FROM unnest(@ids, @vectors, @tokens) AS u(id, vector, tokens)
                WHERE c.id = u.id AND c.search_vector IS NULL
                """, connection))
            {
                Add(update, "ids", rows.Select(r => r.Id).ToArray());
                Add(update, "vectors", vectors.Select(v => v.Vector).ToArray());
                Add(update, "tokens", vectors.Select(v => v.Tokens).ToArray());
                await update.ExecuteNonQueryAsync(cancellationToken);
            }
            after = rows[^1].Id;
        }
        await using (var owner = await schemaSource.OpenConnectionAsync(cancellationToken))
        {
            var valid = await owner.ExecuteScalarAsync<bool?>(new CommandDefinition(
                "SELECT i.indisvalid FROM pg_index i WHERE i.indexrelid = to_regclass('ix_kn_chunks_search_vector')",
                cancellationToken: cancellationToken));
            if (valid == false)
            {
                await using var drop = new NpgsqlCommand("DROP INDEX CONCURRENTLY IF EXISTS ix_kn_chunks_search_vector", owner) { CommandTimeout = 0 };
                await drop.ExecuteNonQueryAsync(cancellationToken);
            }
            if (valid != true)
            {
                await using var create = new NpgsqlCommand(
                    "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_kn_chunks_search_vector ON kn_chunks USING gin (search_vector)", owner) { CommandTimeout = 0 };
                await create.ExecuteNonQueryAsync(cancellationToken);
            }
            try
            {
                // Term statistics of the new column for the planner's estimates (TermRowsAsync); autovacuum would follow later.
                await using var analyze = new NpgsqlCommand("ANALYZE kn_chunks", owner) { CommandTimeout = 0 };
                await analyze.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (PostgresException)
            {
                // Optional: autovacuum analyzes the table as well.
            }
            await owner.ExecuteAsync(new CommandDefinition(
                "INSERT INTO kn_meta(key, value) VALUES ('search_vector_backfill', 'done') ON CONFLICT (key) DO UPDATE SET value = excluded.value",
                cancellationToken: cancellationToken));
        }
        searchVectorsReady = true;
    }

    /// <summary>Candidate list size of the HNSW scan (<c>hnsw.ef_search</c>, at least the requested limit).</summary>
    internal static int HnswEfSearch { get; set; } = 400;

    public async Task<IReadOnlyList<ChunkScore>> VectorSearchAsync(VectorSearchRequest request, CancellationToken cancellationToken)
    {
        if (request.Filter.ProjectIds.Count == 0 || request.Vector.Length == 0) return [];
        var limit = Math.Clamp(request.Limit, 1, 2000);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        if (await UseVectorIndexAsync(connection, request.ModelKey, request.Vector.Length, cancellationToken))
        {
            await using var tx = await connection.BeginTransactionAsync(cancellationToken);
            await TrySetLocalAsync(connection, tx, "hnsw.ef_search", Math.Clamp(Math.Max(HnswEfSearch, limit), 1, 1000).ToString(CultureInfo.InvariantCulture), cancellationToken);
            await TrySetLocalAsync(connection, tx, "hnsw.iterative_scan", "relaxed_order", cancellationToken);
            List<ChunkScore> approximate;
            await using (var command = CreateVectorSearchCommand(connection, tx, request, limit, approximate: true))
                approximate = await ReadScoresAsync(command, cancellationToken);
            await tx.CommitAsync(cancellationToken);
            // Very selective filters can exhaust the index scan; fall back to the exact search then.
            if (approximate.Count >= limit)
            {
                Interlocked.Increment(ref approximateSearches);
                return Sorted(approximate, limit);
            }
        }
        await using (var command = CreateVectorSearchCommand(connection, null, request, limit, approximate: false))
            return Sorted(await ReadScoresAsync(command, cancellationToken), limit);
    }

    /// <summary>
    /// Filter-aware cosine search. Exact: all vectors of the model with matching dimensions in the filtered chunks.
    /// Approximate: identical, but ordered by the indexed cast expression so the per-model HNSW index can drive the scan.
    /// </summary>
    internal static NpgsqlCommand CreateVectorSearchCommand(NpgsqlConnection connection, NpgsqlTransaction? tx, VectorSearchRequest request, int limit, bool approximate)
    {
        var dimensions = request.Vector.Length;
        var command = new NpgsqlCommand { Connection = connection, Transaction = tx };
        // Model key and dimensions are literals in the approximate query so the partial index predicate is provably implied.
        var distance = approximate ? $"(e.embedding::vector({dimensions.ToString(CultureInfo.InvariantCulture)}) <=> @vector)" : "(e.embedding <=> @vector)";
        var sql = new StringBuilder($"""
            SELECT c.id, c.document_id, 1 - {distance} AS score
            FROM kn_embeddings e
            JOIN kn_chunks c ON c.text_hash = e.text_hash
            JOIN kn_documents d ON d.id = c.document_id
            """);
        if (approximate)
        {
            sql.Append(CultureInfo.InvariantCulture, $" WHERE e.model_key = {Literal(request.ModelKey)} AND e.dimensions = {dimensions}");
        }
        else
        {
            sql.Append(" WHERE e.model_key = @model AND vector_dims(e.embedding) = @dimensions");
            Add(command, "model", request.ModelKey);
            Add(command, "dimensions", dimensions);
        }
        command.Parameters.Add(new NpgsqlParameter("vector", new Vector(request.Vector)));
        AppendFilter(sql, command, request.Filter);
        sql.Append(approximate ? $" ORDER BY {distance} LIMIT @limit" : $" ORDER BY {distance}, c.id LIMIT @limit");
        Add(command, "limit", limit);
        command.CommandText = sql.ToString();
        return command;
    }

    private static async Task<List<ChunkScore>> ReadScoresAsync(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        var results = new List<ChunkScore>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var score = reader.GetDouble(2);
            results.Add(new ChunkScore(reader.GetInt64(0), reader.GetInt64(1), double.IsNaN(score) ? 0 : score));
        }
        return results;
    }

    private static List<ChunkScore> Sorted(List<ChunkScore> results, int limit) =>
        results.OrderByDescending(r => r.Score).ThenBy(r => r.ChunkId).Take(limit).ToList();

    public async Task<IReadOnlyList<ChunkRecord>> GetChunksAsync(IReadOnlyCollection<long> chunkIds, CancellationToken cancellationToken)
    {
        if (chunkIds.Count == 0) return [];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<KnowledgeRows.ChunkRow>(new CommandDefinition(
            $"SELECT {ChunkColumns} FROM kn_chunks WHERE id = ANY(@chunkIds)", new { chunkIds = chunkIds.ToArray() }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    public async Task<IReadOnlyList<ChunkRecord>> GetDocumentChunksAsync(long documentId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<KnowledgeRows.ChunkRow>(new CommandDefinition(
            $"SELECT {ChunkColumns} FROM kn_chunks WHERE document_id = @documentId ORDER BY ordinal", new { documentId }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    /// <summary>A page of a document's chunks in order (ids grow with the ordinal within a document; the first chunk of a line by binary search).</summary>
    public async Task<IReadOnlyList<ChunkRecord>> GetDocumentChunkPageAsync(long documentId, int fromLine, long afterChunkId, int limit, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        long startId;
        if (afterChunkId > 0) startId = afterChunkId + 1;
        else
        {
            var range = await connection.QuerySingleAsync<(long? Low, long? High)>(new CommandDefinition(
                "SELECT MIN(id), MAX(id) FROM kn_chunks WHERE document_id = @documentId", new { documentId }, cancellationToken: cancellationToken));
            if (range.Low is not { } low || range.High is not { } high) return [];
            while (low < high)
            {
                var middle = low + (high - low) / 2;
                var probe = await connection.QueryFirstOrDefaultAsync<(long Id, int EndLine)?>(new CommandDefinition(
                    "SELECT id, end_line FROM kn_chunks WHERE document_id = @documentId AND id >= @middle ORDER BY id LIMIT 1",
                    new { documentId, middle }, cancellationToken: cancellationToken));
                if (probe is not { } found) break;
                if (found.EndLine >= fromLine) high = found.Id;
                else low = found.Id + 1;
            }
            startId = low;
        }
        var rows = await connection.QueryAsync<KnowledgeRows.ChunkRow>(new CommandDefinition(
            $"SELECT {ChunkColumns} FROM kn_chunks WHERE document_id = @documentId AND id >= @startId ORDER BY id LIMIT @limit",
            new { documentId, startId, limit = Math.Clamp(limit, 1, 10_000) }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    public async Task<DocumentRecord?> GetDocumentAsync(long documentId, bool includeContent, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<KnowledgeRows.DocumentRow>(new CommandDefinition(
            $"SELECT {DocumentColumns}{(includeContent ? ", d.content AS Content" : "")} FROM kn_documents d WHERE d.id = @documentId",
            new { documentId }, cancellationToken: cancellationToken));
        return row?.ToRecord();
    }

    public async Task<IReadOnlyList<DocumentRecord>> GetDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0) return [];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<KnowledgeRows.DocumentRow>(new CommandDefinition(
            $"SELECT {DocumentColumns} FROM kn_documents d WHERE d.id = ANY(@documentIds)", new { documentIds = documentIds.ToArray() },
            cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    public async Task<DocumentRecord?> FindDocumentByPathAsync(string projectId, string path, bool includeContent, CancellationToken cancellationToken)
    {
        // Accept "source/relative/path" or a plain relative path (if unique within the project). Two lookups on the (project, path) index:
        // an OR of both forms made the database read every document of the project (seconds on a large one with a cold cache).
        var slash = path.IndexOf('/', StringComparison.Ordinal);
        var (source, rest) = slash > 0 ? (path[..slash], path[(slash + 1)..]) : ((string?)null, (string?)null);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = (await connection.QueryAsync<KnowledgeRows.DocumentRow>(new CommandDefinition(
            $"""
            SELECT {DocumentColumns}{(includeContent ? ", d.content AS Content" : "")} FROM kn_documents d
            WHERE d.project_id = @projectId AND d.path = @path
            UNION ALL
            SELECT {DocumentColumns}{(includeContent ? ", d.content AS Content" : "")} FROM kn_documents d
            WHERE d.project_id = @projectId AND d.path = @rest AND d.source_name = @source
            LIMIT 2
            """, new { projectId, path, source, rest }, cancellationToken: cancellationToken))).ToList();
        return rows.Count == 1 ? rows[0].ToRecord() : rows.FirstOrDefault(r => r.SourceName + "/" + r.Path == path)?.ToRecord();
    }

    public async Task<IReadOnlyList<DocumentRecord>> ListDocumentsAsync(DocumentListQuery query, CancellationToken cancellationToken)
    {
        if (query.ProjectIds.Count == 0) return [];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand { Connection = connection };
        var sql = new StringBuilder($"SELECT {DocumentColumns} FROM kn_documents d WHERE d.project_id = ANY(@projects)");
        Add(command, "projects", query.ProjectIds.ToArray());
        if (query.SourceId is { } sourceId) { sql.Append(" AND d.source_id = @source"); Add(command, "source", sourceId.ToString()); }
        if (query.PathPrefix is not null) { sql.Append(@" AND d.path ILIKE @path ESCAPE '\'"); Add(command, "path", EscapeLike(query.PathPrefix) + "%"); }
        if (query.Kind is not null) { sql.Append(" AND d.kind = @kind"); Add(command, "kind", query.Kind); }
        sql.Append(" ORDER BY d.project_id, d.source_name, d.path LIMIT @limit OFFSET @offset");
        Add(command, "limit", Math.Max(0, query.Limit));
        Add(command, "offset", Math.Max(0, query.Offset));
        command.CommandText = sql.ToString();
        return (await ReadAsync<KnowledgeRows.DocumentRow>(command, cancellationToken)).Select(r => r.ToRecord()).ToList();
    }

    public async Task<IReadOnlyList<EntityRecord>> FindEntitiesAsync(EntityQuery query, CancellationToken cancellationToken)
    {
        if (query.ProjectIds.Count == 0) return [];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var ranked = query.RankByName && (!string.IsNullOrEmpty(query.ExactName) || !string.IsNullOrEmpty(query.NameContains)) && query.Keys is not { Count: > 0 }
                     && query.DocumentId is null && query.ContainerKey is null && query.Evidence is not { IsEmpty: false };
        if (ranked) return await FindRankedAsync(connection, query, cancellationToken);
        await using var command = new NpgsqlCommand { Connection = connection };
        var sql = new StringBuilder($"SELECT {EntityColumns} FROM kn_entities e JOIN kn_documents d ON d.id = e.document_id WHERE e.project_id = ANY(@projects)");
        Add(command, "projects", query.ProjectIds.ToArray());
        if (query.Keys is { Count: > 0 }) { sql.Append(" AND e.key = ANY(@keys)"); Add(command, "keys", query.Keys.ToArray()); }
        if (query.Kinds is { Count: > 0 }) { sql.Append(" AND e.kind = ANY(@kinds)"); Add(command, "kinds", query.Kinds.ToArray()); }
        if (!string.IsNullOrEmpty(query.ExactName)) { sql.Append(" AND e.name_lower = @exact"); Add(command, "exact", query.ExactName.ToLowerInvariant()); }
        if (!string.IsNullOrEmpty(query.NameContains))
        {
            // SQLite LIKE is case-insensitive; ILIKE keeps the key match case-insensitive here as well. A name-only match can use the
            // trigram index of knowledge schema version 4 (when pg_trgm is available).
            sql.Append(query.NameContainsMatchesKeys
                ? @" AND (e.name_lower LIKE @contains ESCAPE '\' OR e.key ILIKE @contains ESCAPE '\')"
                : @" AND e.name_lower LIKE @contains ESCAPE '\'");
            Add(command, "contains", "%" + EscapeLike(query.NameContains.ToLowerInvariant()) + "%");
        }
        if (query.DocumentId is { } documentId) { sql.Append(" AND e.document_id = @document"); Add(command, "document", documentId); }
        if (query.ContainerKey is { } container) { sql.Append(" AND e.container_key = @container"); Add(command, "container", container); }
        AppendEvidence(sql, command, query.Evidence);
        sql.Append(" ORDER BY e.certainty, e.key, e.id LIMIT @limit OFFSET @offset");
        Add(command, "limit", Math.Clamp(query.Limit, 1, 20000));
        Add(command, "offset", Math.Max(0, query.Offset));
        command.CommandText = sql.ToString();
        return (await ReadAsync<KnowledgeRows.EntityRow>(command, cancellationToken)).Select(r => r.ToRecord()).ToList();
    }

    /// <summary>
    /// <see cref="EntityQuery.RankByName"/> (the same order as the SQLite store): the page of ids in rank order (name match, definitions
    /// before members, shorter names, certainty), then the rows of that page with their documents.
    /// </summary>
    private static async Task<IReadOnlyList<EntityRecord>> FindRankedAsync(NpgsqlConnection connection, EntityQuery query, CancellationToken cancellationToken)
    {
        var exact = !string.IsNullOrEmpty(query.ExactName);
        var term = (exact ? query.ExactName! : query.NameContains!).ToLowerInvariant();
        var ids = new List<long>();
        await using (var command = new NpgsqlCommand { Connection = connection })
        {
            Add(command, "projects", query.ProjectIds.ToArray());
            Add(command, "term", term);
            var kinds = "";
            if (query.Kinds is { Count: > 0 }) { kinds = " AND e.kind = ANY(@kinds)"; Add(command, "kinds", query.Kinds.ToArray()); }
            var kindTier = EntityNameRanking.KindTierSql("e.kind");
            string sql;
            if (exact)
            {
                sql = $"SELECT e.id, 0 AS tier, {kindTier} AS kt, length(e.name_lower) AS len, e.certainty FROM kn_entities e " +
                      $"WHERE e.name_lower = @term AND e.project_id = ANY(@projects){kinds}";
            }
            else
            {
                Add(command, "contains", "%" + EscapeLike(term) + "%");
                sql = "SELECT e.id, CASE WHEN e.name_lower = @term THEN 0 WHEN left(e.name_lower, length(@term)) = @term THEN 1 ELSE 2 END AS tier, " +
                      $"{kindTier} AS kt, length(e.name_lower) AS len, e.certainty FROM kn_entities e " +
                      $@"WHERE e.name_lower LIKE @contains ESCAPE '\' AND e.project_id = ANY(@projects){kinds}";
                if (query.NameContainsMatchesKeys)
                    sql += $" UNION ALL SELECT e.id, 3, {kindTier}, length(e.name_lower), e.certainty FROM kn_entities e " +
                           $@"WHERE e.key ILIKE @contains ESCAPE '\' AND e.name_lower NOT LIKE @contains ESCAPE '\' AND e.project_id = ANY(@projects){kinds}";
            }
            command.CommandText = $"SELECT id FROM ({sql}) r ORDER BY tier, kt, len, certainty, id LIMIT @limit OFFSET @offset";
            Add(command, "limit", Math.Clamp(query.Limit, 1, 20000));
            Add(command, "offset", Math.Max(0, query.Offset));
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) ids.Add(reader.GetInt64(0));
        }
        if (ids.Count == 0) return [];
        await using var rows = new NpgsqlCommand($"SELECT {EntityColumns} FROM kn_entities e JOIN kn_documents d ON d.id = e.document_id WHERE e.id = ANY(@ids)", connection);
        Add(rows, "ids", ids.ToArray());
        var position = new Dictionary<long, int>(ids.Count);
        for (var i = 0; i < ids.Count; i++) position[ids[i]] = i;
        return (await ReadAsync<KnowledgeRows.EntityRow>(rows, cancellationToken)).Select(r => r.ToRecord()).OrderBy(r => position[r.Id]).ToList();
    }

    public async Task<IReadOnlyList<RelationRecord>> GetRelationsAsync(RelationQuery query, CancellationToken cancellationToken)
    {
        if (query.ProjectIds.Count == 0 || query.Keys.Count == 0) return [];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand { Connection = connection };
        var conditions = query.Direction switch
        {
            RelationDirection.Outgoing => "r.from_key = ANY(@keys)",
            RelationDirection.Incoming => "COALESCE(r.resolved_key, r.to_key) = ANY(@keys)",
            _ => "(r.from_key = ANY(@keys) OR COALESCE(r.resolved_key, r.to_key) = ANY(@keys))",
        };
        var sql = new StringBuilder($"SELECT {RelationColumns} FROM kn_relations r JOIN kn_documents d ON d.id = r.document_id WHERE {conditions} AND r.project_id = ANY(@projects) AND r.certainty <= @certainty AND r.resolution <> 'target-missing'");
        Add(command, "keys", query.Keys.ToArray());
        Add(command, "projects", query.ProjectIds.ToArray());
        Add(command, "certainty", (int)query.MaxCertainty);
        if (query.Kinds is { Count: > 0 }) { sql.Append(" AND r.kind = ANY(@kinds)"); Add(command, "kinds", query.Kinds.ToArray()); }
        AppendEvidence(sql, command, query.Evidence);
        sql.Append(" ORDER BY r.id LIMIT @limit");
        Add(command, "limit", Math.Clamp(query.Limit, 1, 50000));
        command.CommandText = sql.ToString();
        return (await ReadAsync<KnowledgeRows.RelationRow>(command, cancellationToken)).Select(r => r.ToRecord()).ToList();
    }

    public async Task<IReadOnlyList<RelationRecord>> GetCrossProjectRelationsAsync(CrossProjectRelationQuery query, CancellationToken cancellationToken)
    {
        if (query.ProjectIds.Count == 0) return [];
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var command = new NpgsqlCommand { Connection = connection };
        var sql = new StringBuilder($"SELECT {RelationColumns} FROM kn_relations r JOIN kn_documents d ON d.id = r.document_id " +
            "WHERE r.project_id = ANY(@projects) AND r.resolved_project_id IS NOT NULL AND r.resolved_project_id <> r.project_id AND (r.kind <> 'contains' OR r.target_project_id IS NOT NULL) AND r.certainty <= @certainty");
        Add(command, "projects", query.ProjectIds.ToArray());
        Add(command, "certainty", (int)query.MaxCertainty);
        if (query.TargetProjectIds is { Count: > 0 }) { sql.Append(" AND r.resolved_project_id = ANY(@targets)"); Add(command, "targets", query.TargetProjectIds.ToArray()); }
        if (query.Kinds is { Count: > 0 }) { sql.Append(" AND r.kind = ANY(@kinds)"); Add(command, "kinds", query.Kinds.ToArray()); }
        AppendEvidence(sql, command, query.Evidence);
        sql.Append(" ORDER BY r.id LIMIT @limit");
        Add(command, "limit", Math.Clamp(query.Limit, 1, 50000));
        command.CommandText = sql.ToString();
        return (await ReadAsync<KnowledgeRows.RelationRow>(command, cancellationToken)).Select(r => r.ToRecord()).ToList();
    }

    public async Task<IReadOnlyList<SectionRecord>> GetSectionsAsync(string projectId, long? documentId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<KnowledgeRows.SectionRow>(new CommandDefinition($"""
            SELECT s.id AS Id, s.document_id AS DocumentId, s.project_id AS ProjectId, s.source_id AS SourceId, d.source_name || '/' || d.path AS DocumentPath,
                   d.title AS DocumentTitle, s.numbering AS Numbering, s.title AS Title, s.level AS Level, s.start_line AS StartLine, s.end_line AS EndLine
            FROM kn_sections s JOIN kn_documents d ON d.id = s.document_id
            WHERE s.project_id = @projectId{(documentId is null ? "" : " AND s.document_id = @documentId")}
            ORDER BY d.source_name, d.path, s.start_line
            LIMIT 200000
            """, new { projectId, documentId }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    public async Task<IReadOnlyDictionary<string, long>> GetDocumentCountsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        var counts = projectIds.Distinct(StringComparer.Ordinal).ToDictionary(id => id, _ => 0L, StringComparer.Ordinal);
        if (counts.Count == 0) return counts;
        await using var connection = await this.dataSource.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(string ProjectId, long Count)>(new CommandDefinition("""
            SELECT project_id, COUNT(*) FROM kn_documents WHERE project_id = ANY(@ids) GROUP BY project_id
            """, new { ids = counts.Keys.ToArray() }, cancellationToken: cancellationToken));
        foreach (var (id, count) in rows) counts[id] = count;
        return counts;
    }

    /// <summary>
    /// Project statistics (dashboard, project list and page, reports, monitoring): nine aggregate queries over the project's
    /// tables (about 120 ms on 70,000 chunks), cached per project until the knowledge changes — the generation counter and the
    /// newest embedding id (embedding writes do not bump the generation), plus writes of this process (pruned embeddings) — or
    /// for at most <see cref="StatisticsMaxAge"/>. Same contract as the SQLite store's cache.
    /// </summary>
    public async Task<IReadOnlyList<ProjectKnowledgeStatistics>> GetStatisticsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Count == 0) return [];
        var ids = projectIds.Distinct(StringComparer.Ordinal).ToList();
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var version = await ReadStatisticsVersionAsync(connection, cancellationToken);
        if (TryGetCachedStatistics(ids, version) is { } hit) return projectIds.Select(p => hit[p]).ToList();
        await statisticsGate.WaitAsync(cancellationToken);
        try
        {
            version = await ReadStatisticsVersionAsync(connection, cancellationToken);
            if (TryGetCachedStatistics(ids, version) is { } waited) return projectIds.Select(p => waited[p]).ToList();
            // Counted after the version was read: a concurrent write changes the version, so the next call recomputes.
            var computed = await ComputeStatisticsAsync(connection, ids, cancellationToken);
            var now = Environment.TickCount64;
            foreach (var item in computed) statistics[item.ProjectId] = new CachedStatistics(version, now, item);
            var byId = computed.ToDictionary(c => c.ProjectId, StringComparer.Ordinal);
            return projectIds.Select(p => byId[p]).ToList();
        }
        finally
        {
            statisticsGate.Release();
        }
    }

    /// <summary>Longest time cached statistics are served without recomputing (bounds staleness after writes of other processes that bump no version).</summary>
    internal static readonly TimeSpan StatisticsMaxAge = TimeSpan.FromMinutes(5);

    private readonly ConcurrentDictionary<string, CachedStatistics> statistics = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim statisticsGate = new(1, 1);
    private int statisticsComputations;
    private long localWrites;

    /// <summary>Statistics computed so far (tests).</summary>
    internal int StatisticsComputations => Volatile.Read(ref statisticsComputations);

    private sealed record StatisticsVersion(long Generation, long NewestEmbedding, long LocalWrites);

    private sealed record CachedStatistics(StatisticsVersion Version, long ComputedAt, ProjectKnowledgeStatistics Value);

    private async Task<StatisticsVersion> ReadStatisticsVersionAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var writes = Interlocked.Read(ref localWrites);
        var (generation, embedding) = await connection.QuerySingleAsync<(string? Generation, long Embedding)>(new CommandDefinition(
            "SELECT (SELECT value FROM kn_meta WHERE key = 'generation'), COALESCE((SELECT MAX(id) FROM kn_embeddings), 0)",
            cancellationToken: cancellationToken));
        return new StatisticsVersion(long.TryParse(generation, CultureInfo.InvariantCulture, out var g) ? g : 0, embedding, writes);
    }

    private Dictionary<string, ProjectKnowledgeStatistics>? TryGetCachedStatistics(IReadOnlyList<string> ids, StatisticsVersion version)
    {
        var now = Environment.TickCount64;
        var result = new Dictionary<string, ProjectKnowledgeStatistics>(ids.Count, StringComparer.Ordinal);
        foreach (var id in ids)
        {
            if (!statistics.TryGetValue(id, out var cached) || cached.Version != version || now - cached.ComputedAt > (long)StatisticsMaxAge.TotalMilliseconds) return null;
            result[id] = cached.Value;
        }
        return result;
    }

    private async Task<List<ProjectKnowledgeStatistics>> ComputeStatisticsAsync(NpgsqlConnection connection, IReadOnlyList<string> projectIds,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref statisticsComputations);
        var args = new { projectIds = projectIds.ToArray() };
        async Task<ILookup<string, CountByKey>> Grouped(string sql) =>
            (await connection.QueryAsync<(string ProjectId, string Key, long Count)>(new CommandDefinition(sql, args, cancellationToken: cancellationToken)))
            .ToLookup(r => r.ProjectId, r => new CountByKey(r.Key, r.Count));
        async Task<Dictionary<string, long>> Counts(string sql) =>
            (await connection.QueryAsync<(string ProjectId, long Count)>(new CommandDefinition(sql, args, cancellationToken: cancellationToken)))
            .ToDictionary(r => r.ProjectId, r => r.Count);

        var docsByKind = await Grouped("SELECT project_id, kind, COUNT(*) FROM kn_documents WHERE project_id = ANY(@projectIds) GROUP BY project_id, kind");
        var entitiesByKind = await Grouped("SELECT project_id, kind, COUNT(*) FROM kn_entities WHERE project_id = ANY(@projectIds) GROUP BY project_id, kind");
        var relationsByCertainty = await Grouped("SELECT project_id, certainty::text, COUNT(*) FROM kn_relations WHERE project_id = ANY(@projectIds) AND kind <> 'contains' GROUP BY project_id, certainty");
        var embeddingsByModel = await Grouped("""
            SELECT c.project_id, e.model_key, COUNT(*) FROM kn_chunks c JOIN kn_embeddings e ON e.text_hash = c.text_hash
            WHERE c.project_id = ANY(@projectIds) GROUP BY c.project_id, e.model_key
            """);
        var chunks = await Counts("SELECT project_id, COUNT(*) FROM kn_chunks WHERE project_id = ANY(@projectIds) GROUP BY project_id");
        var sections = await Counts("SELECT project_id, COUNT(*) FROM kn_sections WHERE project_id = ANY(@projectIds) GROUP BY project_id");
        var unresolved = await Counts("SELECT project_id, COUNT(*) FROM kn_relations WHERE project_id = ANY(@projectIds) AND resolution IN ('unresolved','ambiguous') GROUP BY project_id");
        var bytes = await Counts("SELECT project_id, COALESCE(SUM(size_bytes), 0)::bigint FROM kn_documents WHERE project_id = ANY(@projectIds) GROUP BY project_id");
        var last = (await connection.QueryAsync<(string ProjectId, long At)>(new CommandDefinition(
            "SELECT project_id, MAX(indexed_at) FROM kn_documents WHERE project_id = ANY(@projectIds) GROUP BY project_id", args, cancellationToken: cancellationToken)))
            .ToDictionary(r => r.ProjectId, r => r.At);
        return projectIds.Select(p =>
        {
            var byCertainty = relationsByCertainty[p].Select(c => new CountByKey(((Certainty)int.Parse(c.Key, CultureInfo.InvariantCulture)).ToWire(), c.Count)).ToList();
            var embeddings = embeddingsByModel[p].ToList();
            return new ProjectKnowledgeStatistics
            {
                ProjectId = p,
                Documents = docsByKind[p].Sum(c => c.Count),
                Chunks = chunks.GetValueOrDefault(p),
                Entities = entitiesByKind[p].Sum(c => c.Count),
                Relations = byCertainty.Sum(c => c.Count),
                UnresolvedRelations = unresolved.GetValueOrDefault(p),
                Sections = sections.GetValueOrDefault(p),
                EmbeddedChunks = embeddings.Count == 0 ? 0 : embeddings.Max(e => e.Count),
                ContentBytes = bytes.GetValueOrDefault(p),
                DocumentsByKind = docsByKind[p].OrderByDescending(c => c.Count).ToList(),
                EntitiesByKind = entitiesByKind[p].OrderByDescending(c => c.Count).ToList(),
                RelationsByCertainty = byCertainty,
                EmbeddingsByModel = embeddings,
                LastIndexedAt = last.TryGetValue(p, out var at) ? KnowledgeRows.FromUnixMs(at) : null,
            };
        }).ToList();
    }

    public async Task<StorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var info = await connection.QuerySingleAsync<(long Size, string Version, string? Vector)>(new CommandDefinition("""
            SELECT pg_database_size(current_database()), current_setting('server_version'),
                   (SELECT extversion FROM pg_extension WHERE extname = 'vector')
            """, cancellationToken: cancellationToken));
        return new StorageInfo("PostgreSQL", info.Size,
            $"PostgreSQL {info.Version} database '{database}' on {host} (pgvector {info.Vector ?? "not installed"}, tsvector full-text search, exact + HNSW vector search)");
    }

    public async Task<long> GetGenerationAsync(CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var value = await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT value FROM kn_meta WHERE key = 'generation'", cancellationToken: cancellationToken));
        return long.TryParse(value, CultureInfo.InvariantCulture, out var g) ? g : 0;
    }

    // ------------------------------------------------------------------ vector indexes

    /// <summary>Name of the per-model HNSW index: hash of the model key plus the indexed dimension count.</summary>
    internal static string VectorIndexName(string modelKey, int dimensions) =>
        VectorIndexPrefix(modelKey) + dimensions.ToString(CultureInfo.InvariantCulture);

    private static string VectorIndexPrefix(string modelKey) =>
        "ix_kn_emb_" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(modelKey)))[..8] + "_";

    [GeneratedRegex("^ix_kn_emb_[0-9a-f]{8}_[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex VectorIndexNamePattern();

    /// <summary>
    /// Creates <c>CREATE INDEX … USING hnsw ((embedding::vector(n)) vector_cosine_ops) WHERE model_key = … AND dimensions = n</c> once per
    /// model and dimension. Failures (missing privileges, old pgvector, concurrent creation) are ignored: exact search keeps working.
    /// </summary>
    private async Task EnsureVectorIndexAsync(string modelKey, int dimensions, CancellationToken cancellationToken)
    {
        if (dimensions <= 0 || dimensions > MaxIndexedDimensions) return;
        var name = VectorIndexName(modelKey, dimensions);
        if (ensuredIndexes.ContainsKey(name)) return;
        await using var connection = await schemaSource.OpenConnectionAsync(cancellationToken);
        try
        {
            var exists = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("SELECT to_regclass(@name::text) IS NOT NULL", new { name },
                cancellationToken: cancellationToken));
            if (!exists)
            {
                var dims = dimensions.ToString(CultureInfo.InvariantCulture);
                await using var command = new NpgsqlCommand(
                    $"CREATE INDEX IF NOT EXISTS {name} ON kn_embeddings USING hnsw ((embedding::vector({dims})) vector_cosine_ops) " +
                    $"WHERE model_key = {Literal(modelKey)} AND dimensions = {dims}", connection) { CommandTimeout = 0 };
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
        }
        catch (PostgresException)
        {
            // Optional optimization only.
        }
        ensuredIndexes.TryAdd(name, 0);
        modelStats.TryRemove((modelKey, dimensions), out _);
    }

    private async Task<bool> UseVectorIndexAsync(NpgsqlConnection connection, string modelKey, int dimensions, CancellationToken cancellationToken)
    {
        if (dimensions > MaxIndexedDimensions) return false;
        var key = (modelKey, dimensions);
        var now = Environment.TickCount64;
        if (!modelStats.TryGetValue(key, out var stats) || stats.ExpiresAt < now)
        {
            // Counting stops above the threshold, so the check stays cheap for large corpora. Only a valid index is used: one that is being built
            // concurrently (or whose build failed) is invalid, and searches stay exact until it is valid.
            var row = await connection.QuerySingleAsync<(long Count, bool IndexExists)>(new CommandDefinition("""
                SELECT (SELECT COUNT(*) FROM (SELECT 1 FROM kn_embeddings WHERE model_key = @modelKey AND dimensions = @dimensions LIMIT @cap) s),
                       COALESCE((SELECT i.indisvalid FROM pg_index i WHERE i.indexrelid = to_regclass(@name::text)), false)
                """, new { modelKey, dimensions, cap = (long)Math.Max(0, ApproximateSearchThreshold) + 1, name = VectorIndexName(modelKey, dimensions) },
                cancellationToken: cancellationToken));
            stats = new ModelStats(row.Count, row.IndexExists, now + ModelStatsTtlMs);
            modelStats[key] = stats;
        }
        return stats.IndexExists && stats.Count > ApproximateSearchThreshold;
    }

    // ------------------------------------------------------------------ deferred vector index (IVectorIndexMaintenance)

    private static string VectorStateKey(string indexName) => "vector-index:" + indexName;
    private readonly ConcurrentDictionary<string, bool> deferred = new(StringComparer.Ordinal);

    /// <summary>True while the model's index is deferred (bulk load); read once per index from kn_meta, then kept in memory.</summary>
    private async Task<bool> IsDeferredAsync(string modelKey, int dimensions, CancellationToken cancellationToken)
    {
        if (dimensions <= 0 || dimensions > MaxIndexedDimensions) return false;
        var name = VectorIndexName(modelKey, dimensions);
        if (deferred.TryGetValue(name, out var value)) return value;
        var state = await GetMetaAsync("", VectorStateKey(name), cancellationToken);
        value = state is VectorIndexStates.Deferred or VectorIndexStates.Building;
        deferred[name] = value;
        return value;
    }

    private async Task SetVectorStateAsync(string name, string state, CancellationToken cancellationToken)
    {
        await SetMetaAsync("", VectorStateKey(name), state, cancellationToken);
        deferred[name] = state is VectorIndexStates.Deferred or VectorIndexStates.Building;
    }

    private async Task<(bool Exists, bool Valid)> IndexStateAsync(NpgsqlConnection connection, string name, CancellationToken cancellationToken)
    {
        var row = await connection.QuerySingleAsync<(bool Exists, bool Valid)>(new CommandDefinition("""
            SELECT to_regclass(@name::text) IS NOT NULL,
                   COALESCE((SELECT i.indisvalid FROM pg_index i WHERE i.indexrelid = to_regclass(@name::text)), false)
            """, new { name }, cancellationToken: cancellationToken));
        return row;
    }

    public async Task<IReadOnlyList<VectorIndexStatus>> GetVectorIndexStatesAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var models = await connection.QueryAsync<(string ModelKey, int Dimensions, long Vectors)>(new CommandDefinition(
            "SELECT model_key, dimensions, COUNT(*) FROM kn_embeddings GROUP BY model_key, dimensions ORDER BY model_key, dimensions",
            commandTimeout: 0, cancellationToken: cancellationToken));
        var result = new List<VectorIndexStatus>();
        foreach (var (modelKey, dimensions, vectors) in models)
        {
            if (dimensions <= 0 || dimensions > MaxIndexedDimensions)
            {
                result.Add(new VectorIndexStatus(modelKey, dimensions, VectorIndexStates.None, vectors, "Exact search only (more than 2,000 dimensions)."));
                continue;
            }
            var name = VectorIndexName(modelKey, dimensions);
            var (exists, valid) = await IndexStateAsync(connection, name, cancellationToken);
            var recorded = await GetMetaAsync(projectId, VectorStateKey(name), cancellationToken);
            var state = exists && valid ? VectorIndexStates.Ready
                : exists ? VectorIndexStates.Building
                : recorded is VectorIndexStates.Deferred or VectorIndexStates.Building ? VectorIndexStates.Deferred
                : VectorIndexStates.None;
            result.Add(new VectorIndexStatus(modelKey, dimensions, state, vectors));
        }
        return result;
    }

    public async Task<string> BeginVectorBulkLoadAsync(string projectId, string modelKey, int dimensions, long expectedVectors, VectorIndexOptions options,
        CancellationToken cancellationToken)
    {
        if (dimensions <= 0 || dimensions > MaxIndexedDimensions) return VectorIndexStates.None;
        var name = VectorIndexName(modelKey, dimensions);
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        var (exists, valid) = await IndexStateAsync(connection, name, cancellationToken);
        if (exists && valid)
        {
            // Incremental: the existing index takes every new vector (correct and up to date at every moment).
            if (await IsDeferredAsync(modelKey, dimensions, cancellationToken)) await SetVectorStateAsync(name, VectorIndexStates.Ready, cancellationToken);
            return VectorIndexStates.Ready;
        }
        if (await IsDeferredAsync(modelKey, dimensions, cancellationToken)) return VectorIndexStates.Deferred;
        if (!options.Defer || expectedVectors < options.DeferMinVectors) return exists ? VectorIndexStates.Building : VectorIndexStates.None;
        // A large first load: build the index once at the end (a bulk build is far cheaper than maintaining the graph per insert); searches are
        // exact until then.
        await SetVectorStateAsync(name, VectorIndexStates.Deferred, cancellationToken);
        return VectorIndexStates.Deferred;
    }

    public async Task<VectorIndexStatus> CompleteVectorBulkLoadAsync(string projectId, string modelKey, int dimensions, VectorIndexOptions options,
        CancellationToken cancellationToken)
    {
        if (dimensions <= 0 || dimensions > MaxIndexedDimensions)
            return new VectorIndexStatus(modelKey, dimensions, VectorIndexStates.None, 0, "Exact search only (more than 2,000 dimensions).");
        var name = VectorIndexName(modelKey, dimensions);
        long vectors;
        await using (var connection = await dataSource.OpenConnectionAsync(cancellationToken))
        {
            vectors = await connection.ExecuteScalarAsync<long>(new CommandDefinition(
                "SELECT COUNT(*) FROM kn_embeddings WHERE model_key = @modelKey AND dimensions = @dimensions", new { modelKey, dimensions },
                commandTimeout: 0, cancellationToken: cancellationToken));
            var (exists, valid) = await IndexStateAsync(connection, name, cancellationToken);
            if (exists && valid)
            {
                if (await IsDeferredAsync(modelKey, dimensions, cancellationToken)) await SetVectorStateAsync(name, VectorIndexStates.Ready, cancellationToken);
                return new VectorIndexStatus(modelKey, dimensions, VectorIndexStates.Ready, vectors);
            }
            if (vectors == 0) return new VectorIndexStatus(modelKey, dimensions, VectorIndexStates.None, 0);
        }
        await SetVectorStateAsync(name, VectorIndexStates.Building, cancellationToken);
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        await using (var schema = await schemaSource.OpenConnectionAsync(cancellationToken))
        {
            try
            {
                // An invalid leftover of an interrupted concurrent build would satisfy IF NOT EXISTS: drop it first.
                var (exists, valid) = await IndexStateAsync(schema, name, cancellationToken);
                if (exists && !valid)
                {
                    await using var drop = new NpgsqlCommand($"DROP INDEX CONCURRENTLY IF EXISTS {name}", schema) { CommandTimeout = 0 };
                    await drop.ExecuteNonQueryAsync(cancellationToken);
                }
                await using (var memory = new NpgsqlCommand(
                    $"SET maintenance_work_mem = '{Math.Clamp(options.BuildMemoryMb, 64, 65_536).ToString(CultureInfo.InvariantCulture)}MB'", schema))
                {
                    try { await memory.ExecuteNonQueryAsync(cancellationToken); }
                    catch (PostgresException) { /* the server's limit applies */ }
                }
                var dims = dimensions.ToString(CultureInfo.InvariantCulture);
                // CONCURRENTLY: searches and writes go on while the graph is built (outside a transaction by necessity).
                await using var command = new NpgsqlCommand(
                    $"CREATE INDEX CONCURRENTLY IF NOT EXISTS {name} ON kn_embeddings USING hnsw ((embedding::vector({dims})) vector_cosine_ops) " +
                    $"WHERE model_key = {Literal(modelKey)} AND dimensions = {dims}", schema) { CommandTimeout = 0 };
                await command.ExecuteNonQueryAsync(cancellationToken);
                await using (var reset = new NpgsqlCommand("RESET maintenance_work_mem", schema)) await reset.ExecuteNonQueryAsync(CancellationToken.None);
            }
            catch (Exception ex) when (ex is PostgresException or OperationCanceledException)
            {
                // Leave no invalid index behind; the state stays deferred, so the next run builds it again. Exact search meanwhile.
                try
                {
                    await using var drop = new NpgsqlCommand($"DROP INDEX CONCURRENTLY IF EXISTS {name}", schema) { CommandTimeout = 0 };
                    await drop.ExecuteNonQueryAsync(CancellationToken.None);
                }
                catch (PostgresException) { }
                await SetVectorStateAsync(name, VectorIndexStates.Deferred, CancellationToken.None);
                modelStats.TryRemove((modelKey, dimensions), out _);
                if (ex is OperationCanceledException) throw;
                return new VectorIndexStatus(modelKey, dimensions, VectorIndexStates.Deferred, vectors, ex.Message);
            }
        }
        ensuredIndexes.TryAdd(name, 0);
        await SetVectorStateAsync(name, VectorIndexStates.Ready, cancellationToken);
        modelStats.TryRemove((modelKey, dimensions), out _);
        return new VectorIndexStatus(modelKey, dimensions, VectorIndexStates.Ready, vectors,
            $"Built in {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s.");
    }

    private async Task DropStaleVectorIndexesAsync(NpgsqlConnection connection, IReadOnlyCollection<string> activeModelKeys, CancellationToken cancellationToken)
    {
        var activePrefixes = activeModelKeys.Select(VectorIndexPrefix).ToList();
        var names = await connection.QueryAsync<string>(new CommandDefinition("""
            SELECT indexname FROM pg_indexes
            WHERE schemaname = current_schema() AND tablename = 'kn_embeddings' AND indexname LIKE 'ix\_kn\_emb\_%'
            """, cancellationToken: cancellationToken));
        foreach (var name in names)
        {
            if (!VectorIndexNamePattern().IsMatch(name) || activePrefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal))) continue;
            try
            {
                await using var command = new NpgsqlCommand($"DROP INDEX IF EXISTS {name}", connection);
                await command.ExecuteNonQueryAsync(cancellationToken);
            }
            catch (PostgresException)
            {
                // Not the owner or concurrently dropped: the empty partial index is harmless.
            }
            ensuredIndexes.TryRemove(name, out _);
        }
    }

    private static async Task TrySetLocalAsync(NpgsqlConnection connection, NpgsqlTransaction tx, string name, string value, CancellationToken cancellationToken)
    {
        // Older pgvector versions do not know every setting; a savepoint keeps the transaction usable.
        await tx.SaveAsync("ci_setting", cancellationToken);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("SELECT set_config(@name, @value, true)", new { name, value }, tx, cancellationToken: cancellationToken));
            await tx.ReleaseAsync("ci_setting", cancellationToken);
        }
        catch (PostgresException)
        {
            await tx.RollbackAsync("ci_setting", cancellationToken);
        }
    }

    private sealed record ModelStats(long Count, bool IndexExists, long ExpiresAt);

    // ------------------------------------------------------------------ helpers

    /// <summary>Runs a write transaction, retrying deadlocks and serialization failures (concurrent writers).</summary>
    private async Task<T> WriteAsync<T>(Func<NpgsqlConnection, NpgsqlTransaction, Task<T>> work, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
                await using var tx = await connection.BeginTransactionAsync(cancellationToken);
                var result = await work(connection, tx);
                await tx.CommitAsync(cancellationToken);
                return result;
            }
            catch (PostgresException ex) when (attempt < MaxWriteAttempts && ex.SqlState is PostgresErrorCodes.DeadlockDetected or PostgresErrorCodes.SerializationFailure)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50 * attempt), cancellationToken);
            }
        }
    }

    private static Task BumpGenerationAsync(NpgsqlConnection connection, NpgsqlTransaction tx, CancellationToken cancellationToken) =>
        connection.ExecuteAsync(new CommandDefinition("UPDATE kn_meta SET value = (value::bigint + 1)::text WHERE key = 'generation'",
            transaction: tx, cancellationToken: cancellationToken));

    private static async Task InsertChunksAsync(NpgsqlConnection connection, NpgsqlTransaction tx, long documentId, string projectId,
        IReadOnlyList<ChunkWrite> chunks, CancellationToken cancellationToken)
    {
        if (chunks.Count == 0) return;
        await using var command = new NpgsqlCommand("""
            INSERT INTO kn_chunks (document_id, project_id, ordinal, start_line, end_line, heading_path, text, search_text, text_hash, token_estimate,
                search_vector, search_tokens)
            SELECT @doc, @project, u.ordinal, u.start_line, u.end_line, u.heading_path, u.text, u.search_text, u.text_hash, u.token_estimate,
                u.search_vector::tsvector, u.search_tokens
            FROM unnest(@ordinals, @starts, @ends, @headings, @texts, @searches, @hashes, @tokens, @vectors, @lengths)
                AS u(ordinal, start_line, end_line, heading_path, text, search_text, text_hash, token_estimate, search_vector, search_tokens)
            """, connection, tx);
        var vectors = chunks.Select(c => PostgresFullText.BuildVector(Clean(c.SearchText))).ToList();
        Add(command, "doc", documentId);
        Add(command, "project", projectId);
        Add(command, "ordinals", chunks.Select(c => c.Ordinal).ToArray());
        Add(command, "starts", chunks.Select(c => c.StartLine).ToArray());
        Add(command, "ends", chunks.Select(c => c.EndLine).ToArray());
        Add(command, "headings", chunks.Select(c => CleanOrNull(c.HeadingPath)).ToArray());
        Add(command, "texts", chunks.Select(c => Clean(c.Text)).ToArray());
        Add(command, "searches", chunks.Select(c => Clean(c.SearchText)).ToArray());
        Add(command, "hashes", chunks.Select(c => c.TextHash).ToArray());
        Add(command, "tokens", chunks.Select(c => c.TokenEstimate).ToArray());
        Add(command, "vectors", vectors.Select(v => v.Vector).ToArray());
        Add(command, "lengths", vectors.Select(v => v.Tokens).ToArray());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertSectionsAsync(NpgsqlConnection connection, NpgsqlTransaction tx, long documentId, string projectId, string sourceId,
        IReadOnlyList<ExtractedSection> sections, CancellationToken cancellationToken)
    {
        if (sections.Count == 0) return;
        await using var command = new NpgsqlCommand("""
            INSERT INTO kn_sections (document_id, project_id, source_id, numbering, title, level, start_line, end_line)
            SELECT @doc, @project, @source, u.numbering, u.title, u.level, u.start_line, u.end_line
            FROM unnest(@numberings, @titles, @levels, @starts, @ends) AS u(numbering, title, level, start_line, end_line)
            """, connection, tx);
        Add(command, "doc", documentId);
        Add(command, "project", projectId);
        Add(command, "source", sourceId);
        Add(command, "numberings", sections.Select(s => s.Numbering).ToArray());
        Add(command, "titles", sections.Select(s => Clean(s.Title)).ToArray());
        Add(command, "levels", sections.Select(s => s.Level).ToArray());
        Add(command, "starts", sections.Select(s => s.StartLine).ToArray());
        Add(command, "ends", sections.Select(s => s.EndLine).ToArray());
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task InsertFactsAsync(NpgsqlConnection connection, NpgsqlTransaction tx, long documentId, string projectId, string origin,
        IReadOnlyList<ExtractedEntity> entities, IReadOnlyList<ExtractedRelation> relations, CancellationToken cancellationToken)
    {
        if (entities.Count > 0)
        {
            await using var command = new NpgsqlCommand("""
                INSERT INTO kn_entities (document_id, project_id, key, kind, name, name_lower, qualified_name, container_key, start_line, end_line,
                    certainty, signature, description, properties, origin)
                SELECT @doc, @project, u.key, u.kind, u.name, u.name_lower, u.qualified_name, u.container_key, u.start_line, u.end_line,
                    u.certainty, u.signature, u.description, u.properties, @origin
                FROM unnest(@keys, @kinds, @names, @lowers, @qualified, @containers, @starts, @ends, @certainties, @signatures, @descriptions, @properties)
                    AS u(key, kind, name, name_lower, qualified_name, container_key, start_line, end_line, certainty, signature, description, properties)
                """, connection, tx);
            Add(command, "doc", documentId);
            Add(command, "project", projectId);
            Add(command, "origin", origin);
            Add(command, "keys", entities.Select(e => e.Key).ToArray());
            Add(command, "kinds", entities.Select(e => e.Kind).ToArray());
            Add(command, "names", entities.Select(e => Clean(Truncate(e.Name, 500) ?? "")).ToArray());
            Add(command, "lowers", entities.Select(e => Clean(e.Name.ToLowerInvariant())).ToArray());
            Add(command, "qualified", entities.Select(e => CleanOrNull(Truncate(e.QualifiedName, 1000))).ToArray());
            Add(command, "containers", entities.Select(e => e.ContainerKey).ToArray());
            Add(command, "starts", entities.Select(e => e.StartLine).ToArray());
            Add(command, "ends", entities.Select(e => Math.Max(e.StartLine, e.EndLine)).ToArray());
            Add(command, "certainties", entities.Select(e => (int)e.Certainty).ToArray());
            Add(command, "signatures", entities.Select(e => CleanOrNull(Truncate(e.Signature, 2000))).ToArray());
            Add(command, "descriptions", entities.Select(e => CleanOrNull(Truncate(e.Description, 4000))).ToArray());
            Add(command, "properties", entities.Select(e => CleanOrNull(KnowledgeRows.SerializeProperties(e.Properties))).ToArray());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        if (relations.Count > 0)
        {
            await using var command = new NpgsqlCommand("""
                INSERT INTO kn_relations (document_id, project_id, from_key, to_key, kind, certainty, line, description, properties, origin, target_project_id)
                SELECT @doc, @project, u.from_key, u.to_key, u.kind, u.certainty, u.line, u.description, u.properties, @origin, u.target_project_id
                FROM unnest(@froms, @tos, @kinds, @certainties, @lines, @descriptions, @properties, @targetProjects)
                    AS u(from_key, to_key, kind, certainty, line, description, properties, target_project_id)
                """, connection, tx);
            Add(command, "doc", documentId);
            Add(command, "project", projectId);
            Add(command, "origin", origin);
            Add(command, "froms", relations.Select(r => r.FromKey).ToArray());
            Add(command, "tos", relations.Select(r => r.ToKey).ToArray());
            Add(command, "kinds", relations.Select(r => r.Kind).ToArray());
            Add(command, "certainties", relations.Select(r => (int)r.Certainty).ToArray());
            Add(command, "lines", relations.Select(r => r.Line).ToArray());
            Add(command, "descriptions", relations.Select(r => CleanOrNull(Truncate(r.Description, 2000))).ToArray());
            Add(command, "properties", relations.Select(r => CleanOrNull(KnowledgeRows.SerializeProperties(r.Properties))).ToArray());
            Add(command, "targetProjects", relations.Select(r => r.TargetProjectId).ToArray());
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static void AppendFilter(StringBuilder sql, NpgsqlCommand command, KnowledgeFilter filter)
    {
        sql.Append(" AND c.project_id = ANY(@fp)");
        Add(command, "fp", filter.ProjectIds.ToArray());
        if (filter.DocumentKinds is { Count: > 0 }) { sql.Append(" AND d.kind = ANY(@fk)"); Add(command, "fk", filter.DocumentKinds.ToArray()); }
        if (filter.SourceIds is { Count: > 0 }) { sql.Append(" AND d.source_id = ANY(@fs)"); Add(command, "fs", filter.SourceIds.Select(s => s.ToString()).ToArray()); }
        if (filter.Branch is not null) { sql.Append(" AND d.git_branch = @fbranch"); Add(command, "fbranch", filter.Branch); }
        if (filter.PathPrefix is not null)
        {
            // SQLite LIKE is case-insensitive (ASCII); ILIKE mirrors that.
            sql.Append(@" AND (d.path ILIKE @fpath ESCAPE '\' OR (d.source_name || '/' || d.path) ILIKE @fpath ESCAPE '\')");
            Add(command, "fpath", EscapeLike(filter.PathPrefix) + "%");
        }
        if (filter.Scope is { } scope) { sql.Append(" AND d.scope = @fscope"); Add(command, "fscope", scope.ToString()); }
        if (filter.CommittedOnly) sql.Append(" AND NOT d.uncommitted");
    }

    /// <summary>Restricts entity/relation rows by their evidence document (alias <c>d</c>).</summary>
    private static void AppendEvidence(StringBuilder sql, NpgsqlCommand command, EvidenceFilter? evidence)
    {
        if (evidence is null) return;
        if (evidence.Branch is not null) { sql.Append(" AND d.git_branch = @ebranch"); Add(command, "ebranch", evidence.Branch); }
        if (evidence.ApprovedOnly) { sql.Append(" AND d.scope = @escope"); Add(command, "escope", nameof(Core.Projects.KnowledgeScope.Approved)); }
        if (evidence.CommittedOnly) sql.Append(" AND NOT d.uncommitted");
    }

    private static void Add<T>(NpgsqlCommand command, string name, T value) => command.Parameters.Add(new NpgsqlParameter<T>(name, value));

    /// <summary>A SQL string literal (standard_conforming_strings): used where DDL or partial-index matching needs constants.</summary>
    internal static string Literal(string value) => "'" + value.Replace("\0", "", StringComparison.Ordinal).Replace("'", "''", StringComparison.Ordinal) + "'";

    private static string EscapeLike(string? value) =>
        (value ?? "").Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    /// <summary>PostgreSQL text cannot contain NUL characters (SQLite can); they are replaced, keeping offsets stable.</summary>
    private static string Clean(string value) => value.Contains('\0', StringComparison.Ordinal) ? value.Replace('\0', '�') : value;

    private static string? CleanOrNull(string? value) => value is null ? null : Clean(value);

    /// <summary>Truncates without splitting a surrogate pair (Npgsql rejects lone surrogates).</summary>
    private static string? Truncate(string? value, int max)
    {
        if (value is null || value.Length <= max) return value;
        var length = char.IsHighSurrogate(value[max - 1]) ? max - 1 : max;
        return value[..length];
    }

    private static async Task<List<T>> ReadAsync<T>(NpgsqlCommand command, CancellationToken cancellationToken)
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var parser = reader.GetRowParser<T>();
        var list = new List<T>();
        while (await reader.ReadAsync(cancellationToken)) list.Add(parser(reader));
        return list;
    }
}
