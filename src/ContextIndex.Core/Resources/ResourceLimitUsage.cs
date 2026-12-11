// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;

namespace ContextIndex.Core.Resources;

/// <summary>
/// Anonymous usage counts of the resource limits (opt-in usage statistics, feature usage section): which kinds of limits administrators
/// change and which features the GPU limit actually slows down. Never a value other than its bucket, a device name or a project.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>resource-limits.gpu.&lt;bucket&gt;</c> / <c>resource-limits.cpu.&lt;bucket&gt;</c>: the system default was changed to a value
/// below the default (<c>lowered</c>), the default (<c>default</c>), above it (<c>raised</c>) or 100 % (<c>unlimited</c>).</item>
/// <item><c>resource-limits.feature.&lt;feature&gt;.&lt;gpu|cpu&gt;</c>: a feature limit was set or changed.</item>
/// <item><c>resource-limits.device</c>: the per-device limits changed. <c>resource-limits.background-priority.&lt;on|off&gt;</c>.</item>
/// <item><c>resource-limits.project.&lt;gpu|cpu&gt;</c>: a project limit was set or changed.</item>
/// <item><c>resource-limits.npu.&lt;on|off&gt;</c>: the general NPU option. <c>resource-limits.model.&lt;embedding|chat&gt;</c>: a model's custom
/// hardware settings were set or changed; <c>resource-limits.model.npu.&lt;on|off&gt;</c>: its own NPU choice.</item>
/// <item><c>resource-limits.throttled.gpu.&lt;feature&gt;</c>: work of the feature waited for its GPU limit (at most once a minute).</item>
/// </list>
/// </remarks>
public static class ResourceLimitUsage
{
    public static readonly IReadOnlyList<string> Buckets = ["lowered", "default", "raised", "unlimited"];
    private static readonly string[] Features = ["indexing", "embedding", "chat", "reranking"];

    /// <summary>Every key this class can count (they are in feature-usage-keys.json; a test checks it).</summary>
    public static IEnumerable<string> Names =>
        Buckets.Select(b => "resource-limits.gpu." + b)
            .Concat(Buckets.Select(b => "resource-limits.cpu." + b))
            .Concat(["resource-limits.feature.indexing.cpu", "resource-limits.feature.embedding.gpu", "resource-limits.feature.embedding.cpu",
                "resource-limits.feature.chat.gpu", "resource-limits.feature.chat.cpu", "resource-limits.device",
                "resource-limits.background-priority.on", "resource-limits.background-priority.off",
                "resource-limits.project.gpu", "resource-limits.project.cpu", "resource-limits.npu.on", "resource-limits.npu.off",
                "resource-limits.model.embedding", "resource-limits.model.chat", "resource-limits.model.npu.on", "resource-limits.model.npu.off"])
            .Concat(Features.Select(f => "resource-limits.throttled.gpu." + f));

    /// <summary>The bucket of a value against its default.</summary>
    public static string Bucket(int value, int defaultValue) =>
        value >= ResourceLimits.MaxPercent ? "unlimited" : value < defaultValue ? "lowered" : value == defaultValue ? "default" : "raised";

    /// <summary>The keys of the resource-limit settings that differ between two saved settings.</summary>
    public static IReadOnlyList<string> SettingsChanges(SystemSettings before, SystemSettings after)
    {
        var keys = new List<string>();
        if (before.GpuLimitPercent != after.GpuLimitPercent) keys.Add("resource-limits.gpu." + Bucket(after.GpuLimitPercent, ResourceLimits.DefaultGpuPercent));
        if (before.CpuLimitPercent != after.CpuLimitPercent) keys.Add("resource-limits.cpu." + Bucket(after.CpuLimitPercent, ResourceLimits.DefaultCpuPercent));
        if (before.IndexingMaxCpuPercent != after.IndexingMaxCpuPercent) keys.Add("resource-limits.feature.indexing.cpu");
        if (before.EmbeddingGpuLimitPercent != after.EmbeddingGpuLimitPercent && after.EmbeddingGpuLimitPercent is not null) keys.Add("resource-limits.feature.embedding.gpu");
        if (before.EmbeddingCpuLimitPercent != after.EmbeddingCpuLimitPercent && after.EmbeddingCpuLimitPercent is not null) keys.Add("resource-limits.feature.embedding.cpu");
        if (before.ChatGpuLimitPercent != after.ChatGpuLimitPercent && after.ChatGpuLimitPercent is not null) keys.Add("resource-limits.feature.chat.gpu");
        if (before.ChatCpuLimitPercent != after.ChatCpuLimitPercent && after.ChatCpuLimitPercent is not null) keys.Add("resource-limits.feature.chat.cpu");
        if (!before.GpuDeviceLimits.SequenceEqual(after.GpuDeviceLimits)) keys.Add("resource-limits.device");
        if (before.BackgroundPriority != after.BackgroundPriority) keys.Add("resource-limits.background-priority." + (after.BackgroundPriority ? "on" : "off"));
        if (before.UseNpu != after.UseNpu) keys.Add("resource-limits.npu." + (after.UseNpu ? "on" : "off"));
        // A model's custom settings that were added or changed (removing them, back to the general settings, is not counted).
        var previous = before.ModelResourceLimits.ToDictionary(m => m.Kind + ":" + m.Model, m => m.ToString(), StringComparer.OrdinalIgnoreCase);
        foreach (var model in after.ModelResourceLimits)
        {
            var key = model.Kind + ":" + model.Model;
            if (previous.TryGetValue(key, out var old) && old == model.ToString()) continue;
            if (ModelKinds.IsValid(model.Kind)) keys.Add("resource-limits.model." + model.Kind);
            var oldNpu = before.ModelResourceLimits.FirstOrDefault(m => string.Equals(m.Kind + ":" + m.Model, key, StringComparison.OrdinalIgnoreCase))?.UseNpu;
            if (model.UseNpu is { } npu && npu != oldNpu) keys.Add("resource-limits.model.npu." + (npu ? "on" : "off"));
        }
        return keys.Distinct().ToList();
    }

    /// <summary>The keys of a project's changed limits (set or changed to a value; clearing is not counted).</summary>
    public static IReadOnlyList<string> ProjectChanges(int? gpuBefore, int? gpuAfter, int? cpuBefore, int? cpuAfter)
    {
        var keys = new List<string>();
        if (gpuBefore != gpuAfter && gpuAfter is not null) keys.Add("resource-limits.project.gpu");
        if (cpuBefore != cpuAfter && cpuAfter is not null) keys.Add("resource-limits.project.cpu");
        return keys;
    }

    /// <summary>The key of a feature that waited for its GPU limit.</summary>
    public static string Throttled(ResourceFeature feature) => "resource-limits.throttled.gpu." + feature.ToString().ToLowerInvariant();

    public static void Count(FeatureUsageCounters? counters, IEnumerable<string> keys)
    {
        if (counters is null) return;
        foreach (var key in keys) counters.Count(FeatureUsageKeys.Feature, key);
    }
}
