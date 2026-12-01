// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Knowledge.Explorer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>Query parameters shared by the graph explorer endpoints.</summary>
public sealed class ExplorerQueryParameters
{
    /// <summary>Projects to include (repeat: project=a&amp;project=b). The file graph needs exactly one.</summary>
    [FromQuery(Name = "project")] public string[]? Project { get; set; }
    /// <summary>files: a file (path, source/path or document key); knowledge: entity key or name; cross-project: project id.</summary>
    [FromQuery(Name = "focus")] public string? Focus { get; set; }
    /// <summary>files: the directory shown as the root of the tree (source/path).</summary>
    [FromQuery(Name = "path")] public string? Path { get; set; }
    /// <summary>Node ids to expand (repeat). Knowledge: prefix out: or in: for one direction.</summary>
    [FromQuery(Name = "expand")] public string[]? Expand { get; set; }
    [FromQuery(Name = "depth")] public int? Depth { get; set; }
    /// <summary>both (default), outgoing or incoming.</summary>
    [FromQuery(Name = "direction")] public string? Direction { get; set; }
    /// <summary>Only nodes of these kinds (repeat).</summary>
    [FromQuery(Name = "kind")] public string[]? Kind { get; set; }
    /// <summary>Only relations of these kinds (repeat).</summary>
    [FromQuery(Name = "relationKind")] public string[]? RelationKind { get; set; }
    /// <summary>verified, documented (default) or inferred.</summary>
    [FromQuery(Name = "minimumCertainty")] public string? MinimumCertainty { get; set; }
    [FromQuery(Name = "branch")] public string? Branch { get; set; }
    [FromQuery(Name = "approvedOnly")] public bool? ApprovedOnly { get; set; }
    [FromQuery(Name = "committedOnly")] public bool? CommittedOnly { get; set; }
    /// <summary>knowledge: also follow containment (table → columns, class → members).</summary>
    [FromQuery(Name = "includeStructure")] public bool? IncludeStructure { get; set; }
    [FromQuery(Name = "maxNodes")] public int? MaxNodes { get; set; }
    [FromQuery(Name = "maxEdges")] public int? MaxEdges { get; set; }

    public ExplorerRequest ToRequest() => new()
    {
        Projects = Project, Focus = Focus, Path = Path, Expand = Expand, Depth = Depth, Direction = Direction, EntityKinds = Kind, RelationKinds = RelationKind,
        MinimumCertainty = MinimumCertainty, Branch = Branch, ApprovedOnly = ApprovedOnly ?? false, CommittedOnly = CommittedOnly ?? false,
        IncludeStructure = IncludeStructure ?? false, MaxNodes = MaxNodes, MaxEdges = MaxEdges,
    };
}

/// <summary>
/// Read-only HTTP API of the architecture and graph explorer (file graph, architecture map, knowledge graph, cross-project
/// map). Same authorization as the other knowledge endpoints: every project is authorized individually.
/// </summary>
public static class GraphExplorerEndpoints
{
    private const string Common =
        " Bounded: depth, maxNodes and maxEdges are capped by the server's graph limits; completeness reports truncation, omitted nodes and edges, " +
        "scan limits, unresolved references, excluded inferred relations and cycles. Nodes have stable, project-qualified ids (entities of different " +
        "projects are never merged); pass node ids in expand to load more lazily. Edges aggregate relations (count) and carry their strongest evidence " +
        "(document, lines, certainty, resolution, provenance). Projects whose database fails are listed in failedProjects (partial result).";

    public static IEndpointRouteBuilder MapGraphExplorerApi(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/v1/graph/explorer").RequireAuthorization(Policies.KnowledgeRead)
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<QueryArrayLimitFilter>().RequireRateLimiting("api")
            .WithTags("Graph explorer").WithProblemResponses();

        api.MapGet("/files", (HttpContext http, GraphExplorerService explorer, [AsParameters] ExplorerQueryParameters query) =>
                GetAsync(http, explorer, ExplorerViews.Files, query))
            .WithSummary("File graph of one project: directories, files and their dependencies.")
            .WithDescription("Source folders and directories (groups, opened lazily via expand), files, and file-level dependencies derived from the " +
                             "relations of the entities a file defines (imports, references, calls, inheritance, EF mappings, documentation links), " +
                             "plus the database objects files read or write. focus shows a file's outgoing and incoming dependencies." + Common)
            .Produces<ExplorerGraph>();

        api.MapGet("/architecture", (HttpContext http, GraphExplorerService explorer, [AsParameters] ExplorerQueryParameters query) =>
                GetAsync(http, explorer, ExplorerViews.Architecture, query))
            .WithSummary("Architecture map: projects, modules, services, endpoints, workers, entry points, databases.")
            .WithDescription("Components grouped by project and module (top-level folder), with roles that are verified (resolved framework base " +
                             "type), documented or inferred (naming convention), and the communication between them aggregated from their members' " +
                             "relations. crossBoundary marks edges between modules or projects. Large modules are collapsed (expand them by id)." + Common)
            .Produces<ExplorerGraph>();

        api.MapGet("/knowledge", (HttpContext http, GraphExplorerService explorer, [AsParameters] ExplorerQueryParameters query) =>
                GetAsync(http, explorer, ExplorerViews.Knowledge, query))
            .WithSummary("Knowledge graph around an entity (focus).")
            .WithDescription("Breadth-first neighbourhood of an entity (features, documents, classes, methods, services, tables, columns, keys, " +
                             "triggers, procedures, endpoints, diagrams) with provenance on every relationship. Ambiguous names return 409 with " +
                             "candidates." + Common)
            .Produces<ExplorerGraph>();

        api.MapGet("/cross-project", (HttpContext http, GraphExplorerService explorer, [AsParameters] ExplorerQueryParameters query) =>
                GetAsync(http, explorer, ExplorerViews.CrossProject, query))
            .WithSummary("Cross-project map: projects, their databases, project links and resolved cross-project relations.")
            .WithDescription("One node per readable project with its database (sqlite, postgresql, shared-*). Edges: configured project links " +
                             "(declared) and relations the linker resolved from one project into another, aggregated per project pair; focus or " +
                             "expand=p:{id} shows them entity by entity. Relations resolved only by name and endpoint contract matches between " +
                             "linked projects are reported as inferred." + Common)
            .Produces<ExplorerGraph>();

        api.MapGet("/{view}/mermaid", async (HttpContext http, GraphExplorerService explorer, string view, [AsParameters] ExplorerQueryParameters query) =>
                Results.Text(await explorer.GetMermaidAsync(await http.GetAccessScopeAsync(), view, query.ToRequest(), http.RequestAborted), "text/plain; charset=utf-8"))
            .WithSummary("Mermaid flowchart of an explorer view (files, architecture, knowledge, cross-project).")
            .WithDescription("Same parameters as the view; groups become subgraphs. Solid arrows: verified/documented; dotted: inferred; '?': unknown.")
            .Produces<string>(StatusCodes.Status200OK, "text/plain");
        return app;
    }

    private static async Task<IResult> GetAsync(HttpContext http, GraphExplorerService explorer, string view, ExplorerQueryParameters query) =>
        Results.Ok(await explorer.GetAsync(await http.GetAccessScopeAsync(), view, query.ToRequest(), http.RequestAborted));
}
