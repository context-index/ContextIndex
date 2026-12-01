// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Monitoring.Notifications;

/// <summary>
/// Evaluates alert thresholds every minute (web host): indexing failures and stale indexes, embedding provider
/// availability (every 5 minutes), database connectivity, CPU / memory / disk, HTTP API error spikes and rejected MCP
/// requests. Raises deduplicated notifications and resolves them when the condition clears.
/// </summary>
public sealed class AlertEvaluator(
    IServiceScopeFactory scopeFactory,
    ResourceMonitor resources,
    NotificationCenter center,
    TelemetryFlushService flush,
    IMonitoringSettingsStore settingsStore,
    ILogger<AlertEvaluator> logger,
    INotificationPublisher? publisher = null) : BackgroundService
{
    // One evaluation at a time: the minute timer and Evaluate now (administrators) both run it. Two at once each found no open notification
    // for a condition and raised it twice, and wrote the state below concurrently.
    private readonly SemaphoreSlim evaluating = new(1, 1);
    private DateTimeOffset lastEmbeddingCheck = DateTimeOffset.MinValue;
    private bool databaseDown;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken); }
        catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try { await EvaluateOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogWarning(ex, "Alert evaluation failed"); }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    /// <summary>
    /// The next tick, or false once the service is stopped: stopping ends the loop instead of failing it. A failed background service of a
    /// host that is not shutting down stops the whole host (stopping only this service, as a test does, did that).
    /// </summary>
    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken cancellationToken)
    {
        try { return await timer.WaitForNextTickAsync(cancellationToken); }
        catch (OperationCanceledException) { return false; }
    }

    /// <summary>Evaluates every alert now; waits for an evaluation that is already running.</summary>
    public async Task EvaluateOnceAsync(CancellationToken cancellationToken)
    {
        await evaluating.WaitAsync(cancellationToken);
        try
        {
            await EvaluateCoreAsync(cancellationToken);
        }
        finally
        {
            evaluating.Release();
        }
    }

    private async Task EvaluateCoreAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.AlertsEnabled) return;
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IMonitoringDb>();
        const string databaseKey = "system:" + NotificationKinds.DatabaseUnreachable;
        bool reachable;
        try { reachable = await db.CanConnectAsync(cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException) { reachable = false; }
        if (!reachable)
        {
            center.Raise(databaseKey, new NotificationItem
            {
                Kind = NotificationKinds.DatabaseUnreachable, Severity = "critical", Title = "Database unreachable",
                Message = "The application database does not answer. Indexing, search and sign-in fail until it is reachable again.",
                CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow, Occurrences = 1, Transient = true,
            });
            if (!databaseDown && publisher is not null)
                // Kept in memory by the publisher until the database answers again (e-mail and webhooks then report the outage).
                await publisher.PublishAsync(new NotificationEvent
                {
                    Type = NotificationKinds.DatabaseUnreachable, Severity = NotificationSeverity.Critical, Title = "Database unreachable",
                    Body = "The application database did not answer. Indexing, search and sign-in failed until it was reachable again.",
                    Link = NotificationService.LinkFor(NotificationKinds.DatabaseUnreachable, null), DedupKey = databaseKey, ShownInBell = true,
                }, cancellationToken);
            databaseDown = true;
            return;
        }
        databaseDown = false;
        center.Resolve(databaseKey);

        var notifications = scope.ServiceProvider.GetRequiredService<NotificationService>();
        await EvaluateResourcesAsync(notifications, settings, cancellationToken);
        await EvaluateIndexingAsync(scope.ServiceProvider, notifications, cancellationToken);
        await EvaluateRequestsAsync(db, notifications, settings, cancellationToken);
        if (DateTimeOffset.UtcNow - lastEmbeddingCheck >= TimeSpan.FromMinutes(5))
        {
            lastEmbeddingCheck = DateTimeOffset.UtcNow;
            await EvaluateEmbeddingsAsync(scope.ServiceProvider, notifications, cancellationToken);
        }
    }

    private async Task EvaluateResourcesAsync(NotificationService notifications, MonitoringSettings settings, CancellationToken cancellationToken)
    {
        var recent = resources.Recent(TimeSpan.FromMinutes(5));
        var latest = resources.Latest;
        var active = new HashSet<string>(StringComparer.Ordinal);
        var cpu = recent.Where(s => s.Cpu.HostPercent is not null).Select(s => s.Cpu.HostPercent!.Value).ToList();
        if (cpu.Count >= 3 && cpu.Average() >= settings.CpuWarningPercent)
        {
            var key = "system:" + NotificationKinds.CpuHigh;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.CpuHigh, "warning", "High CPU use",
                string.Create(CultureInfo.InvariantCulture, $"Host CPU averaged {cpu.Average():0}% over 5 minutes (threshold {settings.CpuWarningPercent:0}%). ContextIndex process: {latest?.Cpu.ProcessPercent:0}%."),
                null, [N(cpu.Average()), N(settings.CpuWarningPercent), N(latest?.Cpu.ProcessPercent ?? 0)], cancellationToken);
        }
        if (latest?.Memory.HostUsedPercent is { } memory && memory >= settings.MemoryWarningPercent)
        {
            var key = "system:" + NotificationKinds.MemoryHigh;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.MemoryHigh, "warning", "High memory use",
                string.Create(CultureInfo.InvariantCulture, $"Host memory is {memory:0}% used (threshold {settings.MemoryWarningPercent:0}%). ContextIndex working set: {latest.Memory.ProcessWorkingSetBytes / 1_048_576} MB."),
                null, [N(memory), N(settings.MemoryWarningPercent), N(latest.Memory.ProcessWorkingSetBytes / 1_048_576.0)], cancellationToken);
        }
        if (latest?.Disk?.FreePercent is { } free && free <= settings.DiskFreeWarningPercent)
        {
            var key = "system:" + NotificationKinds.DiskLow;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.DiskLow, free < settings.DiskFreeWarningPercent / 2 ? "critical" : "warning", "Low disk space",
                string.Create(CultureInfo.InvariantCulture, $"Only {free:0.#}% ({(latest.Disk.FreeBytes ?? 0) / 1_073_741_824.0:0.#} GB) is free on the volume of the data directory (threshold {settings.DiskFreeWarningPercent:0}%)."),
                null, [N(free, "0.#"), N((latest.Disk.FreeBytes ?? 0) / 1_073_741_824.0, "0.#"), N(settings.DiskFreeWarningPercent)], cancellationToken);
        }
        if (settings.DiskFreeAllVolumes && latest is not null)
        {
            foreach (var volume in latest.Volumes.Where(v => !v.IsDataVolume && v.TotalBytes > 0))
            {
                var freePercent = 100.0 * volume.FreeBytes / volume.TotalBytes;
                if (freePercent > settings.DiskFreeWarningPercent) continue;
                var key = "system:" + NotificationKinds.DiskLow + ":" + volume.Name;
                active.Add(key);
                await notifications.RaiseAsync(key, NotificationKinds.DiskLow, freePercent < settings.DiskFreeWarningPercent / 2 ? "critical" : "warning", "Low disk space",
                    string.Create(CultureInfo.InvariantCulture, $"Only {freePercent:0.#}% ({volume.FreeBytes / 1_073_741_824.0:0.#} GB) is free on {volume.Name} (threshold {settings.DiskFreeWarningPercent:0}%)."),
                    null, [N(freePercent, "0.#"), N(volume.FreeBytes / 1_073_741_824.0, "0.#"), N(settings.DiskFreeWarningPercent)], cancellationToken);
            }
        }
        await EvaluateDevicesAsync(notifications, settings, recent, latest, active, cancellationToken);
        foreach (var kind in new[]
                 {
                     NotificationKinds.CpuHigh, NotificationKinds.MemoryHigh, NotificationKinds.DiskLow, NotificationKinds.DiskBusy, NotificationKinds.NetworkErrors,
                     NotificationKinds.GpuMemoryHigh, NotificationKinds.TemperatureHigh,
                 })
            await notifications.ResolveAsync("system:" + kind, active, cancellationToken);
    }

    /// <summary>Optional device thresholds (0 = off): disk active time, network errors and temperature over 5 minutes; GPU memory now.</summary>
    internal static async Task EvaluateDevicesAsync(NotificationService notifications, MonitoringSettings settings, IReadOnlyList<ResourceSnapshot> recent,
        ResourceSnapshot? latest, HashSet<string> active, CancellationToken cancellationToken)
    {
        if (settings.DiskActiveWarningPercent > 0)
        {
            foreach (var disk in recent.SelectMany(s => s.Disks).Where(d => d.ActivePercent is not null).GroupBy(d => d.Name, StringComparer.Ordinal))
            {
                var values = disk.Select(d => d.ActivePercent!.Value).ToList();
                if (values.Count < 3 || values.Average() < settings.DiskActiveWarningPercent) continue;
                var key = "system:" + NotificationKinds.DiskBusy + ":" + disk.Key;
                active.Add(key);
                await notifications.RaiseAsync(key, NotificationKinds.DiskBusy, "warning", "Disk busy",
                    string.Create(CultureInfo.InvariantCulture, $"Disk {disk.Key} was active {values.Average():0}% of the time over 5 minutes (threshold {settings.DiskActiveWarningPercent:0}%)."),
                    null, [disk.Key, N(values.Average()), N(settings.DiskActiveWarningPercent)], cancellationToken);
            }
        }
        if (settings.NetworkErrorsWarningPerMinute > 0)
        {
            foreach (var nic in recent.SelectMany(s => s.Network).Where(n => n.ErrorsPerSecond is not null).GroupBy(n => n.Name, StringComparer.Ordinal))
            {
                var perMinute = nic.Average(n => n.ErrorsPerSecond!.Value) * 60;
                if (nic.Count() < 3 || perMinute < settings.NetworkErrorsWarningPerMinute) continue;
                var key = "system:" + NotificationKinds.NetworkErrors + ":" + nic.Key;
                active.Add(key);
                await notifications.RaiseAsync(key, NotificationKinds.NetworkErrors, "warning", "Network errors",
                    string.Create(CultureInfo.InvariantCulture, $"Interface {nic.Key} reported {perMinute:0.#} errors per minute over 5 minutes (threshold {settings.NetworkErrorsWarningPerMinute:0.#})."),
                    null, [nic.Key, N(perMinute, "0.#"), N(settings.NetworkErrorsWarningPerMinute, "0.#")], cancellationToken);
            }
        }
        if (settings.GpuMemoryWarningPercent > 0 && latest is not null)
        {
            foreach (var gpu in latest.Gpus.Where(g => g.MemoryUsedPercent is not null && g.MemoryUsedPercent >= settings.GpuMemoryWarningPercent))
            {
                var key = "system:" + NotificationKinds.GpuMemoryHigh + ":" + gpu.Name;
                active.Add(key);
                await notifications.RaiseAsync(key, NotificationKinds.GpuMemoryHigh, "warning", "GPU memory almost full",
                    string.Create(CultureInfo.InvariantCulture, $"{gpu.Name} uses {gpu.MemoryUsedPercent:0}% of its dedicated memory ({(gpu.MemoryUsedBytes ?? 0) / 1_073_741_824.0:0.#} of {(gpu.MemoryTotalBytes ?? 0) / 1_073_741_824.0:0.#} GB; threshold {settings.GpuMemoryWarningPercent:0}%)."),
                    null, [gpu.Name, N(gpu.MemoryUsedPercent ?? 0), N(settings.GpuMemoryWarningPercent)], cancellationToken);
            }
        }
        if (settings.TemperatureWarningCelsius > 0)
        {
            var sensors = recent.SelectMany(s => s.Temperatures.Select(t => (t.Name, t.Celsius))
                    .Concat(s.Gpus.Where(g => g.TemperatureCelsius is not null).Select(g => (g.Name, g.TemperatureCelsius!.Value))))
                .GroupBy(t => t.Name, StringComparer.Ordinal);
            foreach (var sensor in sensors)
            {
                var values = sensor.Select(t => t.Item2).ToList();
                if (values.Count < 3 || values.Average() < settings.TemperatureWarningCelsius) continue;
                var key = "system:" + NotificationKinds.TemperatureHigh + ":" + sensor.Key;
                active.Add(key);
                await notifications.RaiseAsync(key, NotificationKinds.TemperatureHigh, values.Average() >= settings.TemperatureWarningCelsius + 10 ? "critical" : "warning",
                    "High temperature",
                    string.Create(CultureInfo.InvariantCulture, $"{sensor.Key} averaged {values.Average():0} °C over 5 minutes (threshold {settings.TemperatureWarningCelsius:0} °C)."),
                    null, [sensor.Key, N(values.Average()), N(settings.TemperatureWarningCelsius)], cancellationToken);
            }
        }
    }

    private static async Task EvaluateIndexingAsync(IServiceProvider services, NotificationService notifications, CancellationToken cancellationToken)
    {
        var db = services.GetRequiredService<IMonitoringDb>();
        var projects = await services.GetRequiredService<IProjectsDb>().Projects.AsNoTracking().Where(p => p.Enabled)
            .Select(p => new { p.Id, p.Name }).ToListAsync(cancellationToken);
        var ids = projects.Select(p => p.Id).ToList();
        var lastRuns = (await db.IndexRuns.AsNoTracking().Where(r => ids.Contains(r.ProjectId) && r.FinishedAt != null)
                .Select(r => new { r.ProjectId, r.Id, r.Status, r.FinishedAt, r.FilesFailed, r.Error }).ToListAsync(cancellationToken))
            .GroupBy(r => r.ProjectId).ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.FinishedAt).First());
        var failedKeys = new HashSet<string>(StringComparer.Ordinal);
        var fileErrorKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var project in projects)
        {
            if (!lastRuns.TryGetValue(project.Id, out var run)) continue;
            if (run.Status == IndexRunStatus.Failed)
            {
                var key = $"project:{project.Id}:{NotificationKinds.IndexingFailed}";
                failedKeys.Add(key);
                await notifications.RaiseAsync(key, NotificationKinds.IndexingFailed, "critical", $"Indexing of {project.Name} failed",
                    "The last indexing run failed. Open the run log for details.", project.Id, [project.Name], cancellationToken);
            }
            else if (run.FilesFailed > 0)
            {
                var key = $"project:{project.Id}:{NotificationKinds.IndexingFileErrors}";
                fileErrorKeys.Add(key);
                await notifications.RaiseAsync(key, NotificationKinds.IndexingFileErrors, "warning", $"{run.FilesFailed} file(s) of {project.Name} failed",
                    $"The last indexing run completed with {run.FilesFailed} failed file(s); they are retried by the next run.", project.Id,
                    [project.Name, run.FilesFailed.ToString(CultureInfo.InvariantCulture)], cancellationToken);
            }
        }
        // Projects in watch mode whose folders are not watched (watching could not be set up or stopped): only the log said so before.
        var watchKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var problem in services.GetService<IIndexingCoordinator>()?.WatchProblems ?? [])
        {
            if (projects.FirstOrDefault(p => p.Id == problem.ProjectId) is not { } project) continue;
            var key = $"project:{project.Id}:{NotificationKinds.IndexingWatchFailed}";
            watchKeys.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.IndexingWatchFailed, "warning", $"Watching {project.Name} for changes failed",
                problem.Message, project.Id, [project.Name, problem.Message], cancellationToken);
        }
        await notifications.ResolveAsync("project:", failedKeys.Concat(fileErrorKeys).Concat(watchKeys).Concat(await StaleAsync(services, notifications, cancellationToken))
            .ToHashSet(StringComparer.Ordinal), cancellationToken);
    }

    private static async Task<HashSet<string>> StaleAsync(IServiceProvider services, NotificationService notifications, CancellationToken cancellationToken)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var analytics = await services.GetRequiredService<IndexingAnalyticsService>()
            .GetManyAsync(AccessScope.LocalAdministrator("monitoring"), null, 0, cancellationToken);
        foreach (var project in analytics.Where(p => p.Freshness.Stale))
        {
            var key = $"project:{project.ProjectId}:{NotificationKinds.IndexStale}";
            keys.Add(key);
            var age = project.Freshness.AgeHours is { } hours ? string.Create(CultureInfo.InvariantCulture, $"{hours:0} hours ago") : "never";
            await notifications.RaiseAsync(key, NotificationKinds.IndexStale, "warning", $"Index of {project.Name} is stale",
                $"The last successful indexing run finished {age}.", project.ProjectId,
                [project.Name, project.Freshness.AgeHours is { } h ? N(h) : "–"], cancellationToken);
        }
        return keys;
    }

    private async Task EvaluateRequestsAsync(IMonitoringDb db, NotificationService notifications, MonitoringSettings settings, CancellationToken cancellationToken)
    {
        await flush.FlushAsync(cancellationToken);
        var since = Resolution.Floor(DateTimeOffset.UtcNow.AddMinutes(-15), Resolution.Minute);
        var rows = await db.RequestMetrics.AsNoTracking()
            .Where(r => r.ResolutionMinutes == Resolution.Minute && r.BucketStart >= since && (r.Channel == RequestChannels.Api || r.Channel == RequestChannels.McpHttp))
            .Select(r => new { r.Channel, r.Count, r.Failures, r.Timeouts, r.AuthFailures, r.RateLimited }).ToListAsync(cancellationToken);
        var active = new HashSet<string>(StringComparer.Ordinal);
        var api = rows.Where(r => r.Channel == RequestChannels.Api).ToList();
        var total = api.Sum(r => r.Count);
        var failures = api.Sum(r => r.Failures + r.Timeouts);
        if (total >= settings.ApiErrorMinimumRequests && 100.0 * failures / total >= settings.ApiErrorRateWarningPercent)
        {
            var key = "system:" + NotificationKinds.ApiErrorSpike;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.ApiErrorSpike, "warning", "HTTP API error spike",
                string.Create(CultureInfo.InvariantCulture, $"{failures} of {total} API requests failed in the last 15 minutes ({100.0 * failures / total:0.#}%, threshold {settings.ApiErrorRateWarningPercent:0.#}%)."),
                null, [N(failures), N(total), N(100.0 * failures / total, "0.#"), N(settings.ApiErrorRateWarningPercent, "0.#")], cancellationToken);
        }
        var rejected = rows.Where(r => r.Channel == RequestChannels.McpHttp).Sum(r => r.AuthFailures);
        if (rejected >= settings.McpAuthFailureWarningCount)
        {
            var key = "system:" + NotificationKinds.McpAuthFailures;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.McpAuthFailures, "warning", "Rejected MCP requests",
                $"{rejected} MCP requests were rejected (401/403) in the last 15 minutes (threshold {settings.McpAuthFailureWarningCount}). Check client credentials or possible probing.",
                null, [N(rejected), N(settings.McpAuthFailureWarningCount)], cancellationToken);
        }
        var limited = rows.Sum(r => r.RateLimited);
        if (settings.RateLimitedWarningCount > 0 && limited >= settings.RateLimitedWarningCount)
        {
            var key = "system:" + NotificationKinds.RateLimited;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.RateLimited, "warning", "Requests rejected by rate limits",
                $"{limited} API and MCP requests were rejected by the rate limits in the last 15 minutes (threshold {settings.RateLimitedWarningCount}). A client may need a higher limit, or someone is flooding the server.",
                null, [N(limited), N(settings.RateLimitedWarningCount)], cancellationToken);
        }
        foreach (var kind in new[] { NotificationKinds.ApiErrorSpike, NotificationKinds.McpAuthFailures, NotificationKinds.RateLimited })
            await notifications.ResolveAsync("system:" + kind, active, cancellationToken);
    }

    private static async Task EvaluateEmbeddingsAsync(IServiceProvider services, NotificationService notifications, CancellationToken cancellationToken)
    {
        var profiles = await services.GetRequiredService<IEmbeddingProfileStore>().ListAsync(cancellationToken);
        var used = await services.GetRequiredService<IProjectsDb>().Projects.AsNoTracking().Where(p => p.EmbeddingProfileId != null)
            .Select(p => p.EmbeddingProfileId!).Distinct().ToListAsync(cancellationToken);
        var embeddings = services.GetRequiredService<IEmbeddingService>();
        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var profile in profiles.Where(p => p.Enabled && (p.IsDefault || used.Contains(p.Id))))
        {
            string? problem;
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(15));
                var provider = await embeddings.GetProviderAsync(profile.Id, timeout.Token);
                var availability = provider is null ? null : await provider.CheckAvailabilityAsync(timeout.Token);
                problem = availability is { Available: true } ? null : availability?.Message ?? "No provider is configured.";
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                problem = ex is OperationCanceledException ? "The availability check timed out." : "The availability check failed.";
            }
            if (problem is null) continue;
            var key = "system:embedding:" + profile.Id;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.EmbeddingUnavailable, "warning", $"Embedding model '{profile.DisplayName}' unavailable",
                problem + " Semantic search falls back to keyword search and new chunks are not embedded.", null, [profile.DisplayName], cancellationToken);
        }
        await notifications.ResolveAsync("system:embedding:", active, cancellationToken);
    }

    /// <summary>A number for the localized notification templates (invariant culture; the UI formats nothing else in them).</summary>
    private static string N(double value, string format = "0") => value.ToString(format, CultureInfo.InvariantCulture);
}
