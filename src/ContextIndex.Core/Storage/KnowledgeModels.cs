using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;

namespace ContextIndex.Core.Storage;

/// <summary>Current index state of one document, used for incremental change detection.</summary>
public sealed record StoredDocumentState(
    long Id, string Path, string ContentHash, long SizeBytes, DateTimeOffset? ModifiedAt,
    string? ChangeToken, string AnalyzerFingerprint, string? GitCommit, bool Uncommitted);

/// <param name="TextHash">Hash of <see cref="Text.EmbeddingText.Compose"/>(document title, heading path, text).</param>
public sealed record ChunkWrite(int Ordinal, int StartLine, int EndLine, string Text, string SearchText,
    string TextHash, string? HeadingPath, int TokenEstimate);

/// <summary>Everything persisted for one document, applied atomically.</summary>
public sealed class DocumentWrite
{
    public long? ExistingId { get; init; }
    public required string ProjectId { get; init; }
    public required Guid SourceId { get; init; }
    public required string SourceName { get; init; }
    public required string Path { get; init; }
    public required string DocumentKey { get; init; }
    public required string Title { get; init; }
    /// <summary>File kind such as markdown, text, csharp, sql, dart, html.</summary>
    public required string Kind { get; init; }
    public string? Numbering { get; init; }
    public string? Language { get; init; }
    public required string Content { get; init; }
    public required string ContentHash { get; init; }
    public long SizeBytes { get; init; }
    public int LineCount { get; init; }
    public DateTimeOffset? ModifiedAt { get; init; }
    public string? ChangeToken { get; init; }
    public string? GitBranch { get; init; }
    public string? GitCommit { get; init; }
    public bool Uncommitted { get; init; }
    public KnowledgeScope Scope { get; init; }
    public required string AnalyzerFingerprint { get; init; }
    public string AnalysisStatus { get; init; } = "ok";
    public IReadOnlyList<ChunkWrite> Chunks { get; init; } = [];
    public IReadOnlyList<ExtractedSection> Sections { get; init; } = [];
    public IReadOnlyList<ExtractedEntity> Entities { get; init; } = [];
    public IReadOnlyList<ExtractedRelation> Relations { get; init; } = [];
}

/// <summary>Facts produced by a corpus analyzer (or the linker) that replace previous facts of the same origin.</summary>
public sealed record AnalysisReplacement(long DocumentId, string Origin,
    IReadOnlyList<ExtractedEntity> Entities, IReadOnlyList<ExtractedRelation> Relations)
{
    /// <summary>
    /// Leave the document's stored facts of <see cref="Origin"/> untouched when they already are exactly these (no entities and the
    /// same relations, in any order): the unchanged rows keep their ids and the linker's resolution, and nothing is written for them.
    /// </summary>
    public bool SkipIfUnchanged { get; init; }
}

public sealed record EmbeddingWorkItem(string TextHash, string Text);

public sealed record EntityCatalogItem(long Id, string ProjectId, long DocumentId, string Key, string Kind, string Name);

public sealed record RelationTargetItem(long Id, string ProjectId, string ToKey, string Kind, string? ResolvedKey, string? ResolvedProjectId, string Resolution);

public sealed record RelationResolution(long RelationId, string? ResolvedKey, string? ResolvedProjectId, string Resolution);

/// <summary>Common filters for retrieval. <see cref="ProjectIds"/> is mandatory and must already be access-checked.</summary>
public sealed record KnowledgeFilter
{
    public required IReadOnlyCollection<string> ProjectIds { get; init; }
    public IReadOnlyCollection<string>? DocumentKinds { get; init; }
    public IReadOnlyCollection<Guid>? SourceIds { get; init; }
    public string? Branch { get; init; }
    public string? PathPrefix { get; init; }
    public KnowledgeScope? Scope { get; init; }
    /// <summary>Exclude documents with uncommitted local changes.</summary>
    public bool CommittedOnly { get; init; }
}

public sealed record KeywordSearchRequest(string Query, KnowledgeFilter Filter, int Limit)
{
    /// <summary>When set, projects whose database fails are reported here instead of failing the whole search.</summary>
    public PartialFailureCollector? Failures { get; init; }
}

public sealed record VectorSearchRequest(string ModelKey, float[] Vector, KnowledgeFilter Filter, int Limit)
{
    /// <summary>When set, projects whose database fails are reported here instead of failing the whole search.</summary>
    public PartialFailureCollector? Failures { get; init; }
}

public sealed record ChunkScore(long ChunkId, long DocumentId, double Score);

/// <summary>
/// Keyword search of a full-text engine whose scores depend on the corpus statistics of its database: SQLite FTS5 computes the
/// BM25 inverse document frequency of every query term from the rows of that database only, so raw BM25 scores of a small and a
/// large database are not comparable (a term that occurs in half of a small project's chunks gets almost no weight there, but a
/// high weight in a large project). A search over several such databases collects <see cref="KeywordCorpusResult"/>s and
/// re-scores the hits with the statistics of all searched databases, as one index over all of them would.
/// </summary>
public interface IKeywordCorpusScoring
{
    Task<KeywordCorpusResult> KeywordSearchWithCorpusStatisticsAsync(KeywordSearchRequest request, CancellationToken cancellationToken);
}

/// <summary>Keyword hits of one database with the corpus statistics behind their scores.</summary>
/// <param name="Rows">Rows (chunks) of the database's full-text index.</param>
/// <param name="TermRows">Per query term (in the order of the engine's query terms): rows of the index that contain it.</param>
/// <param name="Hits">The hits with the term-frequency part of each term's BM25 contribution (the contribution without the IDF).</param>
public sealed record KeywordCorpusResult(long Rows, IReadOnlyList<long> TermRows, IReadOnlyList<KeywordTermHit> Hits)
{
    public static KeywordCorpusResult Empty { get; } = new(0, [], []);

    /// <summary>Total length (tokens) of all rows: with the hits' lengths, the re-scoring can use the corpus-wide average length (0: unknown).</summary>
    public double TotalLength { get; init; }

    /// <summary>How the term weights depend on the length of the chunk relative to the database's average length.</summary>
    public KeywordLengthNormalization Normalization { get; init; }

    /// <summary>BM25 parameters of SQLite FTS5's bm25() (fts5_aux.c).</summary>
    public const double Bm25K1 = 1.2, Bm25B = 0.75;

    /// <summary>
    /// A term weight computed with the database's average length <paramref name="localAverage"/>, re-normalized to
    /// <paramref name="globalAverage"/> (corpus-wide), for a chunk of <paramref name="length"/> tokens.
    /// </summary>
    public static double Renormalize(KeywordLengthNormalization normalization, double weight, double length, double localAverage, double globalAverage)
    {
        if (weight <= 0 || length <= 0 || localAverage <= 0 || globalAverage <= 0) return weight;
        switch (normalization)
        {
            case KeywordLengthNormalization.Bm25:
            {
                // weight = f (k1 + 1) / (f + k1 L): recover the term frequency f with the local L, then apply the global one.
                var local = 1 - Bm25B + Bm25B * length / localAverage;
                var global = 1 - Bm25B + Bm25B * length / globalAverage;
                if (weight >= Bm25K1 + 1) return weight;
                var frequency = weight * Bm25K1 * local / (Bm25K1 + 1 - weight);
                return frequency * (Bm25K1 + 1) / (frequency + Bm25K1 * global);
            }
            case KeywordLengthNormalization.Divide:
                return weight * (1 - Bm25B + Bm25B * length / localAverage) / (1 - Bm25B + Bm25B * length / globalAverage);
            default:
                return weight;
        }
    }

    /// <summary>The BM25 inverse document frequency of SQLite FTS5 (fts5_aux.c): <c>ln((N − n + 0.5) / (n + 0.5))</c>, at least 1e-6.</summary>
    public static double Bm25Idf(long rows, long termRows)
    {
        var idf = Math.Log((rows - termRows + 0.5) / (termRows + 0.5));
        return idf <= 0 ? 1e-6 : idf;
    }
}

/// <param name="Hit">The hit with the database's own BM25 score.</param>
/// <param name="TermWeights">Per query term: the BM25 term-frequency factor of the hit (0 when the chunk does not contain the term).</param>
public sealed record KeywordTermHit(ChunkScore Hit, IReadOnlyList<double> TermWeights)
{
    /// <summary>Length of the chunk in tokens (0: unknown).</summary>
    public double Length { get; init; }
}

/// <summary>Length normalization of keyword term weights (<see cref="KeywordCorpusResult.Renormalize"/>).</summary>
public enum KeywordLengthNormalization
{
    /// <summary>Unknown or none: weights are used as returned.</summary>
    None,
    /// <summary>BM25: <c>f (k1 + 1) / (f + k1 (1 − b + b · length / average))</c> (SQLite FTS5).</summary>
    Bm25,
    /// <summary>Divided by <c>1 − b + b · length / average</c> (PostgreSQL).</summary>
    Divide,
}

public sealed record DocumentRecord
{
    public long Id { get; init; }
    public required string ProjectId { get; init; }
    public Guid SourceId { get; init; }
    public required string SourceName { get; init; }
    public required string Path { get; init; }
    public required string DocumentKey { get; init; }
    public required string Title { get; init; }
    public required string Kind { get; init; }
    public string? Numbering { get; init; }
    public string? Language { get; init; }
    public required string ContentHash { get; init; }
    public long SizeBytes { get; init; }
    public int LineCount { get; init; }
    public string? GitBranch { get; init; }
    public string? GitCommit { get; init; }
    public bool Uncommitted { get; init; }
    public KnowledgeScope Scope { get; init; }
    public DateTimeOffset? ModifiedAt { get; init; }
    public DateTimeOffset IndexedAt { get; init; }
    public string AnalysisStatus { get; init; } = "ok";
    public string? Content { get; init; }
}

public sealed record ChunkRecord(long Id, long DocumentId, int Ordinal, int StartLine, int EndLine, string Text,
    string? HeadingPath, string TextHash);

public sealed record EntityRecord
{
    public long Id { get; init; }
    public required string ProjectId { get; init; }
    public long DocumentId { get; init; }
    public required string DocumentPath { get; init; }
    public required string SourceName { get; init; }
    public required string Key { get; init; }
    public required string Kind { get; init; }
    public required string Name { get; init; }
    public string? QualifiedName { get; init; }
    public string? ContainerKey { get; init; }
    public int StartLine { get; init; }
    public int EndLine { get; init; }
    public Certainty Certainty { get; init; }
    public string? Signature { get; init; }
    public string? Description { get; init; }
    public string? PropertiesJson { get; init; }
    public string Origin { get; init; } = "";
    public string? GitCommit { get; init; }
    /// <summary>Branch, local-change flag and scope of the evidence document.</summary>
    public string? GitBranch { get; init; }
    public bool Uncommitted { get; init; }
    public KnowledgeScope Scope { get; init; }
}

public sealed record RelationRecord
{
    public long Id { get; init; }
    public required string ProjectId { get; init; }
    public long DocumentId { get; init; }
    public required string DocumentPath { get; init; }
    public required string SourceName { get; init; }
    public required string FromKey { get; init; }
    public required string ToKey { get; init; }
    public string? ResolvedKey { get; init; }
    public string? ResolvedProjectId { get; init; }
    /// <summary>exact | name | ambiguous | unresolved | pending</summary>
    public string Resolution { get; init; } = "pending";
    public required string Kind { get; init; }
    public Certainty Certainty { get; init; }
    public int Line { get; init; }
    public string? Description { get; init; }
    public string? PropertiesJson { get; init; }
    public string Origin { get; init; } = "";
    public string? GitCommit { get; init; }
    /// <summary>Branch, local-change flag and scope of the evidence document.</summary>
    public string? GitBranch { get; init; }
    public bool Uncommitted { get; init; }
    public KnowledgeScope Scope { get; init; }
    /// <summary>The effective target key: the resolved key when resolution succeeded, the raw key otherwise.</summary>
    public string TargetKey => ResolvedKey ?? ToKey;
}

public sealed record SectionRecord(long Id, long DocumentId, string ProjectId, Guid SourceId, string DocumentPath,
    string DocumentTitle, string? Numbering, string Title, int Level, int StartLine, int EndLine);

public sealed record EntityQuery
{
    public required IReadOnlyCollection<string> ProjectIds { get; init; }
    public string? NameContains { get; init; }
    public string? ExactName { get; init; }
    public IReadOnlyCollection<string>? Keys { get; init; }
    public IReadOnlyCollection<string>? Kinds { get; init; }
    public long? DocumentId { get; init; }
    public string? ContainerKey { get; init; }
    /// <summary>Only rows whose evidence document passes this filter.</summary>
    public EvidenceFilter? Evidence { get; init; }
    public int Offset { get; init; }
    public int Limit { get; init; } = 50;
}

/// <summary>
/// Restricts entity and relation rows by the document they were extracted from (their evidence): Git branch, approved
/// scope and committed state. Each row has exactly one evidence document, so a fact backed by several documents passes
/// when at least one of its rows passes.
/// </summary>
public sealed record EvidenceFilter
{
    public string? Branch { get; init; }
    public bool ApprovedOnly { get; init; }
    public bool CommittedOnly { get; init; }
    public bool IsEmpty => Branch is null && !ApprovedOnly && !CommittedOnly;

    public static EvidenceFilter? Create(string? branch, bool approvedOnly, bool committedOnly)
    {
        var filter = new EvidenceFilter { Branch = string.IsNullOrWhiteSpace(branch) ? null : branch.Trim(), ApprovedOnly = approvedOnly, CommittedOnly = committedOnly };
        return filter.IsEmpty ? null : filter;
    }
}

public enum RelationDirection { Outgoing, Incoming, Both }

public sealed record RelationQuery
{
    public required IReadOnlyCollection<string> ProjectIds { get; init; }
    public required IReadOnlyCollection<string> Keys { get; init; }
    public RelationDirection Direction { get; init; } = RelationDirection.Both;
    public IReadOnlyCollection<string>? Kinds { get; init; }
    /// <summary>Most uncertain certainty to include (inclusive).</summary>
    public Certainty MaxCertainty { get; init; } = Certainty.Documented;
    /// <summary>Only rows whose evidence document passes this filter.</summary>
    public EvidenceFilter? Evidence { get; init; }
    public int Limit { get; init; } = 2000;
}

/// <summary>Relations resolved to entities of other projects (see <see cref="IKnowledgeIndexReader.GetCrossProjectRelationsAsync"/>).</summary>
public sealed record CrossProjectRelationQuery
{
    /// <summary>Projects whose relations are read (access-checked).</summary>
    public required IReadOnlyCollection<string> ProjectIds { get; init; }
    /// <summary>Only relations resolved into these projects (null = any other project).</summary>
    public IReadOnlyCollection<string>? TargetProjectIds { get; init; }
    public IReadOnlyCollection<string>? Kinds { get; init; }
    /// <summary>Most uncertain certainty to include (inclusive).</summary>
    public Certainty MaxCertainty { get; init; } = Certainty.Documented;
    public EvidenceFilter? Evidence { get; init; }
    public int Limit { get; init; } = 2000;
    /// <summary>When set, projects whose database fails are reported here instead of failing the whole query.</summary>
    public PartialFailureCollector? Failures { get; init; }
}

public sealed record DocumentListQuery
{
    public required IReadOnlyCollection<string> ProjectIds { get; init; }
    public Guid? SourceId { get; init; }
    public string? PathPrefix { get; init; }
    public string? Kind { get; init; }
    public int Offset { get; init; }
    public int Limit { get; init; } = 100;
}

public sealed record CountByKey(string Key, long Count);

public sealed record ProjectKnowledgeStatistics
{
    public required string ProjectId { get; init; }
    public long Documents { get; init; }
    public long Chunks { get; init; }
    public long Entities { get; init; }
    public long Relations { get; init; }
    public long UnresolvedRelations { get; init; }
    public long Sections { get; init; }
    public long EmbeddedChunks { get; init; }
    public long ContentBytes { get; init; }
    public IReadOnlyList<CountByKey> DocumentsByKind { get; init; } = [];
    public IReadOnlyList<CountByKey> EntitiesByKind { get; init; } = [];
    public IReadOnlyList<CountByKey> RelationsByCertainty { get; init; } = [];
    public IReadOnlyList<CountByKey> EmbeddingsByModel { get; init; } = [];
    public DateTimeOffset? LastIndexedAt { get; init; }
}

public sealed record StorageInfo(string Provider, long? DatabaseSizeBytes, string Description);
