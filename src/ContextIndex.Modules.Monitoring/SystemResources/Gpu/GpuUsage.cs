using ContextIndex.Core.Usage;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Anonymous usage counts of the GPU/NPU inventory (opt-in usage statistics, feature usage section): each device the resource monitor
/// sees is counted once per process by its class only — <c>monitoring.gpu.&lt;type&gt;.&lt;vendor&gt;</c> (type discrete, integrated,
/// npu, unknown) and <c>monitoring.gpu.no-utilization.&lt;platform&gt;</c> for devices the operating system reports no utilization for.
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

    /// <summary>Every key this class can count (they are in feature-usage-keys.json; a test checks it).</summary>
    public static IEnumerable<string> Names =>
        Types.SelectMany(type => Vendors.Select(vendor => DeviceKey(type, vendor))).Concat(Platforms.Select(NoUtilizationKey));

    internal static string DeviceKey(string type, string vendor) =>
        $"monitoring.gpu.{(Types.Contains(type) ? type : GpuDeviceTypes.Unknown)}.{(Vendors.Contains(vendor) ? vendor : GpuVendorCodes.Other)}";

    internal static string NoUtilizationKey(string platform) => "monitoring.gpu.no-utilization." + (Platforms.Contains(platform) ? platform : "other");

    /// <summary>Counts the devices of a sample that this process has not counted yet (by device id).</summary>
    public static void Count(FeatureUsageCounters? counters, ResourceSnapshot snapshot, ISet<string> counted)
    {
        if (counters is null) return;
        foreach (var gpu in snapshot.Gpus)
        {
            if (!counted.Add(gpu.Id.Length > 0 ? gpu.Id : gpu.Name)) continue;
            counters.Count(FeatureUsageKeys.Feature, DeviceKey(gpu.DeviceType, gpu.Vendor));
            if (!gpu.HasUtilization) counters.Count(FeatureUsageKeys.Feature, NoUtilizationKey(snapshot.Platform));
        }
        if (counted.Count > 256) counted.Clear();
    }
}
