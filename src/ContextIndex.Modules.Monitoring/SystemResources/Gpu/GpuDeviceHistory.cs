// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Stored history of each GPU and NPU (the System monitor's per-device charts over 1 h, 24 h, 7 d and custom ranges): the utilization
/// and the memory in use, one metric per device and figure (<c>gpu.device.&lt;key&gt;.utilization_percent</c>,
/// <c>gpu.device.&lt;key&gt;.memory_used_percent</c>). The key is a hash of what identifies the device across restarts (PCI address,
/// NVIDIA UUID, Linux device name, else kind, vendor, name and position among identical devices), never the Windows LUID (it changes on
/// every reboot) and never the name in clear text.
/// </summary>
public static partial class GpuDeviceHistory
{
    public const string Prefix = "gpu.device.";
    public const string UtilizationSuffix = ".utilization_percent";
    public const string MemorySuffix = ".memory_used_percent";

    /// <summary>Length of a device key (hex digits).</summary>
    public const int KeyLength = 12;

    public static string Utilization(string key) => Prefix + key + UtilizationSuffix;

    public static string Memory(string key) => Prefix + key + MemorySuffix;

    /// <summary>True for a per-device metric name (known to the history service in addition to <see cref="ResourceMetrics.All"/>).</summary>
    public static bool IsDeviceMetric(string metric) => DeviceMetric().IsMatch(metric);

    /// <summary>The stable key of every device (by <see cref="GpuMetrics.Id"/>), in the order of <paramref name="devices"/>.</summary>
    public static IReadOnlyDictionary<string, string> Keys(IReadOnlyList<GpuMetrics> devices)
    {
        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var device in devices)
        {
            var identity = StableIdentity(device);
            if (identity is null)
            {
                // Windows LUIDs and macOS registry ids change on reboot: the device's description and its position among identical ones.
                var description = $"{device.Kind}|{device.DeviceType}|{device.Vendor}|{device.Name}";
                seen[description] = seen.TryGetValue(description, out var count) ? count + 1 : 1;
                identity = description + "|#" + seen[description];
            }
            keys.TryAdd(device.Id, Hash(identity));
        }
        return keys;
    }

    /// <summary>
    /// The memory figure of the device's chart: the dedicated memory in use (share of its size) for a discrete GPU or a GPU of unknown
    /// type, the shared system memory for an integrated GPU and an NPU (their dedicated memory is a small reserved window); the other one
    /// when only that is reported. Null when neither has a size.
    /// </summary>
    public static (double Percent, long Used, long Total, bool Shared)? MemoryFigure(GpuMetrics device)
    {
        var dedicated = device.MemoryTotalBytes is > 0 && device.MemoryUsedBytes is { } used ? (used, device.MemoryTotalBytes.Value) : ((long, long)?)null;
        var shared = device.SharedMemoryTotalBytes is > 0 && device.SharedMemoryUsedBytes is { } s ? (s, device.SharedMemoryTotalBytes.Value) : ((long, long)?)null;
        var preferShared = device.Kind == GpuKinds.Npu || device.DeviceType is GpuDeviceTypes.Integrated or GpuDeviceTypes.Npu;
        var (value, isShared) = preferShared ? (shared ?? dedicated, shared is not null) : (dedicated ?? shared, dedicated is null && shared is not null);
        if (value is not { } figure) return null;
        return (Math.Round(100.0 * figure.Item1 / figure.Item2, 1), figure.Item1, figure.Item2, isShared);
    }

    private static string? StableIdentity(GpuMetrics device)
    {
        if (!string.IsNullOrEmpty(device.PciAddress)) return "pci:" + device.PciAddress.ToLowerInvariant() + "|" + device.Kind;
        if (!string.IsNullOrEmpty(device.Uuid)) return "uuid:" + device.Uuid.ToLowerInvariant();
        // Linux device ids (pci:…, drm:card0, accel:accel0) and NVIDIA UUID ids stay the same across restarts.
        return device.Id.StartsWith("pci:", StringComparison.Ordinal) || device.Id.StartsWith("drm:", StringComparison.Ordinal)
            || device.Id.StartsWith("accel:", StringComparison.Ordinal) || device.Id.StartsWith("uuid:", StringComparison.Ordinal)
            ? device.Id
            : null;
    }

    private static string Hash(string identity) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..KeyLength];

    [GeneratedRegex(@"^gpu\.device\.[0-9a-f]{12}\.(utilization_percent|memory_used_percent)$", RegexOptions.CultureInvariant)]
    private static partial Regex DeviceMetric();
}
