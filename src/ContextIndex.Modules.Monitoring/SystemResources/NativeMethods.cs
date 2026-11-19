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

    [LibraryImport("pdh.dll")]
    internal static partial uint PdhCloseQuery(IntPtr query);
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
internal sealed class Nvml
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

    private Nvml(IntPtr library)
    {
        count = Get<CountFn>(library, "nvmlDeviceGetCount_v2");
        handle = Get<HandleFn>(library, "nvmlDeviceGetHandleByIndex_v2");
        name = Get<NameFn>(library, "nvmlDeviceGetName");
        utilization = Get<UtilizationFn>(library, "nvmlDeviceGetUtilizationRates");
        memory = Get<MemoryFn>(library, "nvmlDeviceGetMemoryInfo");
        temperature = Get<TemperatureFn>(library, "nvmlDeviceGetTemperature");
    }

    /// <summary>Loads and initializes NVML, or returns null (no NVIDIA driver, unsupported platform or initialization error).</summary>
    public static Nvml? TryLoad()
    {
        string[] candidates = OperatingSystem.IsWindows()
            ? ["nvml.dll", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NVIDIA Corporation", "NVSMI", "nvml.dll")]
            : OperatingSystem.IsLinux() ? ["libnvidia-ml.so.1", "libnvidia-ml.so"] : [];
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

    public IReadOnlyList<GpuMetrics> Sample()
    {
        if (count(out var devices) != 0) return [];
        var list = new List<GpuMetrics>();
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
            list.Add(new GpuMetrics
            {
                Name = deviceName, Source = "nvml", UtilizationPercent = load, TemperatureCelsius = celsius,
                MemoryUsedBytes = hasMemory ? (long)m.Used : null, MemoryTotalBytes = hasMemory ? (long)m.Total : null,
            });
        }
        return list;
    }

    private static T Get<T>(IntPtr library, string export) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(library, export));
}
