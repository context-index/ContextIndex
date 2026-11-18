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
    Task DeleteSourceAsync(Guid sourceId, CancellationToken cancellationToken);
    /// <summary>Distinct source folder ids that still have indexed documents in a project.</summary>
    Task<IReadOnlyList<Guid>> GetSourceIdsAsync(string projectId, CancellationToken cancellationToken);
    Task DeleteProjectAsync(string projectId, CancellationToken cancellationToken);
    Task<string?> GetDocumentContentAsync(long documentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<EmbeddingWorkItem>> GetPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, int limit, CancellationToken cancellationToken);
    Task<long> CountPendingEmbeddingsAsync(string modelKey, IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken);
    Task StoreEmbeddingsAsync(string modelKey, int dimensions, IReadOnlyList<(string TextHash, float[] Vector)> vectors, CancellationToken cancellationToken);
    /// <summary>Removes vectors whose model is not in <paramref name="activeModelKeys"/> or whose text is no longer referenced.</summary>
    Task<int> PruneEmbeddingsAsync(IReadOnlyCollection<string> activeModelKeys, CancellationToken cancellationToken);

    Task<IReadOnlyList<EntityCatalogItem>> GetEntityCatalogAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<RelationTargetItem>> GetRelationTargetsAsync(string projectId, CancellationToken cancellationToken);
    Task UpdateResolutionsAsync(IReadOnlyList<RelationResolution> resolutions, CancellationToken cancellationToken);
    /// <summary>Streams (documentId, chunk text) of the given document kinds for mention inference.</summary>
    IAsyncEnumerable<(long DocumentId, int StartLine, string Text)> StreamChunkTextsAsync(string projectId, IReadOnlyCollection<long>? documentIds, IReadOnlyCollection<string> documentKinds, CancellationToken cancellationToken);
    /// <summary>Document id → (document key, sections) for mention attribution.</summary>
    Task<IReadOnlyList<(long DocumentId, string DocumentKey, string Kind)>> ListDocumentKeysAsync(string projectId, CancellationToken cancellationToken);

    Task<string?> GetMetaAsync(string key, CancellationToken cancellationToken);
    Task SetMetaAsync(string key, string value, CancellationToken cancellationToken);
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
    Task<IReadOnlyList<SectionRecord>> GetSectionsAsync(string projectId, long? documentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProjectKnowledgeStatistics>> GetStatisticsAsync(IReadOnlyCollection<string> projectIds, CancellationToken cancellationToken);
    Task<StorageInfo> GetStorageInfoAsync(CancellationToken cancellationToken);
    /// <summary>Monotonic counter that changes whenever indexed knowledge changes (cache invalidation).</summary>
    Task<long> GetGenerationAsync(CancellationToken cancellationToken);
}

/// <summary>Creates/upgrades the provider schema.</summary>
public interface IKnowledgeSchemaInitializer
{
    Task InitializeAsync(CancellationToken cancellationToken);
}
