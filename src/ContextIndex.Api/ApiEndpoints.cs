using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Embeddings;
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

public sealed record CreateApiKeyRequest(string Name, string[]? ProjectIds, int? ExpiresInDays);
public sealed record CreatedApiKeyResponse(Guid Id, string Name, string Prefix, string Secret, DateTimeOffset? ExpiresAt, IReadOnlyList<string> ProjectIds);
public sealed record ApiKeyResponse(Guid Id, string Name, string Prefix, string OwnerUserId, IReadOnlyList<string> ProjectIds, DateTimeOffset CreatedAt,
    DateTimeOffset? ExpiresAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt);
public sealed record IndexRequest(bool FullRebuild = false);

/// <summary>ContextIndex HTTP API v1. Retrieval endpoints accept cookies, API keys; management requires an interactive session.</summary>
public static class ApiEndpoints
{
    public static IEndpointRouteBuilder MapContextIndexApi(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/health", () => Results.Ok(new { status = "ok", product = "ContextIndex", version = typeof(ApiEndpoints).Assembly.GetName().Version?.ToString(3) }))
            .AllowAnonymous().WithTags("System").WithSummary("Liveness probe.");

        var read = app.MapGroup("/api/v1").RequireAuthorization(Policies.KnowledgeRead)
            .AddEndpointFilter<DomainExceptionFilter>().RequireRateLimiting("api").WithTags("Knowledge");
        MapKnowledge(read);

        var manage = app.MapGroup("/api/v1").RequireAuthorization(Policies.Interactive)
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().RequireRateLimiting("api");
        MapManagement(manage);
        return app;
    }

    private static void MapKnowledge(RouteGroupBuilder api)
    {
        api.MapGet("/search", async (HttpContext http, SearchService search, [FromQuery] string q, [FromQuery] string? mode, [FromQuery] string[]? project,
                [FromQuery] string[]? kind, [FromQuery] string? branch, [FromQuery] string? pathPrefix, [FromQuery] bool? includeLinked,
                [FromQuery] bool? approvedOnly, [FromQuery] bool? committedOnly, [FromQuery] int? page, [FromQuery] int? pageSize) =>
            Results.Ok(await search.SearchAsync(await http.GetAccessScopeAsync(), new SearchRequest
            {
                Query = q, Mode = mode ?? SearchModes.Hybrid, Projects = project, DocumentKinds = kind, Branch = branch, PathPrefix = pathPrefix,
                IncludeLinkedProjects = includeLinked ?? false, ApprovedOnly = approvedOnly ?? false, CommittedOnly = committedOnly ?? false,
                Page = page ?? 1, PageSize = pageSize,
            }, http.RequestAborted)))
            .WithSummary("Hybrid, keyword or semantic search.")
            .WithDescription("Default mode hybrid, 10 results per page (max 50). Results carry project, path, line range and a compact excerpt; fetch full text via /documents.")
            .Produces<SearchResponse>();

        api.MapGet("/documents/{id:long}", async (HttpContext http, DocumentService documents, long id, int? startLine, int? endLine, int? maxLines, bool? outline) =>
                Results.Ok(await documents.GetAsync(await http.GetAccessScopeAsync(), id, null, null, startLine, endLine, maxLines, outline ?? false, http.RequestAborted)))
            .WithSummary("Read a document (line-range paging).").Produces<DocumentContent>();

        api.MapGet("/projects/{projectId}/document", async (HttpContext http, DocumentService documents, string projectId, [FromQuery] string path, int? startLine, int? endLine, int? maxLines, bool? outline) =>
                Results.Ok(await documents.GetAsync(await http.GetAccessScopeAsync(), null, projectId, path, startLine, endLine, maxLines, outline ?? false, http.RequestAborted)))
            .WithSummary("Read a document by project and path.").Produces<DocumentContent>();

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

        api.MapGet("/entities", async (HttpContext http, GraphService graph, string? name, [FromQuery] string[]? kind, [FromQuery] string[]? project, bool? exact, int? page, int? pageSize) =>
            {
                var (items, hasMore) = await graph.FindEntitiesAsync(await http.GetAccessScopeAsync(), new EntitySearchRequest
                {
                    Name = name, Kinds = kind, Projects = project, Exact = exact ?? false, Page = page ?? 1, PageSize = pageSize ?? 25,
                }, http.RequestAborted);
                return Results.Ok(new { items, hasMore });
            })
            .WithSummary("Find entities by name and kind.");

        api.MapGet("/entities/details", async (HttpContext http, GraphService graph, [FromQuery] string key, [FromQuery] string[]? project, bool? includeInferred, int? limit) =>
                Results.Ok(await graph.GetEntityAsync(await http.GetAccessScopeAsync(), key, project, includeInferred ?? false, limit ?? 50, http.RequestAborted)))
            .WithSummary("Entity definitions and direct relationships.").Produces<EntityDetails>();

        api.MapGet("/tables/{name}", async (HttpContext http, TableDetailsService tables, string name, [FromQuery] string[]? project, bool? includeInferred) =>
                Results.Ok(await tables.GetAsync(await http.GetAccessScopeAsync(), name, project, includeInferred ?? false, http.RequestAborted)))
            .WithSummary("Consolidated table/view details.").Produces<TableDetails>();

        api.MapGet("/graph/trace", async (HttpContext http, GraphService graph, [FromQuery] string key, string? direction, int? depth, [FromQuery] string[]? relationKind,
                bool? includeInferred, bool? includeUnresolved, int? maxNodes, [FromQuery] string[]? project) =>
                Results.Ok(await graph.TraceAsync(await http.GetAccessScopeAsync(), new TraceRequest
                {
                    Key = key, Direction = ParseDirection(direction, TraversalDirection.Downstream), Depth = depth, RelationKinds = relationKind,
                    IncludeInferred = includeInferred ?? false, IncludeUnresolved = includeUnresolved ?? false, MaxNodes = maxNodes, Projects = project,
                }, http.RequestAborted)))
            .WithSummary("Multi-level dependency traversal.").Produces<GraphResult>();

        api.MapGet("/graph/impact", async (HttpContext http, GraphService graph, [FromQuery] string key, int? depth, bool? includeInferred, int? maxNodes, bool? diagram, [FromQuery] string[]? project) =>
                Results.Ok(await graph.AnalyzeImpactAsync(await http.GetAccessScopeAsync(), new ImpactRequest
                {
                    Key = key, Depth = depth, IncludeInferred = includeInferred ?? false, MaxNodes = maxNodes, IncludeDiagram = diagram ?? false, Projects = project,
                }, http.RequestAborted)))
            .WithSummary("Impact analysis (upstream dependents with paths, certainty and completeness).").Produces<ImpactReport>();

        api.MapGet("/graph/mermaid", async (HttpContext http, GraphService graph, [FromQuery] string key, string? direction, int? depth, bool? includeInferred, [FromQuery] string[]? project) =>
                Results.Text(await graph.RenderMermaidAsync(await http.GetAccessScopeAsync(), new TraceRequest
                {
                    Key = key, Direction = ParseDirection(direction, TraversalDirection.Upstream), Depth = depth, IncludeInferred = includeInferred ?? false, Projects = project,
                }, http.RequestAborted), "text/plain; charset=utf-8"))
            .WithSummary("Mermaid relationship diagram.");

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
        var projects = api.MapGroup("/manage/projects").WithTags("Project management");
        projects.MapGet("", async (HttpContext http, ProjectService service) => Results.Ok(await service.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Project configurations (folders with paths) visible to the caller.");
        projects.MapPost("", async (HttpContext http, ProjectService service, Project project) =>
            {
                var created = await service.CreateAsync(await http.GetAccessScopeAsync(), project, http.RequestAborted);
                return Results.Created($"/api/v1/manage/projects/{created.Id}", created);
            }).RequireAuthorization(Policies.Administrator).WithSummary("Create a project.");
        projects.MapPut("/{id}", async (HttpContext http, ProjectService service, string id, Project project) =>
            {
                if (!string.Equals(id, project.Id, StringComparison.OrdinalIgnoreCase)) return Results.Problem("The project id cannot change.", statusCode: 400);
                return Results.Ok(await service.UpdateAsync(await http.GetAccessScopeAsync(), project, http.RequestAborted));
            }).WithSummary("Update a project (settings, folders, links).");
        projects.MapDelete("/{id}", async (HttpContext http, ProjectService service, string id) =>
            {
                await service.DeleteAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            }).RequireAuthorization(Policies.Administrator).WithSummary("Delete a project and its index data (source files are never touched).");
        projects.MapPost("/{id}/index", async (HttpContext http, IIndexingCoordinator coordinator, string id, IndexRequest? request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                if (!scope.CanManage(id)) return Results.Problem("You cannot manage this project.", statusCode: 403);
                var run = await coordinator.EnqueueAsync(id, IndexTrigger.Api, request?.FullRebuild ?? false, scope.DisplayName, http.RequestAborted);
                return Results.Accepted($"/api/v1/manage/runs/{run.Id}", IndexRunSummary.From(run));
            }).WithSummary("Queue an indexing run.");
        projects.MapGet("/{id}/git", async (HttpContext http, ProjectService service, IGitInspector git, string id) =>
            {
                var scope = await http.GetAccessScopeAsync();
                if (!scope.CanManage(id)) return Results.Problem("You cannot manage this project.", statusCode: 403);
                var project = await service.GetAsync(scope, id, http.RequestAborted) ?? throw new NotFoundException("Project not found.");
                var infos = new List<GitFolderInfo>();
                foreach (var folder in project.Folders.Where(f => f.GitMode != GitMode.RemoteMirror)) infos.Add(await git.InspectAsync(folder.Path, http.RequestAborted));
                return Results.Ok(infos);
            }).WithSummary("Git branch, commit, worktrees and uncommitted changes of the project's folders.");

        var runs = api.MapGroup("/manage/runs").WithTags("Indexing");
        runs.MapGet("", async (HttpContext http, IndexStatusService status, string? projectId, int? limit) =>
            Results.Ok(await status.GetRunsAsync(await http.GetAccessScopeAsync(), projectId, limit ?? 50, http.RequestAborted)));
        runs.MapPost("/{runId:guid}/cancel", async (HttpContext http, IIndexingCoordinator coordinator, ContextIndex.Modules.Indexing.IIndexingDb runsDb, Guid runId) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var projectId = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.FirstOrDefaultAsync(runsDb.IndexRuns.Where(r => r.Id == runId).Select(r => r.ProjectId), http.RequestAborted) ?? throw new NotFoundException("Run not found.");
                if (!scope.CanManage(projectId)) return Results.Problem("You cannot manage this project.", statusCode: 403);
                return await coordinator.CancelAsync(runId, http.RequestAborted) ? Results.Accepted() : Results.Problem("The run is not running or queued.", statusCode: 409);
            });
        runs.MapGet("/diagnostics", async (HttpContext http, IndexStatusService status, string? projectId, Guid? runId, string? severity, int? offset, int? limit) =>
            {
                var (items, total) = await status.GetDiagnosticsAsync(await http.GetAccessScopeAsync(), projectId, runId, severity, offset ?? 0, limit ?? 100, http.RequestAborted);
                return Results.Ok(new { total, items });
            });

        var keys = api.MapGroup("/account/api-keys").WithTags("API keys");
        keys.MapGet("", async (HttpContext http, ApiKeyService service, bool? all) =>
            Results.Ok((await service.ListAsync(await http.GetAccessScopeAsync(), all ?? false, http.RequestAborted)).Select(ToResponse)));
        keys.MapPost("", async (HttpContext http, ApiKeyService service, CreateApiKeyRequest request) =>
            {
                var created = await service.CreateAsync(await http.GetAccessScopeAsync(), request.Name, request.ProjectIds, request.ExpiresInDays, null, http.RequestAborted);
                return Results.Ok(new CreatedApiKeyResponse(created.Key.Id, created.Key.Name, created.Key.Prefix, created.Secret, created.Key.ExpiresAt, created.Key.ProjectIds));
            }).WithSummary("Create a read-only API key. The secret is returned once.");
        keys.MapDelete("/{id:guid}", async (HttpContext http, ApiKeyService service, Guid id) =>
            {
                await service.RevokeAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            });

        var admin = api.MapGroup("/admin").RequireAuthorization(Policies.Administrator).WithTags("Administration");
        admin.MapGet("/settings", async (ISettingsStore settings) => Results.Ok(await settings.GetAsync()));
        admin.MapPut("/settings", async (HttpContext http, ISettingsStore settings, SystemSettings value) =>
            {
                await settings.SaveAsync(value, (await http.GetAccessScopeAsync()).DisplayName, http.RequestAborted);
                return Results.Ok(value);
            });
        admin.MapGet("/embedding-profiles", async (IEmbeddingProfileStore profiles) => Results.Ok(await profiles.ListAsync()));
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
            });
        admin.MapGet("/models", (ModelDownloadService models) =>
            Results.Ok(ModelCatalog.Models.Select(m => new { m.Id, m.DisplayName, m.Description, m.Dimensions, m.License, m.TotalBytes, state = models.GetState(m.Id) })));
        admin.MapPost("/models/{id}/download", (ModelDownloadService models, string id) =>
            models.StartDownload(id) ? Results.Accepted() : Results.Problem("A download is already running.", statusCode: 409));
        admin.MapGet("/users", async (HttpContext http, UserService users) => Results.Ok(await users.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted)));
        admin.MapGet("/permissions", async (HttpContext http, UserService users, string? projectId) =>
            Results.Ok(await users.ListPermissionsAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)));
        admin.MapGet("/audit", async (IIdentityDb db, int? limit) => Results.Ok(await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(db.AuditEvents.OrderByDescending(a => a.Id).Take(Math.Clamp(limit ?? 200, 1, 2000)))));

        var reports = api.MapGroup("/reports").WithTags("Reports");
        reports.MapGet("/statistics", async (HttpContext http, StatisticsService statistics, string? projectId, int? days) =>
            Results.Ok(await statistics.GetAsync(await http.GetAccessScopeAsync(), projectId, days ?? 30, http.RequestAborted)));
        reports.MapGet("/summary.html", async (HttpContext http, ReportService reportsService, string? projectId, int? days) =>
            Results.Content(await reportsService.BuildHtmlAsync(await http.GetAccessScopeAsync(), projectId, days ?? 30, http.RequestAborted), "text/html; charset=utf-8"));
        reports.MapGet("/summary.pdf", async (HttpContext http, ReportService reportsService, string? projectId, int? days) =>
            Results.File(await reportsService.BuildPdfAsync(await http.GetAccessScopeAsync(), projectId, days ?? 30, http.RequestAborted), "application/pdf",
                $"contextindex-report-{DateTimeOffset.UtcNow:yyyyMMdd}.pdf"));
    }

    private static ApiKeyResponse ToResponse(ApiKey k) =>
        new(k.Id, k.Name, k.Prefix, k.OwnerUserId, k.ProjectIds, k.CreatedAt, k.ExpiresAt, k.LastUsedAt, k.RevokedAt);

    private static TraversalDirection ParseDirection(string? direction, TraversalDirection fallback) => direction?.ToLowerInvariant() switch
    {
        null or "" => fallback,
        "downstream" => TraversalDirection.Downstream,
        "upstream" => TraversalDirection.Upstream,
        "both" => TraversalDirection.Both,
        _ => throw new ArgumentException("direction must be downstream, upstream or both."),
    };
}
