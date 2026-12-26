// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Explorer;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api.Documentation;

/// <summary>An allowed value of a parameter and what it does.</summary>
public sealed record ApiParameterValue(string Value, string Meaning);

/// <summary>A named example. In the API reference (Scalar) the first example prefills the value; the others are selectable.</summary>
public sealed record ApiExample(string Name, string Summary, object Value);

/// <summary>Documentation and validation rules of one query or path parameter.</summary>
public sealed record ApiParameterDoc
{
    public required string Name { get; init; }
    /// <summary>"query" or "path"; null: both.</summary>
    public string? In { get; init; }
    /// <summary>
    /// Route templates the entry applies to (no leading slash, route constraints removed; a trailing <c>*</c> matches a prefix).
    /// Empty: the default entry for every route. The most specific match wins.
    /// </summary>
    public IReadOnlyList<string> Routes { get; init; } = [];
    public required string Description { get; init; }
    /// <summary>The value used when the parameter is omitted (as written in a URL).</summary>
    public string? Default { get; init; }
    /// <summary>Documented values and what each one does.</summary>
    public IReadOnlyList<ApiParameterValue> Values { get; init; } = [];
    /// <summary>True when only <see cref="Values"/> (and <see cref="Aliases"/>) are accepted (case-insensitive); validated before the endpoint runs.</summary>
    public bool Closed { get; init; }
    /// <summary>Further accepted spellings of a closed value set (kept for compatibility, not documented).</summary>
    public IReadOnlyList<string> Aliases { get; init; } = [];
    /// <summary>Smallest accepted number (validated; smaller values are a 400).</summary>
    public long? Minimum { get; init; }
    /// <summary>Largest useful number; larger values are reduced to it by the server (documented, not rejected).</summary>
    public long? Maximum { get; init; }
    /// <summary>Longest accepted text (validated).</summary>
    public int? MaxLength { get; init; }
    /// <summary>Message when a required parameter is missing or blank.</summary>
    public string? RequiredMessage { get; init; }
    public IReadOnlyList<ApiExample> Examples { get; init; } = [];
}

/// <summary>
/// Descriptions, defaults, allowed values, limits and realistic examples of every query and path parameter of the HTTP API.
/// One source for the OpenAPI document (<c>/openapi/v1.json</c>, shown by <c>/api/docs</c>), the parameter validation
/// (<see cref="ApiParameterValidation"/>) and the messages of binding errors (<see cref="ApiProblems"/>).
/// </summary>
public static partial class ApiParameterCatalog
{
    private const string GuidExample = "3f9c2a7e-5b1d-4c8e-9a6f-2d7b8e1c4a90";
    private const string GuidExample2 = "b2e4d6f8-1a3c-4e5f-8a9b-0c1d2e3f4a5b";
    private const string Server = "The server limit (system settings) applies; larger values are reduced to it.";
    /// <summary>The audit log and its export share their filters.</summary>
    private static readonly string[] AuditRoutes = ["api/v1/admin/audit", "api/v1/admin/audit/export"];

    private static readonly ApiParameterDoc[] Entries =
    [
        // ------------------------------------------------------------------ search and documents
        new()
        {
            Name = "q", Description = "Search text: words, a phrase, an identifier or an error code. Hybrid search combines keyword (full text) and semantic (embedding) matches.",
            RequiredMessage = "The search text is required.", MaxLength = 1000,
            Examples = [new("concept", "A concept in natural language", "how are orders cancelled"), new("identifier", "An identifier", "OrderStatus.Cancelled"),
                new("error-code", "An error code", "ERR_PAYMENT_DECLINED")],
        },
        new()
        {
            Name = "profileId", Routes = ["api/v1/admin/embedding-device-pool"], Description = "The local embedding profile whose model the devices are listed for (default: the default local profile).",
            MaxLength = 100, Examples = [new("default", "The default profile", "default")],
        },
        new()
        {
            Name = "q", Routes = ["api/v1/monitoring/indexing/runs/{runId}/log*"], Description = "Only entries whose message or path contains this text (case-insensitive).",
            MaxLength = 200, Examples = [new("timeout", "Entries mentioning a timeout", "timeout"), new("file", "Entries of one file", "Orders.cs")],
        },
        new()
        {
            Name = "q", Routes = ["api/v1/admin/chat/huggingface/*"], Description = "Search text for Hugging Face (model family, size, author).",
            RequiredMessage = "The search text is required.", MaxLength = 200,
            Examples = [new("qwen", "Qwen instruct models", "qwen2.5 instruct"), new("llama", "Llama models", "llama 3.2")],
        },
        new()
        {
            Name = "mode", Description = "How results are found.", Default = SearchModes.Hybrid, Closed = true,
            Values =
            [
                new(SearchModes.Hybrid, "Keyword and semantic search combined (reciprocal rank fusion); falls back to keyword when no embedding model is available."),
                new(SearchModes.Keyword, "Full-text search only (exact words, identifiers, error codes); no embedding model needed."),
                new(SearchModes.Semantic, "Embedding similarity only (meaning, paraphrases, other languages)."),
            ],
            Examples = [new("hybrid", "Keyword and semantic (default)", SearchModes.Hybrid), new("keyword", "Exact words only", SearchModes.Keyword),
                new("semantic", "Meaning only", SearchModes.Semantic)],
        },
        new()
        {
            Name = "project", Description = "Project id (lowercase slug). Repeat for several projects (project=a&project=b); omit for every project you can read.",
            Examples = [new("one", "One project", new[] { "shop-backend" }), new("several", "Several projects", new[] { "shop-backend", "shop-frontend" })],
        },
        new()
        {
            Name = "project", Routes = ["api/v1/graph/explorer/*"],
            Description = "Project id (repeat for several: project=a&project=b). The file graph needs exactly one project; the other views default to every project you can read.",
            Examples = [new("one", "One project", new[] { "shop-backend" }), new("several", "Several projects", new[] { "shop-backend", "shop-frontend" })],
        },
        new()
        {
            Name = "kind",
            Description = "Document kinds to include (repeat for several), for example markdown, csharp, sql, typescript, yaml, or a group: documentation (docs), code, schema, configuration. The kind comes from the file, also in folders indexed as code.",
            Values =
            [
                new("documentation", "Documentation of every format (markdown, text, html, svg, mermaid)"), new("code", "Source code of every language except SQL"),
                new("markdown", "Markdown documentation"), new("csharp", "C# source files"), new("sql", "SQL scripts and schemas"), new("typescript", "TypeScript source files"),
            ],
            Examples = [new("docs", "Documentation only", new[] { "documentation" }), new("code", "C# and SQL", new[] { "csharp", "sql" })],
        },
        new()
        {
            Name = "kind", Routes = ["api/v1/projects/{projectId}/documents"], Description = "Only documents of this kind, for example markdown, csharp or sql.",
            Examples = [new("markdown", "Markdown documents", "markdown"), new("csharp", "C# files", "csharp")],
        },
        new()
        {
            Name = "kind", Routes = ["api/v1/entities"], Description = "Entity kinds to include (repeat for several), for example table, view, class, interface, method, endpoint, feature.",
            Values = [new("table", "Database tables"), new("class", "Classes"), new("method", "Methods and functions"), new("endpoint", "HTTP endpoints"), new("feature", "Documented features")],
            Examples = [new("tables", "Tables", new[] { "table" }), new("types", "Classes and interfaces", new[] { "class", "interface" })],
        },
        new()
        {
            Name = "kind", Routes = ["api/v1/graph/explorer/*"],
            Description = "Only nodes of these kinds (repeat): entity kinds (table, class, service, endpoint, ...) or, in the file graph, file kinds (csharp, markdown, ...). The focus is always kept.",
            Examples = [new("data", "Tables and views", new[] { "table", "view" }), new("services", "Services and endpoints", new[] { "service", "endpoint" })],
        },
        new()
        {
            Name = "branch", Description = "Only content indexed from this Git branch (facts count when at least one evidence document comes from the branch).",
            Examples = [new("main", "The main branch", "main"), new("feature", "A feature branch", "feature/checkout-v2")],
        },
        new()
        {
            Name = "pathPrefix", Description = "Only documents whose path (source/relative/path) starts with this prefix.",
            Examples = [new("docs", "A documentation folder", "docs/architecture/"), new("source", "One source folder", "backend/src/Orders/")],
        },
        Flag("includeLinked", "Also search the projects linked from the requested projects (documented project dependencies)."),
        Flag("approvedOnly", "Only evidence from approved (centrally managed) source folders; local working copies are ignored."),
        Flag("committedOnly", "Only evidence from committed Git content; uncommitted changes of working copies are ignored."),
        Flag("collapseDuplicates", "Merge identical passages found in several projects into one result."),
        new()
        {
            Name = "page", Description = "Result page, starting at 1.", Default = "1", Minimum = 1,
            Examples = [new("first", "First page", 1), new("second", "Second page", 2)],
        },
        new()
        {
            Name = "pageSize", Description = "Results per page (default 10, at most 50 by default). " + Server, Default = "10", Minimum = 1, Maximum = 50,
            Examples = [new("default", "Ten results", 10), new("more", "Twenty-five results", 25)],
        },
        new()
        {
            Name = "pageSize", Routes = ["api/v1/entities"], Description = "Entities per page.", Default = "25", Minimum = 1, Maximum = 100,
            Examples = [new("default", "25 entities", 25), new("few", "Ten entities", 10)],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/documents/{id}"], Description = "Document id (documentId in search results).", Minimum = 1,
            Examples = [new("document", "A document id from a search result", 1042)],
        },
        new()
        {
            Name = "startLine", Description = "First line to return (1-based).", Default = "1", Minimum = 1,
            Examples = [new("start", "From the beginning", 1), new("section", "From line 120", 120)],
        },
        new()
        {
            Name = "endLine", Description = "Last line to return (inclusive). Omit to read maxLines lines from startLine.", Minimum = 1,
            Examples = [new("section", "Up to line 180", 180)],
        },
        new()
        {
            Name = "maxLines", Description = "Lines per page when endLine is omitted (default 400, at most 2000).", Default = "400", Minimum = 1, Maximum = 2000,
            Examples = [new("default", "400 lines", 400), new("short", "100 lines", 100)],
        },
        Flag("outline", "Include the document outline (headings with line numbers)."),
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/documents/{id}/attachment", "api/v1/documents/{id}/file", "api/v1/documents/{id}/download-link"],
            Description = "Document id of an attachment: a PDF, Word, PowerPoint, Excel file or image (documentId in search results, attachment.documentId in chat sources).",
            Minimum = 1, Examples = [new("pdf", "A PDF manual from a search result", 2048)],
        },
        new()
        {
            Name = "inline", Routes = ["api/v1/documents/{id}/file", "api/v1/documents/{id}/download-link"],
            Description = "Open images and PDF files in the browser instead of downloading them (other formats are always downloaded). Default false.",
            Default = "false", Examples = [new("download", "Download the file", false), new("preview", "Open it in the browser", true)],
        },
        new()
        {
            Name = "token", Routes = ["api/v1/attachments/download"],
            Description = "The token of a download link (POST /api/v1/documents/{id}/download-link): signed, bound to its user and to the indexed version, valid for minutes.",
            MaxLength = 4096, Examples = [new("link", "The token part of a link", "CfDJ8N4k…")],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/documents/{id}/json"], Description = "Document id of an indexed JSON document (documentId in search results).", Minimum = 1,
            Examples = [new("document", "A JSON document id from a search result", 1042)],
        },
        new()
        {
            Name = "path", Routes = ["api/v1/projects/{projectId}/document/json"], Description = "Path of an indexed JSON document: source/relative/path or relative/path within the project.",
            RequiredMessage = "The document path is required.", MaxLength = 1024,
            Examples = [new("evidence", "An exported evidence file", "docs/evidence/run-2026-11.json")],
        },
        new()
        {
            Name = "pointer", Description = "JSON Pointer (RFC 6901) of the value: /cases/12/result; ~1 is a slash and ~0 a tilde in a key. Empty for the whole document.",
            Default = "", MaxLength = 4096,
            Examples = [new("value", "The result of the 13th case", "/cases/12/result"), new("member", "A top-level member", "/meta")],
        },
        new()
        {
            Name = "maxCharacters", Description = "Characters of the value's JSON text to return at most (default 20000, at most 200000); longer values are truncated.",
            Default = "20000", Minimum = 100, Maximum = 200000,
            Examples = [new("default", "20000 characters", 20000), new("short", "2000 characters", 2000)],
        },
        new()
        {
            Name = "maxChildren", Description = "Pointers of the value's first members or elements to list (default 50, at most 500).", Default = "50", Minimum = 0, Maximum = 500,
            Examples = [new("default", "50 children", 50), new("none", "No children", 0)],
        },
        new()
        {
            Name = "projectId", In = "path", Description = "Project id (lowercase slug, the id shown under Projects).",
            Examples = [new("backend", "The backend project", "shop-backend"), new("docs", "A documentation project", "shop-docs")],
        },
        new()
        {
            Name = "projectId", In = "query", Description = "Only this project (project id). Omit for every project you can access.",
            Examples = [new("backend", "The backend project", "shop-backend")],
        },
        new()
        {
            Name = "path", Routes = ["api/v1/projects/{projectId}/document"], Description = "Document path: source/relative/path or relative/path within the project.",
            RequiredMessage = "The document path is required.", MaxLength = 1024,
            Examples = [new("markdown", "A Markdown document", "docs/architecture/orders.md"), new("code", "A source file", "backend/src/Orders/OrderService.cs")],
        },
        new()
        {
            Name = "path", Routes = ["api/v1/graph/explorer/*"], Description = "File graph: the directory (source/path) shown as the root of the tree.",
            Examples = [new("directory", "A source directory", "backend/src/Orders")],
        },
        new()
        {
            Name = "path", Routes = ["api/v1/admin/source-policy/check"], Description = "Folder path on the server to check against the source policy (nothing is saved).",
            MaxLength = 1024, Examples = [new("linux", "A Linux path", "/srv/repos/shop-backend"), new("windows", "A Windows path", @"C:\repos\shop-backend")],
        },
        new()
        {
            Name = "path", Routes = ["api/v1/admin/source-policy/folders"],
            Description = "The folder whose subfolders are listed (a server path, or the host path of a folder mounted from the Docker host); empty: the starting folders.",
            MaxLength = 1024, Examples = [new("linux", "A Linux path", "/sources/repos"), new("host", "A host path in Docker", @"C:\Users\me\source\repos")],
        },
        new()
        {
            Name = "sourceId", Description = "Only documents of this source folder (folder id of the project configuration).",
            Examples = [new("folder", "A source folder id", GuidExample)],
        },
        new()
        {
            Name = "offset", Description = "Number of items to skip (paging).", Default = "0", Minimum = 0,
            Examples = [new("start", "From the first item", 0), new("next", "The next page of 100", 100)],
        },
        new()
        {
            Name = "limit", Description = "Maximum number of items to return.", Minimum = 1,
            Examples = [new("small", "Twenty items", 20), new("large", "One hundred items", 100)],
        },
        new()
        {
            Name = "limit", Routes = ["api/v1/projects/{projectId}/documents"], Description = "Documents per page (at most 500).", Default = "100", Minimum = 1, Maximum = 500,
            Examples = [new("default", "100 documents", 100), new("large", "500 documents", 500)],
        },
        new()
        {
            Name = "limit", Routes = ["api/v1/entities/details"], Description = "Maximum relationships per direction.", Default = "50", Minimum = 1,
            Examples = [new("default", "50 relationships", 50)],
        },
        new()
        {
            Name = "limit", Routes = ["api/v1/admin/audit"], Description = "Audit events to return (newest first, 1-2000).", Default = "200", Minimum = 1, Maximum = 2000,
            Examples = [new("default", "200 events", 200), new("recent", "The last 50 events", 50)],
        },
        new()
        {
            Name = "actor", Routes = AuditRoutes, Description = "Only entries whose actor contains this text, or whose user id is this value.",
            Examples = [new("admin", "Entries by admin", "admin")],
        },
        new()
        {
            Name = "action", Routes = AuditRoutes, Description = "A catalog action (also its name before a rename) or part of an action name.",
            Examples = [new("logins", "Failed sign-ins", "login.failed")],
        },
        new()
        {
            Name = "area", Routes = AuditRoutes, Description = "Every action of an area (user, project, chat, ...).", Examples = [new("users", "User changes", "user")],
        },
        new()
        {
            Name = "channel", Routes = AuditRoutes, Description = "Only entries that arrived through this channel.", Closed = true,
            Values = [new("ui", "User interface"), new("api", "HTTP API"), new("mcp", "MCP"), new("cli", "Command-line tool"),
                new("system", "Scheduler, background services and startup")],
            Examples = [new("api", "HTTP API only", "api")],
        },
        new()
        {
            Name = "target", Routes = AuditRoutes, Description = "Only entries whose target contains this text.", Examples = [new("shop", "Entries about shop", "shop")],
        },
        new()
        {
            Name = "failuresOnly", Routes = AuditRoutes, Description = "Only failed actions.", Examples = [new("failures", "Failures only", true)],
        },
        new()
        {
            Name = "format", Routes = ["api/v1/admin/audit/export"], Description = "Export format.", Default = "csv", Closed = true,
            Values = [new("csv", "CSV with a header row"), new("json", "JSON")], Examples = [new("csv", "CSV", "csv")],
        },
        new()
        {
            Name = "confirmAuditCleanup", Routes = ["api/v1/admin/settings"],
            Description = "Second confirmation for turning on or shortening the automatic deletion of audit entries (AuditRetentionDays).",
            Examples = [new("confirm", "Confirm the audit cleanup", true)],
        },
        new()
        {
            Name = "documentId", Description = "Only the hierarchy below this document.", Minimum = 1,
            Examples = [new("document", "A document id", 1042)],
        },
        new()
        {
            Name = "numberingPrefix", Description = "Only sections whose numbering starts with this prefix (for example 3.2 for chapter 3.2 and below).",
            Examples = [new("chapter", "Chapter 3.2", "3.2")],
        },
        Flag("includeUnnumbered", "Also include sections without numbering."),
        new()
        {
            Name = "maxDepth", Description = "Deepest hierarchy level to return.", Default = "6", Minimum = 1,
            Examples = [new("default", "Six levels", 6), new("top", "Two levels", 2)],
        },
        new()
        {
            Name = "maxNodes", Description = "Maximum nodes in the result. " + Server, Minimum = 1, Maximum = 1000,
            Examples = [new("default", "100 nodes", 100), new("large", "300 nodes", 300)],
        },
        new()
        {
            Name = "maxNodes", Routes = ["api/v1/projects/{projectId}/hierarchy"], Description = "Maximum sections in the hierarchy.", Default = "500", Minimum = 1,
            Examples = [new("default", "500 sections", 500)],
        },
        new()
        {
            Name = "maxEdges", Description = "Maximum edges in the result (default four per node). " + Server, Minimum = 1,
            Examples = [new("default", "400 edges", 400)],
        },

        // ------------------------------------------------------------------ entities and graph
        new()
        {
            Name = "name", In = "query", Routes = ["api/v1/entities"], Description = "Entity name or part of it (exact=true: the whole name).",
            MaxLength = 400, Examples = [new("table", "A table", "orders"), new("class", "A class", "OrderService")],
        },
        Flag("exact", "Match the whole name instead of a part of it."),
        new()
        {
            Name = "key", Description = "Entity key (key in /entities results, such as table:sales.orders) or an unambiguous entity name.",
            RequiredMessage = "The entity key is required.", MaxLength = 400,
            Examples = [new("table", "A table", "table:sales.orders"), new("class", "A class", "class:Shop.Orders.OrderService"),
                new("endpoint", "An HTTP endpoint", "endpoint:POST /api/orders")],
        },
        new()
        {
            Name = "name", In = "path", Routes = ["api/v1/tables/{name}"], Description = "Table or view name, optionally with schema.",
            Examples = [new("qualified", "With schema", "sales.orders"), new("plain", "Without schema", "orders")],
        },
        Flag("includeInferred", "Also use inferred facts (naming conventions, unresolved matches). Same as minimumCertainty=inferred."),
        Flag("includeUnresolved", "Also follow relations whose target could not be resolved to an entity."),
        new()
        {
            Name = "minimumCertainty", Description = "Least certain facts to use.", Default = "documented", Closed = true,
            Values =
            [
                new("verified", "Only facts verified from code or schema (resolved symbols, foreign keys)."),
                new("documented", "Verified facts and facts stated in documentation (default)."),
                new("inferred", "Also inferred facts (naming conventions, heuristics); overrides includeInferred."),
            ],
            Examples = [new("documented", "Verified and documented (default)", "documented"), new("verified", "Verified only", "verified"),
                new("inferred", "Everything", "inferred")],
        },
        new()
        {
            Name = "direction", Routes = ["api/v1/graph/trace"], Description = "Which way to traverse relationships.", Default = "downstream", Closed = true,
            Values =
            [
                new("downstream", "What the entity depends on (calls, reads, references)."),
                new("upstream", "What depends on the entity (callers, readers)."),
                new("both", "Both directions."),
            ],
            Examples = [new("downstream", "Dependencies (default)", "downstream"), new("upstream", "Dependents", "upstream")],
        },
        new()
        {
            Name = "direction", Routes = ["api/v1/graph/mermaid"], Description = "Which way to traverse relationships.", Default = "upstream", Closed = true,
            Values =
            [
                new("upstream", "What depends on the entity (default)."),
                new("downstream", "What the entity depends on."),
                new("both", "Both directions."),
            ],
            Examples = [new("upstream", "Dependents (default)", "upstream"), new("both", "Both directions", "both")],
        },
        new()
        {
            Name = "direction", Routes = ["api/v1/graph/explorer/*"], Description = "Which relationships of the focus to follow.", Default = "both", Closed = true,
            Aliases = ["downstream", "upstream"],
            Values = [new("both", "Outgoing and incoming (default)."), new("outgoing", "What the focus uses."), new("incoming", "What uses the focus.")],
            Examples = [new("both", "Both (default)", "both"), new("incoming", "Who uses it", "incoming")],
        },
        new()
        {
            Name = "depth", Description = "Relationship levels to follow from the start (default 3 for traces, 1-2 in the explorer). " + Server, Minimum = 1, Maximum = 8,
            Examples = [new("default", "Three levels", 3), new("direct", "Direct neighbours only", 1)],
        },
        new()
        {
            Name = "relationKind", Description = "Only relations of these kinds (repeat), for example calls, reads, writes, references, foreign_key, depends_on.",
            Values = [new("calls", "Method calls"), new("reads", "Reads of tables or views"), new("writes", "Writes to tables"), new("references", "Type and symbol references"),
                new("foreign_key", "Foreign keys between tables"), new("depends_on", "Declared dependencies")],
            Examples = [new("data", "Data access", new[] { "reads", "writes" }), new("calls", "Calls only", new[] { "calls" })],
        },
        Flag("diagram", "Also return a Mermaid diagram of the impact."),
        new()
        {
            Name = "focus", Description = "files: a file (path, source/path or document key); knowledge: an entity key or name; cross-project: a project id.",
            Examples = [new("entity", "An entity (knowledge view)", "table:sales.orders"), new("file", "A file (file graph)", "backend/src/Orders/OrderService.cs"),
                new("project", "A project (cross-project view)", "shop-backend")],
        },
        new()
        {
            Name = "expand", Description = "Node ids to expand (repeat): directories and groups, files, entities (knowledge: prefix out: or in: for one direction), projects (p:{id}). At most 40.",
            Examples = [new("directory", "Open a directory", new[] { "d:shop-backend|backend/src/Orders" }), new("entity", "Callers of an entity", new[] { "in:e:shop-backend|class:Shop.Orders.OrderService" })],
        },
        Flag("includeStructure", "knowledge view: also follow containment (table to columns, class to members, document to sections)."),
        new()
        {
            Name = "view", In = "path", Description = "Explorer view to render.", Closed = true,
            Values =
            [
                new(ExplorerViews.Files, "Directories, files and their dependencies (one project)."),
                new(ExplorerViews.Architecture, "Modules, services, endpoints, workers and databases."),
                new(ExplorerViews.Knowledge, "The neighbourhood of one entity (focus)."),
                new(ExplorerViews.CrossProject, "Projects and the relations between them."),
            ],
            Examples = [new("architecture", "Architecture map", ExplorerViews.Architecture), new("knowledge", "Knowledge graph", ExplorerViews.Knowledge)],
        },

        // ------------------------------------------------------------------ project management and indexing
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/manage/projects/{id}*"], Description = "Project id (lowercase slug).",
            Examples = [new("backend", "The backend project", "shop-backend")],
        },
        new()
        {
            Name = "wait", Routes = ["api/v1/manage/projects/{id}"],
            Description = "Seconds the request waits for the deletion (it runs in the background either way): 204 when it finished, 202 with its status otherwise.",
            Default = "10", Minimum = 0, Maximum = 60, Examples = [new("default", "Wait up to 10 seconds", 10), new("now", "Return at once (202)", 0)],
        },
        new()
        {
            Name = "storage", Description = "Database of the new project (default: the installation default under Administration > Database connections).", Closed = true,
            Aliases = ["postgres", "pgsql"],
            Values =
            [
                new("sqlite", "A SQLite file of its own (no server needed)."),
                new("postgresql", "A PostgreSQL database of its own on the configured server (pgvector)."),
                new("shared", "The shared tables of the management database (compatibility mode; must be allowed)."),
            ],
            Examples = [new("sqlite", "SQLite file", "sqlite"), new("postgresql", "PostgreSQL database", "postgresql")],
        },
        Flag("fallbackConfirmed", "Accept SQLite after a 409 storage-unavailable answer for PostgreSQL (audited)."),
        new()
        {
            Name = "fallbackReason", Description = "Why SQLite is used instead of PostgreSQL (recorded with the fallback).", MaxLength = 500,
            Examples = [new("reason", "A reason", "PostgreSQL server under maintenance")],
        },
        new()
        {
            Name = "embeddingModel", Description = "Built-in embedding model (catalog id) to use; its preset profile is created when no profile uses it yet.",
            Examples = [new("default", "Multilingual E5 small", "multilingual-e5-small"), new("large", "BGE-M3", "bge-m3")],
        },
        new()
        {
            Name = "runId", Description = "Indexing run id.", Examples = [new("run", "A run id", GuidExample)],
        },
        new()
        {
            Name = "severity", Description = "Minimum severity of the diagnostics to return.", Values = [new("info", "All diagnostics."), new("warning", "Warnings and errors."), new("error", "Errors only.")],
            Examples = [new("warning", "Warnings and errors", "warning"), new("error", "Errors only", "error")],
        },
        Flag("all", "Administrators: list the keys of every user instead of only your own."),
        Flag("refresh", "Detect the GPUs again instead of using the last detection."),
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/account/api-keys/{id}"], Description = "API key id (id in the key list; not the secret).",
            Examples = [new("key", "An API key id", GuidExample)],
        },
        // Client agent: enrollment codes and devices
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/account/agent/codes/{id}"], Description = "Enrollment code id (id in the response that created the code; not the code).",
            Examples = [new("code", "An enrollment code id", GuidExample)],
        },
        new()
        {
            Name = "userCode", In = "path", Routes = ["api/v1/account/agent/connect/{userCode}*"],
            Description = "The code the client agent shows when it waits for the approval in the browser (XXXX-XXXX; lower case and a missing dash are accepted).",
            Examples = [new("code", "A code shown by the agent", "7KQM-3XWD")],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/account/agent/devices/{id}", "api/v1/admin/client-agents/devices/{id}"],
            Description = "Client agent device id (id in the device list).", Examples = [new("device", "A device id", GuidExample2)],
        },
        new()
        {
            Name = "user", In = "query", Routes = ["api/v1/admin/client-agents/devices"], Description = "Only the devices of this user: id or user name.",
            Examples = [new("name", "A user name", "alice"), new("id", "A user id", GuidExample)],
        },
        Flag("includeRevoked", "Also list revoked devices."),
        new()
        {
            Name = "user", In = "path", Routes = ["api/v1/admin/client-agents/areas/{user}*", "api/v1/admin/client-agents/diagnostics/users/{user}"],
            Description = "The owner of the personal area: id or user name (the id of a deleted user whose area waits for its deletion).",
            Examples = [new("name", "A user name", "alice"), new("id", "A user id", GuidExample)],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/client-agents/diagnostics/devices/{id}"],
            Description = "Client agent device id (id in the device list).", Examples = [new("device", "A device id", GuidExample2)],
        },

        // ------------------------------------------------------------------ administration
        // Extension points of plugin API 1.3
        new()
        {
            Name = "point", In = "path", Routes = ["api/v1/admin/extension-points/{point}*"], Description = "Extension point name (the capability in plugin manifests).",
            Examples = [new("mcp-tools", "MCP tools", "mcp-tools"), new("branding", "Branding", "branding")],
        },
        new()
        {
            Name = "versionId", In = "path", Routes = ["api/v1/admin/extension-points/vector-space-builder/versions/*"], Description = "Vector space version id (id in the version list).",
            Examples = [new("version", "A version id", "9f2c4e6a8b0d1f3a")],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/extension-points/project-partitioning/compositions/{id}"],
            Description = "Composition id: the id searches use for the composition (like a project id, but not one).",
            Examples = [new("shop", "The shop composition", "shop")],
        },
        new()
        {
            Name = "since", Routes = ["api/v1/admin/extension-points/indexing-analytics/runs"], Description = "Only runs that finished at or after this time (ISO 8601).",
            Examples = [new("day", "Since a day", "2026-11-24T00:00:00Z")],
        },
        new()
        {
            Name = "from", Routes = ["api/v1/admin/extension-points/savings/facts"], Description = "First UTC day (yyyy-MM-dd); default 30 days ago.",
            Examples = [new("month", "From the first of the month", "2026-11-01")],
        },
        new()
        {
            Name = "to", Routes = ["api/v1/admin/extension-points/savings/facts"], Description = "Last UTC day (yyyy-MM-dd); default today. At most 400 days after from.",
            Examples = [new("today", "Until a day", "2026-11-25")],
        },
        new()
        {
            Name = "perUser", Routes = ["api/v1/admin/extension-points/savings/facts"], Description = "One fact per user instead of totals (user ids stay in this installation).",
            Default = "false", Examples = [new("totals", "Totals", false), new("users", "Per user", true)],
        },

        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/embedding-profiles/{id}", "api/v1/admin/embedding-hardware/profiles/{id}", "api/v1/admin/embedding-hardware/profiles/{id}/unload",
                "api/v1/admin/embedding-hardware/profiles/{id}/cancel-load", "api/v1/admin/embedding-hardware/profiles/{id}/placement", "api/v1/admin/embedding-hardware/profiles/{id}/vector-space",
                "api/v1/admin/embedding-hardware/profiles/{id}/vector-space/decision", "api/v1/admin/embedding-hardware/profiles/{id}/vector-space/check",
                "api/v1/admin/embedding-profiles/{id}/test", "api/v1/admin/embedding-profiles/{id}/reembed"],
            Description = "Embedding profile id (default is the system default profile).",
            Examples = [new("default", "The default profile", "default"), new("custom", "A custom profile", "bge-m3-1024")],
        },
        new()
        {
            Name = "search", Description = "Filter by project name or id, profile, provider or model.", Examples = [new("model", "Projects of a model", "e5")],
        },
        new()
        {
            Name = "model", In = "query", Routes = ["api/v1/admin/embedding-speed/estimate"], MaxLength = 200,
            Description = "Embedding model id: a catalog or installed model alone, or the name of a described model (a Hugging Face repository).",
            RequiredMessage = "The model is required.",
            Examples = [new("catalog", "A catalog model", "multilingual-e5-small"), new("described", "A Hugging Face model", "BAAI/bge-small-en-v1.5")],
        },
        new()
        {
            Name = "parameters", In = "query", Routes = ["api/v1/admin/embedding-speed/estimate"], Minimum = 1,
            Description = "Weights of a described model (embedding table included).", Examples = [new("small", "33 million weights", 33_400_000)],
        },
        new()
        {
            Name = "bytes", In = "query", Routes = ["api/v1/admin/embedding-speed/estimate"], Minimum = 0,
            Description = "Size of a described model's ONNX files in bytes (without the tokenizer).", Examples = [new("small", "About 133 MB", 133_000_000)],
        },
        new()
        {
            Name = "precision", In = "query", Routes = ["api/v1/admin/embedding-speed/estimate"], MaxLength = 200,
            Description = "Precision of a described model: int8, q4, fp16 or fp32 (a file name such as model_quantized.onnx works too; unknown counts as fp32).",
            Examples = [new("int8", "Quantized", "int8"), new("fp16", "Half precision", "fp16")],
        },
        new()
        {
            Name = "dimensions", In = "query", Routes = ["api/v1/admin/embedding-speed/estimate"], Minimum = 1,
            Description = "Vector size of a described model (used for the size when weights and bytes are unknown).", Examples = [new("small", "384 dimensions", 384)],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/models/{id}*"], Description = "Built-in embedding model id (catalog id from GET /api/v1/admin/models).",
            Examples = [new("e5", "Multilingual E5 small", "multilingual-e5-small"), new("gemma", "EmbeddingGemma", "embeddinggemma-300m")],
        },
        Flag("acceptLicense", "Accept the model's license terms (required for models with license terms; audited)."),
        new()
        {
            Name = "gitMode", Description = "How the folder is read (RemoteMirror checks remoteUrl instead of the path).", Default = "Auto",
            Values = [new("Auto", "Git working tree when the folder is a repository, plain files otherwise."), new("WorkingTree", "The Git working tree, including uncommitted changes."),
                new("Ref", "A committed branch, tag or commit."), new("RemoteMirror", "A mirror of a remote repository (remoteUrl)."), new("None", "Plain files; Git is ignored.")],
            Examples = [new("auto", "Automatic", "Auto"), new("remote", "Remote mirror", "RemoteMirror")],
        },
        new()
        {
            Name = "remoteUrl", Description = "Remote repository URL to check (gitMode=RemoteMirror).", MaxLength = 2048,
            Examples = [new("https", "An HTTPS remote", "https://git.example.com/shop/backend.git")],
        },
        new()
        {
            Name = "days", Description = "Number of days back from now.", Default = "30", Minimum = 1, Maximum = 3660,
            Examples = [new("month", "The last 30 days", 30), new("week", "The last 7 days", 7)],
        },

        // ------------------------------------------------------------------ plugins, storage, updates
        new()
        {
            Name = "sha256", In = "path", Description = "SHA-256 (hex) of the plugin's main assembly.",
            Examples = [new("hash", "A SHA-256", "9f2c4e6a8b0d1f3e5a7c9e1b3d5f7a9c1e3b5d7f9a1c3e5b7d9f1a3c5e7b9d1f")],
        },
        new()
        {
            Name = "fileName", Description = "Original file name of the uploaded package or license (for messages and the audit log).", MaxLength = 255,
            Examples = [new("package", "A plugin package", "acme.search-boost-1.2.0.cipkg"), new("license", "A license file", "acme.search-boost.license")],
        },
        new()
        {
            Name = "acceptFreeTerms", Description = "The version of the free-plugin terms the administrator accepted (required for a free plugin with free-plugin terms; GET /api/v1/admin/plugins/catalog/plugins shows the terms).", MaxLength = 20,
            Examples = [new("terms", "The terms version", Infrastructure.Plugins.FreePluginTerms.Version)],
        },
        // Removing a plugin: which of its data is deleted with it.
        new()
        {
            Name = "delete", Routes = ["api/v1/admin/plugins/packages/{pluginId}"],
            Description = "A kind of the plugin's data to delete (repeat for several); omit to keep all of it. Which kinds the plugin has: GET /api/v1/admin/plugins/packages/{pluginId}/data.",
            Values =
            [
                new(Infrastructure.Plugins.PluginDataKindNames.DataStore, "Entries of the plugin data store"), new(Infrastructure.Plugins.PluginDataKindNames.ProtectedStore, "The plugin's protected data"),
                new(Infrastructure.Plugins.PluginDataKindNames.Credentials, "Stored credentials"), new(Infrastructure.Plugins.PluginDataKindNames.Permissions, "Granted permissions"),
                new(Infrastructure.Plugins.PluginDataKindNames.Licence, "The plugin license"), new(Infrastructure.Plugins.PluginDataKindNames.Selections, "Selections of what the plugin provides"),
                new(Infrastructure.Plugins.PluginDataKindNames.Settings, "The plugin's settings"),
                new(Infrastructure.Plugins.PluginDataKindNames.IndexedDocuments, "The indexed documents of the folders its source connector reads"),
            ],
            Examples = [new("store", "The data store", new[] { Infrastructure.Plugins.PluginDataKindNames.DataStore }),
                new("several", "Settings and credentials", new[] { Infrastructure.Plugins.PluginDataKindNames.Settings, Infrastructure.Plugins.PluginDataKindNames.Credentials })],
        },
        new()
        {
            Name = "confirm", Routes = ["api/v1/admin/plugins/packages/{pluginId}"],
            Description = "The plugin id again, required when delete is given: confirms that the data is deleted for good.",
            Examples = [new("plugin", "The id of the removed plugin", "acme.search-boost")],
        },
        new()
        {
            Name = "pluginId", In = "path", Description = "Plugin id (id in the plugin manifest).", Examples = [new("plugin", "A plugin id", "acme.search-boost")],
        },
        new()
        {
            Name = "receiptId", In = "path", Description = "Id of a seat deactivation receipt (as listed in the seats of GET /api/v1/admin/plugins/licenses/{pluginId}).",
            Examples = [new("receipt", "A receipt id", "RCPT-3F2A9C41D07B5E68")],
        },
        new()
        {
            Name = "name", In = "path", Routes = ["api/v1/admin/plugins/credentials/{pluginId}/{name}"],
            Description = "Name of a credential the plugin declares (credential:<name> in GET /api/v1/admin/plugins/permissions/{pluginId}).",
            Examples = [new("token", "An API token", "github-token")],
        },
        // Plugin data store (plugin API 1.6): the entry listing's filters and paging.
        Flag("pluginWide", "Only the plugin-wide entries (not those of a project)."),
        new()
        {
            Name = "collection", Routes = ["api/v1/admin/plugins/data/{pluginId}/entries"], Description = "Only entries of this collection.",
            Examples = [new("collection", "A collection", "summaries")],
        },
        new()
        {
            Name = "prefix", Routes = ["api/v1/admin/plugins/data/{pluginId}/entries"], Description = "Only entries whose key starts with this text.",
            Examples = [new("prefix", "Keys of one folder", "src/orders/")],
        },
        new()
        {
            Name = "tag", Routes = ["api/v1/admin/plugins/data/{pluginId}/entries"], Description = "Only entries with this tag.",
            Examples = [new("tag", "A tag", "stale")],
        },
        new()
        {
            Name = "limit", Routes = ["api/v1/admin/plugins/data/{pluginId}/entries"], Description = "Entries per page (at most 500).", Default = "100", Minimum = 1, Maximum = 500,
            Examples = [new("default", "100 entries", 100), new("large", "500 entries", 500)],
        },
        new()
        {
            Name = "after", Routes = ["api/v1/admin/plugins/data/{pluginId}/entries"], Description = "Paging cursor: next of the previous page; omit for the first page.",
            Examples = [new("cursor", "The next page", "1042")],
        },
        new()
        {
            Name = "token", Routes = ["api/v1/ui-contributions/downloads/{token}"], Description = "One-time download token from the link a plugin button returned; bound to the user who pressed the button, valid for 5 minutes.",
            Examples = [new("token", "A download link token", "dl_8f3c2a91b7e04d6a")],
        },
        // ContextIndex Cloud downloads
        new()
        {
            Name = "pluginId", In = "query", Routes = ["api/v1/admin/cloud/artifacts"], Description = "Plugin id (id in the plugin manifest and the cloud store).",
            Examples = [new("plugin", "A plugin id", "acme.search-boost")],
        },
        new()
        {
            Name = "kind", Routes = ["api/v1/admin/cloud/artifacts"], Description = "Only downloads of this kind; omit for every kind.", Closed = true,
            Values =
            [
                new("plugin-package", "The plugin package of exactly this ContextIndex version"), new("index-bundle", "Prepared index bundles"),
                new("model", "Model files"), new("other", "Other files"),
            ],
            Examples = [new("package", "The plugin package", "plugin-package"), new("model", "Models", "model")],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/cloud/downloads/{id}*"], Description = "Download id (id in GET /api/v1/admin/cloud/downloads).",
            Examples = [new("download", "A download id", "dl_3f9c2a7e5b1d4c8e9a6f2d7b")],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/usage-statistics/sent/{id}"], Description = "Sent report id (id in GET /api/v1/admin/usage-statistics/sent).",
            Minimum = 1, Examples = [new("report", "A sent report id", 12)],
        },
        new()
        {
            Name = "type", In = "path", Description = "Connector type.", Values = [new("postgresql", "PostgreSQL server with pgvector.")],
            Examples = [new("postgresql", "PostgreSQL", "postgresql")],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/storage/databases/{id}"], Description = "Project database id (id in GET /api/v1/admin/storage/databases).",
            Examples = [new("database", "A project database id", GuidExample)],
        },
        new()
        {
            Name = "processes", Description = "ContextIndex processes that connect to the same servers (web hosts, background CLI commands, stdio MCP servers); each has its own pools.",
            Default = "2", Minimum = 1, Maximum = 1000, Examples = [new("default", "Web host and one CLI or MCP process", 2), new("scaled", "Three web instances and two CLI jobs", 5)],
        },
        new()
        {
            Name = "confirmProjectName", Description = "The project's name, typed again to confirm the permanent removal.", Examples = [new("name", "The project name", "Shop backend")],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/storage/jobs/{id}"], Description = "Storage job id (database change or reindexing).",
            Examples = [new("job", "A job id", GuidExample)],
        },

        // ------------------------------------------------------------------ monitoring
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/monitoring/notifications/{id}*"], Description = "Notification id.", Minimum = 1, Examples = [new("notification", "A notification id", 87)],
        },
        Flag("includeResolved", "Also return resolved notifications."),
        new()
        {
            Name = "history", Description = "Number of recent runs in the performance history.", Default = "50", Minimum = 1,
            Examples = [new("default", "50 runs", 50), new("short", "Ten runs", 10)],
        },
        new()
        {
            Name = "history", Routes = ["api/v1/admin/monitoring/indexing"], Description = "Number of recent runs per project in the performance history.", Default = "10", Minimum = 1,
            Examples = [new("default", "Ten runs", 10)],
        },
        new()
        {
            Name = "range", Description = "Time window ending now (or pass from and to instead).", Default = "24h",
            Values = [new("15m", "Last 15 minutes"), new("1h", "Last hour"), new("6h", "Last 6 hours"), new("24h", "Last 24 hours"), new("7d", "Last 7 days"),
                new("30d", "Last 30 days"), new("90d", "Last 90 days"), new("1y", "Last year")],
            Examples = [new("day", "Last 24 hours", "24h"), new("week", "Last 7 days", "7d")],
        },
        new()
        {
            Name = "range", Routes = ["api/v1/chat/usage*", "api/v1/admin/chat/analytics*"], Description = "Time window ending now (or pass from and to instead).", Default = "30d",
            Values = [new("1h", "Last hour"), new("24h", "Last 24 hours"), new("7d", "Last 7 days"), new("30d", "Last 30 days"), new("90d", "Last 90 days"), new("365d", "Last year")],
            Examples = [new("month", "Last 30 days", "30d"), new("week", "Last 7 days", "7d")],
        },
        // ------------------------------------------------------------------ token analytics (counts only)
        new()
        {
            Name = "range", Routes = ["api/v1/admin/token-analytics*", "api/v1/account/usage/tokens"], Description = "Period ending today (UTC days), or pass from and to instead.",
            Default = "30d", Closed = true, Aliases = ["1y"],
            Values = [new("7d", "Last 7 days"), new("30d", "Last 30 days"), new("90d", "Last 90 days"), new("365d", "Last year"), new("all", "Since the oldest day with data")],
            Examples = [new("month", "Last 30 days", "30d"), new("all", "Since the installation", "all")],
        },
        new()
        {
            Name = "from", Routes = ["api/v1/admin/token-analytics*", "api/v1/account/usage/tokens"], Description = "First UTC day (yyyy-MM-dd, inclusive), together with to.",
            Examples = [new("month", "From the first of the month", "2026-11-01")],
        },
        new()
        {
            Name = "to", Routes = ["api/v1/admin/token-analytics*", "api/v1/account/usage/tokens"], Description = "Last UTC day (yyyy-MM-dd, inclusive), together with from.",
            Examples = [new("month", "Until the end of the month", "2026-11-30")],
        },
        new()
        {
            Name = "projectId", In = "query", Routes = ["api/v1/admin/token-analytics*", "api/v1/account/usage/tokens"], Description = "Only the calls about this one project.",
            Examples = [new("project", "One project", "my-blog")],
        },
        new()
        {
            Name = "userId", Routes = ["api/v1/admin/token-analytics*"], Description = "Only the calls of this user (local user id).",
            Examples = [new("user", "One user", "3f2c9a4e-0b1d-4c5e-9f6a-7b8c9d0e1f2a")],
        },
        new()
        {
            Name = "clientKind", Routes = ["api/v1/admin/token-analytics*"], Description = "Only the calls of this kind of client.", Closed = true,
            Values = [new("api-key", "An API key"), new("oauth", "An OAuth client"), new("mcp-client", "An MCP client without its own credential (local stdio server)"),
                new("ui", "The web UI"), new("chat", "The AI chat"), new("session", "A browser session calling the API"), new("local", "The CLI in local mode"),
                new("anonymous", "Not signed in")],
            Examples = [new("key", "API keys", "api-key")],
        },
        new()
        {
            Name = "clientId", Routes = ["api/v1/admin/token-analytics*"], Description = "Only the calls of this client: the API key id, the OAuth client id or the MCP client name.",
            Examples = [new("client", "An MCP client", "claude-code")],
        },
        new()
        {
            Name = "channel", Routes = ["api/v1/admin/token-analytics*"], Description = "Only the calls of this channel.", Closed = true,
            Values = [new("ui", "Searches in the web UI"), new("api", "HTTP API calls"), new("mcp", "MCP tool calls"), new("chat", "AI chat answers")],
            Examples = [new("mcp", "MCP tool calls", "mcp")],
        },
        new()
        {
            Name = "kind", Routes = ["api/v1/admin/token-analytics/export"], Description = "What to export.", Default = "records", Closed = true,
            Values = [new("records", "The raw records (one row per call; kept for the raw retention)"), new("daily", "The daily totals (kept until deleted)")],
            Examples = [new("records", "Raw records", "records"), new("daily", "Daily totals", "daily")],
        },
        new()
        {
            Name = "format", Routes = ["api/v1/admin/token-analytics/export"], Description = "Export format.", Default = "csv", Closed = true,
            Values = [new("csv", "CSV with a header row"), new("json", "JSON")], Examples = [new("csv", "CSV", "csv")],
        },
        new()
        {
            Name = "groupBy", Description = "Dimension to group by.", Default = "operation",
            Values = [new("operation", "Endpoint (route template) or MCP tool"), new("status", "HTTP status code"), new("statusClass", "2xx, 4xx, 5xx"), new("channel", "api, mcp-http, mcp"),
                new("transport", "HTTP or stdio"), new("user", "User"), new("apiKey", "API key"), new("client", "OAuth/MCP client"), new("clientLabel", "Client name"),
                new("caller", "User, key or client"), new("project", "Project"), new("authMethod", "cookie, api_key, oauth, anonymous"), new("instance", "Web host instance")],
            Examples = [new("operation", "Per endpoint", "operation"), new("status", "Per status code", "status")],
        },
        new()
        {
            Name = "groupBy", Routes = ["api/v1/monitoring/projects/{projectId}/usage"], Description = "Dimension to group by (no per-user or per-key data).", Default = "operation",
            Values = [new("operation", "Endpoint or MCP tool"), new("status", "HTTP status code"), new("statusClass", "2xx, 4xx, 5xx"), new("channel", "api, mcp-http, mcp"), new("transport", "HTTP or stdio")],
            Examples = [new("operation", "Per endpoint", "operation")],
        },
        new()
        {
            Name = "status", Description = "Only runs with this status.",
            Values = [new("Queued", "Waiting"), new("Running", "In progress"), new("Succeeded", "Finished"), new("CompletedWithErrors", "Finished with file errors"),
                new("Failed", "Failed"), new("Cancelled", "Cancelled"), new("Interrupted", "Interrupted by a restart")],
            Examples = [new("failed", "Failed runs", "Failed")],
        },
        new()
        {
            Name = "trigger", Description = "Only runs started this way.",
            Values = [new("Manual", "UI"), new("Schedule", "Interval"), new("Watch", "File watcher"), new("Startup", "Start of the server"), new("Api", "HTTP API"), new("Cli", "Command line"),
                new("ConfigurationChange", "Project configuration change"), new("StorageMigration", "Database change")],
            Examples = [new("api", "Started through the API", "Api")],
        },
        new()
        {
            Name = "from", Description = "Start of the time window (ISO 8601, UTC recommended).", Examples = [new("start", "1 November 2026", "2026-11-01T00:00:00Z")],
        },
        new()
        {
            Name = "to", Description = "End of the time window (ISO 8601); default now.", Examples = [new("end", "22 November 2026", "2026-11-22T00:00:00Z")],
        },
        new()
        {
            Name = "file", Description = "Only entries of this file (path, or part of it).", Examples = [new("file", "A source file", "backend/src/Orders/OrderService.cs")],
        },
        Flag("fullRebuild", "Re-read every file instead of only changed ones."),
        new()
        {
            Name = "level", Description = "Minimum log level.", Values = [new("debug", "Everything"), new("information", "Information and above"), new("warning", "Warnings and errors"), new("error", "Errors only")],
            Examples = [new("warning", "Warnings and errors", "warning")],
        },
        new()
        {
            Name = "stage", Description = "Only entries of this indexing stage, for example read, analyze, embed or store.", Examples = [new("embed", "Embedding", "embed")],
        },
        Flag("descending", "Newest entries first."),
        new()
        {
            Name = "format", Routes = ["api/v1/monitoring/indexing/runs/{runId}/log/export"], Description = "Export format.", Default = "json", Closed = true,
            Values = [new("json", "JSON array"), new("csv", "CSV with a header row")], Examples = [new("csv", "CSV", "csv")],
        },
        new()
        {
            Name = "format", Routes = ["api/v1/admin/monitoring/requests/export"], Description = "Export format.", Default = "csv", Closed = true,
            Values = [new("csv", "CSV with a header row"), new("json", "JSON")], Examples = [new("csv", "CSV", "csv")],
        },
        new()
        {
            Name = "format", Routes = ["api/v1/admin/monitoring/diagnostics-package"], Description = "Package format.", Default = "zip", Closed = true,
            Values = [new("zip", "diagnostics.json and CSV files"), new("html", "A self-contained HTML report"), new("pdf", "The same report as PDF")],
            Examples = [new("zip", "ZIP archive", "zip"), new("html", "HTML report", "html")],
        },
        new()
        {
            Name = "seconds", Description = "How many seconds of in-memory samples to return (1-900).", Default = "300", Minimum = 1, Maximum = 900,
            Examples = [new("default", "Five minutes", 300), new("minute", "One minute", 60)],
        },
        new()
        {
            Name = "window", Routes = ["api/v1/admin/monitoring/resources/gpus"],
            Description = "Seconds of in-memory samples each device's average utilization covers (1-900).", Default = "60", Minimum = 1, Maximum = 900,
            Examples = [new("default", "One minute", 60), new("five-minutes", "Five minutes", 300)],
        },
        new()
        {
            Name = "metric", Description = "Metrics to return (repeat), for example host.cpu.percent, process.cpu.percent, host.memory.used_percent.",
            Examples = [new("cpu", "CPU", new[] { "host.cpu.percent", "process.cpu.percent" }), new("memory", "Memory", new[] { "host.memory.used_percent" })],
        },
        new()
        {
            Name = "instance", Description = "Only this web host instance (machine name; several in central mode).", Examples = [new("instance", "An instance", "ci-web-01")],
        },
        new()
        {
            Name = "channel", Description = "Request channels to include (repeat).",
            Values = [new("api", "HTTP API"), new("mcp-http", "Remote MCP over HTTP"), new("mcp", "Local MCP (stdio)")],
            Examples = [new("api", "HTTP API only", new[] { "api" }), new("mcp", "MCP only", new[] { "mcp-http", "mcp" })],
        },
        new()
        {
            Name = "userId", Description = "Only this user (user id).", Examples = [new("user", "A user id", GuidExample)],
        },
        new()
        {
            Name = "apiKeyId", Description = "Only this API key (key id).", Examples = [new("key", "An API key id", GuidExample2)],
        },
        new()
        {
            Name = "clientId", In = "query", Description = "Only this OAuth/MCP client (client id).", Examples = [new("client", "A client id", "vscode-mcp")],
        },
        new()
        {
            Name = "authMethod", Description = "Only requests authenticated this way.",
            Values = [new("cookie", "Browser session"), new("api_key", "API key"), new("oauth", "OAuth access token"), new("anonymous", "Unauthenticated")],
            Examples = [new("api_key", "API keys", "api_key")],
        },
        new()
        {
            Name = "operation", Description = "Only this operation: route template of an endpoint or MCP tool name.", Examples = [new("search", "The search endpoint", "GET /api/v1/search")],
        },
        new()
        {
            Name = "transport", Description = "Only this transport.", Values = [new("http", "HTTP"), new("stdio", "Local MCP over stdio")], Examples = [new("http", "HTTP", "http")],
        },
        new()
        {
            Name = "maxGroups", Description = "Maximum groups to return (the rest is summed up as other).", Default = "100", Minimum = 1,
            Examples = [new("default", "100 groups", 100), new("top", "Top ten", 10)],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/monitoring/reference-queries/{id}"], Description = "Reference query id.", Minimum = 1,
            Examples = [new("query", "A reference query id", 3)],
        },
        Flag("check", "Also test that each model can be loaded and embeds a sample text."),

        // ------------------------------------------------------------------ chat
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/chat/conversations/{id}*"], Description = "Conversation id.", Examples = [new("conversation", "A conversation id", GuidExample)],
        },
        new()
        {
            Name = "attachmentId", In = "path", Description = "Attachment id within the conversation.", Examples = [new("attachment", "An attachment id", GuidExample)],
        },
        new()
        {
            Name = "messageId", In = "path", Description = "Message id (the answer) within the conversation.", Minimum = 1, Examples = [new("message", "A message id", 128)],
        },
        new()
        {
            Name = "model", In = "query", Description = "Only this chat model (model id).", Examples = [new("model", "A local model", "qwen2.5-7b-instruct-q4_k_m")],
        },
        new()
        {
            Name = "modelId", In = "path", Description = "Chat model id (catalog id or the id of an installed model).", Examples = [new("model", "A local model", "qwen2.5-7b-instruct-q4_k_m")],
        },
        new()
        {
            Name = "model", In = "path", Description = "Chat model id.", Examples = [new("model", "A local model", "qwen2.5-7b-instruct-q4_k_m")],
        },
        Flag("discard", "Delete the partial file instead of keeping it for a resume."),
        new()
        {
            Name = "sort", Description = "Order of the Hugging Face results.", Default = "downloads",
            Values = [new("downloads", "Most downloaded first"), new("likes", "Most liked first"), new("updated", "Recently updated first")],
            Examples = [new("downloads", "Most downloaded", "downloads")],
        },
        new()
        {
            Name = "minParams", Description = "Smallest model size in billions of parameters.", Minimum = 0, Examples = [new("small", "At least 1 B", 1)],
        },
        new()
        {
            Name = "maxParams", Description = "Largest model size in billions of parameters.", Minimum = 0, Examples = [new("medium", "At most 14 B", 14)],
        },
        new()
        {
            Name = "quantization", Description = "Only files with this quantization (GGUF type).", Examples = [new("q4", "4-bit K-quant", "Q4_K_M"), new("q8", "8-bit", "Q8_0")],
        },
        Flag("fitsInMemory", "Only models whose file fits into the free memory (RAM or VRAM) of this server."),
        new()
        {
            Name = "maxFileBytes", Description = "Largest file size in bytes.", Minimum = 1, Examples = [new("8gb", "8 GB", 8_000_000_000L)],
        },
        Flag("permissiveOnly", "Only models with a permissive license (Apache-2.0, MIT, ...)."),
        new()
        {
            Name = "language", Description = "Only models tagged with this language (ISO 639-1).", Examples = [new("en", "English", "en"), new("ar", "Arabic", "ar")],
        },
        new()
        {
            Name = "task", Description = "Only models for this Hugging Face task.", Examples = [new("text", "Text generation", "text-generation")],
        },
        new()
        {
            Name = "repository", Description = "Hugging Face repository (owner/name).", RequiredMessage = "The repository (owner/name) is required.", MaxLength = 200,
            Examples = [new("qwen", "Qwen 2.5 7B Instruct (GGUF)", "Qwen/Qwen2.5-7B-Instruct-GGUF")],
        },
        new()
        {
            Name = "revision", Description = "Branch, tag or commit of the repository.", Default = "main", Examples = [new("main", "Main branch", "main")],
        },
        new()
        {
            Name = "name", In = "path", Routes = ["api/v1/admin/chat/secrets/{name}"], Description = "Secret name.",
            Values = [new("huggingface-token", "Access token for gated Hugging Face repositories"), new("openai-api-key", "API key of the OpenAI-compatible endpoint")],
            Examples = [new("huggingface", "Hugging Face token", "huggingface-token")],
        },

        new()
        {
            Name = "user", In = "path", Routes = ["api/v1/admin/users/{user}*", "api/v1/admin/chat/users/{user}"], Description = "The user: id or user name.",
            Examples = [new("name", "A user name", "alice"), new("id", "A user id", GuidExample)],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/permissions/{id}"], Description = "Permission grant id (from GET /api/v1/admin/permissions).", Minimum = 1,
            Examples = [new("grant", "A grant", 42)],
        },
        new()
        {
            Name = "name", In = "path", Routes = ["api/v1/admin/sign-in-policy/secrets/{name}"], Description = "Secret name.",
            Values = [new("sms-twilio-auth-token", "Twilio auth token"), new("sms-http-auth-value", "Value of the authentication header of the HTTP SMS gateway")],
            Examples = [new("twilio", "Twilio auth token", "sms-twilio-auth-token")],
        },
        new()
        {
            Name = "includePackages", Routes = ["api/v1/projects/{projectId}/structure"], Description = "List the external packages each sub-project references (default: counts only).",
            Examples = [new("packages", "With packages", true)],
        },
        new()
        {
            Name = "confirmShortInterval", Routes = ["api/v1/admin/observability*"],
            Description = "Second confirmation for an export interval below 5 seconds (a lot of data and CPU).", Examples = [new("confirm", "Confirm the short interval", true)],
        },
        new()
        {
            Name = "confirmAutoDelete", Routes = ["api/v1/admin/observability*"],
            Description = "Second confirmation for turning on the automatic deletion of log files (retention or delete-oldest at a size cap).",
            Examples = [new("confirm", "Confirm automatic deletion", true)],
        },
        new()
        {
            Name = "model", In = "query", Routes = ["api/v1/admin/embedding-hardware/compatibility"], MaxLength = 200,
            Description = "A name for the model in the answer (for example its Hugging Face repository).", Examples = [new("repository", "A Hugging Face model", "BAAI/bge-small-en-v1.5")],
        },
        new()
        {
            Name = "bytes", In = "query", Routes = ["api/v1/admin/embedding-hardware/compatibility"], Minimum = 1, RequiredMessage = "The size of the model in bytes is required.",
            Description = "Size of the model's files in bytes.", Examples = [new("small", "About 133 MB", 133_000_000)],
        },
        new()
        {
            Name = "gpuRecommended", Routes = ["api/v1/admin/embedding-hardware/compatibility"],
            Description = "True for a precision made for GPUs (fp16); false for int8 or fp32.", Examples = [new("fp16", "An fp16 export", true)],
        },
        new()
        {
            Name = "range", Routes = ["api/v1/account/usage/mcp"], Description = "Time window ending now (or pass from and to instead).", Default = "7d",
            Examples = [new("week", "The last 7 days", "7d")],
        },

        // ------------------------------------------------------------------ embedding models from Hugging Face
        new()
        {
            Name = "q", Routes = ["api/v1/admin/models/huggingface/*"], Description = "Search text for Hugging Face embedding models (family, author, language); empty lists the most popular ones.",
            Examples = [new("e5", "E5 family", "multilingual-e5"), new("bge", "BGE family", "bge-small")],
        },
        Flag("multilingual", "Only models tagged multilingual or listing at least five languages."),
        new()
        {
            Name = "maxBytes", Description = "Largest estimated size of the smallest ONNX file in bytes (models of unknown size are kept).", Minimum = 1,
            Examples = [new("500mb", "500 MB", 500_000_000L)],
        },
        new()
        {
            Name = "precision", Description = "Only repositories with an ONNX file of this precision.",
            Values = [new("fp32", "Full precision"), new("fp16", "Half precision (GPU)"), new("int8", "8-bit quantized (CPU)"), new("q4", "4-bit weights")],
            Examples = [new("int8", "8-bit quantized", "int8")],
        },
        new()
        {
            Name = "file", Description = "Path of the ONNX file in the repository (default: the recommended file).", MaxLength = 300,
            Examples = [new("int8", "The int8 export", "onnx/model_quantized.onnx")],
        },
        new()
        {
            Name = "repository", Routes = ["api/v1/admin/models/huggingface/*"], Description = "Hugging Face repository (owner/name).",
            RequiredMessage = "The repository (owner/name) is required.", MaxLength = 200,
            Examples = [new("e5", "Xenova/multilingual-e5-small", "Xenova/multilingual-e5-small"), new("minilm", "all-MiniLM-L6-v2", "sentence-transformers/all-MiniLM-L6-v2")],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/models/huggingface/*"], Description = "Id of an embedding model from Hugging Face (hf-…, from the downloads or the installed list).",
            Examples = [new("model", "A model id", "hf-bge-small-en-v1.5-int8-1a2b3c4d")],
        },

        // ------------------------------------------------------------------ notifications
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/notifications/webhooks/{id}*"], Description = "System webhook id.", Examples = [new("webhook", "A webhook id", GuidExample)],
        },
        new()
        {
            Name = "status", Routes = ["api/v1/admin/notifications/deliveries"], Description = "Only deliveries with this status.",
            Values = [new("pending", "Waiting to be sent"), new("sending", "Being sent"), new("retrying", "Failed, retried later"), new("sent", "Delivered"), new("failed", "Gave up"),
                new("suppressed", "Not sent (quiet hours, disabled channel)")],
            Examples = [new("failed", "Failed deliveries", "failed")],
        },
        new()
        {
            Name = "channel", Routes = ["api/v1/admin/notifications/deliveries"], Description = "Only deliveries of this channel.",
            Values = [new("inapp", "In the web UI"), new("email", "E-mail"), new("telegram", "Telegram"), new("webhook", "Webhook")],
            Examples = [new("email", "E-mail", "email")],
        },
        new()
        {
            Name = "type", In = "query", Description = "Only deliveries of this notification type.", Examples = [new("indexing", "Failed indexing runs", "indexing.failed")],
        },
        new()
        {
            Name = "before", Description = "Paging cursor: only deliveries older than this id (nextBefore of the previous page).", Minimum = 1,
            Examples = [new("cursor", "The next page", 5120)],
        },
        new()
        {
            Name = "id", In = "path", Routes = ["api/v1/admin/notifications/deliveries/{id}*"], Description = "Delivery id.", Minimum = 1, Examples = [new("delivery", "A delivery id", 5120)],
        },
        new()
        {
            Name = "userId", In = "path", Description = "User id.", Examples = [new("user", "A user id", GuidExample)],
        },
        new()
        {
            Name = "clientId", In = "path", Description = "OAuth client id.", Examples = [new("client", "A client id", "vscode-mcp")],
        },
        // ------------------------------------------------------------------ log store (Administration → Logs)
        new()
        {
            Name = "stream", Routes = ["api/v1/admin/logs*"], Description = "Which log: the application log or the security log.", Default = "app", Closed = true,
            Values = [new("app", "Application log"), new("security", "Security log (audit events, sign-ins)")], Examples = [new("security", "Security log", "security")],
        },
        new()
        {
            Name = "text", Routes = ["api/v1/admin/logs*"], Description = "Full text: entries whose message, exception, category or values contain this text (case-insensitive).",
            MaxLength = 500, Examples = [new("timeout", "Entries mentioning a timeout", "timeout")],
        },
        new()
        {
            Name = "minLevel", Routes = ["api/v1/admin/logs*"], Description = "Lowest level of the entries.", Closed = true,
            Values = [new("Trace", "Everything"), new("Debug", "Debug and above"), new("Information", "Information and above"), new("Warning", "Warnings and errors"),
                new("Error", "Errors"), new("Critical", "Critical errors only")],
            Examples = [new("warnings", "Warnings and errors", "Warning")],
        },
        new()
        {
            Name = "category", Routes = ["api/v1/admin/logs*"], Description = "Only entries whose category starts with this text.", MaxLength = 300,
            Examples = [new("indexing", "The indexing module", "ContextIndex.Modules.Indexing")],
        },
        new()
        {
            Name = "traceId", Routes = ["api/v1/admin/logs*"], Description = "Only entries of this trace (W3C trace id): everything one request logged.", MaxLength = 64,
            Examples = [new("trace", "A trace id", "4bf92f3577b34da6a3ce929d0e0e4736")],
        },
        new()
        {
            Name = "requestId", Routes = ["api/v1/admin/logs*"], Description = "Only entries of this ASP.NET Core request id.", MaxLength = 100,
            Examples = [new("request", "A request id", "0HN8KQ4A1B2C3:00000001")],
        },
        new()
        {
            Name = "userId", Routes = ["api/v1/admin/logs*"], Description = "Only entries of this user (user id; in the security log also the actor name).", MaxLength = 450,
            Examples = [new("user", "A user id", GuidExample)],
        },
        new()
        {
            Name = "channel", Routes = ["api/v1/admin/logs*"], Description = "Only entries of requests of this channel.",
            Values = [new("ui", "Web UI"), new("api", "HTTP API"), new("mcp", "MCP"), new("oauth", "OAuth"), new("background", "Background work")],
            Examples = [new("api", "HTTP API", "api")],
        },
        new()
        {
            Name = "from", Routes = ["api/v1/admin/logs/files"], Description = "First day (yyyy-MM-dd, UTC) of the files.", Examples = [new("day", "1 November 2026", "2026-11-01")],
        },
        new()
        {
            Name = "to", Routes = ["api/v1/admin/logs/files"], Description = "Last day (yyyy-MM-dd, UTC) of the files.", Examples = [new("day", "22 November 2026", "2026-11-22")],
        },
        new()
        {
            Name = "cursor", Routes = ["api/v1/admin/logs", "api/v1/admin/logs/"], Description = "Paging cursor: older entries after the page that returned it as next.", MaxLength = 200,
            Examples = [new("cursor", "The next page", "contextindex-20261122-001:5120")],
        },
        new()
        {
            Name = "pageSize", Routes = ["api/v1/admin/logs", "api/v1/admin/logs/"], Description = "Entries per page.", Default = "100", Minimum = 1, Maximum = 500,
            Examples = [new("default", "100 entries", 100)],
        },
        new()
        {
            Name = "after", Routes = ["api/v1/admin/logs/newer"], Description = "Cursor of the newest entry already shown (latest of the previous call); omit for the newest file.",
            MaxLength = 200, Examples = [new("cursor", "After this entry", "contextindex-20261122-001:5120")],
        },
        new()
        {
            Name = "folder", Routes = ["api/v1/admin/logs/folder-check"], Description = "Absolute folder path (local, mapped drive or UNC share); omit for the default folder.",
            MaxLength = 400, Examples = [new("share", "A network share", @"\\server\logs\contextindex"), new("local", "A local folder", "/var/log/contextindex")],
        },
        new()
        {
            Name = "format", Routes = ["api/v1/admin/logs/export"], Description = "Export format.", Default = "jsonl", Closed = true,
            Values = [new("jsonl", "JSON Lines (one entry per line)"), new("csv", "CSV for spreadsheets")], Examples = [new("csv", "CSV", "csv")],
        },
    ];

    private static ApiParameterDoc Flag(string name, string description) => new()
    {
        Name = name, Description = description, Default = "false", Examples = [new("on", "Enabled", true), new("off", "Disabled (default)", false)],
    };

    private static readonly IReadOnlyDictionary<string, ApiParameterDoc[]> ByName =
        Entries.GroupBy(e => e.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.ToArray(), StringComparer.Ordinal);

    /// <summary>All entries (for tests and documentation).</summary>
    public static IReadOnlyList<ApiParameterDoc> All => Entries;

    /// <summary>The route template of an endpoint, normalized for <see cref="Find"/> (no leading slash, no route constraints).</summary>
    public static string RouteOf(Endpoint? endpoint) => endpoint is RouteEndpoint route ? NormalizeRoute(route.RoutePattern.RawText ?? "") : "";

    public static string NormalizeRoute(string template) => RouteParameter().Replace(template.TrimStart('/'), "{${name}}");

    /// <summary>The documentation of a parameter of a route (most specific entry), or null when the parameter is not documented.</summary>
    public static ApiParameterDoc? Find(string route, string name, string? location = null)
    {
        if (!ByName.TryGetValue(name, out var candidates))
        {
            var match = ByName.Keys.FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));
            if (match is null) return null;
            candidates = ByName[match];
        }
        ApiParameterDoc? best = null;
        var bestScore = -1;
        foreach (var entry in candidates)
        {
            if (location is not null && entry.In is not null && !string.Equals(entry.In, location, StringComparison.OrdinalIgnoreCase)) continue;
            var score = Score(entry, route);
            if (score > bestScore)
            {
                best = entry;
                bestScore = score;
            }
        }
        return best;
    }

    private static int Score(ApiParameterDoc entry, string route)
    {
        var located = entry.In is null ? 0 : 1;
        if (entry.Routes.Count == 0) return located;
        var score = -1;
        foreach (var pattern in entry.Routes)
        {
            if (pattern.EndsWith('*'))
            {
                if (route.StartsWith(pattern[..^1], StringComparison.OrdinalIgnoreCase)) score = Math.Max(score, 2 + pattern.Length * 2 + located);
            }
            else if (string.Equals(pattern, route, StringComparison.OrdinalIgnoreCase))
            {
                score = Math.Max(score, 3 + pattern.Length * 2 + located);
            }
        }
        return score;
    }

    [GeneratedRegex(@"\{\*{0,2}(?<name>[^}:=?]+)[^}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex RouteParameter();
}
