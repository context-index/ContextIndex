// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The real resource probe with the drives of an example machine instead of this one's: the documentation must not show the volume
/// labels and the sizes of the machine that generates it. Two volumes, <c>C:\</c> "System" (holding the data directory) and
/// <c>E:\</c> "Data", with plausible sizes; the two disk devices keep the live activity of this machine's first two disks (the rates,
/// the queue, the charts), under the example names. Everything else (processor, memory, network, sensors) is the real sample.
/// </summary>
public sealed class DocsResourceProbe(IResourceProbe inner) : IResourceProbe
{
    private const long Gb = 1L << 30;

    public static readonly IReadOnlyList<VolumeMetrics> Volumes =
    [
        new() { Name = @"C:\", Label = "System", Format = "NTFS", TotalBytes = 476 * Gb, FreeBytes = 212 * Gb, IsDataVolume = true },
        new() { Name = @"E:\", Label = "Data", Format = "NTFS", TotalBytes = 931 * Gb, FreeBytes = 604 * Gb },
    ];

    /// <summary>
    /// The GPU environment the samples report while set (<c>wsl2</c>: the System monitor's WSL 2 note, captured on any machine); null: the real
    /// sample's.
    /// </summary>
    public static volatile string? GpuEnvironment;

    /// <summary>Registers it in a documentation host, in place of the real probe.</summary>
    public static void Register(IServiceCollection services) =>
        services.AddSingleton<IResourceProbe>(sp => new DocsResourceProbe(new ResourceProbe(sp.GetRequiredService<MonitoringOptions>().SystemMonitor)));

    public ResourceSnapshot Sample(string dataDirectory)
    {
        var snapshot = inner.Sample(dataDirectory);
        var real = snapshot.Disks;
        DiskDeviceMetrics Device(int index, string name) => (index < real.Count ? real[index] : new DiskDeviceMetrics { Name = name }) with
        {
            Name = name,
            HoldsDataDirectory = index == 0,
        };
        var system = Volumes[0];
        return snapshot with
        {
            Volumes = Volumes,
            Disks = [Device(0, "0 C:"), Device(1, "1 D:")],
            Disk = snapshot.Disk is { } disk ? disk with { Volume = system.Name, TotalBytes = system.TotalBytes, FreeBytes = system.FreeBytes } : null,
            GpuEnvironment = GpuEnvironment ?? snapshot.GpuEnvironment,
        };
    }

    public void Dispose() => inner.Dispose();
}
