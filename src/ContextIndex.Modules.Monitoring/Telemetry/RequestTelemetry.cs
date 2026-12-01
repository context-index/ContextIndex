// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Diagnostics.Metrics;
using ContextIndex.Core.Diagnostics;

namespace ContextIndex.Modules.Monitoring.Telemetry;

/// <summary>Channels of request analytics.</summary>
public static class RequestChannels
{
    /// <summary>HTTP API (<c>/api</c>).</summary>
    public const string Api = "api";
    /// <summary>HTTP requests to the MCP endpoint (<c>/mcp</c>): authentication, rate limits, transport errors.</summary>
    public const string McpHttp = "mcp-http";
    /// <summary>MCP tool calls (any transport).</summary>
    public const string Mcp = "mcp";
    /// <summary>OAuth authorization server (<c>/connect</c>).</summary>
    public const string OAuth = "oauth";

    public static readonly IReadOnlyList<string> All = [Api, McpHttp, Mcp, OAuth];
}

/// <summary>One finished HTTP API request or MCP tool call. Contains no raw URLs, bodies, prompts, secrets or tokens.</summary>
public readonly record struct RequestObservation
{
    public required string Channel { get; init; }
    public string Transport { get; init; } = "http";
    /// <summary>Route template with method ("GET /api/v1/search") or MCP tool name.</summary>
    public required string Operation { get; init; }
    public int StatusCode { get; init; }
    public double DurationMs { get; init; }
    public string? ProjectId { get; init; }
    public string? UserId { get; init; }
    /// <summary>The caller's name: only a metric label, and only when an administrator allows user names (never stored).</summary>
    public string? UserName { get; init; }
    public string? ApiKeyId { get; init; }
    public string? ClientId { get; init; }
    public string? ClientLabel { get; init; }
    public string? AuthMethod { get; init; }
    public long RequestBytes { get; init; }
    public long ResponseBytes { get; init; }
    public long EstimatedTokens { get; init; }
    public bool Failed { get; init; }
    public bool Cancelled { get; init; }
    public bool TimedOut { get; init; }

    public RequestObservation()
    {
    }
}

internal readonly record struct RequestKey(string Channel, string Transport, string Operation, int StatusCode, string? ProjectId, string? UserId,
    string? ApiKeyId, string? ClientId, string? ClientLabel, string? AuthMethod);

internal sealed class RequestAccumulator
{
    public long Count;
    public long Failures;
    public long Cancellations;
    public long Timeouts;
    public long RateLimited;
    public long AuthFailures;
    public double DurationSumMs;
    public long RequestBytes;
    public long ResponseBytes;
    public long EstimatedTokens;
    public readonly LatencyHistogram Histogram = new();

    public void Merge(RequestAccumulator other)
    {
        Count += other.Count;
        Failures += other.Failures;
        Cancellations += other.Cancellations;
        Timeouts += other.Timeouts;
        RateLimited += other.RateLimited;
        AuthFailures += other.AuthFailures;
        DurationSumMs += other.DurationSumMs;
        RequestBytes += other.RequestBytes;
        ResponseBytes += other.ResponseBytes;
        EstimatedTokens += other.EstimatedTokens;
        Histogram.Merge(other.Histogram);
    }
}

/// <summary>
/// In-memory aggregation of request observations into one-minute buckets (a dictionary update under a short lock per
/// request); <see cref="TelemetryFlushService"/> persists the buckets in batches. Recording never touches the database.
/// </summary>
public sealed class RequestTelemetry(MonitoringOptions options, IMonitoringSettingsStore settings)
{
    private readonly Lock gate = new();
    private Dictionary<(DateTimeOffset Minute, RequestKey Key), RequestAccumulator> pending = [];
    private readonly Dictionary<DateTimeOffset, int> seriesPerMinute = [];
    private long dropped;

    private static readonly Counter<long> RequestCounter = ContextIndexMetrics.Meter.CreateCounter<long>("contextindex.requests", "{request}",
        "HTTP API requests and MCP tool calls.");
    private static readonly Histogram<double> RequestDuration = ContextIndexMetrics.Meter.CreateHistogram<double>("contextindex.request.duration", "ms",
        "Duration of HTTP API requests and MCP tool calls.");

    /// <summary>False when monitoring is disabled by configuration or by the administrator.</summary>
    public bool Enabled => options.Enabled && settings.Snapshot.CollectionEnabled;

    /// <summary>Whether MCP clientInfo labels may be stored (administrator setting).</summary>
    public bool StoreClientLabels => settings.Snapshot.StoreMcpClientLabels;

    /// <summary>Observations merged into "(other)" because of the per-minute series limit (since start).</summary>
    public long Collapsed => Interlocked.Read(ref dropped);

    /// <summary>The clock of the minute buckets: the system clock. Tests pin it so that observations recorded around a minute boundary
    /// land in one known bucket.</summary>
    internal Func<DateTimeOffset> UtcNow { get; set; } = static () => DateTimeOffset.UtcNow;

    public void Record(in RequestObservation observation)
    {
        if (!Enabled) return;
        var minute = Resolution.Floor(UtcNow(), Resolution.Minute);
        var key = new RequestKey(Limit(observation.Channel, 16)!, Limit(observation.Transport, 16) ?? "http", Limit(observation.Operation, 128)!,
            observation.StatusCode, Limit(observation.ProjectId, 63), Limit(observation.UserId, 450), Limit(observation.ApiKeyId, 64),
            Limit(observation.ClientId, 128), Limit(observation.ClientLabel, 64), Limit(observation.AuthMethod, 16));
        lock (gate)
        {
            if (!pending.TryGetValue((minute, key), out var accumulator))
            {
                seriesPerMinute.TryGetValue(minute, out var series);
                if (series >= Math.Max(100, options.MaxSeriesPerMinute))
                {
                    // Bounded cardinality: further combinations of this minute are merged into one series per channel and status.
                    Interlocked.Increment(ref dropped);
                    key = new RequestKey(key.Channel, key.Transport, "(other)", key.StatusCode, null, null, null, null, null, key.AuthMethod);
                    if (!pending.TryGetValue((minute, key), out accumulator)) pending[(minute, key)] = accumulator = new RequestAccumulator();
                }
                else
                {
                    seriesPerMinute[minute] = series + 1;
                    pending[(minute, key)] = accumulator = new RequestAccumulator();
                }
            }
            accumulator.Count++;
            if (observation.Failed || observation.StatusCode >= 500) accumulator.Failures++;
            if (observation.Cancelled) accumulator.Cancellations++;
            if (observation.TimedOut || observation.StatusCode is 408 or 504) accumulator.Timeouts++;
            if (observation.StatusCode == 429) accumulator.RateLimited++;
            if (observation.StatusCode is 401 or 403) accumulator.AuthFailures++;
            accumulator.DurationSumMs += observation.DurationMs;
            accumulator.RequestBytes += Math.Max(0, observation.RequestBytes);
            accumulator.ResponseBytes += Math.Max(0, observation.ResponseBytes);
            accumulator.EstimatedTokens += Math.Max(0, observation.EstimatedTokens);
            accumulator.Histogram.Add(observation.DurationMs);
        }
        if (RequestCounter.Enabled || RequestDuration.Enabled)
        {
            var tags = new TagList
            {
                { "channel", key.Channel }, { "operation", key.Operation }, { "status_class", StatusClass(observation.StatusCode) },
            };
            RequestCounter.Add(1, tags);
            RequestDuration.Record(observation.DurationMs, tags);
        }
        var seconds = observation.DurationMs / 1000.0;
        switch (observation.Channel)
        {
            case RequestChannels.Api:
                var space = key.Operation.IndexOf(' ');
                ProductMetrics.ApiRequest(space > 0 ? key.Operation[..space] : "other", space > 0 ? key.Operation[(space + 1)..] : key.Operation, observation.StatusCode, seconds,
                    key.ProjectId, observation.UserName, key.ApiKeyId);
                break;
            case RequestChannels.Mcp:
                ProductMetrics.McpToolCall(key.Operation, key.Transport, observation.Failed, observation.Cancelled, seconds, observation.EstimatedTokens, key.ProjectId,
                    observation.UserName, key.ApiKeyId, observation.StatusCode);
                break;
            case RequestChannels.McpHttp:
                ProductMetrics.McpHttpRejected(observation.StatusCode);
                break;
        }
    }

    /// <summary>Removes and returns all pending buckets.</summary>
    internal List<(DateTimeOffset Minute, RequestKey Key, RequestAccumulator Value)> Drain()
    {
        Dictionary<(DateTimeOffset Minute, RequestKey Key), RequestAccumulator> taken;
        lock (gate)
        {
            taken = pending;
            pending = [];
            // Keep the series count of the current minute so the limit holds across flushes.
            var current = Resolution.Floor(UtcNow(), Resolution.Minute);
            foreach (var minute in seriesPerMinute.Keys.Where(m => m < current).ToList()) seriesPerMinute.Remove(minute);
        }
        return taken.Select(p => (p.Key.Minute, p.Key.Key, p.Value)).ToList();
    }

    /// <summary>Puts drained buckets back (after a failed flush) unless too many are pending.</summary>
    internal void Restore(IEnumerable<(DateTimeOffset Minute, RequestKey Key, RequestAccumulator Value)> items)
    {
        lock (gate)
        {
            foreach (var (minute, key, value) in items)
            {
                if (pending.Count > 50_000) return;
                if (pending.TryGetValue((minute, key), out var existing)) existing.Merge(value);
                else pending[(minute, key)] = value;
            }
        }
    }

    public static string StatusClass(int status) => status switch
    {
        >= 500 => "5xx",
        >= 400 => "4xx",
        >= 300 => "3xx",
        >= 200 => "2xx",
        _ => "other",
    };

    private static string? Limit(string? value, int max) => value is null ? null : value.Length <= max ? value : value[..max];
}

/// <summary>
/// In-memory aggregation of resource metric samples into one-minute buckets (persisted by <see cref="TelemetryFlushService"/>),
/// plus the individual samples of the last <see cref="RawWindow"/> (compact: a time and a value per metric and sample, about
/// 1.5 MB at one sample per second) for the raw resolution of short history ranges. Raw samples are never stored.
/// </summary>
public sealed class MetricAggregator
{
    /// <summary>How long individual samples are kept in memory.</summary>
    public static readonly TimeSpan RawWindow = TimeSpan.FromHours(1);
    private readonly Lock gate = new();
    private Dictionary<(DateTimeOffset Minute, string Metric), MetricAccumulator> pending = [];
    private readonly Dictionary<string, Queue<(DateTimeOffset Time, double Value)>> raw = new(StringComparer.Ordinal);

    public void Add(string metric, double? value, DateTimeOffset timestamp)
    {
        if (value is not { } v || double.IsNaN(v) || double.IsInfinity(v)) return;
        var minute = Resolution.Floor(timestamp, Resolution.Minute);
        lock (gate)
        {
            if (!pending.TryGetValue((minute, metric), out var accumulator)) pending[(minute, metric)] = accumulator = new MetricAccumulator { Min = v, Max = v };
            accumulator.Add(v);
            if (!raw.TryGetValue(metric, out var samples)) raw[metric] = samples = new Queue<(DateTimeOffset, double)>();
            samples.Enqueue((timestamp.ToUniversalTime(), v));
            var oldest = timestamp - RawWindow;
            while (samples.Count > 0 && samples.Peek().Time < oldest) samples.Dequeue();
        }
    }

    /// <summary>The oldest raw sample still in memory (null when there is none).</summary>
    public DateTimeOffset? OldestRaw
    {
        get
        {
            lock (gate)
                return raw.Values.Where(q => q.Count > 0).Select(q => (DateTimeOffset?)q.Peek().Time).Min();
        }
    }

    /// <summary>Raw samples of <paramref name="metric"/> in [<paramref name="from"/>, <paramref name="to"/>), oldest first.</summary>
    public IReadOnlyList<(DateTimeOffset Time, double Value)> Raw(string metric, DateTimeOffset from, DateTimeOffset to)
    {
        lock (gate)
            return raw.TryGetValue(metric, out var samples) ? samples.Where(s => s.Time >= from && s.Time < to).ToList() : [];
    }

    internal List<(DateTimeOffset Minute, string Metric, MetricAccumulator Value)> Drain()
    {
        Dictionary<(DateTimeOffset Minute, string Metric), MetricAccumulator> taken;
        lock (gate)
        {
            taken = pending;
            pending = [];
        }
        return taken.Select(p => (p.Key.Minute, p.Key.Metric, p.Value)).ToList();
    }
}

internal sealed class MetricAccumulator
{
    public int Count;
    public double Sum;
    public double Min;
    public double Max;

    public void Add(double value)
    {
        if (Count == 0) { Min = value; Max = value; }
        Count++;
        Sum += value;
        Min = Math.Min(Min, value);
        Max = Math.Max(Max, value);
    }

    public void Merge(MetricAccumulator other)
    {
        if (other.Count == 0) return;
        if (Count == 0) { Min = other.Min; Max = other.Max; }
        Count += other.Count;
        Sum += other.Sum;
        Min = Math.Min(Min, other.Min);
        Max = Math.Max(Max, other.Max);
    }
}
