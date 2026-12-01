// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Monitoring;

/// <summary>Compact live resource indicator (navbar).</summary>
public sealed record ResourceIndicator
{
    public DateTimeOffset Timestamp { get; init; }
    public double? CpuPercent { get; init; }
    public double? ProcessCpuPercent { get; init; }
    public double? MemoryUsedPercent { get; init; }
    public long? MemoryUsedBytes { get; init; }
    public long? MemoryTotalBytes { get; init; }
    public long ProcessMemoryBytes { get; init; }
    public double? GpuPercent { get; init; }
    public bool GpuAvailable { get; init; }
    /// <summary>The busiest NPU's utilization (null: no NPU, or it reports none). The top bar shows it while NPU acceleration is active.</summary>
    public double? NpuPercent { get; init; }
    /// <summary>All shown network interfaces (bytes per second).</summary>
    public double? NetworkReceiveBytesPerSecond { get; init; }
    public double? NetworkSendBytesPerSecond { get; init; }
    /// <summary>Active time of the busiest physical disk.</summary>
    public double? DiskActivePercent { get; init; }
    /// <summary>Seconds between resource samples.</summary>
    public int SampleIntervalSeconds { get; init; }
    public int ActiveIndexingRuns { get; init; }
    /// <summary>ok, warning (a threshold is exceeded) or unknown (no sample yet / monitoring disabled).</summary>
    public string Status { get; init; } = "unknown";
}

public sealed record ProjectsOverview(int Total, int Enabled, int Indexed, int Stale, int Failing, int Running, int Queued);

public sealed record KnowledgeTotals(long Documents, long Chunks, long EmbeddedChunks, long Entities, long Relations, long UnresolvedRelations, long ContentBytes);

public sealed record IndexHealth(int RunsLast24h, int FailedRunsLast24h, int FileErrorsLast24h, long PendingEmbeddings, DateTimeOffset? LastSuccessfulIndex);

public sealed record ActivitySummary(RequestStats ApiLastHour, RequestStats McpLastHour, RequestStats ApiLast24h, RequestStats McpLast24h, int McpActiveStdioSessions,
    int McpActiveHttpClients);

public sealed record StorageSummary(string Provider, long? DatabaseSizeBytes, long? ModelsBytes, long? DataDirectoryFreeBytes);

public sealed record OperationsDashboard
{
    public DateTimeOffset GeneratedAt { get; init; } = DateTimeOffset.UtcNow;
    public required string Version { get; init; }
    public required string DeploymentMode { get; init; }
    public double UptimeSeconds { get; init; }
    public bool MonitoringEnabled { get; init; }
    public required ProjectsOverview Projects { get; init; }
    public required KnowledgeTotals Knowledge { get; init; }
    public required IndexHealth Indexing { get; init; }
    public required ActivitySummary Activity { get; init; }
    public required ResourceIndicator Resources { get; init; }
    public ResourceSnapshot? ResourceDetails { get; init; }
    public required StorageSummary Storage { get; init; }
    public required NotificationList Notifications { get; init; }
}

/// <summary>Aggregated data for the operations dashboard and the navbar resource indicator (administrators).</summary>
public sealed class OperationsService(
    ResourceMonitor monitor,
    MonitoringOptions options,
    IMonitoringSettingsStore settings,
    IMonitoringHostInfo host,
    IMonitoringDb db,
    IKnowledgeIndexReader reader,
    IndexingAnalyticsService indexing,
    RequestAnalyticsService requests,
    NotificationService notifications,
    IIndexingCoordinator? coordinator = null)
{
    public async Task<ResourceIndicator> GetIndicatorAsync(CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        var snapshot = Current();
        if (snapshot is null) return new ResourceIndicator { Timestamp = DateTimeOffset.UtcNow, ActiveIndexingRuns = coordinator?.RunningRuns.Count ?? 0 };
        var warning = snapshot.Cpu.HostPercent >= current.CpuWarningPercent || snapshot.Memory.HostUsedPercent >= current.MemoryWarningPercent
                      || snapshot.Disk?.FreePercent <= current.DiskFreeWarningPercent
                      || (current.TemperatureWarningCelsius > 0 && snapshot.TemperatureMaxCelsius >= current.TemperatureWarningCelsius)
                      || (current.GpuMemoryWarningPercent > 0 && snapshot.Gpus.Any(g => g.MemoryUsedPercent >= current.GpuMemoryWarningPercent));
        return new ResourceIndicator
        {
            Timestamp = snapshot.Timestamp, CpuPercent = snapshot.Cpu.HostPercent, ProcessCpuPercent = snapshot.Cpu.ProcessPercent,
            MemoryUsedPercent = snapshot.Memory.HostUsedPercent, MemoryUsedBytes = snapshot.Memory.HostUsedBytes, MemoryTotalBytes = snapshot.Memory.HostTotalBytes,
            ProcessMemoryBytes = snapshot.Memory.ProcessWorkingSetBytes,
            GpuPercent = snapshot.GpuUtilizationPercent, GpuAvailable = snapshot.Gpus.Any(g => g.Kind == "gpu"),
            NpuPercent = snapshot.Gpus.Where(g => g.Kind == SystemResources.GpuKinds.Npu || g.DeviceType == SystemResources.GpuDeviceTypes.Npu).Select(g => g.UtilizationPercent).Max(),
            NetworkReceiveBytesPerSecond = snapshot.NetworkReceiveBytesPerSecond, NetworkSendBytesPerSecond = snapshot.NetworkSendBytesPerSecond,
            DiskActivePercent = snapshot.DiskActivePercent, SampleIntervalSeconds = monitor.IntervalSeconds,
            ActiveIndexingRuns = coordinator?.RunningRuns.Count ?? 0,
            Status = warning ? "warning" : "ok",
        };
    }

    /// <summary>The latest resource sample (taken now when the sampler has not run yet and monitoring is enabled).</summary>
    public ResourceSnapshot? Current() => monitor.Latest ?? (options.Enabled ? monitor.SampleNow() : null);

    public async Task<OperationsDashboard> GetDashboardAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var projects = await indexing.GetManyAsync(scope, null, 0, cancellationToken);
        var since = DateTimeOffset.UtcNow.AddHours(-24);
        var recentRuns = await db.IndexRuns.AsNoTracking().Where(r => r.QueuedAt >= since).Select(r => new { r.Status, r.ProjectId }).ToListAsync(cancellationToken);
        var fileErrors = await db.IndexDiagnostics.AsNoTracking().Where(d => d.CreatedAt >= since && d.Severity == DiagnosticSeverity.Error && d.Path != null)
            .CountAsync(cancellationToken);
        await requests.FlushPendingAsync(cancellationToken);
        var apiHour = (await requests.GetAsync(new RequestQuery { Channels = [RequestChannels.Api], Range = "1h", MaxGroups = 1 }, cancellationToken)).Totals;
        var apiDay = (await requests.GetAsync(new RequestQuery { Channels = [RequestChannels.Api], Range = "24h", MaxGroups = 1 }, cancellationToken)).Totals;
        var mcp = await requests.GetMcpAsync(new RequestQuery { Range = "1h", MaxGroups = 1 }, cancellationToken);
        var mcpDay = (await requests.GetAsync(new RequestQuery { Channels = [RequestChannels.Mcp], Range = "24h", MaxGroups = 1 }, cancellationToken)).Totals;
        var storage = await reader.GetStorageInfoAsync(cancellationToken);
        var snapshot = Current();
        return new OperationsDashboard
        {
            Version = host.Version,
            DeploymentMode = host.DeploymentMode,
            UptimeSeconds = snapshot?.Process.UptimeSeconds ?? Environment.TickCount64 / 1000.0,
            MonitoringEnabled = options.Enabled && (await settings.GetAsync(cancellationToken)).CollectionEnabled,
            Projects = new ProjectsOverview(projects.Count, projects.Count(p => p.Enabled), projects.Count(p => p.Freshness.LastSuccessfulIndex is not null),
                projects.Count(p => p.Freshness.Stale), projects.Count(p => p.Freshness.LastRunStatus == nameof(IndexRunStatus.Failed)),
                projects.Count(p => p.Freshness.Running), projects.Sum(p => p.Freshness.QueuedRuns)),
            Knowledge = new KnowledgeTotals(projects.Sum(p => p.Files.Indexed), projects.Sum(p => p.Content.Chunks), projects.Sum(p => p.Content.EmbeddedChunks),
                projects.Sum(p => p.Content.Entities), projects.Sum(p => p.Content.Relations), projects.Sum(p => p.Content.UnresolvedRelations),
                projects.Sum(p => p.Content.ContentBytes)),
            Indexing = new IndexHealth(recentRuns.Count, recentRuns.Count(r => r.Status == IndexRunStatus.Failed), fileErrors,
                projects.Sum(p => p.Files.PendingEmbeddings), projects.Max(p => p.Freshness.LastSuccessfulIndex)),
            Activity = new ActivitySummary(apiHour, mcp.Tools.Totals, apiDay, mcpDay, mcp.ActiveStdioSessions, mcp.ActiveHttpClients),
            Resources = await GetIndicatorAsync(cancellationToken),
            ResourceDetails = snapshot,
            Storage = new StorageSummary(storage.Provider, storage.DatabaseSizeBytes, ModelPerformanceService.DirectorySize(host.ModelsDirectory), snapshot?.Disk?.FreeBytes),
            Notifications = await notifications.ListAsync(scope, false, null, 10, cancellationToken),
        };
    }
}
