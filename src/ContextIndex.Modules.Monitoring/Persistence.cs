using ContextIndex.Core.Auditing;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring;

/// <summary>Persistence surface of the monitoring module (implemented by the shared database context).</summary>
public interface IMonitoringDb
{
    DbSet<MetricSample> MetricSamples { get; }
    DbSet<RequestMetric> RequestMetrics { get; }
    DbSet<MonitoringNotification> Notifications { get; }
    DbSet<ReferenceQuery> ReferenceQueries { get; }
    DbSet<SettingEntry> Settings { get; }
    DbSet<UsageEvent> UsageEvents { get; }
    DbSet<IndexRun> IndexRuns { get; }
    DbSet<IndexDiagnostic> IndexDiagnostics { get; }
    /// <summary>Audit log (read only here: storage estimates).</summary>
    DbSet<AuditEvent> AuditEvents { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    /// <summary>True when the database answers (health checks and alerts).</summary>
    Task<bool> CanConnectAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Bucket resolutions of time series. Samples (default one per second) are kept in memory for the last hour only
/// (<see cref="Raw"/>); minute buckets are the finest stored tier, hourly and daily rollups keep longer retention
/// (see <see cref="MonitoringSettings"/>). All buckets start at UTC boundaries; time zones only affect the display.
/// </summary>
public static class Resolution
{
    /// <summary>Individual samples at the sampling interval (in memory, the last hour of this process only; never stored).</summary>
    public const int Raw = 0;
    /// <summary>Minute buckets (kept for <c>RawMetricsRetentionDays</c> / <c>RequestMinuteRetentionDays</c>).</summary>
    public const int Minute = 1;
    /// <summary>Hourly rollups (kept for <c>RollupRetentionDays</c> / <c>RequestHourRetentionDays</c>).</summary>
    public const int Hour = 60;
    /// <summary>Daily rollups (UTC days; kept for <c>DayRollupRetentionDays</c> / <c>RequestDayRetentionDays</c>).</summary>
    public const int Day = 1440;

    /// <summary>The stored tiers, finest first.</summary>
    public static readonly IReadOnlyList<int> StoredTiers = [Minute, Hour, Day];

    /// <summary>"raw", "minute", "hour" or "day" (API and UI).</summary>
    public static string Name(int resolutionMinutes) => resolutionMinutes switch
    {
        Raw => "raw",
        Minute => "minute",
        Hour => "hour",
        Day => "day",
        _ => resolutionMinutes.ToString(System.Globalization.CultureInfo.InvariantCulture) + "m",
    };

    public static DateTimeOffset Floor(DateTimeOffset value, int resolutionMinutes)
    {
        var ticks = TimeSpan.FromMinutes(resolutionMinutes).Ticks;
        var utc = value.ToUniversalTime();
        return new DateTimeOffset(utc.Ticks - utc.Ticks % ticks, TimeSpan.Zero);
    }
}

/// <summary>Aggregated samples of one resource metric (CPU, memory, GPU, disk, ...) in one time bucket of one instance.</summary>
public sealed class MetricSample
{
    public long Id { get; set; }
    /// <summary>Metric name, e.g. <c>host.cpu.percent</c> (see <see cref="SystemResources.ResourceMetrics"/>).</summary>
    public string Metric { get; set; } = "";
    public int ResolutionMinutes { get; set; }
    public DateTimeOffset BucketStart { get; set; }
    /// <summary>Host instance (machine name; stdio MCP processes add their process id).</summary>
    public string Instance { get; set; } = "";
    public int Count { get; set; }
    public double Sum { get; set; }
    public double Min { get; set; }
    public double Max { get; set; }
    /// <summary>
    /// 95th percentile of the minute averages of an hourly or daily rollup (daily: of the hourly averages once the minute
    /// buckets are gone), set by the rollup job when the bucket is closed; null for minute buckets and open buckets.
    /// </summary>
    public double? P95 { get; set; }
}

/// <summary>
/// Aggregated HTTP API or MCP requests of one time bucket and one combination of low-cardinality dimensions. Never contains
/// raw URLs, query strings, request bodies, API key secrets or tokens: operations are route templates or MCP tool names,
/// callers are internal ids.
/// </summary>
public sealed class RequestMetric
{
    public long Id { get; set; }
    public int ResolutionMinutes { get; set; }
    public DateTimeOffset BucketStart { get; set; }
    public string Instance { get; set; } = "";
    /// <summary>api (HTTP API), mcp-http (requests to the /mcp endpoint), mcp (MCP tool calls), oauth (/connect).</summary>
    public string Channel { get; set; } = "";
    /// <summary>http or stdio.</summary>
    public string Transport { get; set; } = "http";
    /// <summary>"GET /api/v1/search" (route template) or an MCP tool name.</summary>
    public string Operation { get; set; } = "";
    public int StatusCode { get; set; }
    public string? ProjectId { get; set; }
    public string? UserId { get; set; }
    /// <summary>Id of the API key (never the key itself).</summary>
    public string? ApiKeyId { get; set; }
    /// <summary>Authenticated OAuth client id.</summary>
    public string? ClientId { get; set; }
    /// <summary>MCP <c>clientInfo</c> name reported by the client: an untrusted label, never used for decisions.</summary>
    public string? ClientLabel { get; set; }
    /// <summary>cookie, api_key, oauth, local or null (anonymous).</summary>
    public string? AuthMethod { get; set; }
    public long Count { get; set; }
    public long Failures { get; set; }
    public long Cancellations { get; set; }
    public long Timeouts { get; set; }
    public long RateLimited { get; set; }
    public long AuthFailures { get; set; }
    public double DurationSumMs { get; set; }
    public double DurationMaxMs { get; set; }
    /// <summary>Latency histogram (counts per <see cref="Telemetry.LatencyHistogram.BoundsMs"/> bucket, comma separated).</summary>
    public string Histogram { get; set; } = "";
    public long RequestBytes { get; set; }
    public long ResponseBytes { get; set; }
    /// <summary>Estimated tokens of the returned text (characters / 4).</summary>
    public long EstimatedTokens { get; set; }
}

/// <summary>An in-app notification (health alert). Open notifications are deduplicated by <see cref="Key"/>.</summary>
public sealed class MonitoringNotification
{
    public long Id { get; set; }
    public string Key { get; set; } = "";
    public string Kind { get; set; } = "";
    /// <summary>info, warning or critical.</summary>
    public string Severity { get; set; } = "warning";
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    /// <summary>Project the notification is about; null for system notifications (administrators only).</summary>
    public string? ProjectId { get; set; }
    /// <summary>Personal notification (the in-app channel of the notification system): visible to this user only.</summary>
    public string? UserId { get; set; }
    /// <summary>Application-relative link of a personal notification.</summary>
    public string? Link { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int Occurrences { get; set; } = 1;
    public DateTimeOffset? ResolvedAt { get; set; }
    public DateTimeOffset? AcknowledgedAt { get; set; }
    public string? AcknowledgedBy { get; set; }
}

/// <summary>Administrator-managed reference query for search quality checks: the expected document should rank in the top results.</summary>
public sealed class ReferenceQuery
{
    public long Id { get; set; }
    public string Query { get; set; } = "";
    /// <summary>Project to search; null = all projects.</summary>
    public string? ProjectId { get; set; }
    /// <summary>Expected document path (or path prefix) relative to its source folder.</summary>
    public string ExpectedPath { get; set; } = "";
    public string Mode { get; set; } = "hybrid";
    public string? CreatedBy { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastEvaluatedAt { get; set; }
    /// <summary>1-based rank of the expected document in the last evaluation; null = not in the evaluated results.</summary>
    public int? LastRank { get; set; }
    public int? LastLatencyMs { get; set; }
}
