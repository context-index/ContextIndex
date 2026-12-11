// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Api;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Logging;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Monitoring.Observability;

namespace ContextIndex.Web.Observability;

/// <summary>Settings and their state as Administration → Observability shows them (header values are never returned).</summary>
public sealed record ObservabilityView(ObservabilitySettings Settings, TelemetryExportStatus Export, LogStoreStatus Logs, bool SavedInDashboard,
    string? EnvironmentEndpoint, string DefaultLogFolder);

/// <summary>A save: the settings, and new headers (null: keep, "": remove, text: replace).</summary>
public sealed record ObservabilitySaveRequest(ObservabilitySettings Settings, string? Headers);

public sealed record LogDeleteRequest(string Stream, DateOnly? OlderThan, string Confirmation);

/// <summary>
/// Administrator operations of the observability settings for the UI and the HTTP API (one place, so both audit the same way): view,
/// save (audited by the store), test connection (audited as <c>observability.connection-tested</c>).
/// </summary>
public sealed class ObservabilityAdministration(ObservabilitySettingsStore store, TelemetryExportManager export, LogStore logs, IAuditLog audit)
{
    public async Task<ObservabilityView> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        Require(scope);
        var settings = await store.GetAsync(cancellationToken);
        return new ObservabilityView(settings, export.Status, logs.Status, store.SavedInDashboard,
            store.Configuration.OtlpEndpoint is { } endpoint && ObservabilitySettings.EndpointError(endpoint) is null ? endpoint : null, logs.DefaultFolder);
    }

    public async Task SaveAsync(AccessScope scope, ObservabilitySaveRequest request, CancellationToken cancellationToken)
    {
        Require(scope);
        await store.SaveAsync(request.Settings, request.Headers, scope.DisplayName, scope.UserId, cancellationToken);
        // The export and the log store apply the settings in the background; wait briefly so the status shown next is current.
        await export.ApplyAsync(store.Snapshot, cancellationToken);
        await logs.ConfigureAsync(store.Snapshot.LocalLogs);
    }

    public async Task<TelemetryConnectionTest> TestAsync(AccessScope scope, ObservabilityViewTestRequest request, CancellationToken cancellationToken)
    {
        Require(scope);
        TelemetryConnectionTest result;
        try
        {
            result = await export.TestConnectionAsync(request.Settings, request.Headers, cancellationToken);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            await WriteAsync(scope, "observability.connection-tested", request.Settings.Endpoint ?? "(environment)", "failed: " + ex.Message, false, cancellationToken);
            throw;
        }
        await WriteAsync(scope, "observability.connection-tested", result.Endpoint,
            $"protocol={result.Protocol}; " + string.Join("; ", result.Signals.Select(s => s.Signal + "=" + (s.Success ? "ok" : "failed"))) +
            (string.IsNullOrWhiteSpace(request.Headers) ? "" : "; with new headers (values masked)"), result.Success, cancellationToken);
        return result;
    }

    private async Task WriteAsync(AccessScope scope, string action, string target, string details, bool success, CancellationToken cancellationToken) =>
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = target, Success = success,
            Details = Limit(details),
        }, cancellationToken);

    private static string Limit(string text) => text.Length > 2000 ? text[..2000] : text;

    private static void Require(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException("Administrator access is required.");
    }
}

public sealed record ObservabilityViewTestRequest(ObservabilitySettings Settings, string? Headers);

/// <summary>HTTP API of Administration → Observability and Administration → Logs (administrators with a browser session).</summary>
public static class ObservabilityEndpoints
{
    public static IEndpointRouteBuilder MapObservabilityApi(this IEndpointRouteBuilder app)
    {
        var observability = Group(app, "/api/v1/admin/observability", "Observability");
        observability.MapGet("/", async (HttpContext http, ObservabilityAdministration admin) =>
                Results.Ok(await admin.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Telemetry export and log store settings with their state (header values are never returned).").Produces<ObservabilityView>();
        observability.MapPut("/", async (HttpContext http, ObservabilityAdministration admin, ObservabilitySettingsStore store, ObservabilitySaveRequest request,
                bool? confirmShortInterval, bool? confirmAutoDelete) =>
            {
                // The second confirmations of the page: an export interval below 5 seconds, and turning on automatic deletion of log files.
                if (request.Settings is { } next)
                {
                    var previous = await store.GetAsync(http.RequestAborted);
                    var refused = new Dictionary<string, string[]>();
                    if (next.ExportIntervalSeconds < ObservabilitySettingsStore.ShortIntervalSeconds && next.ExportIntervalSeconds != previous.ExportIntervalSeconds
                        && confirmShortInterval != true)
                        refused["exportIntervalSeconds"] = [$"An export interval below {ObservabilitySettingsStore.ShortIntervalSeconds} seconds needs the confirmation confirmShortInterval=true."];
                    if (ObservabilitySettings.EnablesAutoDelete(previous, next) && confirmAutoDelete != true)
                        refused["localLogs"] = ["Turning on automatic deletion of log files needs the confirmation confirmAutoDelete=true."];
                    if (refused.Count > 0) return Results.ValidationProblem(refused, detail: refused.First().Value[0]);
                }
                try
                {
                    await admin.SaveAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted);
                    return Results.Ok(await admin.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted));
                }
                catch (ObservabilityValidationException ex)
                {
                    return Results.ValidationProblem(ex.Errors.ToDictionary(e => e.Key, e => new[] { e.Value }));
                }
            })
            .WithSummary("Save the settings; they apply at once (audited, header values masked). headers: null keeps, \"\" removes, name=value pairs replace.")
            .WithDescription("Like the page's second confirmations: an export interval below 5 seconds needs confirmShortInterval=true, turning on automatic " +
                             "deletion of log files (retention or delete-oldest at a size cap) needs confirmAutoDelete=true; without them: 400.")
            .Produces<ObservabilityView>().ProducesValidationProblem().Audited("observability.settings-updated", "observability");
        observability.MapPost("/test", async (HttpContext http, ObservabilityAdministration admin, ObservabilityViewTestRequest request) =>
            {
                try { return Results.Ok(await admin.TestAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)); }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["endpoint"] = [ex.Message] });
                }
            })
            .WithSummary("Send a test signal per selected signal to the endpoint of the given settings and report success or the error (audited).")
            .Produces<TelemetryConnectionTest>().ProducesValidationProblem().Audited("observability.connection-tested", "observability");

        observability.MapGet("/exported-signals", async (HttpContext http, ExportedSignalsService signals) =>
                Results.Ok(await signals.GetAsync(await http.GetAccessScopeAsync(), "api", http.RequestAborted)))
            .WithSummary("What the telemetry export sends: the state of metrics, traces, logs and the security log, every registered metric by group " +
                         "(name, meter, type, unit, exported or not) and what is never exported.")
            .Produces<ExportedSignals>();

        var logs = Group(app, "/api/v1/admin/logs", "Logs");
        logs.MapGet("/", async (HttpContext http, LogStoreService service, string? stream, string? text, string? minLevel, DateTimeOffset? from, DateTimeOffset? to, string? category, string? traceId, string? requestId, string? userId, string? projectId, string? channel, string? cursor, int? pageSize) =>
                Results.Ok(service.Query(await http.GetAccessScopeAsync(), new LogFilter(stream, text, minLevel, from, to, category, traceId, requestId, userId, projectId, channel).ToQuery(), cursor, pageSize ?? 100)))
            .WithSummary("Search the stored log entries, newest first (next: the cursor of the following page).").Produces<LogPage>();
        logs.MapGet("/newer", async (HttpContext http, LogStoreService service, string? stream, string? text, string? minLevel, DateTimeOffset? from, DateTimeOffset? to, string? category, string? traceId, string? requestId, string? userId, string? projectId, string? channel, string? after) =>
            {
                service.Status(await http.GetAccessScopeAsync());
                var (entries, latest) = service.Reader.Newer(new LogFilter(stream, text, minLevel, from, to, category, traceId, requestId, userId, projectId, channel).ToQuery(), after);
                return Results.Ok(new LogTail(entries, latest));
            })
            .WithSummary("Live tail: entries after the cursor 'after' (newest first) and the cursor of the newest entry.").Produces<LogTail>();
        logs.MapGet("/status", async (HttpContext http, LogStoreService service) => Results.Ok(service.Status(await http.GetAccessScopeAsync())))
            .WithSummary("Folder, sizes, files, oldest day, free space and warnings of the log store.").Produces<LogStoreStatus>();
        logs.MapGet("/folder-check", async (HttpContext http, LogStoreService service, string? folder) =>
                Results.Ok(service.CheckFolder(await http.GetAccessScopeAsync(), folder)))
            .WithSummary("Whether a folder (local, mapped drive or UNC share) is writable, and its free space.").Produces<LogFolderCheck>();
        logs.MapGet("/export", async (HttpContext http, LogStoreService service, string? stream, string? text, string? minLevel, DateTimeOffset? from, DateTimeOffset? to, string? category, string? traceId, string? requestId, string? userId, string? projectId, string? channel, string? format) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var csv = string.Equals(format, LogExportFormats.Csv, StringComparison.OrdinalIgnoreCase);
                http.Response.ContentType = csv ? "text/csv; charset=utf-8" : "application/x-ndjson; charset=utf-8";
                http.Response.Headers.ContentDisposition = $"attachment; filename=\"contextindex-{(LogStreams.IsValid(stream) ? stream : "app")}-logs-{DateTime.UtcNow:yyyyMMdd-HHmm}.{(csv ? "csv" : "jsonl")}\"";
                await service.ExportAsync(scope, new LogFilter(stream, text, minLevel, from, to, category, traceId, requestId, userId, projectId, channel).ToQuery(), csv ? LogExportFormats.Csv : LogExportFormats.JsonLines, http.Response.Body, http.RequestAborted);
                return Results.Empty;
            })
            .WithSummary("Download the filtered entries as JSON Lines (format=jsonl) or CSV for spreadsheets (format=csv); audited.")
            .Produces(StatusCodes.Status200OK, contentType: "application/x-ndjson", additionalContentTypes: ["text/csv"]).Audited("logs.exported", "logs");
        logs.MapGet("/files", async (HttpContext http, LogStoreService service, string? stream, DateOnly? from, DateOnly? to) =>
            {
                var scope = await http.GetAccessScopeAsync();
                var name = LogStreams.IsValid(stream) ? stream! : LogStreams.Application;
                http.Response.ContentType = "application/zip";
                http.Response.Headers.ContentDisposition = $"attachment; filename=\"contextindex-{name}-log-files-{DateTime.UtcNow:yyyyMMdd-HHmm}.zip\"";
                using var buffer = new MemoryStream();
                await service.DownloadFilesAsync(scope, name, from, to, buffer, http.RequestAborted);
                buffer.Position = 0;
                await buffer.CopyToAsync(http.Response.Body, http.RequestAborted);
                return Results.Empty;
            })
            .WithSummary("Download the whole log files of a stream and day range as ZIP; audited.")
            .Produces(StatusCodes.Status200OK, contentType: "application/zip").Audited("logs.downloaded", "logs");
        logs.MapPost("/email", async (HttpContext http, LogStoreService service, LogMailRequest request) =>
                Results.Ok(await service.EmailAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .WithSummary("Send filtered entries or whole files by e-mail as a ZIP (SMTP of Administration → Notifications, at most 10 MB); audited.")
            .Produces<LogMailResult>().Audited("logs.emailed", "logs");
        logs.MapPost("/delete", async (HttpContext http, LogStoreService service, LogDeleteRequest request) =>
            {
                try
                {
                    return Results.Ok(await service.DeleteAsync(await http.GetAccessScopeAsync(), request.Stream, request.OlderThan, request.Confirmation, http.RequestAborted));
                }
                catch (ArgumentException ex)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["confirmation"] = [ex.Message] });
                }
            })
            .WithSummary("Delete log files (all, or days before olderThan) after the typed confirmation \"DELETE\"; recorded in the audit log.")
            .Produces<LogDeletionResult>().ProducesValidationProblem().Audited("logs.deleted", "logs");
        logs.MapGet("/security/verify", async (HttpContext http, LogStoreService service) =>
            {
                var scope = await http.GetAccessScopeAsync();
                service.Status(scope);
                await service.Store.FlushAsync();
                return Results.Ok(SecurityChain.Verify(service.Store.Status.Folder));
            })
            .WithSummary("Verify the hash chain of the security log (breaks name the file and line).").Produces<SecurityChainReport>();
        return app;
    }

    private static RouteGroupBuilder Group(IEndpointRouteBuilder app, string prefix, string tag) =>
        app.MapGroup(prefix).RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>().AddEndpointFilter<DomainExceptionFilter>()
            .AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api").WithTags(tag).WithProblemResponses();
}

/// <summary>Query string filters of the log endpoints.</summary>
public sealed record LogFilter(string? Stream, string? Text, string? MinLevel, DateTimeOffset? From, DateTimeOffset? To, string? Category, string? TraceId,
    string? RequestId, string? UserId, string? ProjectId, string? Channel)
{
    public LogQuery ToQuery() => new()
    {
        Stream = LogStreams.IsValid(Stream) ? Stream! : LogStreams.Application, Text = Text, MinLevel = ObservabilityLogLevels.IsValid(MinLevel) ? MinLevel : null,
        From = From, To = To, Category = Category, TraceId = TraceId, RequestId = RequestId, UserId = UserId, ProjectId = ProjectId, Channel = Channel,
    };
}

/// <summary>Entries after a cursor (live tail) and the cursor of the newest entry.</summary>
public sealed record LogTail(IReadOnlyList<LogEntry> Entries, string? Latest);
