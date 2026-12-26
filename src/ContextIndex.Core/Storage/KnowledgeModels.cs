// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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

    /// <summary>A copy that replaces the document <paramref name="existingId"/> (null: insert or upsert by path).</summary>
    public DocumentWrite WithExistingId(long? existingId) => Copy(existingId, Chunks, ContentHash, AnalyzerFingerprint);

    /// <summary>A copy with other chunks (a streamed document written at once by a store without batch support).</summary>
    public DocumentWrite WithChunks(IReadOnlyList<ChunkWrite> chunks) => Copy(ExistingId, chunks, ContentHash, AnalyzerFingerprint);

    /// <summary>A copy with another content hash (a streamed document is stored as incomplete, with an empty hash, until its last chunk).</summary>
    public DocumentWrite WithContentHash(string contentHash) => Copy(ExistingId, Chunks, contentHash, AnalyzerFingerprint);

    /// <summary>The fingerprint of a streamed document whose chunks are still being written: never equal to a real one, so a run that was
    /// interrupted meanwhile leaves a document that the next run indexes again.</summary>
    public const string IncompleteFingerprint = "incomplete";

    /// <summary>The document row of a streamed write before its chunks: no chunks, an empty content hash and <see cref="IncompleteFingerprint"/>.</summary>
    public DocumentWrite AsIncomplete() => Copy(ExistingId, [], "", IncompleteFingerprint);

    /// <summary>
    /// The text is stored in the chunks only (<see cref="Content"/> is empty): a streamed large file. Its chunks are exact, contiguous slices of
    /// the text in ordinal order, so readers rebuild any line range from them (<see cref="IKnowledgeIndexReader.GetDocumentChunkPageAsync"/>).
    /// </summary>
    public bool ContentInChunks => Content.Length == 0 && SizeBytes > 0;

    private DocumentWrite Copy(long? existingId, IReadOnlyList<ChunkWrite> chunks, string contentHash, string analyzerFingerprint) => new()
    {
        ExistingId = existingId, ProjectId = ProjectId, SourceId = SourceId, SourceName = SourceName, Path = Path, DocumentKey = DocumentKey,
        Title = Title, Kind = Kind, Numbering = Numbering, Language = Language, Content = Content, ContentHash = contentHash, SizeBytes = SizeBytes,
        LineCount = LineCount, ModifiedAt = ModifiedAt, ChangeToken = ChangeToken, GitBranch = GitBranch, GitCommit = GitCommit,
        Uncommitted = Uncommitted, Scope = Scope, AnalyzerFingerprint = analyzerFingerprint, AnalysisStatus = AnalysisStatus, Chunks = chunks,
        Sections = Sections, Entities = Entities, Relations = Relations,
    };
}

/// <summary>Revision metadata of an unchanged document (<see cref="IKnowledgeIndexWriter.UpdateDocumentRevisionsAsync"/>).</summary>
public sealed record DocumentRevisionUpdate(long DocumentId, DateTimeOffset? ModifiedAt, string? ChangeToken, string? GitBranch, string? GitCommit,
    bool Uncommitted);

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

/// <summary>
/// A keyset page of chunks without a vector of a model (<see cref="IKnowledgeIndexWriter.GetPendingEmbeddingsPageAsync"/>): the chunks with
/// an id above <see cref="AfterChunkId"/> in id order, each text hash once. Every page costs only its own range of chunks (no rescan of the
/// chunks embedded before), and chunks stored while the embedding stage runs get higher ids, so a forward pass finds them.
/// </summary>
/// <param name="ExcludedFolders">
/// Folder names whose chunks are skipped (the opt-in embedding scope for huge projects; null or empty: none). A chunk is skipped when its
/// document path contains one of them as a whole path segment.
/// </param>
public sealed record EmbeddingWorkQuery(string ModelKey, IReadOnlyCollection<string> ProjectIds, long AfterChunkId, int Limit,
    IReadOnlyCollection<string>? ExcludedFolders = null);

/// <summary>A pending text of an <see cref="EmbeddingWorkQuery"/> page: the first chunk (lowest id in the page) with this text hash.</summary>
public sealed record EmbeddingWorkPageItem(long ChunkId, string TextHash, string Text);

/// <param name="NextAfterChunkId">The cursor of the next page (the highest chunk id this page covered).</param>
/// <param name="Exhausted">True when the page reached the end of the chunks that existed when it was read.</param>
public sealed record EmbeddingWorkPage(IReadOnlyList<EmbeddingWorkPageItem> Items, long NextAfterChunkId, bool Exhausted);

/// <summary>Where a keyset pass starts: the lowest chunk id without a vector (null: none) and the highest chunk id now.</summary>
public sealed record EmbeddingWorkStart(long? FirstPendingChunkId, long MaxChunkId);

/// <summary>
/// State of the approximate vector index of one model in a database that has one (PostgreSQL). Searches are exact unless the state is
/// <see cref="Ready"/>.
/// </summary>
public static class VectorIndexStates
{
    /// <summary>No approximate index for this model (small, or not supported): exact search.</summary>
    public const string None = "none";
    /// <summary>A bulk load is in progress: the index is built when it ends; exact search until then.</summary>
    public const string Deferred = "deferred";
    /// <summary>The index is being built (concurrently with searches and writes); exact search until it is valid.</summary>
    public const string Building = "building";
    /// <summary>The index exists and is valid; it is updated with every new vector.</summary>
    public const string Ready = "ready";
}

/// <summary>Vector index of one model in one project database.</summary>
public sealed record VectorIndexStatus(string ModelKey, int Dimensions, string State, long Vectors, string? Detail = null);

/// <summary>Options of a deferred vector index build.</summary>
/// <param name="Defer">Defer the build for bulk loads (setting VectorIndexDeferredBuild).</param>
/// <param name="DeferMinVectors">Loads of at least this many vectors are deferred.</param>
/// <param name="BuildMemoryMb">maintenance_work_mem for the build.</param>
public sealed record VectorIndexOptions(bool Defer = true, int DeferMinVectors = 20_000, int BuildMemoryMb = 512);

public sealed record EntityCatalogItem(long Id, string ProjectId, long DocumentId, string Key, string Kind, string Name);

public sealed record RelationTargetItem(long Id, string ProjectId, string ToKey, string Kind, string? ResolvedKey, string? ResolvedProjectId, string Resolution)
{
    public string? TargetProjectId { get; init; }
    /// <summary>The origin of the fact: <c>file</c>, <c>mentions</c> or <c>corpus:&lt;analyzer id&gt;</c> (which analyzer or plugin extracted the relation).</summary>
    public string Origin { get; init; } = "";
}

public sealed record RelationResolution(long RelationId, string? ResolvedKey, string? ResolvedProjectId, string Resolution);

/// <summary>Resolution values that the knowledge stores treat specially.</summary>
public static class KnowledgeResolutions
{
    /// <summary>
    /// An analyzer named a linked project as the target of the relation (plugin API 1.7) and the key does not exist there. The relation is not
    /// created: the row is kept inactive (invisible to every relation read and not counted as unresolved) so the next link run can revive it when
    /// the key appears.
    /// </summary>
    public const string TargetMissing = "target-missing";
}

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
    /// <summary>The connector's change identity of the indexed version (e.g. <c>blob:&lt;id&gt;</c> of a Git ref), used to read the original file again.</summary>
    public string? ChangeToken { get; init; }
    /// <summary>
    /// The tokens of the document's chunk texts as counted by the embedding model's tokenizer while indexing; null when not every chunk has a
    /// count (indexed by an older version, not embedded, or embedded by a server or plugin model).
    /// </summary>
    public long? TokenCount { get; init; }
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
    /// <summary>The linked project explicitly requested by the emitting analyzer, if any.</summary>
    public string? TargetProjectId { get; init; }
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
    /// <summary>Case-insensitive part of the name (and, with <see cref="NameContainsMatchesKeys"/>, of the key).</summary>
    public string? NameContains { get; init; }
    /// <summary>
    /// <see cref="NameContains"/> also matches the entity key (qualified names such as <c>sales.orders</c>, members of a matching
    /// container). Matching names alone reads the name index only; keys add a scan of the key index (much larger on big projects).
    /// </summary>
    public bool NameContainsMatchesKeys { get; init; } = true;
    public string? ExactName { get; init; }
    /// <summary>
    /// Orders rows by how well their name matches <see cref="ExactName"/> or <see cref="NameContains"/> (the same name, a name that
    /// starts with it, a name that contains it, a key-only match), then type definitions before members, then shorter names, certainty
    /// and key, so that a <see cref="Limit"/> keeps the best matches. Otherwise rows are ordered by certainty and key.
    /// </summary>
    public bool RankByName { get; init; }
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
