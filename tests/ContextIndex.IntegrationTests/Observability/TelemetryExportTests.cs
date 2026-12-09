// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Monitoring.Observability;
using ContextIndex.Web.Observability;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests.Observability;

/// <summary>A web host without OTEL_* configuration (the export is configured by the tests through the settings).</summary>
public sealed class TelemetryExportFactory : WebTestFactory
{
    protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
    {
        ["OTEL_EXPORTER_OTLP_ENDPOINT"] = "",
        ["OTEL_EXPORTER_OTLP_HEADERS"] = "",
    };
}

/// <summary>
/// The OpenTelemetry export end to end against an OTLP receiver in the test process: switched on, re-targeted (HTTP → gRPC) and
/// switched off at runtime through the settings, the test connection, header handling and what never leaves the server.
/// </summary>
[Collection(TelemetryExportCollection.Name)]
public sealed class TelemetryExportTests(TelemetryExportFactory factory) : IClassFixture<TelemetryExportFactory>
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    private async Task<(ObservabilitySettingsStore Store, TelemetryExportManager Manager)> ReadyAsync()
    {
        await factory.EnsureAdminAsync();
        var store = factory.Services.GetRequiredService<ObservabilitySettingsStore>();
        await store.LoadAsync();
        return (store, factory.Services.GetRequiredService<TelemetryExportManager>());
    }

    private static ObservabilitySettings Settings(string endpoint, string protocol, bool logs = true) => new()
    {
        ExportEnabled = true, Endpoint = endpoint, Protocol = protocol, ExportIntervalSeconds = 1, TracesEnabled = true, LogsEnabled = logs,
        LogMinimumLevel = "Information",
    };

    [Fact]
    public async Task Export_is_switched_on_retargeted_and_off_at_runtime()
    {
        await using var receiver = await OtlpTestReceiver.StartAsync();
        var (store, manager) = await ReadyAsync();
        var client = factory.CreateClient();
        Assert.True(await receiver.WaitForAsync(() => !manager.Status.Active, Wait), "starts without an active export");

        // On: OTLP/HTTP with all three signals.
        await store.SaveAsync(Settings(receiver.HttpEndpoint, OtlpProtocols.HttpProtobuf), null, "admin", null);
        Assert.True(await receiver.WaitForAsync(() => manager.Status.Active, Wait));
        Assert.Equal(OtlpConnection.FromSettings, manager.Status.Source);
        await client.GetAsync("/api/v1/projects?query=SECRET-QUERY-TEXT-1234");
        await client.GetAsync("/health");
        factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ContextIndex.Tests.Export").LogWarning("Export test entry {Value}", "visible-value");
        factory.Services.GetRequiredService<ILoggerFactory>().CreateLogger("ContextIndex.Tests.Export")
            .LogWarning("First-run setup token: {SetupToken}", "PLMOK-NIJBU-HVYGC-TFXRD");
        Assert.True(await receiver.WaitForAsync(() => receiver.Contains("metrics", "http.server.request.duration", "http"), Wait), "ASP.NET Core metrics");
        Assert.True(await receiver.WaitForAsync(() => receiver.Contains("metrics", "contextindex.channel", "http"), Wait), "channel label");
        Assert.True(await receiver.WaitForAsync(() => receiver.Contains("traces", "/api/v1/projects", "http"), Wait), "server span with the route");
        Assert.True(await receiver.WaitForAsync(() => receiver.Contains("logs", "Export test entry", "http"), Wait), "log record");
        Assert.True(receiver.Contains("metrics", "contextindex", "http"), "service name");

        // Re-targeted at runtime: OTLP/gRPC.
        await store.SaveAsync(Settings(receiver.GrpcEndpoint, OtlpProtocols.Grpc), null, "admin", null);
        Assert.True(await receiver.WaitForAsync(() => manager.Status.Protocol == OtlpProtocols.Grpc, Wait));
        await client.GetAsync("/api/v1/projects");
        Assert.True(await receiver.WaitForAsync(() => receiver.Contains("metrics", "http.server.request.duration", "grpc"), Wait), "gRPC metrics: " + manager.Status.LastError + " count=" + receiver.Count("metrics", "grpc"));
        Assert.True(await receiver.WaitForAsync(() => receiver.Count("traces", "grpc") > 0, Wait), "gRPC traces");
        Assert.Equal(OtlpProtocols.Grpc, manager.Status.Protocol);

        // Off: nothing more arrives.
        var off = Settings(receiver.GrpcEndpoint, OtlpProtocols.Grpc);
        off.ExportEnabled = false;
        await store.SaveAsync(off, null, "admin", null);
        Assert.True(await receiver.WaitForAsync(() => !manager.Status.Active, Wait));
        await Task.Delay(1500);
        var stoppedAt = DateTimeOffset.UtcNow;
        await client.GetAsync("/api/v1/projects");
        await Task.Delay(3500);
        Assert.Equal(0, receiver.CountSince(stoppedAt));
        Assert.Equal("disabled", manager.Status.InactiveReason);

        // Query strings never leave the server (spans keep the route template only).
        Assert.False(receiver.AnyContains("SECRET-QUERY-TEXT-1234"));
        Assert.False(receiver.AnyContains("PLMOK-NIJBU-HVYGC-TFXRD"), "setup token exported");
    }

    [Fact]
    public async Task Mcp_tool_calls_name_the_tool_on_the_request_span_and_never_an_argument()
    {
        // A listener in the process stands in for the OTLP exporter: the ASP.NET Core request span is what Tempo shows.
        var spans = new System.Collections.Concurrent.ConcurrentBag<System.Diagnostics.Activity>();
        using var listener = new System.Diagnostics.ActivityListener
        {
            ShouldListenTo = source => source.Name == "Microsoft.AspNetCore",
            Sample = (ref System.Diagnostics.ActivityCreationOptions<System.Diagnostics.ActivityContext> _) => System.Diagnostics.ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = spans.Add,
        };
        System.Diagnostics.ActivitySource.AddActivityListener(listener);
        var admin = await factory.EnsureAdminAsync();
        var client = factory.CreateKeyClient(await factory.CreateKeyAsync(admin));
        await WebTestFactory.CallMcpToolAsync(client, "search_knowledge", new { query = "SECRET-MCP-QUERY-5678", mode = "keyword" });
        // The server stops the request span after the response has reached the client: wait for it.
        var deadline = DateTime.UtcNow + Wait;
        while (!spans.Any(s => s.GetTagItem("gen_ai.tool.name") is "search_knowledge") && DateTime.UtcNow < deadline) await Task.Delay(20);
        var span = Assert.Single(spans, s => s.GetTagItem("gen_ai.tool.name") is "search_knowledge");
        Assert.Equal("tools/call", span.GetTagItem("mcp.method.name"));
        Assert.DoesNotContain(spans.SelectMany(s => s.TagObjects), t => t.Value is string text && text.Contains("SECRET-MCP-QUERY-5678", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Metric_sets_that_are_turned_off_are_not_exported()
    {
        await using var receiver = await OtlpTestReceiver.StartAsync();
        var (store, manager) = await ReadyAsync();
        var settings = Settings(receiver.HttpEndpoint, OtlpProtocols.HttpProtobuf, logs: false);
        settings.TracesEnabled = false;
        settings.Metrics["http.server"] = false;
        await store.SaveAsync(settings, null, "admin", null);
        var client = factory.CreateClient();
        await client.GetAsync("/api/v1/projects");
        Assert.True(await receiver.WaitForAsync(() => receiver.Contains("metrics", "contextindex.requests") || receiver.Count("metrics") >= 3, Wait));
        Assert.False(receiver.Contains("metrics", "http.server.request.duration"));
        Assert.Equal(0, receiver.Count("traces"));
        Assert.True(manager.Status.Metrics);
        Assert.False(manager.Status.Traces);
        settings.ExportEnabled = false;
        await store.SaveAsync(settings, null, "admin", null);
    }

    [Fact]
    public async Task Headers_are_sent_encrypted_at_rest_never_shown_and_tested()
    {
        await using var receiver = await OtlpTestReceiver.StartAsync();
        receiver.RequiredHeader = ("x-api-key", "s3cr3t=value/with+chars");
        var (store, manager) = await ReadyAsync();
        var settings = Settings(receiver.HttpEndpoint, OtlpProtocols.HttpProtobuf, logs: false);
        settings.ExportEnabled = false;

        // Test connection without the header: the receiver rejects it and the error is reported.
        var failed = await manager.TestConnectionAsync(settings, "x-api-key=wrong", CancellationToken.None);
        Assert.False(failed.Success);
        Assert.Contains(failed.Signals, s => s.Signal == "metrics" && !s.Success && !string.IsNullOrEmpty(s.Error));

        var ok = await manager.TestConnectionAsync(settings, "x-api-key=" + Uri.EscapeDataString("s3cr3t=value/with+chars"), CancellationToken.None);
        Assert.True(ok.Success, string.Join("; ", ok.Signals.Select(s => s.Signal + ": " + s.Error)));
        Assert.True(receiver.Contains("metrics", "contextindex.connection_test"));

        // gRPC as well.
        var grpc = Settings(receiver.GrpcEndpoint, OtlpProtocols.Grpc, logs: false);
        Assert.True((await manager.TestConnectionAsync(grpc, "x-api-key=" + Uri.EscapeDataString("s3cr3t=value/with+chars"), CancellationToken.None)).Success);

        // Stored: only the names are visible; the value is encrypted and never in the audit log.
        settings.ExportEnabled = true;
        await store.SaveAsync(settings, "x-api-key=" + Uri.EscapeDataString("s3cr3t=value/with+chars"), "admin", null);
        Assert.Equal(["x-api-key"], store.Snapshot.HeaderNames);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            var rows = await db.Settings.AsNoTracking().Where(s => s.Key.StartsWith("observability")).ToListAsync();
            Assert.DoesNotContain(rows, r => r.Value.Contains("s3cr3t", StringComparison.Ordinal));
            var audit = await db.AuditEvents.AsNoTracking().Where(a => a.Action.StartsWith("observability")).ToListAsync();
            Assert.Contains(audit, a => a.Action == "observability.headers-stored");
            Assert.DoesNotContain(audit, a => (a.Details ?? "").Contains("s3cr3t", StringComparison.Ordinal));
        }
        Assert.True(await receiver.WaitForAsync(() => receiver.Count("metrics") > 2 && manager.Status.LastSuccessAt is not null, Wait));

        // Removing the headers: the receiver rejects the exports and the status shows the error.
        await store.SaveAsync(store.Snapshot, "", "admin", null);
        Assert.Empty(store.Snapshot.HeaderNames);
        Assert.True(await receiver.WaitForAsync(() => manager.Status.LastError is not null, Wait), "export error reported");
        var off = store.Snapshot.Clone();
        off.ExportEnabled = false;
        await store.SaveAsync(off, null, "admin", null);
    }

    [Fact]
    public async Task Invalid_settings_are_rejected_with_field_errors()
    {
        var (store, _) = await ReadyAsync();
        var settings = new ObservabilitySettings { Endpoint = "ftp://example.org", ExportIntervalSeconds = 0, Protocol = "udp" };
        settings.LocalLogs.Directory = "relative/folder";
        var error = await Assert.ThrowsAsync<ObservabilityValidationException>(() => store.SaveAsync(settings, "no-separator", "admin", null));
        Assert.Contains("Endpoint", error.Errors.Keys);
        Assert.Contains("ExportIntervalSeconds", error.Errors.Keys);
        Assert.Contains("Protocol", error.Errors.Keys);
        Assert.Contains("Headers", error.Errors.Keys);
        Assert.Contains("LocalLogs.Directory", error.Errors.Keys);
        Assert.Contains(new[] { "https://user:pw@example.org" }, e => ObservabilitySettings.EndpointError(e) is not null);
    }
}

/// <summary>Application metrics of real work (an indexing run) reach the receiver, including the gauges refreshed from the database.</summary>
[Collection(TelemetryExportCollection.Name)]
public sealed class ApplicationMetricsExportTests(TelemetryExportFactory factory) : IClassFixture<TelemetryExportFactory>
{
    [Fact]
    public async Task Indexing_knowledge_process_and_system_metrics_are_exported()
    {
        await using var receiver = await OtlpTestReceiver.StartAsync();
        await factory.EnsureAdminAsync();
        var store = factory.Services.GetRequiredService<ObservabilitySettingsStore>();
        var manager = factory.Services.GetRequiredService<TelemetryExportManager>();
        var wait = TimeSpan.FromSeconds(45);
        var saved = DateTimeOffset.UtcNow;
        await store.SaveAsync(new ObservabilitySettings
        {
            Endpoint = receiver.HttpEndpoint, Protocol = OtlpProtocols.HttpProtobuf, ExportIntervalSeconds = 1, TracesEnabled = false,
        }, null, "admin", null);
        // The saved settings are applied in the background. Counters are exported only for measurements made while the export listens:
        // an indexing run that finishes before it is active (a slow machine, a loaded test run) is never exported.
        Assert.True(await receiver.WaitForAsync(() => manager.Status is { Active: true, ActiveSince: { } since } && since >= saved, wait),
            "export active before the indexing run: " + manager.Status.InactiveReason + " " + manager.Status.LastError);
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent { Action = "backup.created", Actor = "cli", Success = true });
        await factory.CreateIndexedProjectAsync("exported-metrics", new Dictionary<string, string>
        {
            ["readme.md"] = "# Orders\nThe order service stores orders.", ["src/Order.cs"] = "public class Order { public int Id { get; set; } }",
        });
        // The run's counters were recorded while the export listened. The gauges from the database (queue, knowledge size per project,
        // health) are refreshed every 15 seconds while exporting, on their own schedule: wait for a refresh that sees the indexed project.
        Assert.True(await receiver.WaitForAsync(() => ProductMetrics.Snapshot is { Health: not null, LastVerifiedBackupUnixSeconds: > 0 } gauges && gauges.Projects.Any(p => p.ProjectId == "exported-metrics"), wait),
            "gauges refreshed after the indexing run");
        var refreshed = DateTimeOffset.UtcNow;
        // Exports run one after another, so the second payload received after the refresh was collected after it: that one export holds
        // every counter of the run (cumulative) and the refreshed gauges.
        Assert.True(await receiver.WaitForAsync(() => receiver.Since(refreshed, "metrics").Count >= 2, wait),
            "two metric exports after the refresh: " + manager.Status.LastError);
        var export = receiver.Since(refreshed, "metrics")[1];
        foreach (var name in new[]
                 {
                     "contextindex.indexing.runs", "contextindex.indexing.run.duration", "contextindex.indexing.files.processed", "contextindex.indexing.chunks",
                     "contextindex.knowledge.chunks", "contextindex.indexing.runs.queued", "process.uptime", "contextindex.build.info", "contextindex.health.status", "contextindex.backups.last_verified",
                 })
            Assert.True(OtlpTestReceiver.Holds(export, name), name);
        Assert.True(OtlpTestReceiver.Holds(export, "exported-metrics"), "project label");
        var off = store.Snapshot.Clone();
        off.ExportEnabled = false;
        await store.SaveAsync(off, null, "admin", null);
    }
}

/// <summary>
/// The export tests run alone: no other web host of the test process may stop while they wait for exported metrics. Every host
/// creates its own <c>Microsoft.AspNetCore.Hosting</c> (and Routing, Components, ...) meter through its own meter factory, and the
/// OpenTelemetry SDK merges instruments with the same meter name, instrument name, unit and description into one metric stream;
/// when any one of them is disposed (a test class finishing and disposing its factory, an OTLP receiver stopping), the SDK
/// removes the whole stream, so the instruments of the host under test keep recording into a stream that is never exported
/// again, until the export is rebuilt. A server process has a single host: the meters the export subscribes to are static
/// (ContextIndex, System.Runtime, Npgsql, System.Net.*) or owned by that host's meter factory and disposed only at shutdown.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TelemetryExportCollection
{
    public const string Name = "Telemetry export (no other web host may stop meanwhile, not parallel)";
}
