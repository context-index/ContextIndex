// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Globalization;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>The savings facts of one day (document <c>extension-points.savings.yyyy-MM-dd</c>).</summary>
public sealed class SavingsDay
{
    public List<SavingsFact> Facts { get; set; } = [];
}

/// <summary>
/// The free core metering of the savings report: hands every <see cref="SavingsObservation"/> to the token analytics (one record per call,
/// <see cref="TokenAnalytics.TokenAnalyticsRecorder"/>) and aggregates it in memory, merges the aggregates every few minutes into one
/// document per day in the management database (no content, no queries; user ids stay local), deletes days older than the usage retention,
/// delivers new aggregates to the <c>savings-report</c> plugins and answers the read API.
/// </summary>
public sealed class SavingsMeter(ExtensionStateStore state, IExtensionPointResolver resolver, IServiceScopeFactory scopes, ILogger<SavingsMeter> logger,
    ExtensionUsageMeter? meter = null, TimeProvider? time = null, TokenAnalytics.TokenAnalyticsRecorder? tokens = null) : ISavingsMeter
{
    public const string DocumentPrefix = "savings.";
    public const int MaxDays = 400;

    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<(string Day, string Channel, string Operation, string? Project, string? User), Totals> pending = new();
    private readonly SemaphoreSlim flushGate = new(1, 1);

    private sealed class Totals
    {
        public long Calls, ContextTokens, NaiveTokens, NaiveCalls, DurationMs;
    }

    public void Record(SavingsObservation observation)
    {
        // The per-request record of the token analytics (counts only; queued, written in batches off the request path).
        tokens?.Record(observation, TokenUsageClientContext.For(observation.Channel, observation.UserId));
        var day = clock.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var key = (day, Clip(observation.Channel, 16), Clip(observation.Operation, 64), observation.ProjectId is null ? null : Clip(observation.ProjectId, 100),
            observation.UserId is null ? null : Clip(observation.UserId, 100));
        var totals = pending.GetOrAdd(key, _ => new Totals());
        Interlocked.Increment(ref totals.Calls);
        Interlocked.Add(ref totals.ContextTokens, Math.Max(0, observation.ContextTokens));
        if (observation.NaiveTokens is { } naive)
        {
            Interlocked.Add(ref totals.NaiveTokens, Math.Max(0, naive));
            Interlocked.Increment(ref totals.NaiveCalls);
        }
        Interlocked.Add(ref totals.DurationMs, Math.Max(0, observation.DurationMs));
    }

    /// <summary>Merges the pending aggregates into the day documents and hands them to the savings-report plugins.</summary>
    public async Task FlushAsync(CancellationToken cancellationToken)
    {
        await flushGate.WaitAsync(cancellationToken);
        try
        {
            var taken = new List<SavingsFact>();
            foreach (var key in pending.Keys.ToList())
                if (pending.TryRemove(key, out var t))
                    taken.Add(new SavingsFact(key.Day, key.Channel, key.Operation, key.Project, key.User, t.Calls, t.ContextTokens, t.NaiveTokens, t.NaiveCalls, t.DurationMs));
            if (taken.Count == 0) return;
            foreach (var day in taken.GroupBy(f => f.Day))
                await state.UpdateAsync<SavingsDay>(DocumentPrefix + day.Key, "system", document =>
                {
                    foreach (var fact in day)
                    {
                        var index = document.Facts.FindIndex(f => f.Channel == fact.Channel && f.Operation == fact.Operation && f.ProjectId == fact.ProjectId && f.UserId == fact.UserId);
                        document.Facts.Add(index < 0 ? fact : Add(document.Facts[index], fact));
                        if (index >= 0) document.Facts.RemoveAt(index);
                    }
                    return document;
                }, cancellationToken);
            foreach (var provider in resolver.ResolveAll<ISavingsReportProvider>(PluginExtensionPoints.SavingsReport))
            {
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    timeout.CancelAfter(TimeSpan.FromSeconds(30));
                    await Task.Run(() => provider.Extension.OnFactsAsync(taken, timeout.Token), timeout.Token).WaitAsync(timeout.Token);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException && !cancellationToken.IsCancellationRequested)
                {
                    resolver.ReportFallback(PluginExtensionPoints.SavingsReport, provider.Key, "Delivering the facts failed: " + ex.GetType().Name);
                }
            }
        }
        finally
        {
            flushGate.Release();
        }
    }

    /// <summary>The facts of a period (administrators), optionally of one project; totals per day, channel and operation unless per user.</summary>
    public async Task<IReadOnlyList<SavingsFact>> ListAsync(AccessScope scope, DateOnly from, DateOnly to, string? projectId, bool perUser, CancellationToken cancellationToken)
    {
        PluginAccess.EnsureAdministrator(scope);
        if (to < from || to.DayNumber - from.DayNumber > MaxDays)
            throw new ArgumentException($"The period must be at most {MaxDays} days and 'to' must not be before 'from'.");
        await FlushAsync(cancellationToken);
        var facts = new List<SavingsFact>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            var document = await state.GetAsync<SavingsDay>(DocumentPrefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), cancellationToken);
            facts.AddRange(document.Facts.Where(f => projectId is null || f.ProjectId == projectId));
        }
        if (perUser) return facts;
        return facts.GroupBy(f => (f.Day, f.Channel, f.Operation, f.ProjectId))
            .Select(g => g.Aggregate(new SavingsFact(g.Key.Day, g.Key.Channel, g.Key.Operation, g.Key.ProjectId, null, 0, 0, 0, 0, 0), Add) with { UserId = null })
            .OrderBy(f => f.Day, StringComparer.Ordinal).ThenBy(f => f.Channel, StringComparer.Ordinal).ThenBy(f => f.Operation, StringComparer.Ordinal).ToList();
    }

    /// <summary>Deletes the day documents older than the usage retention and counts yesterday's totals in the usage statistics (buckets only).</summary>
    public async Task MaintainAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
        var cutoff = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-Math.Clamp(settings.UsageRetentionDays, 1, MaxDays));
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var prefix = ExtensionStateStore.KeyPrefix + DocumentPrefix;
        var keys = await db.Settings.Where(s => s.Key.StartsWith(prefix)).Select(s => s.Key).ToListAsync(cancellationToken);
        var old = keys.Where(k => DateOnly.TryParseExact(k[prefix.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d < cutoff).ToList();
        if (old.Count > 0) await db.Settings.Where(s => old.Contains(s.Key)).ExecuteDeleteAsync(cancellationToken);
        var yesterday = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var facts = (await state.GetAsync<SavingsDay>(DocumentPrefix + yesterday, cancellationToken)).Facts;
        if (facts.Count > 0 && meter is not null)
        {
            meter.Count("savings.context-tokens." + ExtensionUsageMeter.TokenBucket(facts.Sum(f => f.ContextTokens)));
            meter.Count("savings.naive-tokens." + ExtensionUsageMeter.TokenBucket(facts.Sum(f => f.NaiveTokens)));
        }
        logger.LogDebug("Savings metering removed {Days} day documents older than {Cutoff}", old.Count, cutoff);
    }

    private static SavingsFact Add(SavingsFact a, SavingsFact b) => a with
    {
        Calls = a.Calls + b.Calls, ContextTokens = a.ContextTokens + b.ContextTokens, NaiveTokens = a.NaiveTokens + b.NaiveTokens, NaiveCalls = a.NaiveCalls + b.NaiveCalls,
        DurationMs = a.DurationMs + b.DurationMs,
    };

    private static string Clip(string value, int max) => value.Length > max ? value[..max] : value;
}

/// <summary>Flushes the savings facts every five minutes and at shutdown, and maintains them daily (web host).</summary>
public sealed class SavingsMeterService(SavingsMeter meter, ILogger<SavingsMeterService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        var lastMaintenance = DateTimeOffset.MinValue;
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await meter.FlushAsync(stoppingToken);
                    if (DateTimeOffset.UtcNow - lastMaintenance > TimeSpan.FromDays(1))
                    {
                        await meter.MaintainAsync(stoppingToken);
                        lastMaintenance = DateTimeOffset.UtcNow;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "Writing the savings facts failed");
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        try { await meter.FlushAsync(cancellationToken); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Flushing the savings facts at shutdown failed"); }
        await base.StopAsync(cancellationToken);
    }
}
