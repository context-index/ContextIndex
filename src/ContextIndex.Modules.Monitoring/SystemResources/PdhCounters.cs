// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Windows performance counters (PDH, part of every Windows installation, readable without elevation) — the same counters
/// Task Manager and Resource Monitor use: CPU time per logical processor and clock, CPU time by mode, memory lists and
/// paging files, physical disks, ACPI thermal zones and GPU engines / adapter memory of any vendor (WDDM 2.x). One query is
/// collected per sample; rate counters need two collections, so the first sample after start reports no rates.
/// English counter paths are used, so the probe works on every display language.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class PdhCounters : IDisposable
{
    private readonly IntPtr query;
    private readonly IntPtr cpuTime, coreTime, cpuUser, cpuPrivileged, cpuInterrupt, cpuDpc, cpuFrequency, cpuPerformance, corePerformance;
    private readonly IntPtr memoryFree, standbyReserve, standbyNormal, standbyCore, modified, pagingFile;
    private readonly IntPtr diskRead, diskWrite, diskReads, diskWrites, diskIdle, diskQueue, diskLatency, diskTotalRead, diskTotalWrite;
    private readonly IntPtr thermalPrecise, thermal;
    private readonly IntPtr gpuEngine, gpuDedicated, gpuShared, npuEngine;

    private PdhCounters(IntPtr query, bool includeGpu, bool includeSensors)
    {
        this.query = query;
        // Busy share of processor time — what Task Manager shows (CpuTimeShares). The probe takes the whole computer from
        // GetSystemTimes; the _Total instance is the fallback. Not "% Processor Utility": it is scaled by the clock relative to
        // the nominal frequency, exceeds 100 with turbo boost and is only Task Manager's optional "CPU Utility" column now.
        cpuTime = Add(@"\Processor Information(_Total)\% Processor Time");
        coreTime = Add(@"\Processor Information(*)\% Processor Time");
        cpuUser = Add(@"\Processor Information(_Total)\% User Time");
        cpuPrivileged = Add(@"\Processor Information(_Total)\% Privileged Time");
        cpuInterrupt = Add(@"\Processor Information(_Total)\% Interrupt Time");
        cpuDpc = Add(@"\Processor Information(_Total)\% DPC Time");
        // Task Manager's "Speed": the nominal (base) frequency × "% Processor Performance".
        cpuFrequency = Add(@"\Processor Information(_Total)\Processor Frequency");
        cpuPerformance = Add(@"\Processor Information(_Total)\% Processor Performance");
        corePerformance = Add(@"\Processor Information(*)\% Processor Performance");
        memoryFree = Add(@"\Memory\Free & Zero Page List Bytes");
        standbyReserve = Add(@"\Memory\Standby Cache Reserve Bytes");
        standbyNormal = Add(@"\Memory\Standby Cache Normal Priority Bytes");
        standbyCore = Add(@"\Memory\Standby Cache Core Bytes");
        modified = Add(@"\Memory\Modified Page List Bytes");
        pagingFile = Add(@"\Paging File(_Total)\% Usage");
        diskRead = Add(@"\PhysicalDisk(*)\Disk Read Bytes/sec");
        diskWrite = Add(@"\PhysicalDisk(*)\Disk Write Bytes/sec");
        diskReads = Add(@"\PhysicalDisk(*)\Disk Reads/sec");
        diskWrites = Add(@"\PhysicalDisk(*)\Disk Writes/sec");
        diskIdle = Add(@"\PhysicalDisk(*)\% Idle Time");
        diskQueue = Add(@"\PhysicalDisk(*)\Avg. Disk Queue Length");
        diskLatency = Add(@"\PhysicalDisk(*)\Avg. Disk sec/Transfer");
        diskTotalRead = Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
        diskTotalWrite = Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
        if (includeSensors)
        {
            // Tenths of kelvin (Windows 10 1709+), with the whole-kelvin counter as a fallback.
            thermalPrecise = Add(@"\Thermal Zone Information(*)\High Precision Temperature");
            if (thermalPrecise == IntPtr.Zero) thermal = Add(@"\Thermal Zone Information(*)\Temperature");
        }
        if (includeGpu)
        {
            gpuEngine = Add(@"\GPU Engine(*)\Utilization Percentage");
            gpuDedicated = Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
            gpuShared = Add(@"\GPU Adapter Memory(*)\Shared Usage");
            // NPUs are compute-only adapters of the same counter sets; Windows versions with a separate NPU counter set report it here.
            npuEngine = Add(@"\NPU Engine(*)\Utilization Percentage");
        }
    }

    public bool HasGpuCounters => gpuEngine != IntPtr.Zero;

    public bool HasThermalCounters => thermalPrecise != IntPtr.Zero || thermal != IntPtr.Zero;

    public static PdhCounters? TryCreate(bool includeGpu, bool includeSensors = true)
    {
        try
        {
            if (WindowsNative.PdhOpenQuery(null, IntPtr.Zero, out var query) != 0) return null;
            var counters = new PdhCounters(query, includeGpu, includeSensors);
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

    // ---------------------------------------------------------------- CPU

    /// <summary>Busy share of all processors' time (0-100, one decimal), or null before the second collection or without the counter.</summary>
    public double? CpuTimePercent() => Round1(Value(cpuTime));

    /// <summary>Busy share of time per logical processor ("group,number" instances), ordered by group and number, with its clock.</summary>
    public IReadOnlyList<CoreMetrics> Cores()
    {
        var busy = Processors(Array(coreTime));
        if (busy.Count == 0) return [];
        var performance = Processors(Array(corePerformance)).ToDictionary(p => p.Key, p => p.Value);
        var baseMhz = Value(cpuFrequency);
        return busy.Select((core, index) => new CoreMetrics(index, Math.Round(Math.Clamp(core.Value, 0, 100), 1),
                baseMhz is > 0 && performance.TryGetValue(core.Key, out var perf) ? Math.Round(baseMhz.Value * perf / 100) : null))
            .ToList();
    }

    /// <summary>Time-based user, privileged (kernel, including interrupts and DPCs) and interrupt + DPC shares of all processors.</summary>
    public (double? User, double? Kernel, double? Interrupt) CpuTimes()
    {
        var interrupt = Value(cpuInterrupt) is { } i && Value(cpuDpc) is { } d ? Math.Round(Math.Min(100, i + d), 1) : (double?)null;
        return (Round1(Value(cpuUser)), Round1(Value(cpuPrivileged)), interrupt);
    }

    /// <summary>Current clock (base × performance) and the nominal base clock in MHz.</summary>
    public (double? Current, double? Base) Frequency()
    {
        var baseMhz = Value(cpuFrequency);
        if (baseMhz is not > 0) return (null, null);
        return (Value(cpuPerformance) is { } perf ? Math.Round(baseMhz.Value * perf / 100) : null, baseMhz);
    }

    private static List<KeyValuePair<(int Group, int Number), double>> Processors(List<(string Instance, double Value)> values)
    {
        var list = new List<KeyValuePair<(int, int), double>>();
        foreach (var (instance, value) in values)
        {
            // "0,5" = group 0, processor 5; "_Total" and "0,_Total" are aggregates.
            var parts = instance.Split(',');
            if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var group)
                || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)) continue;
            list.Add(new((group, number), value));
        }
        list.Sort((a, b) => a.Key.CompareTo(b.Key));
        return list;
    }

    // ---------------------------------------------------------------- memory

    /// <summary>Free (free + zero lists) and cached (standby lists + modified list, Task Manager's "Cached") bytes.</summary>
    public (long? Free, long? Cached) Memory()
    {
        var free = Value(memoryFree);
        var standby = Value(standbyReserve) is { } r && Value(standbyNormal) is { } n && Value(standbyCore) is { } c ? r + n + c : (double?)null;
        var cached = standby is { } s && Value(modified) is { } m ? s + m : standby;
        return (free is { } f ? (long)f : null, cached is { } value ? (long)value : null);
    }

    /// <summary>Used and total size of all paging files, in pages (the raw counter of "% Usage" carries both).</summary>
    public (long Used, long Total)? PagingFilePages()
    {
        if (pagingFile == IntPtr.Zero || WindowsNative.PdhGetRawCounterValue(pagingFile, out _, out var raw) != 0 || raw.CStatus is not (0 or 1)) return null;
        return raw.SecondValue > 0 ? (Math.Max(0, raw.FirstValue), raw.SecondValue) : null;
    }

    // ---------------------------------------------------------------- disks

    public (double? Read, double? Write) DiskBytesPerSecond() => (Value(diskTotalRead), Value(diskTotalWrite));

    /// <summary>Physical disks ("0 C:" instances), with Task Manager's active time (100 − % idle time).</summary>
    public IReadOnlyList<DiskDeviceMetrics> Disks()
    {
        var read = ByInstance(diskRead);
        if (read.Count == 0) return [];
        var write = ByInstance(diskWrite);
        var reads = ByInstance(diskReads);
        var writes = ByInstance(diskWrites);
        var idle = ByInstance(diskIdle);
        var queue = ByInstance(diskQueue);
        var latency = ByInstance(diskLatency);
        return read.Keys.Where(k => k != "_Total").OrderBy(DiskOrder).ThenBy(k => k, StringComparer.Ordinal).Select(name => new DiskDeviceMetrics
        {
            Name = name,
            ReadBytesPerSecond = Math.Round(read[name]), WriteBytesPerSecond = Rounded(write, name, 0),
            ReadsPerSecond = Rounded(reads, name, 1), WritesPerSecond = Rounded(writes, name, 1),
            ActivePercent = idle.TryGetValue(name, out var i) ? Math.Round(Math.Clamp(100 - i, 0, 100), 1) : null,
            QueueLength = Rounded(queue, name, 2),
            LatencyMilliseconds = latency.TryGetValue(name, out var l) ? Math.Round(l * 1000, 2) : null,
        }).ToList();

        static double? Rounded(Dictionary<string, double> values, string name, int digits) => values.TryGetValue(name, out var v) ? Math.Round(v, digits) : null;
        static int DiskOrder(string name) => int.TryParse(name.Split(' ')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : int.MaxValue;
    }

    // ---------------------------------------------------------------- sensors

    /// <summary>ACPI thermal zones (e.g. "\_TZ.THRM"); kelvin converted to °C.</summary>
    public IReadOnlyList<TemperatureMetrics> Temperatures()
    {
        var precise = thermalPrecise != IntPtr.Zero;
        var list = new List<TemperatureMetrics>();
        foreach (var (instance, value) in Array(precise ? thermalPrecise : thermal))
        {
            var celsius = Math.Round((precise ? value / 10.0 : value) - 273.15, 1);
            // Zones without a sensor report 0 K.
            if (celsius is <= -40 or >= 150) continue;
            list.Add(new TemperatureMetrics { Name = instance, Source = "acpi", Celsius = celsius });
        }
        return list.OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
    }

    // ---------------------------------------------------------------- GPU

    /// <summary>Per adapter LUID: busiest engine, engine types, dedicated and shared memory in use; null without the GPU counters.</summary>
    /// <remarks>
    /// When PDH cannot format a whole collection (it reports invalid data for the entire GPU array now and then), the previous readings
    /// are used for up to two samples instead of an empty list: before, such a sample lost every adapter the counters had reported (on a
    /// hybrid laptop the integrated GPU and the NPU vanished and only the NVIDIA driver library's GPU was left).
    /// </remarks>
    public List<WindowsGpu.Adapter>? GpuAdapters()
    {
        if (gpuEngine == IntPtr.Zero) return null;
        var engines = Held(gpuEngine, ref lastEngines);
        if (npuEngine != IntPtr.Zero && TryArray(npuEngine, out var npu)) engines = [.. engines, .. npu];
        return WindowsGpu.Aggregate(engines, Held(gpuDedicated, ref lastDedicated), Held(gpuShared, ref lastShared), engineNames);
    }

    private (List<(string Instance, double Value)> Values, int Misses) lastEngines = ([], 0), lastDedicated = ([], 0), lastShared = ([], 0);

    private static List<(string Instance, double Value)> Held(IntPtr counter, ref (List<(string Instance, double Value)> Values, int Misses) last)
    {
        if (TryArray(counter, out var values))
        {
            last = (values, 0);
            return values;
        }
        if (last.Misses >= 2) return values;
        last.Misses++;
        return last.Values;
    }

    private readonly Dictionary<string, WindowsGpu.EngineKey?> engineNames = new(StringComparer.Ordinal);

    // ---------------------------------------------------------------- PDH helpers

    private static double? Round1(double? value) => value is { } v ? Math.Round(Math.Clamp(v, 0, 100), 1) : null;

    private static double? Value(IntPtr counter)
    {
        if (counter == IntPtr.Zero) return null;
        if (WindowsNative.PdhGetFormattedCounterValue(counter, WindowsNative.PdhFmtDouble | WindowsNative.PdhFmtNoCap100, out _, out var value) != 0) return null;
        return value.CStatus is 0 or 1 ? Math.Max(0, value.DoubleValue) : null;
    }

    private static Dictionary<string, double> ByInstance(IntPtr counter)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (instance, value) in Array(counter)) result[instance] = value;
        return result;
    }

    private static List<(string Instance, double Value)> Array(IntPtr counter)
    {
        TryArray(counter, out var result);
        return result;
    }

    /// <summary>
    /// The instances of a wildcard counter, false when PDH could not format the collection at all (it answers PDH_CSTATUS_INVALID_DATA for
    /// the whole array now and then, for example while processes create and destroy GPU contexts).
    /// </summary>
    private static bool TryArray(IntPtr counter, out List<(string Instance, double Value)> result)
    {
        result = [];
        if (counter == IntPtr.Zero) return false;
        uint size = 0;
        var status = WindowsNative.PdhGetFormattedCounterArray(counter, WindowsNative.PdhFmtDouble | WindowsNative.PdhFmtNoCap100, ref size, out var count, IntPtr.Zero);
        if (status != WindowsNative.PdhMoreData || size == 0 || size > 64 * 1024 * 1024) return false;
        // Instances can appear between the two calls (processes that start using a GPU): then the size is asked again, with headroom.
        size += 4096;
        var buffer = Marshal.AllocHGlobal((int)size);
        try
        {
            status = WindowsNative.PdhGetFormattedCounterArray(counter, WindowsNative.PdhFmtDouble | WindowsNative.PdhFmtNoCap100, ref size, out count, buffer);
            if (status == WindowsNative.PdhMoreData && size is > 0 and <= 64 * 1024 * 1024)
            {
                Marshal.FreeHGlobal(buffer);
                buffer = Marshal.AllocHGlobal((int)size);
                status = WindowsNative.PdhGetFormattedCounterArray(counter, WindowsNative.PdhFmtDouble | WindowsNative.PdhFmtNoCap100, ref size, out count, buffer);
            }
            if (status != 0) return false;
            // PDH_FMT_COUNTERVALUE_ITEM_W: LPWSTR name; PDH_FMT_COUNTERVALUE { DWORD status; (padding); double value }.
            var itemSize = IntPtr.Size + 16;
            for (var i = 0; i < count; i++)
            {
                var item = buffer + i * itemSize;
                var name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item));
                var cstatus = (uint)Marshal.ReadInt32(item + IntPtr.Size);
                var value = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item + IntPtr.Size + 8));
                if (name is not null && cstatus is 0 or 1) result.Add((name, Math.Max(0, value)));
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
        return true;
    }

    public void Dispose() => WindowsNative.PdhCloseQuery(query);
}
