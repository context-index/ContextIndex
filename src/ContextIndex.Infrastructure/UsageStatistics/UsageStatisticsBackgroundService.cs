// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// Web host only. Every five minutes: seals the closed hours and prunes old buckets (while enabled), and sends once the daily send is due
/// (the first one a random 5–30 minutes after the start, then every 24 hours plus up to an hour of jitter; after a failure 15 minutes
/// doubling to 12 hours). There is deliberately no send on shutdown: stopping must stay fast and work offline, and the next start
/// catches up because unsent buckets stay stored.
/// </summary>
public sealed class UsageStatisticsBackgroundService(UsageStatisticsService service, TimeProvider time, ILogger<UsageStatisticsBackgroundService> logger)
    : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), time, stoppingToken);
            using var timer = new PeriodicTimer(Interval, time);
            do
            {
                try
                {
                    await TickAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "Usage statistics maintenance failed; it is retried in {Minutes} minutes", Interval.TotalMinutes);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
        }
    }

    internal async Task TickAsync(CancellationToken cancellationToken)
    {
        var settings = await service.GetSettingsAsync(cancellationToken);
        if (!settings.Enabled) return;
        await service.SealAsync(cancellationToken);
        await service.PruneAsync(cancellationToken);
        if (service.Endpoint is null) return;
        var due = await service.EnsureScheduleAsync(cancellationToken);
        if (due is { } at && at <= service.Clock.GetUtcNow()) await service.SendAsync(manual: false, "system", null, cancellationToken);
    }
}
