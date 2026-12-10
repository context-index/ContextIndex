// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Auditing;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// Monitoring, logs, observability and the audit log. Monitoring and logs read and change the running server (its samples, its log store), so
/// they are remote; the audit log works in both modes (local: the database directly; the export is audited either way).
/// </summary>
public static class MonitoringCommands
{
    private static readonly CliOption[] Range =
    [
        CliOption.Text("range", "range", "1h, 24h (default), 7d or 30d."), CliOption.Text("from", "time", "From (ISO 8601)."), CliOption.Text("to", "time", "To (ISO 8601)."),
    ];

    private static readonly CliOption[] RequestFilter =
    [
        .. Range, CliOption.Text("channel", "channel", "api or mcp (repeatable).", repeatable: true), CliOption.Text("group-by", "group", "operation, project, caller, status, ..."),
        CliOption.Text("project", "id", "One project."), CliOption.Text("user", "id", "One user."), CliOption.Text("api-key", "id", "One API key."),
        CliOption.Text("operation", "name", "One operation."),
    ];

    private static (string, object?)[] Requests(CliContext c) =>
    [
        ("channel", c.Values("channel")), ("range", c.Value("range")), ("from", c.Value("from")), ("to", c.Value("to")), ("groupBy", c.Value("group-by")),
        ("projectId", c.Value("project")), ("userId", c.Value("user")), ("apiKeyId", c.Value("api-key")), ("operation", c.Value("operation")),
    ];

    private static readonly CliOption[] LogFilter =
    [
        CliOption.Text("stream", "stream", "application (default) or security."), CliOption.Text("text", "text", "Entries containing this text."),
        CliOption.Text("level", "level", "Minimum level: Trace, Debug, Information, Warning, Error, Critical."), CliOption.Text("from", "time", "From (ISO 8601)."),
        CliOption.Text("to", "time", "To (ISO 8601)."), CliOption.Text("category", "name", "A logger category."), CliOption.Text("trace", "id", "A trace id."),
        CliOption.Text("request", "id", "A request id."), CliOption.Text("user", "id", "A user id."), CliOption.Text("project", "id", "A project."),
        CliOption.Text("channel", "channel", "ui, api, mcp, cli, system or agent."),
    ];

    private static (string, object?)[] Logs(CliContext c) =>
    [
        ("stream", c.Value("stream")), ("text", c.Value("text")), ("minLevel", c.Value("level")), ("from", c.Value("from")), ("to", c.Value("to")),
        ("category", c.Value("category")), ("traceId", c.Value("trace")), ("requestId", c.Value("request")), ("userId", c.Value("user")),
        ("projectId", c.Value("project")), ("channel", c.Value("channel")),
    ];

    private static readonly CliOption[] AuditFilter =
    [
        CliOption.Text("actor", "text", "Part of the actor (or a user id)."), CliOption.Text("action", "action", "An action of the catalog, or part of a name."),
        CliOption.Text("area", "area", "user, project, chat, ..."), CliOption.Text("channel", "channel", "ui, api, mcp, cli, system or agent."),
        CliOption.Text("target", "text", "Part of the target."), CliOption.Text("from", "time", "From (UTC, ISO 8601)."), CliOption.Text("to", "time", "To (UTC, exclusive)."),
        CliOption.Flag("failures", "Only failures."),
    ];

    public static IEnumerable<CliCommand> All()
    {
        yield return Api.Get("monitoring dashboard", "", "The operations dashboard: projects, index health, API/MCP activity, resources, storage, open alerts.",
            "GET /api/v1/admin/monitoring/dashboard", _ => "api/v1/admin/monitoring/dashboard");
        yield return Api.Get("monitoring resources", "", "Current CPU, memory, disks, GPUs, network and the process (the System monitor).", "GET /api/v1/admin/monitoring/resources",
            _ => "api/v1/admin/monitoring/resources");
        yield return Api.Get("monitoring gpus", "", "Every GPU and NPU of the server (any vendor): kind, vendor, driver, utilization, memory, temperature and the average utilization over a window.",
            "GET /api/v1/admin/monitoring/resources/gpus", c => RemoteApi.Query("api/v1/admin/monitoring/resources/gpus", ("window", c.IntValue("window"))), null,
            [CliOption.Text("window", "n", "Seconds of the average, 1-900 (default 60).")]);
        yield return Api.Get("monitoring limits", "", "The CPU and GPU resource limits per feature and device, with measured use, ContextIndex's share, time waited for the limit and warnings above 80 %.",
            "GET /api/v1/admin/monitoring/resources/limits", _ => "api/v1/admin/monitoring/resources/limits",
            details: "Change the limits with 'settings set --set gpuLimitPercent=70' (system and feature limits, gpuDeviceLimits) and 'projects update <id> --gpu-limit 60'.");
        yield return Api.Get("monitoring resources-live", "", "The samples kept in memory (default the last 5 minutes).", "GET /api/v1/admin/monitoring/resources/live",
            c => RemoteApi.Query("api/v1/admin/monitoring/resources/live", ("seconds", c.IntValue("seconds"))), null, [CliOption.Text("seconds", "n", "1-900 (default 300).")]);
        yield return Api.Get("monitoring resources-history", "", "Resource history (per metric, range, instance).", "GET /api/v1/admin/monitoring/resources/history",
            c => RemoteApi.Query("api/v1/admin/monitoring/resources/history", ("metric", c.Values("metric")), ("range", c.Value("range")), ("from", c.Value("from")),
                ("to", c.Value("to")), ("instance", c.Value("instance"))), null,
            [.. Range, CliOption.Text("metric", "name", "A metric (repeatable).", repeatable: true), CliOption.Text("instance", "id", "One instance.")]);
        yield return Api.Get("monitoring resource-indicator", "", "The compact resource state of the top bar.", "GET /api/v1/admin/monitoring/resource-indicator",
            _ => "api/v1/admin/monitoring/resource-indicator");
        yield return Api.Get("monitoring knowledge-storage", "", "The knowledge storage of the shared database: provider and size (the System monitor).",
            "GET /api/v1/admin/monitoring/knowledge-storage", _ => "api/v1/admin/monitoring/knowledge-storage");
        yield return Api.Get("diagnostics", "", "Administration → Diagnostics: version, uptime, database health and latency, counts, configuration, folders, Git, runs, errors, source policy.",
            "GET /api/v1/admin/diagnostics", _ => "api/v1/admin/diagnostics");
        yield return Api.Get("monitoring storage", "", "Rows per day and retention of every kind of stored history.", "GET /api/v1/admin/monitoring/storage",
            _ => "api/v1/admin/monitoring/storage");
        yield return Api.Get("monitoring requests", "", "API and MCP request analytics (the API analytics page).", "GET /api/v1/admin/monitoring/requests",
            c => RemoteApi.Query("api/v1/admin/monitoring/requests", Requests(c)), null, RequestFilter);
        yield return new("monitoring requests-export", "", "Export the request analytics as CSV or JSON.", CliModes.Remote,
            [.. RequestFilter, CliOption.Text("format", "format", "csv (default) or json."), Api.Output], "GET /api/v1/admin/monitoring/requests/export",
            ["monitoring.requests-exported"],
            c => DownloadAsync(c, RemoteApi.Query("api/v1/admin/monitoring/requests/export", [.. Requests(c), ("format", c.Value("format"))]),
                $"contextindex-requests.{c.Value("format") ?? "csv"}"));
        yield return Api.Get("monitoring mcp", "", "MCP analytics (tools, clients, transports).", "GET /api/v1/admin/monitoring/mcp",
            c => RemoteApi.Query("api/v1/admin/monitoring/mcp", ("range", c.Value("range")), ("from", c.Value("from")), ("to", c.Value("to")),
                ("groupBy", c.Value("group-by")), ("projectId", c.Value("project")), ("userId", c.Value("user"))), null,
            [.. Range, CliOption.Text("group-by", "group", "tool, client, ..."), CliOption.Text("project", "id", "One project."), CliOption.Text("user", "id", "One user.")]);
        yield return Api.Get("monitoring indexing", "", "Indexing statistics and performance of every project.", "GET /api/v1/admin/monitoring/indexing",
            c => RemoteApi.Query("api/v1/admin/monitoring/indexing", ("history", c.IntValue("history"))), null, [CliOption.Text("history", "n", "Runs per project (default 10).")]);
        yield return Api.Get("monitoring project", "<id>", "Indexing analytics of one project (with the live progress).", "GET /api/v1/monitoring/projects/{projectId}/indexing",
            c => $"api/v1/monitoring/projects/{E(c.Argument(0, "project id"))}/indexing");
        yield return Api.Get("monitoring quality", "<id>", "Knowledge quality of one project.", "GET /api/v1/monitoring/projects/{projectId}/quality",
            c => $"api/v1/monitoring/projects/{E(c.Argument(0, "project id"))}/quality");
        yield return Api.Get("monitoring usage", "<id>", "API and MCP usage of one project.", "GET /api/v1/monitoring/projects/{projectId}/usage",
            c => RemoteApi.Query($"api/v1/monitoring/projects/{E(c.Argument(0, "project id"))}/usage", ("range", c.Value("range"))), null, Range);
        yield return Api.Get("monitoring search-quality", "", "Search quality report (reference queries, zero results, latency).", "GET /api/v1/admin/monitoring/search-quality",
            c => RemoteApi.Query("api/v1/admin/monitoring/search-quality", ("days", c.IntValue("days")), ("from", c.Value("from")), ("to", c.Value("to"))), null,
            [CliOption.Text("days", "n", "The last n days."), CliOption.Text("from", "time", "From."), CliOption.Text("to", "time", "To.")]);
        yield return Api.Get("monitoring models", "", "Embedding model performance (--check tests availability).", "GET /api/v1/admin/monitoring/models",
            c => RemoteApi.Query("api/v1/admin/monitoring/models", ("check", c.Has("check") ? true : null)), null, [CliOption.Flag("check", "Test every model's availability.")]);
        yield return Api.Get("monitoring budgets", "", "Usage and resource budgets in effect.", "GET /api/v1/admin/monitoring/budgets", _ => "api/v1/admin/monitoring/budgets");
        yield return Api.Get("monitoring settings show", "", "Monitoring settings: thresholds, alerts, sampling, retention.", "GET /api/v1/admin/monitoring/settings",
            _ => "api/v1/admin/monitoring/settings");
        yield return new("monitoring settings set", "", "Change monitoring thresholds, alerts, sampling or retention (--set name=value or --file).", CliModes.Remote, SetOptions,
            "PUT /api/v1/admin/monitoring/settings", ["monitoring-settings.updated"],
            c => AccountCommands.SetAsync<Modules.Monitoring.MonitoringSettings>(c, "api/v1/admin/monitoring/settings", n => n, "api/v1/admin/monitoring/settings"));
        yield return Api.Send("monitoring retention-run", "", "Delete monitoring data older than the retention periods now.", "POST /api/v1/admin/monitoring/retention/run",
            ["monitoring.retention-completed"], _ => "api/v1/admin/monitoring/retention/run", confirm: _ => "Delete monitoring data older than the retention periods now?");
        yield return Api.Send("monitoring alerts-evaluate", "", "Evaluate the alert rules now (may raise or resolve notifications).", "POST /api/v1/admin/monitoring/alerts/evaluate",
            ["monitoring.alerts-evaluated"], _ => "api/v1/admin/monitoring/alerts/evaluate");
        yield return new("monitoring diagnostics-package", "", "Download the diagnostics package (zip, html or pdf).", CliModes.Remote,
            [CliOption.Text("format", "format", "zip (default), html or pdf."), Api.Output], "GET /api/v1/admin/monitoring/diagnostics-package", ["diagnostics.exported"],
            c => DownloadAsync(c, RemoteApi.Query("api/v1/admin/monitoring/diagnostics-package", ("format", c.Value("format"))),
                $"contextindex-diagnostics.{c.Value("format") ?? "zip"}"));
        yield return Api.Get("monitoring reference-queries", "", "The reference queries of the search quality evaluation.", "GET /api/v1/admin/monitoring/reference-queries",
            _ => "api/v1/admin/monitoring/reference-queries", ["id", "query", "expectedPath", "projectId", "mode"]);
        yield return Api.Send("monitoring reference-add", "<query>", "Add a reference query (the document it should find).", "POST /api/v1/admin/monitoring/reference-queries",
            ["reference-query.created"], _ => "api/v1/admin/monitoring/reference-queries",
            c => new JsonObject
            {
                ["query"] = string.Join(' ', c.Arguments), ["expectedPath"] = c.Value("expected") ?? throw new CliException("--expected <path> is required."),
                ["projectId"] = c.Value("project"), ["mode"] = c.Value("mode"),
            },
            [CliOption.Text("expected", "path", "The path the query should find."), CliOption.Text("project", "id", "The project."), CliOption.Text("mode", "mode", "hybrid, keyword or semantic.")]);
        yield return Api.Send("monitoring reference-delete", "<id>", "Delete a reference query.", "DELETE /api/v1/admin/monitoring/reference-queries/{id}", ["reference-query.deleted"],
            c => $"api/v1/admin/monitoring/reference-queries/{E(c.Argument(0, "reference query id"))}", confirm: c => $"Delete reference query {c.Argument(0, "id")}?");
        yield return Api.Send("monitoring reference-evaluate", "", "Evaluate every reference query now and store the results.", "POST /api/v1/admin/monitoring/reference-queries/evaluate",
            ["reference-query.evaluated"], _ => "api/v1/admin/monitoring/reference-queries/evaluate");

        yield return Api.Get("logs query", "", "Search the application or security log (newest first; --cursor pages).", "GET /api/v1/admin/logs",
            c => RemoteApi.Query("api/v1/admin/logs", [.. Logs(c), ("cursor", c.Value("cursor")), ("pageSize", c.IntValue("limit"))]),
            ["timestamp", "level", "category", "message"], [.. LogFilter, CliOption.Text("cursor", "cursor", "The next page's cursor."), CliOption.Text("limit", "n", "Entries per page.")]);
        yield return new("logs tail", "", "Print new log entries as they arrive (Ctrl+C stops).", CliModes.Remote, LogFilter, "GET /api/v1/admin/logs/newer", [], TailAsync);
        yield return Api.Get("logs status", "", "The log store: folder, files, size, retention, oldest entries.", "GET /api/v1/admin/logs/status", _ => "api/v1/admin/logs/status");
        yield return Api.Get("logs folder-check", "<folder>", "Check that the server can write a log folder.", "GET /api/v1/admin/logs/folder-check",
            c => RemoteApi.Query("api/v1/admin/logs/folder-check", ("folder", c.Argument(0, "folder"))));
        yield return new("logs export", "", "Export log entries as JSON Lines or CSV.", CliModes.Remote,
            [.. LogFilter, CliOption.Text("format", "format", "jsonl (default) or csv."), Api.Output], "GET /api/v1/admin/logs/export", ["logs.exported"],
            c => DownloadAsync(c, RemoteApi.Query("api/v1/admin/logs/export", [.. Logs(c), ("format", c.Value("format"))]), $"contextindex-logs.{c.Value("format") ?? "jsonl"}"));
        yield return new("logs files", "", "Download whole log files of a day range as ZIP.", CliModes.Remote,
            [CliOption.Text("stream", "stream", "application (default) or security."), CliOption.Text("from", "date", "First day (yyyy-MM-dd)."), CliOption.Text("to", "date", "Last day."), Api.Output],
            "GET /api/v1/admin/logs/files", ["logs.downloaded"],
            c => DownloadAsync(c, RemoteApi.Query("api/v1/admin/logs/files", ("stream", c.Value("stream")), ("from", c.Value("from")), ("to", c.Value("to"))), "contextindex-logs.zip"));
        yield return Api.Send("logs email", "", "Send log entries (the filters) or log files (--files-from/--files-to) by e-mail as a ZIP.", "POST /api/v1/admin/logs/email",
            ["logs.emailed"], _ => "api/v1/admin/logs/email",
            c => c.Has("files-from") || c.Has("files-to")
                ? new JsonObject { ["filesStream"] = c.Value("stream") ?? "application", ["filesFrom"] = c.Value("files-from"), ["filesTo"] = c.Value("files-to") }
                : new JsonObject
                {
                    ["query"] = new JsonObject
                    {
                        ["stream"] = c.Value("stream") ?? "application", ["text"] = c.Value("text"), ["minLevel"] = c.Value("level"), ["from"] = c.Value("from"),
                        ["to"] = c.Value("to"), ["category"] = c.Value("category"), ["projectId"] = c.Value("project"),
                    },
                },
            [.. LogFilter, CliOption.Text("files-from", "date", "Send the files from this day."), CliOption.Text("files-to", "date", "Send the files to this day.")]);
        yield return new("logs delete", "", "Delete application or security log files (all, or before a day); typed and double confirmation.", CliModes.Remote,
            [CliOption.Text("stream", "stream", "application (default) or security."), CliOption.Text("older-than", "date", "Only files before this day (yyyy-MM-dd).")],
            "POST /api/v1/admin/logs/delete", ["logs.deleted", "logs.security-deleted"], DeleteLogsAsync, Confirm: true);
        yield return Api.Get("logs verify-security", "", "Verify the hash chain of the security log.", "GET /api/v1/admin/logs/security/verify", _ => "api/v1/admin/logs/security/verify");

        yield return Api.Get("observability show", "", "Telemetry export (OTLP) and log store settings with their state.", "GET /api/v1/admin/observability", _ => "api/v1/admin/observability");
        yield return Api.Get("observability exported", "", "What the telemetry export sends: the signals that are on, every registered metric by group and what is never exported.",
            "GET /api/v1/admin/observability/exported-signals", _ => "api/v1/admin/observability/exported-signals");
        yield return new("observability set", "", "Change telemetry export or log store settings (--set name=value or --file); confirms short intervals and auto-delete.",
            CliModes.Remote, SetOptions, "PUT /api/v1/admin/observability",
            ["observability.settings-updated", "observability.short-interval-confirmed", "logs.auto-delete-enabled"], ObservabilitySetAsync);
        yield return new("observability test", "", "Send a test signal to the saved OTLP endpoint and report the result per signal.", CliModes.Remote, [],
            "POST /api/v1/admin/observability/test", ["observability.connection-tested"], async c =>
            {
                var view = await c.Remote.GetAsync("api/v1/admin/observability");
                c.PrintNode(await c.Remote.PostAsync("api/v1/admin/observability/test", new JsonObject { ["settings"] = view?["settings"]?.DeepClone(), ["headers"] = null }));
                return 0;
            });
        yield return new("observability headers-set", "", "Store the OTLP headers (name=value pairs, e.g. an API key; value: prompt or CONTEXTINDEX_OTLP_HEADERS).", CliModes.Remote, [],
            "PUT /api/v1/admin/observability", ["observability.headers-stored"], c => SaveHeadersAsync(c, c.ReadSecret("OTLP headers (name=value,...): ", "CONTEXTINDEX_OTLP_HEADERS")));
        yield return new("observability headers-remove", "", "Remove the stored OTLP headers.", CliModes.Remote, [], "PUT /api/v1/admin/observability",
            ["observability.headers-removed"], c => { c.Confirm("Remove the stored OTLP headers?"); return SaveHeadersAsync(c, ""); }, Confirm: true);

        yield return new("audit query", "", "The audit log, newest first, with filters.", CliModes.Both,
            [.. AuditFilter, CliOption.Text("offset", "n", "Skip n entries."), CliOption.Text("limit", "n", "At most n entries (default 200, at most 2000).")],
            "GET /api/v1/admin/audit", [], AuditQueryAsync);
        yield return new("audit export", "", "Export the audit log as CSV or JSON (audited).", CliModes.Both,
            [.. AuditFilter, CliOption.Text("format", "format", "csv (default) or json."), Api.Output], "GET /api/v1/admin/audit/export", ["audit.exported"], AuditExportAsync);
    }

    private static async Task<int> TailAsync(CliContext c)
    {
        var latest = (await c.Remote.GetAsync(RemoteApi.Query("api/v1/admin/logs/newer", Logs(c))))?["latest"]?.GetValue<string>();
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        while (!cts.IsCancellationRequested)
        {
            var page = await c.Remote.GetAsync(RemoteApi.Query("api/v1/admin/logs/newer", [.. Logs(c), ("after", latest)]));
            foreach (var entry in page?["entries"]?.AsArray() ?? [])
                c.Out.WriteLine(c.Json ? entry?.ToJsonString() : $"{entry?["timestamp"]} {entry?["level"],-11} {entry?["category"]}: {entry?["message"]}");
            latest = page?["latest"]?.GetValue<string>() ?? latest;
            try { await Task.Delay(TimeSpan.FromSeconds(2), cts.Token); }
            catch (OperationCanceledException) { break; }
        }
        return 0;
    }

    private static async Task<int> DeleteLogsAsync(CliContext c)
    {
        var stream = c.Value("stream") ?? "application";
        var older = c.Value("older-than");
        // Like the page: type DELETE, then confirm once more.
        var typed = ProjectCommands.TypedConfirmation(c, "DELETE");
        c.Confirm($"Delete {(older is null ? "all" : "the")} {stream} log files{(older is null ? "" : " before " + older)}? This cannot be undone.");
        c.PrintNode(await c.Remote.PostAsync("api/v1/admin/logs/delete", new JsonObject { ["stream"] = stream, ["olderThan"] = older, ["confirmation"] = typed }));
        return 0;
    }

    private static async Task<int> ObservabilitySetAsync(CliContext c)
    {
        var view = await c.Remote.GetAsync("api/v1/admin/observability");
        var current = view?["settings"] ?? throw new CliException("The server returned no observability settings.");
        var next = Patch<Modules.Monitoring.Observability.ObservabilitySettings>(c, current);
        var interval = next["exportIntervalSeconds"] is JsonValue v && v.TryGetValue<int>(out var seconds) ? seconds : (int?)null;
        var previousInterval = current["exportIntervalSeconds"]?.GetValue<int>();
        var confirmShort = interval is < 5 && interval != previousInterval;
        if (confirmShort) c.Confirm($"An export interval of {interval} seconds sends a lot of data and costs CPU. Use it?");
        var autoDelete = AutoDeletes(next, "retention") && !AutoDeletes(current, "retention") || AutoDeletes(next, "securityRetention") && !AutoDeletes(current, "securityRetention");
        if (autoDelete) c.Confirm("Log files will be deleted automatically (retention or size cap). Turn it on?");
        foreach (var change in Changes(current, next)) if (!c.Json) c.Line(change);
        var saved = await c.Remote.PutAsync(RemoteApi.Query("api/v1/admin/observability", ("confirmShortInterval", confirmShort ? true : null),
            ("confirmAutoDelete", autoDelete ? true : null)), new JsonObject { ["settings"] = next, ["headers"] = null });
        if (c.Json) c.PrintNode(saved);
        else c.Line("Saved.");
        return 0;
    }

    /// <summary>A retention of the log store deletes files (by age, or the oldest at a size cap).</summary>
    private static bool AutoDeletes(JsonNode settings, string retention)
    {
        var node = CliOutput.Path(settings, "localLogs." + retention);
        if (node is null) return false;
        var days = node["retentionDays"] is JsonValue d && d.TryGetValue<int>(out var value) ? value : 0;
        var cap = node["maxTotalSizeMb"] is JsonValue m && m.TryGetValue<long>(out var size) ? size : 0;
        var action = node["sizeCapAction"]?.GetValue<string>();
        return days > 0 || (cap > 0 && string.Equals(action, "DeleteOldest", StringComparison.OrdinalIgnoreCase));
    }

    private static async Task<int> SaveHeadersAsync(CliContext c, string headers)
    {
        var view = await c.Remote.GetAsync("api/v1/admin/observability");
        await c.Remote.PutAsync("api/v1/admin/observability", new JsonObject { ["settings"] = view?["settings"]?.DeepClone(), ["headers"] = headers });
        c.Line(headers.Length == 0 ? "OTLP headers removed." : "OTLP headers stored (encrypted; only their names are recorded).");
        return 0;
    }

    private static Infrastructure.Auditing.AuditFilter Filter(CliContext c) => new()
    {
        Actor = c.Value("actor"), Action = c.Value("action"), Area = c.Value("area"), Channel = c.Value("channel"), Target = c.Value("target"),
        From = c.Value("from") is { } from ? DateTimeOffset.Parse(from, System.Globalization.CultureInfo.InvariantCulture) : null,
        To = c.Value("to") is { } to ? DateTimeOffset.Parse(to, System.Globalization.CultureInfo.InvariantCulture) : null, FailuresOnly = c.Has("failures"),
    };

    private static (string, object?)[] AuditQuery(CliContext c) =>
    [
        ("actor", c.Value("actor")), ("action", c.Value("action")), ("area", c.Value("area")), ("channel", c.Value("channel")), ("target", c.Value("target")),
        ("from", c.Value("from")), ("to", c.Value("to")), ("failuresOnly", c.Has("failures") ? true : null),
    ];

    private static readonly string[] AuditColumns = ["timestamp", "actor", "channel", "action", "target", "success", "details"];

    private static async Task<int> AuditQueryAsync(CliContext c)
    {
        if (c.IsRemote)
        {
            c.PrintNode(await c.Remote.GetAsync(RemoteApi.Query("api/v1/admin/audit", [.. AuditQuery(c), ("offset", c.IntValue("offset")), ("limit", c.IntValue("limit"))])),
                AuditColumns);
            return 0;
        }
        using var scope = c.CreateScope();
        var (total, items) = await scope.ServiceProvider.GetRequiredService<Infrastructure.Auditing.AuditLogQuery>()
            .SearchAsync(Filter(c), c.IntValue("offset") ?? 0, Math.Clamp(c.IntValue("limit") ?? 200, 1, 2000), default);
        if (!c.Json) c.Error.WriteLine($"{total} matching entr{(total == 1 ? "y" : "ies")}");
        c.PrintNode(JsonSerializer.SerializeToNode(items, CliOutput.Web), AuditColumns);
        return 0;
    }

    private static async Task<int> AuditExportAsync(CliContext c)
    {
        var format = c.Value("format") ?? "csv";
        if (format is not ("csv" or "json")) throw new CliException("--format must be csv or json.");
        if (c.IsRemote)
            return await DownloadAsync(c, RemoteApi.Query("api/v1/admin/audit/export", [.. AuditQuery(c), ("format", format)]), $"contextindex-audit.{format}");
        using var scope = c.CreateScope();
        var query = scope.ServiceProvider.GetRequiredService<Infrastructure.Auditing.AuditLogQuery>();
        var filter = Filter(c);
        var rows = await query.ExportAsync(filter, default);
        // Exporting the audit log is itself audited (with the filter), as on the page and the API.
        await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Action = "audit.exported", Target = "audit", Details = Infrastructure.Auditing.AuditLogQuery.Describe(filter, format, rows.Count),
        });
        var text = format == "json" ? Infrastructure.Auditing.AuditLogQuery.ToJson(rows) : Infrastructure.Auditing.AuditLogQuery.ToCsv(rows);
        if (c.Value("output") is { } output)
        {
            var target = Directory.Exists(output) ? Path.Combine(output, $"contextindex-audit-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.{format}") : Path.GetFullPath(output);
            await File.WriteAllTextAsync(target, text);
            c.Line($"Exported {rows.Count} entr{(rows.Count == 1 ? "y" : "ies")} to {target}");
        }
        else c.Out.Write(text);
        return 0;
    }
}
