namespace ContextIndex.Core.Storage;

/// <summary>Write side of the knowledge index. Implemented per database provider.</summary>
public interface IKnowledgeIndexWriter
{
    Task<IReadOnlyList<StoredDocumentState>> GetDocumentStatesAsync(string projectId, Guid sourceId, CancellationToken cancellationToken);
    /// <summary>Replaces content, chunks, sections and file-analyzer facts of a document atomically. Returns the document id.</summary>
    Task<long> UpsertDocumentAsync(DocumentWrite document, CancellationToken cancellationToken);
    /// <summary>Updates revision metadata of an unchanged document.</summary>
    Task UpdateDocumentRevisionAsync(long documentId, DateTimeOffset? modifiedAt, string? changeToken, string? gitBranch, string? gitCommit, bool uncommitted, CancellationToken cancellationToken);
    /// <summary>Replaces facts that a corpus analyzer or the linker produced for documents (scoped by origin).</summary>
    Task ReplaceAnalysisAsync(IReadOnlyList<AnalysisReplacement> replacements, CancellationToken cancellationToken);
    Task DeleteDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken);
    Task DeleteSourceAsync(string projectId, Guid sourceId, CancellationToken cancellationToken);
    /// <summary>Distinct source folder ids that still have indexed documents in a project.</summary>
    Task<IReadOnlyList<Guid>> GetSourceIdsAsync(string projectId, CancellationToken cancellationToken);
    Task DeleteProjectAsync(string projectId, CancellationToken cancellationToken);
    Task<string?> GetDocumentContentAsync(long documentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<EmbeddingWorkItem>> GetPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, int limit, CancellationToken cancellationToken);
    Task<long> CountPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken);
    /// <summary>Stores vectors for chunks of <paramref name="projectId"/> (the project selects the database; vectors are shared by text hash within it).</summary>
    Task StoreEmbeddingsAsync(string projectId, string modelKey, int dimensions, IReadOnlyList<(string TextHash, float[] Vector)> vectors, CancellationToken cancellationToken);
    /// <summary>Removes vectors whose model is not in <paramref name="activeModelKeys"/> or whose text is no longer referenced.</summary>
    Task<int> PruneEmbeddingsAsync(IReadOnlyCollection<string> activeModelKeys, CancellationToken cancellationToken);

    Task<IReadOnlyList<EntityCatalogItem>> GetEntityCatalogAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<RelationTargetItem>> GetRelationTargetsAsync(string projectId, CancellationToken cancellationToken);
    Task UpdateResolutionsAsync(IReadOnlyList<RelationResolution> resolutions, CancellationToken cancellationToken);
    /// <summary>Streams (documentId, chunk text) of the given document kinds for mention inference.</summary>
    IAsyncEnumerable<(long DocumentId, int StartLine, string Text)> StreamChunkTextsAsync(string projectId, IReadOnlyCollection<long>? documentIds, IReadOnlyCollection<string> documentKinds, CancellationToken cancellationToken);
    /// <summary>Document id → (document key, sections) for mention attribution.</summary>
    Task<IReadOnlyList<(long DocumentId, string DocumentKey, string Kind)>> ListDocumentKeysAsync(string projectId, CancellationToken cancellationToken);

    /// <summary>Index metadata of a project (analyzer state, linker fingerprints) in the project's database.</summary>
    Task<string?> GetMetaAsync(string projectId, string key, CancellationToken cancellationToken);
    Task SetMetaAsync(string projectId, string key, string value, CancellationToken cancellationToken);

    /// <summary>
    /// The version of the knowledge of the database that holds <paramref name="projectId"/>: the database's identity and change
    /// counter, which every write of documents, facts or resolutions raises (meta values and vectors do not). Equal values mean no
    /// knowledge of the database changed in between. Null when unknown (callers must then assume a change).
    /// </summary>
    Task<string?> GetProjectKnowledgeVersionAsync(string projectId, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}

/// <summary>Read side of the knowledge index. All queries are scoped to explicitly passed (access-checked) projects.</summary>
public interface IKnowledgeIndexReader
{
    Task<IReadOnlyList<ChunkScore>> KeywordSearchAsync(KeywordSearchRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<ChunkScore>> VectorSearchAsync(VectorSearchRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<ChunkRecord>> GetChunksAsync(IReadOnlyCollection<long> chunkIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<ChunkRecord>> GetDocumentChunksAsync(long documentId, CancellationToken cancellationToken);
    Task<DocumentRecord?> GetDocumentAsync(long documentId, bool includeContent, CancellationToken cancellationToken);
    Task<IReadOnlyList<DocumentRecord>> GetDocumentsAsync(IReadOnlyCollection<long> documentIds, CancellationToken cancellationToken);
    Task<DocumentRecord?> FindDocumentByPathAsync(string projectId, string path, bool includeContent, CancellationToken cancellationToken);
    Task<IReadOnlyList<DocumentRecord>> ListDocumentsAsync(DocumentListQuery query, CancellationToken cancellationToken);
    Task<IReadOnlyList<EntityRecord>> FindEntitiesAsync(EntityQuery query, CancellationToken cancellationToken);
    Task<IReadOnlyList<RelationRecord>> GetRelationsAsync(RelationQuery query, CancellationToken cancellationToken);
    /// <summary>
    /// Relations of the queried projects that the linker resolved, through a project link, to an entity of another project
    /// (explicit cross-project resolution; <see cref="RelationRecord.ResolvedProjectId"/> differs from the relation's project).
    /// Ordered by id and bounded by <see cref="CrossProjectRelationQuery.Limit"/> per database.
    /// </summary>
    Task<IReadOnlyList<RelationRecord>> GetCrossProjectRelationsAsync(CrossProjectRelationQuery query, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Cross-project relation queries are not supported by this knowledge reader.");
    Task<IReadOnlyList<SectionRecord>> GetSectionsAsync(string projectId, long? documentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProjectKnowledgeStatistics>> GetStatisticsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken);
    Task<StorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken);
    /// <summary>Monotonic counter that changes whenever indexed knowledge changes (cache invalidation).</summary>
    Task<long> GetGenerationAsync(CancellationToken cancellationToken);
}

/// <summary>Creates/upgrades the provider schema.</summary>
public interface IKnowledgeSchemaInitializer
{
    /// <summary>Creates the schema of a database ContextIndex has just created, or checks and repairs a current one (no upgrades).</summary>
    Task InitializeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Checks the knowledge schema version (<c>kn_meta.schema_version</c>): creates the schema of a new database, refuses a database
    /// written by a newer version or with invalid version metadata (<see cref="KnowledgeSchemaException"/>), and upgrades an older
    /// one only when <paramref name="policy"/> allows it (SQLite: after a verified file backup).
    /// </summary>
    Task EnsureSchemaAsync(KnowledgeSchemaPolicy policy, CancellationToken cancellationToken) => InitializeAsync(cancellationToken);
}

/// <summary>What a process may do with knowledge databases whose schema is older than this build (docs/UPGRADING.md).</summary>
/// <param name="AllowUpgrade">Upgrade older knowledge databases (web host, <c>contextindex migrate</c>); false for ordinary CLI commands and the stdio MCP server.</param>
/// <param name="AllowUpgradeWithoutBackup">Also upgrade databases ContextIndex cannot back up itself (PostgreSQL): the operator confirmed a backup.</param>
public sealed record KnowledgeSchemaPolicy(bool AllowUpgrade, bool AllowUpgradeWithoutBackup)
{
    public static KnowledgeSchemaPolicy NoUpgrades { get; } = new(false, false);
}

/// <summary>A knowledge database cannot be used with this build (newer schema, invalid metadata, or an upgrade that is not allowed here).</summary>
public sealed class KnowledgeSchemaException(string message) : InvalidOperationException(message);

/// <summary>Row counts of one project's knowledge, used to validate migrations.</summary>
public sealed record KnowledgeCounts
{
    public long Documents { get; init; }
    public long Chunks { get; init; }
    public long Sections { get; init; }
    public long Entities { get; init; }
    public long Relations { get; init; }
    public long ResolvedRelations { get; init; }
    /// <summary>Vectors of the project's chunk texts per model key.</summary>
    public IReadOnlyDictionary<string, long> EmbeddingsByModel { get; init; } = new Dictionary<string, long>();
    public long ContentBytes { get; init; }
    /// <summary>SHA-256 over the ordered (path, content hash) pairs of all documents.</summary>
    public string DocumentFingerprint { get; init; } = "";
}

public sealed record DocumentRow(long Id, string ProjectId, string SourceId, string SourceName, string Path, string DocumentKey, string Title, string Kind,
    string? Numbering, string? Language, string Content, string ContentHash, long SizeBytes, int LineCount, long? ModifiedAt, string? ChangeToken,
    string? GitBranch, string? GitCommit, bool Uncommitted, string Scope, string AnalyzerFingerprint, string AnalysisStatus, long IndexedAt);

public sealed record ChunkRow(long Id, long DocumentId, string ProjectId, int Ordinal, int StartLine, int EndLine, string? HeadingPath, string Text,
    string SearchText, string TextHash, int TokenEstimate);

public sealed record SectionRow(long Id, long DocumentId, string ProjectId, string SourceId, string? Numbering, string Title, int Level, int StartLine, int EndLine);

public sealed record EntityRow(long Id, long DocumentId, string ProjectId, string Key, string Kind, string Name, string? QualifiedName, string? ContainerKey,
    int StartLine, int EndLine, int Certainty, string? Signature, string? Description, string? Properties, string Origin);

public sealed record RelationRow(long Id, long DocumentId, string ProjectId, string FromKey, string ToKey, string Kind, int Certainty, int Line,
    string? Description, string? Properties, string Origin, string? ResolvedKey, string? ResolvedProjectId, string Resolution);

public sealed record EmbeddingRow(string ModelKey, string TextHash, int Dimensions, float[] Vector, long CreatedAt);

/// <summary>A self-contained part of a project's knowledge (documents with all their rows, or vectors, or metadata).</summary>
public sealed record KnowledgeBatch
{
    public IReadOnlyList<DocumentRow> Documents { get; init; } = [];
    public IReadOnlyList<ChunkRow> Chunks { get; init; } = [];
    public IReadOnlyList<SectionRow> Sections { get; init; } = [];
    public IReadOnlyList<EntityRow> Entities { get; init; } = [];
    public IReadOnlyList<RelationRow> Relations { get; init; } = [];
    public IReadOnlyList<EmbeddingRow> Embeddings { get; init; } = [];
    public IReadOnlyList<KeyValuePair<string, string>> Meta { get; init; } = [];
    public int RowCount => Documents.Count + Chunks.Count + Sections.Count + Entities.Count + Relations.Count + Embeddings.Count + Meta.Count;
}

/// <summary>
/// Bulk export and import of one project's knowledge between databases (Method B of a storage migration). Imports keep
/// the row identifiers, so documents, chunks, facts and their relationships keep their ids within the new database.
/// </summary>
public interface IKnowledgeTransfer
{
    IAsyncEnumerable<KnowledgeBatch> ExportProjectAsync(string projectId, int documentsPerBatch, CancellationToken cancellationToken);
    /// <summary>Writes a batch exported from another database (the target must not contain the project yet).</summary>
    Task ImportAsync(KnowledgeBatch batch, CancellationToken cancellationToken);
    /// <summary>Called once after the last batch (identity sequences, vector indexes, generation counter).</summary>
    Task CompleteImportAsync(CancellationToken cancellationToken);
    Task<KnowledgeCounts> CountProjectAsync(string projectId, CancellationToken cancellationToken);
    /// <summary>Approximate bytes used by the project (content, chunks, vectors), for disk-space estimates.</summary>
    Task<long> EstimateProjectBytesAsync(string projectId, CancellationToken cancellationToken);
}
