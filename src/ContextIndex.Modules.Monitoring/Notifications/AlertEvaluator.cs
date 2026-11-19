using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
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
    ILogger<AlertEvaluator> logger) : BackgroundService
{
    private DateTimeOffset lastEmbeddingCheck = DateTimeOffset.MinValue;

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
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task EvaluateOnceAsync(CancellationToken cancellationToken)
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
            return;
        }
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
                null, cancellationToken);
        }
        if (latest?.Memory.HostUsedPercent is { } memory && memory >= settings.MemoryWarningPercent)
        {
            var key = "system:" + NotificationKinds.MemoryHigh;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.MemoryHigh, "warning", "High memory use",
                string.Create(CultureInfo.InvariantCulture, $"Host memory is {memory:0}% used (threshold {settings.MemoryWarningPercent:0}%). ContextIndex working set: {latest.Memory.ProcessWorkingSetBytes / 1_048_576} MB."),
                null, cancellationToken);
        }
        if (latest?.Disk?.FreePercent is { } free && free <= settings.DiskFreeWarningPercent)
        {
            var key = "system:" + NotificationKinds.DiskLow;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.DiskLow, free < settings.DiskFreeWarningPercent / 2 ? "critical" : "warning", "Low disk space",
                string.Create(CultureInfo.InvariantCulture, $"Only {free:0.#}% ({(latest.Disk.FreeBytes ?? 0) / 1_073_741_824.0:0.#} GB) is free on the volume of the data directory (threshold {settings.DiskFreeWarningPercent:0}%)."),
                null, cancellationToken);
        }
        foreach (var kind in new[] { NotificationKinds.CpuHigh, NotificationKinds.MemoryHigh, NotificationKinds.DiskLow })
            await notifications.ResolveAsync("system:" + kind, active, cancellationToken);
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
                    "The last indexing run failed. Open the run log for details.", project.Id, cancellationToken);
            }
            else if (run.FilesFailed > 0)
            {
                var key = $"project:{project.Id}:{NotificationKinds.IndexingFileErrors}";
                fileErrorKeys.Add(key);
                await notifications.RaiseAsync(key, NotificationKinds.IndexingFileErrors, "warning", $"{run.FilesFailed} file(s) of {project.Name} failed",
                    $"The last indexing run completed with {run.FilesFailed} failed file(s); they are retried by the next run.", project.Id, cancellationToken);
            }
        }
        await notifications.ResolveAsync("project:", failedKeys.Concat(fileErrorKeys).Concat(await StaleAsync(services, notifications, cancellationToken))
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
                $"The last successful indexing run finished {age}.", project.ProjectId, cancellationToken);
        }
        return keys;
    }

    private async Task EvaluateRequestsAsync(IMonitoringDb db, NotificationService notifications, MonitoringSettings settings, CancellationToken cancellationToken)
    {
        await flush.FlushAsync(cancellationToken);
        var since = Resolution.Floor(DateTimeOffset.UtcNow.AddMinutes(-15), Resolution.Minute);
        var rows = await db.RequestMetrics.AsNoTracking()
            .Where(r => r.ResolutionMinutes == Resolution.Minute && r.BucketStart >= since && (r.Channel == RequestChannels.Api || r.Channel == RequestChannels.McpHttp))
            .Select(r => new { r.Channel, r.Count, r.Failures, r.Timeouts, r.AuthFailures }).ToListAsync(cancellationToken);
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
                null, cancellationToken);
        }
        var rejected = rows.Where(r => r.Channel == RequestChannels.McpHttp).Sum(r => r.AuthFailures);
        if (rejected >= settings.McpAuthFailureWarningCount)
        {
            var key = "system:" + NotificationKinds.McpAuthFailures;
            active.Add(key);
            await notifications.RaiseAsync(key, NotificationKinds.McpAuthFailures, "warning", "Rejected MCP requests",
                $"{rejected} MCP requests were rejected (401/403) in the last 15 minutes (threshold {settings.McpAuthFailureWarningCount}). Check client credentials or possible probing.",
                null, cancellationToken);
        }
        foreach (var kind in new[] { NotificationKinds.ApiErrorSpike, NotificationKinds.McpAuthFailures })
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
                problem + " Semantic search falls back to keyword search and new chunks are not embedded.", null, cancellationToken);
        }
        await notifications.ResolveAsync("system:embedding:", active, cancellationToken);
    }
}
