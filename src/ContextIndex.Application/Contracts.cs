using ContextIndex.Domain;
namespace ContextIndex.Application;
public interface IKnowledgeStore
{
    Task InitializeAsync(CancellationToken ct = default);
    Task UpsertDocumentAsync(SourceDocument doc, IReadOnlyList<DocumentChunk> chunks,
        IReadOnlyList<KnowledgeEntity> entities, IReadOnlyList<KnowledgeRelation> relations, CancellationToken ct = default);
    Task<SourceDocument?> FindDocumentAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<SearchHit>> SearchAsync(string query, string? projectId, int limit, CancellationToken ct = default);
    Task<IReadOnlyList<KnowledgeEntity>> FindEntitiesAsync(string name, string? projectId, CancellationToken ct = default);
    Task<IReadOnlyList<KnowledgeRelation>> FindRelationsAsync(string entityId, CancellationToken ct = default);
    Task<int> DocumentCountAsync(CancellationToken ct = default);
}
public interface IIndexStatistics
{
    Task<IReadOnlyList<ProjectIndexStatistics>> ReadProjectStatisticsAsync(CancellationToken ct = default);
}
public interface IIndexMaintenance
{
    Task<IReadOnlyList<string>> ListDocumentIdsAsync(string projectId, string sourceId, CancellationToken ct = default);
    Task DeleteDocumentsAsync(IReadOnlyList<string> documentIds, CancellationToken ct = default);
}
public interface IEmbeddingBackfill
{
    Task<int> BackfillAsync(string documentId, CancellationToken ct = default);
}
public interface IEmbeddingProvider
{
    string ModelId { get; }
    int Dimensions { get; }
    Task<float[]> EmbedAsync(string text, CancellationToken ct = default);
}
public interface IFileAnalyzer
{
    bool Supports(string extension);
    IReadOnlyList<KnowledgeEntity> ExtractEntities(SourceDocument document);
    IReadOnlyList<KnowledgeRelation> ExtractRelations(SourceDocument document, IReadOnlyList<KnowledgeEntity> entities);
}
public interface IIndexService
{
    Task<IndexResult> IndexDirectoryAsync(ProjectDefinition project, CancellationToken ct = default);
}

/// <summary>Optional explicit retrieval modes; Hybrid remains the default.</summary>
public interface ISearchModeStore
{
    Task<IReadOnlyList<SearchHit>> SearchWithModeAsync(string query, string? projectId, int limit, string mode, CancellationToken ct = default);
}

/// <summary>Retrieve a bounded, project-scoped virtual Wiki tree from heading numbering.</summary>
public interface IHierarchyStore
{
    Task<IReadOnlyList<HierarchyDocument>> ListHierarchyAsync(string projectId, CancellationToken ct = default);
}
