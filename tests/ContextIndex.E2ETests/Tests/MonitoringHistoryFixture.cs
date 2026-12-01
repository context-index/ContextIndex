// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.E2ETests.Tests;

public sealed class MonitoringHistoryFixture : SeededServerFixture
{
    private static readonly string[] Metrics =
    [
        ResourceMetrics.HostCpuPercent, ResourceMetrics.ProcessCpuPercent, ResourceMetrics.HostMemoryUsedBytes, ResourceMetrics.DiskActivePercent,
        ResourceMetrics.NetworkReceiveBytesPerSecond, ResourceMetrics.GpuUtilizationPercent,
    ];

    /// <summary>A year of daily rollups for this server's instance (a smooth seasonal pattern).</summary>
    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        var instance = app.Services.GetRequiredService<MonitoringInstance>().Name;
        await app.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IMonitoringDb>();
            var now = DateTimeOffset.UtcNow;
            var today = Resolution.Floor(now, Resolution.Day);
            // The template and live sampler can both contribute real buckets, including yesterday's
            // when setup crosses midnight. Preserve them and seed completed historical days only.
            var existing = (await db.MetricSamples.AsNoTracking()
                .Where(m => m.ResolutionMinutes == Resolution.Day && m.Instance == instance && m.BucketStart < today)
                .Select(m => new { m.Metric, m.BucketStart }).ToListAsync())
                .Select(m => (m.Metric, m.BucketStart)).ToHashSet();
            foreach (var metric in Metrics)
            {
                var scale = metric switch
                {
                    ResourceMetrics.HostMemoryUsedBytes => 16e9 / 100,
                    ResourceMetrics.NetworkReceiveBytesPerSecond => 2e6 / 100,
                    _ => 1.0,
                };
                for (var d = 2; d < 400; d++)
                {
                    var day = today.AddDays(-d);
                    if (existing.Contains((metric, day))) continue;
                    var average = (35 + 20 * Math.Sin(d / 58.0) + (metric == ResourceMetrics.ProcessCpuPercent ? -25 : 0)) * scale;
                    db.MetricSamples.Add(new MetricSample
                    {
                        ResolutionMinutes = Resolution.Day, BucketStart = day, Instance = instance, Metric = metric, Count = 86_400, Sum = Math.Max(1, average) * 86_400,
                        Min = Math.Max(0, average - 20 * scale), Max = average + 30 * scale, P95 = average + 18 * scale,
                    });
                }
            }
            await db.SaveChangesAsync();
        });
    }
}
