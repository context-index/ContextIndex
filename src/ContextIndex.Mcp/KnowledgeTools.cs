// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Chat.Tools;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Knowledge.Explorer;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Hierarchy;
using ContextIndex.Modules.Knowledge.Projects;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using ModelContextProtocol.Protocol;

namespace ContextIndex.Mcp;

/// <summary>Resolves who is calling the MCP server (stdio: local process; HTTP: authenticated principal).</summary>
public interface IMcpAccessContext
{
    Task<AccessScope> GetScopeAsync(CancellationToken cancellationToken);
}

/// <summary>Local stdio server: read access to every project in the local index.</summary>
public sealed class LocalMcpAccessContext : IMcpAccessContext
{
    public Task<AccessScope> GetScopeAsync(CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalReader("mcp"));
}

/// <summary>The sections of the product documentation that match a query (<c>search_documentation</c>).</summary>
public sealed record DocumentationSearchResponse(string Query, IReadOnlyList<DocumentationSection> Results, string? Note);

/// <summary>
/// Read-only MCP tools. No tool modifies source files, documentation, Git history or configuration.
/// All results are scoped to the projects the caller may read and carry source citations (path + lines).
/// </summary>
[McpServerToolType]
public sealed partial class KnowledgeTools(IServiceProvider services)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>
    /// The SDK caches tool and prompt descriptors that reference the registering host on the serializer options.
    /// Give each registration its own resolver so System.Text.Json cannot share its metadata cache with the static payload options.
    /// </summary>
    public static JsonSerializerOptions NewToolSerializerOptions() => new(Json)
    {
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver(),
    };

    [McpServerTool(Name = "get_build_state", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Read this ContextIndex host's build state (official, development or modified).")]
    public string GetBuildState() => services.GetRequiredService<Infrastructure.Plugins.HostBuildState>().State;

    [McpServerTool(Name = "search_documentation", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Search ContextIndex's own documentation (the version of this server): how ContextIndex and its dashboard work, their pages, settings and features, installation, MCP, API and CLI. Use it first for every question about ContextIndex itself and give the page url with the answer; when no result covers the question, say that the documentation does not cover it instead of guessing. It never searches the user's projects (use search_knowledge for those).")]
    public Task<DocumentationSearchResponse> SearchDocumentation(
        [Description("Words to look for, e.g. add a project.")] string query,
        [Description("Language of the pages: en (default), de, fr, es, it, pt, tr, el or ar.")] string language = "en",
        [Description("Maximum sections (default 5, max 10).")] int limit = 5,
        CancellationToken cancellationToken = default) =>
        RunAsync("search_documentation", (_, sp) =>
        {
            var results = sp.GetRequiredService<IDocumentationSearch>().Search(query, language, Math.Clamp(limit, 1, 10));
            return Task.FromResult(new DocumentationSearchResponse(query, results,
                results.Count == 0 ? "The documentation does not cover this. Say so; do not guess a feature." : null));
        }, cancellationToken);

    [McpServerTool(Name = "search_knowledge", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Search indexed documentation and source code (hybrid keyword + semantic by default) in one, several or all accessible projects, even when they use different databases. Every result names its originating project (projectId, projectName), source, path, exact line numbers and a citation; failedProjects lists projects whose database could not be searched (partial result); reranking (present when a search reranker is configured) tells whether it re-ordered the leading results (status applied, fallback or skipped; reranked results carry reranked and rerankScore). Use get_document for full text. Queries may be in any language supported by the embedding model (e.g. English, German, French, Italian).")]
    public Task<SearchResponse> SearchKnowledge(
        [Description("Search query.")] string query,
        [Description("Project ids to search (one or several). Omit to search all projects you can access.")] string[]? projectIds = null,
        [Description("hybrid (default), keyword or semantic.")] string mode = "hybrid",
        [Description("1-based page number.")] int page = 1,
        [Description("Results per page (default 10, max 50).")] int pageSize = 10,
        [Description("Filter by document kind (markdown, text, html, csharp, sql, typescript, yaml, ...) or kind group: documentation (all documentation formats, also in folders indexed as code), code, schema, configuration.")] string[]? documentKinds = null,
        [Description("Only documents indexed from this Git branch.")] string? branch = null,
        [Description("Only paths starting with this prefix (relative path or source/relative path).")] string? pathPrefix = null,
        [Description("Also search projects linked from the selected projects (cross-project dependencies).")] bool includeLinkedProjects = false,
        [Description("Only approved/central knowledge (exclude local working copies).")] bool approvedOnly = false,
        [Description("Exclude documents with uncommitted local changes (Git working trees).")] bool committedOnly = false,
        [Description("Merge passages that occur identically in several projects into one result (other locations in alsoFoundIn).")] bool collapseDuplicates = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("search_knowledge", async (scope, sp) => await sp.GetRequiredService<SearchService>().SearchAsync(scope, new SearchRequest
        {
            Query = query, Mode = mode, Projects = projectIds, Page = page, PageSize = pageSize, DocumentKinds = documentKinds,
            Branch = branch, PathPrefix = pathPrefix, IncludeLinkedProjects = includeLinkedProjects, ApprovedOnly = approvedOnly,
            CommittedOnly = committedOnly, CollapseDuplicates = collapseDuplicates,
        }, cancellationToken), cancellationToken);

    [McpServerTool(Name = "get_document", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Read an indexed document (by documentId, or projectId + path) with line-range paging. Content is returned exactly as indexed with its 1-based start line. " +
                 "For an attachment (PDF, Word, PowerPoint, Excel file or image) content is its extracted text (parts start with lines such as 'Page 3', 'Slide 4 › Title', " +
                 "'Sheet Revenue'); attachment describes the file (format, size, pages or slides, image dimensions) and downloadLink is a short-lived link to the original " +
                 "file (no raw bytes are returned; the link is audited and expires after a few minutes).")]
    public Task<DocumentContent> GetDocument(
        [Description("Document id from a search result.")] long? documentId = null,
        [Description("Project id (with path).")] string? projectId = null,
        [Description("Path relative to the source folder, optionally prefixed with the source name (e.g. docs/orders.md).")] string? path = null,
        [Description("First line to return (1-based).")] int? startLine = null,
        [Description("Last line to return.")] int? endLine = null,
        [Description("Maximum lines (default 400, max 2000).")] int maxLines = 400,
        [Description("Include the heading outline.")] bool includeOutline = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_document", async (scope, sp) =>
        {
            var content = await sp.GetRequiredService<DocumentService>().GetAsync(scope, documentId, projectId, path, startLine, endLine, maxLines, includeOutline, cancellationToken);
            if (content.Attachment is not { } attachment) return content;
            // Attachments: metadata and a short-lived download link instead of the bytes (audited as attachment.download-link-issued).
            var link = await sp.GetRequiredService<ContextIndex.Modules.Knowledge.Attachments.AttachmentService>()
                .IssueLinkAsync(scope, attachment.DocumentId, inline: false, McpBaseUrl(sp), cancellationToken);
            return content with { DownloadLink = link };
        }, cancellationToken);

    /// <summary>The server's address for absolute links: <c>ContextIndex:PublicBaseUrl</c>, else the HTTP request of a remote MCP session.</summary>
    internal static string? McpBaseUrl(IServiceProvider sp)
    {
        var configured = sp.GetService<ContextIndex.Infrastructure.Configuration.ContextIndexOptions>()?.PublicBaseUrl;
        if (!string.IsNullOrWhiteSpace(configured)) return configured.TrimEnd('/');
        var request = sp.GetService<Microsoft.AspNetCore.Http.IHttpContextAccessor>()?.HttpContext?.Request;
        return request is { Host.HasValue: true } ? $"{request.Scheme}://{request.Host}{request.PathBase}" : null;
    }

    [McpServerTool(Name = "get_json_value", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Read one value of an indexed JSON document by JSON Pointer (RFC 6901, e.g. /cases/12/result) without reading the whole file: its JSON text as indexed (truncated at maxCharacters), type, line range, size, value hash and the pointers of its first members or elements to drill down. Search results of JSON files carry the pointer of each chunk as their heading path; JSON value entities (kind json_value) carry it as their qualified name.")]
    public Task<JsonValueResponse> GetJsonValue(
        [Description("JSON Pointer of the value, e.g. /cases/12/result (empty: the whole document).")] string pointer = "",
        [Description("Document id from a search result.")] long? documentId = null,
        [Description("Project id (with path).")] string? projectId = null,
        [Description("Path relative to the source folder, optionally prefixed with the source name (e.g. docs/evidence.json).")] string? path = null,
        [Description("Characters of the value's JSON text to return at most (default 20000, max 200000).")] int maxCharacters = 20_000,
        [Description("Pointers of the first members or elements to list (default 50, max 500).")] int maxChildren = 50,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_json_value", (scope, sp) => sp.GetRequiredService<DocumentService>()
            .GetJsonValueAsync(scope, documentId, projectId, path, pointer, maxCharacters, maxChildren, cancellationToken), cancellationToken);

    [McpServerTool(Name = "get_document_hierarchy", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Documentation hierarchy derived from numbered headings (e.g. 1.2.3) and document structure, with missing/ambiguous parent detection. Not a code dependency graph.")]
    public Task<HierarchyResponse> GetDocumentHierarchy(
        [Description("Project id.")] string projectId,
        [Description("Restrict to one document (includes unnumbered headings).")] long? documentId = null,
        [Description("Return only the subtree of this numbering, e.g. 1.2.")] string? numberingPrefix = null,
        [Description("Include unnumbered headings.")] bool includeUnnumbered = false,
        [Description("Maximum tree depth (default 6).")] int maxDepth = 6,
        [Description("Maximum nodes (default 300, max 5000).")] int maxNodes = 300,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_document_hierarchy", (scope, sp) => sp.GetRequiredService<HierarchyService>().GetAsync(scope, new HierarchyRequest
        {
            ProjectId = projectId, DocumentId = documentId, NumberingPrefix = numberingPrefix, IncludeUnnumbered = includeUnnumbered,
            MaxDepth = maxDepth, MaxNodes = maxNodes,
        }, cancellationToken), cancellationToken);

    [McpServerTool(Name = "get_table_details", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Consolidated database table/view details: columns, primary/foreign keys, indexes, triggers, code and SQL that read or write it, and documentation — each with source provenance (scope, branch, commit, uncommitted) and certainty.")]
    public Task<TableDetails> GetTableDetails(
        [Description("Table name or key, e.g. Orders, dbo.Orders or table:dbo.orders.")] string table,
        [Description("Restrict to these projects.")] string[]? projectIds = null,
        [Description("Include inferred (potential) usages such as text mentions.")] bool includeInferred = false,
        [Description(MinimumCertaintyDescription)] string? minimumCertainty = null,
        [Description(BranchDescription)] string? branch = null,
        [Description(ApprovedOnlyDescription)] bool approvedOnly = false,
        [Description(CommittedOnlyDescription)] bool committedOnly = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_table_details", (scope, sp) => sp.GetRequiredService<TableDetailsService>().GetAsync(scope, table, projectIds,
            Filter(branch, approvedOnly, committedOnly, minimumCertainty, includeInferred), cancellationToken), cancellationToken);

    [McpServerTool(Name = "find_entities", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Find technical entities (tables, columns, triggers, procedures, classes, methods, endpoints, features, services, ...) by name. Locations carry scope (local/approved), branch, commit and uncommitted; entities defined only in uncommitted files are labelled uncommittedOnly.")]
    public Task<object> FindEntities(
        [Description("Name or part of a name.")] string name,
        [Description("Entity kinds, e.g. table, view, trigger, procedure, class, interface, method, endpoint, feature, service.")] string[]? kinds = null,
        [Description("Restrict to these projects.")] string[]? projectIds = null,
        [Description("Exact (case-insensitive) name match.")] bool exact = false,
        int page = 1,
        int pageSize = 25,
        [Description(BranchDescription)] string? branch = null,
        [Description(ApprovedOnlyDescription)] bool approvedOnly = false,
        [Description(CommittedOnlyDescription)] bool committedOnly = false,
        CancellationToken cancellationToken = default) =>
        RunAsync<object>("find_entities", async (scope, sp) =>
        {
            var (items, hasMore) = await sp.GetRequiredService<GraphService>().FindEntitiesAsync(scope, new EntitySearchRequest
            {
                Name = name, Kinds = kinds, Projects = projectIds, Exact = exact, Page = page, PageSize = pageSize,
                Branch = branch, ApprovedOnly = approvedOnly, CommittedOnly = committedOnly,
            }, cancellationToken);
            return new { page, pageSize, hasMore, entities = items };
        }, cancellationToken);

    [McpServerTool(Name = "get_entity_relationships", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("An entity's definitions and its direct incoming/outgoing relationships with certainty (verified, documented, inferred, unknown) and evidence locations (scope, branch, commit, uncommitted). Verified and documented only unless includeInferred or minimumCertainty=inferred is set.")]
    public Task<EntityDetails> GetEntityRelationships(
        [Description("Entity key (e.g. table:sales.orders) or name.")] string entity,
        [Description("Restrict to these projects.")] string[]? projectIds = null,
        [Description("Include inferred (potential) relationships.")] bool includeInferred = false,
        [Description("Maximum relationships per direction (default 50).")] int limit = 50,
        [Description(MinimumCertaintyDescription)] string? minimumCertainty = null,
        [Description(BranchDescription)] string? branch = null,
        [Description(ApprovedOnlyDescription)] bool approvedOnly = false,
        [Description(CommittedOnlyDescription)] bool committedOnly = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_entity_relationships", (scope, sp) => sp.GetRequiredService<GraphService>().GetEntityAsync(scope, entity, projectIds,
            Filter(branch, approvedOnly, committedOnly, minimumCertainty, includeInferred), limit, cancellationToken), cancellationToken);

    [McpServerTool(Name = "trace_dependencies", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Multi-level dependency traversal from an entity: downstream (what it depends on), upstream (what depends on it) or both. Bounded, deterministic, with cycle detection and completeness notes. Edges backed only by uncommitted local changes are labelled uncommittedOnly.")]
    public Task<GraphResult> TraceDependencies(
        [Description("Entity key or name.")] string entity,
        [Description("downstream (default), upstream or both.")] string direction = "downstream",
        [Description("Traversal depth (default 3).")] int? depth = null,
        [Description("Only these relation kinds (e.g. calls, reads, writes, foreign_key, references, depends_on).")] string[]? relationKinds = null,
        [Description("Include inferred (potential) relationships.")] bool includeInferred = false,
        [Description("Include unresolved references as nodes.")] bool includeUnresolved = false,
        [Description("Maximum nodes (default 100).")] int? maxNodes = null,
        [Description("Restrict to these projects.")] string[]? projectIds = null,
        [Description(MinimumCertaintyDescription)] string? minimumCertainty = null,
        [Description(BranchDescription)] string? branch = null,
        [Description(ApprovedOnlyDescription)] bool approvedOnly = false,
        [Description(CommittedOnlyDescription)] bool committedOnly = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("trace_dependencies", (scope, sp) => sp.GetRequiredService<GraphService>().TraceAsync(scope, new TraceRequest
        {
            Key = entity, Direction = ParseDirection(direction), Depth = depth, RelationKinds = relationKinds, IncludeInferred = includeInferred,
            IncludeUnresolved = includeUnresolved, MaxNodes = maxNodes, Projects = projectIds,
            MinimumCertainty = minimumCertainty, Branch = branch, ApprovedOnly = approvedOnly, CommittedOnly = committedOnly,
        }, cancellationToken), cancellationToken);

    [McpServerTool(Name = "analyze_impact", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Which applications, services, classes, endpoints, tables, triggers, procedures, features and documents may be affected by changing an entity. Grouped by kind with dependency paths, weakest-link certainty, evidence and an explicit completeness assessment. Inferred relationships only on request; items reached only through uncommitted local changes are labelled pathUncommitted.")]
    public Task<ImpactReport> AnalyzeImpact(
        [Description("Entity key or name, e.g. table:dbo.orders or Orders.")] string entity,
        [Description("Restrict to these projects.")] string[]? projectIds = null,
        [Description("Traversal depth (default 3).")] int? depth = null,
        [Description("Include inferred (potential) relationships.")] bool includeInferred = false,
        [Description("Maximum affected entities (default 100).")] int? maxNodes = null,
        [Description("Also return a Mermaid diagram.")] bool includeDiagram = false,
        [Description(MinimumCertaintyDescription)] string? minimumCertainty = null,
        [Description(BranchDescription)] string? branch = null,
        [Description(ApprovedOnlyDescription)] bool approvedOnly = false,
        [Description(CommittedOnlyDescription)] bool committedOnly = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("analyze_impact", (scope, sp) => sp.GetRequiredService<GraphService>().AnalyzeImpactAsync(scope, new ImpactRequest
        {
            Key = entity, Projects = projectIds, Depth = depth, IncludeInferred = includeInferred, MaxNodes = maxNodes, IncludeDiagram = includeDiagram,
            MinimumCertainty = minimumCertainty, Branch = branch, ApprovedOnly = approvedOnly, CommittedOnly = committedOnly,
        }, cancellationToken), cancellationToken);

    [McpServerTool(Name = "get_impact_diagram", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Mermaid flowchart of an entity's relationship graph (solid = verified/documented, dotted = inferred/unresolved).")]
    public Task<CallToolResult> GetImpactDiagram(
        [Description("Entity key or name.")] string entity,
        [Description("upstream (default), downstream or both.")] string direction = "upstream",
        int? depth = null,
        bool includeInferred = false,
        string[]? projectIds = null,
        [Description(MinimumCertaintyDescription)] string? minimumCertainty = null,
        [Description(BranchDescription)] string? branch = null,
        [Description(ApprovedOnlyDescription)] bool approvedOnly = false,
        [Description(CommittedOnlyDescription)] bool committedOnly = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_impact_diagram", async (scope, sp) =>
        {
            var graph = await sp.GetRequiredService<GraphService>().TraceAsync(scope, new TraceRequest
            {
                Key = entity, Direction = ParseDirection(direction), Depth = depth, IncludeInferred = includeInferred, Projects = projectIds,
                MinimumCertainty = minimumCertainty, Branch = branch, ApprovedOnly = approvedOnly, CommittedOnly = committedOnly,
            }, cancellationToken);
            return new CallToolResult
            {
                Content = [new TextContentBlock { Text = MermaidRenderer.Render(graph.Nodes, graph.Edges, graph.Root.Key) }],
                StructuredContent = JsonSerializer.SerializeToElement(new { graph.Nodes, graph.Edges }, Json),
            };
        }, cancellationToken);

    [McpServerTool(Name = "get_project_structure", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The structure of a project: its sub-projects (the projects of a .NET solution, npm/pnpm/yarn workspace packages, Dart/Flutter packages, Go modules, Cargo crates, Maven/Gradle modules, Python packages) with type (web, worker, console, desktop, app, library, test), target framework, path and file counts; project-to-project dependencies (dependsOn/usedBy); entry points; test projects; solutions and workspaces with their members and solution folders; a compact folder tree with indexed files per kind; and the source folders configured in ContextIndex. Use it for questions like \"does X have sub-projects?\", \"which projects are in the solution?\", \"what are the modules or layers?\", \"what depends on Y?\", \"how is the code organized?\". Facts come from the indexed build manifests (.sln/.slnx, .csproj, package.json, pubspec.yaml, go.mod/go.work, Cargo.toml, pom.xml, settings.gradle, pyproject.toml) and are verified. Bounded and token-efficient; add includePackages for the external packages with versions.")]
    public Task<ProjectStructureResponse> GetProjectStructure(
        [Description("Project id or name (optional; default: every readable project, at most 10).")] string? projectId = null,
        [Description("Depth of the folder tree (default 2; 0 omits it; at most 4).")] int depth = 2,
        [Description("Also list each sub-project's external packages with versions (default false: counts only).")] bool includePackages = false,
        [Description("Maximum sub-projects and folder-tree nodes per project (default 200, at most 1000).")] int maxNodes = 200,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_project_structure", (scope, sp) => sp.GetRequiredService<ProjectStructureService>().GetAsync(scope, new ProjectStructureRequest
        {
            ProjectId = projectId, Depth = depth, IncludePackages = includePackages, MaxNodes = maxNodes,
        }, cancellationToken), cancellationToken);

    [McpServerTool(Name = "get_project_information", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Without projectId: list accessible projects with statistics. With projectId: source folders, Git branch/commit, links to other projects, document/entity/relationship statistics, embedding model and a short subProjects summary (names and types of the sub-projects found in build manifests). The configured source folders are not the project's sub-projects: for sub-projects, solutions, modules, dependencies between them and the folder structure call get_project_structure.")]
    public Task<object> GetProjectInformation(
        [Description("Project id (optional).")] string? projectId = null,
        CancellationToken cancellationToken = default) =>
        RunAsync<object>("get_project_information", async (scope, sp) =>
        {
            var service = sp.GetRequiredService<ProjectInfoService>();
            return projectId is null ? await service.ListAsync(scope, cancellationToken) : await service.GetAsync(scope, projectId, cancellationToken);
        }, cancellationToken);

    [McpServerTool(Name = "get_indexing_status", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Indexing state (read-only): whether each project's index is up to date; the running run with an overall progress and ETA, its concurrent stages (scan, parse, write, corpus, link, embed, vector-index) each with counts, throughput, ETA and per-worker progress; paused runs; last (successful) runs; pending embeddings; unresolved relationships; recent problems; with projectId also the vector index state (PostgreSQL: deferred/building/ready, searches are exact until ready).")]
    public Task<IndexingStatus> GetIndexingStatus(
        [Description("Project id (optional).")] string? projectId = null,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_indexing_status", (scope, sp) => sp.GetRequiredService<IndexStatusService>().GetAsync(scope, projectId, 10, cancellationToken), cancellationToken);

    [McpServerTool(Name = "get_token_usage_summary", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Token usage summary (read-only): for a period, how many searches, tool calls, chat answers and API reads returned context, the tokens they returned, the tokens a client would have read without the index (the whole files of the hits, a conservative estimate) and the tokens saved, per day and per channel. Your own usage; administrators see the whole installation and may filter by project. Counts only: no query, passage or file name is stored. returnedTokens are characters / 4 (an estimate) except chat answers, which the chat model counted.")]
    public Task<ContextIndex.Infrastructure.TokenAnalytics.TokenAnalyticsSummary> GetTokenUsageSummary(
        [Description("7d, 30d (default), 90d, 365d or all.")] string? range = null,
        [Description("Only this project (administrators).")] string? projectId = null,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_token_usage_summary", (scope, sp) => sp.GetRequiredService<ContextIndex.Infrastructure.TokenAnalytics.TokenAnalyticsService>()
            .SummaryAsync(scope, new ContextIndex.Infrastructure.TokenAnalytics.TokenAnalyticsQuery { Range = range, ProjectId = projectId }, "mcp", cancellationToken),
            cancellationToken);

    [McpServerTool(Name = "get_architecture_map", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Architecture map of one or more projects as a graph: applications, modules (top-level folders and the sub-projects from build manifests), services, workers, API controllers with their endpoints, entry points, data access, database objects and features, with the communication between them (aggregated relations with counts and evidence). Roles are labelled verified (resolved framework base type), documented or inferred (naming convention); crossBoundary marks communication between modules or projects. Bounded; large modules are collapsed (pass their ids in expand). For a compact list of sub-projects, their dependencies, entry points and tests use get_project_structure.")]
    public Task<ExplorerGraph> GetArchitectureMap(
        [Description("Restrict to these projects (default: all readable).")] string[]? projectIds = null,
        [Description("Module or group ids to expand (from a previous result).")] string[]? expand = null,
        [Description("Maximum nodes (default 150, capped by the server).")] int? maxNodes = null,
        [Description(MinimumCertaintyDescription)] string? minimumCertainty = null,
        [Description(BranchDescription)] string? branch = null,
        [Description(ApprovedOnlyDescription)] bool approvedOnly = false,
        [Description(CommittedOnlyDescription)] bool committedOnly = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_architecture_map", (scope, sp) => sp.GetRequiredService<GraphExplorerService>().GetAsync(scope, ExplorerViews.Architecture, new ExplorerRequest
        {
            Projects = projectIds, Expand = expand, MaxNodes = maxNodes, MinimumCertainty = minimumCertainty, Branch = branch, ApprovedOnly = approvedOnly, CommittedOnly = committedOnly,
        }, cancellationToken), cancellationToken);

    [McpServerTool(Name = "get_file_dependencies", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("File-level dependencies of one file: the files it depends on (imports, references, calls, inheritance, mappings, documentation links), the database objects it reads or writes, and the files and linked projects that depend on it. Every edge aggregates entity relations with a count and its strongest evidence (path, lines, certainty).")]
    public Task<ExplorerGraph> GetFileDependencies(
        [Description("Project id.")] string projectId,
        [Description("File path within the project (source/path or path), or document key.")] string path,
        [Description("both (default), outgoing or incoming.")] string direction = "both",
        [Description("Maximum nodes (default 150, capped by the server).")] int? maxNodes = null,
        [Description(MinimumCertaintyDescription)] string? minimumCertainty = null,
        [Description(BranchDescription)] string? branch = null,
        [Description(ApprovedOnlyDescription)] bool approvedOnly = false,
        [Description(CommittedOnlyDescription)] bool committedOnly = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_file_dependencies", (scope, sp) => sp.GetRequiredService<GraphExplorerService>().GetAsync(scope, ExplorerViews.Files, new ExplorerRequest
        {
            Projects = [projectId], Focus = path, Direction = direction, MaxNodes = maxNodes, MinimumCertainty = minimumCertainty, Branch = branch,
            ApprovedOnly = approvedOnly, CommittedOnly = committedOnly,
        }, cancellationToken), cancellationToken);

    [McpServerTool(Name = "get_cross_project_map", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Cross-project map: the readable projects (each in its own database), the project links configured between them and the relations the linker resolved from one project into another, aggregated per project pair and kind. With focusProjectId the cross-project relations of that project are listed entity by entity. Entities of different projects are never merged; name-only resolutions and endpoint contract matches are inferred.")]
    public Task<ExplorerGraph> GetCrossProjectMap(
        [Description("Restrict to these projects (default: all readable).")] string[]? projectIds = null,
        [Description("Project whose cross-project relations are shown entity by entity.")] string? focusProjectId = null,
        [Description(MinimumCertaintyDescription)] string? minimumCertainty = null,
        [Description(BranchDescription)] string? branch = null,
        [Description(ApprovedOnlyDescription)] bool approvedOnly = false,
        [Description(CommittedOnlyDescription)] bool committedOnly = false,
        CancellationToken cancellationToken = default) =>
        RunAsync("get_cross_project_map", (scope, sp) => sp.GetRequiredService<GraphExplorerService>().GetAsync(scope, ExplorerViews.CrossProject, new ExplorerRequest
        {
            Projects = projectIds, Focus = focusProjectId, MinimumCertainty = minimumCertainty, Branch = branch, ApprovedOnly = approvedOnly, CommittedOnly = committedOnly,
        }, cancellationToken), cancellationToken);

    [McpServerTool(Name = "list_ui_contributions", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("The user interface plugins add to ContextIndex (extension point ui-contributions): pages, sections and cards on existing pages, top-bar items, settings sections and themes, with their keys, kinds, slots and stable UI ids. Administrators also see the contributions an administrator hid and those that are not available now (with the reason). Read-only: hiding and showing happen in the administration, the API or the CLI. Empty without a selected, licensed plugin.")]
    public Task<IReadOnlyList<ContextIndex.Core.Extensions.UiContributionView>> ListUiContributions(CancellationToken cancellationToken = default) =>
        RunAsync("list_ui_contributions", async (scope, sp) => sp.GetService<ContextIndex.Core.Extensions.IUiContributions>() is { } ui
            ? await ui.ListAsync(scope, scope.IsAdministrator, cancellationToken)
            : (IReadOnlyList<ContextIndex.Core.Extensions.UiContributionView>)[], cancellationToken);

    private const string MinimumCertaintyDescription =
        "Weakest certainty to include: verified, documented (default: verified + documented) or inferred. Overrides includeInferred when set.";
    private const string BranchDescription = "Only facts with evidence from documents indexed from this Git branch.";
    private const string ApprovedOnlyDescription = "Only facts with evidence from approved/central source folders (exclude local working copies).";
    private const string CommittedOnlyDescription =
        "Only facts with evidence from committed content (exclude uncommitted local changes). A fact with mixed evidence counts if one evidence document passes.";

    private static GraphFilter Filter(string? branch, bool approvedOnly, bool committedOnly, string? minimumCertainty, bool includeInferred) => new()
    {
        Branch = branch, ApprovedOnly = approvedOnly, CommittedOnly = committedOnly, MinimumCertainty = minimumCertainty, IncludeInferred = includeInferred,
    };

    private static TraversalDirection ParseDirection(string direction) => direction?.Trim().ToLowerInvariant() switch
    {
        "upstream" or "incoming" or "reverse" => TraversalDirection.Upstream,
        "both" => TraversalDirection.Both,
        "downstream" or "outgoing" or null or "" => TraversalDirection.Downstream,
        _ => throw new ArgumentException("direction must be downstream, upstream or both."),
    };

    private async Task<T> RunAsync<T>(string tool, Func<AccessScope, IServiceProvider, Task<T>> action, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var success = false;
        AccessScope scope = AccessScope.Anonymous;
        using var serviceScope = services.CreateScope();
        try
        {
            scope = await serviceScope.ServiceProvider.GetRequiredService<IMcpAccessContext>().GetScopeAsync(cancellationToken);
            if (!scope.IsAuthenticated) throw new McpToolUserException("Authentication is required.", McpToolUserException.Unauthenticated);
            var result = await action(scope with { Channel = "mcp" }, serviceScope.ServiceProvider);
            success = true;
            return result;
        }
        // Expected errors caused by the request become McpToolUserException: the tool-call filter (McpToolCalls) answers them
        // as an error result with the message, without the SDK's Error-level "threw an unhandled exception" entry.
        catch (AmbiguousEntityException ex)
        {
            throw new McpToolUserException(ex.Message + " Candidates: " + string.Join(", ", ex.Candidates.Select(c => $"{c.Key} ({c.Kind}, {c.PrimaryLocation.Path}:{c.PrimaryLocation.StartLine})")),
                McpToolUserException.Conflict, ex);
        }
        catch (ValidationException ex)
        {
            throw new McpToolUserException(ex.Message, McpToolUserException.Invalid, ex);
        }
        catch (Exception ex) when (ex is NotFoundException or AccessDeniedException or ArgumentException or InvalidOperationException && SafeErrors.IsUserFacing(ex))
        {
            throw new McpToolUserException(ex.Message, ex switch
            {
                NotFoundException => McpToolUserException.NotFound,
                AccessDeniedException => McpToolUserException.Forbidden,
                ArgumentException => McpToolUserException.Invalid,
                _ => McpToolUserException.Conflict,
            }, ex);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or McpException))
        {
            serviceScope.ServiceProvider.GetService<Microsoft.Extensions.Logging.ILoggerFactory>()?.CreateLogger<KnowledgeTools>()
                .LogError(ex, "MCP tool {Tool} failed", tool);
            throw new McpException(SafeErrors.GenericMessage);
        }
        finally
        {
            serviceScope.ServiceProvider.GetService<IUsageRecorder>()?.Record(new UsageEvent
            {
                Channel = "mcp", Operation = "tool:" + tool, UserId = scope.UserId, DurationMs = (int)stopwatch.ElapsedMilliseconds, Success = success,
            });
        }
    }
}
