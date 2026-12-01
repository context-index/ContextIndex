// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Resources;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Usage;
using Microsoft.Extensions.Hosting;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Feeds the resource monitor's GPU and NPU measurements into the GPU limit's controller (<see cref="GpuBudget"/>) once per sample, links each
/// device's identities (LUID, PCI address, UUID, name) for the per-device limits, and counts which features the limit slowed down (usage
/// statistics, at most once a minute per feature).
/// </summary>
public sealed class ResourceLimitFeed(ResourceMonitor monitor, FeatureUsageCounters? usage = null) : IHostedService
{
    private readonly Dictionary<ResourceFeature, DateTimeOffset> counted = [];

    public Task StartAsync(CancellationToken cancellationToken)
    {
        monitor.Sampled += OnSample;
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        monitor.Sampled -= OnSample;
        return Task.CompletedTask;
    }

    private void OnSample(ResourceSnapshot snapshot)
    {
        var observations = snapshot.Gpus.Select(g => new GpuBudget.GpuObservation(Keys(g), g.Name, g.UtilizationPercent, g.ProcessUtilizationPercent)).ToList();
        GpuDeviceAliases.Set(observations.Select(o => o.Keys));
        GpuBudget.Shared.Observe(observations);
        var now = snapshot.Timestamp;
        foreach (var feature in GpuBudget.Shared.TakeThrottledFeatures())
        {
            if (counted.TryGetValue(feature, out var last) && now - last < TimeSpan.FromMinutes(1)) continue;
            counted[feature] = now;
            usage?.Count(FeatureUsageKeys.Feature, ResourceLimitUsage.Throttled(feature));
        }
    }

    /// <summary>Every identity of a device as keys: its monitor id, <c>luid:</c>, <c>pci:</c>, <c>uuid:</c> and <c>name:</c>.</summary>
    public static IReadOnlyList<string> Keys(GpuMetrics gpu)
    {
        var keys = new List<string>();
        void Add(string? key)
        {
            if (key is { Length: > 0 } && !keys.Contains(key, StringComparer.OrdinalIgnoreCase)) keys.Add(key);
        }
        Add(gpu.Id);
        if (gpu.Luid is { Length: > 0 }) Add("luid:" + gpu.Luid.ToLowerInvariant());
        if (gpu.PciAddress is { Length: > 0 }) Add("pci:" + gpu.PciAddress.ToLowerInvariant());
        if (gpu.Uuid is { Length: > 0 }) Add("uuid:" + gpu.Uuid.ToLowerInvariant());
        if (gpu.Name is { Length: > 0 }) Add("name:" + gpu.Name);
        return keys;
    }

    /// <summary>The stable key of a per-device limit for a monitored device (PCI address, else UUID, else name; never the LUID).</summary>
    public static string StableKey(GpuMetrics gpu) => new GpuDeviceRef(null, gpu.PciAddress, gpu.Uuid, gpu.Name).StableKey;
}

/// <summary>
/// The resource limits and what they do now (API <c>GET /api/v1/admin/monitoring/resources/limits</c>, CLI <c>monitoring limits</c>, the
/// Resource limits section of the settings page).
/// </summary>
/// <param name="SampledAt">When the GPU figures were sampled (null without a resource monitor).</param>
/// <param name="GpuLimitPercent">The system default GPU limit.</param>
/// <param name="CpuLimitPercent">The system default CPU limit.</param>
/// <param name="BackgroundPriority">Background work runs below normal priority.</param>
/// <param name="GpuSchedulingPriority">Windows: the GPU scheduling priority class set for the process (below-normal, normal), else null.</param>
/// <param name="LogicalProcessors">Logical processors of the server.</param>
/// <param name="Features">The effective limits per feature.</param>
/// <param name="Devices">Every GPU and NPU with its limit, measured use, ContextIndex's share and throttling.</param>
/// <param name="Warnings">Limits above the recommended 80 %.</param>
/// <param name="GpuStatus">"available", or why GPU figures are not collected.</param>
/// <param name="UseNpu">The general "Use the NPU" option.</param>
/// <param name="NpuDetected">The computer has an NPU (the option can be switched on).</param>
/// <param name="NpuSupport">Per kind of model (embedding, chat): whether its runtime can run it on the NPU, and why not.</param>
/// <param name="Models">The models with custom hardware settings.</param>
public sealed record ResourceLimitReport(DateTimeOffset? SampledAt, int GpuLimitPercent, int CpuLimitPercent, bool BackgroundPriority,
    string? GpuSchedulingPriority, int LogicalProcessors, IReadOnlyList<ResourceLimitFeatureReport> Features, IReadOnlyList<ResourceLimitDeviceReport> Devices,
    IReadOnlyList<ResourceLimitWarning> Warnings, string GpuStatus, bool UseNpu = false, bool NpuDetected = false,
    IReadOnlyList<NpuSupportStatus>? NpuSupport = null, IReadOnlyList<ModelResourceLimit>? Models = null);

/// <summary>A feature's effective limits.</summary>
/// <param name="Feature">indexing, embedding or chat.</param>
/// <param name="GpuLimitPercent">The GPU limit (null for indexing: its GPU work is embedding).</param>
/// <param name="GpuSource">Where it comes from: system or feature (null for indexing).</param>
/// <param name="CpuLimitPercent">The CPU limit.</param>
/// <param name="CpuSource">system or feature.</param>
/// <param name="CpuThreads">Worker threads the CPU limit allows on this server.</param>
/// <param name="ThrottledSecondsTotal">Time the feature's GPU work waited for its limit since start.</param>
public sealed record ResourceLimitFeatureReport(string Feature, int? GpuLimitPercent, string? GpuSource, int CpuLimitPercent, string CpuSource, int CpuThreads,
    double ThrottledSecondsTotal);

/// <summary>A GPU or NPU with its limit and what ContextIndex does on it.</summary>
/// <param name="Id">The monitor's device id (<c>luid:…</c>, <c>pci:…</c>, …), or the controller's key for a device the monitor does not list.</param>
/// <param name="Name">The device name.</param>
/// <param name="Kind">gpu or npu.</param>
/// <param name="DeviceType">discrete, integrated, npu or unknown.</param>
/// <param name="StableKey">The key a per-device limit is stored under (<c>pci:…</c>, <c>uuid:…</c> or <c>name:…</c>).</param>
/// <param name="DeviceLimitPercent">The device's general limit (null: the system default GPU limit applies).</param>
/// <param name="UtilizationPercent">The device's measured utilization (all processes).</param>
/// <param name="ProcessUtilizationPercent">ContextIndex's own measured utilization (Windows), else null.</param>
/// <param name="ContextIndexBusyPercent">The share of the last 10 seconds ContextIndex's calls ran on the device (null: not used since start).</param>
/// <param name="ActiveLimitPercent">The limit of the last workload that waited on the device (null: not used since start).</param>
/// <param name="ThrottledSecondsLastMinute">Time work waited for the limit in the last minute.</param>
/// <param name="ThrottledSecondsTotal">Time work waited for the limit since start.</param>
/// <param name="Waits">Calls that waited since start.</param>
/// <param name="Active">ContextIndex used the device in the last 5 seconds.</param>
/// <param name="HasUtilization">The operating system reports utilization for the device.</param>
public sealed record ResourceLimitDeviceReport(string Id, string Name, string Kind, string DeviceType, string Vendor, string StableKey, int? DeviceLimitPercent,
    double? UtilizationPercent, double? ProcessUtilizationPercent, double? ContextIndexBusyPercent, int? ActiveLimitPercent, double ThrottledSecondsLastMinute,
    double ThrottledSecondsTotal, long Waits, bool Active, bool HasUtilization);

/// <summary>Builds the <see cref="ResourceLimitReport"/> from the settings, the monitor's devices and the GPU limit's controller.</summary>
public sealed class ResourceLimitStatusService(ISettingsStore settings, IGpuUtilizationSource gpus)
{
    public async Task<ResourceLimitReport> GetAsync(CancellationToken cancellationToken = default) =>
        Build(await settings.GetAsync(cancellationToken), gpus.Current, GpuBudget.Shared.Status(), Environment.ProcessorCount);

    /// <summary>The report of given settings, devices and controller states (pure; unit-tested).</summary>
    public static ResourceLimitReport Build(SystemSettings s, GpuUtilizationReading reading, IReadOnlyList<GpuBudgetDeviceStatus> budget, int processors)
    {
        var policy = ResourceLimitPolicy.From(s);
        var throttled = new Dictionary<ResourceFeature, double>();
        foreach (var device in budget)
            foreach (var (feature, seconds) in device.ThrottledSecondsByFeature)
                throttled[feature] = throttled.GetValueOrDefault(feature) + seconds;
        var features = Enum.GetValues<ResourceFeature>().Select(feature =>
        {
            var gpu = feature == ResourceFeature.Indexing ? ((int?)null, (string?)null) : policy.ResolveGpu(feature, null, null);
            var (cpu, cpuSource) = policy.ResolveCpu(feature, null);
            return new ResourceLimitFeatureReport(feature.ToString().ToLowerInvariant(), gpu.Item1, gpu.Item2, cpu, cpuSource,
                ResourceLimits.ThreadsFor(cpu, processors), Math.Round(throttled.GetValueOrDefault(feature), 1));
        }).ToList();

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var devices = new List<ResourceLimitDeviceReport>();
        foreach (var gpu in reading.Devices)
        {
            var keys = ResourceLimitFeed.Keys(gpu);
            var state = budget.FirstOrDefault(b => b.Keys.Any(k => keys.Contains(k, StringComparer.OrdinalIgnoreCase)));
            if (state is not null) used.Add(state.Key);
            var limit = policy.DeviceLimit(new GpuDeviceRef(gpu.Luid, gpu.PciAddress, gpu.Uuid, gpu.Name));
            devices.Add(new ResourceLimitDeviceReport(gpu.Id, gpu.Name, gpu.Kind, gpu.DeviceType, gpu.Vendor, ResourceLimitFeed.StableKey(gpu), limit?.Percent,
                gpu.UtilizationPercent, gpu.ProcessUtilizationPercent, state?.ContextIndexBusyPercent, state?.LimitPercent, state?.ThrottledSecondsLastMinute ?? 0,
                state?.ThrottledSecondsTotal ?? 0, state?.Waits ?? 0, state?.Active ?? false, gpu.HasUtilization));
        }
        // Devices ContextIndex used that the monitor does not list (no monitor in this host, or no match): the controller's own figures.
        foreach (var state in budget.Where(b => !used.Contains(b.Key)))
        {
            var reference = new GpuDeviceRef(null, null, null, state.Name);
            devices.Add(new ResourceLimitDeviceReport(state.Key, state.Name ?? state.Key, GpuKinds.Gpu, GpuDeviceTypes.Unknown, GpuVendorCodes.Other,
                state.Keys.FirstOrDefault(k => k.StartsWith("pci:", StringComparison.OrdinalIgnoreCase) || k.StartsWith("uuid:", StringComparison.OrdinalIgnoreCase))
                ?? reference.StableKey, policy.DeviceLimit(new GpuDeviceRef(null, null, null, state.Name))?.Percent, state.UtilizationPercent,
                state.ProcessUtilizationPercent, state.ContextIndexBusyPercent, state.LimitPercent, state.ThrottledSecondsLastMinute, state.ThrottledSecondsTotal,
                state.Waits, state.Active, state.UtilizationPercent is not null));
        }
        var npu = reading.Devices.Any(d => d.Kind == GpuKinds.Npu || d.DeviceType == GpuDeviceTypes.Npu);
        return new ResourceLimitReport(reading.SampledAt, policy.SystemGpuPercent, policy.SystemCpuPercent, policy.BackgroundPriority, ResourceLimits.GpuSchedulingPriority,
            processors, features, devices, ResourceLimits.Warnings(s), reading.Status, s.UseNpu, npu,
            [Core.Resources.NpuSupport.For(ModelKinds.Embedding, npu), Core.Resources.NpuSupport.For(ModelKinds.Chat, npu)], s.ModelResourceLimits.Select(m => m.Copy()).ToList());
    }
}
