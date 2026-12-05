// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Plugins.Licensing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Plugins;

/// <summary>
/// Watches the installed plugin licenses (web host only, offline: no network access): notifies administrators before a license
/// expires (at the configured warning period, 7 days and 1 day before; once per threshold) and when a license stops being fully valid
/// (grace period, expired, no seat, e-mail mismatch, clock turned back, invalid; at most daily per state). Once a day it adds the
/// anonymous license meters to the usage statistics (state, days-to-expiry and seat buckets; first-party or third-party).
/// </summary>
public sealed class PluginLicenseMonitor(IServiceScopeFactory scopes, INotificationPublisher notifications, ILogger<PluginLicenseMonitor> logger,
    FeatureUsageCounters? usage = null, TimeProvider? time = null) : BackgroundService
{
    public const string Link = "/admin/plugins#licenses";
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private DateOnly? lastSnapshot;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), time ?? TimeProvider.System, stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await CheckAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Checking the plugin licenses failed; trying again in an hour");
                }
                await Task.Delay(Interval, time ?? TimeProvider.System, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    /// <summary>One pass over the installed licenses (tests call it directly). Returns the number of notifications raised.</summary>
    public async Task<int> CheckAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        // Plugins whose licence check got no answer yet (or that were never checked, or reported "invalid", also the state of a check that
        // failed) are checked again, with or without an installed licence.
        if (scope.ServiceProvider.GetService<PluginRuntime>() is { } runtime) await runtime.RunUnreportedLicenseChecksAsync("hourly pass", cancellationToken);
        var service = scope.ServiceProvider.GetRequiredService<PluginLicenseService>();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var entries = await service.ListAsync(cancellationToken);
        var raised = 0;
        foreach (var (pluginId, license) in entries)
        {
            if (Notification(pluginId, license) is { } notification)
            {
                await notifications.PublishAsync(notification, cancellationToken);
                raised++;
            }
        }
        var today = DateOnly.FromDateTime((time ?? TimeProvider.System).GetUtcNow().UtcDateTime);
        if (usage is not null && lastSnapshot != today)
        {
            lastSnapshot = today;
            var official = PluginTrustStore.OfficialKey?.Fingerprint;
            var keys = (await db.PluginLicenses.AsNoTracking().Where(l => l.RemovedAt == null).Select(l => new { l.PluginId, l.Content }).ToListAsync(cancellationToken))
                .ToDictionary(l => l.PluginId, l => LicenseVerifier.Peek(Encoding.UTF8.GetBytes(l.Content)).Document?.KeyFingerprint, StringComparer.Ordinal);
            foreach (var (pluginId, license) in entries)
            {
                usage.Count(FeatureUsageKeys.Feature, "plugin-license.state." + LicenseUsage.StateBucket(license.Lifecycle));
                usage.Count(FeatureUsageKeys.Feature, "plugin-license.expiry." + LicenseUsage.ExpiryBucket(license.DaysLeft));
                usage.Count(FeatureUsageKeys.Feature, official is not null && keys.GetValueOrDefault(pluginId) == official
                    ? "plugin-license.installed.first-party" : "plugin-license.installed.third-party");
            }
        }
        return raised;
    }

    /// <summary>The notification a license calls for now, or null.</summary>
    internal static NotificationEvent? Notification(string pluginId, PluginLicenseInfo license)
    {
        if (!license.Installed) return null;
        var state = license.Lifecycle ?? PluginLicenseLifecycle.Unchecked;
        var licenseId = license.LicenseId ?? "";
        if (state == PluginLicenseLifecycle.ExpiringSoon && license.DaysLeft is { } days && license.ExpiresAt is { } expires)
        {
            // One notification per threshold: the configured warning period, then 7 days and 1 day before the expiry.
            var threshold = new[] { license.ExpiryWarningDays, 7, 1 }.Where(t => t >= days).DefaultIfEmpty(license.ExpiryWarningDays).Min();
            var date = expires.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return new NotificationEvent
            {
                Type = NotificationEventTypes.PluginLicenseExpiring,
                Severity = days <= 7 ? NotificationSeverity.Warning : NotificationSeverity.Info,
                Title = $"The license of {pluginId} expires in {Math.Max(days, 0)} day(s)",
                Body = $"It expires on {date}. Apply the renewed license file on the plugins page; no reinstallation is needed.",
                Arguments = [pluginId, Math.Max(days, 0).ToString(CultureInfo.InvariantCulture), date],
                Link = Link,
                DedupKey = $"{NotificationEventTypes.PluginLicenseExpiring}|{pluginId}|{licenseId}|{threshold}",
                DedupWindow = TimeSpan.FromDays(400),
                Data = new Dictionary<string, string> { ["plugin"] = pluginId, ["state"] = state },
            };
        }
        if (state is PluginLicenseStates.Valid or PluginLicenseLifecycle.ExpiringSoon or PluginLicenseLifecycle.Unchecked or PluginLicenseStates.Missing) return null;
        var message = license.Status?.Message ?? license.HostMessage ?? state;
        if (message.Length > 300) message = message[..300];
        return new NotificationEvent
        {
            Type = NotificationEventTypes.PluginLicenseProblem,
            Severity = state is PluginLicenseStates.Grace or PluginLicenseStates.RefreshRequired or PluginLicenseStates.NotYetValid
                ? NotificationSeverity.Warning : NotificationSeverity.Critical,
            Title = $"License problem of {pluginId}: {state}",
            Body = message,
            Arguments = [pluginId, state, message],
            Link = Link,
            DedupKey = $"{NotificationEventTypes.PluginLicenseProblem}|{pluginId}|{licenseId}|{state}",
            DedupWindow = TimeSpan.FromDays(1),
            Data = new Dictionary<string, string> { ["plugin"] = pluginId, ["state"] = state },
        };
    }
}

/// <summary>
/// Runs the licence check of every plugin loaded at startup once the host's services exist (in the background; the host does not wait). Before
/// this, a licensed plugin would stay unusable until its licence was uploaded or the hourly pass covered it; a free plugin with a licence guard
/// needs no licence at all (<see cref="PluginRuntime.RequiresLicense"/>). A check that is still due afterwards (no answer, or "invalid", which is
/// also what a check that failed while the host was busy starting reports) is repeated after <see cref="RetryDelays"/>; the hourly pass
/// (<see cref="PluginLicenseMonitor"/>) covers the rest.
/// </summary>
public sealed class PluginLicenseStartupChecks(PluginRuntime runtime, ILogger<PluginLicenseStartupChecks> logger, TimeProvider? time = null) : IHostedService
{
    /// <summary>The pauses before each repetition of the startup pass; a repetition checks what is still due (<see cref="PluginRuntime.LicenseChecksDue"/>).</summary>
    internal IReadOnlyList<TimeSpan> RetryDelays { get; init; } = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(40)];

    // Not disposed: a token source without a timer holds nothing to release, and StopAsync may run after the container's disposal.
    private readonly CancellationTokenSource stopping = new();
    private Task? running;

    /// <summary>The startup pass and its repetitions (tests await it).</summary>
    internal Task? Running => running;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!runtime.Options.Enabled) return Task.CompletedTask;
        running = Task.Run(async () =>
        {
            try
            {
                await runtime.RunUnreportedLicenseChecksAsync("startup", stopping.Token);
                foreach (var delay in RetryDelays)
                {
                    // A repetition with nothing due checks nothing.
                    await Task.Delay(delay, time ?? TimeProvider.System, stopping.Token);
                    await runtime.RunUnreportedLicenseChecksAsync("startup (repeated)", stopping.Token);
                }
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested) { }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "The licence checks of the plugins loaded at startup failed"); }
        }, CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await stopping.CancelAsync();
        if (running is not null) await Task.WhenAny(running, Task.Delay(Timeout.Infinite, cancellationToken)).ConfigureAwait(false);
    }
}
