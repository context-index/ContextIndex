// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// The real resource probe plus the long host-provided names other machines report: macOS APFS volumes and simulator runtime images
/// under long mount points, Kubernetes volume mounts, Windows volume GUID paths, Linux device-mapper disks, container bridges and
/// adapter descriptions, sensor chip names. The system monitor's tables must fit with them on any machine, not only the one the
/// tests run on.
/// </summary>
public sealed class LongHostNamesProbe(IResourceProbe inner) : IResourceProbe
{
    private const long Gb = 1L << 30;

    public static readonly IReadOnlyList<VolumeMetrics> Volumes =
    [
        new() { Name = "/System/Volumes/Data", Label = "Macintosh HD - Data", Format = "apfs", TotalBytes = 994 * Gb, FreeBytes = 412 * Gb },
        new()
        {
            Name = "/Library/Developer/CoreSimulator/Cryptex/Images/bundle/SimRuntimeBundle-8F2C4E1A-6B3D-4A5E-9C7F-1D2E3F4A5B6C", Format = "apfs",
            TotalBytes = 17 * Gb, FreeBytes = Gb,
        },
        new()
        {
            Name = "/Volumes/Time Machine Backups of the Design Studio MacBook Pro 2026", Label = "Backups of Design Studio MacBook Pro (encrypted)",
            Format = "apfs", TotalBytes = 3726 * Gb, FreeBytes = 1210 * Gb,
        },
        new()
        {
            Name = "/var/lib/kubelet/pods/7c9e6679-7425-40de-944b-e07fc1f90ae7/volumes/kubernetes.io~csi/pvc-5f8e3a1b-2c4d-4e6f-8a9b-0c1d2e3f4a5b/mount",
            Format = "ext4", TotalBytes = 200 * Gb, FreeBytes = 150 * Gb,
        },
        new() { Name = @"\\?\Volume{3f1c0b8a-9d2e-4f6a-8b0c-1d2e3f4a5b6c}\", Label = "Windows Recovery Environment", Format = "NTFS", TotalBytes = Gb, FreeBytes = Gb / 4 },
    ];

    public static readonly IReadOnlyList<DiskDeviceMetrics> Disks =
    [
        new() { Name = "luks-3f1c0b8a-9d2e-4f6a-8b0c-1d2e3f4a5b6c", ReadBytesPerSecond = 1_048_576, WriteBytesPerSecond = 524_288, ReadsPerSecond = 12, WritesPerSecond = 7, ActivePercent = 4, QueueLength = 0.02, LatencyMilliseconds = 0.4 },
    ];

    public static readonly IReadOnlyList<NetworkInterfaceMetrics> Network =
    [
        new()
        {
            Name = "br-3f1c0b8a9d2e4f6a8b0c1d2e3f4a5b6c.vlan4094", Kind = "virtual", ReceiveBytesPerSecond = 2048, SendBytesPerSecond = 1024, ReceivePacketsPerSecond = 3,
            SendPacketsPerSecond = 2, ErrorsPerSecond = 0, DiscardsPerSecond = 0, LinkSpeedBitsPerSecond = 10_000_000_000,
        },
        new()
        {
            Name = "Ethernet 3 (Thunderbolt Dock)", Description = "Intel(R) Ethernet Controller (3) I225-V #2 - Hyper-V-Virtual-Switch-Extension-Adapter-0000",
            Kind = "ethernet", ReceiveBytesPerSecond = 4096, SendBytesPerSecond = 512, LinkSpeedBitsPerSecond = 2_500_000_000,
        },
    ];

    public static readonly IReadOnlyList<TemperatureMetrics> Temperatures =
    [
        new() { Name = "nvme-pci-0400/Composite(Samsung_SSD_990_PRO_with_Heatsink_4TB)", Source = "hwmon", Celsius = 41, CriticalCelsius = 84.8 },
        new() { Name = "acpitz-acpi-0/_SB_.PCI0.LPCB.EC0_.THM0_thermal_zone_long_name", Source = "thermal", Celsius = 38 },
    ];

    public ResourceSnapshot Sample(string dataDirectory)
    {
        var snapshot = inner.Sample(dataDirectory);
        return snapshot with
        {
            Volumes = [.. snapshot.Volumes, .. Volumes],
            Disks = [.. snapshot.Disks, .. Disks],
            Network = [.. snapshot.Network, .. Network],
            Temperatures = [.. snapshot.Temperatures, .. Temperatures],
        };
    }

    public void Dispose() => inner.Dispose();
}
