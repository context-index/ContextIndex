// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Notifications.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Notifications.Delivery;

/// <summary>
/// Background delivery (web host): claims due outbox rows with a lease (several instances never send the same row), sends them
/// (four at a time), retries temporary failures with exponential backoff up to the configured number of attempts, recovers rows
/// whose lease expired (a crashed instance), stores events that waited for the database, polls Telegram for verification codes
/// while codes are pending and purges the delivery log after its retention.
/// </summary>
public sealed class NotificationDispatcher(
    IServiceScopeFactory scopeFactory,
    NotificationSettingsStore settingsStore,
    DeliveryExecutor executor,
    NotificationPublisher publisher,
    TelegramVerification telegram,
    NotificationSignal signal,
    NotificationOptions options,
    TimeProvider time,
    ILogger<NotificationDispatcher> logger) : BackgroundService
{
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);
    private DateTimeOffset lastRetention = DateTimeOffset.MinValue;
    private DateTimeOffset lastTelegramPoll = DateTimeOffset.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(options.DispatchIntervalSeconds, 1, 300));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await publisher.FlushPendingAsync(stoppingToken);
                while (await RunOnceAsync(stoppingToken) > 0)
                {
                }
                await MaintainAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Notification dispatch failed");
            }
            try { await signal.WaitAsync(interval, stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Claims and sends the due deliveries (at most 25); returns how many were processed.</summary>
    public async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        List<(long Id, string Status, int Attempts)> due;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
            due = (await db.NotificationDeliveries.AsNoTracking()
                    .Where(d => ((d.Status == DeliveryStatus.Pending || d.Status == DeliveryStatus.Retrying) && d.NextAttemptAt <= now)
                                || (d.Status == DeliveryStatus.Sending && d.LockedUntil < now))
                    .OrderBy(d => d.NextAttemptAt).Take(25)
                    .Select(d => new { d.Id, d.Status, d.Attempts }).ToListAsync(cancellationToken))
                .Select(d => (d.Id, d.Status, d.Attempts)).ToList();
        }
        if (due.Count == 0) return 0;
        await Parallel.ForEachAsync(due, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellationToken },
            async (item, ct) => await ProcessAsync(item.Id, item.Status, item.Attempts, ct));
        return due.Count;
    }

    private async Task ProcessAsync(long id, string status, int attempts, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var now = time.GetUtcNow();
        var leaseEnd = now + Lease;
        // Claim: only one dispatcher wins the conditional update.
        var claimed = await db.NotificationDeliveries.Where(d => d.Id == id && d.Status == status && d.Attempts == attempts)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DeliveryStatus.Sending).SetProperty(d => d.LockedUntil, leaseEnd).SetProperty(d => d.UpdatedAt, now),
                cancellationToken);
        if (claimed != 1) return;
        var delivery = await db.NotificationDeliveries.FirstAsync(d => d.Id == id, cancellationToken);
        await DeliverAsync(db, delivery, cancellationToken);
    }

    /// <summary>One attempt of a claimed delivery; records the outcome (sent, retrying with backoff, or failed).</summary>
    internal async Task<DeliveryResult> DeliverAsync(INotificationsDb db, NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        DeliveryResult result;
        var deliveryStarted = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(90));
            result = await executor.ExecuteAsync(delivery, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            result = DeliveryResult.Transient("The attempt timed out.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Delivery {Id} on {Channel} failed unexpectedly", delivery.Id, delivery.Channel);
            result = DeliveryResult.Transient("Unexpected error (see the server log).");
        }
        var settings = await settingsStore.GetAsync(cancellationToken);
        var now = time.GetUtcNow();
        delivery.Attempts++;
        delivery.UpdatedAt = now;
        delivery.LockedUntil = null;
        if (result.Success)
        {
            delivery.Status = DeliveryStatus.Sent;
            delivery.SentAt = now;
            delivery.LastError = null;
        }
        else if (!result.Permanent && delivery.Attempts < settings.Delivery.MaxAttempts)
        {
            delivery.Status = DeliveryStatus.Retrying;
            delivery.NextAttemptAt = now + DeliveryBackoff.DelayAfter(delivery.Attempts, Random.Shared.NextDouble(), result.RetryAfter);
            delivery.LastError = result.Error;
        }
        else
        {
            delivery.Status = DeliveryStatus.Failed;
            delivery.LastError = result.Error;
            logger.LogWarning("Notification delivery {Id} ({Type}, {Channel}) failed: {Error}", delivery.Id, delivery.EventType, delivery.Channel, result.Error);
        }
        ContextIndex.Core.Diagnostics.ProductMetrics.Delivery(delivery.Channel, delivery.Status, System.Diagnostics.Stopwatch.GetElapsedTime(deliveryStarted).TotalSeconds);
        await db.SaveChangesAsync(CancellationToken.None);
        if (delivery.Status == DeliveryStatus.Failed)
            await AuditAsync(new Core.Auditing.AuditEvent
            {
                Actor = Core.Auditing.AuditActor.System.Actor, Action = "notifications.delivery-failed", Success = false,
                Target = delivery.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Details = $"type: {delivery.EventType}; channel: {delivery.Channel}; to: {delivery.Target}; attempts: {delivery.Attempts}; error: {result.Error}",
            });
        return result;
    }

    private async Task MaintainAsync(CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        if (now - lastTelegramPoll >= TimeSpan.FromSeconds(10))
        {
            lastTelegramPoll = now;
            try { await telegram.PollIfPendingAsync(cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogDebug(ex, "Telegram verification poll failed"); }
        }
        if (now - lastRetention < TimeSpan.FromHours(1)) return;
        lastRetention = now;
        await PurgeAsync(now, cancellationToken);
    }

    /// <summary>Deletes finished deliveries older than the retention.</summary>
    public async Task<int> PurgeAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var cutoff = now.AddDays(-settings.Delivery.RetentionDays);
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var deleted = await db.NotificationDeliveries
            .Where(d => d.CreatedAt < cutoff && (d.Status == DeliveryStatus.Sent || d.Status == DeliveryStatus.Failed || d.Status == DeliveryStatus.Suppressed))
            .ExecuteDeleteAsync(cancellationToken);
        if (deleted > 0)
            await AuditAsync(new Core.Auditing.AuditEvent
            {
                Actor = Core.Auditing.AuditActor.System.Actor, Action = "notifications.deliveries-pruned", Target = "deliveries",
                Details = $"deleted: {deleted}; older than {settings.Delivery.RetentionDays} days",
            });
        return deleted;
    }

    /// <summary>Writes a system audit entry; a failing audit log never stops the delivery loop.</summary>
    private async Task AuditAsync(Core.Auditing.AuditEvent auditEvent)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<Core.Auditing.IAuditLog>() is { } audit) await audit.WriteAsync(auditEvent, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Audit entry {Action} could not be written", auditEvent.Action); }
    }
}
