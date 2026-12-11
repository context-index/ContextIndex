// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring.Analytics;

/// <summary>
/// One kind of stored history and what keeping it costs: rows per day (measured over the last days, or an estimate when
/// nothing was recorded yet), estimated bytes per row including indexes, and the retention in effect. The page multiplies
/// rows per day, retention and bytes per row while the administrator edits a retention, so the effect is visible before saving.
/// </summary>
public sealed record RetentionItem
{
    /// <summary>resource.minute, resource.hour, resource.day, requests.minute, requests.hour, requests.day, usage, indexRuns,
    /// notifications, audit, chat.usage or chat.conversations (an extension's own key otherwise).</summary>
    public required string Key { get; init; }
    public double RowsPerDay { get; init; }
    public int BytesPerRow { get; init; }
    public int RetentionDays { get; init; }
    /// <summary>The rows per day were measured (false: estimated from what is collected).</summary>
    public bool Measured { get; init; }
    /// <summary>Where the retention is edited when it is not a monitoring setting (application-relative URL).</summary>
    public string? SettingsUrl { get; init; }
    /// <summary>Rows written in the last 7 days (the basis of <see cref="RowsPerDay"/>).</summary>
    public long Rows { get; init; }

    /// <summary>Estimated size when <paramref name="days"/> days are kept (0 or less: unlimited, null).</summary>
    public long? EstimatedBytes(int days) => days <= 0 ? null : (long)Math.Round(RowsPerDay * days * BytesPerRow);
}

public sealed record StorageEstimate
{
    public required string DatabaseProvider { get; init; }
    public IReadOnlyList<RetentionItem> Items { get; init; } = [];
    public DateTimeOffset MeasuredAt { get; init; }
}

/// <summary>Further stored histories with their own retention (contributed by other layers, e.g. chat).</summary>
public interface IRetentionVolumeSource
{
    Task<IReadOnlyList<RetentionItem>> GetAsync(DateTimeOffset now, bool postgres, CancellationToken cancellationToken);
}

/// <summary>
/// Measures how fast each kind of monitoring history grows (rows per day over the last 7 days, from indexed counts) and
/// estimates the storage each retention choice costs. Row sizes are averages including the indexes of the table (PostgreSQL
/// rows carry a larger header and are aligned, hence the factor); they are estimates, not the size of the database file.
/// </summary>
public sealed class StorageEstimateService(IMonitoringDb db, IMonitoringSettingsStore settingsStore, ISettingsStore systemSettings, IMonitoringHostInfo host,
    IEnumerable<IRetentionVolumeSource> sources)
{
    private static readonly TimeSpan Window = TimeSpan.FromDays(7);

    /// <summary>Bytes per row on SQLite (row plus index entries); PostgreSQL: × <see cref="PostgresFactor"/>.</summary>
    public const int MetricRowBytes = 110;
    public const int RequestRowBytes = 330;
    public const int UsageRowBytes = 260;
    public const int IndexRunRowBytes = 900;
    public const int DiagnosticRowBytes = 350;
    public const int NotificationRowBytes = 450;
    public const int AuditRowBytes = 420;
    public const double PostgresFactor = 1.35;

    public static int Bytes(int sqliteBytes, bool postgres) => postgres ? (int)Math.Round(sqliteBytes * PostgresFactor) : sqliteBytes;

    public async Task<StorageEstimate> GetAsync(CancellationToken cancellationToken, DateTimeOffset? now = null)
    {
        var at = now ?? DateTimeOffset.UtcNow;
        var settings = await settingsStore.GetAsync(cancellationToken);
        var system = await systemSettings.GetAsync(cancellationToken);
        var postgres = host.DatabaseProvider.Contains("postgres", StringComparison.OrdinalIgnoreCase);
        var items = new List<RetentionItem>();

        // Resource history: every tier holds one row per collected metric and bucket.
        var collected = await db.MetricSamples.AsNoTracking()
            .Where(m => m.ResolutionMinutes == Resolution.Hour && m.BucketStart >= at.AddDays(-2)).Select(m => m.Metric).Distinct().CountAsync(cancellationToken);
        var metrics = collected > 0 ? collected : ResourceMetrics.All.Count;
        foreach (var (tier, key, days, perDay) in new[]
                 {
                     (Resolution.Minute, "resource.minute", settings.RawMetricsRetentionDays, 1440.0),
                     (Resolution.Hour, "resource.hour", settings.RollupRetentionDays, 24.0),
                     (Resolution.Day, "resource.day", settings.DayRollupRetentionDays, 1.0),
                 })
        {
            var (rate, rows, measured) = await RateAsync(db.MetricSamples.Where(m => m.ResolutionMinutes == tier).Select(m => m.BucketStart), at, tier, cancellationToken);
            items.Add(new RetentionItem
            {
                Key = key, RowsPerDay = measured ? rate : metrics * perDay, BytesPerRow = Bytes(MetricRowBytes, postgres), RetentionDays = days, Measured = measured,
                Rows = rows,
            });
        }
        foreach (var (tier, key, days) in new[]
                 {
                     (Resolution.Minute, "requests.minute", settings.RequestMinuteRetentionDays),
                     (Resolution.Hour, "requests.hour", settings.RequestHourRetentionDays),
                     (Resolution.Day, "requests.day", settings.RequestDayRetentionDays),
                 })
        {
            var (rate, rows, measured) = await RateAsync(db.RequestMetrics.Where(r => r.ResolutionMinutes == tier).Select(r => r.BucketStart), at, tier, cancellationToken);
            items.Add(new RetentionItem { Key = key, RowsPerDay = rate, BytesPerRow = Bytes(RequestRowBytes, postgres), RetentionDays = days, Measured = measured, Rows = rows });
        }

        var usage = await RateAsync(db.UsageEvents.Select(u => u.Timestamp), at, 0, cancellationToken);
        items.Add(new RetentionItem
        {
            Key = "usage", RowsPerDay = usage.Rate, BytesPerRow = Bytes(UsageRowBytes, postgres), RetentionDays = system.UsageRetentionDays, Measured = usage.Measured,
            Rows = usage.Rows, SettingsUrl = "/admin/settings",
        });

        var runs = await RateAsync(db.IndexRuns.Select(r => r.QueuedAt), at, 0, cancellationToken);
        var diagnosticsSince = at - Window;
        var diagnostics = await db.IndexDiagnostics.Where(d => d.CreatedAt >= diagnosticsSince).LongCountAsync(cancellationToken);
        var perRun = runs.Rows == 0 ? 0 : Math.Min(diagnostics / (double)runs.Rows, 10_000);
        items.Add(new RetentionItem
        {
            Key = "indexRuns", RowsPerDay = runs.Rate, BytesPerRow = Bytes((int)Math.Round(IndexRunRowBytes + perRun * DiagnosticRowBytes), postgres),
            RetentionDays = settings.IndexRunRetentionDays, Measured = runs.Measured, Rows = runs.Rows,
        });

        var notifications = await RateAsync(db.Notifications.Select(n => n.CreatedAt), at, 0, cancellationToken);
        items.Add(new RetentionItem
        {
            Key = "notifications", RowsPerDay = notifications.Rate, BytesPerRow = Bytes(NotificationRowBytes, postgres), RetentionDays = settings.NotificationRetentionDays,
            Measured = notifications.Measured, Rows = notifications.Rows,
        });

        var audit = await RateAsync(db.AuditEvents.Select(a => a.Timestamp), at, 0, cancellationToken);
        items.Add(new RetentionItem
        {
            Key = "audit", RowsPerDay = audit.Rate, BytesPerRow = Bytes(AuditRowBytes, postgres), RetentionDays = system.AuditRetentionDays, Measured = audit.Measured,
            Rows = audit.Rows, SettingsUrl = "/admin/settings",
        });

        foreach (var source in sources) items.AddRange(await source.GetAsync(at, postgres, cancellationToken));
        return new StorageEstimate { DatabaseProvider = host.DatabaseProvider, Items = items, MeasuredAt = at };
    }

    /// <summary>
    /// Rows per day of a table or tier: rows of the last 7 days divided by the days they span (from the oldest of them, at least
    /// one bucket), plus the total number of rows. Not measured when there are no rows yet.
    /// </summary>
    public static async Task<(double Rate, long Rows, bool Measured)> RateAsync(IQueryable<DateTimeOffset> timestamps, DateTimeOffset now, int bucketMinutes,
        CancellationToken cancellationToken)
    {
        // Only the last 7 days are counted (an index range): counting a table of years would make the settings page slow.
        var since = now - Window;
        var recent = await timestamps.Where(t => t >= since).LongCountAsync(cancellationToken);
        if (recent == 0) return (0, 0, await timestamps.AnyAsync(cancellationToken));
        var total = recent;
        var oldest = await timestamps.Where(t => t >= since).MinAsync(cancellationToken);
        // A day bucket counts for a whole day (its rows describe it); a fresh install spans at least one hour.
        var span = now - oldest;
        var minimum = TimeSpan.FromMinutes(Math.Max(60, bucketMinutes));
        if (span < minimum) span = minimum;
        return (recent / span.TotalDays, total, true);
    }
}
