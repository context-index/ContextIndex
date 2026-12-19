// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Maintenance;

/// <summary>
/// Daily retention cleanup (usage, diagnostics, chat, monitoring data) and removal of vectors of unused embedding models. Audit entries
/// are only deleted when an administrator turned that on (AuditRetentionDays &gt; 0, confirmed twice); every cleanup is audited.
/// </summary>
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
        var audit = scope.ServiceProvider.GetService<IAuditLog>();
        var now = DateTimeOffset.UtcNow;
        var usageCutoff = now.AddDays(-settings.UsageRetentionDays);
        var diagnosticsCutoff = now.AddDays(-settings.DiagnosticsRetentionDays);
        var usage = await db.UsageEvents.Where(u => u.Timestamp < usageCutoff).ExecuteDeleteAsync(cancellationToken);
        if (settings.AuditRetentionDays > 0)
        {
            var auditCutoff = now.AddDays(-settings.AuditRetentionDays);
            var purged = await db.AuditEvents.Where(a => a.Timestamp < auditCutoff).ExecuteDeleteAsync(cancellationToken);
            logger.LogInformation("Maintenance removed {Audit} audit events older than {Days} days", purged, settings.AuditRetentionDays);
            if (purged > 0 && audit is not null)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = AuditActor.System.Actor, Action = "audit.purged", Target = "audit",
                    Details = $"deleted: {purged}; older than: {auditCutoff:yyyy-MM-dd HH:mm}Z; AuditRetentionDays: {settings.AuditRetentionDays}",
                }, cancellationToken);
        }
        var diagnostics = await db.IndexDiagnostics.Where(d => d.CreatedAt < diagnosticsCutoff).ExecuteDeleteAsync(cancellationToken);
        var activeModels = await scope.ServiceProvider.GetRequiredService<IEmbeddingService>().GetActiveModelKeysAsync(cancellationToken);
        // Vector space versions that are building, ready or retired (zero-downtime model switch) keep their vectors.
        if (scope.ServiceProvider.GetService<Extensions.VectorSpaceService>() is { } vectorSpaces)
            activeModels = activeModels.Concat(await vectorSpaces.RetainedModelKeysAsync(cancellationToken)).Distinct(StringComparer.Ordinal).ToList();
        var vectors = await scope.ServiceProvider.GetRequiredService<IKnowledgeIndexWriter>().PruneEmbeddingsAsync(activeModels, cancellationToken);
        logger.LogInformation("Maintenance removed {Usage} usage events, {Diagnostics} diagnostics and {Vectors} unused vectors", usage, diagnostics, vectors);
        var removed = new List<string> { $"usage events: {usage}", $"indexing diagnostics: {diagnostics}", $"unused vectors: {vectors}" };
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.Chat.Conversations.ChatRetentionService>() is { } chat)
            removed.Add($"chat: {await chat.PurgeAsync(now, cancellationToken)}");
        // Chat analytics follow the usage retention (they hold no text).
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.Chat.Analytics.ChatAnalyticsService>() is { } chatAnalytics)
            removed.Add($"chat analytics: {await chatAnalytics.PurgeAsync(usageCutoff, cancellationToken)}");
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.Monitoring.MonitoringMaintenance>() is { } monitoring)
        {
            var cleaned = await monitoring.RunAsync(cancellationToken);
            logger.LogInformation("Monitoring retention removed {Minute} minute and {Hourly} hourly resource buckets, {RequestMinute} minute and " +
                                  "{RequestHourly} hourly request buckets, {Notifications} notifications and {Runs} indexing runs; cleared {Queries} query texts",
                cleaned.MinuteBuckets, cleaned.HourlyBuckets, cleaned.RequestMinuteBuckets, cleaned.RequestHourlyBuckets, cleaned.Notifications, cleaned.IndexRuns,
                cleaned.QueryTexts);
            removed.Add($"monitoring buckets: {cleaned.MinuteBuckets + cleaned.HourlyBuckets + cleaned.RequestMinuteBuckets + cleaned.RequestHourlyBuckets}");
            removed.Add($"notifications: {cleaned.Notifications}");
            removed.Add($"indexing runs: {cleaned.IndexRuns}");
            removed.Add($"query texts cleared: {cleaned.QueryTexts}");
        }
        // The client agent's content store: expired sessions, staging, unreferenced blobs (audited itself as agent.blobs-collected).
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.ClientSync.ClientSyncMaintenance>() is { } clientSync)
        {
            var collected = await clientSync.RunAsync(cancellationToken);
            removed.Add($"client agent blobs: {collected.BlobsRemoved}");
            removed.Add($"client agent sync sessions: {await clientSync.PurgeSessionsAsync(usageCutoff, cancellationToken)}");
        }
        // Browser connect requests of the client agent a day after they expired (decided or not).
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.ClientSync.AgentConnectService>() is { } connect)
            removed.Add($"client agent connect requests: {await connect.CleanupAsync(cancellationToken)}");
        // Client agent devices not seen for the policy's inactivity period are revoked, the owners of devices not seen for the policy's
        // warning period are told, and the areas of deleted users whose offboarding retention ended are deleted (each audited itself).
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.ClientSync.AgentDeviceService>() is { } agentDevices)
            removed.Add($"client agent devices revoked for inactivity: {await agentDevices.RevokeInactiveAsync(cancellationToken)}");
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.ClientSync.ClientAgentAlerts>() is { } agentAlerts)
            await agentAlerts.CheckStaleDevicesAsync(cancellationToken);
        if (scope.ServiceProvider.GetService<ContextIndex.Modules.ClientSync.PersonalAreaAdministration>() is { } personalAreas)
            removed.Add($"personal areas deleted after offboarding: {await personalAreas.DeleteDueAsync(cancellationToken)}");
        if (audit is not null)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = AuditActor.System.Actor, Action = "maintenance.retention-completed", Target = "retention", Details = string.Join("; ", removed),
            }, cancellationToken);
    }
}
