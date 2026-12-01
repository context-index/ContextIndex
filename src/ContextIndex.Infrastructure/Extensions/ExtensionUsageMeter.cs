// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// The anonymous usage-statistics meters of the extension points (feature usage keys <c>extension-point.*</c>, <c>plugin-capability.*</c>,
/// <c>plugin-api.*</c>, <c>embedding-cache.*</c>, <c>execution-provider.*</c>, <c>savings.*</c>, ...; docs/USAGE-STATISTICS.md). Only fixed
/// key names from the allow-list are counted: capability ids, "first-party" or "third-party", buckets - never plugin names, paths, users,
/// licence ids or content. State meters (which points a plugin serves) are counted once a day, so a report's count is the number of days.
/// </summary>
public sealed class ExtensionUsageMeter(FeatureUsageCounters counters)
{
    private readonly ConcurrentDictionary<string, long> cacheTotals = new(StringComparer.Ordinal);

    /// <summary>Execution provider names that are reported by name; any other is "other".</summary>
    public static IReadOnlySet<string> KnownExecutionProviders { get; } =
        new HashSet<string>(["cuda", "tensorrt", "tensorrt-rtx", "directml", "coreml", "rocm", "migraphx", "amdgpu", "openvino", "qnn"], StringComparer.Ordinal);

    public void Count(string name) => counters.Count(FeatureUsageKeys.Feature, name);

    /// <summary>One embedding-cache lookup: hits of a batch (the daily hit rate is bucketed by <see cref="DailySnapshot"/>).</summary>
    public void EmbeddingCache(int hits, int total)
    {
        cacheTotals.AddOrUpdate("hits", hits, (_, v) => v + hits);
        cacheTotals.AddOrUpdate("total", total, (_, v) => v + total);
        Count("embedding-cache.lookup");
    }

    /// <summary>"first-party" for plugins with an id of the ContextIndex publisher (<c>contextindex.</c>), else "third-party".</summary>
    public static string Party(string pluginId) => pluginId.StartsWith("contextindex.", StringComparison.Ordinal) ? "first-party" : "third-party";

    /// <summary>A percentage bucket: 0, 1-25, 26-50, 51-75, 76-99, 100.</summary>
    public static string PercentBucket(long part, long total)
    {
        if (total <= 0 || part <= 0) return "0";
        if (part >= total) return "100";
        var percent = (int)Math.Ceiling(100.0 * part / total);
        return percent switch { <= 25 => "1-25", <= 50 => "26-50", <= 75 => "51-75", _ => "76-99" };
    }

    /// <summary>A token amount bucket per day: 0, 1-1k, 1k-10k, 10k-100k, 100k-1m, 1m+.</summary>
    public static string TokenBucket(long tokens) => tokens switch
    {
        <= 0 => "0",
        <= 1_000 => "1-1k",
        <= 10_000 => "1k-10k",
        <= 100_000 => "10k-100k",
        <= 1_000_000 => "100k-1m",
        _ => "1m-plus",
    };

    /// <summary>
    /// The daily state meters: which extension points the core serves and which a plugin, the capabilities and plugin API revisions of the
    /// active plugins, the MCP plugin tools switch, the embedding cache hit rate of the day.
    /// </summary>
    public void DailySnapshot(PluginRuntime plugins, ExtensionPointHost host)
    {
        foreach (var point in PluginExtensionPoints.All)
        {
            var served = point.Cardinality == ExtensionCardinality.Single
                ? host.Resolve<IPluginExtension>(point.Name) is not null
                : host.ResolveAll<IPluginExtension>(point.Name).Count > 0;
            Count($"extension-point.{point.Name}.{(served ? "plugin" : "core")}");
        }
        Count("mcp.plugin-tools." + (host.ResolveAll<IMcpToolProvider>(PluginExtensionPoints.McpTools).Count > 0 ? "enabled" : "disabled"));
        foreach (var plugin in plugins.Describe().Where(p => p.State == PluginRuntimeState.Active))
        {
            var party = Party(plugin.PluginId ?? "");
            foreach (var capability in plugin.Contributions.Select(c => c.Split(':', 2)[0]).Distinct(StringComparer.Ordinal).Where(PluginCapabilities.IsKnown))
                Count($"plugin-capability.{capability}.{party}");
        }
        foreach (var revision in plugins.ActiveManifestRevisions()) Count($"plugin-api.1.{Math.Clamp(revision, 0, PluginApiRevisions.Current)}");
        var hits = cacheTotals.TryRemove("hits", out var h) ? h : 0;
        var total = cacheTotals.TryRemove("total", out var t) ? t : 0;
        if (total > 0) Count("embedding-cache.hit-rate." + PercentBucket(hits, total));
    }
}

/// <summary>Counts the daily state meters of <see cref="ExtensionUsageMeter"/> and of the plugin usage channel (web host).</summary>
public sealed class ExtensionUsageSnapshotService(ExtensionUsageMeter meter, PluginRuntime plugins, ExtensionPointHost host, ILogger<ExtensionUsageSnapshotService> logger,
    PluginUsageChannel? pluginUsage = null)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try { await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken); }
        catch (OperationCanceledException) { return; }
        using var timer = new PeriodicTimer(TimeSpan.FromDays(1));
        do
        {
            try
            {
                meter.DailySnapshot(plugins, host);
                // The plugins' daily states (plugin API 1.6 usage channel) for the new day.
                pluginUsage?.DailySnapshot();
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
            {
                logger.LogDebug(ex, "The extension-point usage snapshot failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
