// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Events;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.UsageStatistics;

/// <summary>
/// The stored feature usage count of one key (<c>ci_feature_usage</c>) since the last report that carried it: counts only, never an
/// event, a time, a user or a page address. Every process adds its in-memory counts atomically every few minutes; a report moves them out.
/// </summary>
public sealed class FeatureUsageCount
{
    /// <summary><c>category:name</c> from the allow-list (<see cref="FeatureUsageKeys"/>).</summary>
    public string Key { get; set; } = "";
    public long Count { get; set; }

    public const int KeyLength = 128;
}

/// <summary>
/// Moves the in-memory feature usage counts (<see cref="FeatureUsageCounters"/>) into the management database and reads them for the next
/// report. One statement per key and flush (every five minutes, at shutdown, before a preview or a send), never one per use. Additions are
/// atomic (update, else insert-if-missing), so the web host, CLI commands and stdio MCP servers can add to the same rows at the same time.
/// Nothing is stored while usage statistics or their feature usage are off.
/// </summary>
public sealed class FeatureUsageStore(IServiceScopeFactory scopes, FeatureUsageCounters counters, ILogger<FeatureUsageStore> logger, PluginUsageSharing? sharing = null)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Stores the counts of this process (or drops them while the feature usage is off). Returns the number of keys stored.</summary>
    public async Task<int> FlushAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await FlushAsync(scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>(), cancellationToken);
    }

    internal async Task<int> FlushAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var settings = await ReadSettingsAsync(db, cancellationToken);
        var collecting = settings.Enabled && settings.FeatureUsage;
        counters.Enabled = collecting;
        // Every flush also refreshes this process's copy of the plugins that are excluded from the statistics (the settings page, the API or
        // another process may have changed it); their meters never reach the table.
        sharing?.Update(settings.ExcludedPlugins);
        if (!collecting) return 0;
        var drained = counters.Drain();
        var deltas = sharing?.WithoutExcluded(drained) ?? drained;
        if (deltas.Count == 0) return 0;
        try
        {
            await AddAsync(db, deltas, cancellationToken);
            return deltas.Count;
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            // Offline database, an older schema (a CLI before the web host upgraded it): keep the counts in memory (bounded) for the next try.
            counters.Restore(deltas);
            logger.LogDebug(ex, "Feature usage counts could not be stored; they are kept in memory");
            return 0;
        }
    }

    /// <summary>The stored counts (allow-listed keys with a positive count, ordinal key order).</summary>
    internal static async Task<SortedDictionary<string, long>> ReadAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var rows = await db.FeatureUsage.AsNoTracking().Where(f => f.Count > 0).ToListAsync(cancellationToken);
        var result = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var row in rows)
            if (FeatureUsageKeys.IsAllowed(row.Key)) result[row.Key] = Math.Min(row.Count, FeatureUsageKeys.MaxCount);
        return result;
    }

    /// <summary>Adds counts (one atomic statement per key: update, else insert-if-missing, else update again).</summary>
    internal static async Task AddAsync(ContextIndexDbContext db, IReadOnlyDictionary<string, long> counts, CancellationToken cancellationToken)
    {
        foreach (var (key, value) in counts)
        {
            if (value <= 0 || !FeatureUsageKeys.IsAllowed(key)) continue;
            var add = value;
            if (await db.FeatureUsage.Where(f => f.Key == key).ExecuteUpdateAsync(s => s.SetProperty(f => f.Count, f => f.Count + add), cancellationToken) > 0)
                continue;
            if (await db.InsertIfMissingAsync(new FeatureUsageCount { Key = key, Count = add }, cancellationToken)) continue;
            await db.FeatureUsage.Where(f => f.Key == key).ExecuteUpdateAsync(s => s.SetProperty(f => f.Count, f => f.Count + add), cancellationToken);
        }
    }

    /// <summary>Removes counts that a report carried (counts added meanwhile stay).</summary>
    internal static async Task SubtractAsync(ContextIndexDbContext db, IReadOnlyDictionary<string, long> counts, CancellationToken cancellationToken)
    {
        foreach (var (key, value) in counts)
        {
            var sent = value;
            await db.FeatureUsage.Where(f => f.Key == key).ExecuteUpdateAsync(s => s.SetProperty(f => f.Count, f => f.Count - sent), cancellationToken);
        }
        await db.FeatureUsage.Where(f => f.Count <= 0).ExecuteDeleteAsync(cancellationToken);
    }

    internal static Task<int> ClearAsync(ContextIndexDbContext db, CancellationToken cancellationToken) => db.FeatureUsage.ExecuteDeleteAsync(cancellationToken);

    /// <summary>
    /// The settings part of the feature section: whether SSO is on, the kinds of the configured notification channels, and the numbers of
    /// projects, users and approved plugins as ranges (exact small numbers could single out an installation).
    /// </summary>
    internal static async Task<UsageFeatureSettings> BuildSettingsAsync(IServiceProvider services, ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var options = services.GetRequiredService<ContextIndexOptions>();
        var channels = new SortedSet<string>(StringComparer.Ordinal);
        try
        {
            if (services.GetService<NotificationSettingsStore>() is { } store && await store.GetAsync(cancellationToken) is { Enabled: true } notifications)
            {
                if (notifications.Email.Enabled) channels.Add("email");
                if (notifications.Telegram.Enabled) channels.Add("telegram");
                foreach (var format in await db.NotificationWebhooks.AsNoTracking().Where(w => w.Enabled).Select(w => w.Format).Distinct().ToListAsync(cancellationToken))
                    channels.Add("webhook-" + format);
            }
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException or JsonException)
        {
            // The notification settings are optional for the report.
        }
        channels.IntersectWith(FeatureUsageKeys.NotificationChannelKinds);
        return new UsageFeatureSettings
        {
            Sso = options.Oidc.Enabled,
            NotificationChannels = channels.ToList(),
            Projects = FeatureUsageKeys.Range(await db.Projects.AsNoTracking().CountAsync(cancellationToken)),
            Users = FeatureUsageKeys.Range(await db.Users.AsNoTracking().CountAsync(cancellationToken)),
            Plugins = FeatureUsageKeys.Range(await db.PluginApprovals.AsNoTracking().CountAsync(p => p.RevokedAt == null, cancellationToken)),
        };
    }

    private async Task<UsageStatisticsSettings> ReadSettingsAsync(ContextIndexDbContext db, CancellationToken cancellationToken)
    {
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == UsageStatisticsService.SettingsKey, cancellationToken);
        if (row is null) return new UsageStatisticsSettings();
        try
        {
            return JsonSerializer.Deserialize<UsageStatisticsSettings>(row.Value, Json) ?? new UsageStatisticsSettings();
        }
        catch (JsonException)
        {
            return new UsageStatisticsSettings();
        }
    }
}

/// <summary>Counts the features behind the usage events (searches by mode, explorers, impact analysis, documents, MCP tools) and forwards them.</summary>
public sealed class FeatureCountingUsageRecorder(IUsageRecorder inner, FeatureUsageCounters counters) : IUsageRecorder
{
    public void Record(UsageEvent usageEvent)
    {
        counters.Count(FeatureUsageKeys.FromUsageEvent(usageEvent));
        inner.Record(usageEvent);
    }
}

/// <summary>Counts finished index runs by trigger (manual, schedule, watch, ...).</summary>
public sealed class FeatureUsageIndexRunCounter(FeatureUsageCounters counters) : IDomainEventHandler<IndexRunCompleted>
{
    public Task HandleAsync(IndexRunCompleted domainEvent, CancellationToken cancellationToken)
    {
        counters.Count(FeatureUsageKeys.IndexRun(domainEvent.Run.Trigger));
        return Task.CompletedTask;
    }
}

/// <summary>
/// Web host and stdio MCP server: stores the in-memory feature usage counts every five minutes and once more when the process stops (a
/// local database write; nothing is sent here). CLI commands store theirs when the command ends.
/// </summary>
public sealed class FeatureUsageFlushService(FeatureUsageStore store, TimeProvider time, ILogger<FeatureUsageFlushService> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var timer = new PeriodicTimer(Interval, time);
            while (await timer.WaitForNextTickAsync(stoppingToken)) await FlushQuietlyAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await FlushQuietlyAsync(cancellationToken);
    }

    private async Task FlushQuietlyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await store.FlushAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Storing the feature usage counts failed; they are kept in memory");
        }
    }
}
