// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge;

// ---------------------------------------------------------------- Search

public static class SearchModes
{
    public const string Hybrid = "hybrid";
    public const string Keyword = "keyword";
    public const string Semantic = "semantic";

    public static bool IsValid(string? mode) => mode is Hybrid or Keyword or Semantic;
}

public sealed record SearchRequest
{
    public required string Query { get; init; }
    public string Mode { get; init; } = SearchModes.Hybrid;
    /// <summary>Projects to search. Null/empty = all projects the caller can read.</summary>
    public IReadOnlyList<string>? Projects { get; init; }
    /// <summary>Also search projects linked from the requested projects (cross-project dependencies).</summary>
    public bool IncludeLinkedProjects { get; init; }
    public IReadOnlyList<string>? DocumentKinds { get; init; }
    public string? Branch { get; init; }
    public string? PathPrefix { get; init; }
    /// <summary>Only approved (central) knowledge, excluding local working copies.</summary>
    public bool ApprovedOnly { get; init; }
    /// <summary>Exclude documents with uncommitted local changes.</summary>
    public bool CommittedOnly { get; init; }
    public int Page { get; init; } = 1;
    public int? PageSize { get; init; }
    public bool GroupByDocument { get; init; } = true;
    public bool IncludeRelatedEntities { get; init; } = true;
    /// <summary>
    /// Collapse passages that occur identically in several of the searched projects (vendored or copied files) into the
    /// best-ranked result, listing the other locations in <see cref="SearchResultItem.AlsoFoundIn"/>. Off by default.
    /// </summary>
    public bool CollapseDuplicates { get; init; }
    /// <summary>
    /// Operation recorded in the usage statistics. Searches count as <c>search</c> (statistics, search quality, model performance); the
    /// typeahead of the global search records <c>quick_search</c>, so that its keystrokes do not count as searches.
    /// </summary>
    public string UsageOperation { get; init; } = "search";
    /// <summary>
    /// Let the selected search reranker (extension point <c>search-reranker</c>) re-order the leading results. On by default; the typeahead of
    /// the global search and the search warm-up turn it off.
    /// </summary>
    public bool Rerank { get; init; } = true;
}

public sealed record SearchResultItem
{
    public required long DocumentId { get; init; }
    public required long ChunkId { get; init; }
    public required string ProjectId { get; init; }
    public required string Source { get; init; }
    public required string Path { get; init; }
    public required string Title { get; init; }
    public required string Kind { get; init; }
    public string? HeadingPath { get; init; }
    public int StartLine { get; init; }
    public int EndLine { get; init; }
    public required string Excerpt { get; init; }
    public int ExcerptStartLine { get; init; }
    public int ExcerptEndLine { get; init; }
    public double Score { get; init; }
    /// <summary>keyword | semantic | hybrid (matched by both).</summary>
    public required string MatchedBy { get; init; }
    public string? Branch { get; init; }
    public string? Commit { get; init; }
    public bool Uncommitted { get; init; }
    public string Scope { get; init; } = "local";
    public int OtherMatchesInDocument { get; init; }
    /// <summary>Display name of the originating project.</summary>
    public string? ProjectName { get; init; }
    /// <summary>Database of the originating project: sqlite, postgresql, shared-sqlite or shared-postgresql.</summary>
    public string? Storage { get; init; }
    /// <summary>Citation of the source: <c>project/source/path:start-end</c>.</summary>
    public string? Citation { get; init; }
    /// <summary>Identical passages in other searched projects (collapsed into this result).</summary>
    public IReadOnlyList<DuplicateLocation> AlsoFoundIn { get; init; } = [];
    /// <summary>The result is a passage of an attachment (PDF, Office file, image): what it is, its page, slide or sheet, preview and download URLs.</summary>
    public AttachmentInfo? Attachment { get; init; }
    /// <summary>Images and files the passage shows or links (Markdown, HTML), with the indexed attachment when it is in the index.</summary>
    public IReadOnlyList<AttachmentReference> Attachments { get; init; } = [];
    /// <summary>
    /// True when the search reranker placed this result (it was among the reranked top-k); null otherwise. <see cref="Score"/> stays the
    /// fused relevance.
    /// </summary>
    public bool? Reranked { get; init; }
    /// <summary>The reranker's own score of the result, when it gave one (higher is better; comparable within one search only).</summary>
    public double? RerankScore { get; init; }
}

/// <summary>An identical passage found in another project.</summary>
public sealed record DuplicateLocation(string ProjectId, string Source, string Path, int StartLine, long DocumentId);

/// <summary>A project that a search included, with the outcome for it.</summary>
public sealed record SearchedProject
{
    public required string Id { get; init; }
    public string? Name { get; init; }
    /// <summary>sqlite, postgresql, shared-sqlite or shared-postgresql.</summary>
    public string? Storage { get; init; }
    /// <summary>searched | failed.</summary>
    public required string Status { get; init; }
    public string? Error { get; init; }
}

public sealed record RelatedEntitySummary(string Key, string Kind, string Name, string ProjectId, long DocumentId, string Location,
    IReadOnlyList<string> Relations);

public sealed record SearchResponse
{
    public required string Query { get; init; }
    public required string ModeRequested { get; init; }
    public required string ModeUsed { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalResults { get; init; }
    public bool HasMore { get; init; }
    public IReadOnlyList<string> ProjectsSearched { get; init; } = [];
    public IReadOnlyList<SearchResultItem> Results { get; init; } = [];
    public IReadOnlyList<RelatedEntitySummary> RelatedEntities { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public long ElapsedMs { get; init; }
    /// <summary>Every project the search included, with its database and whether it could be searched.</summary>
    public IReadOnlyList<SearchedProject> Projects { get; init; } = [];
    /// <summary>Projects whose database failed or timed out: their results are missing (partial result).</summary>
    public IReadOnlyList<ProjectFailure> FailedProjects { get; init; } = [];
    public bool Partial => FailedProjects.Count > 0;
    /// <summary>What the search reranker did (extension point <c>search-reranker</c>); null when no reranker is selected for the projects.</summary>
    public SearchRerankInfo? Reranking { get; init; }
}

/// <summary>The search reranker's part in a search.</summary>
public sealed record SearchRerankInfo
{
    /// <summary>applied (the reranker ordered the leading results), fallback (it was not used this time) or skipped (not needed).</summary>
    public required string Status { get; init; }
    /// <summary>The reranker's key (<c>&lt;plugin id&gt;/&lt;extension id&gt;</c>); null when the projects use different rerankers.</summary>
    public string? Reranker { get; init; }
    /// <summary>The reranker's display name.</summary>
    public string? Name { get; init; }
    /// <summary>The results handed to the reranker (at most the setting SearchRerankTopK).</summary>
    public int Candidates { get; init; }
    /// <summary>Time of the reranker's call in milliseconds.</summary>
    public long DurationMs { get; init; }
    /// <summary>
    /// Why the fused order was kept: timeout, failed, refused, invalid-output (fallback), mixed-selection, too-few-results or beyond-top-k
    /// (skipped); null when applied.
    /// </summary>
    public string? Reason { get; init; }
}

// ---------------------------------------------------------------- Documents

public sealed record DocumentSummary
{
    public required long DocumentId { get; init; }
    public required string ProjectId { get; init; }
    public required string Source { get; init; }
    public required string Path { get; init; }
    public required string Title { get; init; }
    public required string Kind { get; init; }
    public string? Numbering { get; init; }
    public string? Language { get; init; }
    public int LineCount { get; init; }
    public long SizeBytes { get; init; }
    public string? Branch { get; init; }
    public string? Commit { get; init; }
    public bool Uncommitted { get; init; }
    public string Scope { get; init; } = "local";
    public DateTimeOffset IndexedAt { get; init; }
    public DateTimeOffset? ModifiedAt { get; init; }
    public string AnalysisStatus { get; init; } = "ok";
}

public sealed record DocumentContent
{
    public required DocumentSummary Document { get; init; }
    public int StartLine { get; init; }
    public int EndLine { get; init; }
    public int TotalLines { get; init; }
    public bool Truncated { get; init; }
    /// <summary>When truncated, the line to request next.</summary>
    public int? NextStartLine { get; init; }
    public required string Content { get; init; }
    public IReadOnlyList<OutlineItem>? Outline { get; init; }
    /// <summary>
    /// The document is an attachment (PDF, Office file, image): <see cref="Content"/> is its extracted text; the original file is downloaded with
    /// <see cref="AttachmentInfo.DownloadUrl"/> or a short-lived link (<see cref="DownloadLink"/>).
    /// </summary>
    public AttachmentInfo? Attachment { get; init; }
    /// <summary>A short-lived download link of the attachment (MCP <c>get_document</c>: agents never receive the raw bytes); null otherwise.</summary>
    public AttachmentDownloadLink? DownloadLink { get; init; }
}

public sealed record OutlineItem(string? Numbering, string Title, int Level, int StartLine, int EndLine);

// ---------------------------------------------------------------- Hierarchy

public sealed record HierarchyRequest
{
    public required string ProjectId { get; init; }
    public long? DocumentId { get; init; }
    public string? NumberingPrefix { get; init; }
    public bool IncludeUnnumbered { get; init; }
    public int MaxDepth { get; init; } = 6;
    public int MaxNodes { get; init; } = 500;
}

public sealed record HierarchyNode
{
    public required long SectionId { get; init; }
    public required long DocumentId { get; init; }
    public required string Path { get; init; }
    public string? Numbering { get; init; }
    public required string Title { get; init; }
    public int Level { get; init; }
    public int StartLine { get; init; }
    public int EndLine { get; init; }
    /// <summary>structural (same document) | same-directory | source (same source folder) | none (root or missing).</summary>
    public string ParentResolution { get; init; } = "none";
    public IReadOnlyList<string> Issues { get; init; } = [];
    public List<HierarchyNode> Children { get; init; } = [];
}

public sealed record HierarchyIssue(string Type, long SectionId, string Path, string? Numbering, string Message, IReadOnlyList<string> Candidates);

public sealed record HierarchyResponse
{
    public required string ProjectId { get; init; }
    public IReadOnlyList<HierarchyNode> Roots { get; init; } = [];
    public IReadOnlyList<HierarchyIssue> Issues { get; init; } = [];
    public int TotalSections { get; init; }
    public int ReturnedNodes { get; init; }
    public bool Truncated { get; init; }
    public string Note { get; init; } = "Documentation hierarchy derived from heading numbering and document structure. It is not a code dependency graph.";
}

// ---------------------------------------------------------------- Graph

/// <summary>
/// Evidence and certainty filters of the entity, graph and table queries. Facts (entity definitions and relations) are
/// stored per evidence document; a fact counts when at least one of its evidence documents passes the evidence filters
/// (mixed evidence: a relation found in a committed and in an uncommitted file passes <see cref="CommittedOnly"/> via
/// the committed file, and only that evidence is returned).
/// </summary>
public sealed record GraphFilter
{
    /// <summary>Only facts with evidence from documents indexed from this Git branch.</summary>
    public string? Branch { get; init; }
    /// <summary>Only facts with evidence from approved (central) source folders.</summary>
    public bool ApprovedOnly { get; init; }
    /// <summary>Only facts with evidence from committed content (excludes uncommitted local changes).</summary>
    public bool CommittedOnly { get; init; }
    /// <summary>
    /// Weakest certainty to include: verified, documented (default) or inferred. Overrides <c>includeInferred</c> when set.
    /// </summary>
    public string? MinimumCertainty { get; init; }
    /// <summary>Legacy switch, equivalent to <c>MinimumCertainty = inferred</c>.</summary>
    public bool IncludeInferred { get; init; }

    public static GraphFilter Default { get; } = new();
}

public sealed record EntitySearchRequest
{
    public string? Name { get; init; }
    public bool Exact { get; init; }
    public IReadOnlyList<string>? Kinds { get; init; }
    public IReadOnlyList<string>? Projects { get; init; }
    /// <summary>Only entities defined in documents of this Git branch.</summary>
    public string? Branch { get; init; }
    /// <summary>Only entities defined in approved (central) source folders.</summary>
    public bool ApprovedOnly { get; init; }
    /// <summary>Only entities defined in committed content.</summary>
    public bool CommittedOnly { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

/// <summary>
/// Where a fact was found: document, lines and certainty, plus the evidence document's provenance — source scope
/// (<c>local</c> or <c>approved</c>), Git branch and commit, and whether the file had uncommitted local changes.
/// </summary>
public sealed record EntityLocation(long DocumentId, string ProjectId, string Source, string Path, int StartLine, int EndLine, string Certainty,
    string Scope = "local", string? Branch = null, string? Commit = null, bool Uncommitted = false);

public sealed record EntitySummary
{
    public required string Key { get; init; }
    public required string Kind { get; init; }
    public required string Name { get; init; }
    public string? QualifiedName { get; init; }
    public required IReadOnlyList<string> Projects { get; init; }
    public required EntityLocation PrimaryLocation { get; init; }
    public int Definitions { get; init; }
    /// <summary>Strongest certainty among the definitions.</summary>
    public required string Certainty { get; init; }
    /// <summary>Every (returned) definition comes from a file with uncommitted local changes.</summary>
    public bool UncommittedOnly { get; init; }
    /// <summary>Every (returned) definition comes from a local (not approved) source folder.</summary>
    public bool LocalOnly { get; init; }
}

public sealed record EntityDefinition
{
    public required EntityLocation Location { get; init; }
    public string? Signature { get; init; }
    public string? Description { get; init; }
    public IReadOnlyDictionary<string, string>? Properties { get; init; }
    public string Origin { get; init; } = "";
}

public sealed record RelationshipItem
{
    public required string Kind { get; init; }
    public required string Direction { get; init; }
    public required string OtherKey { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? OtherProjectId { get; init; }
    public string? OtherName { get; init; }
    public string? OtherKind { get; init; }
    public required string Certainty { get; init; }
    /// <summary>exact | name | ambiguous | unresolved | external | pending.</summary>
    public required string Resolution { get; init; }
    public required EntityLocation Evidence { get; init; }
    public string? Description { get; init; }
    public bool CrossProject { get; init; }
    /// <summary>All evidence of this relationship (same from, kind and target) in the result is uncommitted local change.</summary>
    public bool UncommittedOnly { get; init; }
    /// <summary>All evidence of this relationship in the result comes from local (not approved) source folders.</summary>
    public bool LocalOnly { get; init; }
}

public sealed record EntityDetails
{
    public required EntitySummary Entity { get; init; }
    public IReadOnlyList<EntityDefinition> Definitions { get; init; } = [];
    public IReadOnlyList<RelationshipItem> Outgoing { get; init; } = [];
    public IReadOnlyList<RelationshipItem> Incoming { get; init; } = [];
    public IReadOnlyList<EntitySummary> Children { get; init; } = [];
    public bool Truncated { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = [];
}

public enum TraversalDirection { Downstream, Upstream, Both }

public sealed record TraceRequest
{
    public required string Key { get; init; }
    public IReadOnlyList<string>? Projects { get; init; }
    public TraversalDirection Direction { get; init; } = TraversalDirection.Downstream;
    public int? Depth { get; init; }
    public IReadOnlyList<string>? RelationKinds { get; init; }
    public bool IncludeInferred { get; init; }
    public bool IncludeUnresolved { get; init; }
    public int? MaxNodes { get; init; }
    /// <summary>verified, documented (default) or inferred; overrides <see cref="IncludeInferred"/> when set.</summary>
    public string? MinimumCertainty { get; init; }
    /// <summary>Only relations/entities with evidence from this Git branch.</summary>
    public string? Branch { get; init; }
    /// <summary>Only relations/entities with evidence from approved (central) source folders.</summary>
    public bool ApprovedOnly { get; init; }
    /// <summary>Only relations/entities with evidence from committed content.</summary>
    public bool CommittedOnly { get; init; }

    public GraphFilter ToFilter() => new()
    {
        Branch = Branch, ApprovedOnly = ApprovedOnly, CommittedOnly = CommittedOnly, MinimumCertainty = MinimumCertainty, IncludeInferred = IncludeInferred,
    };
}

public sealed record GraphNode
{
    public required string Key { get; init; }
    public required string Kind { get; init; }
    public required string Name { get; init; }
    public IReadOnlyList<string> Projects { get; init; } = [];
    public int Distance { get; init; }
    public bool Resolved { get; init; } = true;
    public EntityLocation? Location { get; init; }
    /// <summary>The entity is only defined in files with uncommitted local changes.</summary>
    public bool UncommittedOnly { get; init; }
    /// <summary>The entity is only defined in local (not approved) source folders.</summary>
    public bool LocalOnly { get; init; }
}

public sealed record GraphEdge
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? TargetProjectId { get; init; }
    public required string From { get; init; }
    public required string To { get; init; }
    public required string Kind { get; init; }
    public required string Certainty { get; init; }
    public required string Resolution { get; init; }
    public required EntityLocation Evidence { get; init; }
    public bool CrossProject { get; init; }
    /// <summary>All evidence of this relation (same from, kind and target) in the result is uncommitted local change.</summary>
    public bool UncommittedOnly { get; init; }
    /// <summary>All evidence of this relation in the result comes from local (not approved) source folders.</summary>
    public bool LocalOnly { get; init; }
}

public sealed record GraphCompleteness
{
    public bool Truncated { get; init; }
    public int UnresolvedReferences { get; init; }
    public int AmbiguousReferences { get; init; }
    public int ExcludedInferredEdges { get; init; }
    public bool CyclesDetected { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = [];
    public bool IsComplete => !Truncated && UnresolvedReferences == 0 && AmbiguousReferences == 0;
}

public sealed record GraphResult
{
    public required GraphNode Root { get; init; }
    public required string Direction { get; init; }
    public int Depth { get; init; }
    public IReadOnlyList<GraphNode> Nodes { get; init; } = [];
    public IReadOnlyList<GraphEdge> Edges { get; init; } = [];
    public IReadOnlyList<IReadOnlyList<string>> Cycles { get; init; } = [];
    public IReadOnlyList<GraphEdge> UnresolvedEdges { get; init; } = [];
    public required GraphCompleteness Completeness { get; init; }
    public string IncludedCertainty { get; init; } = "verified,documented";
}

public sealed record ImpactRequest
{
    public required string Key { get; init; }
    public IReadOnlyList<string>? Projects { get; init; }
    public int? Depth { get; init; }
    public bool IncludeInferred { get; init; }
    public int? MaxNodes { get; init; }
    public bool IncludeDiagram { get; init; }
    /// <summary>verified, documented (default) or inferred; overrides <see cref="IncludeInferred"/> when set.</summary>
    public string? MinimumCertainty { get; init; }
    /// <summary>Only relations/entities with evidence from this Git branch.</summary>
    public string? Branch { get; init; }
    /// <summary>Only relations/entities with evidence from approved (central) source folders.</summary>
    public bool ApprovedOnly { get; init; }
    /// <summary>Only relations/entities with evidence from committed content.</summary>
    public bool CommittedOnly { get; init; }

    public GraphFilter ToFilter() => new()
    {
        Branch = Branch, ApprovedOnly = ApprovedOnly, CommittedOnly = CommittedOnly, MinimumCertainty = MinimumCertainty, IncludeInferred = IncludeInferred,
    };
}

public sealed record ImpactItem
{
    public required GraphNode Entity { get; init; }
    public int Distance { get; init; }
    /// <summary>Weakest certainty along the dependency path.</summary>
    public required string PathCertainty { get; init; }
    /// <summary>At least one relation on the dependency path is backed only by uncommitted local changes.</summary>
    public bool PathUncommitted { get; init; }
    /// <summary>Human-readable dependency chain from the affected entity to the changed target.</summary>
    public required string Explanation { get; init; }
    public IReadOnlyList<GraphEdge> Path { get; init; } = [];
}

public sealed record ImpactGroup(string Kind, int Count, IReadOnlyList<ImpactItem> Items);

public sealed record ImpactReport
{
    public required GraphNode Target { get; init; }
    public IReadOnlyList<GraphNode> IncludedParts { get; init; } = [];
    public IReadOnlyList<string> AffectedProjects { get; init; } = [];
    public IReadOnlyList<ImpactGroup> Groups { get; init; } = [];
    public IReadOnlyList<GraphEdge> UnresolvedEdges { get; init; } = [];
    public IReadOnlyList<IReadOnlyList<string>> Cycles { get; init; } = [];
    public required GraphCompleteness Completeness { get; init; }
    public string IncludedCertainty { get; init; } = "verified,documented";
    public string? Mermaid { get; init; }
    public string Disclaimer { get; init; } =
        "Derived from indexed, source-backed evidence only. Absence of a result does not prove absence of a dependency.";
}

// ---------------------------------------------------------------- Tables

public sealed record TableColumnInfo
{
    public required string Name { get; init; }
    public string? DataType { get; init; }
    public bool? Nullable { get; init; }
    public bool PrimaryKey { get; init; }
    public bool ForeignKey { get; init; }
    public string? References { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string> Sources { get; init; } = [];
}

public sealed record TableDetails
{
    public required EntitySummary Table { get; init; }
    public IReadOnlyList<EntityDefinition> Definitions { get; init; } = [];
    public IReadOnlyList<TableColumnInfo> Columns { get; init; } = [];
    public IReadOnlyList<RelationshipItem> ForeignKeys { get; init; } = [];
    public IReadOnlyList<RelationshipItem> ReferencedBy { get; init; } = [];
    public IReadOnlyList<RelationshipItem> Indexes { get; init; } = [];
    public IReadOnlyList<RelationshipItem> Triggers { get; init; } = [];
    public IReadOnlyList<RelationshipItem> UsedBy { get; init; } = [];
    public IReadOnlyList<RelationshipItem> Documentation { get; init; } = [];
    public IReadOnlyList<string> Notes { get; init; } = [];
}

// ---------------------------------------------------------------- Projects

public sealed record ProjectFolderInfo
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public bool Enabled { get; init; }
    public string? Path { get; init; }
    public required string GitMode { get; init; }
    public string? GitRef { get; init; }
    public string Scope { get; init; } = "local";
    public DateTimeOffset? LastIndexedAt { get; init; }
    public string? LastIndexedBranch { get; init; }
    public string? LastIndexedCommit { get; init; }
}

public sealed record ProjectInformation
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }
    public bool Enabled { get; init; }
    public string IndexingMode { get; init; } = "";
    public IReadOnlyList<ProjectFolderInfo> Folders { get; init; } = [];
    public IReadOnlyList<string> LinkedProjects { get; init; } = [];
    public long Documents { get; init; }
    public long Chunks { get; init; }
    public long Entities { get; init; }
    public long Relations { get; init; }
    public long UnresolvedRelations { get; init; }
    public long EmbeddedChunks { get; init; }
    public IReadOnlyDictionary<string, long> DocumentsByKind { get; init; } = new Dictionary<string, long>();
    public IReadOnlyDictionary<string, long> EntitiesByKind { get; init; } = new Dictionary<string, long>();
    public IReadOnlyDictionary<string, long> RelationsByCertainty { get; init; } = new Dictionary<string, long>();
    public DateTimeOffset? LastIndexedAt { get; init; }
    public string? LastRunStatus { get; init; }
    public string? EmbeddingModel { get; init; }
    /// <summary>The project's knowledge database: sqlite, postgresql, shared-sqlite or shared-postgresql (no location or credentials).</summary>
    public string? Storage { get; init; }
    /// <summary>
    /// Sub-projects found in the indexed build manifests (names, types and ecosystems; only for a single project). The full structure
    /// (dependencies, entry points, tests, folder tree) comes from <see cref="Projects.ProjectStructureService"/> (MCP <c>get_project_structure</c>).
    /// </summary>
    public Projects.SubProjectsSummary? SubProjects { get; init; }
}

// ---------------------------------------------------------------- JSON values

/// <summary>A JSON value of an indexed document by JSON Pointer (get_json_value; read-only).</summary>
public sealed record JsonValueResponse
{
    public required DocumentSummary Document { get; init; }
    public required ContextIndex.Core.Text.Json.JsonPointerValue Value { get; init; }
}
