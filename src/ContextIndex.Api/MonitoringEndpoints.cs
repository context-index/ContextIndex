// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Diagnostics;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Api;

/// <summary>
/// Observability API. Every endpoint requires a signed-in browser session (API keys and OAuth tokens never get
/// analytics). <c>/api/v1/monitoring</c>: project-level data following project read permission (indexing logs, project
/// analytics, knowledge quality, notifications). <c>/api/v1/admin/monitoring</c>: system-wide and per-user analytics for
/// administrators (re-checked against the database on every request).
/// </summary>
public static class MonitoringEndpoints
{
    public static IEndpointRouteBuilder MapMonitoringApi(this IEndpointRouteBuilder app)
    {
        var monitoring = app.MapGroup("/api/v1/monitoring").RequireAuthorization(Policies.Write)
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).AddEndpointFilter<QueryArrayLimitFilter>()
            .RequireRateLimiting("api").WithTags("Monitoring").WithProblemResponses();
        MapProjectMonitoring(monitoring);

        var admin = app.MapGroup("/api/v1/admin/monitoring").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).AddEndpointFilter<QueryArrayLimitFilter>()
            .RequireRateLimiting("api").WithTags("Monitoring administration").WithProblemResponses();
        MapAdministration(admin);
        return app;
    }

    private static void MapProjectMonitoring(RouteGroupBuilder api)
    {
        api.MapGet("/notifications", async (HttpContext http, NotificationService notifications, string? projectId, bool? includeResolved, int? limit) =>
                Results.Ok(await notifications.ListAsync(await http.GetAccessScopeAsync(), includeResolved ?? false, projectId, limit ?? 100, http.RequestAborted)))
            .WithSummary("In-app notifications (health alerts) visible to the caller: project alerts for readers of the project, system alerts for administrators.")
            .Produces<NotificationList>();
        api.MapPost("/notifications/{id:long}/acknowledge", async (HttpContext http, NotificationService notifications, long id) =>
                Results.Ok(await notifications.AcknowledgeAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("notifications.acknowledged").WithSummary("Acknowledge a notification (project alerts: project managers; system alerts: administrators).").Produces<NotificationItem>();

        api.MapGet("/projects/{projectId}/indexing", async (HttpContext http, IndexingAnalyticsService analytics, string projectId, int? history) =>
                Results.Ok(await analytics.GetAsync(await http.GetAccessScopeAsync(), projectId, history ?? 50, http.RequestAborted)))
            .WithSummary("Indexing statistics of a project: files, content, durations, throughput, freshness, embedding model, reindex estimate and run performance history.")
            .Produces<ProjectIndexingAnalytics>();
        api.MapGet("/projects/{projectId}/quality", async (HttpContext http, KnowledgeQualityService quality, string projectId) =>
                Results.Ok(await quality.GetAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .WithSummary("Knowledge quality report: unresolved relations, broken document references, hierarchy issues, duplicate and undocumented entities.")
            .Produces<KnowledgeQualityReport>();
        api.MapGet("/projects/{projectId}/file-limits", async (HttpContext http, FileLimitService limits, string projectId) =>
                Results.Ok(await limits.GetForProjectAsync(await http.GetAccessScopeAsync(), projectId, http.RequestAborted)))
            .WithSummary("Files the project's latest finished run skipped or indexed with a limit (size, binary, generated, encoding, analyzer, embedding) and the maximum file size of each folder.")
            .Produces<FileLimitReport>();
        api.MapGet("/projects/{projectId}/usage", async (HttpContext http, RequestAnalyticsService requests, string projectId, string? range, string? groupBy,
                DateTimeOffset? from, DateTimeOffset? to) =>
            {
                await requests.FlushPendingAsync(http.RequestAborted);
                return Results.Ok(await requests.GetProjectAsync(await http.GetAccessScopeAsync(), projectId, range, from, to, groupBy, http.RequestAborted));
            })
            .WithSummary("HTTP API and MCP usage of a project (range 15m … 1y, or from/to; operations and status codes, no per-user or per-key breakdown).")
            .Produces<RequestAnalytics>();

        api.MapGet("/indexing/runs", async (HttpContext http, IndexingLogService logs, string? projectId, string? status, string? trigger, DateTimeOffset? from,
                DateTimeOffset? to, string? file, bool? fullRebuild, int? offset, int? limit) =>
                Results.Ok(await logs.ListRunsAsync(await http.GetAccessScopeAsync(), new IndexRunQuery
                {
                    ProjectId = projectId, Status = status, Trigger = trigger, From = from, To = to, File = file, FullRebuild = fullRebuild,
                    Offset = offset ?? 0, Limit = limit ?? 50,
                }, http.RequestAborted)))
            .WithSummary("Indexing runs of readable projects with phase timings, filterable by project, status, trigger, date range and file.")
            .Produces<IndexRunPage>();
        api.MapGet("/indexing/runs/{runId:guid}", async (HttpContext http, IndexingLogService logs, Guid runId) =>
                Results.Ok(await logs.GetRunAsync(await http.GetAccessScopeAsync(), runId, http.RequestAborted)))
            .WithSummary("One indexing run: metrics, timings, live progress and diagnostic counts.").Produces<IndexRunDetail>();
        api.MapGet("/indexing/runs/{runId:guid}/file-limits", async (HttpContext http, FileLimitService limits, Guid runId) =>
                Results.Ok(await limits.GetForRunAsync(await http.GetAccessScopeAsync(), runId, http.RequestAborted)))
            .WithSummary("Files a run skipped or indexed with a limit, by reason, with the maximum file size of each folder and the limit that would include a skipped file.")
            .Produces<FileLimitReport>();
        api.MapGet("/indexing/runs/{runId:guid}/log", async (HttpContext http, IndexingLogService logs, Guid runId, string? level, string? stage, string? file,
                string? q, bool? descending, int? offset, int? limit) =>
                Results.Ok(await logs.GetLogAsync(await http.GetAccessScopeAsync(), runId, new IndexLogQuery
                {
                    Level = level, Stage = stage, File = file, Text = q, Descending = descending ?? false, Offset = offset ?? 0, Limit = limit ?? 200,
                }, http.RequestAborted)))
            .WithSummary("Chronological, searchable log of an indexing run (Debug/Information/Warning/Error; filter by level, stage, file and text).")
            .Produces<IndexLogPage>();
        api.MapGet("/indexing/runs/{runId:guid}/log/export", async (HttpContext http, IndexingLogService logs, Guid runId, string? format, string? level, string? stage,
                string? file, string? q) =>
            {
                var (content, contentType, fileName) = await logs.ExportAsync(await http.GetAccessScopeAsync(), runId, format,
                    new IndexLogQuery { Level = level, Stage = stage, File = file, Text = q }, http.RequestAborted);
                return Results.File(System.Text.Encoding.UTF8.GetBytes(content), contentType, fileName);
            })
            .Audited("indexing.log-exported").WithSummary("Export the log of an indexing run as JSON or CSV (server paths redacted).")
            .Produces<string>(StatusCodes.Status200OK, "application/json", "text/csv");
        api.MapPost("/indexing/runs/{runId:guid}/retry-failed", async (HttpContext http, IndexingLogService logs, Guid runId, bool? fullRebuild) =>
            {
                var result = await logs.RetryFailedAsync(await http.GetAccessScopeAsync(), runId, fullRebuild ?? false, http.RequestAborted);
                return Results.Accepted(ApiEndpoints.IndexRunLocation(result.Run.Id), result);
            })
            .Audited("indexing.run-queued").WithSummary("Queue a run that retries the failed files of a run (project managers).")
            .Produces<RetryFailedResult>(StatusCodes.Status202Accepted).ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static void MapAdministration(RouteGroupBuilder admin)
    {
        admin.MapGet("/settings", async (IMonitoringSettingsStore settings, HttpContext http) => Results.Ok(await settings.GetAsync(http.RequestAborted)))
            .WithSummary("Monitoring settings (sampling, retention, alert thresholds).").Produces<MonitoringSettings>();
        admin.MapPut("/settings", async (HttpContext http, IMonitoringSettingsStore settings, MonitoringSettings value) =>
            {
                var scope = await http.GetAccessScopeAsync();
                await settings.SaveAsync(value, scope.DisplayName, scope.UserId, http.RequestAborted);
                return Results.Ok(value);
            })
            .Audited("monitoring-settings.updated", "monitoring").WithSummary("Replace the monitoring settings (validated, audited).").Produces<MonitoringSettings>();

        admin.MapGet("/dashboard", async (HttpContext http, OperationsService operations) =>
                Results.Ok(await operations.GetDashboardAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Operations dashboard: projects, knowledge, index health, API/MCP activity, resources, storage and open notifications.")
            .Produces<OperationsDashboard>();
        admin.MapGet("/resource-indicator", async (HttpContext http, OperationsService operations) =>
                Results.Ok(await operations.GetIndicatorAsync(http.RequestAborted)))
            .WithSummary("Compact live resource indicator (CPU, RAM, GPU when available) for the navigation bar.").Produces<ResourceIndicator>();
        admin.MapGet("/resources", (OperationsService operations) =>
                operations.Current() is { } snapshot ? Results.Ok(snapshot) : Results.Problem("Monitoring is disabled by configuration.", statusCode: StatusCodes.Status404NotFound))
            .WithSummary("Current host, process, container, GPU, disk, network and sensor resources.").Produces<ResourceSnapshot>();
        admin.MapGet("/resources/gpus", (OperationsService operations, IGpuUtilizationSource gpus, int? window) =>
            {
                if (operations.Current() is null) return Results.Problem("Monitoring is disabled by configuration.", statusCode: StatusCodes.Status404NotFound);
                var seconds = Math.Clamp(window ?? 60, 1, 900);
                var current = gpus.Current;
                return Results.Ok(new GpuDeviceReport(current.SampledAt, current.Status, current.Devices, seconds, gpus.AverageUtilization(TimeSpan.FromSeconds(seconds)),
                    GpuDeviceHistory.Keys(current.Devices)));
            })
            .WithSummary("Every GPU and NPU of the host, of any vendor (kind, vendor, driver, utilization per engine, memory, temperature, power), with each device's average utilization over the window (1-900 s, default 60).")
            .Produces<GpuDeviceReport>().ProducesProblem(StatusCodes.Status404NotFound);
        admin.MapGet("/resources/limits", async (HttpContext http, ResourceLimitStatusService limits) => Results.Ok(await limits.GetAsync(http.RequestAborted)))
            .WithSummary("The CPU, GPU and NPU resource limits and what they do now: the effective limit per feature, every GPU and NPU with its general limit, measured utilization, ContextIndex's own share and the time work waited for the limit, the NPU option and what each kind of model can do with the NPU, the models with custom settings, and the limits above the recommended 80 %.")
            .WithDescription("A GPU limit is the share of time ContextIndex's own work may keep a device busy: ContextIndex pauses between embedding batches and chat tokens to stay below it. Other applications' GPU use is not limited. The most specific limit wins: project, model, feature, device, system default. The limits are changed with PUT /api/v1/admin/settings (general, feature and model settings) and PUT /api/v1/manage/projects/{id} (project limits).")
            .Produces<ResourceLimitReport>();
        admin.MapGet("/resources/live", (ResourceMonitor monitor, int? seconds) =>
                Results.Ok(monitor.Recent(TimeSpan.FromSeconds(Math.Clamp(seconds ?? 300, 1, 900)))))
            .WithSummary("The samples kept in memory (default the last 5 minutes, at most 15; one per sampling interval, oldest first).")
            .Produces<IReadOnlyList<ResourceSnapshot>>();
        admin.MapGet("/resources/history", async (HttpContext http, ResourceHistoryService history, [FromQuery] string[]? metric, string? range, DateTimeOffset? from,
                DateTimeOffset? to, string? instance) =>
                Results.Ok(await history.GetAsync(metric, range, from, to, instance, http.RequestAborted)))
            .WithSummary("Resource time series: raw samples up to 1 h (in memory), minute buckets up to 2 days, hourly rollups up to 60 days, daily rollups beyond (range 1h/24h/7d/30d/90d/1y or from/to).")
            .Produces<ResourceHistory>();
        admin.MapGet("/storage", async (HttpContext http, StorageEstimateService estimate) => Results.Ok(await estimate.GetAsync(http.RequestAborted)))
            .WithSummary("Rows per day, row size estimate and retention of every kind of stored history (storage cost of retention choices).")
            .Produces<StorageEstimate>();

        admin.MapGet("/requests", async (HttpContext http, RequestAnalyticsService requests, [FromQuery] string[]? channel, string? range, DateTimeOffset? from,
                DateTimeOffset? to, string? groupBy, string? projectId, string? userId, string? apiKeyId, string? clientId, string? authMethod, string? instance,
                string? operation, string? transport, int? maxGroups) =>
            {
                await requests.FlushPendingAsync(http.RequestAborted);
                return Results.Ok(await requests.GetAsync(Query(channel, range, from, to, groupBy, projectId, userId, apiKeyId, clientId, authMethod, instance,
                    operation, transport, maxGroups), http.RequestAborted));
            })
            .WithSummary("HTTP API (and MCP) request analytics: totals, rate, status codes, latency percentiles, payload sizes, rate limits and auth failures, grouped by a dimension.")
            .Produces<RequestAnalytics>();
        admin.MapGet("/requests/export", async (HttpContext http, RequestAnalyticsService requests, [FromQuery] string[]? channel, string? range, DateTimeOffset? from,
                DateTimeOffset? to, string? groupBy, string? projectId, string? userId, string? apiKeyId, string? clientId, string? authMethod, string? instance,
                string? operation, string? transport, string? format) =>
            {
                await requests.FlushPendingAsync(http.RequestAborted);
                var analytics = await requests.GetAsync(Query(channel, range, from, to, groupBy, projectId, userId, apiKeyId, clientId, authMethod, instance,
                    operation, transport, 1000), http.RequestAborted);
                var name = $"contextindex-requests-{analytics.GroupBy}-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}";
                return (format ?? "csv").Trim().ToLowerInvariant() switch
                {
                    "csv" => Results.File(System.Text.Encoding.UTF8.GetBytes(RequestAnalyticsService.ToCsv(analytics)), "text/csv; charset=utf-8", name + ".csv"),
                    "json" => Results.File(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(analytics, ExportJson), "application/json; charset=utf-8", name + ".json"),
                    _ => Results.Problem("format must be csv or json.", statusCode: StatusCodes.Status400BadRequest),
                };
            })
            .Audited("monitoring.requests-exported").WithSummary("Export aggregated request analytics as CSV or JSON (aggregates only, no individual requests).")
            .Produces<string>(StatusCodes.Status200OK, "text/csv", "application/json");
        admin.MapGet("/mcp", async (HttpContext http, RequestAnalyticsService requests, string? range, DateTimeOffset? from, DateTimeOffset? to, string? groupBy,
                string? projectId, string? userId, string? apiKeyId, string? clientId, string? transport, int? maxGroups) =>
            {
                await requests.FlushPendingAsync(http.RequestAborted);
                return Results.Ok(await requests.GetMcpAsync(Query(null, range, from, to, groupBy, projectId, userId, apiKeyId, clientId, null, null, null, transport,
                    maxGroups), http.RequestAborted));
            })
            .WithSummary("MCP analytics: tool calls per tool, transport (HTTP/stdio), client, user and project; endpoint auth failures and active sessions.")
            .Produces<McpAnalytics>();

        admin.MapGet("/indexing", async (HttpContext http, IndexingAnalyticsService analytics, int? history) =>
                Results.Ok(await analytics.GetManyAsync(await http.GetAccessScopeAsync(), null, history ?? 10, http.RequestAborted)))
            .WithSummary("Indexing statistics and performance of every project.").Produces<IReadOnlyList<ProjectIndexingAnalytics>>();
        admin.MapGet("/search-quality", async (HttpContext http, SearchQualityService quality, int? days, DateTimeOffset? from, DateTimeOffset? to) =>
                Results.Ok(from is { } start && to is { } end
                    ? await quality.GetAsync(await http.GetAccessScopeAsync(), start, end, http.RequestAborted)
                    : await quality.GetAsync(await http.GetAccessScopeAsync(), days ?? 7, http.RequestAborted)))
            .WithSummary("Search quality signals (last days, or from/to): zero-result, low-confidence and degraded searches, latency by mode, index freshness and reference query results.")
            .Produces<SearchQualityReport>();
        admin.MapGet("/reference-queries", async (HttpContext http, SearchQualityService quality) =>
                Results.Ok(await quality.ListReferenceQueriesAsync(http.RequestAborted)))
            .WithSummary("Reference queries of the search quality check.").Produces<IReadOnlyList<ReferenceQueryResult>>();
        admin.MapGet("/reference-queries/{id:long}", async (HttpContext http, SearchQualityService quality, long id) =>
                (await quality.ListReferenceQueriesAsync(http.RequestAborted)).FirstOrDefault(q => q.Id == id) is { } query
                    ? Results.Ok(query) : throw new Core.Security.NotFoundException("Reference query not found."))
            .WithSummary("One reference query with its last evaluation; the Location of a created reference query.").Produces<ReferenceQueryResult>();
        admin.MapPost("/reference-queries", async (HttpContext http, SearchQualityService quality, IAuditLog audit, ReferenceQueryRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var created = await quality.AddReferenceQueryAsync(scope, request, http.RequestAborted);
                await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "reference-query.created", Target = created.Id.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                    http.RequestAborted);
                return Results.Created($"/api/v1/admin/monitoring/reference-queries/{created.Id}", created);
            })
            .Audited("reference-query.created").WithSummary("Add a reference query (query, expected document path, optional project and mode).").Produces<ReferenceQueryResult>(StatusCodes.Status201Created);
        admin.MapDelete("/reference-queries/{id:long}", async (HttpContext http, SearchQualityService quality, IAuditLog audit, long id) =>
            {
                if (!await quality.DeleteReferenceQueryAsync(id, http.RequestAborted)) return Results.Problem("Reference query not found.", statusCode: StatusCodes.Status404NotFound);
                var scope = await http.GetAccessScopeAsync();
                await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "reference-query.deleted", Target = id.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                    http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("reference-query.deleted").WithSummary("Delete a reference query.").Produces(StatusCodes.Status204NoContent);
        admin.MapPost("/reference-queries/evaluate", async (HttpContext http, SearchQualityService quality) =>
                Results.Ok(await quality.EvaluateAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("reference-query.evaluated").WithSummary("Run every reference query against the live index (top 10) and store rank and latency.").Produces<ReferenceEvaluationSummary>();

        admin.MapGet("/models", async (HttpContext http, ModelPerformanceService models, bool? check) =>
                Results.Ok(await models.GetAsync(check ?? false, http.RequestAborted)))
            .WithSummary("Embedding model performance: dimensions, throughput, query latency, memory, coverage and reindex requirements (check=true tests availability).")
            .Produces<ModelPerformanceReport>();
        admin.MapGet("/budgets", async (HttpContext http, BudgetService budgets) => Results.Ok(await budgets.GetAsync(http.RequestAborted)))
            .WithSummary("Usage and resource budgets in effect (indexing concurrency and CPU/memory budgets, embedding workers, rate limits, response sizes).")
            .Produces<BudgetReport>();
        admin.MapGet("/diagnostics-package", async (HttpContext http, DiagnosticsPackageService package, IAuditLog audit, string? format) =>
            {
                var scope = await http.GetAccessScopeAsync();
                // Report labels in the request's UI language (culture cookie) when the web host provides translations.
                var text = http.RequestServices.GetService<IDiagnosticsReportLocalizer>()?.Create();
                var (content, contentType, fileName) = await package.BuildAsync(scope, format, text, http.RequestAborted);
                await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "diagnostics.exported", Target = fileName }, http.RequestAborted);
                // The HTML report is self-contained; the sandbox keeps it inert if it is opened in place.
                if (contentType.StartsWith("text/html", StringComparison.Ordinal)) http.Response.Headers.ContentSecurityPolicy = DiagnosticsHtmlReport.ContentSecurityPolicy + "; sandbox";
                return Results.File(content, contentType, fileName);
            })
            .Audited("diagnostics.exported").WithSummary("Download a sanitized diagnostics package: format=zip (default: diagnostics.json and CSV files), html (a self-contained report) or pdf (the same report). Identical redaction in every format.")
            .Produces<byte[]>(StatusCodes.Status200OK, "application/zip", "text/html", "application/pdf");
        admin.MapPost("/alerts/evaluate", async (HttpContext http, IServiceProvider services) =>
            {
                var evaluator = services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<AlertEvaluator>().FirstOrDefault();
                if (evaluator is null) return Results.Problem("Alerts are disabled by configuration.", statusCode: StatusCodes.Status409Conflict);
                await evaluator.EvaluateOnceAsync(http.RequestAborted);
                return Results.Ok(await services.GetRequiredService<NotificationService>().ListAsync(await http.GetAccessScopeAsync(), false, null, 100, http.RequestAborted));
            })
            .Audited("monitoring.alerts-evaluated").WithSummary("Evaluate the alert thresholds now and return the open notifications.").Produces<NotificationList>().ProducesProblem(StatusCodes.Status409Conflict);
        admin.MapPost("/retention/run", async (HttpContext http, MonitoringMaintenance maintenance, IAuditLog audit) =>
            {
                var result = await maintenance.RunAsync(http.RequestAborted);
                var scope = await http.GetAccessScopeAsync();
                await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "monitoring.retention-completed", Target = "monitoring" }, http.RequestAborted);
                return Results.Ok(result);
            })
            .Audited("monitoring.retention-completed").WithSummary("Apply the monitoring retention now (otherwise daily).").Produces<MonitoringCleanupResult>();
    }

    private static readonly System.Text.Json.JsonSerializerOptions ExportJson = new(System.Text.Json.JsonSerializerDefaults.Web) { WriteIndented = true };

    private static RequestQuery Query(string[]? channel, string? range, DateTimeOffset? from, DateTimeOffset? to, string? groupBy, string? projectId, string? userId,
        string? apiKeyId, string? clientId, string? authMethod, string? instance, string? operation, string? transport, int? maxGroups) => new()
    {
        Channels = channel, Range = range, From = from, To = to, GroupBy = groupBy, ProjectId = Blank(projectId), UserId = Blank(userId), ApiKeyId = Blank(apiKeyId),
        ClientId = Blank(clientId), AuthMethod = Blank(authMethod), Instance = Blank(instance), Operation = Blank(operation), Transport = Blank(transport),
        MaxGroups = maxGroups ?? 100,
    };

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
