// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge.Explorer;

/// <summary>The four views of the architecture and graph explorer.</summary>
public static class ExplorerViews
{
    /// <summary>Directories, files and the dependencies between files (imports, references, calls, database usage, doc links).</summary>
    public const string Files = "files";
    /// <summary>Projects, modules, services, endpoints, workers, entry points, databases and the communication between them.</summary>
    public const string Architecture = "architecture";
    /// <summary>The neighbourhood of one entity: features, docs, classes, methods, tables, columns, keys, triggers, endpoints, diagrams.</summary>
    public const string Knowledge = "knowledge";
    /// <summary>Projects (each with its own database) and the relations resolved between them through project links.</summary>
    public const string CrossProject = "cross-project";

    public static readonly IReadOnlyList<string> All = [Files, Architecture, Knowledge, CrossProject];

    public static bool IsValid(string? view) => view is Files or Architecture or Knowledge or CrossProject;
}

/// <summary>
/// One explorer request. The server is stateless: the client sends the complete view state (path, expanded nodes, focus)
/// and receives a bounded graph. Nodes keep stable ids across requests, so the client can keep their positions.
/// </summary>
public sealed record ExplorerRequest
{
    /// <summary>Projects to include (each is authorized individually). Null/empty = every readable project (the file graph needs exactly one).</summary>
    public IReadOnlyList<string>? Projects { get; init; }
    /// <summary>
    /// files: a file (path within the project, <c>source/path</c> or document key) whose dependencies are shown;
    /// knowledge: the entity key or name at the centre; cross-project: a project whose cross-project relations are shown entity by entity.
    /// </summary>
    public string? Focus { get; init; }
    /// <summary>files: the directory (<c>source/path</c>) shown as the root of the tree.</summary>
    public string? Path { get; init; }
    /// <summary>
    /// Node ids to expand: directories and groups (files, architecture), files whose dependencies to add (files),
    /// entities whose neighbours to add (knowledge; prefix <c>out:</c> or <c>in:</c> for one direction) and projects (cross-project).
    /// </summary>
    public IReadOnlyList<string>? Expand { get; init; }
    /// <summary>Traversal depth from the focus (knowledge, files). Bounded by the server's graph depth limit.</summary>
    public int? Depth { get; init; }
    /// <summary>both (default), outgoing or incoming.</summary>
    public string? Direction { get; init; }
    /// <summary>Only nodes of these kinds (entity kinds; file kinds such as csharp or markdown in the file graph). The focus is always kept.</summary>
    public IReadOnlyList<string>? EntityKinds { get; init; }
    /// <summary>Only relations of these kinds.</summary>
    public IReadOnlyList<string>? RelationKinds { get; init; }
    /// <summary>verified, documented (default) or inferred.</summary>
    public string? MinimumCertainty { get; init; }
    /// <summary>Only facts with evidence from documents indexed from this Git branch.</summary>
    public string? Branch { get; init; }
    /// <summary>Only facts with evidence from approved (central) source folders.</summary>
    public bool ApprovedOnly { get; init; }
    /// <summary>Only facts with evidence from committed content.</summary>
    public bool CommittedOnly { get; init; }
    /// <summary>knowledge: also follow structural containment (table → columns, class → members, document → sections).</summary>
    public bool IncludeStructure { get; init; }
    /// <summary>Maximum nodes (bounded by the server's graph node limit).</summary>
    public int? MaxNodes { get; init; }
    /// <summary>Maximum edges (bounded; default four per node).</summary>
    public int? MaxEdges { get; init; }
}

/// <summary>A node of an explorer graph: an entity, a file, or a group (project, source folder, directory, module, layer).</summary>
public sealed record ExplorerNode
{
    /// <summary>Unique and stable id. Entities are project-qualified (<c>e:project|key</c>), so equal keys of different projects stay separate.</summary>
    public required string Id { get; init; }
    /// <summary>Entity kind (<c>class</c>, <c>table</c>, …), file kind (<c>csharp</c>, <c>markdown</c>, …) or group kind (<c>project</c>, <c>source</c>, <c>directory</c>, <c>module</c>).</summary>
    public required string Kind { get; init; }
    /// <summary>What the node is: entity, file, directory, source (source folder), project, module, external (target outside the view).</summary>
    public required string Category { get; init; }
    public required string Label { get; init; }
    /// <summary>Entity key (entities and files; null for synthetic groups).</summary>
    public string? Key { get; init; }
    public string? ProjectId { get; init; }
    /// <summary>Id of the containing group node (hierarchical grouping), or null at the top level.</summary>
    public string? Parent { get; init; }
    public bool IsGroup { get; init; }
    /// <summary>The group's members are not part of this response (expand it to load them).</summary>
    public bool Collapsed { get; init; }
    /// <summary>Number of members inside a group (recursive, including collapsed ones).</summary>
    public int MemberCount { get; init; }
    /// <summary>Members per kind (group summary).</summary>
    public IReadOnlyDictionary<string, int>? Counts { get; init; }
    /// <summary>Short human-readable summary (group contents, role).</summary>
    public string? Summary { get; init; }
    /// <summary>Architecture role: application, module, service, worker, api, endpoint, entry-point, data-access, database, client, feature, documentation, library.</summary>
    public string? Role { get; init; }
    /// <summary>How the role is known: verified (compiler-resolved base type), documented (declared in docs) or inferred (naming or folder convention).</summary>
    public string? RoleCertainty { get; init; }
    /// <summary>Strongest certainty among the entity's definitions.</summary>
    public string? Certainty { get; init; }
    /// <summary>Primary definition: document, lines and provenance (branch, commit, uncommitted, scope).</summary>
    public EntityLocation? Location { get; init; }
    /// <summary>False for references whose target is not indexed.</summary>
    public bool Resolved { get; init; } = true;
    /// <summary>The node the view is centred on.</summary>
    public bool Focus { get; init; }
    /// <summary>Hops from the focus (0 without a focus).</summary>
    public int Distance { get; init; }
    /// <summary>More members or neighbours can be loaded by expanding the node.</summary>
    public bool Expandable { get; init; }
    /// <summary>cross-project: the project's database (sqlite, postgresql, shared-sqlite, shared-postgresql).</summary>
    public string? Storage { get; init; }
    /// <summary>cross-project: ok, or failed when the project's database could not be queried.</summary>
    public string? Status { get; init; }
    /// <summary>The node is only backed by files with uncommitted local changes.</summary>
    public bool UncommittedOnly { get; init; }
    /// <summary>The node is only backed by local (not approved) source folders.</summary>
    public bool LocalOnly { get; init; }
    /// <summary>Further structured facts (source folders: gitMode, gitRef, branch, commit, scope; files: title, lines).</summary>
    public IReadOnlyDictionary<string, string>? Properties { get; init; }
}

/// <summary>One piece of evidence of a relationship: where it was found and how certain it is.</summary>
public sealed record ExplorerEvidence
{
    public required EntityLocation Location { get; init; }
    public required string FromKey { get; init; }
    public required string ToKey { get; init; }
    public string? FromName { get; init; }
    public string? ToName { get; init; }
    public required string Kind { get; init; }
    public required string Certainty { get; init; }
    /// <summary>exact | name | ambiguous | unresolved | external | pending | declared (project link).</summary>
    public required string Resolution { get; init; }
    /// <summary>The analyzer that produced the fact.</summary>
    public string? Origin { get; init; }
    public string? Description { get; init; }
}

/// <summary>
/// A relationship between two nodes. Edges between files, components or groups aggregate several entity relations of the
/// same kind; <see cref="Count"/> says how many and <see cref="Evidence"/> lists the strongest of them.
/// </summary>
public sealed record ExplorerEdge
{
    public required string Id { get; init; }
    public required string Source { get; init; }
    public required string Target { get; init; }
    public required string Kind { get; init; }
    /// <summary>Strongest certainty among the aggregated relations: verified, documented, inferred or unknown.</summary>
    public required string Certainty { get; init; }
    /// <summary>True when at least one aggregated relation is verified (parser/compiler evidence).</summary>
    public bool Verified { get; init; }
    /// <summary>True when every aggregated relation is only inferred (heuristic).</summary>
    public bool InferredOnly { get; init; }
    public string Resolution { get; init; } = "exact";
    /// <summary>Number of underlying relations (evidence rows).</summary>
    public int Count { get; init; } = 1;
    /// <summary>The edge summarizes relations of members (files of a directory, methods of a class).</summary>
    public bool Aggregated { get; init; }
    /// <summary>The relation crosses a project boundary (resolved through a project link).</summary>
    public bool CrossProject { get; init; }
    /// <summary>architecture: the edge connects different modules or projects (cross-module communication).</summary>
    public bool CrossBoundary { get; init; }
    /// <summary>The edge is part of a dependency cycle.</summary>
    public bool InCycle { get; init; }
    /// <summary>A project link configured by an administrator (cross-project map), not a relation found in sources.</summary>
    public bool Declared { get; init; }
    public bool UncommittedOnly { get; init; }
    public bool LocalOnly { get; init; }
    /// <summary>The strongest evidence rows (at most <see cref="ExplorerLimits.EvidencePerEdge"/>).</summary>
    public IReadOnlyList<ExplorerEvidence> Evidence { get; init; } = [];
}

/// <summary>How complete an explorer graph is: limits, truncation, unresolved references, cycles.</summary>
public sealed record ExplorerCompleteness
{
    public bool Truncated { get; init; }
    public int NodeLimit { get; init; }
    public int EdgeLimit { get; init; }
    /// <summary>Nodes that matched but were left out because of the node limit.</summary>
    public int OmittedNodes { get; init; }
    /// <summary>Edges that matched but were left out because of the edge limit or omitted nodes.</summary>
    public int OmittedEdges { get; init; }
    /// <summary>Nodes hidden by the entity-kind filter.</summary>
    public int FilteredNodes { get; init; }
    public bool DepthLimitReached { get; init; }
    /// <summary>The scan of a large project stopped at a server-side bound (files, entities or relations).</summary>
    public bool ScanLimitReached { get; init; }
    public int UnresolvedReferences { get; init; }
    public int ExcludedInferred { get; init; }
    public bool CyclesDetected { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = [];
    public bool IsComplete => !Truncated && !ScanLimitReached && UnresolvedReferences == 0;
}

/// <summary>A bounded graph for one explorer view.</summary>
public sealed record ExplorerGraph
{
    public required string View { get; init; }
    public IReadOnlyList<ExplorerNode> Nodes { get; init; } = [];
    public IReadOnlyList<ExplorerEdge> Edges { get; init; } = [];
    /// <summary>Id of the focus node, if any.</summary>
    public string? FocusId { get; init; }
    /// <summary>Dependency cycles (node ids, first node repeated at the end), at most 20.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Cycles { get; init; } = [];
    public required ExplorerCompleteness Completeness { get; init; }
    public string IncludedCertainty { get; init; } = "verified,documented";
    /// <summary>Every project the view included, with its database and whether it could be queried.</summary>
    public IReadOnlyList<SearchedProject> Projects { get; init; } = [];
    /// <summary>Projects whose database failed or timed out: their part of the graph is missing (partial result).</summary>
    public IReadOnlyList<ProjectFailure> FailedProjects { get; init; } = [];
    public bool Partial => FailedProjects.Count > 0;
    /// <summary>Kinds present in the result (for filters).</summary>
    public IReadOnlyList<string> NodeKinds { get; init; } = [];
    public IReadOnlyList<string> RelationKinds { get; init; } = [];
    /// <summary>Git branches of the evidence in the result (for the branch filter).</summary>
    public IReadOnlyList<string> Branches { get; init; } = [];
    public long ElapsedMs { get; init; }
    /// <summary>Change counter of the indexed knowledge the graph was computed from (cache validation).</summary>
    public long Generation { get; init; }
}

/// <summary>Values of <see cref="ExplorerNode.Category"/>.</summary>
public static class ExplorerCategories
{
    public const string Entity = "entity";
    public const string File = "file";
    public const string Directory = "directory";
    public const string Source = "source";
    public const string Project = "project";
    public const string Module = "module";
    public const string External = "external";
}

/// <summary>Values of <see cref="ExplorerNode.Role"/> (architecture map).</summary>
public static class ExplorerRoles
{
    public const string Application = "application";
    public const string Module = "module";
    public const string Service = "service";
    public const string Worker = "worker";
    public const string Api = "api";
    public const string Endpoint = "endpoint";
    public const string EntryPoint = "entry-point";
    public const string DataAccess = "data-access";
    public const string Database = "database";
    public const string Client = "client";
    public const string Feature = "feature";
    public const string Realtime = "realtime";
}

/// <summary>Server-side bounds of the explorer (in addition to the configurable graph depth and node limits).</summary>
public static class ExplorerLimits
{
    public const int EvidencePerEdge = 6;
    public const int MaxExpansions = 40;
    /// <summary>Documents listed per project for the file tree.</summary>
    public const int MaxFilesScanned = 20000;
    /// <summary>Files whose dependencies are computed in one request (the rest of the tree stays collapsed).</summary>
    public const int MaxFilesAnalyzed = 5000;
    /// <summary>Entity keys whose relations are read in one request.</summary>
    public const int MaxKeysScanned = 30000;
    /// <summary>Relation rows read in one request.</summary>
    public const int MaxRelationsScanned = 60000;
    /// <summary>Architecture components per project.</summary>
    public const int MaxComponentsPerProject = 400;
    public const int MaxCycles = 20;
    public const int KeyBatch = 400;
}
