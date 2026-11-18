namespace ContextIndex.Domain;

public sealed record SourceDocument(string Id, string ProjectId, string Path, string Title,
    string? Numbering, string Content, string Sha256, DateTimeOffset UpdatedAt);
public sealed record DocumentChunk(string Id, string DocumentId, string ProjectId, string Text,
    int StartLine, int EndLine);
public sealed record KnowledgeEntity(string Id, string ProjectId, string DocumentId,
    string Kind, string Name, int Line);
public sealed record KnowledgeRelation(string Id, string ProjectId, string FromEntityId,
    string ToEntityId, string Kind, string EvidenceDocumentId, int Line, bool Confirmed);
public sealed record SearchHit(string DocumentId, string ProjectId, string Path, string Title,
    string Text, int StartLine, int EndLine, double Score, string Source);
public sealed record IndexResult(int Processed, int Skipped, int Failed, IReadOnlyList<string> Errors);
public sealed record ProjectDefinition(string Id, string Name, string RootPath, bool Enabled = true, string SourceId = "default", bool IncludeCode = true);
public sealed record IndexOptions(int ChunkTargetLines = 45, int MaxBytesPerFile = 2_000_000,
    bool IncludeCode = true);

public sealed record ProjectIndexStatistics(string ProjectId, long Documents, long Chunks, long Entities, long Relations, long Vectors);

public sealed record HierarchyDocument(string Id, string ProjectId, string Path, string Title, string? Numbering);
