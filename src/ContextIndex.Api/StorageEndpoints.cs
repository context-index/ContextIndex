// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Infrastructure.Storage.EngineIndex;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Api;

public sealed record DatabaseConnectorSummary(string ConnectorType, bool Supported, DatabaseConnectorView? Profile);
public sealed record StoragePlanRequest(string? TargetProvider, string? Method);
public sealed record StorageConfirmationRequest(string? ConfirmProjectName);
public sealed record StorageRevertRequest(Guid? StorageId, string? ConfirmProjectName);
/// <param name="Budgets">Per server (host:port): the worst case of the given number of processes against the available connections.</param>
public sealed record DatabaseConnectionsResponse(DatabaseConnectionsReport Connections, IReadOnlyDictionary<string, ConnectionBudget> Budgets)
{
    /// <summary>The web host and one CLI command or stdio MCP server.</summary>
    public const int DefaultProcesses = 2;
}
public sealed record StorageDefaultsResponse(string DefaultProvider, bool SharedStorageAllowed, IReadOnlyList<string> Providers);

/// <summary>
/// Database connectors (one profile per type), project database assignment, provisioning defaults, migrations and reindexing.
/// Interactive administrator sessions only (API keys and OAuth tokens are rejected; read-only MCP keys never gain these
/// permissions), administrator permission re-checked from the database per request, CSRF header for state changes. Responses
/// never contain passwords or connection strings.
/// </summary>
public static class StorageEndpoints
{
    public static IEndpointRouteBuilder MapStorageAdministration(this IEndpointRouteBuilder app)
    {
        var connectors = app.MapGroup("/api/v1/admin/database-connectors").RequireAuthorization(Policies.Administrator).AddEndpointFilter<InfrastructureApiKeyFilter>()
            .AddEndpointFilter<AdministratorScopeFilter>().AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting("api").WithTags("Database connectors").WithProblemResponses().ProducesProblem(StatusCodes.Status409Conflict);

        connectors.MapGet("", async (HttpContext http, DatabaseConnectorService service) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var list = new List<DatabaseConnectorSummary>();
                foreach (var type in ConnectorTypes.All)
                    list.Add(new DatabaseConnectorSummary(type, service.IsSupported(type), service.IsSupported(type) ? await service.GetAsync(scope, type, http.RequestAborted) : null));
                return Results.Ok(list);
            })
            .WithSummary("Connector types with their single connection profile (passwords are never returned).").Produces<IReadOnlyList<DatabaseConnectorSummary>>();

        connectors.MapGet("/root-certificates", (DatabaseConnectorService service) => Results.Ok(service.ListRootCertificates()))
            .WithSummary("Trusted root certificate files that a profile can reference (from the data directory's certificates folder).")
            .Produces<IReadOnlyList<string>>();

        connectors.MapGet("/{type}", async (HttpContext http, DatabaseConnectorService service, string type) =>
                await service.GetAsync(await http.GetAccessScopeAsync(), type, http.RequestAborted) is { } profile
                    ? Results.Ok(profile) : Results.Problem("No connection profile exists for this connector.", statusCode: 404, title: "Not found"))
            .WithSummary("The connection profile of a connector type.").Produces<DatabaseConnectorView>();

        connectors.MapPost("/{type}", async (HttpContext http, DatabaseConnectorService service, string type, DatabaseConnectorRequest request) =>
            {
                var created = await service.CreateAsync(await http.GetAccessScopeAsync(), type, request, http.RequestAborted);
                return Results.Created($"/api/v1/admin/database-connectors/{type}", created);
            })
            .Audited("database-connector.created").WithSummary("Create the connection profile of a connector type (409 when one already exists: one profile per type).")
            .WithDescription("The password is encrypted with ASP.NET Core Data Protection. A separate runtime role (without CREATEDB) is optional and recommended. " +
                             "The values are tested before they are saved: when the provisioning role signs in but cannot create databases (no CREATEDB or " +
                             "superuser) nothing is saved and the response is 409 with code create-database-privilege-missing, the role and the fix " +
                             "(ALTER ROLE ... CREATEDB;). An unreachable server is saved with its failed test.")
            .Produces<DatabaseConnectorView>(StatusCodes.Status201Created);

        connectors.MapPut("/{type}", async (HttpContext http, DatabaseConnectorService service, string type, DatabaseConnectorRequest request) =>
                Results.Ok(await service.UpdateAsync(await http.GetAccessScopeAsync(), type, request, http.RequestAborted)))
            .Audited("database-connector.updated").WithSummary("Edit or replace the connection profile (a blank password keeps the stored one; version guards concurrent edits).")
            .WithDescription("Tested before saving like POST: a provisioning role without CREATEDB is refused with 409 (create-database-privilege-missing) " +
                             "unless project databases already use the profile; then the change is saved and the profile stays unable to provision.")
            .Produces<DatabaseConnectorView>();

        connectors.MapDelete("/{type}", async (HttpContext http, DatabaseConnectorService service, string type) =>
            {
                await service.DeleteAsync(await http.GetAccessScopeAsync(), type, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("database-connector.removed").WithSummary("Remove the connection profile (409 while project databases on the server are in use).").Produces(StatusCodes.Status204NoContent);

        connectors.MapPost("/{type}/test", async (HttpContext http, DatabaseConnectorService service, string type, DatabaseConnectorTestRequest? request) =>
                Results.Ok(await service.TestAsync(await http.GetAccessScopeAsync(), type, request ?? new DatabaseConnectorTestRequest(), http.RequestAborted)))
            .Audited("database-connector.tested").WithSummary("Test the saved profile or unsaved values: connectivity, authentication, version, TLS, CREATEDB, pgvector, privileges.")
            .WithDescription("Each check is verified, notPermitted, unknown or failed. The server is not modified unless allowProvisioningProbe=true " +
                             "explicitly authorizes creating and removing a temporary database.")
            .Produces<ConnectorTestReport>();

        // The management database (users, settings, API keys, projects, history): switching it does not move that data.
        var management = app.MapGroup("/api/v1/admin/database").RequireAuthorization(Policies.Administrator).AddEndpointFilter<InfrastructureApiKeyFilter>()
            .AddEndpointFilter<AdministratorScopeFilter>().AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting("api").WithTags("Management database").WithProblemResponses().ProducesProblem(StatusCodes.Status409Conflict);

        management.MapGet("", async (HttpContext http, ManagementDatabaseService service) => Results.Ok(service.Get(await http.GetAccessScopeAsync())))
            .WithSummary("The management database in use and a saved selection waiting for a restart (never a connection string).")
            .Produces<ManagementDatabaseView>();

        management.MapPost("/test", async (HttpContext http, ManagementDatabaseService service, ManagementDatabaseRequest request) =>
                Results.Ok(await service.TestAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("database.connection-tested", "management database").WithSummary("Test a management database: reachable, supported, pgvector and, for PostgreSQL, whether the role can create databases (CREATEDB).")
            .WithDescription("success=false with canCreateDatabases=false and privilege (the fix ALTER ROLE ... CREATEDB;) when the PostgreSQL role cannot " +
                             "create databases: each project can get its own database. useSavedConnection=true builds the connection from the saved " +
                             "PostgreSQL connection on the server (the password is never returned).")
            .Produces<ManagementDatabaseTestResult>();

        management.MapPut("/selection", async (HttpContext http, ManagementDatabaseService service, ManagementDatabaseRequest request) =>
                Results.Ok(await service.SaveAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("database.selection-saved", "management database").WithSummary("Select the management database (takes effect after a restart; the new database starts empty, nothing is migrated).")
            .WithDescription("Users, settings, API keys, projects and history are not moved. A PostgreSQL role that cannot create databases is refused " +
                             "with 409 and code create-database-privilege-missing; 409 also when the database is set by configuration.")
            .Produces<ManagementDatabaseView>();

        var storage = app.MapGroup("/api/v1/admin/storage").RequireAuthorization(Policies.Administrator).AddEndpointFilter<InfrastructureApiKeyFilter>()
            .AddEndpointFilter<AdministratorScopeFilter>().AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata())
            .RequireRateLimiting("api").WithTags("Project databases").WithProblemResponses().ProducesProblem(StatusCodes.Status409Conflict);

        storage.MapGet("/connections", async (HttpContext http, DatabaseConnectionsService connections, int? processes) =>
            {
                var report = await connections.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted);
                var count = processes ?? DatabaseConnectionsResponse.DefaultProcesses;
                return Results.Ok(new DatabaseConnectionsResponse(report, report.Servers.ToDictionary(s => s.Server, s => s.Assess(count), StringComparer.OrdinalIgnoreCase)));
            })
            .WithSummary("Database connections: effective pool settings (never passwords), connections in use, the server's limits and the worst-case connection budget.")
            .WithDescription("PostgreSQL: per server the pools of this process (management database, shared knowledge tables, project databases, schema owner) with " +
                             "Max/Min Pool Size, timeouts, multiplexing and the connections in use and idle (Npgsql pool statistics), max_connections, " +
                             "superuser_reserved_connections and reserved_connections, and the sessions of ContextIndex's databases by application and state " +
                             "(pg_stat_activity). budgets compares the worst case (pool sizes x processes) with the available connections; canExceed=true means " +
                             "the server can run out of connections. SQLite: the management database file, journal mode and busy timeout.")
            .Produces<DatabaseConnectionsResponse>();

        storage.MapGet("/defaults", async (ProjectStorageSettings settings, ContextIndexOptions options, HttpContext http) =>
                Results.Ok(Defaults((await settings.GetDefaultsAsync(http.RequestAborted)).DefaultProvider, options)))
            .WithSummary("The database provider of new projects.").Produces<StorageDefaultsResponse>();

        storage.MapPut("/defaults", async (HttpContext http, ProjectStorageSettings settings, ContextIndexOptions options, IAuditLog audit,
                DatabaseConnectorService connectors, ProjectStorageDefaults request) =>
            {
                var provider = ProjectStorageProviders.Normalize(request.DefaultProvider) ?? ProjectStorageProviders.Sqlite;
                if (provider == ProjectStorageProviders.Shared && !options.Storage.AllowSharedStorage)
                    throw new ArgumentException("The shared database can only be the default when compatibility mode is enabled.");
                var scope = await http.GetAccessScopeAsync();
                // PostgreSQL only with a saved connection whose provisioning role can create databases (409 otherwise).
                if (provider == ProjectStorageProviders.PostgreSql) await connectors.EnsureUsableForNewProjectsAsync(scope, http.RequestAborted);
                var previous = (await settings.GetDefaultsAsync(http.RequestAborted)).DefaultProvider;
                await settings.SaveDefaultsAsync(new ProjectStorageDefaults { DefaultProvider = provider }, scope.DisplayName, http.RequestAborted);
                await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "storage.defaults-updated", Target = provider,
                    Details = AuditChanges.Change("DefaultProvider", previous, provider) ?? "no changes" },
                    http.RequestAborted);
                return Results.Ok(Defaults(provider, options));
            })
            .Audited("storage.defaults-updated", "storage defaults").WithSummary("Set the database provider of new projects (sqlite, postgresql, or shared in compatibility mode).")
            .WithDescription("postgresql requires the saved PostgreSQL connection; when its provisioning role cannot create databases (no CREATEDB) the " +
                             "request is refused with 409 and code create-database-privilege-missing (each project can get its own database).")
            .Produces<StorageDefaultsResponse>();

        storage.MapGet("/databases", async (HttpContext http, StorageJobService jobs, string? projectId) =>
                Results.Ok(await jobs.ListDatabasesAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .WithSummary("Project databases (active, retired after a migration, failed) with provider, location and health.")
            .Produces<IReadOnlyList<ProjectDatabaseView>>();

        storage.MapDelete("/databases/{id:guid}", async (HttpContext http, StorageJobService jobs, Guid id, [FromQuery] string? confirmProjectName) =>
            {
                await jobs.DeleteDatabaseAsync(await http.GetAccessScopeAsync(), id, confirmProjectName, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("project.storage.database-deleted").WithSummary("Permanently remove a retired or failed project database (confirmProjectName must equal the project name).")
            .Produces(StatusCodes.Status204NoContent);

        storage.MapGet("/orphans", async (HttpContext http, ProjectStorageCleanupService cleanup) =>
                Results.Ok(await cleanup.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Leftovers of project deletions: unfinished deletions, database rows without a project and project database files or " +
                         "PostgreSQL databases of this installation without a row.")
            .WithDescription("Only names this installation generates are listed (the hash in the name includes the installation id); other files " +
                             "and databases are never listed or touched (unrecognized counts look-alikes). Read-only.")
            .Produces<StorageCleanupReport>();

        storage.MapPost("/orphans/remove", async (HttpContext http, ProjectStorageCleanupService cleanup, StorageCleanupRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var result = await cleanup.RemoveAsync(scope, request, CancellationToken.None);
                // The bell notification of the startup self-check follows the new state.
                await StorageSelfCheckService.NotifyAsync(http.RequestServices, await cleanup.InspectAsync(CancellationToken.None),
                    http.RequestServices.GetRequiredService<Microsoft.Extensions.Logging.ILogger<ProjectStorageCleanupService>>(), CancellationToken.None);
                return Results.Ok(result);
            })
            .Audited("project.storage.orphan-removed", "storage cleanup")
            .WithSummary("Remove leftover project databases (keys from GET /orphans, or all=true) after the typed confirmation REMOVE.")
            .WithDescription("Each removal is audited (project.storage.orphan-removed, old → new). Rows whose file is gone are closed; files and " +
                             "databases are removed. The removal is not tied to the request: it finishes when the client disconnects.")
            .Produces<StorageCleanupResult>();

        storage.MapGet("/jobs", async (HttpContext http, StorageJobService jobs, string? projectId, int? limit) =>
                Results.Ok(await jobs.ListJobsAsync(await http.GetAccessScopeAsync(), projectId, limit ?? 50, http.RequestAborted)))
            .WithSummary("Database migrations and reindexing jobs (newest first).").Produces<IReadOnlyList<StorageJobView>>();

        storage.MapGet("/jobs/{id:guid}", async (HttpContext http, StorageJobService jobs, Guid id) =>
                Results.Ok(await jobs.GetJobAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .WithSummary("Progress, validation report and errors of a database change.").Produces<StorageJobView>();

        // Project database of one project: status for managers, changes for administrators.
        var project = app.MapGroup("/api/v1/manage/projects/{projectId}/storage").RequireAuthorization(Policies.Write)
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api")
            .WithTags("Project databases").WithProblemResponses().ProducesProblem(StatusCodes.Status409Conflict);

        project.MapGet("", async (HttpContext http, ProjectStorageStatusService status, string projectId) =>
                Results.Ok(await status.GetAsync(await http.GetAccessScopeAsync(), projectId, check: false, http.RequestAborted)))
            .WithSummary("Database provider, health, size, last connection check, indexing and migration status of a project (location: administrators only).")
            .Produces<ProjectStorageStatus>();

        project.MapPost("/check", async (HttpContext http, ProjectStorageStatusService status, string projectId) =>
                Results.Ok(await status.GetAsync(await http.GetAccessScopeAsync(), projectId, check: true, http.RequestAborted)))
            .WithSummary("Check the connection to the project's database now.").Produces<ProjectStorageStatus>();

        var change = project.MapGroup("").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>().AddEndpointFilter<InfrastructureApiKeyFilter>();
        change.MapPost("/plan", async (HttpContext http, StorageJobService jobs, string projectId, StoragePlanRequest request) =>
                Results.Ok(await jobs.PlanAsync(await http.GetAccessScopeAsync(), projectId, request.TargetProvider, request.Method, http.RequestAborted)))
            .WithSummary("Check the target, estimate size and duration and list warnings before changing the project's database.")
            .Produces<StorageChangePlan>();

        change.MapPost("/change", async (HttpContext http, StorageJobService jobs, string projectId, StorageChangeRequest request) =>
            {
                var job = await jobs.StartAsync(await http.GetAccessScopeAsync(), projectId, request, http.RequestAborted);
                return Results.Accepted($"/api/v1/admin/storage/jobs/{job.Id}", job);
            })
            .Audited("project.storage.change-started").WithSummary("Move the project to a new database: copy (migrate data) or reindex (rebuild from sources), as a background job.")
            .WithDescription("Requires confirmed=true and confirmProjectName equal to the project name. The original database stays active until the " +
                             "new one is validated, the switch is atomic, failures roll back, and the original database is never deleted automatically.")
            .Produces<StorageJobView>(StatusCodes.Status202Accepted);

        change.MapPost("/revert", async (HttpContext http, StorageJobService jobs, string projectId, StorageRevertRequest request) =>
            {
                await jobs.RevertAsync(await http.GetAccessScopeAsync(), projectId, request.StorageId, request.ConfirmProjectName, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("project.storage.reverted").WithSummary("Roll back to a retired database of the project (or the shared database when storageId is null); an indexing run catches up.")
            .Produces(StatusCodes.Status204NoContent);

        change.MapPost("/purge-shared-copy", async (HttpContext http, StorageJobService jobs, string projectId, StorageConfirmationRequest request) =>
            {
                await jobs.PurgeSharedCopyAsync(await http.GetAccessScopeAsync(), projectId, request.ConfirmProjectName, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("project.storage.shared-copy-removed").WithSummary("Remove the rows a project left in the shared database after moving to its own database.").Produces(StatusCodes.Status204NoContent);

        // The search index of ContextIndex Engine: built beside the project's own tables, which stay.
        change.MapGet("/engine-index", async (HttpContext http, EngineIndexService indexes, string projectId) =>
                Results.Ok(await indexes.GetAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .WithSummary("The project's search index of ContextIndex Engine: state, builds and the latest rebuild with its checks.")
            .WithDescription("In testing and off by default (setting ContextIndex:Storage:EngineIndex); enabled shows the setting. active is the index searches " +
                             "use, candidate a checked rebuild that waits for the confirmation. While upToDate is false, searches use the project's own tables.")
            .Produces<EngineIndexView>();

        change.MapPost("/engine-index/rebuild", async (HttpContext http, EngineIndexService indexes, string projectId) =>
            {
                var job = await indexes.RebuildAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted);
                return Results.Accepted($"/api/v1/admin/storage/jobs/{job.Id}", job);
            })
            .Audited("project.storage.engine-index-rebuild-started").WithSummary("Build the search index of ContextIndex Engine from the stored content, as a background job.")
            .WithDescription("Reads the stored chunks and vectors, not the source files, and embeds nothing again. The new index is compared with the project's " +
                             "own tables (numbers and sample searches). Searches change only after POST /confirm; a failed rebuild is deleted. 409 when the " +
                             "setting is off, the project uses the shared database or another database change runs.")
            .Produces<StorageJobView>(StatusCodes.Status202Accepted);

        change.MapPost("/engine-index/confirm", async (HttpContext http, EngineIndexService indexes, string projectId) =>
                Results.Ok(await indexes.ConfirmAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .Audited("project.storage.engine-index-confirmed").WithSummary("Let searches of the project use the rebuilt search index.")
            .WithDescription("The index is first brought up to date and compared once more. The project's own tables are kept and updated as before. 409 when there " +
                             "is no checked rebuild or the project is being indexed.")
            .Produces<EngineIndexView>();

        change.MapPost("/engine-index/revert", async (HttpContext http, EngineIndexService indexes, string projectId) =>
                Results.Ok(await indexes.RevertAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .Audited("project.storage.engine-index-reverted").WithSummary("Let searches use the project's own tables again and delete the search index.")
            .WithDescription("Takes effect at once and needs no reindexing, because the project's own tables are always kept up to date. Works while the setting is off too.")
            .Produces<EngineIndexView>();
        return app;
    }

    private static StorageDefaultsResponse Defaults(string provider, ContextIndexOptions options) => new(provider, options.Storage.AllowSharedStorage,
        options.Storage.AllowSharedStorage ? ProjectStorageProviders.All : [ProjectStorageProviders.Sqlite, ProjectStorageProviders.PostgreSql]);
}
