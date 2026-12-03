// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>Windows platform APIs (kernel32, pdh) used for host statistics. All callers handle failures by reporting "unavailable".</summary>
[SupportedOSPlatform("windows")]
internal static partial class WindowsNative
{
    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetSystemTimes(out long idleTime, out long kernelTime, out long userTime);

    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetLogicalProcessorInformationEx(int relationshipType, IntPtr buffer, ref uint returnedLength);

    [StructLayout(LayoutKind.Sequential)]
    internal struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

    [LibraryImport("kernel32.dll")]
    internal static partial IntPtr GetCurrentProcess();

    /// <summary>PERFORMANCE_INFORMATION (psapi.h); sizes are in pages of <see cref="PageSize"/> bytes.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct PerformanceInformation
    {
        public uint Size;
        public nuint CommitTotal;
        public nuint CommitLimit;
        public nuint CommitPeak;
        public nuint PhysicalTotal;
        public nuint PhysicalAvailable;
        public nuint SystemCache;
        public nuint KernelTotal;
        public nuint KernelPaged;
        public nuint KernelNonpaged;
        public nuint PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }

    /// <summary>PROCESS_MEMORY_COUNTERS_EX (psapi.h).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessMemoryCounters
    {
        public uint Size;
        public uint PageFaultCount;
        public nuint PeakWorkingSetSize;
        public nuint WorkingSetSize;
        public nuint QuotaPeakPagedPoolUsage;
        public nuint QuotaPagedPoolUsage;
        public nuint QuotaPeakNonPagedPoolUsage;
        public nuint QuotaNonPagedPoolUsage;
        public nuint PagefileUsage;
        public nuint PeakPagefileUsage;
        public nuint PrivateUsage;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "K32GetProcessMemoryInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetProcessMemoryInfo(IntPtr process, ref ProcessMemoryCounters counters, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetProcessHandleCount(IntPtr process, out uint count);

    [LibraryImport("kernel32.dll", EntryPoint = "K32GetPerformanceInfo", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool GetPerformanceInfo(ref PerformanceInformation information, uint size);

    // ---------------------------------------------------------------- PDH (performance counters)
    internal const uint PdhFmtDouble = 0x00000200;
    internal const uint PdhFmtNoCap100 = 0x00008000;
    internal const uint PdhMoreData = 0x800007D2;

    [StructLayout(LayoutKind.Explicit, Size = 16)]
    internal struct PdhFmtCounterValue
    {
        [FieldOffset(0)] public uint CStatus;
        [FieldOffset(8)] public double DoubleValue;
    }

    [LibraryImport("pdh.dll", EntryPoint = "PdhOpenQueryW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint PdhOpenQuery(string? dataSource, IntPtr userData, out IntPtr query);

    [LibraryImport("pdh.dll", EntryPoint = "PdhAddEnglishCounterW", StringMarshalling = StringMarshalling.Utf16)]
    internal static partial uint PdhAddEnglishCounter(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);

    [LibraryImport("pdh.dll")]
    internal static partial uint PdhCollectQueryData(IntPtr query);

    [LibraryImport("pdh.dll")]
    internal static partial uint PdhGetFormattedCounterValue(IntPtr counter, uint format, out uint type, out PdhFmtCounterValue value);

    [LibraryImport("pdh.dll", EntryPoint = "PdhGetFormattedCounterArrayW")]
    internal static partial uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr itemBuffer);

    /// <summary>PDH_RAW_COUNTER: status, time stamp, first and second raw value (e.g. used and total pages of a paging file).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct PdhRawCounter
    {
        public uint CStatus;
        public uint TimeStampLow;
        public uint TimeStampHigh;
        public long FirstValue;
        public long SecondValue;
        public uint MultiCount;
    }

    [LibraryImport("pdh.dll")]
    internal static partial uint PdhGetRawCounterValue(IntPtr counter, out uint type, out PdhRawCounter value);

    [LibraryImport("pdh.dll")]
    internal static partial uint PdhCloseQuery(IntPtr query);
}

/// <summary>libc functions of Linux.</summary>
[SupportedOSPlatform("linux")]
internal static partial class LinuxNative
{
    [LibraryImport("libc", EntryPoint = "getloadavg")]
    internal static partial int GetLoadAverage([Out] double[] loads, int count);
}

/// <summary>macOS platform APIs (libSystem: sysctl and Mach host statistics).</summary>
[SupportedOSPlatform("macos")]
internal static partial class MacNative
{
    private const string LibSystem = "/usr/lib/libSystem.dylib";
    internal const int HostCpuLoadInfo = 3;
    internal const int HostCpuLoadInfoCount = 4;
    internal const int HostVmInfo64 = 4;
    internal const int HostVmInfo64Count = 38;

    [LibraryImport(LibSystem, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int sysctlbyname(string name, byte[]? oldValue, ref nint oldLength, IntPtr newValue, nint newLength);

    [LibraryImport(LibSystem)]
    internal static partial uint mach_host_self();

    [LibraryImport(LibSystem)]
    internal static partial int host_statistics(uint host, int flavor, [Out] int[] info, ref uint count);

    [LibraryImport(LibSystem)]
    internal static partial int host_statistics64(uint host, int flavor, [Out] int[] info, ref uint count);

    internal const int ProcessorCpuLoadInfo = 2;

    /// <summary>Per-processor tick counters (user, system, idle, nice per CPU); the buffer must be released with vm_deallocate.</summary>
    [LibraryImport(LibSystem)]
    internal static partial int host_processor_info(uint host, int flavor, out uint processorCount, out IntPtr info, out uint infoCount);

    [LibraryImport(LibSystem)]
    internal static partial int vm_deallocate(uint task, IntPtr address, nuint size);

    [LibraryImport(LibSystem)]
    internal static partial int getloadavg([Out] double[] loads, int count);

    /// <summary>mach_task_self() is a macro over the exported variable mach_task_self_ (0 when it cannot be resolved).</summary>
    internal static uint TaskSelf()
    {
        if (!NativeLibrary.TryLoad(LibSystem, out var library) || !NativeLibrary.TryGetExport(library, "mach_task_self_", out var variable)) return 0;
        return (uint)Marshal.ReadInt32(variable);
    }

    internal static byte[]? SysctlBytes(string name)
    {
        nint length = 0;
        if (sysctlbyname(name, null, ref length, IntPtr.Zero, 0) != 0 || length <= 0 || length > 4096) return null;
        var buffer = new byte[length];
        return sysctlbyname(name, buffer, ref length, IntPtr.Zero, 0) == 0 ? buffer[..(int)length] : null;
    }

    internal static long? SysctlInteger(string name) => SysctlBytes(name) switch
    {
        { Length: 4 } b => BitConverter.ToInt32(b),
        { Length: 8 } b => BitConverter.ToInt64(b),
        _ => null,
    };

    internal static string? SysctlString(string name) =>
        SysctlBytes(name) is { Length: > 0 } b ? System.Text.Encoding.UTF8.GetString(b).TrimEnd('\0').Trim() : null;
}

/// <summary>
/// NVIDIA Management Library, loaded dynamically from the display driver (nvml.dll / libnvidia-ml.so.1). Nothing is
/// installed by ContextIndex: without an NVIDIA driver this reports no GPUs.
/// </summary>
internal sealed class Nvml : INvidiaLibrary
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int InitFn();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int CountFn(out uint count);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int HandleFn(uint index, out IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int NameFn(IntPtr device, [Out, MarshalAs(UnmanagedType.LPArray, SizeParamIndex = 2)] byte[] name, uint length);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int UtilizationFn(IntPtr device, out Utilization utilization);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int MemoryFn(IntPtr device, out Memory memory);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int TemperatureFn(IntPtr device, int sensor, out uint temperature);

    [StructLayout(LayoutKind.Sequential)] private struct Utilization { public uint Gpu; public uint Memory; }
    [StructLayout(LayoutKind.Sequential)] private struct Memory { public ulong Total; public ulong Free; public ulong Used; }

    private readonly CountFn count;
    private readonly HandleFn handle;
    private readonly NameFn name;
    private readonly UtilizationFn utilization;
    private readonly MemoryFn memory;
    private readonly TemperatureFn temperature;
    private readonly PowerFn? power;
    private readonly NameFn? uuid;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PowerFn(IntPtr device, out uint milliwatts);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int PciFn(IntPtr device, [Out] byte[] pciInfo);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int DriverVersionFn([Out] byte[] version, uint length);
    private readonly PciFn? pci;
    private readonly DriverVersionFn? driverVersion;
    private readonly InitFn? shutdown;

    private Nvml(IntPtr library)
    {
        driverVersion = NativeLibrary.TryGetExport(library, "nvmlSystemGetDriverVersion", out var versionExport) ? Marshal.GetDelegateForFunctionPointer<DriverVersionFn>(versionExport) : null;
        shutdown = NativeLibrary.TryGetExport(library, "nvmlShutdown", out var shutdownExport) ? Marshal.GetDelegateForFunctionPointer<InitFn>(shutdownExport) : null;
        count =Get<CountFn>(library, "nvmlDeviceGetCount_v2");
        handle = Get<HandleFn>(library, "nvmlDeviceGetHandleByIndex_v2");
        name = Get<NameFn>(library, "nvmlDeviceGetName");
        utilization = Get<UtilizationFn>(library, "nvmlDeviceGetUtilizationRates");
        memory = Get<MemoryFn>(library, "nvmlDeviceGetMemoryInfo");
        temperature = Get<TemperatureFn>(library, "nvmlDeviceGetTemperature");
        // Optional (not every driver/board reports power).
        power = NativeLibrary.TryGetExport(library, "nvmlDeviceGetPowerUsage", out var powerExport) ? Marshal.GetDelegateForFunctionPointer<PowerFn>(powerExport) : null;
        // The UUID matches the GPU to Vulkan's deviceUUID (the device a chat or embedding model runs on).
        uuid = NativeLibrary.TryGetExport(library, "nvmlDeviceGetUUID", out var uuidExport) ? Marshal.GetDelegateForFunctionPointer<NameFn>(uuidExport) : null;
        // The PCI address matches the device to the Windows adapter or the Linux DRM card, so a GPU is never listed twice.
        foreach (var export in new[] { "nvmlDeviceGetPciInfo_v3", "nvmlDeviceGetPciInfo_v2", "nvmlDeviceGetPciInfo" })
            if (NativeLibrary.TryGetExport(library, export, out var pciExport))
            {
                pci = Marshal.GetDelegateForFunctionPointer<PciFn>(pciExport);
                break;
            }
    }

    /// <summary>Loads and initializes NVML, or returns null (no NVIDIA driver, unsupported platform or initialization error).</summary>
    public static Nvml? TryLoad()
    {
        string[] candidates = OperatingSystem.IsWindows()
            ? ["nvml.dll", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll")]
            // WSL 2: the Windows driver's library is in /usr/lib/wsl/lib (on the loader path through ld.wsl.conf, which not every image keeps).
            : OperatingSystem.IsLinux() ? ["libnvidia-ml.so.1", "libnvidia-ml.so", "/usr/lib/wsl/lib/libnvidia-ml.so.1"] : [];
        foreach (var candidate in candidates)
        {
            try
            {
                if (!NativeLibrary.TryLoad(candidate, out var library)) continue;
                if (!NativeLibrary.TryGetExport(library, "nvmlInit_v2", out var init)) continue;
                if (Marshal.GetDelegateForFunctionPointer<InitFn>(init)() != 0) continue;
                return new Nvml(library);
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or InvalidOperationException
                                           or MarshalDirectiveException)
            {
            }
        }
        return null;
    }

    /// <summary>The driver version ("580.95.05"), or null.</summary>
    public string? DriverVersion()
    {
        if (driverVersion is null) return null;
        var buffer = new byte[96];
        var text = driverVersion(buffer, (uint)buffer.Length) == 0 ? System.Text.Encoding.ASCII.GetString(buffer).TrimEnd('\0').Trim() : "";
        return text.Length > 0 ? text : null;
    }

    /// <summary>Releases this instance's NVML initialization (NVML counts them: other instances keep working).</summary>
    public void Shutdown()
    {
        try { _ = shutdown?.Invoke(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { /* the answer is known; a failing cleanup changes nothing */ }
    }

    public IReadOnlyList<NvidiaDevice> Sample()
    {
        if (count(out var devices) != 0) return [];
        var list = new List<NvidiaDevice>();
        for (uint i = 0; i < Math.Min(devices, 16u); i++)
        {
            if (handle(i, out var device) != 0) continue;
            var buffer = new byte[96];
            var deviceName = name(device, buffer, (uint)buffer.Length) == 0
                ? System.Text.Encoding.ASCII.GetString(buffer).TrimEnd('\0').Trim() : $"NVIDIA GPU {i}";
            double? load = utilization(device, out var u) == 0 ? u.Gpu : null;
            Memory m = default;
            var hasMemory = memory(device, out m) == 0;
            double? celsius = temperature(device, 0, out var t) == 0 ? t : null;
            double? watts = power is not null && power(device, out var mw) == 0 ? Math.Round(mw / 1000.0, 1) : null;
            list.Add(new NvidiaDevice(deviceName, UuidOf(device), PciOf(device), load, hasMemory ? (long)m.Used : null, hasMemory ? (long)m.Total : null,
                celsius, watts));
        }
        return list;
    }

    /// <summary>nvmlPciInfo_t.busId ("00000000:01:00.0", 32 bytes at offset 36) as a PCI address "0000:01:00.0", or null.</summary>
    private string? PciOf(IntPtr device)
    {
        if (pci is null) return null;
        var buffer = new byte[68];
        if (pci(device, buffer) != 0) return null;
        return NormalizePciBusId(System.Text.Encoding.ASCII.GetString(buffer, 36, 32).TrimEnd('\0'));
    }

    /// <summary>"00000000:01:00.0" (NVML: 8-digit domain) → "0000:01:00.0"; null when it is not a PCI bus id.</summary>
    internal static string? NormalizePciBusId(string? busId)
    {
        if (string.IsNullOrWhiteSpace(busId)) return null;
        var parts = busId.Trim().ToLowerInvariant().Split(':');
        if (parts.Length != 3 || parts[0].Length is < 4 or > 8) return null;
        return ResourceProbe.PciAddress(parts[0][^4..] + ":" + parts[1] + ":" + parts[2]);
    }

    private string? UuidOf(IntPtr device)
    {
        if (uuid is null) return null;
        var buffer = new byte[96];
        return uuid(device, buffer, (uint)buffer.Length) == 0 ? NormalizeUuid(System.Text.Encoding.ASCII.GetString(buffer).TrimEnd('\0')) : null;
    }

    /// <summary>"GPU-8c5f1e2a-…" → 32 lower-case hex digits (Vulkan's deviceUUID format), else null.</summary>
    internal static string? NormalizeUuid(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var value = text.Trim();
        if (value.StartsWith("GPU-", StringComparison.OrdinalIgnoreCase) || value.StartsWith("MIG-", StringComparison.OrdinalIgnoreCase)) value = value[4..];
        var hex = value.Replace("-", "", StringComparison.Ordinal).ToLowerInvariant();
        return hex.Length == 32 && hex.All(char.IsAsciiHexDigit) ? hex : null;
    }

    private static T Get<T>(IntPtr library, string export) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, export));
}
