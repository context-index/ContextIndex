// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Threading.Channels;
using ContextIndex.Core.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Reports;

/// <summary>Persistence surface owned by the Reports module.</summary>
public interface IReportsDb
{
    DbSet<UsageEvent> UsageEvents { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Non-blocking usage recorder: events are buffered in memory and flushed in batches by a background service,
/// so retrieval latency never depends on metrics persistence.
/// </summary>
public sealed class UsageRecorder : IUsageRecorder
{
    private readonly Channel<UsageEvent> channel = Channel.CreateBounded<UsageEvent>(new BoundedChannelOptions(10_000)
    {
        FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true,
    });

    public ChannelReader<UsageEvent> Reader => channel.Reader;

    public void Record(UsageEvent usageEvent)
    {
        if (usageEvent.Detail?.Length > 500) usageEvent.Detail = usageEvent.Detail[..500];
        if (usageEvent.Operation is "search" or "quick_search")
            ContextIndex.Core.Diagnostics.ProductMetrics.Search(usageEvent.Mode, usageEvent.Channel, usageEvent.Success, usageEvent.ResultCount, usageEvent.DurationMs / 1000.0);
        channel.Writer.TryWrite(usageEvent);
    }
}

public sealed class UsageFlushService(UsageRecorder recorder, IServiceScopeFactory scopeFactory, ILogger<UsageFlushService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var buffer = new List<UsageEvent>(256);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await recorder.Reader.WaitToReadAsync(stoppingToken)) break;
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                while (buffer.Count < 1000 && recorder.Reader.TryRead(out var item)) buffer.Add(item);
                await FlushAsync(buffer, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Persisting usage metrics failed; {Count} events dropped", buffer.Count);
                buffer.Clear();
            }
        }
        while (recorder.Reader.TryRead(out var item)) buffer.Add(item);
        try { await FlushAsync(buffer, CancellationToken.None); }
        catch (Exception ex) { logger.LogDebug(ex, "Final usage flush failed"); }
    }

    private async Task FlushAsync(List<UsageEvent> buffer, CancellationToken cancellationToken)
    {
        if (buffer.Count == 0) return;
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IReportsDb>();
        db.UsageEvents.AddRange(buffer);
        await db.SaveChangesAsync(cancellationToken);
        buffer.Clear();
    }
}
