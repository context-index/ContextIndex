// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Diagnostics;
using ContextIndex.Modules.Monitoring.Notifications;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Modules.Monitoring;

public static class MonitoringModule
{
    /// <summary>
    /// Registers the monitoring services. <paramref name="backgroundServices"/> (web host) starts the resource sampler and the
    /// alert evaluator; every host flushes its request analytics (stdio MCP processes record tool calls too).
    /// </summary>
    public static IServiceCollection AddMonitoringModule(this IServiceCollection services, MonitoringOptions options, string instanceName,
        bool backgroundServices)
    {
        services.TryAddSingleton(options);
        services.TryAddSingleton(new MonitoringInstance(instanceName));
        services.TryAddSingleton<IMonitoringSettingsStore, MonitoringSettingsStore>();
        services.TryAddSingleton<RequestTelemetry>();
        services.TryAddSingleton<MetricAggregator>();
        services.TryAddSingleton<TelemetryFlushService>();
        services.AddHostedService(sp => sp.GetRequiredService<TelemetryFlushService>());
        services.TryAddSingleton<IResourceProbe>(_ => new ResourceProbe(options.SystemMonitor));
        services.TryAddSingleton<ResourceMonitor>();
        // Per-device GPU/NPU utilization of the monitor's samples (resource budgets read it; no extra driver queries).
        services.TryAddSingleton<IGpuUtilizationSource, ResourceMonitorGpuSource>();
        services.TryAddSingleton<IndexingThrottle>();
        // Resource limits: the status of the GPU limit's controller per device, fed with the monitor's measurements (web host).
        services.TryAddScoped<ResourceLimitStatusService>();
        services.TryAddSingleton<ResourceLimitFeed>();
        // The pipeline only waits on a throttle when a budget is configured (otherwise no per-file call at all).
        if (options.Enabled && (options.Budgets.IndexingCpuLimitPercent > 0 || options.Budgets.IndexingMemoryLimitMb > 0))
            services.TryAddSingleton<IIndexingThrottle>(sp => sp.GetRequiredService<IndexingThrottle>());
        services.TryAddSingleton<NotificationCenter>();
        services.TryAddScoped<NotificationService>();
        services.TryAddScoped<RequestAnalyticsService>();
        services.TryAddScoped<ResourceHistoryService>();
        services.TryAddScoped<IndexingAnalyticsService>();
        services.TryAddScoped<SearchQualityService>();
        services.TryAddScoped<ModelPerformanceService>();
        services.TryAddScoped<IndexingLogService>();
        services.TryAddScoped<FileLimitService>();
        services.TryAddScoped<KnowledgeQualityService>();
        services.TryAddScoped<DiagnosticsPackageService>();
        services.TryAddScoped<OperationsService>();
        services.TryAddScoped<BudgetService>();
        services.TryAddScoped<MonitoringMaintenance>();
        services.TryAddScoped<PathRedactor>();
        services.TryAddSingleton<MetricRollupService>();
        services.TryAddScoped<StorageEstimateService>();
        if (backgroundServices && options.Enabled)
        {
            services.AddHostedService(sp => sp.GetRequiredService<ResourceMonitor>());
            services.AddHostedService<AlertEvaluator>();
            services.AddHostedService(sp => sp.GetRequiredService<ResourceLimitFeed>());
            services.AddHostedService(sp => sp.GetRequiredService<MetricRollupService>());
        }
        return services;
    }
}
