// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using Dapper;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Infrastructure.Sqlite;

/// <summary>
/// SQLite knowledge store: WAL journaling for concurrent readers, a single in-process writer, transactional
/// per-document updates, FTS5 (BM25) keyword search and exact in-process vector search.
/// </summary>
public sealed partial class SqliteKnowledgeStore : IKnowledgeStore, IKeywordCorpusScoring, ILeasedSqliteStore
{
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

    private readonly string connectionString;
    private readonly SemaphoreSlim writeGate = new(1, 1);
    private readonly SqliteVectorIndex vectors;

    /// <summary>The in-memory vector cache (tests, diagnostics).</summary>
    internal SqliteVectorIndex Vectors => vectors;
    private readonly GenerationCache<IReadOnlySet<string>> allowedHashes = new(capacity: 64);
    private readonly ConcurrentDictionary<string, CachedStatistics> statistics = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim statisticsGate = new(1, 1);
    // The statistics computations running now, by requested projects: callers join them, the last one to give up interrupts them.
    private readonly Dictionary<string, StatisticsFlight> statisticsFlights = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, CachedCount> pendingCounts = new(StringComparer.Ordinal);
    private readonly StrongBox<long> writeCounter;
    private int statisticsComputations;

    /// <summary>Writes per database (connection string) in this process: stores opened on the same file share the counter.</summary>
    private static readonly ConcurrentDictionary<string, StrongBox<long>> WriteCounters = new(StringComparer.Ordinal);

    internal static SqliteConnectionStringBuilder ConnectionSettings(string connectionString)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString) { ForeignKeys = true };
        if (builder.DefaultTimeout < 60) builder.DefaultTimeout = 60;
        return builder;
    }

    public SqliteKnowledgeStore(string connectionString)
    {
        var builder = ConnectionSettings(connectionString);
        this.connectionString = builder.ToString();
        builder.Pooling = false;
        this.unpooledConnectionString = builder.ToString();
        writeCounter = WriteCounters.GetOrAdd(this.connectionString, _ => new StrongBox<long>());
        // Vector loads use their own connection (they outlive cancelled queries); an in-memory database exists only per connection.
        var inMemory = string.IsNullOrEmpty(builder.DataSource) || builder.DataSource == ":memory:" || builder.Mode == SqliteOpenMode.Memory;
        vectors = new SqliteVectorIndex(open: inMemory ? null : OpenAsync);
        if (!string.IsNullOrEmpty(builder.DataSource) && builder.DataSource != ":memory:")
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(builder.DataSource));
            if (directory is not null) Directory.CreateDirectory(directory);
        }
    }

    /// <summary>
    /// Memory-mapped reads (bytes): pages are read straight from the OS page cache, which all pooled connections share,
    /// instead of being copied into each connection's private 2 MB page cache. On large indexes this makes FTS doclist
    /// and row lookups several times faster. SQLite clamps the value to its compile-time maximum; files larger than the
    /// mapping fall back to regular reads for the remainder. The database file is never truncated (no VACUUM), so the
    /// mapping is safe on Windows as well.
    /// </summary>
    internal const long MmapSizeBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>
    /// The write-ahead log is truncated to this size after a checkpoint has reset it. Without a limit it keeps its high-water
    /// mark: a long read transaction during a large indexing run (it blocks checkpoints) used to leave a WAL of 500 MB behind.
    /// </summary>
    internal const long WalSizeLimitBytes = 64L * 1024 * 1024;

    /// <summary>Native connections that already carry the session settings (pooled connections keep them).</summary>
    private static readonly ConditionalWeakTable<SQLitePCL.sqlite3, object> Configured = new();
    private static readonly object ConfiguredMarker = new();

    /// <summary>Set by <see cref="DisposeAsync"/>: work that outlives the store opens unpooled connections from then on.</summary>
    private volatile bool released;
    private readonly string unpooledConnectionString;
    private Func<bool>? hasLeases;

    void ILeasedSqliteStore.TrackLeases(Func<bool> hasLeases) => this.hasLeases = hasLeases;

    private bool CanPool => !this.released && (this.hasLeases?.Invoke() ?? true);

    public void ClearConnectionPool()
    {
        using var connection = new SqliteConnection(this.connectionString);
        SqliteConnection.ClearPool(connection);
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        // A vector refresh or a statistics computation that outlives its request may still open a connection after the store was closed
        // (before the file is moved or deleted): a pooled one would go back to a new pool and keep the file open for as long as the process runs.
        var pooled = this.CanPool;
        var connection = new SqliteConnection(pooled ? this.connectionString : this.unpooledConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            // A detached read can open just after the last lease drains the pool. Mark its handle to close on return.
            if (pooled && !this.CanPool) SqliteConnection.ClearPool(connection);
            // Federated reads open many pooled connections per request: apply the per-connection settings once per native handle.
            if (connection.Handle is { } handle && Configured.TryGetValue(handle, out _)) return connection;
            await using var pragma = connection.CreateCommand();
            pragma.CommandText = "PRAGMA busy_timeout=15000; PRAGMA synchronous=NORMAL; PRAGMA foreign_keys=ON; PRAGMA temp_store=MEMORY; " +
                $"PRAGMA mmap_size={MmapSizeBytes.ToString(CultureInfo.InvariantCulture)}; " +
                $"PRAGMA journal_size_limit={WalSizeLimitBytes.ToString(CultureInfo.InvariantCulture)};";
            await pragma.ExecuteNonQueryAsync(cancellationToken);
            if (connection.Handle is { } opened) Configured.AddOrUpdate(opened, ConfiguredMarker);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    /// <summary>Ends a write (taken with <c>writeGate</c>): counts it, so cached statistics of the database are recomputed.</summary>
    private void ReleaseWrite()
    {
        Interlocked.Increment(ref writeCounter.Value);
        writeGate.Release();
    }

    /// <summary>Releases pooled connections (the file can then be moved or deleted) and the in-memory vector snapshots.</summary>
    public ValueTask DisposeAsync()
    {
        released = true;
        vectors.Invalidate();
        statistics.Clear();
        pendingCounts.Clear();
        this.ClearConnectionPool();
        return ValueTask.CompletedTask;
    }

    /// <summary>The database file (null for in-memory databases).</summary>
    internal string? DatabaseFile
    {
        get
        {
            var source = new SqliteConnectionStringBuilder(connectionString).DataSource;
            return string.IsNullOrEmpty(source) || source == ":memory:" ? null : Path.GetFullPath(source);
        }
    }

    /// <summary>Creates the schema of a new database or checks/repairs a current one; never upgrades (see <see cref="EnsureSchemaAsync"/>).</summary>
    public Task InitializeAsync(CancellationToken cancellationToken) => EnsureSchemaAsync(KnowledgeSchemaPolicy.NoUpgrades, cancellationToken);

    public Task EnsureSchemaAsync(KnowledgeSchemaPolicy policy, CancellationToken cancellationToken) =>
        SchemaManager.EnsureAsync(connectionString, DatabaseFile, policy, cancellationToken);

    /// <summary>Applies version checks and upgrades (replaceable by tests).</summary>
    internal SqliteKnowledgeSchemaManager SchemaManager { get; set; } = SqliteKnowledgeSchemaManager.Default;

    // ------------------------------------------------------------------ writes

    public async Task<IReadOnlyList<StoredDocumentState>> GetDocumentStatesAsync(string projectId, Guid sourceId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<KnowledgeRows.StateRow>(new CommandDefinition("""
            SELECT id AS Id, path AS Path, content_hash AS ContentHash, size_bytes AS SizeBytes, modified_at AS ModifiedAt,
                   change_token AS ChangeToken, analyzer_fingerprint AS AnalyzerFingerprint, git_commit AS GitCommit, uncommitted AS Uncommitted
            FROM kn_documents WHERE project_id = @projectId AND source_id = @sourceId
            """, new { projectId, sourceId = sourceId.ToString() }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    public async Task<long> UpsertDocumentAsync(DocumentWrite document, CancellationToken cancellationToken) =>
        (await UpsertDocumentsAsync([document], cancellationToken))[0];

    /// <summary>
    /// Several documents in order in one transaction (the batched writer of the indexing pipeline): one commit, one generation bump and statements
    /// prepared once for the whole batch. Readers never see a half-written document (each batch is atomic).
    /// </summary>
    public async Task<IReadOnlyList<long>> UpsertDocumentsAsync(IReadOnlyList<DocumentWrite> documents, CancellationToken cancellationToken)
    {
        if (documents.Count == 0) return [];
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            var now = KnowledgeRows.ToUnixMs(DateTimeOffset.UtcNow);
            await using var inserts = new DocumentInserts(connection, tx);
            var ids = new List<long>(documents.Count);
            foreach (var document in documents) ids.Add(await UpsertInTransactionAsync(connection, tx, inserts, document, now, cancellationToken));
            await BumpGenerationAsync(connection, tx, cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return ids;
        }
        finally
        {
            ReleaseWrite();
        }
    }

    /// <summary>
    /// A streamed large file: the document row, sections and facts first (incomplete: empty content hash), then one transaction per chunk batch
    /// (the write lock is released between batches, so the embedding stage keeps storing vectors), then the content hash and a generation bump.
    /// </summary>
    public async Task<long> UpsertStreamedDocumentAsync(DocumentWrite document, IAsyncEnumerable<IReadOnlyList<ChunkWrite>> chunks, CancellationToken cancellationToken)
    {
        var id = (await UpsertDocumentsAsync([document.AsIncomplete()], cancellationToken))[0];
        await foreach (var batch in chunks.WithCancellation(cancellationToken))
        {
            if (batch.Count == 0) continue;
            await writeGate.WaitAsync(cancellationToken);
            try
            {
                await using var connection = await OpenAsync(cancellationToken);
                await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
                await using (var inserts = new DocumentInserts(connection, tx))
                {
                    foreach (var c in batch)
                        await Execute(inserts.Chunks, cancellationToken, id, document.ProjectId, c.Ordinal, c.StartLine, c.EndLine, c.HeadingPath, c.Text, c.SearchText,
                            c.TextHash, c.TokenEstimate);
                }
                await tx.CommitAsync(cancellationToken);
            }
            finally
            {
                ReleaseWrite();
            }
        }
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition("UPDATE kn_documents SET content_hash = @hash, analyzer_fingerprint = @fingerprint WHERE id = @id",
                new { hash = document.ContentHash, fingerprint = document.AnalyzerFingerprint, id }, tx, cancellationToken: cancellationToken));
            await BumpGenerationAsync(connection, tx, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
        return id;
    }

    /// <summary>The chunk, section and fact inserts of one write transaction, prepared once.</summary>
    private sealed class DocumentInserts(SqliteConnection connection, SqliteTransaction tx) : IAsyncDisposable
    {
        public SqliteCommand Chunks { get; } = Prepare(connection, tx, """
            INSERT INTO kn_chunks (document_id, project_id, ordinal, start_line, end_line, heading_path, text, search_text, text_hash, token_estimate)
            VALUES ($doc, $project, $ordinal, $start, $end, $heading, $text, $search, $hash, $tokens)
            """, "$doc", "$project", "$ordinal", "$start", "$end", "$heading", "$text", "$search", "$hash", "$tokens");
        public SqliteCommand Sections { get; } = Prepare(connection, tx, """
            INSERT INTO kn_sections (document_id, project_id, source_id, numbering, title, level, start_line, end_line)
            VALUES ($doc, $project, $source, $numbering, $title, $level, $start, $end)
            """, "$doc", "$project", "$source", "$numbering", "$title", "$level", "$start", "$end");
        public FactInserts Facts { get; } = new(connection, tx);

        public async ValueTask DisposeAsync()
        {
            await Chunks.DisposeAsync();
            await Sections.DisposeAsync();
            await Facts.DisposeAsync();
        }
    }

    private static async Task<long> UpsertInTransactionAsync(SqliteConnection connection, SqliteTransaction tx, DocumentInserts inserts, DocumentWrite document,
        long now, CancellationToken cancellationToken)
    {
            var parameters = new
            {
                document.ProjectId, SourceId = document.SourceId.ToString(), document.SourceName, document.Path, document.DocumentKey,
                document.Title, document.Kind, document.Numbering, document.Language, document.Content, document.ContentHash,
                document.SizeBytes, document.LineCount, ModifiedAt = document.ModifiedAt is { } m ? KnowledgeRows.ToUnixMs(m) : (long?)null,
                document.ChangeToken, document.GitBranch, document.GitCommit, Uncommitted = document.Uncommitted ? 1 : 0,
                Scope = document.Scope.ToString(), document.AnalyzerFingerprint, document.AnalysisStatus, IndexedAt = now,
            };
            long id;
            if (document.ExistingId is { } existing)
            {
                id = existing;
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE kn_documents SET project_id=@ProjectId, source_id=@SourceId, source_name=@SourceName, path=@Path,
                        document_key=@DocumentKey, title=@Title, kind=@Kind, numbering=@Numbering, language=@Language, content=@Content,
                        content_hash=@ContentHash, size_bytes=@SizeBytes, line_count=@LineCount, modified_at=@ModifiedAt,
                        change_token=@ChangeToken, git_branch=@GitBranch, git_commit=@GitCommit, uncommitted=@Uncommitted, scope=@Scope,
                        analyzer_fingerprint=@AnalyzerFingerprint, analysis_status=@AnalysisStatus, indexed_at=@IndexedAt, token_count=NULL
                    WHERE id=@Id
                    """, new DynamicParameters(parameters).Also(p => p.Add("Id", id)), tx, cancellationToken: cancellationToken));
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
                    ON CONFLICT(project_id, source_id, path) DO UPDATE SET document_key=excluded.document_key, title=excluded.title,
                        kind=excluded.kind, numbering=excluded.numbering, language=excluded.language, content=excluded.content,
                        content_hash=excluded.content_hash, size_bytes=excluded.size_bytes, line_count=excluded.line_count,
                        modified_at=excluded.modified_at, change_token=excluded.change_token, git_branch=excluded.git_branch,
                        git_commit=excluded.git_commit, uncommitted=excluded.uncommitted, scope=excluded.scope,
                        analyzer_fingerprint=excluded.analyzer_fingerprint, analysis_status=excluded.analysis_status, indexed_at=excluded.indexed_at,
                        token_count=NULL
                    RETURNING id
                    """, parameters, tx, cancellationToken: cancellationToken));
            }

            await connection.ExecuteAsync(new CommandDefinition("DELETE FROM kn_chunks WHERE document_id = @id; DELETE FROM kn_sections WHERE document_id = @id; " +
                "DELETE FROM kn_entities WHERE document_id = @id AND origin = 'file'; DELETE FROM kn_relations WHERE document_id = @id AND origin = 'file';",
                new { id }, tx, cancellationToken: cancellationToken));

            foreach (var c in document.Chunks)
                await Execute(inserts.Chunks, cancellationToken, id, document.ProjectId, c.Ordinal, c.StartLine, c.EndLine, c.HeadingPath, c.Text, c.SearchText, c.TextHash, c.TokenEstimate);
            foreach (var section in document.Sections)
                await Execute(inserts.Sections, cancellationToken, id, document.ProjectId, document.SourceId.ToString(), section.Numbering, section.Title, section.Level, section.StartLine, section.EndLine);
            await inserts.Facts.InsertAsync(id, document.ProjectId, "file", document.Entities, document.Relations, cancellationToken);
            return id;
    }

    /// <summary>Revision metadata of several unchanged documents in one transaction (one generation bump).</summary>
    public async Task UpdateDocumentRevisionsAsync(IReadOnlyList<DocumentRevisionUpdate> updates, CancellationToken cancellationToken)
    {
        if (updates.Count == 0) return;
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await using (var update = Prepare(connection, tx,
                "UPDATE kn_documents SET modified_at=$modified, change_token=$token, git_branch=$branch, git_commit=$commit, uncommitted=$uncommitted WHERE id=$id",
                "$modified", "$token", "$branch", "$commit", "$uncommitted", "$id"))
            {
                foreach (var u in updates)
                    await Execute(update, cancellationToken, u.ModifiedAt is { } m ? KnowledgeRows.ToUnixMs(m) : null, u.ChangeToken, u.GitBranch, u.GitCommit,
                        u.Uncommitted ? 1 : 0, u.DocumentId);
            }
            // Branch and commit state are search filters: cached filter results must not outlive this change.
            await BumpGenerationAsync(connection, tx, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
    }

    public async Task<IReadOnlyList<long>> GetDocumentIdsIndexedSinceAsync(string projectId, DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        return (await connection.QueryAsync<long>(new CommandDefinition(
            "SELECT id FROM kn_documents WHERE project_id = @projectId AND indexed_at >= @since ORDER BY id",
            new { projectId, since = KnowledgeRows.ToUnixMs(since) }, cancellationToken: cancellationToken))).ToList();
    }

    public async Task UpdateDocumentRevisionAsync(long documentId, DateTimeOffset? modifiedAt, string? changeToken, string? gitBranch, string? gitCommit,
        bool uncommitted, CancellationToken cancellationToken)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE kn_documents SET modified_at=@modified, change_token=@changeToken, git_branch=@gitBranch, git_commit=@gitCommit, uncommitted=@uncommitted
                WHERE id=@documentId
                """, new
            {
                documentId, modified = modifiedAt is { } m ? KnowledgeRows.ToUnixMs(m) : (long?)null, changeToken, gitBranch, gitCommit,
                uncommitted = uncommitted ? 1 : 0,
            }, tx, cancellationToken: cancellationToken));
            // Branch and commit state are search filters: cached filter results must not outlive this change.
            await BumpGenerationAsync(connection, tx, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
    }

    public async Task ReplaceAnalysisAsync(IReadOnlyList<AnalysisReplacement> replacements, CancellationToken cancellationToken)
    {
        if (replacements.Count == 0) return;
        replacements = KnowledgeRows.LastPerDocumentAndOrigin(replacements);
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            // One lookup of the documents' projects and one read of the facts the skippable replacements would replace, instead of a
            // query per document; the deletes and inserts are prepared once for the whole batch.
            var projects = new Dictionary<long, string>();
            foreach (var batch in replacements.Select(r => r.DocumentId).Distinct().Chunk(500))
            {
                var rows = await connection.QueryAsync<(long Id, string ProjectId)>(new CommandDefinition(
                    "SELECT id, project_id FROM kn_documents WHERE id IN @ids", new { ids = batch }, tx, cancellationToken: cancellationToken));
                foreach (var (id, project) in rows) projects[id] = project;
            }
            var unchanged = await FindUnchangedAnalysesAsync(connection, tx,
                replacements.Where(r => r.SkipIfUnchanged && r.Entities.Count == 0 && projects.ContainsKey(r.DocumentId)).ToList(), cancellationToken);
            var written = 0;
            await using var deleteEntities = Prepare(connection, tx, "DELETE FROM kn_entities WHERE document_id = $id AND origin = $origin", "$id", "$origin");
            await using var deleteRelations = Prepare(connection, tx, "DELETE FROM kn_relations WHERE document_id = $id AND origin = $origin", "$id", "$origin");
            await using var facts = new FactInserts(connection, tx);
            foreach (var replacement in replacements)
            {
                if (!projects.TryGetValue(replacement.DocumentId, out var projectId) || unchanged.Contains((replacement.DocumentId, replacement.Origin))) continue;
                await Execute(deleteEntities, cancellationToken, replacement.DocumentId, replacement.Origin);
                await Execute(deleteRelations, cancellationToken, replacement.DocumentId, replacement.Origin);
                await facts.InsertAsync(replacement.DocumentId, projectId, replacement.Origin, replacement.Entities, replacement.Relations, cancellationToken);
                written++;
            }
            // Nothing replaced: the knowledge did not change and cached results stay valid.
            if (written > 0) await BumpGenerationAsync(connection, tx, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
    }

    /// <summary>The replacements whose stored facts already are exactly the replacement (<see cref="KnowledgeRows.UnchangedAnalyses"/>).</summary>
    private static async Task<HashSet<(long DocumentId, string Origin)>> FindUnchangedAnalysesAsync(SqliteConnection connection, SqliteTransaction tx,
        List<AnalysisReplacement> candidates, CancellationToken cancellationToken)
    {
        if (candidates.Count == 0) return [];
        var origins = candidates.Select(c => c.Origin).Distinct(StringComparer.Ordinal).ToArray();
        var withEntities = new List<(long, string)>();
        var stored = new List<KnowledgeRows.StoredAnalysisRelation>();
        foreach (var batch in candidates.Select(c => c.DocumentId).Distinct().Chunk(500))
        {
            withEntities.AddRange(await connection.QueryAsync<(long, string)>(new CommandDefinition(
                "SELECT DISTINCT document_id, origin FROM kn_entities WHERE document_id IN @ids AND origin IN @origins",
                new { ids = batch, origins }, tx, cancellationToken: cancellationToken)));
            var rows = await connection.QueryAsync<(long DocumentId, string Origin, string FromKey, string ToKey, string Kind, long Certainty, long Line,
                string? Description, string? Properties, string? TargetProjectId)>(new CommandDefinition("""
                SELECT document_id, origin, from_key, to_key, kind, certainty, line, description, properties, target_project_id
                FROM kn_relations WHERE document_id IN @ids AND origin IN @origins
                """, new { ids = batch, origins }, tx, cancellationToken: cancellationToken));
            stored.AddRange(rows.Select(r => new KnowledgeRows.StoredAnalysisRelation(r.DocumentId, r.Origin, r.FromKey, r.ToKey, r.Kind, (int)r.Certainty,
                (int)r.Line, r.Description, r.Properties, r.TargetProjectId)));
        }
        return KnowledgeRows.UnchangedAnalyses(candidates, withEntities, stored,
            r => (Truncate(r.Description, 2000), KnowledgeRows.SerializeProperties(r.Properties)));
    }

    private static async Task InsertFactsAsync(SqliteConnection connection, SqliteTransaction tx, long documentId, string projectId, string origin,
        IReadOnlyList<ExtractedEntity> entities, IReadOnlyList<ExtractedRelation> relations, CancellationToken cancellationToken)
    {
        await using var facts = new FactInserts(connection, tx);
        await facts.InsertAsync(documentId, projectId, origin, entities, relations, cancellationToken);
    }

    /// <summary>The entity and relation inserts of one write transaction, prepared on first use and reused for every document.</summary>
    private sealed class FactInserts(SqliteConnection connection, SqliteTransaction tx) : IAsyncDisposable
    {
        private SqliteCommand? entities;
        private SqliteCommand? relations;

        public async Task InsertAsync(long documentId, string projectId, string origin, IReadOnlyList<ExtractedEntity> entityList,
            IReadOnlyList<ExtractedRelation> relationList, CancellationToken cancellationToken)
        {
            if (entityList.Count > 0)
            {
                entities ??= Prepare(connection, tx, """
                    INSERT INTO kn_entities (document_id, project_id, key, kind, name, name_lower, qualified_name, container_key, start_line, end_line,
                        certainty, signature, description, properties, origin)
                    VALUES ($doc, $project, $key, $kind, $name, $lower, $qualified, $container, $start, $end, $certainty, $signature, $description, $properties, $origin)
                    """, "$doc", "$project", "$key", "$kind", "$name", "$lower", "$qualified", "$container", "$start", "$end", "$certainty", "$signature",
                    "$description", "$properties", "$origin");
                foreach (var e in entityList)
                {
                    await Execute(entities, cancellationToken, documentId, projectId, e.Key, e.Kind, Truncate(e.Name, 500), e.Name.ToLowerInvariant(),
                        Truncate(e.QualifiedName, 1000), e.ContainerKey, e.StartLine, Math.Max(e.StartLine, e.EndLine), (int)e.Certainty,
                        Truncate(e.Signature, 2000), Truncate(e.Description, 4000), KnowledgeRows.SerializeProperties(e.Properties), origin);
                }
            }
            if (relationList.Count > 0)
            {
                relations ??= Prepare(connection, tx, """
                    INSERT INTO kn_relations (document_id, project_id, from_key, to_key, kind, certainty, line, description, properties, origin, target_project_id)
                    VALUES ($doc, $project, $from, $to, $kind, $certainty, $line, $description, $properties, $origin, $targetProject)
                    """, "$doc", "$project", "$from", "$to", "$kind", "$certainty", "$line", "$description", "$properties", "$origin", "$targetProject");
                foreach (var r in relationList)
                {
                    await Execute(relations, cancellationToken, documentId, projectId, r.FromKey, r.ToKey, r.Kind, (int)r.Certainty, r.Line,
                        Truncate(r.Description, 2000), KnowledgeRows.SerializeProperties(r.Properties), origin, r.TargetProjectId);
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (entities is not null) await entities.DisposeAsync();
            if (relations is not null) await relations.DisposeAsync();
        }
    }

    public async Task DeleteDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0) return;
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            foreach (var batch in documentIds.Chunk(500))
                await connection.ExecuteAsync(new CommandDefinition("DELETE FROM kn_documents WHERE id IN @ids", new { ids = batch }, tx, cancellationToken: cancellationToken));
            await BumpGenerationAsync(connection, tx, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
    }

    public Task DeleteSourceAsync(string projectId, Guid sourceId, CancellationToken cancellationToken) =>
        DeleteWhereAsync("DELETE FROM kn_documents WHERE source_id = @value AND project_id = @projectId", sourceId.ToString(), cancellationToken, projectId);

    public async Task<IReadOnlyList<Guid>> GetSourceIdsAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var ids = await connection.QueryAsync<string>(new CommandDefinition("SELECT DISTINCT source_id FROM kn_documents WHERE project_id = @projectId", new { projectId }, cancellationToken: cancellationToken));
        return ids.Select(id => Guid.TryParse(id, out var guid) ? guid : Guid.Empty).Where(g => g != Guid.Empty).ToList();
    }

    public Task DeleteProjectAsync(string projectId, CancellationToken cancellationToken) =>
        DeleteWhereAsync("DELETE FROM kn_documents WHERE project_id = @value", projectId, cancellationToken);

    private async Task DeleteWhereAsync(string sql, string value, CancellationToken cancellationToken, string? projectId = null)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition(sql, new { value, projectId }, tx, cancellationToken: cancellationToken));
            await BumpGenerationAsync(connection, tx, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
    }

    public async Task<string?> GetDocumentContentAsync(long documentId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT content FROM kn_documents WHERE id = @documentId",
            new { documentId }, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<EmbeddingWorkItem>> GetPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, int limit,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<(string TextHash, string Title, string? HeadingPath, string Text)>(new CommandDefinition("""
            SELECT c.text_hash, d.title, c.heading_path, c.text
            FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id
            WHERE c.project_id IN @projectIds
              AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash)
            GROUP BY c.text_hash
            LIMIT @limit
            """, new { modelKey, projectIds, limit }, cancellationToken: cancellationToken));
        return rows.Select(r => new EmbeddingWorkItem(r.TextHash, EmbeddingText.Compose(r.Title, r.HeadingPath, r.Text))).ToList();
    }

    /// <summary>
    /// Keyset page of pending embedding work: chunks above the cursor in id (rowid) order, without a vector of the model, outside the excluded
    /// folders. <c>NOT INDEXED</c> keeps the plan on the rowid range (SQLite could otherwise pick the project index and sort the whole project),
    /// so each page costs only its own id range: a pass over the project is linear, instead of rescanning every embedded chunk on each page. The
    /// upper bound is the highest id when the page started, so chunks stored meanwhile are found by the next page.
    /// </summary>
    public async Task<EmbeddingWorkPage> GetPendingEmbeddingsPageAsync(EmbeddingWorkQuery query, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var maxId = await connection.ExecuteScalarAsync<long?>(new CommandDefinition("SELECT MAX(id) FROM kn_chunks", cancellationToken: cancellationToken)) ?? 0;
        if (maxId <= query.AfterChunkId) return new EmbeddingWorkPage([], query.AfterChunkId, true);
        var limit = Math.Max(1, query.Limit);
        var parameters = new DynamicParameters(new { modelKey = query.ModelKey, projectIds = query.ProjectIds, after = query.AfterChunkId, maxId, limit });
        var exclusion = ExclusionFilter(query.ExcludedFolders, parameters);
        var rows = (await connection.QueryAsync<(long Id, string TextHash, string Title, string? HeadingPath, string Text)>(new CommandDefinition($"""
            SELECT c.id, c.text_hash, d.title, c.heading_path, c.text
            FROM kn_chunks AS c NOT INDEXED JOIN kn_documents d ON d.id = c.document_id
            WHERE c.id > @after AND c.id <= @maxId AND c.project_id IN @projectIds
              AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash){exclusion}
            ORDER BY c.id
            LIMIT @limit
            """, parameters, cancellationToken: cancellationToken))).ToList();
        var exhausted = rows.Count < limit;
        var next = exhausted ? maxId : rows[^1].Id;
        var items = rows.DistinctBy(r => r.TextHash, StringComparer.Ordinal)
            .Select(r => new EmbeddingWorkPageItem(r.Id, r.TextHash, EmbeddingText.Compose(r.Title, r.HeadingPath, r.Text))).ToList();
        return new EmbeddingWorkPage(items, next, exhausted);
    }

    /// <summary>
    /// The lowest pending chunk id and the highest chunk id. Without an exclusion the anti-join walks the covering (project, text hash) index
    /// in hash order (sequential probes of the vector index, no chunk rows read: about 0.6 s on 511,000 chunks), instead of the rowid range
    /// (random probes: about 7 s).
    /// </summary>
    public async Task<EmbeddingWorkStart> GetPendingEmbeddingsStartAsync(EmbeddingWorkQuery query, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var maxId = await connection.ExecuteScalarAsync<long?>(new CommandDefinition("SELECT MAX(id) FROM kn_chunks", cancellationToken: cancellationToken)) ?? 0;
        var parameters = new DynamicParameters(new { modelKey = query.ModelKey, projectIds = query.ProjectIds });
        var exclusion = ExclusionFilter(query.ExcludedFolders, parameters);
        var first = await connection.ExecuteScalarAsync<long?>(new CommandDefinition(exclusion.Length == 0 ? """
            SELECT MIN(c.id) FROM kn_chunks c
            WHERE c.project_id IN @projectIds AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash)
            """ : $"""
            SELECT MIN(c.id) FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id
            WHERE c.project_id IN @projectIds AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash){exclusion}
            """, parameters, cancellationToken: cancellationToken));
        return new EmbeddingWorkStart(first, maxId);
    }

    /// <summary>Pending texts whose every chunk lies in an excluded folder (they stay keyword-only).</summary>
    public async Task<long> CountExcludedPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, IReadOnlyCollection<string> excludedFolders,
        CancellationToken cancellationToken)
    {
        if (excludedFolders.Count == 0) return 0;
        await using var connection = await OpenAsync(cancellationToken);
        var parameters = new DynamicParameters(new { modelKey, projectIds });
        var excluded = ExcludedExpression(excludedFolders, parameters);
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition($"""
            SELECT COUNT(*) FROM (
                SELECT c.text_hash FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id
                WHERE c.project_id IN @projectIds
                  AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash)
                GROUP BY c.text_hash
                HAVING MIN(CASE WHEN {excluded} THEN 1 ELSE 0 END) = 1)
            """, parameters, cancellationToken: cancellationToken));
    }

    public async Task<long> CountChunksAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<long>(new CommandDefinition("SELECT COUNT(*) FROM kn_chunks WHERE project_id IN @projectIds",
            new { projectIds }, cancellationToken: cancellationToken));
    }

    /// <summary>"d.path lies in one of the folders" (a whole path segment, case-sensitive) for the embedding scope.</summary>
    private static string ExcludedExpression(IReadOnlyCollection<string> folders, DynamicParameters parameters)
    {
        var terms = new List<string>();
        var i = 0;
        foreach (var folder in folders)
        {
            var name = "ex" + i++.ToString(CultureInfo.InvariantCulture);
            parameters.Add(name, "/" + folder + "/");
            terms.Add($"instr('/' || d.path, @{name}) > 0");
        }
        return "(" + string.Join(" OR ", terms) + ")";
    }

    private static string ExclusionFilter(IReadOnlyCollection<string>? folders, DynamicParameters parameters) =>
        folders is { Count: > 0 } ? " AND NOT " + ExcludedExpression(folders, parameters) : "";

    /// <remarks>
    /// The project page and the model administration ask for one count per model on every load (each visits every chunk of
    /// the projects: ≈0.1 s per model on 100 000 chunks); counts are cached like the statistics until the next write.
    /// </remarks>
    public async Task<long> CountPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var tx = connection.BeginTransaction(deferred: true);
        var version = await ReadStatisticsVersionAsync(connection, tx, cancellationToken);
        var key = modelKey + "\n" + string.Join("\n", projectIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
        if (pendingCounts.TryGetValue(key, out var cached) && cached.Version == version
            && Environment.TickCount64 - cached.ComputedAt <= (long)StatisticsMaxAge.TotalMilliseconds)
            return cached.Count;
        var count = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
            SELECT COUNT(DISTINCT c.text_hash) FROM kn_chunks c
            WHERE c.project_id IN @projectIds
              AND c.text_hash NOT LIKE 'kw:%' AND NOT EXISTS (SELECT 1 FROM kn_embeddings e WHERE e.model_key = @modelKey AND e.text_hash = c.text_hash)
            """, new { modelKey, projectIds }, tx, cancellationToken: cancellationToken));
        await tx.CommitAsync(cancellationToken);
        if (pendingCounts.Count >= 256) pendingCounts.Clear();
        pendingCounts[key] = new CachedCount(version, Environment.TickCount64, count);
        return count;
    }

    private sealed record CachedCount(StatisticsVersion Version, long ComputedAt, long Count);

    public async Task StoreEmbeddingsAsync(string projectId, string modelKey, int dimensions, IReadOnlyList<(string TextHash, float[] Vector)> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0) return;
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await using var insert = Prepare(connection, tx, """
                INSERT INTO kn_embeddings (model_key, text_hash, dimensions, vector, created_at) VALUES ($model, $hash, $dims, $vector, $created)
                ON CONFLICT(model_key, text_hash) DO NOTHING
                """, "$model", "$hash", "$dims", "$vector", "$created");
            var now = KnowledgeRows.ToUnixMs(DateTimeOffset.UtcNow);
            foreach (var (hash, vector) in items)
            {
                if (vector.Length != dimensions && dimensions != 0) throw new InvalidDataException("Vector dimension mismatch.");
                await Execute(insert, cancellationToken, modelKey, hash, vector.Length, MemoryMarshal.AsBytes(vector.AsSpan()).ToArray(), now);
            }
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
    }

    public async Task StoreEmbeddingTokenCountsAsync(string projectId, string modelKey, IReadOnlyList<(string TextHash, int Tokens)> counts,
        CancellationToken cancellationToken)
    {
        if (counts.Count == 0) return;
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await using var update = Prepare(connection, tx, "UPDATE kn_embeddings SET token_count = $tokens WHERE model_key = $model AND text_hash = $hash",
                "$tokens", "$model", "$hash");
            foreach (var (hash, tokens) in counts) await Execute(update, cancellationToken, tokens, modelKey, hash);
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
    }

    public async Task UpdateDocumentTokenCountsAsync(string projectId, string modelKey, CancellationToken cancellationToken)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE kn_documents SET token_count = counted.tokens FROM (
                    SELECT c.document_id AS id, SUM(e.token_count) AS tokens
                    FROM kn_documents d
                    JOIN kn_chunks c ON c.document_id = d.id
                    LEFT JOIN kn_embeddings e ON e.model_key = @modelKey AND e.text_hash = c.text_hash
                    WHERE d.project_id = @projectId AND d.token_count IS NULL
                    GROUP BY c.document_id
                    HAVING COUNT(*) = COUNT(e.token_count)) AS counted
                WHERE kn_documents.id = counted.id
                """, new { projectId, modelKey }, cancellationToken: cancellationToken));
        }
        finally
        {
            ReleaseWrite();
        }
    }

    public async Task<int> PruneEmbeddingsAsync(IReadOnlyCollection<string> activeModelKeys, CancellationToken cancellationToken)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            var removed = await connection.ExecuteAsync(new CommandDefinition("""
                DELETE FROM kn_embeddings
                WHERE model_key NOT IN @activeModelKeys
                   OR NOT EXISTS (SELECT 1 FROM kn_chunks c WHERE c.text_hash = kn_embeddings.text_hash)
                """, new { activeModelKeys = activeModelKeys.Count == 0 ? ["-"] : activeModelKeys.ToArray() }, cancellationToken: cancellationToken));
            if (removed > 0) vectors.Invalidate();
            return removed;
        }
        finally
        {
            ReleaseWrite();
        }
    }

    public async Task<IReadOnlyList<EntityCatalogItem>> GetEntityCatalogAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<(long Id, string ProjectId, long DocumentId, string Key, string Kind, string Name)>(new CommandDefinition(
            "SELECT id, project_id, document_id, key, kind, name FROM kn_entities WHERE project_id IN @projectIds AND kind <> 'section'",
            new { projectIds }, cancellationToken: cancellationToken));
        return rows.Select(r => new EntityCatalogItem(r.Id, r.ProjectId, r.DocumentId, r.Key, r.Kind, r.Name)).ToList();
    }

    public async Task<IReadOnlyList<RelationTargetItem>> GetRelationTargetsAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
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
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var tx = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await using var update = Prepare(connection, tx, "UPDATE kn_relations SET resolved_key=$key, resolved_project_id=$project, resolution=$resolution WHERE id=$id",
                "$key", "$project", "$resolution", "$id");
            foreach (var r in resolutions) await Execute(update, cancellationToken, r.ResolvedKey, r.ResolvedProjectId, r.Resolution, r.RelationId);
            await BumpGenerationAsync(connection, tx, cancellationToken);
            await tx.CommitAsync(cancellationToken);
        }
        finally
        {
            ReleaseWrite();
        }
    }

    public async IAsyncEnumerable<(long DocumentId, int StartLine, string Text)> StreamChunkTextsAsync(string projectId, IReadOnlyCollection<long>? documentIds,
        IReadOnlyCollection<string> documentKinds, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var batches = documentIds is null ? [null] : documentIds.Chunk(500).Select(b => (long[]?)b).ToList();
        foreach (var batch in batches)
        {
            await using var command = connection.CreateCommand();
            var sql = new StringBuilder("SELECT c.document_id, c.start_line, c.text FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id WHERE c.project_id = $project");
            command.Parameters.AddWithValue("$project", projectId);
            sql.Append(" AND d.kind IN (").Append(AddList(command, "$k", documentKinds.Cast<object>())).Append(')');
            if (batch is not null) sql.Append(" AND c.document_id IN (").Append(AddList(command, "$d", batch.Cast<object>())).Append(')');
            sql.Append(" ORDER BY c.document_id, c.ordinal");
            command.CommandText = sql.ToString();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                yield return (reader.GetInt64(0), reader.GetInt32(1), reader.GetString(2));
        }
    }

    public async Task<IReadOnlyList<(long DocumentId, string DocumentKey, string Kind)>> ListDocumentKeysAsync(string projectId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<(long, string, string)>(new CommandDefinition(
            "SELECT id, document_key, kind FROM kn_documents WHERE project_id = @projectId", new { projectId }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task<string?> GetMetaAsync(string projectId, string key, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT value FROM kn_meta WHERE key = @key", new { key }, cancellationToken: cancellationToken));
    }

    public async Task SetMetaAsync(string projectId, string key, string value, CancellationToken cancellationToken)
    {
        await writeGate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO kn_meta(key, value) VALUES (@key, @value) ON CONFLICT(key) DO UPDATE SET value = excluded.value",
                new { key, value }, cancellationToken: cancellationToken));
        }
        finally
        {
            ReleaseWrite();
        }
    }

    // ------------------------------------------------------------------ reads

    public async Task<IReadOnlyList<ChunkScore>> KeywordSearchAsync(KeywordSearchRequest request, CancellationToken cancellationToken)
    {
        var terms = KnowledgeRows.QueryTerms(request.Query);
        if (terms.Count == 0 || request.Filter.ProjectIds.Count == 0) return [];
        var match = string.Join(" OR ", terms.Select(Phrase));
        var limit = Math.Clamp(request.Limit, 1, 2000);
        return await ReadInterruptiblyAsync<IReadOnlyList<ChunkScore>>(async connection =>
        {
            // Common terms and prefixes match tens of thousands of chunks on large indexes. Ranking inside FTS5 first and joining
            // only the best rows is much cheaper than joining every match before sorting. The result is identical whenever the
            // window still contains `limit` rows that pass the filters (the ranking is a total order: score, then rowid); otherwise
            // (selective filters, multi-project indexes) the exact join over all matches runs.
            var window = Math.Min(limit * KeywordWindowFactor, MaxKeywordWindow);
            var windowed = await KeywordQueryAsync(connection, match, request.Filter, limit, window, cancellationToken);
            if (windowed.Count >= limit) return windowed;
            // A selective filter (documentation in a repository of code, a path prefix): the widest window first, which still ranks inside
            // FTS5 (a quarter of a second where the exact join of every match took 1.5 seconds on 500,000 chunks).
            if (window < MaxKeywordWindow)
            {
                windowed = await KeywordQueryAsync(connection, match, request.Filter, limit, MaxKeywordWindow, cancellationToken);
                if (windowed.Count >= limit) return windowed;
            }
            return await KeywordQueryAsync(connection, match, request.Filter, limit, null, cancellationToken);
        }, cancellationToken);
    }

    /// <summary>
    /// Runs a read whose running statement is interrupted (<c>sqlite3_interrupt</c>) as soon as <paramref name="cancellationToken"/>
    /// is cancelled: Microsoft.Data.Sqlite only checks the token before a statement starts, so a cancelled search (a user leaving
    /// the page, a typeahead superseded by the next keystroke, a federated timeout) kept scanning a large index to its end. The
    /// interruption surfaces as <see cref="OperationCanceledException"/>. The registration is removed (and a running callback
    /// awaited) before the connection returns to the pool, so it never interrupts the connection's next user.
    /// </summary>
    internal async Task<T> ReadInterruptiblyAsync<T>(Func<SqliteConnection, Task<T>> read, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var registration = cancellationToken.CanBeCanceled
            ? cancellationToken.UnsafeRegister(static state => Interrupt((SqliteConnection)state!), connection)
            : default;
        try
        {
            return await read(connection);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == SQLitePCL.raw.SQLITE_INTERRUPT && cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException("The query was cancelled.", ex, cancellationToken);
        }
        finally
        {
            await registration.DisposeAsync();
        }
    }

    private static void Interrupt(SqliteConnection connection)
    {
        // Thread-safe by design; a no-op when no statement is running (later statements check the token before they start).
        if (connection.Handle is { } handle) SQLitePCL.raw.sqlite3_interrupt(handle);
    }

    /// <summary>A query term as an FTS5 phrase: quoted (no FTS syntax injection), prefix-matched from four characters on (German compounds).</summary>
    private static string Phrase(string term) => "\"" + term.Replace("\"", "", StringComparison.Ordinal) + "\"" + (term.Length >= 4 ? "*" : "");

    /// <summary>
    /// The keyword hits of <see cref="KeywordSearchAsync"/> with the corpus statistics their BM25 scores are built from, so that a
    /// search over several databases can re-score them with the statistics of all of them. FTS5's BM25 is a sum over the query
    /// phrases (<c>idf(term) · tf-factor(term, row)</c>, the IDF from the rows of this database: <c>ln((N − n + 0.5) / (n + 0.5))</c>,
    /// at least 1e-6); one query per term yields the number of rows containing it (n) and, for the hits, the term's contribution,
    /// which divided by the term's IDF here is its term-frequency factor.
    /// </summary>
    public async Task<KeywordCorpusResult> KeywordSearchWithCorpusStatisticsAsync(KeywordSearchRequest request, CancellationToken cancellationToken)
    {
        var hits = await KeywordSearchAsync(request, cancellationToken);
        var terms = KnowledgeRows.QueryTerms(request.Query);
        if (terms.Count == 0 || request.Filter.ProjectIds.Count == 0) return KeywordCorpusResult.Empty;
        return await ReadInterruptiblyAsync<KeywordCorpusResult>(async connection =>
        {
            // FTS5's own totals (the "averages" record, id 1 of the %_data table: varint row count, varint token count per column):
            // the row count of its IDF and the total length of its average document length.
            var (rows, totalLength) = await ReadFtsTotalsAsync(connection, cancellationToken);
            var position = new Dictionary<long, int>(hits.Count);
            for (var i = 0; i < hits.Count; i++) position[hits[i].ChunkId] = i;
            var weights = hits.Select(_ => new double[terms.Count]).ToArray();
            var termRows = new long[terms.Count];
            var ids = JsonSerializer.Serialize(hits.Select(h => h.ChunkId));
            // Token count of every hit (the %_docsize table: one varint per column), BM25's document length.
            var lengths = new double[hits.Count];
            if (hits.Count > 0)
            {
                await using var sizes = connection.CreateCommand();
                sizes.CommandText = "SELECT id, sz FROM kn_chunks_fts_docsize WHERE id IN (SELECT value FROM json_each($ids))";
                sizes.Parameters.AddWithValue("$ids", ids);
                await using var reader = await sizes.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                    if (position.TryGetValue(reader.GetInt64(0), out var hit) && !reader.IsDBNull(1)) lengths[hit] = ReadVarint((byte[])reader[1], 0).Value;
            }
            for (var t = 0; t < terms.Count; t++)
            {
                var phrase = Phrase(terms[t]);
                await using (var count = connection.CreateCommand())
                {
                    count.CommandText = "SELECT count(*) FROM kn_chunks_fts WHERE kn_chunks_fts MATCH $phrase";
                    count.Parameters.AddWithValue("$phrase", phrase);
                    termRows[t] = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
                }
                if (termRows[t] == 0 || hits.Count == 0) continue;
                var idf = KeywordCorpusResult.Bm25Idf(rows, termRows[t]);
                await using var command = connection.CreateCommand();
                // BM25 of the hits only, in one statement over the term's matches: FTS5 counts the term's rows for its IDF once per
                // statement (a rowid lookup per hit would count them again for every hit: about ten times slower on 70,000 chunks).
                command.CommandText = """
                    SELECT id, score FROM (
                        SELECT rowid AS id, CASE WHEN rowid IN (SELECT value FROM json_each($ids)) THEN bm25(kn_chunks_fts) END AS score
                        FROM kn_chunks_fts WHERE kn_chunks_fts MATCH $phrase)
                    WHERE score IS NOT NULL
                    """;
                command.Parameters.AddWithValue("$phrase", phrase);
                command.Parameters.AddWithValue("$ids", ids);
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                    if (position.TryGetValue(reader.GetInt64(0), out var hit)) weights[hit][t] = -reader.GetDouble(1) / idf;
            }
            return new KeywordCorpusResult(rows, termRows, hits.Select((h, i) => new KeywordTermHit(h, weights[i]) { Length = lengths[i] }).ToList())
            {
                TotalLength = totalLength, Normalization = totalLength > 0 ? KeywordLengthNormalization.Bm25 : KeywordLengthNormalization.None,
            };
        }, cancellationToken);
    }

    /// <summary>Row count and total token count of the full-text index (FTS5 averages record); the chunk count and 0 when unreadable.</summary>
    private static async Task<(long Rows, double TotalLength)> ReadFtsTotalsAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using (var totals = connection.CreateCommand())
        {
            totals.CommandText = "SELECT block FROM kn_chunks_fts_data WHERE id = 1";
            if (await totals.ExecuteScalarAsync(cancellationToken) is byte[] { Length: > 0 } block)
            {
                var (rows, next) = ReadVarint(block, 0);
                if (next < block.Length) return ((long)rows, ReadVarint(block, next).Value);
            }
        }
        await using var count = connection.CreateCommand();
        // Every chunk is in the full-text index (insert/update/delete triggers): the row count FTS5 uses for its IDF.
        count.CommandText = "SELECT count(*) FROM kn_chunks";
        return (Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture), 0);
    }

    /// <summary>SQLite's variable-length integer (big-endian, 7 bits per byte, the ninth byte with all 8 bits) at <paramref name="offset"/>.</summary>
    internal static (ulong Value, int Next) ReadVarint(byte[] data, int offset)
    {
        ulong value = 0;
        for (var i = 0; i < 9 && offset + i < data.Length; i++)
        {
            var b = data[offset + i];
            if (i == 8) return ((value << 8) | b, offset + 9);
            value = (value << 7) | (uint)(b & 0x7F);
            if ((b & 0x80) == 0) return (value, offset + i + 1);
        }
        return (value, data.Length);
    }

    internal const int KeywordWindowFactor = 4;
    internal const int MaxKeywordWindow = 4000;

    private static async Task<List<ChunkScore>> KeywordQueryAsync(SqliteConnection connection, string match, KnowledgeFilter filter, int limit, int? window,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        var sql = new StringBuilder(window is null
            ? """
              SELECT c.id, c.document_id, bm25(kn_chunks_fts) AS score
              FROM kn_chunks_fts JOIN kn_chunks c ON c.id = kn_chunks_fts.rowid JOIN kn_documents d ON d.id = c.document_id
              WHERE kn_chunks_fts MATCH $match
              """
            : """
              SELECT c.id, c.document_id, f.score
              FROM (SELECT rowid AS id, bm25(kn_chunks_fts) AS score FROM kn_chunks_fts WHERE kn_chunks_fts MATCH $match
                    ORDER BY score, rowid LIMIT $window) AS f
              CROSS JOIN kn_chunks c ON c.id = f.id CROSS JOIN kn_documents d ON d.id = c.document_id
              WHERE 1=1
              """);
        command.Parameters.AddWithValue("$match", match);
        if (window is { } w) command.Parameters.AddWithValue("$window", w);
        AppendFilter(sql, command, filter);
        sql.Append(" ORDER BY score, c.id LIMIT $limit");
        command.Parameters.AddWithValue("$limit", limit);
        command.CommandText = sql.ToString();
        var results = new List<ChunkScore>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            results.Add(new ChunkScore(reader.GetInt64(0), reader.GetInt64(1), -reader.GetDouble(2)));
        return results;
    }

    public async Task<IReadOnlyList<ChunkScore>> VectorSearchAsync(VectorSearchRequest request, CancellationToken cancellationToken)
    {
        if (request.Filter.ProjectIds.Count == 0) return [];
        return await ReadInterruptiblyAsync<IReadOnlyList<ChunkScore>>(async connection =>
        {
            // 1. Hashes of chunks that pass all filters (exact filtering, no post-filter recall loss); null when every chunk passes.
            var allowed = await GetAllowedHashesAsync(connection, request.Filter, cancellationToken);
            if (allowed is { Count: 0 }) return [];
            // 2. Exact top-k by cosine similarity. Without a hash filter, vectors whose chunks are gone (pruned later) can be among
            // the best: a few more candidates keep the result complete.
            var limit = Math.Clamp(request.Limit, 1, 2000);
            var top = await vectors.SearchAsync(connection, request.ModelKey, request.Vector, allowed,
                allowed is null ? Math.Min(2000, limit + limit / 4 + 8) : limit, cancellationToken);
            if (top.Count == 0) return [];
            var similarity = top.ToDictionary(t => t.TextHash, t => (double)t.Similarity, StringComparer.Ordinal);
            // 3. Map hashes to chunks (a hash may occur in several chunks/documents).
            var results = new List<ChunkScore>();
            await using (var command = connection.CreateCommand())
            {
                var sql = new StringBuilder("SELECT c.id, c.document_id, c.text_hash FROM kn_chunks c JOIN kn_documents d ON d.id = c.document_id WHERE c.text_hash IN (");
                sql.Append(AddList(command, "$h", similarity.Keys)).Append(')');
                AppendFilter(sql, command, request.Filter);
                command.CommandText = sql.ToString();
                await using var reader = await command.ExecuteReaderAsync(cancellationToken);
                while (await reader.ReadAsync(cancellationToken))
                    results.Add(new ChunkScore(reader.GetInt64(0), reader.GetInt64(1), similarity[reader.GetString(2)]));
            }
            return results.OrderByDescending(r => r.Score).ThenBy(r => r.ChunkId).Take(request.Limit).ToList();
        }, cancellationToken);
    }

    /// <summary>The filter's chunk hashes and the model's vectors in memory (<see cref="IKnowledgeIndexReader.PrepareVectorSearchAsync"/>).</summary>
    public async Task PrepareVectorSearchAsync(VectorSearchRequest request, CancellationToken cancellationToken)
    {
        if (request.Filter.ProjectIds.Count == 0) return;
        await ReadInterruptiblyAsync(async connection =>
        {
            await GetAllowedHashesAsync(connection, request.Filter, cancellationToken);
            await vectors.LoadAsync(connection, request.ModelKey, cancellationToken);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// The set of chunk text hashes that pass a filter, or null when every chunk of the database passes (a project database searched
    /// without document filters: the common case, which then needs no set at all). Building a set reads the hash of every chunk that
    /// passes, from covering indexes (<c>ix_kn_chunks_project_hash</c> for project filters, <c>ix_kn_chunks_document_hash</c> of knowledge
    /// schema version 4 for document filters); before, the hashes were read from the chunk rows (with their text): 22 to 40 seconds with a
    /// cold cache on a project with 500 000 chunks. Sets are cached per filter and invalidated by the store generation, which every write
    /// that changes documents or chunks increments. Generation and set are read in one transaction (a consistent WAL snapshot), so a cached
    /// set is never older than the generation it is labelled with. Results are still re-filtered in SQL when hashes are mapped back to chunks.
    /// </summary>
    private async Task<IReadOnlySet<string>?> GetAllowedHashesAsync(SqliteConnection connection, KnowledgeFilter filter, CancellationToken cancellationToken)
    {
        var key = FilterCacheKey(filter);
        await using var tx = connection.BeginTransaction(deferred: true);
        var generation = await ReadGenerationAsync(connection, tx, cancellationToken);
        if (allowedHashes.TryGet(key, generation, out var cached)) return ReferenceEquals(cached, AllHashes) ? null : cached;
        var projectsOnly = filter.DocumentKinds is not { Count: > 0 } && filter.SourceIds is not { Count: > 0 } && filter.Branch is null
                           && filter.PathPrefix is null && filter.Scope is null && !filter.CommittedOnly;
        if (projectsOnly && await HoldsOnlyAsync(connection, tx, filter.ProjectIds, cancellationToken))
        {
            await tx.CommitAsync(cancellationToken);
            allowedHashes.Set(key, generation, AllHashes);
            return null;
        }
        var allowed = new HashSet<string>(StringComparer.Ordinal);
        await using (var command = connection.CreateCommand())
        {
            command.Transaction = tx;
            var sql = new StringBuilder(projectsOnly
                // The (project_id, text_hash) index alone.
                ? "SELECT c.text_hash FROM kn_chunks c WHERE 1=1"
                // Documents first (small table), then their chunks' hashes from the (document_id, text_hash) index.
                : "SELECT c.text_hash FROM kn_documents d CROSS JOIN kn_chunks c ON c.document_id = d.id WHERE 1=1");
            AppendFilter(sql, command, filter, projectsOnly ? "c.project_id" : "d.project_id");
            command.CommandText = sql.ToString();
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken)) allowed.Add(reader.GetString(0));
        }
        await tx.CommitAsync(cancellationToken);
        var frozen = allowed.ToFrozenSet(StringComparer.Ordinal);
        allowedHashes.Set(key, generation, frozen);
        return frozen;
    }

    /// <summary>
    /// The cached marker of "every chunk passes" (<see cref="GetAllowedHashesAsync"/> returns null for it): an instance of its own, never the
    /// shared empty frozen set that a filter matching no chunk produces.
    /// </summary>
    private static readonly IReadOnlySet<string> AllHashes = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// True when every chunk of the database belongs to one of <paramref name="projectIds"/>: the distinct projects are read with one seek
    /// per project on <c>ix_kn_chunks_project_hash</c> (a loose index scan), never by reading the chunks.
    /// </summary>
    private static async Task<bool> HoldsOnlyAsync(SqliteConnection connection, SqliteTransaction tx, IReadOnlyCollection<string> projectIds,
        CancellationToken cancellationToken)
    {
        var wanted = projectIds.ToHashSet(StringComparer.Ordinal);
        string? previous = null;
        for (var i = 0; i <= wanted.Count; i++)
        {
            var next = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                previous is null ? "SELECT MIN(project_id) FROM kn_chunks" : "SELECT MIN(project_id) FROM kn_chunks WHERE project_id > @previous",
                new { previous }, tx, cancellationToken: cancellationToken));
            if (next is null) return true;
            if (!wanted.Contains(next)) return false;
            previous = next;
        }
        return false;
    }

    internal static string FilterCacheKey(KnowledgeFilter filter) => JsonSerializer.Serialize(new object?[]
    {
        filter.ProjectIds.Order(StringComparer.Ordinal).ToArray(),
        filter.DocumentKinds?.Order(StringComparer.Ordinal).ToArray(),
        filter.SourceIds?.Order().ToArray(),
        filter.Branch, filter.PathPrefix, filter.Scope?.ToString(), filter.CommittedOnly,
    });

    private static async Task<long> ReadGenerationAsync(SqliteConnection connection, SqliteTransaction? tx, CancellationToken cancellationToken)
    {
        var value = await connection.ExecuteScalarAsync<string?>(new CommandDefinition("SELECT value FROM kn_meta WHERE key = 'generation'",
            transaction: tx, cancellationToken: cancellationToken));
        return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var g) ? g : 0;
    }

    public async Task<IReadOnlyList<ChunkRecord>> GetChunksAsync(IReadOnlyCollection<long> chunkIds, CancellationToken cancellationToken)
    {
        if (chunkIds.Count == 0) return [];
        return await ReadInterruptiblyAsync<IReadOnlyList<ChunkRecord>>(async connection =>
        {
            var rows = await connection.QueryAsync<KnowledgeRows.ChunkRow>(new CommandDefinition("""
                SELECT id AS Id, document_id AS DocumentId, ordinal AS Ordinal, start_line AS StartLine, end_line AS EndLine, text AS Text,
                       heading_path AS HeadingPath, text_hash AS TextHash
                FROM kn_chunks WHERE id IN @chunkIds
                """, new { chunkIds }, cancellationToken: cancellationToken));
            return rows.Select(r => r.ToRecord()).ToList();
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<ChunkRecord>> GetDocumentChunksAsync(long documentId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<KnowledgeRows.ChunkRow>(new CommandDefinition("""
            SELECT id AS Id, document_id AS DocumentId, ordinal AS Ordinal, start_line AS StartLine, end_line AS EndLine, text AS Text,
                   heading_path AS HeadingPath, text_hash AS TextHash
            FROM kn_chunks WHERE document_id = @documentId ORDER BY ordinal
            """, new { documentId }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    /// <summary>
    /// A page of a document's chunks in order. Chunk ids grow with their ordinal within a document (they are inserted in order), so a page is an
    /// id range of the (document) index; the first chunk of a line is found by a binary search over that range (a few index probes, one row each)
    /// instead of reading every chunk before it.
    /// </summary>
    public async Task<IReadOnlyList<ChunkRecord>> GetDocumentChunkPageAsync(long documentId, int fromLine, long afterChunkId, int limit, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        long startId;
        if (afterChunkId > 0) startId = afterChunkId + 1;
        else
        {
            var range = await connection.QuerySingleAsync<(long? Low, long? High)>(new CommandDefinition(
                "SELECT MIN(id), MAX(id) FROM kn_chunks WHERE document_id = @documentId", new { documentId }, cancellationToken: cancellationToken));
            if (range.Low is not { } low || range.High is not { } high) return [];
            // The first chunk whose last line is at or after the line.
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
        var rows = await connection.QueryAsync<KnowledgeRows.ChunkRow>(new CommandDefinition("""
            SELECT id AS Id, document_id AS DocumentId, ordinal AS Ordinal, start_line AS StartLine, end_line AS EndLine, text AS Text,
                   heading_path AS HeadingPath, text_hash AS TextHash
            FROM kn_chunks WHERE document_id = @documentId AND id >= @startId ORDER BY id LIMIT @limit
            """, new { documentId, startId, limit = Math.Clamp(limit, 1, 10_000) }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    public async Task<DocumentRecord?> GetDocumentAsync(long documentId, bool includeContent, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var row = await connection.QuerySingleOrDefaultAsync<KnowledgeRows.DocumentRow>(new CommandDefinition(
            $"SELECT {DocumentColumns}{(includeContent ? ", d.content AS Content" : "")} FROM kn_documents d WHERE d.id = @documentId",
            new { documentId }, cancellationToken: cancellationToken));
        return row?.ToRecord();
    }

    public async Task<IReadOnlyList<DocumentRecord>> GetDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken)
    {
        if (documentIds.Count == 0) return [];
        return await ReadInterruptiblyAsync<IReadOnlyList<DocumentRecord>>(async connection =>
        {
            var rows = await connection.QueryAsync<KnowledgeRows.DocumentRow>(new CommandDefinition(
                $"SELECT {DocumentColumns} FROM kn_documents d WHERE d.id IN @documentIds", new { documentIds }, cancellationToken: cancellationToken));
            return rows.Select(r => r.ToRecord()).ToList();
        }, cancellationToken);
    }

    public async Task<DocumentRecord?> FindDocumentByPathAsync(string projectId, string path, bool includeContent, CancellationToken cancellationToken)
    {
        // Accept "source/relative/path" or a plain relative path (if unique within the project). Two lookups on the (project, path) index:
        // an OR of both forms made the database read every document of the project (seconds on a large one with a cold cache).
        var slash = path.IndexOf('/', StringComparison.Ordinal);
        var (source, rest) = slash > 0 ? (path[..slash], path[(slash + 1)..]) : ((string?)null, (string?)null);
        await using var connection = await OpenAsync(cancellationToken);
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
        await using var connection = await OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<KnowledgeRows.DocumentRow>(new CommandDefinition($"""
            SELECT {DocumentColumns} FROM kn_documents d
            WHERE d.project_id IN @ProjectIds
              AND (@SourceId IS NULL OR d.source_id = @SourceId)
              AND (@PathPrefix IS NULL OR d.path LIKE @PathPrefixLike ESCAPE '\')
              AND (@Kind IS NULL OR d.kind = @Kind)
            ORDER BY d.project_id, d.source_name, d.path
            LIMIT @Limit OFFSET @Offset
            """, new
        {
            query.ProjectIds, SourceId = query.SourceId?.ToString(), query.PathPrefix, PathPrefixLike = EscapeLike(query.PathPrefix) + "%",
            query.Kind, query.Limit, query.Offset,
        }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    public async Task<IReadOnlyList<RelationRecord>> GetRelationsAsync(RelationQuery query, CancellationToken cancellationToken)
    {
        if (query.ProjectIds.Count == 0 || query.Keys.Count == 0) return [];
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        var keys = AddList(command, "$k", query.Keys.Cast<object>());
        var projects = AddList(command, "$p", query.ProjectIds.Cast<object>());
        var conditions = query.Direction switch
        {
            RelationDirection.Outgoing => $"r.from_key IN ({keys})",
            RelationDirection.Incoming => $"COALESCE(r.resolved_key, r.to_key) IN ({keys})",
            _ => $"(r.from_key IN ({keys}) OR COALESCE(r.resolved_key, r.to_key) IN ({keys}))",
        };
        // "+r.project_id" keeps the planner on the key indexes (from_key / resolved-or-to key, combined as a multi-index OR).
        // Otherwise it prefers ix_kn_relations_project and scans every relation of the project (~200 ms for 280k relations,
        // and search runs this for several entities per request).
        var sql = new StringBuilder($"SELECT {RelationColumns} FROM kn_relations r JOIN kn_documents d ON d.id = r.document_id WHERE {conditions} AND +r.project_id IN ({projects}) AND r.certainty <= $certainty AND r.resolution <> 'target-missing'");
        command.Parameters.AddWithValue("$certainty", (int)query.MaxCertainty);
        if (query.Kinds is { Count: > 0 }) sql.Append(" AND r.kind IN (").Append(AddList(command, "$t", query.Kinds.Cast<object>())).Append(')');
        AppendEvidence(sql, command, query.Evidence);
        sql.Append(" ORDER BY r.id LIMIT $limit");
        command.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 50000));
        command.CommandText = sql.ToString();
        return (await ReadAsync<KnowledgeRows.RelationRow>(command, cancellationToken)).Select(r => r.ToRecord()).ToList();
    }

    public async Task<IReadOnlyList<RelationRecord>> GetCrossProjectRelationsAsync(CrossProjectRelationQuery query, CancellationToken cancellationToken)
    {
        if (query.ProjectIds.Count == 0) return [];
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        var projects = AddList(command, "$p", query.ProjectIds.Cast<object>());
        var sql = new StringBuilder($"SELECT {RelationColumns} FROM kn_relations r JOIN kn_documents d ON d.id = r.document_id " +
            $"WHERE r.project_id IN ({projects}) AND r.resolved_project_id IS NOT NULL AND r.resolved_project_id <> r.project_id AND (r.kind <> 'contains' OR r.target_project_id IS NOT NULL) AND r.certainty <= $certainty");
        command.Parameters.AddWithValue("$certainty", (int)query.MaxCertainty);
        if (query.TargetProjectIds is { Count: > 0 }) sql.Append(" AND r.resolved_project_id IN (").Append(AddList(command, "$q", query.TargetProjectIds.Cast<object>())).Append(')');
        if (query.Kinds is { Count: > 0 }) sql.Append(" AND r.kind IN (").Append(AddList(command, "$t", query.Kinds.Cast<object>())).Append(')');
        AppendEvidence(sql, command, query.Evidence);
        sql.Append(" ORDER BY r.id LIMIT $limit");
        command.Parameters.AddWithValue("$limit", Math.Clamp(query.Limit, 1, 50000));
        command.CommandText = sql.ToString();
        return (await ReadAsync<KnowledgeRows.RelationRow>(command, cancellationToken)).Select(r => r.ToRecord()).ToList();
    }

    public async Task<IReadOnlyList<SectionRecord>> GetSectionsAsync(string projectId, long? documentId, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<KnowledgeRows.SectionRow>(new CommandDefinition("""
            SELECT s.id AS Id, s.document_id AS DocumentId, s.project_id AS ProjectId, s.source_id AS SourceId, d.source_name || '/' || d.path AS DocumentPath,
                   d.title AS DocumentTitle, s.numbering AS Numbering, s.title AS Title, s.level AS Level, s.start_line AS StartLine, s.end_line AS EndLine
            FROM kn_sections s JOIN kn_documents d ON d.id = s.document_id
            WHERE s.project_id = @projectId AND (@documentId IS NULL OR s.document_id = @documentId)
            ORDER BY d.source_name, d.path, s.start_line
            LIMIT 200000
            """, new { projectId, documentId }, cancellationToken: cancellationToken));
        return rows.Select(r => r.ToRecord()).ToList();
    }

    public async Task<IReadOnlyDictionary<string, long>> GetDocumentCountsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        var counts = projectIds.Distinct(StringComparer.Ordinal).ToDictionary(id => id, _ => 0L, StringComparer.Ordinal);
        if (counts.Count == 0) return counts;
        await using var connection = await this.OpenAsync(cancellationToken);
        var rows = await connection.QueryAsync<(string ProjectId, long Count)>(new CommandDefinition("""
            SELECT project_id, COUNT(*) FROM kn_documents
            WHERE project_id IN (SELECT value FROM json_each(@ids)) GROUP BY project_id
            """, new { ids = JsonSerializer.Serialize(counts.Keys) }, cancellationToken: cancellationToken));
        foreach (var (id, count) in rows) counts[id] = count;
        return counts;
    }

    /// <remarks>
    /// Dashboards, project pages, reports and the alert evaluator all ask for these counts, often several times per page and
    /// from several circuits at once. Results are cached per project for one <see cref="StatisticsVersion"/> (knowledge
    /// generation, newest embedding id and this process's write counter), so repeated requests between writes cost one
    /// version query; concurrent misses are computed once (single flight): a request for projects whose counts are being
    /// computed joins that computation. The computation stops (its running statement is interrupted, <c>sqlite3_interrupt</c>)
    /// when every request waiting for it was cancelled and none joined within <see cref="AbandonedStatisticsGrace"/>: a page left
    /// while its counts were read (seconds of database work on a project with half a million chunks, minutes on a busy machine)
    /// no longer keeps the database, the disk and the statistics gate busy for the next pages, and a next page that needs the
    /// same counts joins the computation instead of waiting for it and starting again. Every query here must stay index-driven: on a large project a nested-loop scan never finishes.
    /// </remarks>
    public async Task<IReadOnlyList<ProjectKnowledgeStatistics>> GetStatisticsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Count == 0) return [];
        var ids = projectIds.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        StatisticsVersion version;
        await using (var connection = await OpenAsync(cancellationToken))
            version = await ReadStatisticsVersionAsync(connection, null, cancellationToken);
        if (TryGetCachedStatistics(ids, version) is { } hit) return Ordered(projectIds, hit);
        while (true)
        {
            var flight = JoinStatisticsFlight(ids);
            try
            {
                return Ordered(projectIds, await flight.Task.WaitAsync(cancellationToken));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && flight.Cancelled)
            {
                // The computation was stopped by its last other waiter just before this request joined it: compute again.
            }
            finally
            {
                LeaveStatisticsFlight(flight);
            }
        }

        static List<ProjectKnowledgeStatistics> Ordered(IReadOnlyCollection<string> requested, IReadOnlyDictionary<string, ProjectKnowledgeStatistics> byId) =>
            requested.Select(p => byId[p]).ToList();
    }

    /// <summary>The running computation of these projects' statistics (one is started when none runs), with this request counted as its waiter.</summary>
    private StatisticsFlight JoinStatisticsFlight(List<string> ids)
    {
        var key = string.Join('\n', ids);
        lock (statisticsFlights)
        {
            if (!statisticsFlights.TryGetValue(key, out var flight) || flight.Cancelled)
            {
                flight = new StatisticsFlight(key);
                statisticsFlights[key] = flight;
                var started = flight;
                started.Task = Task.Run(() => ComputeStatisticsFlightAsync(ids, started.Token), CancellationToken.None);
                _ = started.Task.ContinueWith(_ =>
                {
                    lock (statisticsFlights)
                    {
                        if (statisticsFlights.TryGetValue(started.Key, out var current) && ReferenceEquals(current, started)) statisticsFlights.Remove(started.Key);
                    }
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            flight.Waiters++;
            return flight;
        }
    }

    /// <summary>
    /// How long a computation nobody waits for anymore goes on before it is stopped: the page opened next usually asks for the same
    /// counts within milliseconds (the overview, a project page) and joins it instead of starting again.
    /// </summary>
    internal TimeSpan AbandonedStatisticsGrace { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>A waiter of a computation is done (answered or cancelled); the last one to leave an unfinished computation stops it after the grace.</summary>
    private void LeaveStatisticsFlight(StatisticsFlight flight)
    {
        TimeSpan grace;
        lock (statisticsFlights)
        {
            if (--flight.Waiters > 0 || flight.Task.IsCompleted) return;
            grace = AbandonedStatisticsGrace;
            if (grace <= TimeSpan.Zero)
            {
                StopAbandonedLocked(flight);
                return;
            }
        }
        _ = Task.Delay(grace).ContinueWith(_ =>
        {
            lock (statisticsFlights)
            {
                if (flight.Waiters == 0 && !flight.Task.IsCompleted) StopAbandonedLocked(flight);
            }
        }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private void StopAbandonedLocked(StatisticsFlight flight)
    {
        flight.Cancel();
        if (statisticsFlights.TryGetValue(flight.Key, out var current) && ReferenceEquals(current, flight)) statisticsFlights.Remove(flight.Key);
    }

    private async Task<IReadOnlyDictionary<string, ProjectKnowledgeStatistics>> ComputeStatisticsFlightAsync(List<string> ids, CancellationToken cancellationToken)
    {
        await statisticsGate.WaitAsync(cancellationToken);
        try
        {
            return await ReadInterruptiblyAsync(async connection =>
            {
                // One read transaction: the counts and the version they are cached under come from the same snapshot.
                await using var tx = connection.BeginTransaction(deferred: true);
                var version = await ReadStatisticsVersionAsync(connection, tx, cancellationToken);
                if (TryGetCachedStatistics(ids, version) is { } waited) return waited;
                var computed = await ComputeStatisticsAsync(connection, tx, ids, cancellationToken);
                await tx.CommitAsync(cancellationToken);
                var now = Environment.TickCount64;
                foreach (var item in computed) statistics[item.ProjectId] = new CachedStatistics(version, now, item);
                return (IReadOnlyDictionary<string, ProjectKnowledgeStatistics>)computed.ToDictionary(s => s.ProjectId, StringComparer.Ordinal);
            }, cancellationToken);
        }
        finally
        {
            statisticsGate.Release();
        }
    }

    /// <summary>One statistics computation and the requests waiting for it (guarded by the lock on the flights).</summary>
    private sealed class StatisticsFlight(string key)
    {
        private readonly CancellationTokenSource stop = new();
        public string Key { get; } = key;
        public Task<IReadOnlyDictionary<string, ProjectKnowledgeStatistics>> Task { get; set; } = default!;
        public int Waiters { get; set; }
        public bool Cancelled { get; private set; }
        public CancellationToken Token => stop.Token;

        public void Cancel()
        {
            Cancelled = true;
            stop.Cancel();
        }
    }

    /// <summary>The gate of the statistics computations (tests hold it to keep requests waiting).</summary>
    internal SemaphoreSlim StatisticsGateForTesting => statisticsGate;

    /// <summary>Statistics computations running now (tests: a computation nobody waits for anymore is stopped).</summary>
    internal int StatisticsComputationsRunning
    {
        get { lock (statisticsFlights) return statisticsFlights.Count; }
    }

    /// <summary>Longest time a cached statistics entry is served without recomputing (bounds staleness after external writes that bump no version).</summary>
    internal static readonly TimeSpan StatisticsMaxAge = TimeSpan.FromMinutes(5);

    /// <summary>Number of statistics computations (tests: repeated requests between writes must hit the cache).</summary>
    internal int StatisticsComputations => Volatile.Read(ref statisticsComputations);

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

    private async Task<StatisticsVersion> ReadStatisticsVersionAsync(SqliteConnection connection, SqliteTransaction? tx, CancellationToken cancellationToken)
    {
        // Embedding writes do not bump the generation: the newest embedding id (rowid, O(log n)) covers them across processes,
        // the write counter covers every write of this process (pruned embeddings included).
        var writes = Volatile.Read(ref writeCounter.Value);
        var generation = await ReadGenerationAsync(connection, tx, cancellationToken);
        var embedding = await connection.ExecuteScalarAsync<long?>(new CommandDefinition("SELECT MAX(id) FROM kn_embeddings",
            transaction: tx, cancellationToken: cancellationToken)) ?? 0;
        return new StatisticsVersion(generation, embedding, writes);
    }

    private async Task<List<ProjectKnowledgeStatistics>> ComputeStatisticsAsync(SqliteConnection connection, SqliteTransaction tx, IReadOnlyList<string> projectIds,
        CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref statisticsComputations);
        var args = new { projectIds };
        async Task<ILookup<string, CountByKey>> Grouped(string sql) =>
            (await connection.QueryAsync<(string ProjectId, string Key, long Count)>(new CommandDefinition(sql, args, tx, cancellationToken: cancellationToken)))
            .ToLookup(r => r.ProjectId, r => new CountByKey(r.Key, r.Count));
        async Task<Dictionary<string, long>> Counts(string sql) =>
            (await connection.QueryAsync<(string ProjectId, long Count)>(new CommandDefinition(sql, args, tx, cancellationToken: cancellationToken)))
            .ToDictionary(r => r.ProjectId, r => r.Count);

        // Documents: counts per kind, content size and the last indexing time in one pass.
        var documents = (await connection.QueryAsync<(string ProjectId, string Kind, long Count, long Bytes, long LastIndexed)>(new CommandDefinition(
            DocumentsByKindSql, args, tx, cancellationToken: cancellationToken))).ToLookup(r => r.ProjectId);
        var entitiesByKind = await Grouped("SELECT project_id, kind, COUNT(*) FROM kn_entities WHERE project_id IN @projectIds GROUP BY project_id, kind");
        var relationsByCertainty = await Grouped(RelationsByCertaintySql);
        var embeddingsByModel = await Grouped(EmbeddedChunksByModelSql);
        var chunks = await Counts("SELECT project_id, COUNT(*) FROM kn_chunks WHERE project_id IN @projectIds GROUP BY project_id");
        var sections = await Counts("SELECT project_id, COUNT(*) FROM kn_sections WHERE project_id IN @projectIds GROUP BY project_id");
        var unresolved = await Counts("SELECT project_id, COUNT(*) FROM kn_relations WHERE project_id IN @projectIds AND resolution IN ('unresolved','ambiguous') GROUP BY project_id");
        return projectIds.Select(p =>
        {
            var docs = documents[p].ToList();
            var byCertainty = relationsByCertainty[p].Select(c => new CountByKey(((Certainty)int.Parse(c.Key, CultureInfo.InvariantCulture)).ToWire(), c.Count)).ToList();
            var embeddings = embeddingsByModel[p].ToList();
            return new ProjectKnowledgeStatistics
            {
                ProjectId = p,
                Documents = docs.Sum(d => d.Count),
                Chunks = chunks.GetValueOrDefault(p),
                Entities = entitiesByKind[p].Sum(c => c.Count),
                Relations = byCertainty.Sum(c => c.Count),
                UnresolvedRelations = unresolved.GetValueOrDefault(p),
                Sections = sections.GetValueOrDefault(p),
                EmbeddedChunks = embeddings.Count == 0 ? 0 : embeddings.Max(e => e.Count),
                ContentBytes = docs.Sum(d => d.Bytes),
                DocumentsByKind = docs.Select(d => new CountByKey(d.Kind, d.Count)).OrderByDescending(c => c.Count).ToList(),
                EntitiesByKind = entitiesByKind[p].OrderByDescending(c => c.Count).ToList(),
                RelationsByCertainty = byCertainty,
                EmbeddingsByModel = embeddings,
                LastIndexedAt = docs.Count == 0 ? null : KnowledgeRows.FromUnixMs(docs.Max(d => d.LastIndexed)),
            };
        }).ToList();
    }

    /// <summary>
    /// Documents per kind with their size and newest indexing time, from the covering index <c>ix_kn_documents_project_kind_stats</c>
    /// (knowledge schema version 3). Read from the rows, SQLite walks every document's content to reach the columns after it: 15 to 20
    /// seconds on a project with 47 000 documents; from the index a few milliseconds.
    /// </summary>
    internal const string DocumentsByKindSql =
        "SELECT project_id, kind, COUNT(*), COALESCE(SUM(size_bytes),0), MAX(indexed_at) FROM kn_documents WHERE project_id IN @projectIds GROUP BY project_id, kind";

    /// <summary>
    /// Relations per certainty (containment excluded), from the covering index <c>ix_kn_relations_project_kind_certainty</c> (knowledge
    /// schema version 3): a million relations are counted in well under a second instead of 15 to 40 seconds of row reads.
    /// </summary>
    internal const string RelationsByCertaintySql =
        "SELECT project_id, CAST(certainty AS TEXT), COUNT(*) FROM kn_relations WHERE project_id IN @projectIds AND kind <> 'contains' GROUP BY project_id, certainty";

    /// <summary>
    /// Embedded chunks per model: the models (a loose index scan over <c>ix_kn_embeddings_model_id</c>), then one unique-index
    /// lookup (model_key, text_hash) per chunk. Joining on text_hash alone cannot use that index and scans every embedding for
    /// every chunk (chunks × embeddings rows: hours of CPU on a project with 100 000 chunks). CROSS JOIN fixes the join order.
    /// </summary>
    internal const string EmbeddedChunksByModelSql = """
        WITH RECURSIVE models(model_key) AS (
            SELECT MIN(model_key) FROM kn_embeddings
            UNION ALL
            SELECT (SELECT MIN(e.model_key) FROM kn_embeddings e WHERE e.model_key > models.model_key) FROM models WHERE models.model_key IS NOT NULL)
        SELECT c.project_id, m.model_key, COUNT(*)
        FROM models m CROSS JOIN kn_chunks c CROSS JOIN kn_embeddings e
        WHERE m.model_key IS NOT NULL AND c.project_id IN @projectIds AND e.model_key = m.model_key AND e.text_hash = c.text_hash
        GROUP BY c.project_id, m.model_key
        """;

    /// <summary>Cache key of the statistics: any write in between changes at least one component.</summary>
    private readonly record struct StatisticsVersion(long Generation, long MaxEmbeddingId, long Writes);

    private sealed record CachedStatistics(StatisticsVersion Version, long ComputedAt, ProjectKnowledgeStatistics Value);

    public async Task<StorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        long? size = null;
        if (File.Exists(builder.DataSource))
        {
            size = new FileInfo(builder.DataSource).Length;
            var wal = builder.DataSource + "-wal";
            if (File.Exists(wal)) size += new FileInfo(wal).Length;
        }
        await Task.CompletedTask;
        return new StorageInfo("SQLite", size, $"SQLite file {builder.DataSource} (WAL, FTS5, in-process vector search)");
    }

    public async Task<long> GetGenerationAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken);
        return await ReadGenerationAsync(connection, null, cancellationToken);
    }

    // ------------------------------------------------------------------ helpers

    private static Task BumpGenerationAsync(SqliteConnection connection, SqliteTransaction tx, CancellationToken cancellationToken) =>
        connection.ExecuteAsync(new CommandDefinition("UPDATE kn_meta SET value = CAST(CAST(value AS INTEGER) + 1 AS TEXT) WHERE key = 'generation'",
            transaction: tx, cancellationToken: cancellationToken));

    /// <param name="projectColumn">The column the project filter applies to (<c>d.project_id</c> where only document columns may be read).</param>
    private static void AppendFilter(StringBuilder sql, SqliteCommand command, KnowledgeFilter filter, string projectColumn = "c.project_id")
    {
        sql.Append(" AND ").Append(projectColumn).Append(" IN (").Append(AddList(command, "$fp", filter.ProjectIds.Cast<object>())).Append(')');
        if (filter.DocumentKinds is { Count: > 0 }) sql.Append(" AND d.kind IN (").Append(AddList(command, "$fk", filter.DocumentKinds.Cast<object>())).Append(')');
        if (filter.SourceIds is { Count: > 0 }) sql.Append(" AND d.source_id IN (").Append(AddList(command, "$fs", filter.SourceIds.Select(s => (object)s.ToString()))).Append(')');
        if (filter.Branch is not null) { sql.Append(" AND d.git_branch = $fbranch"); command.Parameters.AddWithValue("$fbranch", filter.Branch); }
        if (filter.PathPrefix is not null)
        {
            sql.Append(" AND (d.path LIKE $fpath ESCAPE '\\' OR (d.source_name || '/' || d.path) LIKE $fpath ESCAPE '\\')");
            command.Parameters.AddWithValue("$fpath", EscapeLike(filter.PathPrefix) + "%");
        }
        if (filter.Scope is { } scope) { sql.Append(" AND d.scope = $fscope"); command.Parameters.AddWithValue("$fscope", scope.ToString()); }
        if (filter.CommittedOnly) sql.Append(" AND d.uncommitted = 0");
    }

    /// <summary>Restricts entity/relation rows by their evidence document (alias <c>d</c>).</summary>
    private static void AppendEvidence(StringBuilder sql, SqliteCommand command, EvidenceFilter? evidence)
    {
        if (evidence is null) return;
        if (evidence.Branch is not null) { sql.Append(" AND d.git_branch = $ebranch"); command.Parameters.AddWithValue("$ebranch", evidence.Branch); }
        if (evidence.ApprovedOnly) { sql.Append(" AND d.scope = $escope"); command.Parameters.AddWithValue("$escope", nameof(KnowledgeScope.Approved)); }
        if (evidence.CommittedOnly) sql.Append(" AND d.uncommitted = 0");
    }

    private static string AddList(SqliteCommand command, string prefix, IEnumerable<object> values)
    {
        var names = new List<string>();
        var i = 0;
        foreach (var value in values)
        {
            var name = prefix + i.ToString(CultureInfo.InvariantCulture);
            command.Parameters.AddWithValue(name, value);
            names.Add(name);
            i++;
        }
        return names.Count == 0 ? "NULL" : string.Join(',', names);
    }

    private static string EscapeLike(string? value) =>
        (value ?? "").Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    private static string? Truncate(string? value, int max) => value is null || value.Length <= max ? value : value[..max];

    private static SqliteCommand Prepare(SqliteConnection connection, SqliteTransaction tx, string sql, params string[] parameters)
    {
        var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = sql;
        foreach (var p in parameters) command.Parameters.Add(new SqliteParameter { ParameterName = p });
        return command;
    }

    private static async Task Execute(SqliteCommand command, CancellationToken cancellationToken, params object?[] values)
    {
        for (var i = 0; i < values.Length; i++) command.Parameters[i].Value = values[i] ?? DBNull.Value;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<List<T>> ReadAsync<T>(SqliteCommand command, CancellationToken cancellationToken)
    {
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var parser = reader.GetRowParser<T>();
        var list = new List<T>();
        while (await reader.ReadAsync(cancellationToken)) list.Add(parser(reader));
        return list;
    }
}

internal static class DynamicParametersExtensions
{
    public static DynamicParameters Also(this DynamicParameters parameters, Action<DynamicParameters> configure)
    {
        configure(parameters);
        return parameters;
    }
}
