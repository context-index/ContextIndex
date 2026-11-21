using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Maintenance;

/// <summary>Daily retention cleanup (usage, audit, diagnostics, monitoring data) and removal of vectors of unused embedding models.</summary>
public sealed class MaintenanceService(IServiceScopeFactory scopeFactory, ILogger<MaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken); }
        catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24));
        do
        {
            try { await RunOnceAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError(ex, "Maintenance failed"); }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var settings = await scope.ServiceProvider.GetRequiredService<ISettingsStore>().GetAsync(cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var now = DateTimeOffset.UtcNow;
        var usageCutoff = now.AddDays(-settings.UsageRetentionDays);
        var auditCutoff = now.AddDays(-settings.AuditRetentionDays);
        var diagnosticsCutoff = now.AddDays(-settings.DiagnosticsRetentionDays);
        var usage = await db.UsageEvents.Where(u => u.Timestamp < usageCutoff).ExecuteDeleteAsync(cancellationToken);
        var audit = await db.AuditEvents.Where(a => a.Timestamp < auditCutoff).ExecuteDeleteAsync(cancellationToken);
        var diagnostics = await db.IndexDiagnostics.Where(d => d.CreatedAt < diagnosticsCutoff).ExecuteDeleteAsync(cancellationToken);
        var activeModels = await scope.ServiceProvider.GetRequiredService<IEmbeddingService>().GetActiveModelKeysAsync(cancellationToken);
        var vectors = await scope.ServiceProvider.GetRequiredService<IKnowledgeIndexWriter>().PruneEmbeddingsAsync(activeModels, cancellationToken);
        logger.LogInformation("Maintenance removed {Usage} usage events, {Audit} audit events, {Diagnostics} diagnostics and {Vectors} unused vectors",
            usage, audit, diagnostics, vectors);
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.Chat.Conversations.ChatRetentionService>() is { } chat)
            await chat.PurgeAsync(now, cancellationToken);
        // Chat analytics follow the usage retention (they hold no text).
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.Chat.Analytics.ChatAnalyticsService>() is { } chatAnalytics)
            await chatAnalytics.PurgeAsync(usageCutoff, cancellationToken);
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.Monitoring.MonitoringMaintenance>() is { } monitoring)
        {
            var cleaned = await monitoring.RunAsync(cancellationToken);
            logger.LogInformation("Monitoring retention removed {Minute} minute and {Hourly} hourly resource buckets, {RequestMinute} minute and " +
                                  "{RequestHourly} hourly request buckets, {Notifications} notifications and {Runs} indexing runs; cleared {Queries} query texts",
                cleaned.MinuteBuckets, cleaned.HourlyBuckets, cleaned.RequestMinuteBuckets, cleaned.RequestHourlyBuckets, cleaned.Notifications, cleaned.IndexRuns,
                cleaned.QueryTexts);
        }
    }
}
