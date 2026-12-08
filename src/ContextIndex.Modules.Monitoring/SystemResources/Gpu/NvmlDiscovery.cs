// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>What NVML answered: the NVIDIA GPUs in PCI bus order (index = position, the order of <c>CUDA_DEVICE_ORDER=PCI_BUS_ID</c>) and the driver version.</summary>
public sealed record NvmlAnswer(IReadOnlyList<LinuxNvidiaGpu> Gpus, string? DriverVersion);

/// <summary>
/// Asks the NVIDIA driver library (<c>libnvidia-ml.so.1</c>, in WSL 2 the Windows driver's in <c>/usr/lib/wsl/lib</c>) for the GPUs without Vulkan,
/// CUDA or a process: <c>nvmlInit_v2</c>, count, name, memory, PCI address and UUID per device, <c>nvmlSystemGetDriverVersion</c>,
/// <c>nvmlShutdown</c>. The question runs on its own thread with a time limit (a driver that hangs never blocks the caller, and a question that
/// is still stuck is not asked twice); a missing or broken library gives null. No new dependency: the library is loaded with
/// <see cref="System.Runtime.InteropServices.NativeLibrary"/>.
/// </summary>
internal static class NvmlDiscovery
{
    public static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(5);
    private static Thread? stuck;

    /// <summary>The real library, loaded, asked once and released again (null: no NVIDIA driver library, or it answers nothing).</summary>
    public static NvmlAnswer? Read()
    {
        var nvml = Nvml.TryLoad();
        if (nvml is null) return null;
        try
        {
            var devices = nvml.Sample().OrderBy(d => d.PciAddress ?? "￿", StringComparer.Ordinal).ToList();
            var driver = nvml.DriverVersion();
            return devices.Count == 0 ? null : new NvmlAnswer(devices.Select((d, i) => new LinuxNvidiaGpu(i, d.Name, d.Uuid, d.PciAddress, d.MemoryTotalBytes, d.MemoryUsedBytes,
                d.UtilizationPercent, driver, "nvml")).ToList(), driver);
        }
        finally { nvml.Shutdown(); }
    }

    /// <summary><paramref name="read"/> on a background thread, at most <paramref name="limit"/> (default <see cref="TimeLimit"/>); null on a timeout or a failure.</summary>
    public static NvmlAnswer? Query(Func<NvmlAnswer?> read, TimeSpan? limit = null)
    {
        if (stuck is { IsAlive: true }) return null;
        NvmlAnswer? answer = null;
        var thread = new Thread(() =>
        {
            try { answer = read(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { /* a broken library is no answer */ }
        }) { IsBackground = true, Name = "nvml-discovery" };
        // Without the caller's execution context: a thread kept in `stuck` for the life of the process must not keep the first caller's
        // async-local state (and with it a host and its services) reachable.
        thread.UnsafeStart();
        if (thread.Join(limit ?? TimeLimit)) return answer;
        stuck = thread;
        return null;
    }
}
