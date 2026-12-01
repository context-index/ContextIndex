// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.Versioning;

namespace ContextIndex.Modules.Monitoring.SystemResources;

public sealed partial class ResourceProbe
{
    // ---------------------------------------------------------------- GPU

    /// <summary>Every GPU and NPU of any vendor (<see cref="GpuCollector"/>); "available", or why GPU metrics are not collected.</summary>
    private (IReadOnlyList<GpuMetrics> Gpus, string Status) Gpus(long timestamp)
    {
        try
        {
            return gpuCollector.Sample(timestamp);
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            return ([], "GPU metrics could not be read: " + ex.GetType().Name);
        }
    }

    /// <summary>"0000:01:00.0" from the card's <c>device</c> link (<c>../../../0000:01:00.0</c>), or null (not a PCI device, no link).</summary>
    internal static string? PciAddressOf(string device)
    {
        try
        {
            var target = new DirectoryInfo(device).LinkTarget;
            return PciAddress(target is null ? null : Path.GetFileName(target.TrimEnd('/')));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The name if it is a PCI address (<c>domain:bus:device.function</c>, lower case), else null.</summary>
    internal static string? PciAddress(string? name) =>
        name is { Length: 12 } n && PciName().IsMatch(n) ? n.ToLowerInvariant() : null;

    [System.Text.RegularExpressions.GeneratedRegex("^[0-9a-fA-F]{4}:[0-9a-fA-F]{2}:[0-9a-fA-F]{2}\\.[0-7]$")]
    private static partial System.Text.RegularExpressions.Regex PciName();

    // ---------------------------------------------------------------- disks

    private IReadOnlyList<DiskDeviceMetrics> Disks(long timestamp, VolumeMetrics? dataVolume, Dictionary<string, string> unavailable, double elapsed)
    {
        IReadOnlyList<DiskDeviceMetrics> disks = [];
        try
        {
            if (OperatingSystem.IsWindows() && pdh is PdhCounters counters)
            {
                disks = counters.Disks();
                // "0 C:" instances name the drive letters of the disk.
                var letter = dataVolume?.Name.Length >= 2 && dataVolume.Name[1] == ':' ? dataVolume.Name[..2] : null;
                if (letter is not null)
                    disks = disks.Select(d => d.Name.Split(' ').Skip(1).Contains(letter, StringComparer.OrdinalIgnoreCase) ? d with { HoldsDataDirectory = true } : d).ToList();
                if (elapsed <= 0 || disks.All(d => d.ReadBytesPerSecond is null)) unavailable[MetricGroups.Disks] = UnavailableReasons.Warmup;
            }
            else if (OperatingSystem.IsLinux() && linuxDisks is not null)
            {
                if (DateTime.UtcNow - linuxDataDisk.At > TimeSpan.FromMinutes(1))
                    linuxDataDisk = (dataVolume is null ? null : Safe(() => LinuxSources.DiskOfPath(linuxRoot, dataVolume.Name)), DateTime.UtcNow);
                var (list, available) = linuxDisks.Sample(timestamp, linuxDataDisk.Disk);
                disks = list;
                if (!available) unavailable[MetricGroups.Disks] = LinuxSources.InContainer(linuxRoot) ? UnavailableReasons.Container : UnavailableReasons.Error;
            }
            else
            {
                unavailable[MetricGroups.Disks] = UnavailableReasons.Platform;
            }
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            unavailable[MetricGroups.Disks] = UnavailableReasons.Error;
        }
        if (disks.Count == 0) unavailable.TryAdd(MetricGroups.Disks, UnavailableReasons.None);
        return disks;
    }

    /// <summary>All physical disks together (Windows: the _Total instance; Linux: the sum of whole disks).</summary>
    private (double? Read, double? Write) HostDiskRates(IReadOnlyList<DiskDeviceMetrics> disks)
    {
        if (OperatingSystem.IsWindows() && pdh is PdhCounters counters)
        {
            var (read, write) = Safe(counters.DiskBytesPerSecond);
            return (read is { } r ? Math.Round(r) : null, write is { } w ? Math.Round(w) : null);
        }
        var measured = disks.Where(d => d.ReadBytesPerSecond is not null).ToList();
        return measured.Count == 0 ? (null, null) : (Math.Round(measured.Sum(d => d.ReadBytesPerSecond!.Value)), Math.Round(measured.Sum(d => d.WriteBytesPerSecond ?? 0)));
    }

    // ---------------------------------------------------------------- sensors

    private IReadOnlyList<TemperatureMetrics> Temperatures(ContainerMetrics? container, Dictionary<string, string> unavailable)
    {
        if (!options.CollectSensors)
        {
            unavailable[MetricGroups.Sensors] = UnavailableReasons.Disabled;
            return [];
        }
        IReadOnlyList<TemperatureMetrics> list = [];
        try
        {
            if (OperatingSystem.IsWindows() && pdh is PdhCounters { HasThermalCounters: true } counters) list = counters.Temperatures();
            else if (OperatingSystem.IsLinux())
            {
                var hwmon = LinuxSources.ReadHwmon(linuxRoot);
                list = hwmon.Count > 0 ? hwmon : LinuxSources.ReadThermalZones(linuxRoot);
            }
            else if (!OperatingSystem.IsWindows())
            {
                unavailable[MetricGroups.Sensors] = UnavailableReasons.Platform;
                return [];
            }
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            unavailable[MetricGroups.Sensors] = UnavailableReasons.Error;
            return [];
        }
        if (list.Count == 0) unavailable[MetricGroups.Sensors] = container is { InContainer: true } ? UnavailableReasons.Container : UnavailableReasons.None;
        return list;
    }
}
