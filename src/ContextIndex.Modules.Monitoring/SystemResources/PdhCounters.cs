using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Windows performance counters (PDH, part of every Windows installation): host CPU utility, disk throughput and GPU engine
/// utilization / dedicated video memory of any vendor (WDDM 2.x). Rate counters need two collections, so the first
/// sample after start reports no values.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed partial class PdhCounters : IDisposable
{
    private readonly IntPtr query;
    private readonly IntPtr cpuUtility;
    private readonly IntPtr diskRead;
    private readonly IntPtr diskWrite;
    private readonly IntPtr gpuEngine;
    private readonly IntPtr gpuMemory;

    private PdhCounters(IntPtr query, bool includeGpu)
    {
        this.query = query;
        // "% Processor Utility" is what Task Manager shows: work done relative to the nominal frequency (turbo boost
        // counts), so it is higher than the time-based "% Processor Time" under load. Values above 100 are capped.
        cpuUtility = Add(@"\Processor Information(_Total)\% Processor Utility");
        diskRead = Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
        diskWrite = Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
        if (includeGpu)
        {
            gpuEngine = Add(@"\GPU Engine(*)\Utilization Percentage");
            gpuMemory = Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
        }
    }

    public bool HasGpuCounters => gpuEngine != IntPtr.Zero;

    public static PdhCounters? TryCreate(bool includeGpu)
    {
        try
        {
            if (WindowsNative.PdhOpenQuery(null, IntPtr.Zero, out var query) != 0) return null;
            var counters = new PdhCounters(query, includeGpu);
            WindowsNative.PdhCollectQueryData(query);
            return counters;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    private IntPtr Add(string path) => WindowsNative.PdhAddEnglishCounter(query, path, IntPtr.Zero, out var counter) == 0 ? counter : IntPtr.Zero;

    public void Collect() => WindowsNative.PdhCollectQueryData(query);

    /// <summary>Host CPU use as Task Manager reports it (0-100), or null before the second collection or without the counter.</summary>
    public double? CpuUtilityPercent() => Value(cpuUtility) is { } value ? Math.Clamp(value, 0, 100) : null;

    public (double? Read, double? Write) DiskBytesPerSecond() => (Value(diskRead), Value(diskWrite));

    /// <summary>Per adapter (LUID): utilization of its busiest engine type (sum over processes, as Task Manager shows) and dedicated memory in use.</summary>
    public IReadOnlyList<GpuMetrics> Gpus()
    {
        if (gpuEngine == IntPtr.Zero) return [];
        var engines = Array(gpuEngine);
        var memory = Array(gpuMemory);
        var adapters = new SortedDictionary<string, (Dictionary<string, double> Engines, long? Memory)>(StringComparer.Ordinal);
        foreach (var (instance, value) in engines)
        {
            var match = EngineInstance().Match(instance);
            if (!match.Success) continue;
            var luid = match.Groups["luid"].Value;
            if (!adapters.TryGetValue(luid, out var adapter)) adapters[luid] = adapter = (new Dictionary<string, double>(StringComparer.Ordinal), null);
            var engine = match.Groups["engine"].Value;
            adapter.Engines[engine] = adapter.Engines.GetValueOrDefault(engine) + value;
        }
        foreach (var (instance, value) in memory)
        {
            var match = AdapterInstance().Match(instance);
            if (!match.Success) continue;
            var luid = match.Groups["luid"].Value;
            adapters[luid] = adapters.TryGetValue(luid, out var adapter)
                ? (adapter.Engines, (adapter.Memory ?? 0) + (long)value)
                : (new Dictionary<string, double>(StringComparer.Ordinal), (long)value);
        }
        var index = 0;
        return adapters.Values
            .Where(a => a.Engines.Count > 0 || a.Memory is > 0)
            .Select(a => new GpuMetrics
            {
                Name = $"GPU {index++}", Source = "pdh",
                UtilizationPercent = a.Engines.Count == 0 ? null : Math.Round(Math.Min(100, a.Engines.Values.Max()), 1),
                MemoryUsedBytes = a.Memory,
            })
            .ToList();
    }

    private static double? Value(IntPtr counter)
    {
        if (counter == IntPtr.Zero) return null;
        if (WindowsNative.PdhGetFormattedCounterValue(counter, WindowsNative.PdhFmtDouble | WindowsNative.PdhFmtNoCap100, out _, out var value) != 0) return null;
        return value.CStatus is 0 or 1 ? Math.Max(0, value.DoubleValue) : null;
    }

    private static List<(string Instance, double Value)> Array(IntPtr counter)
    {
        var result = new List<(string, double)>();
        if (counter == IntPtr.Zero) return result;
        uint size = 0;
        var status = WindowsNative.PdhGetFormattedCounterArray(counter, WindowsNative.PdhFmtDouble | WindowsNative.PdhFmtNoCap100, ref size, out var count, IntPtr.Zero);
        if (status != WindowsNative.PdhMoreData || size == 0 || size > 64 * 1024 * 1024) return result;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            if (WindowsNative.PdhGetFormattedCounterArray(counter, WindowsNative.PdhFmtDouble | WindowsNative.PdhFmtNoCap100, ref size, out count, buffer) != 0) return result;
            // PDH_FMT_COUNTERVALUE_ITEM_W: LPWSTR name; PDH_FMT_COUNTERVALUE { DWORD status; (padding); double value }.
            var itemSize = IntPtr.Size + 16;
            for (var i = 0; i < count; i++)
            {
                var item = buffer + i * itemSize;
                var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                var cstatus = (uint)Marshal.ReadInt32(item + IntPtr.Size);
                var value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item + IntPtr.Size + 8));
                if (name is not null && cstatus is 0 or 1) result.Add((name, value));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return result;
    }

    [GeneratedRegex(@"luid_(?<luid>0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+).*engtype_(?<engine>.+)$")]
    private static partial Regex EngineInstance();

    [GeneratedRegex(@"luid_(?<luid>0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+)")]
    private static partial Regex AdapterInstance();

    public void Dispose() => WindowsNative.PdhCloseQuery(query);
}
