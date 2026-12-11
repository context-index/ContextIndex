// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Monitoring;

/// <summary>
/// Administrator-editable monitoring settings (stored in the database next to the system settings). Configuration options
/// (<see cref="MonitoringOptions"/>, section <c>ContextIndex:Monitoring</c>) decide what is collected at all; these settings
/// tune sampling, retention and alert thresholds at runtime.
/// </summary>
public sealed class MonitoringSettings
{
    /// <summary>Collect request analytics and resource history. Off: nothing new is recorded (existing data is kept until retention).</summary>
    public bool CollectionEnabled { get; set; } = true;
    /// <summary>Seconds between resource samples (1 = per-second live charts, like netdata and Task Manager).</summary>
    public int ResourceSampleIntervalSeconds { get; set; } = 1;
    /// <summary>Minute buckets of the resource history (the finest stored tier; 1 s samples are kept in memory for one hour).</summary>
    public int RawMetricsRetentionDays { get; set; } = 7;
    /// <summary>Hourly rollups of the resource history (ranges up to 60 days).</summary>
    public int RollupRetentionDays { get; set; } = 365;
    /// <summary>Daily rollups of the resource history (ranges beyond 60 days).</summary>
    public int DayRollupRetentionDays { get; set; } = 1825;
    /// <summary>Minute buckets of the HTTP API and MCP analytics.</summary>
    public int RequestMinuteRetentionDays { get; set; } = 7;
    /// <summary>Hourly rollups of the HTTP API and MCP analytics.</summary>
    public int RequestHourRetentionDays { get; set; } = 90;
    /// <summary>Daily rollups of the HTTP API and MCP analytics.</summary>
    public int RequestDayRetentionDays { get; set; } = 1825;
    /// <summary>Finished indexing runs (with their timings); the latest run and the latest successful run of each project are always kept.</summary>
    public int IndexRunRetentionDays { get; set; } = 365;
    /// <summary>Resolved notifications.</summary>
    public int NotificationRetentionDays { get; set; } = 90;
    /// <summary>Query text recorded when <c>RecordQueryText</c> (system settings) is on is cleared after this many days.</summary>
    public int QueryTextRetentionDays { get; set; } = 7;
    /// <summary>Store the MCP <c>clientInfo</c> name as an untrusted label of MCP requests.</summary>
    public bool StoreMcpClientLabels { get; set; } = true;

    // ---------------------------------------------------------------- alert thresholds
    public bool AlertsEnabled { get; set; } = true;
    public double CpuWarningPercent { get; set; } = 90;
    public double MemoryWarningPercent { get; set; } = 90;
    public double DiskFreeWarningPercent { get; set; } = 10;
    /// <summary>Apply the free space threshold to every fixed volume, not only the data directory's volume.</summary>
    public bool DiskFreeAllVolumes { get; set; }
    /// <summary>Average active time of a physical disk over 5 minutes (percent); 0 = off.</summary>
    public double DiskActiveWarningPercent { get; set; }
    /// <summary>Network errors (receive + send) per minute, averaged over 5 minutes; 0 = off.</summary>
    public double NetworkErrorsWarningPerMinute { get; set; }
    /// <summary>Dedicated memory use of a GPU (percent); 0 = off. Local models often fill GPU memory on purpose.</summary>
    public double GpuMemoryWarningPercent { get; set; }
    /// <summary>Temperature of any sensor or GPU (°C), averaged over 5 minutes; 0 = off.</summary>
    public double TemperatureWarningCelsius { get; set; }
    /// <summary>HTTP API error rate (5xx and timeouts) over 15 minutes.</summary>
    public double ApiErrorRateWarningPercent { get; set; } = 10;
    /// <summary>Minimum requests in 15 minutes before an error rate is evaluated.</summary>
    public int ApiErrorMinimumRequests { get; set; } = 20;
    /// <summary>Rejected (401/403) MCP requests in 15 minutes.</summary>
    public int McpAuthFailureWarningCount { get; set; } = 20;
    /// <summary>API and MCP requests rejected by the rate limits within 15 minutes that raise an alert (0 = off).</summary>
    public int RateLimitedWarningCount { get; set; } = 100;
    /// <summary>P95 latency of the HTTP API or MCP tools above which a warning is shown in the analytics.</summary>
    public double SlowRequestWarningMs { get; set; } = 3000;
    /// <summary>Enabled projects with scheduled/watched indexing whose last successful run is older are reported as stale.</summary>
    public int StaleIndexHours { get; set; } = 72;

    /// <summary>Longest retention of minute buckets (one year of minute rows is already ~14 million resource rows).</summary>
    public const int MaxMinuteRetentionDays = 365;
    /// <summary>Longest retention of rollups and records (10 years).</summary>
    public const int MaxRetentionDays = 3650;

    public MonitoringSettings Clone() => (MonitoringSettings)MemberwiseClone();

    /// <summary>Retention in days of the resource history tier <paramref name="resolutionMinutes"/> (raw samples: 1 hour, in memory).</summary>
    public double ResourceRetentionDays(int resolutionMinutes) => resolutionMinutes switch
    {
        Resolution.Raw => 1 / 24.0,
        Resolution.Minute => RawMetricsRetentionDays,
        Resolution.Hour => RollupRetentionDays,
        _ => DayRollupRetentionDays,
    };

    /// <summary>Retention in days of the request analytics tier <paramref name="resolutionMinutes"/>.</summary>
    public double RequestRetentionDays(int resolutionMinutes) => resolutionMinutes switch
    {
        Resolution.Minute => RequestMinuteRetentionDays,
        Resolution.Hour => RequestHourRetentionDays,
        _ => RequestDayRetentionDays,
    };

    /// <summary>The longest history any monitoring page can show (custom ranges are limited to it).</summary>
    public int LongestHistoryDays => Math.Max(Math.Max(DayRollupRetentionDays, RequestDayRetentionDays), Math.Max(IndexRunRetentionDays, RollupRetentionDays));

    /// <summary>Validates ranges; throws <see cref="ArgumentException"/> with a user-facing message.</summary>
    public void Validate()
    {
        static void Check(bool ok, string message)
        {
            if (!ok) throw new ArgumentException(message);
        }
        Check(ResourceSampleIntervalSeconds is >= 1 and <= 300, "The resource sample interval must be between 1 and 300 seconds.");
        Check(RawMetricsRetentionDays is >= 1 and <= MaxMinuteRetentionDays, $"Raw metrics retention must be between 1 and {MaxMinuteRetentionDays} days.");
        Check(RollupRetentionDays >= RawMetricsRetentionDays && RollupRetentionDays <= MaxRetentionDays, $"Rollup retention must be at least the raw retention and at most {MaxRetentionDays} days.");
        Check(DayRollupRetentionDays >= RollupRetentionDays && DayRollupRetentionDays <= MaxRetentionDays, $"Daily rollup retention must be at least the hourly rollup retention and at most {MaxRetentionDays} days.");
        Check(RequestMinuteRetentionDays is >= 1 and <= MaxMinuteRetentionDays, $"Request minute retention must be between 1 and {MaxMinuteRetentionDays} days.");
        Check(RequestHourRetentionDays >= RequestMinuteRetentionDays && RequestHourRetentionDays <= MaxRetentionDays, $"Request hourly retention must be at least the minute retention and at most {MaxRetentionDays} days.");
        Check(RequestDayRetentionDays >= RequestHourRetentionDays && RequestDayRetentionDays <= MaxRetentionDays, $"Request daily retention must be at least the hourly retention and at most {MaxRetentionDays} days.");
        Check(IndexRunRetentionDays is >= 7 and <= 3650, "Indexing run retention must be between 7 and 3650 days.");
        Check(NotificationRetentionDays is >= 1 and <= 3650, "Notification retention must be between 1 and 3650 days.");
        Check(QueryTextRetentionDays is >= 1 and <= 365, "Query text retention must be between 1 and 365 days.");
        Check(CpuWarningPercent is > 0 and <= 100 && MemoryWarningPercent is > 0 and <= 100, "CPU and memory thresholds must be between 1 and 100 percent.");
        Check(DiskFreeWarningPercent is >= 0 and < 100, "The free disk space threshold must be between 0 and 99 percent.");
        Check(DiskActiveWarningPercent is >= 0 and <= 100, "The disk active time threshold must be between 0 (off) and 100 percent.");
        Check(NetworkErrorsWarningPerMinute is >= 0 and <= 1_000_000, "The network error threshold must be between 0 (off) and 1,000,000 per minute.");
        Check(GpuMemoryWarningPercent is >= 0 and <= 100, "The GPU memory threshold must be between 0 (off) and 100 percent.");
        Check(TemperatureWarningCelsius is >= 0 and <= 150, "The temperature threshold must be between 0 (off) and 150 °C.");
        Check(ApiErrorRateWarningPercent is > 0 and <= 100 && ApiErrorMinimumRequests is >= 1 and <= 1_000_000, "The API error rate threshold must be between 1 and 100 percent.");
        Check(McpAuthFailureWarningCount is >= 1 and <= 1_000_000, "The MCP authentication failure threshold must be at least 1.");
        Check(RateLimitedWarningCount is >= 0 and <= 1_000_000, "The rate limit threshold must be between 0 (off) and 1,000,000 requests.");
        Check(SlowRequestWarningMs is >= 10 and <= 600_000, "The slow request threshold must be between 10 ms and 10 minutes.");
        Check(StaleIndexHours is >= 1 and <= 87_600, "The stale index threshold must be between 1 hour and 10 years.");
    }

    /// <summary>"Name: old → new; …" of changed settings (audit log), or null when nothing changed.</summary>
    public static string? DescribeChanges(MonitoringSettings before, MonitoringSettings after)
    {
        var changes = typeof(MonitoringSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanWrite && !Equals(p.GetValue(before), p.GetValue(after)))
            .OrderBy(p => p.MetadataToken)
            .Select(p => $"{p.Name}: {Format(p.GetValue(before))} → {Format(p.GetValue(after))}").ToList();
        return changes.Count == 0 ? null : string.Join("; ", changes);

        static string Format(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null";
    }
}

public interface IMonitoringSettingsStore
{
    Task<MonitoringSettings> GetAsync(CancellationToken cancellationToken = default);
    /// <summary>The last loaded settings without a database round trip (defaults before the first load); a copy.</summary>
    MonitoringSettings Current { get; }
    /// <summary>The last loaded settings without copying (request path); callers must not modify it.</summary>
    MonitoringSettings Snapshot { get; }
    Task SaveAsync(MonitoringSettings settings, string? actor, string? actorId, CancellationToken cancellationToken = default);
}

/// <summary>Database-backed monitoring settings (row <c>monitoring</c> of the settings table) with a 30 s cache.</summary>
public sealed class MonitoringSettingsStore(IServiceScopeFactory scopeFactory) : IMonitoringSettingsStore
{
    public const string Key = "monitoring";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim gate = new(1, 1);
    private MonitoringSettings current = new();
    private DateTimeOffset loadedAt = DateTimeOffset.MinValue;

    public MonitoringSettings Current => current.Clone();
    public MonitoringSettings Snapshot => current;

    public async Task<MonitoringSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        if (DateTimeOffset.UtcNow - loadedAt < TimeSpan.FromSeconds(30)) return current.Clone();
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (DateTimeOffset.UtcNow - loadedAt < TimeSpan.FromSeconds(30)) return current.Clone();
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
            var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
            current = Parse(row?.Value);
            loadedAt = DateTimeOffset.UtcNow;
            return current.Clone();
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task SaveAsync(MonitoringSettings settings, string? actor, string? actorId, CancellationToken cancellationToken = default)
    {
        settings.Validate();
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
        var previous = Parse(row?.Value);
        var json = JsonSerializer.Serialize(settings, Json);
        if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
        else { row.Value = json; row.UpdatedAt = DateTimeOffset.UtcNow; row.UpdatedBy = actor; }
        await db.SaveChangesAsync(cancellationToken);
        current = settings.Clone();
        loadedAt = DateTimeOffset.UtcNow;
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit && MonitoringSettings.DescribeChanges(previous, settings) is { } changes)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = actor ?? "system", ActorId = actorId, Action = "monitoring-settings.updated", Target = Key,
                Details = changes.Length > 2000 ? changes[..2000] : changes,
            }, cancellationToken);
        }
    }

    /// <summary>
    /// Reads stored settings. Settings saved before the request analytics had their own tiers (one minute and one hourly
    /// retention for resources and requests) keep those periods for the request tiers, so an upgrade never shortens them.
    /// </summary>
    internal static MonitoringSettings Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new MonitoringSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<MonitoringSettings>(json, Json) ?? new MonitoringSettings();
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return settings;
            bool Has(string name) => document.RootElement.EnumerateObject().Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (!Has(nameof(MonitoringSettings.RequestMinuteRetentionDays))) settings.RequestMinuteRetentionDays = settings.RawMetricsRetentionDays;
            if (!Has(nameof(MonitoringSettings.RequestHourRetentionDays))) settings.RequestHourRetentionDays = Math.Max(settings.RollupRetentionDays, settings.RequestMinuteRetentionDays);
            if (!Has(nameof(MonitoringSettings.DayRollupRetentionDays))) settings.DayRollupRetentionDays = Math.Max(settings.DayRollupRetentionDays, settings.RollupRetentionDays);
            if (!Has(nameof(MonitoringSettings.RequestDayRetentionDays))) settings.RequestDayRetentionDays = Math.Max(settings.RequestDayRetentionDays, settings.RequestHourRetentionDays);
            return settings;
        }
        catch (JsonException) { return new MonitoringSettings(); }
    }
}
