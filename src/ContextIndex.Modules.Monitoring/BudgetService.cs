// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.Modules.Monitoring;

public sealed record BudgetReport
{
    /// <summary>Local (single user, loopback) or Central (shared server: per-key/per-user limits matter).</summary>
    public required string DeploymentMode { get; init; }
    public IReadOnlyList<BudgetItem> Items { get; init; } = [];
    /// <summary>Times background indexing paused because a resource budget was exceeded (since start).</summary>
    public long IndexingThrottleWaits { get; init; }
    public long ProcessWorkingSetBytes { get; init; }
    public double? ProcessCpuPercent { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = [];
}

/// <summary>Usage and resource budgets in effect (read-only view of configuration and settings).</summary>
public sealed class BudgetService(
    IndexingOptions indexing,
    MonitoringOptions options,
    IMonitoringHostInfo host,
    ISettingsStore systemSettings,
    IndexingThrottle throttle,
    ResourceMonitor monitor,
    IEnumerable<IBudgetSource> sources)
{
    public async Task<BudgetReport> GetAsync(CancellationToken cancellationToken)
    {
        var settings = await systemSettings.GetAsync(cancellationToken);
        var budgets = options.Budgets;
        var items = new List<BudgetItem>
        {
            new("indexing", "Concurrent indexing runs", indexing.MaxConcurrentRuns.ToString(CultureInfo.InvariantCulture), "runs",
                budgets.MaxConcurrentIndexingRuns is null ? $"default ({IndexingOptions.DefaultMaxConcurrentRuns})" : "ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns"),
            new("indexing", "Indexing CPU budget", budgets.IndexingCpuLimitPercent > 0 ? budgets.IndexingCpuLimitPercent.ToString("0.#", CultureInfo.InvariantCulture) : "unlimited",
                budgets.IndexingCpuLimitPercent > 0 ? "% process CPU" : null, "ContextIndex:Monitoring:Budgets:IndexingCpuLimitPercent",
                "Background indexing pauses between files while the process uses more CPU."),
            new("indexing", "Indexing memory budget", budgets.IndexingMemoryLimitMb > 0 ? budgets.IndexingMemoryLimitMb.ToString(CultureInfo.InvariantCulture) : "unlimited",
                budgets.IndexingMemoryLimitMb > 0 ? "MB working set" : null, "ContextIndex:Monitoring:Budgets:IndexingMemoryLimitMb"),
            new("indexing", "Maximum file size", settings.MaxFileSizeKb.ToString(CultureInfo.InvariantCulture), "KB", "System settings (MaxFileSizeKb)"),
            new("embeddings", "Embedding workers (local ONNX sessions)", host.EmbeddingParallelism.ToString(CultureInfo.InvariantCulture), "sessions",
                "built in (processor count)", "Acceleration: " + host.EmbeddingAcceleration),
            new("responses", "Search results per page", settings.SearchMaxPageSize.ToString(CultureInfo.InvariantCulture), "results", "System settings (SearchMaxPageSize)"),
            new("responses", "Graph nodes per response", settings.GraphMaxNodeLimit.ToString(CultureInfo.InvariantCulture), "nodes", "System settings (GraphMaxNodeLimit)"),
            new("responses", "Graph traversal depth", settings.GraphMaxDepth.ToString(CultureInfo.InvariantCulture), "levels", "System settings (GraphMaxDepth)"),
            new("responses", "Document lines per response", "2000", "lines", "built in"),
        };
        foreach (var source in sources) items.AddRange(source.GetBudgets());
        var notes = new List<string>();
        if (host.DeploymentMode == nameof(DeploymentMode.Local))
            notes.Add("Local mode: the server listens on loopback only; rate limits protect against runaway local clients.");
        else
            notes.Add("Central mode: API and MCP limits apply per API key, then per user, then per client address.");
        if (!throttle.Active) notes.Add("No CPU or memory budget is configured for background indexing.");
        var snapshot = monitor.Latest;
        return new BudgetReport
        {
            DeploymentMode = host.DeploymentMode, Items = items, IndexingThrottleWaits = throttle.Waits, ProcessWorkingSetBytes = Environment.WorkingSet,
            ProcessCpuPercent = snapshot?.Cpu.ProcessPercent, Notes = notes,
        };
    }
}
