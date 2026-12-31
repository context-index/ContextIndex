// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Api.Documentation;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Infrastructure.Settings;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Hierarchy;
using ContextIndex.Modules.Knowledge.Projects;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using ContextIndex.Modules.Reports;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>A new API key.</summary>
/// <param name="Name">1-100 characters.</param>
/// <param name="ProjectIds">Limits the key to these projects (empty: the owner's projects).</param>
/// <param name="ExpiresInDays">1-3650 days; null: never expires.</param>
/// <param name="Scopes">read (always), write (the owner's non-administrative actions over the HTTP API), admin (administration; the owner must
/// be an administrator, no project list). Null or empty: read-only.</param>
/// <param name="OwnerUserId">Administrators: the user the key acts as (default: the caller).</param>
public sealed record CreateApiKeyRequest(string Name, string[]? ProjectIds, int? ExpiresInDays, string[]? Scopes = null, string? OwnerUserId = null);
public sealed record CreatedApiKeyResponse(Guid Id, string Name, string Prefix, string Secret, DateTimeOffset? ExpiresAt, IReadOnlyList<string> ProjectIds,
    IReadOnlyList<string> Scopes, string OwnerUserId);
public sealed record ApiKeyResponse(Guid Id, string Name, string Prefix, string OwnerUserId, IReadOnlyList<string> ProjectIds, DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt, IReadOnlyList<string> Scopes);
public sealed record IndexRequest(bool FullRebuild = false);

/// <summary>A new maximum file size (<c>PUT /api/v1/manage/projects/{id}/file-size-limit</c>): of a folder (id or name) or of the project.</summary>
/// <param name="MaxFileSizeKb">1 KB to 4 GB in KB; null: inherit (a folder the project's limit, the project the server default).</param>
public sealed record FileSizeLimitUpdate(Guid? FolderId, string? Folder, int? MaxFileSizeKb);
/// <summary>Answer of the liveness probe <c>GET /api/v1/health</c>.</summary>
/// <param name="Status">Always <c>ok</c> while the server answers.</param>
/// <param name="Product">Always <c>ContextIndex</c>.</param>
/// <param name="Version">The version of the running server.</param>
public sealed record HealthResponse(string Status, string Product, string Version)
{
    /// <summary>Distinct devices serving resident local embedding models. An empty list means no local model is loaded.</summary>
    public IReadOnlyList<string> EmbeddingDevices { get; init; } = [];
    /// <summary>Diagnostic from the last hardware probe. Checking liveness does not start a GPU probe.</summary>
    public string? NvidiaVulkanReason { get; init; }
}
public sealed record EntitySearchResponse(IReadOnlyList<EntitySummary> Items, bool HasMore);
public sealed record DiagnosticsResponse(int Total, IReadOnlyList<DiagnosticSummary> Items);
/// <summary>Result of checking a folder path (or remote URL) against the server's source policy.</summary>
public sealed record SourcePathCheckResponse(bool Accepted, SourcePathViolationReason? Reason, string? Message, string? SuggestedEntry,
    string? SuggestedEnvironmentVariable);

/// <summary>ContextIndex HTTP API v1. Retrieval endpoints accept cookies, API keys; management requires an interactive session.</summary>
public static class ApiEndpoints
{
    /// <summary>Rotating an API key: per owner, not per key id (ContextIndex.Web.Security.RateLimiting registers the limiter itself).</summary>
    public const string ApiKeyRotateRateLimitPolicy = "apikey-rotate";

    public static IEndpointRouteBuilder MapContextIndexApi(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/health", (EmbeddingService embeddings, [Microsoft.AspNetCore.Mvc.FromServices] IGpuProbe? hardware) =>
            Results.Ok(new HealthResponse("ok", "ContextIndex", ContextIndex.Core.Versioning.ProductInfo.Current.Version)
            {
                NvidiaVulkanReason = hardware?.Last?.NvidiaVulkanReason,
                EmbeddingDevices = embeddings.ResidentModels().Select(m => m.Model.Residency)
                    .Where(r => r.Loaded && r.Execution is { Loaded: true })
                    .SelectMany(r => r.Execution!.OnGpu
                        ? r.Execution.Replicas.Prepend(r.Execution.DeviceName ?? "GPU")
                        : ["CPU"])
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
            }))
            .AllowAnonymous().WithTags("System").WithSummary("Liveness probe.").Produces<HealthResponse>();

        var read = app.MapGroup("/api/v1").RequireAuthorization(Policies.KnowledgeRead)
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<QueryArrayLimitFilter>().RequireRateLimiting("api").WithTags("Knowledge").WithProblemResponses();
        MapKnowledge(read);
        AttachmentEndpoints.MapAttachments(read, app);
        app.MapGraphExplorerApi();

        var manage = app.MapGroup("/api/v1").RequireAuthorization(Policies.Write)
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api").WithProblemResponses();
        MapManagement(manage);
        app.MapPluginAdministration();
        app.MapStorageAdministration();
        app.MapUpdateAdministration();
        app.MapUsageStatisticsAdministration();
        app.MapMonitoringApi();
        app.MapChatApi();
        app.MapTokenAnalyticsApi();
        app.MapNotificationApi();
        app.MapIdentityAdministration();
        app.MapClientAgentApi();
        app.MapParityApi();
        app.MapDiagnosticsApi();
        app.MapTopBarIndicators();
        app.MapClientSyncApi();
        app.MapUiContributions();
        return app;
    }

    private static void MapKnowledge(RouteGroupBuilder api)
    {
        api.MapGet("/search", async (HttpContext http, SearchService search, [FromQuery] string q, [FromQuery] string? mode, [FromQuery] string[]? project,
                [FromQuery] string[]? kind, [FromQuery] string? branch, [FromQuery] string? pathPrefix, [FromQuery] bool? includeLinked,
                [FromQuery] bool? approvedOnly, [FromQuery] bool? committedOnly, [FromQuery] int? page, [FromQuery] int? pageSize, [FromQuery] bool? collapseDuplicates) =>
            Results.Ok(await search.SearchAsync(await http.GetAccessScopeAsync(), new SearchRequest
            {
                Query = q, Mode = mode ?? SearchModes.Hybrid, Projects = project, DocumentKinds = kind, Branch = branch, PathPrefix = pathPrefix,
                IncludeLinkedProjects = includeLinked ?? false, ApprovedOnly = approvedOnly ?? false, CommittedOnly = committedOnly ?? false,
                Page = page ?? 1, PageSize = pageSize, CollapseDuplicates = collapseDuplicates ?? false,
            }, http.RequestAborted)))
            .WithSummary("Hybrid, keyword or semantic search in one, several (project=a&project=b) or all accessible projects.")
            .WithDescription("Default mode hybrid, 10 results per page (max 50). Each project is authorized and searched in its own database (SQLite or " +
                             "PostgreSQL); rankings of different databases are merged without comparing incompatible scores. Results carry project, " +
                             "storage, citation, path, line range and a compact excerpt; fetch full text via /documents. failedProjects lists projects " +
                             "whose database could not be searched (partial result). collapseDuplicates=true merges identical passages of different projects.")
            .Produces<SearchResponse>();

        api.MapGet("/documents/{id:long}", async (HttpContext http, DocumentService documents, long id, int? startLine, int? endLine, int? maxLines, bool? outline) =>
                Results.Ok(await documents.GetAsync(await http.GetAccessScopeAsync(), id, null, null, startLine, endLine, maxLines, outline ?? false, http.RequestAborted)))
            .WithSummary("Read a document (line-range paging).").Produces<DocumentContent>();

        api.MapGet("/projects/{projectId}/document", async (HttpContext http, DocumentService documents, string projectId, [FromQuery] string path, int? startLine, int? endLine, int? maxLines, bool? outline) =>
                Results.Ok(await documents.GetAsync(await http.GetAccessScopeAsync(), null, projectId, path, startLine, endLine, maxLines, outline ?? false, http.RequestAborted)))
            .WithSummary("Read a document by project and path.").Produces<DocumentContent>();

        api.MapGet("/documents/{id:long}/json", async (HttpContext http, DocumentService documents, long id, string? pointer, int? maxCharacters, int? maxChildren) =>
                Results.Ok(await documents.GetJsonValueAsync(await http.GetAccessScopeAsync(), id, null, null, pointer, maxCharacters, maxChildren, http.RequestAborted)))
            .WithSummary("Read one value of an indexed JSON document by JSON Pointer (read-only).")
            .WithDescription("The value at the pointer (for example /cases/12/result; empty for the whole document) exactly as indexed, with its type, line range, " +
                             "size, value hash and the pointers of its first members or elements, read from the index as a stream: large JSON files are never " +
                             "loaded at once. Found is false with an error when the pointer does not exist.")
            .Produces<JsonValueResponse>();

        api.MapGet("/projects/{projectId}/document/json", async (HttpContext http, DocumentService documents, string projectId, [FromQuery] string path, string? pointer, int? maxCharacters, int? maxChildren) =>
                Results.Ok(await documents.GetJsonValueAsync(await http.GetAccessScopeAsync(), null, projectId, path, pointer, maxCharacters, maxChildren, http.RequestAborted)))
            .WithSummary("Read one value of an indexed JSON document by project, path and JSON Pointer (read-only).").Produces<JsonValueResponse>();

        api.MapGet("/projects/{projectId}/documents", async (HttpContext http, DocumentService documents, string projectId, Guid? sourceId, string? pathPrefix, string? kind, int? offset, int? limit) =>
                Results.Ok(await documents.ListAsync(await http.GetAccessScopeAsync(), projectId, sourceId, pathPrefix, kind, offset ?? 0, limit ?? 100, http.RequestAborted)))
            .WithSummary("List indexed documents of a project.").Produces<IReadOnlyList<DocumentSummary>>();

        api.MapGet("/projects/{projectId}/hierarchy", async (HttpContext http, HierarchyService hierarchy, string projectId, long? documentId, string? numberingPrefix, bool? includeUnnumbered, int? maxDepth, int? maxNodes) =>
                Results.Ok(await hierarchy.GetAsync(await http.GetAccessScopeAsync(), new HierarchyRequest
                {
                    ProjectId = projectId, DocumentId = documentId, NumberingPrefix = numberingPrefix, IncludeUnnumbered = includeUnnumbered ?? false,
                    MaxDepth = maxDepth ?? 6, MaxNodes = maxNodes ?? 500,
                }, http.RequestAborted)))
            .WithSummary("Documentation hierarchy with missing/ambiguous parent detection.").Produces<HierarchyResponse>();

        api.MapGet("/entities", async (HttpContext http, GraphService graph, string? name, [FromQuery] string[]? kind, [FromQuery] string[]? project, bool? exact, int? page, int? pageSize,
                string? branch, bool? approvedOnly, bool? committedOnly) =>
            {
                var (items, hasMore) = await graph.FindEntitiesAsync(await http.GetAccessScopeAsync(), new EntitySearchRequest
                {
                    Name = name, Kinds = kind, Projects = project, Exact = exact ?? false, Page = page ?? 1, PageSize = pageSize ?? 25,
                    Branch = branch, ApprovedOnly = approvedOnly ?? false, CommittedOnly = committedOnly ?? false,
                }, http.RequestAborted);
                return Results.Ok(new EntitySearchResponse(items, hasMore));
            })
            .WithSummary("Find entities by name and kind.")
            .WithDescription("branch, approvedOnly and committedOnly keep only entities with at least one definition from a matching document (Git branch, approved source folder, committed content). Locations carry scope, branch, commit and uncommitted.")
            .Produces<EntitySearchResponse>();

        api.MapGet("/entities/details", async (HttpContext http, GraphService graph, [FromQuery] string key, [FromQuery] string[]? project, bool? includeInferred, int? limit,
                string? branch, bool? approvedOnly, bool? committedOnly, string? minimumCertainty) =>
                Results.Ok(await graph.GetEntityAsync(await http.GetAccessScopeAsync(), key, project,
                    Filter(branch, approvedOnly, committedOnly, minimumCertainty, includeInferred), limit ?? 50, http.RequestAborted)))
            .WithSummary("Entity definitions and direct relationships.").WithDescription(GraphFilterDescription).Produces<EntityDetails>();

        api.MapGet("/tables/{name}", async (HttpContext http, TableDetailsService tables, string name, [FromQuery] string[]? project, bool? includeInferred,
                string? branch, bool? approvedOnly, bool? committedOnly, string? minimumCertainty) =>
                Results.Ok(await tables.GetAsync(await http.GetAccessScopeAsync(), name, project,
                    Filter(branch, approvedOnly, committedOnly, minimumCertainty, includeInferred), http.RequestAborted)))
            .WithSummary("Consolidated table/view details.").WithDescription(GraphFilterDescription).Produces<TableDetails>();

        api.MapGet("/graph/trace", async (HttpContext http, GraphService graph, [FromQuery] string key, string? direction, int? depth, [FromQuery] string[]? relationKind,
                bool? includeInferred, bool? includeUnresolved, int? maxNodes, [FromQuery] string[]? project, string? branch, bool? approvedOnly, bool? committedOnly,
                string? minimumCertainty) =>
                Results.Ok(await graph.TraceAsync(await http.GetAccessScopeAsync(), new TraceRequest
                {
                    Key = key, Direction = ParseDirection(direction, TraversalDirection.Downstream), Depth = depth, RelationKinds = relationKind,
                    IncludeInferred = includeInferred ?? false, IncludeUnresolved = includeUnresolved ?? false, MaxNodes = maxNodes, Projects = project,
                    Branch = branch, ApprovedOnly = approvedOnly ?? false, CommittedOnly = committedOnly ?? false, MinimumCertainty = minimumCertainty,
                }, http.RequestAborted)))
            .WithSummary("Multi-level dependency traversal.").WithDescription(GraphFilterDescription).Produces<GraphResult>();

        api.MapGet("/graph/impact", async (HttpContext http, GraphService graph, [FromQuery] string key, int? depth, bool? includeInferred, int? maxNodes, bool? diagram, [FromQuery] string[]? project,
                string? branch, bool? approvedOnly, bool? committedOnly, string? minimumCertainty) =>
                Results.Ok(await graph.AnalyzeImpactAsync(await http.GetAccessScopeAsync(), new ImpactRequest
                {
                    Key = key, Depth = depth, IncludeInferred = includeInferred ?? false, MaxNodes = maxNodes, IncludeDiagram = diagram ?? false, Projects = project,
                    Branch = branch, ApprovedOnly = approvedOnly ?? false, CommittedOnly = committedOnly ?? false, MinimumCertainty = minimumCertainty,
                }, http.RequestAborted)))
            .WithSummary("Impact analysis (upstream dependents with paths, certainty and completeness).").WithDescription(GraphFilterDescription).Produces<ImpactReport>();

        api.MapGet("/graph/mermaid", async (HttpContext http, GraphService graph, [FromQuery] string key, string? direction, int? depth, bool? includeInferred, [FromQuery] string[]? project,
                string? branch, bool? approvedOnly, bool? committedOnly, string? minimumCertainty) =>
                Results.Text(await graph.RenderMermaidAsync(await http.GetAccessScopeAsync(), new TraceRequest
                {
                    Key = key, Direction = ParseDirection(direction, TraversalDirection.Upstream), Depth = depth, IncludeInferred = includeInferred ?? false, Projects = project,
                    Branch = branch, ApprovedOnly = approvedOnly ?? false, CommittedOnly = committedOnly ?? false, MinimumCertainty = minimumCertainty,
                }, http.RequestAborted), "text/plain; charset=utf-8"))
            .WithSummary("Mermaid relationship diagram.").WithDescription(GraphFilterDescription).Produces<string>(StatusCodes.Status200OK, "text/plain");

        api.MapGet("/projects", async (HttpContext http, ProjectInfoService info) => Results.Ok(await info.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Accessible projects with statistics.").Produces<IReadOnlyList<ProjectInformation>>();
        api.MapGet("/projects/{projectId}", async (HttpContext http, ProjectInfoService info, string projectId) =>
                Results.Ok(await info.GetAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .WithSummary("Project details.").Produces<ProjectInformation>();
        api.MapGet("/indexing/status", async (HttpContext http, IndexStatusService status, string? projectId) =>
                Results.Ok(await status.GetAsync(await http.GetAccessScopeAsync(), projectId, 20, http.RequestAborted)))
            .WithSummary("Indexing status and recent runs.").Produces<IndexingStatus>();
    }

    private static void MapManagement(RouteGroupBuilder api)
    {
        ProjectBundleEndpoints.Map(api);
        var projects = api.MapGroup("/manage/projects").WithTags("Project management");
        projects.MapGet("", async (HttpContext http, ProjectService service) =>
            {
                var scope = await http.GetAccessScopeAsync();
                // Folder paths, remote URLs and file filters are only included for projects the caller can manage.
                return Results.Ok((await service.ListAsync(scope, http.RequestAborted)).Select(p => ProjectService.ForCaller(scope, p)).ToList());
            })
            .WithSummary("Project configurations visible to the caller (folder paths only for projects the caller can manage).").Produces<IReadOnlyList<Project>>();
        projects.MapGet("/{id}", async (HttpContext http, ProjectService service, string id) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var project = await service.GetAsync(scope, id.Trim().ToLowerInvariant(), http.RequestAborted) ?? throw new NotFoundException("Project not found.");
                return Results.Ok(ProjectService.ForCaller(scope, project));
            })
            .WithSummary("One project configuration (folder paths only when the caller can manage the project); the Location of a created project.")
            .Produces<Project>();
        projects.MapPost("", async (HttpContext http, ProjectService service, ProjectEmbeddingService embeddingModels, Project project, [FromQuery] string? storage,
                [FromQuery] bool? fallbackConfirmed, [FromQuery] string? fallbackReason, [FromQuery] string? embeddingModel) =>
            {
                var request = storage is null && fallbackConfirmed is null ? null
                    : new Core.Storage.ProjectStorageRequest { Provider = storage, FallbackConfirmed = fallbackConfirmed ?? false, FallbackReason = fallbackReason };
                var scope = await http.GetAccessScopeAsync();
                if (!scope.IsAdministrator) throw new AccessDeniedException(Core.Text.ServiceMessages.ProjectCreateAdminOnly);
                project.EmbeddingProfileId = await embeddingModels.ResolveSelectionAsync(scope, project.EmbeddingProfileId, embeddingModel, http.RequestAborted);
                var created = await service.CreateAsync(scope, project, request, http.RequestAborted);
                return Results.Created($"/api/v1/manage/projects/{created.Id}", created);
            }).Audited("project.created").RequireAuthorization(Policies.Administrator).WithSummary("Create a project and its knowledge database.")
            .WithDescription("storage=sqlite|postgresql|shared selects the database (default: the installation default). When PostgreSQL cannot provision " +
                             "the database, nothing is created and 409 storage-unavailable lists the reasons; repeat with storage=sqlite&fallbackConfirmed=true " +
                             "(and fallbackReason) to use SQLite instead. The fallback is audited and recorded on the project. Embedding model: embeddingProfileId " +
                             "in the body selects a profile (null: the system default); embeddingModel=<catalog model id> selects an installed catalog model " +
                             "instead (its preset profile is created when no profile uses the model yet).")
            .Produces<Project>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status409Conflict);
        projects.MapPut("/{id}", async (HttpContext http, ProjectService service, ProjectEmbeddingService embeddingModels, string id, Project project,
                [FromQuery] string? embeddingModel) =>
            {
                if (!string.Equals(id, project.Id, StringComparison.OrdinalIgnoreCase)) return Results.Problem("The project id cannot change.", statusCode: 400);
                var scope = await http.GetAccessScopeAsync();
                if (!string.IsNullOrWhiteSpace(embeddingModel))
                {
                    if (!scope.CanManage(id.Trim().ToLowerInvariant()))
                        throw new AccessDeniedException(Core.Text.ServiceMessages.Format(Core.Text.ServiceMessages.ProjectCannotManage, id));
                    project.EmbeddingProfileId = await embeddingModels.ResolveSelectionAsync(scope, null, embeddingModel, http.RequestAborted);
                }
                return Results.Ok(await service.UpdateAsync(scope, project, http.RequestAborted));
            }).Audited("project.updated").WithSummary("Update a project (settings, folders, links).")
            .WithDescription("embeddingProfileId selects the project's embedding profile (null: the system default). embeddingModel=<catalog model id> " +
                             "assigns an installed catalog model instead; creating its preset profile (when no profile uses the model) needs an administrator.")
            .Produces<Project>();
        projects.MapDelete("/{id}", async (HttpContext http, ProjectService service, string id, [FromQuery] int? wait) =>
            {
                var requested = await service.RequestDeletionAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                ProjectDeletionStatus status;
                try
                {
                    // The deletion runs in the background; the request only waits for it (a client that disconnects or times out stops
                    // waiting, never the deletion).
                    status = await service.WaitForDeletionAsync(requested.ProjectId, TimeSpan.FromSeconds(Math.Clamp(wait ?? 10, 0, 60)), http.RequestAborted);
                }
                catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
                {
                    return Results.Empty;
                }
                return status.State switch
                {
                    ProjectDeletionStates.Completed => Results.NoContent(),
                    ProjectDeletionStates.Failed => Results.Problem(
                        Core.Text.ServiceMessages.Format(Core.Text.ServiceMessages.ProjectDeletionFailed, status.ProjectId, status.Error ?? ""),
                        statusCode: StatusCodes.Status409Conflict, title: "Project deletion failed",
                        extensions: new Dictionary<string, object?> { ["code"] = "project-deletion-failed", ["deletion"] = status }),
                    _ => Results.Accepted(DeletionLocation(status.ProjectId), status),
                };
            }).Audited("project.deleted").RequireAuthorization(Policies.Administrator)
            .WithSummary("Delete a project, its databases and its index data (source files are never touched).")
            .WithDescription("The deletion runs in the background and is never stopped by the request: it cancels the project's indexing runs, " +
                             "removes its databases (SQLite files, PostgreSQL databases), then the project. The request waits up to wait seconds " +
                             "(default 10, 0-60): 204 when the project is gone, 202 with the deletion status (Location: GET .../deletion) while it " +
                             "runs, 409 with code project-deletion-failed when it failed (repeat the DELETE to retry). Repeating the request while the " +
                             "deletion runs joins it; nothing is done twice. Audited as project.deletion-requested and, when it ends, project.deleted.")
            .Produces(StatusCodes.Status204NoContent).Produces<ProjectDeletionStatus>(StatusCodes.Status202Accepted).ProducesProblem(StatusCodes.Status409Conflict);
        projects.MapPut("/{id}/file-size-limit", async (HttpContext http, ProjectService service, string id, FileSizeLimitUpdate update) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var folderId = update.FolderId;
                if (folderId is null && !string.IsNullOrWhiteSpace(update.Folder))
                {
                    var project = await service.GetAsync(scope, id, http.RequestAborted) ?? throw new NotFoundException("Project not found.");
                    folderId = project.Folders.FirstOrDefault(f => string.Equals(f.Name, update.Folder.Trim(), StringComparison.OrdinalIgnoreCase))?.Id
                        ?? throw new NotFoundException(Core.Text.ServiceMessages.Format(Core.Text.ServiceMessages.FolderNotFound, update.Folder));
                }
                return Results.Ok(await service.SetFileSizeLimitAsync(scope, id, folderId, update.MaxFileSizeKb, http.RequestAborted));
            }).Audited("project.file-size-limit-changed")
            .WithSummary("Set the maximum file size of a source folder (folderId or folder name) or of the project (neither), in KB; null inherits.")
            .WithDescription("1 KB to 4 GB (4194304 KB). A folder without its own limit uses the project's, a project without one the server default " +
                             "(Administration > Settings, 256 MB unless changed). Larger files are skipped and reported in the run's diagnostics; the change queues " +
                             "a run that indexes the files the old limit skipped. Limits above 50 MB are allowed: indexing time, disk space and embedding cost grow " +
                             "with the size.")
            .Produces<Project>();
        projects.MapGet("/{id}/deletion", async (HttpContext http, ProjectService service, string id) =>
                await service.GetDeletionAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted) is { } status
                    ? Results.Ok(status) : throw new NotFoundException("This project was never deleted."))
            .RequireAuthorization(Policies.Administrator)
            .WithSummary("The state of a project deletion: pending, running, failed (with the reason) or completed.").Produces<ProjectDeletionStatus>();
        projects.MapPost("/{id}/index", async (HttpContext http, IIndexingCoordinator coordinator, string id, IndexRequest? request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                if (!scope.CanManage(id)) return Results.Problem("You cannot manage this project.", statusCode: 403);
                var run = await coordinator.EnqueueAsync(id, IndexTrigger.Api, request?.FullRebuild ?? false, scope.DisplayName, http.RequestAborted);
                // The run's status and live progress: the indexing run endpoint of the monitoring API (like retry-failed).
                return Results.Accepted(IndexRunLocation(run.Id), IndexRunSummary.From(run));
            }).Audited("indexing.run-queued").WithSummary("Queue an indexing run.")
            .WithDescription("The Location header points to GET /api/v1/monitoring/indexing/runs/{runId}: the run's status, timings and live progress.")
            .Produces<IndexRunSummary>(StatusCodes.Status202Accepted);
        projects.MapGet("/{id}/git", async (HttpContext http, ProjectService service, IGitInspector git, string id) =>
            {
                var scope = await http.GetAccessScopeAsync();
                if (!scope.CanManage(id)) return Results.Problem("You cannot manage this project.", statusCode: 403);
                var project = await service.GetAsync(scope, id, http.RequestAborted) ?? throw new NotFoundException("Project not found.");
                var infos = new List<GitFolderInfo>();
                foreach (var folder in project.Folders.Where(f => f.GitMode != GitMode.RemoteMirror)) infos.Add(await git.InspectAsync(folder.Path, http.RequestAborted));
                return Results.Ok(infos);
            }).WithSummary("Git branch, commit, worktrees and uncommitted changes of the project's folders.").Produces<IReadOnlyList<GitFolderInfo>>();

        var runs = api.MapGroup("/manage/runs").WithTags("Indexing");
        runs.MapGet("", async (HttpContext http, IndexStatusService status, string? projectId, int? limit) =>
            Results.Ok(await status.GetRunsAsync(await http.GetAccessScopeAsync(), projectId, limit ?? 50, http.RequestAborted, manageableOnly: true)))
            .WithSummary("Recent indexing runs of the projects the caller can manage.").Produces<IReadOnlyList<IndexRunSummary>>();
        runs.MapPost("/{runId:guid}/cancel", async (HttpContext http, IIndexingCoordinator coordinator, ContextIndex.Modules.Indexing.IIndexingDb runsDb, Guid runId) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var projectId = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(runsDb.IndexRuns.Where(r => r.Id == runId).Select(r => r.ProjectId), http.RequestAborted) ?? throw new NotFoundException("Run not found.");
                if (!scope.CanManage(projectId)) return Results.Problem("You cannot manage this project.", statusCode: 403);
                return await coordinator.CancelAsync(runId, http.RequestAborted) ? Results.Accepted() : Results.Problem("The run is not running or queued.", statusCode: 409);
            }).Audited("indexing.run-cancelled").WithSummary("Cancel a queued or running indexing run.").Produces(StatusCodes.Status202Accepted).ProducesProblem(StatusCodes.Status409Conflict);
        runs.MapPost("/{runId:guid}/pause", async (HttpContext http, IIndexingCoordinator coordinator, ContextIndex.Modules.Indexing.IIndexingDb runsDb, Guid runId) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var projectId = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(runsDb.IndexRuns.Where(r => r.Id == runId).Select(r => r.ProjectId), http.RequestAborted) ?? throw new NotFoundException("Run not found.");
                if (!scope.CanManage(projectId)) return Results.Problem("You cannot manage this project.", statusCode: 403);
                return await coordinator.PauseAsync(runId, http.RequestAborted)
                    ? Results.Accepted(IndexRunLocation(runId))
                    : Results.Problem("The run is not running or queued.", statusCode: 409);
            }).Audited("indexing.run-paused").WithSummary("Pause a running or queued indexing run.")
            .WithDescription("The run stops handing out work, writes what is in flight (documents, vectors) and keeps its checkpoints; its status becomes Paused. " +
                             "Resume continues the same run without redoing finished work. A new indexing request for the project (UI, API, CLI) resumes it as well; " +
                             "the scheduler, watcher and startup leave it paused.")
            .Produces(StatusCodes.Status202Accepted).ProducesProblem(StatusCodes.Status409Conflict);
        runs.MapPost("/{runId:guid}/resume", async (HttpContext http, IIndexingCoordinator coordinator, ContextIndex.Modules.Indexing.IIndexingDb runsDb, Guid runId) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var projectId = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(runsDb.IndexRuns.Where(r => r.Id == runId).Select(r => r.ProjectId), http.RequestAborted) ?? throw new NotFoundException("Run not found.");
                if (!scope.CanManage(projectId)) return Results.Problem("You cannot manage this project.", statusCode: 403);
                return await coordinator.ResumeAsync(runId, http.RequestAborted) is { } run
                    ? Results.Accepted(IndexRunLocation(run.Id), IndexRunSummary.From(run))
                    : Results.Problem("The run is not paused.", statusCode: 409);
            }).Audited("indexing.run-resumed").WithSummary("Resume a paused indexing run (it continues where it stopped).")
            .Produces<IndexRunSummary>(StatusCodes.Status202Accepted).ProducesProblem(StatusCodes.Status409Conflict);
        runs.MapGet("/diagnostics", async (HttpContext http, IndexStatusService status, string? projectId, Guid? runId, string? severity, int? offset, int? limit) =>
            {
                var (items, total) = await status.GetDiagnosticsAsync(await http.GetAccessScopeAsync(), projectId, runId, severity, offset ?? 0, limit ?? 100,
                    http.RequestAborted, manageableOnly: true);
                return Results.Ok(new DiagnosticsResponse(total, items));
            }).WithSummary("Indexing diagnostics (per file and stage) of the projects the caller can manage, filterable by project, run and severity.").Produces<DiagnosticsResponse>();

        var keys = api.MapGroup("/account/api-keys").WithTags("API keys");
        keys.MapGet("", async (HttpContext http, ApiKeyService service, bool? all) =>
            Results.Ok((await service.ListAsync(await http.GetAccessScopeAsync(), all ?? false, http.RequestAborted)).Select(ToResponse)))
            .WithSummary("List the caller's API keys (administrators: all keys with all=true).").Produces<IEnumerable<ApiKeyResponse>>();
        keys.MapPost("", async (HttpContext http, ApiKeyService service, CreateApiKeyRequest request) =>
            {
                var created = await service.CreateAsync(await http.GetAccessScopeAsync(), request.Name, request.ProjectIds, request.ExpiresInDays,
                    string.IsNullOrWhiteSpace(request.OwnerUserId) ? null : request.OwnerUserId, request.Scopes, http.RequestAborted);
                return Results.Ok(new CreatedApiKeyResponse(created.Key.Id, created.Key.Name, created.Key.Prefix, created.Secret, created.Key.ExpiresAt,
                    created.Key.ProjectIds, ApiKeyScopes.Normalize(created.Key.Scopes), created.Key.OwnerUserId));
            }).Audited("apikey.created").WithSummary("Create an API key (read-only by default; scopes write and admin). The secret is returned once.")
            .WithDescription("scopes: read is always included; write lets the key do the owner's non-administrative actions over the HTTP API " +
                             "(project management, indexing, chat, own notifications), admin also administration (owner must be an administrator; no " +
                             "projectIds). Elevated scopes never apply on MCP. ownerUserId (administrators) issues the key for another user. A request " +
                             "with an API key may create keys only when the key has the admin scope, and never with more scopes than it has.")
            .Produces<CreatedApiKeyResponse>();
        keys.MapDelete("/{id:guid}", async (HttpContext http, ApiKeyService service, Guid id) =>
            {
                await service.RevokeAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            }).Audited("apikey.revoked").WithSummary("Revoke an API key immediately.").Produces(StatusCodes.Status204NoContent);
        keys.MapPost("/{id:guid}/rotate", async (HttpContext http, ApiKeyService service, Guid id) =>
            {
                var rotated = await service.RotateAsync(await http.GetAccessScopeAsync(), id, allowOtherOwner: false, http.RequestAborted);
                return Results.Ok(new CreatedApiKeyResponse(rotated.Key.Id, rotated.Key.Name, rotated.Key.Prefix, rotated.Secret, rotated.Key.ExpiresAt,
                    rotated.Key.ProjectIds, ApiKeyScopes.Normalize(rotated.Key.Scopes), rotated.Key.OwnerUserId));
            }).Audited("apikey.rotated").RequireRateLimiting(ApiKeyRotateRateLimitPolicy)
            .WithSummary("Revoke an API key and issue its replacement in one step (same name, projects, scopes and expiry). The new secret is returned once.")
            .WithDescription("Rotating is revoke+create in one atomic step: the old key stops working immediately and a new key with the same name, " +
                             "project restriction, scopes and expiry (the old key's exact expiry, never extended or reset) takes its place. Owner only " +
                             "(never an administrator rotating another user's key over the HTTP API: unlike Revoke, Rotate hands the caller a live " +
                             "secret; administrators keep using Revoke on other users' keys). An API key may rotate only the exact key that " +
                             "authenticated it.")
            .Produces<CreatedApiKeyResponse>();

        var admin = api.MapGroup("/admin").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>().WithTags("Administration");
        admin.MapGet("/settings", async (ISettingsStore settings) => Results.Ok(await settings.GetAsync()))
            .WithSummary("System settings.").Produces<SystemSettings>();
        admin.MapPut("/settings", async (HttpContext http, ISettingsStore settings, SystemSettings value, [FromQuery] bool? confirmAuditCleanup) =>
            {
                await settings.SaveAsync(value, (await http.GetAccessScopeAsync()).DisplayName, confirmAuditCleanup ?? false, http.RequestAborted);
                return Results.Ok(value);
            }).Audited("settings.updated", "system").WithSummary("Replace the system settings (validated, audited).")
            .WithDescription("AuditRetentionDays: 0 (the default) keeps audit entries forever. Turning their automatic deletion on, or shortening it, needs " +
                             "the second confirmation confirmAuditCleanup=true (without it: 400 on AuditRetentionDays); the change and every cleanup are audited.").Produces<SystemSettings>();
        admin.MapGet("/embedding-profiles", async (IEmbeddingProfileStore profiles) => Results.Ok(await profiles.ListAsync()))
            .WithSummary("Embedding model profiles.").Produces<IReadOnlyList<EmbeddingProfile>>();
        admin.MapPut("/embedding-profiles/{id}", async (HttpContext http, IEmbeddingProfileStore profiles, IEmbeddingService embeddings, IAuditLog audit, string id, EmbeddingProfile profile) =>
            {
                profile.Id = id;
                var previous = await profiles.GetAsync(id, http.RequestAborted);
                await profiles.SaveAsync(profile, http.RequestAborted);
                embeddings.Invalidate();
                var scope = await http.GetAccessScopeAsync();
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = scope.DisplayName, ActorId = scope.UserId, Action = previous is null ? "embedding-profile.created" : "embedding-profile.updated",
                    Target = id, Details = ConfigurationAudit.DescribeChanges(previous, profile) ?? "no changes",
                }, http.RequestAborted);
                return Results.Ok(profile);
            }).Audited("embedding-profile.updated").WithSummary("Create or update an embedding profile (audited).").Produces<EmbeddingProfile>();
        admin.MapGet("/embedding-hardware", async (HttpContext http, IEmbeddingHardwareService service, bool? refresh) =>
                Results.Ok(await service.GetOverviewAsync(await http.GetAccessScopeAsync(), refresh ?? false, http.RequestAborted)))
            .WithSummary("Where the local embedding models run: GPU support of this build, the detected GPUs, the default, each profile's choice, plan and current device, and where every catalog model could run.")
            .WithDescription("refresh=true detects the GPUs again. Every option lists whether it can work here (enabled), else the reason (unsupported-os, no-directml, " +
                             "directml-outdated, no-coreml, configuration-cpu, gpu-memory, integrated-fp16), a warning where it works but is usually slower or not " +
                             "verified (integrated-gpu, cpu-model, untested-model, coreml-unverified) and the placement it gives the model. GPU ids are stable ids " +
                             "(gpu:<id>), the same as for chat models; adapterIndex is DirectML's device id; backend is DirectML (Windows) or CoreML (macOS on Apple " +
                             "Silicon, a single device gpu:coreml). directMl tells which DirectML library is used and whether the redistributable is needed (Windows 10). " +
                             "Automatic placement reports the calibration state and the measured GPU speedup.")
            .Produces<EmbeddingHardwareOverview>();
        admin.MapPut("/embedding-hardware/default", async (HttpContext http, EmbeddingHardwareService service, SetEmbeddingDeviceRequest request) =>
                Results.Ok(await service.SetDefaultAsync(await http.GetAccessScopeAsync(), request.Device, http.RequestAborted)))
            .Audited("embedding-hardware.default-changed")
            .WithSummary("Set the default hardware of all local embedding models: \"auto\", \"cpu\" or \"gpu:<stable id>\" of a detected GPU (validated and audited).")
            .WithDescription("Automatic uses the best device: a discrete GPU for every model that runs well there (fp32, fp16 and 4-bit models) and the CPU for int8 " +
                             "models and when no GPU is usable; a vector space whose vectors were made on another device keeps that device (reason vector-space). With " +
                             "a GPU as default, models that cannot use it run on the CPU. A loaded model moves at its next embedding call without a restart; applies " +
                             "says when the change takes effect.")
            .Produces<EmbeddingHardwareChangeResult>();
        admin.MapPut("/embedding-hardware/profiles/{id}", async (HttpContext http, EmbeddingHardwareService service, string id, SetEmbeddingDeviceRequest request) =>
                Results.Ok(await service.SetProfileAsync(await http.GetAccessScopeAsync(), id, request.Device, http.RequestAborted)))
            .Audited("embedding-hardware.profile-changed")
            .WithSummary("Set the hardware of one local embedding profile: null (follow the default), \"auto\", \"cpu\" or \"gpu:<stable id>\" (validated and audited).")
            .WithDescription("Only options that can work for the profile's model on this machine are accepted (400 with the reason otherwise); profiles of embedding " +
                             "servers (Ollama, OpenAI-compatible) are refused, their hardware is chosen on the server.")
            .Produces<EmbeddingHardwareChangeResult>();
        admin.MapPut("/embedding-hardware/idle-unload", async (HttpContext http, EmbeddingHardwareService service, SetEmbeddingIdleUnloadRequest request) =>
                Results.Ok(await service.SetIdleUnloadAsync(await http.GetAccessScopeAsync(), request.Minutes, http.RequestAborted)))
            .Audited("embedding-hardware.idle-unload-changed")
            .WithSummary("Set the idle time of the local embedding models: minutes without use after which a loaded model is unloaded (0: never), or null for the configured default (audited).")
            .WithDescription("At most 10080 minutes (a week). null uses ContextIndex:Embeddings:IdleUnloadMinutes (default 15). Applies within a minute, without a restart; " +
                             "a model a call runs on is never unloaded, and the next use loads it again.")
            .Produces<EmbeddingIdleUnloadResult>();
        admin.MapPut("/embedding-hardware/consistency", async (HttpContext http, EmbeddingHardwareService service, SetEmbeddingConsistencyRequest request) =>
                Results.Ok(await service.SetConsistencyAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("embedding-hardware.consistency-changed")
            .WithSummary("Set what happens when a local model must embed on a device whose vectors differ from its vector space's (fallback policy), and the threshold (audited).")
            .WithDescription("fallbackPolicy: \"pause\" (default: passages wait until the device that made the vectors is back, administrators are notified, embedding " +
                             "resumes by itself), \"continue-mark\" (embed on the device at hand and embed those vectors again on the original device when it is back) or " +
                             "\"switch-space\" (the profile moves to a vector space of the device at hand and every chunk is embedded again); null: pause. threshold: the " +
                             "minimum cosine of the probe texts at which two devices count as producing the same vectors, 0.9-0.999999 (null: 0.999). Devices that " +
                             "produce the same vectors (fp32 and fp16 models) always continue seamlessly. Applies when a model loads next.")
            .Produces<EmbeddingSettingResult>();
        admin.MapPut("/embedding-hardware/sessions", async (HttpContext http, EmbeddingHardwareService service, SetEmbeddingSessionsRequest request) =>
                Results.Ok(await service.SetSessionsAsync(await http.GetAccessScopeAsync(), request.SessionsPerGpu, http.RequestAborted)))
            .Audited("embedding-hardware.sessions-changed")
            .WithSummary("Set the ONNX Runtime sessions per GPU of the local embedding models: 1-4, or null for automatic (audited).")
            .WithDescription("Automatic: 1 on integrated GPUs; on discrete GPUs 4 for models up to 512 MB when four copies fit into a quarter of the GPU's memory " +
                             "and twice that into a quarter of the system memory, else 2 (measured: larger models saturate the GPU with 2). Each session holds its own copy of the weights. A loaded model is loaded " +
                             "again at its next call; the chat models keep priority on a shared GPU.")
            .Produces<EmbeddingSettingResult>();
        admin.MapPut("/embedding-hardware/profiles/{id}/placement", async (HttpContext http, EmbeddingHardwareService service, string id, SetEmbeddingPlacementRequest request) =>
                Results.Ok(await service.SetPlacementAsync(await http.GetAccessScopeAsync(), id, request, http.RequestAborted)))
            .Audited("embedding-hardware.placement-strategy-changed")
            .WithSummary("Set a local profile's embedding placement strategy: null or \"core.automatic\" (built in) or the id of an active embedding-placement plugin's strategy, with its settings (audited).")
            .WithDescription("The settings are validated against the strategy's schema (overview: placementStrategies). A plugin strategy that is missing, unlicensed, " +
                             "slow or returns an invalid plan falls back to the built-in placement (audited as embedding-hardware.placement-fell-back).")
            .Produces<EmbeddingSettingResult>();
        admin.MapPost("/embedding-hardware/profiles/{id}/vector-space", async (HttpContext http, EmbeddingHardwareService service, string id, SwitchEmbeddingVectorSpaceRequest request) =>
                Results.Ok(await service.SwitchVectorSpaceAsync(await http.GetAccessScopeAsync(), id, request.Device, http.RequestAborted)))
            .Audited("embedding-profile.vector-space-switched")
            .WithSummary("Switch a local profile's vector space to a device (\"cpu\" or \"gpu:<stable id>\"): its model key changes and every project of the profile is embedded again there (audited).")
            .WithDescription("For models whose devices produce different vectors (4-bit, int8): move them to another device without mixing vectors. An earlier " +
                             "space of that device is reused; the previous one is kept for 30 days. Indexing runs are queued for the profile's projects.")
            .Produces<EmbeddingVectorSpaceSwitchResult>();
        admin.MapPut("/embedding-hardware/vector-checks", async (HttpContext http, EmbeddingHardwareService service, SetEmbeddingVectorChecksRequest request) =>
                Results.Ok(await service.SetVectorChecksAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("embedding-hardware.vector-checks-changed")
            .WithSummary("Set the checks of the vector spaces: hours between spot checks of a loaded local model and days a missing device may be gone before a decision is asked (audited).")
            .WithDescription("spotCheckHours: 0 (off) to 8760, null: 168 (weekly); a spot check embeds the 16 probe texts again on the device the model runs on and " +
                             "compares them with the vectors its space holds (below the threshold the fallback policy applies and administrators are notified). " +
                             "A new GPU driver, ONNX Runtime, operating system or machine always measures the probes again. deviceGoneDays: 1-365, null: 7; on " +
                             "another machine the decision is asked at once.")
            .Produces<EmbeddingSettingResult>();
        admin.MapPost("/embedding-hardware/profiles/{id}/vector-space/decision", async (HttpContext http, EmbeddingHardwareService service, string id, DecideEmbeddingVectorSpaceRequest request) =>
                Results.Ok(await service.DecideVectorSpaceAsync(await http.GetAccessScopeAsync(), id, request.Decision, http.RequestAborted)))
            .Audited("embedding-profile.vector-space-decided")
            .WithSummary("Answer a local profile's vector-space decision after the device that made its vectors went missing or the machine changed (audited).")
            .WithDescription("decision: \"re-embed-here\" (switch the space to the device the model is planned on now; every chunk is embedded again, the old " +
                             "vectors are kept for 30 days), \"continue-mark\" (the space gets the policy continue-mark: embed on the device at hand and embed " +
                             "those vectors again if the original device returns) or \"keep-waiting\" (asked again after deviceGoneDays). The overview shows a " +
                             "pending decision per profile (vectorSpace.decision).")
            .Produces<EmbeddingVectorSpaceDecisionResult>();
        admin.MapPost("/embedding-hardware/profiles/{id}/vector-space/check", async (HttpContext http, EmbeddingHardwareService service, string id) =>
                Results.Ok(await service.CheckVectorSpaceAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("embedding-hardware.spot-checked")
            .WithSummary("Spot-check a local profile's vector space now: the loaded model embeds the probe texts again and they are compared with the space's vectors (audited).")
            .WithDescription("Below the consistency threshold the fallback policy applies and administrators are notified. A model that is not loaded is " +
                             "checked when it loads next (checked: false).")
            .Produces<EmbeddingVectorSpaceCheckResult>();
        admin.MapPost("/embedding-hardware/profiles/{id}/unload", async (HttpContext http, EmbeddingHardwareService service, string id) =>
                Results.Ok(await service.UnloadAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("embedding-profile.model-unloaded")
            .WithSummary("Unload the model of one local embedding profile and free its memory (audited); it is loaded again at its next use.")
            .WithDescription("Calls that run now finish first; their ONNX Runtime sessions are disposed after them. unloaded is false when the model was not loaded. " +
                             "Profiles of embedding servers (Ollama, OpenAI-compatible) are refused.")
            .Produces<EmbeddingUnloadResult>();
        admin.MapPost("/embedding-hardware/profiles/{id}/cancel-load", async (HttpContext http, EmbeddingHardwareService service, string id) =>
                Results.Ok(await service.CancelLoadAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("embedding-profile.model-load-cancelled")
            .WithSummary("Cancel the load of one local embedding profile's model (audited): the calls waiting for it stop at once and the model stays not loaded.")
            .WithDescription("ONNX Runtime cannot interrupt the creation of a session: the load is abandoned, and the sessions it created are disposed as soon as " +
                             "the running creation returns (released and releaseMilliseconds when that happened within a second). cancelled is false when the " +
                             "model was not loading. The next use loads it again. Profiles of embedding servers (Ollama, OpenAI-compatible) are refused.")
            .Produces<EmbeddingCancelLoadResult>();
        admin.MapPost("/embedding-hardware/directml/download", async (HttpContext http, DirectMlRedistributableService service) =>
                Results.Ok(await service.DownloadAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("embedding-hardware.directml-downloaded")
            .WithSummary("Download the DirectML redistributable (Microsoft.AI.DirectML) where Windows' own DirectML is too old for GPU embeddings (Windows 10); returns its license.")
            .WithDescription("Only when the overview's directMl.canInstall is true. The package comes from the configured NuGet feed (ContextIndex:Embeddings:DirectMlFeed, " +
                             "nuget.org by default) and must match the SHA-512 of the feed's catalog (on nuget.org also the hash ContextIndex expects); it waits in the " +
                             "data directory until it is installed or removed. Show licenseText and send licenseSha256 to the install endpoint to accept it.")
            .Produces<DirectMlDownload>();
        admin.MapPost("/embedding-hardware/directml/install", async (HttpContext http, DirectMlRedistributableService service, InstallDirectMlRequest request) =>
                Results.Ok(await service.InstallAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("embedding-hardware.directml-installed")
            .WithSummary("Install the downloaded DirectML redistributable after its license was accepted (licenseAccepted and the licenseSha256 of the download).")
            .WithDescription("Extracts only DirectML.dll of this architecture and the license into <data>/native/directml/1.15.4 and loads it from there; GPU embeddings " +
                             "then work without a restart unless another DirectML was loaded already (restartRequired).")
            .Produces<DirectMlChangeResult>();
        admin.MapDelete("/embedding-hardware/directml", async (HttpContext http, DirectMlRedistributableService service) =>
                Results.Ok(await service.RemoveAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("embedding-hardware.directml-removed")
            .WithSummary("Remove the installed DirectML redistributable and a waiting download (a loaded one is deleted at the next start; GPU embeddings then need Windows 11 again).")
            .Produces<DirectMlChangeResult>();
        admin.MapGet("/embedding-device-pool", async (HttpContext http, EmbeddingDevicePoolService service, string? profileId) =>
                Results.Ok(await service.GetOverviewAsync(await http.GetAccessScopeAsync(), profileId, http.RequestAborted)))
            .WithSummary("Embedding device pools: the device-pool schedulers of the active indexing-engine plugins (with their licence), whether the configured one is active, the devices a local model can run on at once (CPU, GPUs, NPUs) with their consistency and the last measured throughput, and the selection.")
            .WithDescription("A device pool runs the embedding stage of an indexing run on several devices at once; it needs a device-pool scheduler " +
                             "selected as the embedding scheduler (setting embeddingScheduler). profileId lists the devices for that local profile's model (default: the default local profile).")
            .Produces<EmbeddingDevicePoolOverview>();
        admin.MapPut("/embedding-device-pool/devices", async (HttpContext http, EmbeddingDevicePoolService service, SetEmbeddingDevicePoolRequest request) =>
                Results.Ok(await service.SetDevicesAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("indexing.embedding-device-pool-changed")
            .WithSummary("Set the devices embedding device pools may use: a list of device ids (cpu, gpu:<id>), or null or an empty list for all suitable devices (audited).")
            .WithDescription("The next embedding stage uses the selection. Devices whose vectors differ from the vector space's are refused whatever the selection says; a selected device " +
                             "that is missing or cannot run the model is left out with the reason. Without a device-pool scheduler the selection is kept and has no effect.")
            .Produces<EmbeddingDevicePoolOverview>();
        admin.MapGet("/npu", async (HttpContext http, ContextIndex.Infrastructure.Npu.NpuModelPreparationService service, bool? refresh) =>
                Results.Ok(await service.GetOverviewAsync(await http.GetAccessScopeAsync(), refresh ?? false, http.RequestAborted)))
            .WithSummary("The NPUs of this computer for local embedding models: the NPU execution providers (Windows ML catalog, configured libraries, CoreML's Neural Engine) with their state, the NPUs they registered, and every installed model with its NPU support and preparation.")
            .WithDescription("refresh=true registers the installed providers with ContextIndex's ONNX Runtime first (loads their libraries; local, never a download), so their NPUs are listed. " +
                             "A provider in state not-installed can be installed with POST /api/v1/admin/npu/providers/install (canInstall). A model runs on the NPU when the NPU option " +
                             "is on for it (Resource limits: \"Use the NPU\" or the model's own setting) and it was prepared with POST /api/v1/admin/npu/models/{model}/prepare (support.supported).")
            .Produces<ContextIndex.Infrastructure.Npu.NpuOverview>();
        admin.MapPost("/npu/providers/install", async (HttpContext http, ContextIndex.Infrastructure.Npu.NpuModelPreparationService service, ContextIndex.Infrastructure.Npu.InstallNpuProviderRequest request) =>
                Results.Ok(await service.InstallProviderAsync(await http.GetAccessScopeAsync(), request.Provider, http.RequestAborted)))
            .Audited("npu.provider-installed")
            .WithSummary("Install NPU support for a vendor: an NPU execution provider of the Windows ML catalog (provider, e.g. VitisAIExecutionProvider for AMD), downloaded through the Microsoft Store and registered (audited).")
            .WithDescription("Windows 11 24H2 or later. Only Microsoft-certified providers the catalog offers for this computer's hardware. Needs the network (and the Microsoft Store) once; " +
                             "offline or where the Store is blocked the request fails with the reason and embeddings keep running on the GPU or the CPU. Takes seconds to minutes.")
            .Produces<ContextIndex.Infrastructure.Npu.NpuOverview>();
        admin.MapPost("/npu/models/{model}/prepare", async (HttpContext http, ContextIndex.Infrastructure.Npu.NpuModelPreparationService service, string model) =>
                Results.Ok(await service.PrepareAsync(await http.GetAccessScopeAsync(), model, http.RequestAborted)))
            .Audited("npu.model-preparation-started")
            .WithSummary("Prepare an installed embedding model for the NPU: every input shape is compiled once in a worker process and checked (share of the time on the NPU, vectors against the CPU, speed); audited when it starts and ends (npu.model-prepared).")
            .WithDescription("Returns at once with state preparing; GET /api/v1/admin/npu shows the outcome (supported, unsupported or failed with the reason). Compiling takes minutes per shape " +
                             "(measured on an AMD Ryzen AI NPU: 2-4 minutes); the compiled shapes are cached in the data directory and load in seconds afterwards.")
            .Produces<ContextIndex.Infrastructure.Npu.NpuModelPreparation>();
        admin.MapDelete("/npu/models/{model}/preparation", async (HttpContext http, ContextIndex.Infrastructure.Npu.NpuModelPreparationService service, string model) =>
                Results.Ok(new ContextIndex.Infrastructure.Npu.NpuPreparationRemoval(await service.RemovePreparationAsync(await http.GetAccessScopeAsync(), model, http.RequestAborted))))
            .Audited("npu.model-preparation-removed")
            .WithSummary("Forget a model's NPU preparation and delete its compiled shapes (audited): the model runs on the GPU or the CPU again until it is prepared anew.")
            .Produces<ContextIndex.Infrastructure.Npu.NpuPreparationRemoval>();
        admin.MapGet("/embedding-speed", async (HttpContext http, EmbeddingSpeedService service) =>
                Results.Ok(await service.GetOverviewAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Expected indexing speed of every catalog model and local profile on the CPU and each GPU of this machine, with the measured speed where there is one.")
            .WithDescription("Per device: chunksPerSecond (the measurement when confidence is measured, else the estimate), estimatedChunksPerSecond, " +
                             "measuredChunksPerSecond, confidence (measured: measured here; estimated: from a reference measurement on similar hardware or " +
                             "calibrated by other models measured here; rough: from the model's size or a GPU class nobody measured), typicalSeconds for the " +
                             "typical project (the average chunk count of this installation's projects, else an example of 10,000 chunks) and fastest. " +
                             "Devices that cannot run the model here are not available, with the reason, and have no speed.")
            .Produces<EmbeddingSpeedOverview>();
        admin.MapGet("/embedding-speed/estimate", async (HttpContext http, EmbeddingSpeedService service, string? model, long? parameters, long? bytes,
                string? precision, int? dimensions) =>
                Results.Ok(await service.EstimateAsync(await http.GetAccessScopeAsync(), model, parameters, bytes, precision, dimensions, http.RequestAborted)))
            .WithSummary("Expected indexing speed of one model on every device here: a catalog model by its id, or a model described by its weights, size, precision and dimensions.")
            .WithDescription("With model alone a catalog (or installed) model is used. Any of parameters, bytes, precision or dimensions describes a model that is " +
                             "not installed (a Hugging Face search result): its speed is a rough estimate from its size. Nothing is downloaded or contacted.")
            .Produces<EmbeddingModelSpeed>();
        admin.MapGet("/project-embeddings", async (HttpContext http, ProjectEmbeddingService service, string? search) =>
                Results.Ok(await service.GetOverviewAsync(await http.GetAccessScopeAsync(), search, http.RequestAborted)))
            .WithSummary("Embedding model choices and the embedding model of every project (profile, default marker, dimensions, embedded/total/pending chunks, last indexing).")
            .WithDescription("search filters by project name or id, profile, provider or model. choices lists the default (projects without an own profile), " +
                             "every profile and every catalog model without a profile (installed=false: download it first).")
            .Produces<ProjectEmbeddingOverview>();
        admin.MapPost("/project-embeddings/preview", async (HttpContext http, ProjectEmbeddingService service, ProjectEmbeddingChangeRequest request) =>
                Results.Ok(await service.PreviewAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .WithSummary("Preview a change of the embedding model of projects: affected projects, chunks to re-embed, estimated time and vector storage. Changes nothing.")
            .Produces<ProjectEmbeddingChangePreview>();
        admin.MapPost("/project-embeddings/change", async (HttpContext http, ProjectEmbeddingService service, ProjectEmbeddingChangeRequest request) =>
                Results.Ok(await service.ChangeAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("project.embedding-bulk-changed").WithSummary("Change the embedding model of selected or all projects (audited; queues re-embedding runs).")
            .WithDescription("Exactly one target: profileId, embeddingModel (catalog model id; its preset profile is created when needed) or useDefault=true. " +
                             "Projects: projectIds, or allProjects=true with confirmation=\"CHANGE ALL\" (keepOwnProfiles=true changes only projects that " +
                             "follow the default). reembed (default true) queues an indexing run per changed project with chunks lacking vectors of the new model; " +
                             "old vectors are kept until the maintenance removes unused ones.")
            .Produces<ProjectEmbeddingChangeResult>();
        admin.MapGet("/models", (ModelDownloadService models) =>
            Results.Ok(ModelCatalog.Models.Select(m => new
            {
                m.Id, m.DisplayName, m.Description, m.Dimensions, m.MaxTokens, m.License, m.LicenseUrl, m.RequiresLicenseAcceptance, m.Variant,
                recommendation = m.Recommendation.ToString(), m.Languages, m.MatryoshkaDimensions, m.TotalBytes, m.ReferenceChunksPerSecond,
                state = models.GetState(m.Id),
            })))
            .WithSummary("Built-in embedding models and their download state.").Produces(StatusCodes.Status200OK, contentType: "application/json");
        admin.MapPost("/models/{id}/download", async (HttpContext http, ModelDownloadService models, IAuditLog audit, string id, [FromQuery] bool? acceptLicense) =>
            {
                var model = ModelCatalog.IsBuiltIn(id) ? ModelCatalog.Find(id) : null;
                if (model is null) return Results.Problem($"Unknown model '{id}'.", statusCode: 404);
                if (model.RequiresLicenseAcceptance && acceptLicense != true)
                    return Results.Problem($"Downloading '{model.Id}' requires accepting its license ({model.License}: {model.LicenseUrl}); repeat the request with acceptLicense=true.",
                        statusCode: 400);
                if (!models.StartDownload(id, acceptLicense == true)) return Results.Problem("A download is already running.", statusCode: 409);
                // Administrator-initiated outbound connection: audited like the UI action, together with the license acceptance.
                var scope = await http.GetAccessScopeAsync();
                if (model.RequiresLicenseAcceptance)
                    await audit.WriteAsync(new AuditEvent
                    {
                        Actor = scope.DisplayName, ActorId = scope.UserId, Action = "model.license-accepted", Target = id, Details = $"{model.License} ({model.LicenseUrl})",
                    }, http.RequestAborted);
                await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "model.download-started", Target = id },
                    http.RequestAborted);
                return Results.Accepted();
            })
            .Audited("model.download-started").WithSummary("Start downloading a built-in embedding model (models with license terms need acceptLicense=true; the acceptance is audited).")
            .Produces(StatusCodes.Status202Accepted).ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
        admin.MapDelete("/models/{id}", async (HttpContext http, ModelDownloadService models, IAuditLog audit, string id) =>
            {
                if (ModelCatalog.Find(id) is null) return Results.Problem($"Unknown model '{id}'.", statusCode: 404);
                bool deleted;
                try { deleted = models.Delete(id); }
                catch (InvalidOperationException ex) { return Results.Problem(ex.Message, statusCode: 409); }
                var scope = await http.GetAccessScopeAsync();
                await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "model.deleted", Target = id, Success = deleted },
                    http.RequestAborted);
                return deleted ? Results.NoContent() : Results.Problem($"Model '{id}' is not installed.", statusCode: 404);
            })
            .Audited("model.deleted").WithSummary("Delete the files of an installed built-in embedding model (audited). Stored vectors are kept until maintenance removes unused ones.")
            .Produces(StatusCodes.Status204NoContent).ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        admin.MapHfEmbeddingModels();
        admin.MapGet("/users", async (HttpContext http, UserService users) => Results.Ok(await users.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Users with roles.").Produces<IReadOnlyList<UserSummary>>();
        admin.MapGet("/permissions", async (HttpContext http, UserService users, string? projectId) =>
            Results.Ok(await users.ListPermissionsAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .WithSummary("Project permission grants (users, roles, groups).").Produces<IReadOnlyList<PermissionSummary>>();
        admin.MapGet("/source-policy", async (HttpContext http, SourcePolicyService policy) =>
                Results.Ok(await policy.GetReportAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Effective source-folder policy (allowed roots, denied data directory, remote hosts) and the registered folders that violate it, with the configuration that fixes them.")
            .Produces<SourcePolicyReport>();
        admin.MapGet("/source-policy/check", async (HttpContext http, SourcePolicyService policy, [FromQuery] string? path, [FromQuery] GitMode? gitMode, [FromQuery] string? remoteUrl) =>
            {
                var violation = policy.CheckPath(await http.GetAccessScopeAsync(), path, gitMode ?? GitMode.Auto, remoteUrl);
                return Results.Ok(new SourcePathCheckResponse(violation is null, violation?.Reason, violation?.Message, violation?.SuggestedEntry,
                    violation?.SuggestedEnvironmentVariable));
            })
            .WithSummary("Check a folder path (or a remote URL with gitMode=RemoteMirror) against the source policy without saving anything.")
            .Produces<SourcePathCheckResponse>();
        admin.MapGet("/source-policy/folders", async (HttpContext http, SourcePolicyService policy, [FromQuery] string? path) =>
            {
                var listing = policy.BrowseFolders(await http.GetAccessScopeAsync(), path);
                return listing.Problem is { } problem
                    ? Results.Problem(listing.Message, statusCode: problem == FolderBrowseProblem.Invalid ? StatusCodes.Status400BadRequest : StatusCodes.Status404NotFound)
                    : Results.Ok(listing);
            })
            .WithSummary("List the folders an administrator may choose as source folders, one level at a time (folder names only, never files).")
            .WithDescription("Without path: the starting folders (the folders mounted from the Docker host, else the allowed source roots, else the local " +
                             "drives). With path (a server path, or a host path of a mounted folder): its subfolders. displayPath is the host path in " +
                             "Docker; register path. selectable: the source policy accepts the folder. Links that leave the starting folder, network " +
                             "paths and protected locations are never listed. Read-only API keys are refused.")
            .Produces<FolderListing>().ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound);
        admin.MapGet("/audit", async (HttpContext http, Infrastructure.Auditing.AuditLogQuery audit, int? limit, int? offset, string? actor, string? action,
                string? area, string? channel, string? target, DateTimeOffset? from, DateTimeOffset? to, bool? failuresOnly) =>
            {
                var (total, items) = await audit.SearchAsync(AuditFilterOf(actor, action, area, channel, target, from, to, failuresOnly), offset ?? 0,
                    Math.Clamp(limit ?? 200, 1, 2000), http.RequestAborted);
                http.Response.Headers["X-Total-Count"] = total.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return Results.Ok(items);
            })
            .WithSummary("Audit log (newest first), filterable by actor, action, area, channel, target and time.")
            .WithDescription("actor, target: part of the text (case-insensitive; actor also matches the user id exactly); action: a catalog action " +
                             "(also finds entries stored under its name before a rename) or part of a name; area: user, project, chat, ...; channel: " +
                             "ui|api|mcp|cli|system; from/to: UTC (to exclusive); failuresOnly=true. X-Total-Count has the number of matches.")
            .Produces<List<ContextIndex.Core.Auditing.AuditEvent>>();
        admin.MapGet("/audit/export", async (HttpContext http, Infrastructure.Auditing.AuditLogQuery audit, IAuditLog log, string? format, string? actor,
                string? action, string? area, string? channel, string? target, DateTimeOffset? from, DateTimeOffset? to, bool? failuresOnly) =>
            {
                var json = string.Equals(format, "json", StringComparison.OrdinalIgnoreCase);
                if (!json && format is not null && !string.Equals(format, "csv", StringComparison.OrdinalIgnoreCase))
                    return Results.Problem("format must be csv or json.", statusCode: StatusCodes.Status400BadRequest);
                var filter = AuditFilterOf(actor, action, area, channel, target, from, to, failuresOnly);
                var rows = await audit.ExportAsync(filter, http.RequestAborted);
                // Exporting the audit log is itself audited (with the filter), after reading it.
                await log.WriteAsync(new AuditEvent
                {
                    Action = "audit.exported", Target = "audit", Details = Infrastructure.Auditing.AuditLogQuery.Describe(filter, json ? "json" : "csv", rows.Count),
                }, CancellationToken.None);
                var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
                return json
                    ? Results.File(System.Text.Encoding.UTF8.GetBytes(Infrastructure.Auditing.AuditLogQuery.ToJson(rows)), "application/json; charset=utf-8", $"contextindex-audit-{stamp}.json")
                    : Results.File(System.Text.Encoding.UTF8.GetBytes(Infrastructure.Auditing.AuditLogQuery.ToCsv(rows)), "text/csv; charset=utf-8", $"contextindex-audit-{stamp}.csv");
            }).Audited("audit.exported", "audit")
            .WithSummary("Export the audit log as CSV (default) or JSON with the filters of GET /admin/audit (newest first, at most 100,000 entries; audited).")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv").Produces(StatusCodes.Status200OK, contentType: "application/json");

        var reports = api.MapGroup("/reports").WithTags("Reports");
        reports.MapGet("/statistics", async (HttpContext http, StatisticsService statistics, string? projectId, int? days) =>
            Results.Ok(await statistics.GetAsync(await http.GetAccessScopeAsync(), projectId, days ?? 30, http.RequestAborted)))
            .WithSummary("Index and usage statistics for the caller's projects.").Produces<DashboardStatistics>();
        reports.MapGet("/summary.html", async (HttpContext http, ReportService reportsService, string? projectId, int? days) =>
            {
                var html = await reportsService.BuildHtmlAsync(await http.GetAccessScopeAsync(), projectId, days ?? 30, http.RequestAborted);
                // Served from the application's origin with project content: the sandbox keeps the report inert (no scripts, no
                // same-origin access), like the diagnostics report.
                http.Response.Headers.ContentSecurityPolicy = ReportService.HtmlContentSecurityPolicy;
                return Results.Content(html, "text/html; charset=utf-8");
            })
            .Audited("reports.summary-exported", "html").WithSummary("Summary report as HTML.").Produces<string>(StatusCodes.Status200OK, "text/html");
        reports.MapGet("/summary.pdf", async (HttpContext http, ReportService reportsService, string? projectId, int? days) =>
            Results.File(await reportsService.BuildPdfAsync(await http.GetAccessScopeAsync(), projectId, days ?? 30, http.RequestAborted), "application/pdf",
                $"contextindex-report-{DateTimeOffset.UtcNow:yyyyMMdd}.pdf"))
            .Audited("reports.summary-exported", "pdf").WithSummary("Summary report as PDF.").Produces<byte[]>(StatusCodes.Status200OK, "application/pdf");
    }

    /// <summary>
    /// Conventions of every API group: RFC 7807 problem responses (the domain filter maps errors to these) and the parameter
    /// validation of <see cref="ApiParameterValidation"/> (required, allowed values, minimums, lengths; 400 naming the field).
    /// </summary>
    public static RouteGroupBuilder WithProblemResponses(this RouteGroupBuilder group) => group
        .AddEndpointFilterFactory(ApiParameterValidation.Create)
        .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status403Forbidden).ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status429TooManyRequests);

    private const string GraphFilterDescription =
        "By default verified and documented facts are used; minimumCertainty=verified|documented|inferred (or includeInferred=true) changes that. " +
        "branch, approvedOnly and committedOnly filter facts by their evidence documents: a fact counts when at least one evidence document passes, " +
        "and only passing evidence is returned. Evidence locations carry scope (local/approved), branch, commit and uncommitted; " +
        "results backed only by uncommitted or local evidence are labelled uncommittedOnly / localOnly.";

    private static GraphFilter Filter(string? branch, bool? approvedOnly, bool? committedOnly, string? minimumCertainty, bool? includeInferred) => new()
    {
        Branch = branch, ApprovedOnly = approvedOnly ?? false, CommittedOnly = committedOnly ?? false, MinimumCertainty = minimumCertainty,
        IncludeInferred = includeInferred ?? false,
    };

    private static Infrastructure.Auditing.AuditFilter AuditFilterOf(string? actor, string? action, string? area, string? channel, string? target,
        DateTimeOffset? from, DateTimeOffset? to, bool? failuresOnly) => new()
    {
        Actor = actor, Action = action, Area = area, Channel = channel, Target = target, From = from, To = to, FailuresOnly = failuresOnly ?? false,
    };

    /// <summary>The URL of an indexing run (status, timings, live progress): the Location of every response that queues a run.</summary>
    public static string IndexRunLocation(Guid runId) => $"/api/v1/monitoring/indexing/runs/{runId}";

    /// <summary>The status of a project deletion (Location of a 202 DELETE).</summary>
    public static string DeletionLocation(string projectId) => $"/api/v1/manage/projects/{Uri.EscapeDataString(projectId)}/deletion";

    private static ApiKeyResponse ToResponse(ApiKey k) =>
        new(k.Id, k.Name, k.Prefix, k.OwnerUserId, k.ProjectIds, k.CreatedAt, k.ExpiresAt, k.LastUsedAt, k.RevokedAt, ApiKeyScopes.Normalize(k.Scopes));

    private static TraversalDirection ParseDirection(string? direction, TraversalDirection fallback) => direction?.ToLowerInvariant() switch
    {
        null or "" => fallback,
        "downstream" => TraversalDirection.Downstream,
        "upstream" => TraversalDirection.Upstream,
        "both" => TraversalDirection.Both,
        _ => throw new ArgumentException("direction must be downstream, upstream or both."),
    };
}
