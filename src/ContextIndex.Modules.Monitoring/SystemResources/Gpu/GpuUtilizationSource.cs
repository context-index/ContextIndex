// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>The GPUs and NPUs of the latest resource sample.</summary>
/// <param name="SampledAt">When the sample was taken (null before the first sample or with monitoring off).</param>
/// <param name="Devices">Every device of every vendor; devices without figures have <see cref="GpuMetrics.HasUtilization"/> false.</param>
/// <param name="Status">"available", or why GPU metrics are not collected.</param>
public sealed record GpuUtilizationReading(DateTimeOffset? SampledAt, IReadOnlyList<GpuMetrics> Devices, string Status)
{
    public static readonly GpuUtilizationReading None = new(null, [], "unavailable");

    /// <summary>The device with this <see cref="GpuMetrics.Id"/>, or null.</summary>
    public GpuMetrics? Device(string id) => Devices.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.Ordinal));
}

/// <summary>The GPU/NPU list of the API and CLI (<c>GET /api/v1/admin/monitoring/resources/gpus</c>, <c>contextindex monitoring gpus</c>).</summary>
/// <param name="SampledAt">When the latest sample was taken.</param>
/// <param name="Status">"available", or why GPU metrics are not collected.</param>
/// <param name="Devices">Every device of every vendor (the System monitor's list).</param>
/// <param name="WindowSeconds">The window of <paramref name="AverageUtilizationPercent"/>.</param>
/// <param name="AverageUtilizationPercent">Average utilization per device id over the window (devices with figures only).</param>
/// <param name="HistoryKeys">
/// The stored-history key per device id: <c>GET /api/v1/admin/monitoring/resources/history?metric=gpu.device.&lt;key&gt;.utilization_percent</c>
/// (and <c>.memory_used_percent</c>) returns the device's own series (<see cref="GpuDeviceHistory"/>).
/// </param>
public sealed record GpuDeviceReport(DateTimeOffset? SampledAt, string Status, IReadOnlyList<GpuMetrics> Devices, int WindowSeconds,
    IReadOnlyDictionary<string, double> AverageUtilizationPercent, IReadOnlyDictionary<string, string>? HistoryKeys = null);

/// <summary>
/// Per-device GPU and NPU utilization for consumers outside the system monitor (resource budgets and throttling, live model usage):
/// the same figures the System monitor shows, from the samples the resource monitor takes (no extra driver queries).
/// </summary>
public interface IGpuUtilizationSource
{
    /// <summary>The devices of the latest sample.</summary>
    GpuUtilizationReading Current { get; }

    /// <summary>
    /// Average utilization per device id over the samples of the last <paramref name="window"/> kept in memory (up to 15 minutes at one
    /// sample per second); devices without utilization figures in that window are left out.
    /// </summary>
    IReadOnlyDictionary<string, double> AverageUtilization(TimeSpan window);
}

/// <summary><see cref="IGpuUtilizationSource"/> over the <see cref="ResourceMonitor"/>'s samples.</summary>
public sealed class ResourceMonitorGpuSource(ResourceMonitor monitor) : IGpuUtilizationSource
{
    public GpuUtilizationReading Current => monitor.Latest is { } latest ? new GpuUtilizationReading(latest.Timestamp, latest.Gpus, latest.GpuStatus) : GpuUtilizationReading.None;

    public IReadOnlyDictionary<string, double> AverageUtilization(TimeSpan window) => Average(monitor.Recent(window));

    /// <summary>Mean of the non-null utilization values per device id (pure; unit-tested).</summary>
    public static IReadOnlyDictionary<string, double> Average(IEnumerable<ResourceSnapshot> samples)
    {
        var sums = new Dictionary<string, (double Sum, int Count)>(StringComparer.Ordinal);
        foreach (var sample in samples)
            foreach (var gpu in sample.Gpus)
                if (gpu.UtilizationPercent is { } value && gpu.Id.Length > 0)
                {
                    var (sum, count) = sums.GetValueOrDefault(gpu.Id);
                    sums[gpu.Id] = (sum + value, count + 1);
                }
        return sums.ToDictionary(p => p.Key, p => Math.Round(p.Value.Sum / p.Value.Count, 1), StringComparer.Ordinal);
    }
}
