// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Diagnostics.Metrics;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Monitoring.Observability;
using ContextIndex.Modules.Monitoring.Telemetry;
using OpenTelemetry;
using OpenTelemetry.Exporter;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace ContextIndex.Web.Observability;

/// <summary>What the export does right now (Administration → Observability).</summary>
public sealed record TelemetryExportStatus
{
    public bool Active { get; init; }
    /// <summary>Why nothing is exported: <c>disabled</c>, <c>no-endpoint</c>, <c>nothing-selected</c>, <c>error</c>; null while active.</summary>
    public string? InactiveReason { get; init; }
    public string? Endpoint { get; init; }
    public string? Protocol { get; init; }
    /// <summary><see cref="OtlpConnection.FromSettings"/> or <see cref="OtlpConnection.FromEnvironment"/>.</summary>
    public string? Source { get; init; }
    public int HeaderCount { get; init; }
    public bool Metrics { get; init; }
    public bool Traces { get; init; }
    public bool Logs { get; init; }
    public int ExportIntervalSeconds { get; init; }
    public DateTimeOffset? ActiveSince { get; init; }
    public DateTimeOffset? LastSuccessAt { get; init; }
    public DateTimeOffset? LastErrorAt { get; init; }
    public string? LastError { get; init; }
    /// <summary>The settings come from the dashboard (otherwise from the configuration).</summary>
    public bool SavedInDashboard { get; init; }
}

/// <summary>Result of "Test connection" for one signal.</summary>
public sealed record TelemetrySignalTest(string Signal, bool Success, string? Error);

public sealed record TelemetryConnectionTest(bool Success, string Endpoint, string Protocol, IReadOnlyList<TelemetrySignalTest> Signals, double Milliseconds);

/// <summary>
/// Builds the OpenTelemetry meter, tracer and logger providers from the observability settings and replaces them whenever the
/// settings change (no restart): the old providers are flushed and disposed, so switching off stops every export at once.
/// Metric sets that are turned off are dropped by a view (their instruments have no listener and cost nothing).
/// </summary>
public sealed class TelemetryExportManager(
    ObservabilitySettingsStore store,
    OtlpLogForwarder logs,
    OtlpExportHealth health,
    MonitoringInstance instance,
    NotificationCenter notifications,
    ILogger<TelemetryExportManager> logger) : BackgroundService
{
    private const string FailingKey = "system:observability.export_failing";
    private readonly SemaphoreSlim gate = new(1, 1);
    private MeterProvider? meters;
    private TracerProvider? tracer;
    private string? fingerprint;
    private TelemetryExportStatus status = new() { InactiveReason = "disabled" };

    public TelemetryExportStatus Status => status with
    {
        LastSuccessAt = health.LastSuccessAt, LastErrorAt = health.LastErrorAt, LastError = health.LastError, SavedInDashboard = store.SavedInDashboard,
    };

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        store.Changed += OnChanged;
        try { await store.LoadAsync(cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Before the database is initialized: the configuration applies until the next reload.
            logger.LogDebug(ex, "Observability settings could not be loaded yet");
        }
        await ApplyAsync(store.Snapshot, cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (await WaitAsync(timer, stoppingToken))
        {
            try
            {
                // Settings saved by another process (or a database that was not ready at startup) take effect within 30 seconds.
                await store.LoadAsync(stoppingToken);
                await ApplyAsync(store.Snapshot, stoppingToken);
                ReportFailures();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogDebug(ex, "Reloading the observability settings failed"); }
        }
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken token)
    {
        try { return await timer.WaitForNextTickAsync(token); }
        catch (OperationCanceledException) { return false; }
    }

    private void OnChanged(ObservabilitySettings settings) => _ = Task.Run(async () =>
    {
        try { await ApplyAsync(settings, CancellationToken.None); }
        catch (Exception ex) { logger.LogWarning(ex, "Applying the observability settings failed"); }
    });

    /// <summary>A warning in the notification bell while every export of the last minutes failed.</summary>
    private void ReportFailures()
    {
        var current = Status;
        var failing = current.Active && current.LastErrorAt is { } errorAt && DateTimeOffset.UtcNow - errorAt < TimeSpan.FromMinutes(5)
                      && (current.LastSuccessAt is null || current.LastSuccessAt < errorAt);
        if (!failing)
        {
            notifications.Resolve(FailingKey);
            return;
        }
        notifications.Raise(FailingKey, new NotificationItem
        {
            Kind = "observability.export_failing", Severity = "warning", Title = "Telemetry export failing",
            Message = "Sending telemetry to " + current.Endpoint + " failed: " + current.LastError,
            CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow, Occurrences = 1, Transient = true,
        });
    }

    /// <summary>Applies <paramref name="settings"/> (no-op when nothing relevant changed).</summary>
    public async Task ApplyAsync(ObservabilitySettings settings, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var connection = settings.ExportEnabled ? store.ResolveConnection(settings) : null;
            var metricsOn = connection is not null && settings.MetricsEnabled && TelemetryCatalog.Sets.Any(s => settings.IsSetEnabled(s.Id));
            var tracesOn = connection is not null && settings.TracesEnabled;
            var logsOn = connection is not null && settings.LogsEnabled;
            var next = connection is null ? "off" : string.Join("|", connection.Endpoint, connection.Protocol, OtlpHeaders.Format(connection.Headers).GetHashCode(),
                metricsOn, tracesOn, logsOn, settings.ExportIntervalSeconds, settings.TraceSampleRatio, settings.LogMinimumLevel,
                string.Join(",", TelemetryCatalog.Sets.Where(s => settings.IsSetEnabled(s.Id)).Select(s => s.Id)));
            if (next == fingerprint) return;
            fingerprint = next;
            StopProviders();
            health.Reset();
            if (connection is null || !(metricsOn || tracesOn || logsOn))
            {
                status = new TelemetryExportStatus
                {
                    InactiveReason = !settings.ExportEnabled ? "disabled" : connection is null ? "no-endpoint" : "nothing-selected",
                    Endpoint = connection?.Endpoint.ToString(), Protocol = connection?.Protocol, Source = connection?.Source,
                    ExportIntervalSeconds = settings.ExportIntervalSeconds,
                };
                notifications.Resolve(FailingKey);
                logger.LogInformation("OpenTelemetry export is off ({Reason})", status.InactiveReason);
                return;
            }
            try
            {
                var resource = Resource(store.Configuration);
                if (metricsOn) meters = BuildMeters(settings, connection, resource);
                if (tracesOn) tracer = BuildTracer(settings, connection, resource);
                if (logsOn) logs.Swap(BuildLogs(settings, connection, resource), ToLevel(settings.LogMinimumLevel))?.Dispose();
                status = new TelemetryExportStatus
                {
                    Active = true, Endpoint = connection.Endpoint.ToString(), Protocol = connection.Protocol, Source = connection.Source,
                    HeaderCount = connection.Headers.Count, Metrics = metricsOn, Traces = tracesOn, Logs = logsOn,
                    ExportIntervalSeconds = settings.ExportIntervalSeconds, ActiveSince = DateTimeOffset.UtcNow,
                };
                logger.LogInformation("OpenTelemetry export to {Endpoint} ({Protocol}, from the {Source}): metrics {Metrics}, traces {Traces}, logs {Logs}",
                    connection.Endpoint, connection.Protocol, connection.Source, metricsOn, tracesOn, logsOn);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                StopProviders();
                status = new TelemetryExportStatus { InactiveReason = "error", Endpoint = connection.Endpoint.ToString(), Protocol = connection.Protocol, Source = connection.Source };
                logger.LogWarning(ex, "The OpenTelemetry export could not be started");
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private void StopProviders()
    {
        var oldMeters = meters;
        var oldTracer = tracer;
        meters = null;
        tracer = null;
        var oldLogs = logs.Swap(null, LogLevel.None);
        // Disposing flushes what is buffered (bounded by the exporter timeout).
        try { oldMeters?.Dispose(); } catch (Exception ex) { logger.LogDebug(ex, "Stopping the metric export failed"); }
        try { oldTracer?.Dispose(); } catch (Exception ex) { logger.LogDebug(ex, "Stopping the trace export failed"); }
        try { oldLogs?.Dispose(); } catch (Exception ex) { logger.LogDebug(ex, "Stopping the log export failed"); }
    }

    internal ResourceBuilder Resource(ObservabilityConfiguration configuration) =>
        ResourceBuilder.CreateDefault()
            .AddService(configuration.ServiceName, serviceVersion: Core.Versioning.ProductInfo.Current.Version, serviceInstanceId: instance.Name);

    internal static void Configure(OtlpExporterOptions options, OtlpConnection connection, string signal)
    {
        options.Endpoint = connection.SignalUri(signal);
        options.Protocol = connection.Protocol == OtlpProtocols.HttpProtobuf ? OtlpExportProtocol.HttpProtobuf : OtlpExportProtocol.Grpc;
        options.Headers = connection.Headers.Count == 0 ? null : string.Join(",", connection.Headers.Select(h => h.Key + "=" + h.Value));
        options.TimeoutMilliseconds = 10_000;
    }

    private static MeterProvider BuildMeters(ObservabilitySettings settings, OtlpConnection connection, ResourceBuilder resource)
    {
        var builder = Sdk.CreateMeterProviderBuilder().SetResourceBuilder(resource).AddMeter(ContextIndexTelemetry.MeterName);
        foreach (var (meter, set) in TelemetryCatalog.FrameworkMeters)
            if (settings.IsSetEnabled(set)) builder.AddMeter(meter);
        var enabled = TelemetryCatalog.Sets.Where(s => settings.IsSetEnabled(s.Id)).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        builder.AddView(instrument => enabled.Contains(TelemetryCatalog.SetOf(instrument.Meter.Name, instrument.Name)) ? null : MetricStreamConfiguration.Drop);
        builder.AddOtlpExporter((exporter, reader) =>
        {
            Configure(exporter, connection, "metrics");
            reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = settings.ExportIntervalSeconds * 1000;
            reader.PeriodicExportingMetricReaderOptions.ExportTimeoutMilliseconds = Math.Max(1000, Math.Min(10_000, settings.ExportIntervalSeconds * 1000));
        });
        return builder.Build();
    }

    private static TracerProvider BuildTracer(ObservabilitySettings settings, OtlpConnection connection, ResourceBuilder resource) =>
        Sdk.CreateTracerProviderBuilder().SetResourceBuilder(resource)
            .SetSampler(new ParentBasedSampler(new TraceIdRatioBasedSampler(settings.TraceSampleRatio)))
            .AddSource(ContextIndexTelemetry.ActivitySourceName)
            .AddAspNetCoreInstrumentation(o =>
            {
                o.Filter = context => TraceFilter.IsTraced(context.Request.Path);
                o.RecordException = false;
                // Never the query string (search texts, tokens); the path is replaced by the route template.
                o.EnrichWithHttpRequest = (activity, _) => activity.SetTag("url.query", null);
                o.EnrichWithHttpResponse = (activity, _) => TraceFilter.ReplacePath(activity);
            })
            // Requests whose URL carries a secret (Telegram bot token, webhook URLs) are never traced (OutboundTelemetry).
            .AddHttpClientInstrumentation(o =>
            {
                o.FilterHttpRequestMessage = OutboundTelemetry.IsTraced;
                o.RecordException = false;
                o.EnrichWithHttpRequestMessage = (activity, request) => TraceFilter.StripQuery(activity, request.RequestUri);
            })
            .AddOtlpExporter(o => Configure(o, connection, "traces"))
            .Build();

    private static ILoggerFactory BuildLogs(ObservabilitySettings settings, OtlpConnection connection, ResourceBuilder resource) =>
        LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            builder.AddOpenTelemetry(o =>
            {
                o.SetResourceBuilder(resource);
                o.IncludeFormattedMessage = true;
                o.IncludeScopes = false;
                o.ParseStateValues = true;
                o.AddOtlpExporter((exporter, processor) =>
                {
                    Configure(exporter, connection, "logs");
                    processor.BatchExportProcessorOptions.ScheduledDelayMilliseconds = Math.Min(5000, settings.ExportIntervalSeconds * 1000);
                });
            });
        });

    internal static LogLevel ToLevel(string? name) => Enum.TryParse<LogLevel>(name, out var level) ? level : LogLevel.Information;

    /// <summary>
    /// Sends one test signal per selected signal (a gauge <c>contextindex.connection_test</c>, a span, a log record) to the endpoint of
    /// <paramref name="settings"/> with <paramref name="headers"/> (null: the stored headers) and reports success or the exporter's error.
    /// </summary>
    public async Task<TelemetryConnectionTest> TestConnectionAsync(ObservabilitySettings settings, string? headers, CancellationToken cancellationToken)
    {
        var connection = store.ResolveConnection(settings) ?? throw new InvalidOperationException("No OTLP endpoint is configured.");
        if (!string.IsNullOrWhiteSpace(headers))
        {
            var parsed = OtlpHeaders.Parse(headers, out var error);
            if (error is not null) throw new ArgumentException(error);
            connection = connection with { Headers = parsed };
        }
        var resource = Resource(store.Configuration);
        var started = Stopwatch.GetTimestamp();
        var results = new List<TelemetrySignalTest>();
        await Task.Run(() =>
        {
            results.Add(Run("metrics", () =>
            {
                using var meter = new Meter("ContextIndex.ConnectionTest");
                meter.CreateObservableGauge("contextindex.connection_test", () => 1, "1", "Test signal of Administration → Observability.");
                using var provider = Sdk.CreateMeterProviderBuilder().SetResourceBuilder(resource).AddMeter(meter.Name)
                    .AddOtlpExporter((o, reader) =>
                    {
                        Configure(o, connection, "metrics");
                        reader.PeriodicExportingMetricReaderOptions.ExportIntervalMilliseconds = 3_600_000;
                    })
                    .Build();
                return provider.ForceFlush(15_000);
            }));
            if (settings.TracesEnabled)
                results.Add(Run("traces", () =>
                {
                    using var source = new ActivitySource("ContextIndex.ConnectionTest");
                    using var provider = Sdk.CreateTracerProviderBuilder().SetResourceBuilder(resource).AddSource(source.Name).SetSampler(new AlwaysOnSampler())
                        .AddOtlpExporter(o => Configure(o, connection, "traces")).Build();
                    using (source.StartActivity("contextindex.connection_test")) { }
                    return provider.ForceFlush(15_000);
                }));
            if (settings.LogsEnabled)
                results.Add(Run("logs", () =>
                {
                    // Disposing the factory flushes the record (export errors are reported to OtlpExportHealth before it returns).
                    using (var factory = LoggerFactory.Create(b => b.AddOpenTelemetry(o => o.SetResourceBuilder(resource).AddOtlpExporter(e => Configure(e, connection, "logs")))))
                        factory.CreateLogger("ContextIndex.ConnectionTest").LogInformation("ContextIndex connection test");
                    return true;
                }));
        }, cancellationToken);
        return new TelemetryConnectionTest(results.All(r => r.Success), connection.Endpoint.ToString(), connection.Protocol, results,
            Stopwatch.GetElapsedTime(started).TotalMilliseconds);

        TelemetrySignalTest Run(string signal, Func<bool> send)
        {
            var since = DateTimeOffset.UtcNow;
            try
            {
                var ok = send();
                var errors = health.ErrorsSince(since);
                return ok && errors.Count == 0
                    ? new TelemetrySignalTest(signal, true, null)
                    : new TelemetrySignalTest(signal, false, errors.LastOrDefault() ?? "The endpoint did not accept the data within 15 seconds.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return new TelemetrySignalTest(signal, false, OtlpExportHealth.Shorten(ex.Message));
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        store.Changed -= OnChanged;
        await base.StopAsync(cancellationToken);
        await gate.WaitAsync(cancellationToken);
        try { StopProviders(); fingerprint = null; }
        finally { gate.Release(); }
    }

    public override void Dispose()
    {
        StopProviders();
        gate.Dispose();
        base.Dispose();
    }
}

/// <summary>Which requests become spans and what of their URLs is kept.</summary>
internal static class TraceFilter
{
    private static readonly string[] Untraced = ["/_framework", "/_content", "/_blazor/negotiate", "/css", "/js", "/lib", "/img", "/fonts", "/favicon", "/health"];

    public static bool IsTraced(PathString path)
    {
        foreach (var prefix in Untraced)
            if (path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var value = path.Value ?? "";
        return !(value.EndsWith(".css", StringComparison.OrdinalIgnoreCase) || value.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
                 || value.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || value.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                 || value.EndsWith(".woff2", StringComparison.OrdinalIgnoreCase) || value.EndsWith(".ico", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>url.path becomes the route template (paths can name projects, files or entities); unmatched paths are dropped.</summary>
    public static void ReplacePath(Activity activity)
    {
        activity.SetTag("url.query", null);
        activity.SetTag("url.path", activity.GetTagItem("http.route") is string route ? route : null);
    }

    public static void StripQuery(Activity activity, Uri? uri)
    {
        if (uri is null) return;
        activity.SetTag("url.full", uri.GetLeftPart(UriPartial.Path));
    }
}
