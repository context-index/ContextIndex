// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring.Analytics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ContextIndex.Web.Observability;

/// <summary>
/// Refreshes the gauges that need the database (queue, knowledge size per project, pending embeddings, database size, health, search
/// quality, plugins) every 15 seconds while metrics are exported, from the same services the monitoring pages use, so the numbers
/// match. Nothing is queried while the export is off. Also connects the PostgreSQL pool statistics and the running runs.
/// </summary>
public sealed class TelemetryGaugeRefresher(
    IServiceScopeFactory scopes,
    TelemetryExportManager export,
    IServiceProvider services,
    ILogger<TelemetryGaugeRefresher> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        ProductMetrics.EnsureGauges();
        Func<int>? activeRuns = null;
        if (services.GetService<IIndexingCoordinator>() is { } coordinator) ProductMetrics.ActiveRunsSource = activeRuns = () => coordinator.RunningRuns.Count;
        var pools = ConnectPools();
        try
        {
            using var timer = new PeriodicTimer(Interval);
            do
            {
                if (!export.Status.Active || !export.Status.Metrics) continue;
                try { ProductMetrics.Snapshot = await RefreshAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                catch (Exception ex) { logger.LogDebug(ex, "Refreshing the exported gauges failed"); }
            }
            while (await WaitAsync(timer, stoppingToken));
        }
        finally
        {
            // The gauges are process-wide: a stopped host gives its sources up (they hold its services; tests run several hosts in one process).
            if (activeRuns is not null && ReferenceEquals(ProductMetrics.ActiveRunsSource, activeRuns)) ProductMetrics.ActiveRunsSource = null;
            if (pools is not null) ProductMetrics.ReleasePoolSource(pools);
        }
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken token)
    {
        try { return await timer.WaitForNextTickAsync(token); }
        catch (OperationCanceledException) { return false; }
    }

    internal async Task<ProductGaugeSnapshot> RefreshAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        var admin = AccessScope.LocalAdministrator("telemetry");
        var projects = await sp.GetRequiredService<IndexingAnalyticsService>().GetManyAsync(admin, null, 0, cancellationToken);
        long? databaseSize = null;
        try { databaseSize = (await sp.GetRequiredService<IKnowledgeIndexReader>().GetStorageInfoAsync(cancellationToken)).DatabaseSizeBytes; }
        catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogDebug(ex, "Database size unavailable"); }
        double? health = null;
        if (sp.GetService<HealthCheckService>() is { } checks)
        {
            var report = await checks.CheckHealthAsync(cancellationToken);
            health = report.Status switch { HealthStatus.Healthy => 1, HealthStatus.Degraded => 0.5, _ => 0 };
        }
        var quality = new Dictionary<string, double>(StringComparer.Ordinal);
        var references = (await sp.GetRequiredService<SearchQualityService>().ListReferenceQueriesAsync(cancellationToken)).Where(r => r.LastEvaluatedAt is not null).ToList();
        if (references.Count > 0)
        {
            quality["hit_at_1"] = references.Count(r => r.LastRank is 1) / (double)references.Count;
            quality["hit_at_3"] = references.Count(r => r.LastRank is >= 1 and <= 3) / (double)references.Count;
            quality["hit_at_10"] = references.Count(r => r.LastRank is >= 1 and <= 10) / (double)references.Count;
            quality["mrr"] = references.Average(r => r.LastRank is >= 1 and <= 10 ? 1.0 / r.LastRank.Value : 0);
        }
        // Manual backups run in the CLI. The shared audit log records verified backups from either process.
        var lastBackup = await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents
            .Where(e => e.Action == "backup.created" && e.Success).OrderByDescending(e => e.Id)
            .Select(e => (DateTimeOffset?)e.Timestamp).FirstOrDefaultAsync(cancellationToken);
        var plugins = services.GetService<PluginRuntime>()?.Describe() ?? [];
        return new ProductGaugeSnapshot
        {
            QueuedIndexingRuns = projects.Sum(p => p.Freshness.QueuedRuns),
            PendingEmbeddings = projects.Sum(p => p.Files.PendingEmbeddings),
            DatabaseSizeBytes = databaseSize,
            LastVerifiedBackupUnixSeconds = lastBackup?.ToUnixTimeSeconds(),
            Health = health,
            Projects = projects.Select(p => new ProjectKnowledgeSize(p.ProjectId, p.Files.Indexed, p.Content.Chunks, p.Content.Entities, p.Content.Relations)).ToList(),
            SearchQuality = quality,
            PluginsLoaded = plugins.Count(p => p.State == PluginRuntimeState.Active),
            PluginsFailed = plugins.Count(p => p.State == PluginRuntimeState.Failed),
            WatchProblems = services.GetService<IIndexingCoordinator>()?.WatchProblems.Count ?? 0,
        };
    }

    /// <summary>db.client.connection.* from the Npgsql pool statistics of this process (the numbers of Administration → Database connections).</summary>
    private Func<IReadOnlyList<PoolSnapshot>>? ConnectPools()
    {
        if (services.GetService<IPostgresConnectionInspector>() is not { } inspector || services.GetService<EffectiveDatabase>() is not { } database
            || services.GetService<ContextIndexOptions>() is not { } options) return null;
        var postgres = database.Provider == DatabaseProvider.PostgreSql;
        var managementServer = postgres ? inspector.Server(database.ConnectionString) : null;
        var managementDatabase = postgres ? inspector.Database(database.ConnectionString) : null;
        var managementMax = postgres ? inspector.Settings(database.ConnectionString).MaxPoolSize : 0;
        var perDatabase = Math.Clamp(options.Storage.PostgresMaxPoolSizePerDatabase, 1, 100);
        Func<IReadOnlyList<PoolSnapshot>> source = () =>
        {
            var usage = inspector.PoolUsage();
            if (usage.Count == 0) return [];
            bool Shared(PoolUsage u) => postgres && u.KnowledgeStore && !u.SchemaOwner && string.Equals(u.Server, managementServer, StringComparison.OrdinalIgnoreCase)
                                       && u.Database == managementDatabase;
            var groups = new (string Pool, IReadOnlyList<PoolUsage> Items, int Max)[]
            {
                ("management", usage.Where(u => !u.KnowledgeStore).ToList(), managementMax),
                ("shared-knowledge", usage.Where(Shared).ToList(), perDatabase),
                ("project-databases", usage.Where(u => u.KnowledgeStore && !u.SchemaOwner && !Shared(u)).ToList(), 0),
                ("schema-owner", usage.Where(u => u.SchemaOwner).ToList(), 0),
            };
            return groups.Where(g => g.Items.Count > 0)
                .Select(g => new PoolSnapshot(g.Pool, g.Items.Sum(i => i.InUse), g.Items.Sum(i => i.Idle), g.Max > 0 ? g.Max : g.Items.Count * (g.Pool == "schema-owner" ? 1 : perDatabase)))
                .ToList();
        };
        ProductMetrics.SetPoolSource(source);
        return source;
    }
}
