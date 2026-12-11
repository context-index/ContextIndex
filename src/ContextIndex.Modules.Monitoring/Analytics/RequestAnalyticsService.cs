// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Security;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Analytics;

public sealed record NamedCount(string Name, long Count);

/// <summary>Aggregated request statistics. Percentiles are estimated from latency histograms (error bounded by the bucket width).</summary>
public sealed record RequestStats
{
    public long Requests { get; init; }
    public double RequestsPerSecond { get; init; }
    public long Failures { get; init; }
    public double ErrorRatePercent { get; init; }
    public long Timeouts { get; init; }
    public double TimeoutRatePercent { get; init; }
    public long Cancellations { get; init; }
    public long RateLimited { get; init; }
    public long AuthFailures { get; init; }
    public double AverageMs { get; init; }
    public double P50Ms { get; init; }
    public double P95Ms { get; init; }
    public double P99Ms { get; init; }
    public double MaxMs { get; init; }
    public long RequestBytes { get; init; }
    public long ResponseBytes { get; init; }
    public double AverageResponseBytes { get; init; }
    /// <summary>Returned characters / 4 (MCP tool calls; an estimate, not a tokenizer count).</summary>
    public long EstimatedTokens { get; init; }
}

public sealed record RequestGroup(string Key, RequestStats Stats);

public sealed record RequestTimePoint(DateTimeOffset Start, long Requests, long Failures, long RateLimited, long AuthFailures, double AverageMs, double P95Ms);

public sealed record RequestAnalytics
{
    public required IReadOnlyList<string> Channels { get; init; }
    public required string Range { get; init; }
    public DateTimeOffset From { get; init; }
    public DateTimeOffset To { get; init; }
    public int ResolutionMinutes { get; init; }
    public string GroupBy { get; init; } = "operation";
    public required RequestStats Totals { get; init; }
    public IReadOnlyList<NamedCount> StatusCodes { get; init; } = [];
    public IReadOnlyList<RequestGroup> Groups { get; init; } = [];
    public IReadOnlyList<RequestTimePoint> Series { get; init; } = [];
    /// <summary>Distinct callers (OAuth client, API key or user) in the window.</summary>
    public int DistinctCallers { get; init; }
    /// <summary>Threshold warnings (error rate, latency) for the period.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public bool Truncated { get; init; }
}

public sealed record McpAnalytics
{
    public required RequestAnalytics Tools { get; init; }
    public required RequestStats Endpoint { get; init; }
    public IReadOnlyList<RequestGroup> ByTransport { get; init; } = [];
    /// <summary>Authenticated callers: OAuth client ids, API key ids or users.</summary>
    public IReadOnlyList<RequestGroup> ByClient { get; init; } = [];
    /// <summary>MCP clientInfo names as reported by clients (untrusted labels).</summary>
    public IReadOnlyList<RequestGroup> ByClientLabel { get; init; } = [];
    public IReadOnlyList<RequestGroup> ByUser { get; init; } = [];
    public IReadOnlyList<RequestGroup> ByProject { get; init; } = [];
    /// <summary>Distinct stdio MCP server processes with tool calls in the last 5 minutes.</summary>
    public int ActiveStdioSessions { get; init; }
    /// <summary>Distinct authenticated HTTP callers of /mcp in the last 5 minutes (the HTTP transport is stateless).</summary>
    public int ActiveHttpClients { get; init; }
}

public sealed record RequestQuery
{
    public IReadOnlyList<string>? Channels { get; init; }
    public string? Range { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
    public string? GroupBy { get; init; }
    public string? ProjectId { get; init; }
    public string? UserId { get; init; }
    public string? ApiKeyId { get; init; }
    public string? ClientId { get; init; }
    public string? AuthMethod { get; init; }
    public string? Instance { get; init; }
    public string? Operation { get; init; }
    public string? Transport { get; init; }
    public int MaxGroups { get; init; } = 100;
}

/// <summary>HTTP API and MCP analytics over the stored request buckets.</summary>
public sealed class RequestAnalyticsService(IMonitoringDb db, IMonitoringSettingsStore settings, TelemetryFlushService flush)
{
    public const int MaxRows = 250_000;
    public static readonly IReadOnlyList<string> GroupByOptions =
        ["operation", "status", "statusClass", "channel", "transport", "user", "apiKey", "client", "clientLabel", "caller", "project", "authMethod", "instance"];
    /// <summary>Dimensions a project reader may group by (no per-user or per-key data).</summary>
    public static readonly IReadOnlyList<string> ProjectGroupByOptions = ["operation", "status", "statusClass", "channel", "transport"];

    public async Task<RequestAnalytics> GetAsync(RequestQuery query, CancellationToken cancellationToken) =>
        (await GetCoreAsync(query, cancellationToken)).Analytics;

    private async Task<(RequestAnalytics Analytics, List<Row> Rows)> GetCoreAsync(RequestQuery query, CancellationToken cancellationToken)
    {
        var groupBy = string.IsNullOrWhiteSpace(query.GroupBy) ? "operation" : query.GroupBy.Trim();
        if (!GroupByOptions.Contains(groupBy, StringComparer.Ordinal))
            throw new ArgumentException("groupBy must be one of: " + string.Join(", ", GroupByOptions) + ".");
        var channels = (query.Channels is { Count: > 0 } c ? c : [RequestChannels.Api]).Select(x => x.Trim().ToLowerInvariant()).Distinct().ToList();
        if (channels.Any(x => !RequestChannels.All.Contains(x))) throw new ArgumentException("channel must be one of: " + string.Join(", ", RequestChannels.All) + ".");
        var current = await settings.GetAsync(cancellationToken);
        var range = await ResolveRangeAsync(query, channels, current, cancellationToken);
        List<Row> rows;
        var truncated = false;
        int distinctCallers;
        if (await IsLargeAsync(range, channels, query, cancellationToken))
        {
            rows = await CollapsedAsync(range, channels, query, groupBy, cancellationToken);
            distinctCallers = await DistinctCallersAsync(range, channels, query, cancellationToken);
        }
        else
        {
            (rows, truncated) = await LoadAsync(range, channels, query, cancellationToken);
            distinctCallers = rows.Select(r => Caller(r.Metric)).Where(k => k is not null).Distinct(StringComparer.Ordinal).Count();
        }
        var totals = Stats(rows, range);
        var warnings = new List<string>();
        if (totals.Requests >= current.ApiErrorMinimumRequests && totals.ErrorRatePercent >= current.ApiErrorRateWarningPercent)
            warnings.Add($"Error rate {totals.ErrorRatePercent:0.#}% is above the threshold of {current.ApiErrorRateWarningPercent:0.#}%.");
        if (totals.Requests > 0 && totals.P95Ms >= current.SlowRequestWarningMs)
            warnings.Add($"P95 latency {totals.P95Ms:0} ms is above the threshold of {current.SlowRequestWarningMs:0} ms.");
        if (truncated) warnings.Add($"More than {MaxRows} buckets matched; narrow the time range or filters for complete results.");
        var analytics = new RequestAnalytics
        {
            Channels = channels, Range = range.Name, From = range.From, To = range.To, ResolutionMinutes = range.ResolutionMinutes, GroupBy = groupBy,
            Totals = totals,
            StatusCodes = rows.GroupBy(r => r.Metric.StatusCode)
                .Select(g => new NamedCount(g.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), g.Sum(r => r.Metric.Count)))
                .OrderByDescending(s => s.Count).ToList(),
            Groups = Group(rows, groupBy, range, query.MaxGroups),
            Series = Series(rows),
            DistinctCallers = distinctCallers,
            Warnings = warnings,
            Truncated = truncated,
        };
        return (analytics, rows);
    }

    public async Task<McpAnalytics> GetMcpAsync(RequestQuery query, CancellationToken cancellationToken)
    {
        // The breakdowns reuse the tool rows, so they read the same tier as the tool analytics.
        var (tools, toolRows) = await GetCoreAsync(query with { Channels = [RequestChannels.Mcp], GroupBy = query.GroupBy ?? "operation" }, cancellationToken);
        var range = new TimeRange(tools.From, tools.To, tools.ResolutionMinutes, tools.Range);
        var endpointQuery = query with { ProjectId = null };
        var (endpointRows, _) = await IsLargeAsync(range, [RequestChannels.McpHttp], endpointQuery, cancellationToken)
            ? (await CollapsedAsync(range, [RequestChannels.McpHttp], endpointQuery, "status", cancellationToken), false)
            : await LoadAsync(range, [RequestChannels.McpHttp], endpointQuery, cancellationToken);
        // A large tier was collapsed by the tool analytics' dimension: the breakdowns (whole range, no time series) are read in one
        // more database aggregate over the breakdown dimensions, whose size depends on the distinct callers, not on the days.
        var breakdown = toolRows.Count > 0 && toolRows[0].Collapsed
            ? await BreakdownAsync(range, [RequestChannels.Mcp], query, cancellationToken)
            : toolRows;
        var byCaller = breakdown.Where(r => r.Metric.ClientId is not null || r.Metric.ApiKeyId is not null).ToList();
        var byLabel = breakdown.Where(r => r.Metric.ClientLabel is not null).ToList();
        var byUser = breakdown.Where(r => r.Metric.UserId is not null).ToList();
        var byProject = breakdown.Where(r => r.Metric.ProjectId is not null).ToList();
        var byTransport = breakdown;
        var recentFrom = Resolution.Floor(DateTimeOffset.UtcNow.AddMinutes(-5), Resolution.Minute);
        var recent = await db.RequestMetrics.AsNoTracking()
            .Where(r => r.ResolutionMinutes == Resolution.Minute && r.BucketStart >= recentFrom
                        && (r.Channel == RequestChannels.Mcp || r.Channel == RequestChannels.McpHttp))
            .Select(r => new { r.Channel, r.Transport, r.Instance, r.ClientId, r.ApiKeyId, r.UserId, r.StatusCode })
            .Take(MaxRows).ToListAsync(cancellationToken);
        return new McpAnalytics
        {
            Tools = tools,
            Endpoint = Stats(endpointRows, range),
            ByTransport = Group(byTransport, "transport", range, 10),
            ByClient = Group(byCaller, "caller", range, query.MaxGroups),
            ByClientLabel = Group(byLabel, "clientLabel", range, query.MaxGroups),
            ByUser = Group(byUser, "user", range, query.MaxGroups),
            ByProject = Group(byProject, "project", range, query.MaxGroups),
            ActiveStdioSessions = recent.Where(r => r.Channel == RequestChannels.Mcp && r.Transport == "stdio").Select(r => r.Instance).Distinct().Count(),
            ActiveHttpClients = recent.Where(r => r.Transport == "http" && r.StatusCode is < 400)
                .Select(r => r.ClientId != null ? "client:" + r.ClientId : r.ApiKeyId != null ? "key:" + r.ApiKeyId : r.UserId != null ? "user:" + r.UserId : null)
                .Where(k => k is not null).Distinct().Count(),
        };
    }

    /// <summary>Aggregated groups as CSV (no raw requests).</summary>
    public static string ToCsv(RequestAnalytics analytics) => Csv.Write(
        ["group", "requests", "requests_per_second", "failures", "error_rate_percent", "timeouts", "cancellations", "rate_limited", "auth_failures",
         "avg_ms", "p50_ms", "p95_ms", "p99_ms", "max_ms", "request_bytes", "response_bytes", "estimated_tokens"],
        analytics.Groups.Prepend(new RequestGroup("(total)", analytics.Totals)).Select(g => new object?[]
        {
            g.Key, g.Stats.Requests, g.Stats.RequestsPerSecond, g.Stats.Failures, g.Stats.ErrorRatePercent, g.Stats.Timeouts, g.Stats.Cancellations,
            g.Stats.RateLimited, g.Stats.AuthFailures, g.Stats.AverageMs, g.Stats.P50Ms, g.Stats.P95Ms, g.Stats.P99Ms, g.Stats.MaxMs,
            g.Stats.RequestBytes, g.Stats.ResponseBytes, g.Stats.EstimatedTokens,
        }));

    /// <summary>Usage of one project for its readers: operations and status codes only (no per-user or per-key breakdown).</summary>
    public Task<RequestAnalytics> GetProjectAsync(AccessScope scope, string projectId, string? range, string? groupBy, CancellationToken cancellationToken) =>
        GetProjectAsync(scope, projectId, range, null, null, groupBy, cancellationToken);

    /// <summary>
    /// Usage of one project in a named range or from/to (UTC, at most <see cref="TimeRange.MaxDays"/> days): the same tiers as the
    /// API and MCP analytics, so a year is read from the daily rollups.
    /// </summary>
    public async Task<RequestAnalytics> GetProjectAsync(AccessScope scope, string projectId, string? range, DateTimeOffset? from, DateTimeOffset? to, string? groupBy,
        CancellationToken cancellationToken)
    {
        if (!scope.CanRead(projectId)) throw new NotFoundException($"Project '{projectId}' was not found or you do not have access to it.");
        groupBy = string.IsNullOrWhiteSpace(groupBy) ? "operation" : groupBy.Trim();
        if (!ProjectGroupByOptions.Contains(groupBy, StringComparer.Ordinal))
            throw new ArgumentException("groupBy must be one of: " + string.Join(", ", ProjectGroupByOptions) + ".");
        var result = await GetAsync(new RequestQuery
        {
            Channels = [RequestChannels.Api, RequestChannels.Mcp], Range = range, From = from, To = to, GroupBy = groupBy, ProjectId = projectId,
        }, cancellationToken);
        return result with { DistinctCallers = 0 };
    }

    /// <summary>Persists pending buckets before a query (so very recent requests are included).</summary>
    public Task FlushPendingAsync(CancellationToken cancellationToken) => flush.FlushAsync(cancellationToken);

    /// <summary>Rows of a tier aggregated in memory per answer before a coarser tier is used.</summary>
    public const int RowBudget = 60_000;

    /// <summary>
    /// The window and tier of a query: the tier the range asks for (<see cref="ResolutionPolicy.Requests"/>, within each tier's
    /// retention), or a coarser one when it holds more than <see cref="RowBudget"/> matching rows (many callers, keys or
    /// operations): the answer then stays fast and its memory bounded whatever the traffic was. Daily rollups are the last resort.
    /// </summary>
    private async Task<TimeRange> ResolveRangeAsync(RequestQuery query, IReadOnlyCollection<string> channels, MonitoringSettings current,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var range = TimeRange.Parse(query.Range, query.From, query.To, now, ResolutionPolicy.Requests, current.RequestRetentionDays);
        var tiers = ResolutionPolicy.Requests.Candidates(range.From, range.To, now, current.RequestRetentionDays);
        for (var i = 0; i < tiers.Count - 1; i++)
        {
            var candidate = range.WithResolution(tiers[i]);
            if (await Filter(candidate, channels, query).Take(RowBudget + 1).CountAsync(cancellationToken) <= RowBudget) return candidate;
        }
        return range.WithResolution(tiers[^1]);
    }

    private IQueryable<RequestMetric> Filter(TimeRange range, IReadOnlyCollection<string> channels, RequestQuery query) => Filter(db, range, channels, query);

    private static IQueryable<RequestMetric> Filter(IMonitoringDb source, TimeRange range, IReadOnlyCollection<string> channels, RequestQuery query)
    {
        var rows = source.RequestMetrics.AsNoTracking()
            .Where(r => r.ResolutionMinutes == range.ResolutionMinutes && r.BucketStart >= range.From && r.BucketStart < range.To && channels.Contains(r.Channel));
        if (query.ProjectId is { } project) rows = rows.Where(r => r.ProjectId == project);
        if (query.UserId is { } user) rows = rows.Where(r => r.UserId == user);
        if (query.ApiKeyId is { } key) rows = rows.Where(r => r.ApiKeyId == key);
        if (query.ClientId is { } client) rows = rows.Where(r => r.ClientId == client);
        if (query.AuthMethod is { } method) rows = rows.Where(r => r.AuthMethod == method);
        if (query.Instance is { } instance) rows = rows.Where(r => r.Instance == instance);
        if (query.Operation is { } operation) rows = rows.Where(r => r.Operation == operation);
        if (query.Transport is { } transport) rows = rows.Where(r => r.Transport == transport);
        return rows;
    }

    /// <summary>
    /// A stored bucket with its latency histogram parsed once (totals, groups and series merge it without parsing again); or, for a
    /// large tier, the database aggregate of one bucket, status code and group key (<see cref="Collapsed"/>, key in <see cref="Key"/>).
    /// </summary>
    internal sealed record Row(RequestMetric Metric, long[] Histogram, string? Key = null, bool Collapsed = false);

    /// <summary>More matching rows than <see cref="RowBudget"/>: aggregated in the database instead of loaded one by one.</summary>
    private async Task<bool> IsLargeAsync(TimeRange range, IReadOnlyCollection<string> channels, RequestQuery query, CancellationToken cancellationToken) =>
        range.ResolutionMinutes >= Resolution.Hour && await Filter(range, channels, query).Take(RowBudget + 1).CountAsync(cancellationToken) > RowBudget;

    /// <summary>
    /// A large tier (many dimension combinations over a long range) aggregated in the database by bucket, status code and the one
    /// dimension the answer is grouped by: counts and bytes are summed, the latency histograms of each aggregate are concatenated
    /// (<c>group_concat</c> / <c>string_agg</c>) and merged here. Only a few rows per bucket reach the process, whatever the number
    /// of callers, keys and operations; the results are the same as from the individual rows.
    /// </summary>
    private async Task<List<Row>> CollapsedAsync(TimeRange range, IReadOnlyCollection<string> channels, RequestQuery query, string groupBy,
        CancellationToken cancellationToken)
    {
        var g = groupBy;
        var aggregates = await Filter(range, channels, query)
            .GroupBy(r => new
            {
                r.BucketStart,
                r.StatusCode,
                Key = g == "operation" ? r.Operation
                    : g == "channel" ? r.Channel
                    : g == "transport" ? r.Transport
                    : g == "user" ? r.UserId
                    : g == "apiKey" ? r.ApiKeyId
                    : g == "client" ? r.ClientId
                    : g == "clientLabel" ? r.ClientLabel
                    : g == "caller" ? (r.ClientId != null ? "oauth-client:" + r.ClientId : r.ApiKeyId != null ? "api-key:" + r.ApiKeyId : r.UserId != null ? "user:" + r.UserId : null)
                    : g == "project" ? r.ProjectId
                    : g == "authMethod" ? r.AuthMethod
                    : g == "instance" ? r.Instance
                    : null,
            })
            .Select(x => new
            {
                x.Key.BucketStart, x.Key.StatusCode, x.Key.Key,
                Count = x.Sum(r => r.Count), Failures = x.Sum(r => r.Failures), Timeouts = x.Sum(r => r.Timeouts), Cancellations = x.Sum(r => r.Cancellations),
                RateLimited = x.Sum(r => r.RateLimited), AuthFailures = x.Sum(r => r.AuthFailures), DurationSumMs = x.Sum(r => r.DurationSumMs),
                DurationMaxMs = x.Max(r => r.DurationMaxMs), RequestBytes = x.Sum(r => r.RequestBytes), ResponseBytes = x.Sum(r => r.ResponseBytes),
                EstimatedTokens = x.Sum(r => r.EstimatedTokens), Histograms = string.Join(";", x.Select(r => r.Histogram)),
            })
            .ToListAsync(cancellationToken);
        var rows = new List<Row>(aggregates.Count);
        foreach (var a in aggregates)
        {
            var merged = new long[LatencyHistogram.BoundsMs.Length + 1];
            foreach (var part in (a.Histograms ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var parsed = LatencyHistogram.Parse(part);
                for (var i = 0; i < merged.Length; i++) merged[i] += parsed[i];
            }
            rows.Add(new Row(new RequestMetric
            {
                BucketStart = a.BucketStart, StatusCode = a.StatusCode, Count = a.Count, Failures = a.Failures, Timeouts = a.Timeouts, Cancellations = a.Cancellations,
                RateLimited = a.RateLimited, AuthFailures = a.AuthFailures, DurationSumMs = a.DurationSumMs, DurationMaxMs = a.DurationMaxMs,
                RequestBytes = a.RequestBytes, ResponseBytes = a.ResponseBytes, EstimatedTokens = a.EstimatedTokens,
            }, merged, a.Key, Collapsed: true));
        }
        return rows;
    }

    /// <summary>
    /// The MCP breakdown dimensions (transport, caller, client label, user, project) of a large tier aggregated in the database over
    /// the whole range; the rows carry those dimensions, so the usual grouping applies.
    /// </summary>
    private async Task<List<Row>> BreakdownAsync(TimeRange range, IReadOnlyCollection<string> channels, RequestQuery query, CancellationToken cancellationToken)
    {
        var aggregates = await Filter(range, channels, query)
            .GroupBy(r => new { r.Transport, r.ClientId, r.ApiKeyId, r.UserId, r.ClientLabel, r.ProjectId })
            .Select(x => new
            {
                x.Key.Transport, x.Key.ClientId, x.Key.ApiKeyId, x.Key.UserId, x.Key.ClientLabel, x.Key.ProjectId,
                Count = x.Sum(r => r.Count), Failures = x.Sum(r => r.Failures), Timeouts = x.Sum(r => r.Timeouts), Cancellations = x.Sum(r => r.Cancellations),
                RateLimited = x.Sum(r => r.RateLimited), AuthFailures = x.Sum(r => r.AuthFailures), DurationSumMs = x.Sum(r => r.DurationSumMs),
                DurationMaxMs = x.Max(r => r.DurationMaxMs), RequestBytes = x.Sum(r => r.RequestBytes), ResponseBytes = x.Sum(r => r.ResponseBytes),
                EstimatedTokens = x.Sum(r => r.EstimatedTokens), Histograms = string.Join(";", x.Select(r => r.Histogram)),
            })
            .ToListAsync(cancellationToken);
        return aggregates.Select(a => new Row(new RequestMetric
        {
            Transport = a.Transport, ClientId = a.ClientId, ApiKeyId = a.ApiKeyId, UserId = a.UserId, ClientLabel = a.ClientLabel, ProjectId = a.ProjectId,
            Count = a.Count, Failures = a.Failures, Timeouts = a.Timeouts, Cancellations = a.Cancellations, RateLimited = a.RateLimited, AuthFailures = a.AuthFailures,
            DurationSumMs = a.DurationSumMs, DurationMaxMs = a.DurationMaxMs, RequestBytes = a.RequestBytes, ResponseBytes = a.ResponseBytes,
            EstimatedTokens = a.EstimatedTokens,
        }, Merge(a.Histograms))).ToList();
    }

    /// <summary>The sum of the histograms concatenated by the database (separated by ';').</summary>
    private static long[] Merge(string? histograms)
    {
        var merged = new long[LatencyHistogram.BoundsMs.Length + 1];
        foreach (var part in (histograms ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parsed = LatencyHistogram.Parse(part);
            for (var i = 0; i < merged.Length; i++) merged[i] += parsed[i];
        }
        return merged;
    }

    /// <summary>Distinct callers (OAuth client, API key or user) of a large tier, counted in the database.</summary>
    private Task<int> DistinctCallersAsync(TimeRange range, IReadOnlyCollection<string> channels, RequestQuery query, CancellationToken cancellationToken) =>
        Filter(range, channels, query)
            .Select(r => r.ClientId != null ? "oauth-client:" + r.ClientId : r.ApiKeyId != null ? "api-key:" + r.ApiKeyId : r.UserId != null ? "user:" + r.UserId : null)
            .Where(k => k != null).Distinct().CountAsync(cancellationToken);

    /// <summary>The matching rows in index order (no sort by id), each histogram parsed once.</summary>
    private async Task<(List<Row> Rows, bool Truncated)> LoadAsync(TimeRange range, IReadOnlyCollection<string> channels, RequestQuery query,
        CancellationToken cancellationToken)
    {
        var list = await Filter(range, channels, query).Take(MaxRows + 1).ToListAsync(cancellationToken);
        var truncated = list.Count > MaxRows;
        if (truncated) list.RemoveAt(list.Count - 1);
        var rows = new List<Row>(list.Count);
        foreach (var metric in list) rows.Add(new Row(metric, LatencyHistogram.Parse(metric.Histogram)));
        return (rows, truncated);
    }

    internal static RequestStats Stats(IReadOnlyCollection<RequestMetric> rows, TimeRange range) =>
        Stats(rows.Select(r => new Row(r, LatencyHistogram.Parse(r.Histogram))).ToList(), range);

    internal static RequestStats Stats(IReadOnlyCollection<Row> parsed, TimeRange range)
    {
        var histogram = new LatencyHistogram();
        long count = 0, failures = 0, timeouts = 0, cancellations = 0, rateLimited = 0, authFailures = 0, requestBytes = 0, responseBytes = 0, tokens = 0;
        double durationSum = 0;
        foreach (var (r, buckets, _, _) in parsed)
        {
            count += r.Count;
            failures += r.Failures;
            timeouts += r.Timeouts;
            cancellations += r.Cancellations;
            rateLimited += r.RateLimited;
            authFailures += r.AuthFailures;
            requestBytes += r.RequestBytes;
            responseBytes += r.ResponseBytes;
            tokens += r.EstimatedTokens;
            durationSum += r.DurationSumMs;
            histogram.Merge(buckets, r.DurationMaxMs);
        }
        return new RequestStats
        {
            Requests = count,
            RequestsPerSecond = Math.Round(count / range.Seconds, 4),
            Failures = failures,
            ErrorRatePercent = count == 0 ? 0 : Math.Round(100.0 * failures / count, 2),
            Timeouts = timeouts,
            TimeoutRatePercent = count == 0 ? 0 : Math.Round(100.0 * timeouts / count, 2),
            Cancellations = cancellations,
            RateLimited = rateLimited,
            AuthFailures = authFailures,
            AverageMs = count == 0 ? 0 : Math.Round(durationSum / count, 1),
            P50Ms = histogram.Percentile(50),
            P95Ms = histogram.Percentile(95),
            P99Ms = histogram.Percentile(99),
            MaxMs = Math.Round(histogram.MaxMs, 1),
            RequestBytes = requestBytes,
            ResponseBytes = responseBytes,
            AverageResponseBytes = count == 0 ? 0 : Math.Round((double)responseBytes / count, 0),
            EstimatedTokens = tokens,
        };
    }

    private static IReadOnlyList<RequestGroup> Group(List<Row> rows, string groupBy, TimeRange range, int maxGroups) =>
        rows.GroupBy(r => (r.Collapsed && groupBy is not ("status" or "statusClass") ? r.Key : KeyOf(r.Metric, groupBy)) ?? "(none)", StringComparer.Ordinal)
            .Select(g => new RequestGroup(g.Key, Stats(g.ToList(), range)))
            .OrderByDescending(g => g.Stats.Requests).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(Math.Clamp(maxGroups, 1, 1000)).ToList();

    private static IReadOnlyList<RequestTimePoint> Series(List<Row> rows) =>
        rows.GroupBy(r => r.Metric.BucketStart).OrderBy(g => g.Key).Select(g =>
        {
            var histogram = new LatencyHistogram();
            long count = 0, failures = 0, rateLimited = 0, authFailures = 0;
            double duration = 0;
            foreach (var (r, buckets, _, _) in g)
            {
                histogram.Merge(buckets, r.DurationMaxMs);
                count += r.Count;
                failures += r.Failures;
                rateLimited += r.RateLimited;
                authFailures += r.AuthFailures;
                duration += r.DurationSumMs;
            }
            return new RequestTimePoint(g.Key, count, failures, rateLimited, authFailures, count == 0 ? 0 : Math.Round(duration / count, 1), histogram.Percentile(95));
        }).ToList();

    private static string? KeyOf(RequestMetric r, string groupBy) => groupBy switch
    {
        "operation" => r.Operation,
        "status" => r.StatusCode.ToString(System.Globalization.CultureInfo.InvariantCulture),
        "statusClass" => RequestTelemetry.StatusClass(r.StatusCode),
        "channel" => r.Channel,
        "transport" => r.Transport,
        "user" => r.UserId,
        "apiKey" => r.ApiKeyId,
        "client" => r.ClientId,
        "clientLabel" => r.ClientLabel,
        "caller" => Caller(r),
        "project" => r.ProjectId,
        "authMethod" => r.AuthMethod,
        "instance" => r.Instance,
        _ => null,
    };

    private static string? Caller(RequestMetric r) =>
        r.ClientId is not null ? "oauth-client:" + r.ClientId
        : r.ApiKeyId is not null ? "api-key:" + r.ApiKeyId
        : r.UserId is not null ? "user:" + r.UserId : null;
}
