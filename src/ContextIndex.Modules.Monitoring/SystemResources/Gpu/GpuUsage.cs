// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Usage;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Anonymous usage counts of the GPU/NPU inventory (opt-in usage statistics, feature usage section): each device the resource monitor
/// sees is counted once per process by its class only — <c>monitoring.gpu.&lt;type&gt;.&lt;vendor&gt;</c> (type discrete, integrated,
/// npu, unknown) and <c>monitoring.gpu.no-utilization.&lt;platform&gt;</c> for devices the operating system reports no utilization for;
/// on Linux <c>monitoring.gpu.environment.&lt;native|wsl2|container&gt;</c> once per process and
/// <c>monitoring.gpu.nvidia-fallback.&lt;nvidia-smi|procfs|dxg&gt;</c> for each NVIDIA GPU only that source found (no DRM card, no NVML).
/// Never a name, an id, a driver version or a figure.
/// </summary>
public static class GpuUsage
{
    public static readonly IReadOnlyList<string> Types = [GpuDeviceTypes.Discrete, GpuDeviceTypes.Integrated, GpuDeviceTypes.Npu, GpuDeviceTypes.Unknown];

    public static readonly IReadOnlyList<string> Vendors =
    [
        GpuVendorCodes.Nvidia, GpuVendorCodes.Amd, GpuVendorCodes.Intel, GpuVendorCodes.Apple, GpuVendorCodes.Qualcomm, GpuVendorCodes.Microsoft,
        GpuVendorCodes.Arm, GpuVendorCodes.Other,
    ];

    public static readonly IReadOnlyList<string> Platforms = ["windows", "linux", "macos", "other"];

    /// <summary>The sources of NVIDIA GPUs found without the DRM inventory and NVML (<see cref="LinuxNvidiaGpu.Source"/>).</summary>
    public static readonly IReadOnlyList<string> NvidiaFallbacks = ["nvidia-smi", "procfs", "dxg"];

    /// <summary>Every key this class can count (they are in feature-usage-keys.json; a test checks it).</summary>
    public static IEnumerable<string> Names =>
        Types.SelectMany(type => Vendors.Select(vendor => DeviceKey(type, vendor))).Concat(Platforms.Select(NoUtilizationKey))
            .Concat(GpuEnvironments.All.Select(EnvironmentKey)).Concat(NvidiaFallbacks.Select(FallbackKey));

    internal static string EnvironmentKey(string environment) =>
        "monitoring.gpu.environment." + (GpuEnvironments.All.Contains(environment) ? environment : GpuEnvironments.Native);

    internal static string FallbackKey(string source) => "monitoring.gpu.nvidia-fallback." + source;

    internal static string DeviceKey(string type, string vendor) =>
        $"monitoring.gpu.{(Types.Contains(type) ? type : GpuDeviceTypes.Unknown)}.{(Vendors.Contains(vendor) ? vendor : GpuVendorCodes.Other)}";

    internal static string NoUtilizationKey(string platform) => "monitoring.gpu.no-utilization." + (Platforms.Contains(platform) ? platform : "other");

    /// <summary>Counts the devices of a sample that this process has not counted yet (by device id).</summary>
    public static void Count(FeatureUsageCounters? counters, ResourceSnapshot snapshot, ISet<string> counted)
    {
        if (counters is null) return;
        if (snapshot.GpuEnvironment is { } environment && counted.Add("environment:" + environment))
            counters.Count(FeatureUsageKeys.Feature, EnvironmentKey(environment));
        foreach (var gpu in snapshot.Gpus)
        {
            if (!counted.Add(gpu.Id.Length > 0 ? gpu.Id : gpu.Name)) continue;
            counters.Count(FeatureUsageKeys.Feature, DeviceKey(gpu.DeviceType, gpu.Vendor));
            if (!gpu.HasUtilization) counters.Count(FeatureUsageKeys.Feature, NoUtilizationKey(snapshot.Platform));
            if (NvidiaFallbacks.Contains(gpu.Source)) counters.Count(FeatureUsageKeys.Feature, FallbackKey(gpu.Source));
        }
        if (counted.Count > 256) counted.Clear();
    }
}
