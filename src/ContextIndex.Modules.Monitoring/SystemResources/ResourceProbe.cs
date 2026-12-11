// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>Takes resource samples. Rates (CPU %, disk and network throughput) are computed between consecutive samples.</summary>
public interface IResourceProbe : IDisposable
{
    ResourceSnapshot Sample(string dataDirectory);
}

/// <summary>
/// Cross-platform probe built only on interfaces that ship with the operating system, read without elevation:
/// <list type="bullet">
/// <item>Windows: performance counters (PDH: the counters Task Manager uses), kernel32 (memory, commit, processes) and the
/// interface statistics of iphlpapi; GPU names from the DirectX adapter registry.</item>
/// <item>Linux: <c>/proc</c> (stat, meminfo, diskstats, net/dev, loadavg, uptime), <c>/sys</c> (cpufreq, hwmon, thermal, DRM,
/// net) and cgroup v1/v2 files for container limits.</item>
/// <item>macOS: sysctl, Mach host statistics (per-processor ticks, VM statistics), getloadavg and interface statistics.</item>
/// <item>GPUs and NPUs of every vendor: <see cref="GpuCollector"/> (Windows DXCore, GPU counters and kernel adapter data; Linux DRM,
/// accel and fdinfo; macOS IOKit; NVIDIA's NVML as an extra source, matched by PCI address).</item>
/// </list>
/// Every platform call is guarded: what cannot be read is reported as null/unavailable with a reason code. No process command
/// lines, environments or details of other users' processes are read.
/// </summary>
public sealed partial class ResourceProbe : IResourceProbe
{
    private static readonly TimeSpan SlowRefresh = TimeSpan.FromSeconds(5);
    private readonly object gate = new();
    private readonly SystemMonitorOptions options;
    private readonly string platform;
    private readonly Lazy<(string? Model, int? PhysicalCores)> cpuInfo;
    private readonly object? pdh; // PdhCounters on Windows
    private readonly GpuCollector gpuCollector;
    private readonly NetworkCollector network;
    private readonly VolumeCollector volumes = new();
    private readonly LinuxDiskCollector? linuxDisks;
    private readonly string linuxRoot = "/";
    private readonly DateTimeOffset processStarted;
    private uint macHost;
    private uint macTask;

    private long lastTimestamp;
    private TimeSpan lastProcessCpu;
    private long lastAllocated;
    private (ulong Busy, ulong Total)? lastHostCpu; // macOS
    private CpuTimeShares.ProcessorTimes? lastSystemTimes; // Windows
    private LinuxSources.CpuTicks? lastLinuxTotal;
    private Dictionary<int, LinuxSources.CpuTicks> lastLinuxCores = [];
    private Dictionary<int, (ulong Busy, ulong Total)> lastMacCores = [];
    private (long Read, long Write)? lastProcessIo;
    private (ulong Usage, long Timestamp)? lastCgroupCpu;
    private (int Threads, int? Handles, DateTime At) processCounts;
    private (int? Processes, DateTime At) linuxProcesses;
    private (string? Disk, DateTime At) linuxDataDisk;
    private (WindowsNative.PerformanceInformation? Info, DateTime At) performanceInfo;

    public ResourceProbe(bool collectGpu = true) : this(new SystemMonitorOptions { CollectGpu = collectGpu })
    {
    }

    public ResourceProbe(SystemMonitorOptions options)
    {
        this.options = options;
        platform = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "macos" : "other";
        cpuInfo = new Lazy<(string?, int?)>(ReadCpuInfo);
        network = new NetworkCollector(options);
        if (OperatingSystem.IsLinux()) linuxDisks = new LinuxDiskCollector(linuxRoot);
        var collectGpu = options.CollectGpu;
        Nvml? nvml = null;
        if (collectGpu && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()) && (OperatingSystem.IsLinux() || options.NvidiaQueryIntervalSeconds > 0))
            nvml = Safe(Nvml.TryLoad);
        if (OperatingSystem.IsWindows())
        {
            try { pdh = PdhCounters.TryCreate(includeGpu: collectGpu, includeSensors: options.CollectSensors); }
            catch (Exception ex) when (IsPlatformFailure(ex)) { pdh = null; }
        }
        if (OperatingSystem.IsMacOS())
        {
            macHost = Safe(MacNative.mach_host_self);
            macTask = Safe(MacNative.TaskSelf);
        }
        gpuCollector = new GpuCollector(options, new GpuSources
        {
            Platform = platform,
            WindowsAdapters = OperatingSystem.IsWindows() && collectGpu ? Safe(WindowsAdapters.Create) : null,
            WindowsCounters = OperatingSystem.IsWindows() && pdh is PdhCounters { HasGpuCounters: true } counters ? counters.GpuAdapters : null,
            Nvidia = nvml,
            Linux = OperatingSystem.IsLinux() && collectGpu ? new LinuxGpus(linuxRoot) : null,
            LinuxEnvironment = OperatingSystem.IsLinux() && collectGpu ? LinuxGpuEnvironment.Current : null,
            Mac = OperatingSystem.IsMacOS() && collectGpu ? new MacAcceleratorReader() : null,
        });
        using (var process = Process.GetCurrentProcess())
            processStarted = Safe(() => (DateTimeOffset?)new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero)) ?? DateTimeOffset.UtcNow;
        lastTimestamp = Stopwatch.GetTimestamp();
        lastProcessCpu = Environment.CpuUsage.TotalTime;
        lastAllocated = GC.GetTotalAllocatedBytes();
        lastHostCpu = HostCpuTicks();
        if (OperatingSystem.IsWindows()) lastSystemTimes = WindowsSystemTimes();
    }

    public ResourceSnapshot Sample(string dataDirectory)
    {
        lock (gate)
        {
            var started = Stopwatch.GetTimestamp();
            var elapsed = Stopwatch.GetElapsedTime(lastTimestamp, started).TotalSeconds;
            lastTimestamp = started;
            var unavailable = new Dictionary<string, string>(StringComparer.Ordinal);

            var processCpu = Environment.CpuUsage.TotalTime;
            // Windows: the host's processor times are read at the same instant, so the process share and the whole-computer
            // share have the same denominator (all processor time that elapsed) — Task Manager's formulas (CpuTimeShares).
            var systemTimes = OperatingSystem.IsWindows() ? WindowsSystemTimes() : null;
            double? processPercent = elapsed > CounterRates.MinimumSeconds
                ? Math.Round(Math.Clamp((processCpu - lastProcessCpu).TotalSeconds / elapsed / Environment.ProcessorCount * 100, 0, 100), 1) : null;
            double? windowsHost = null;
            if (systemTimes is { } now && lastSystemTimes is { } before && elapsed > CounterRates.MinimumSeconds)
            {
                windowsHost = CpuTimeShares.BusyPercent(before, now);
                processPercent = CpuTimeShares.ProcessPercent(processCpu - lastProcessCpu, before, now) ?? processPercent;
            }
            lastSystemTimes = systemTimes ?? lastSystemTimes;
            lastProcessCpu = processCpu;
            var allocated = GC.GetTotalAllocatedBytes();
            double? allocationRate = elapsed > CounterRates.MinimumSeconds ? Math.Round(Math.Max(0, allocated - lastAllocated) / elapsed) : null;
            lastAllocated = allocated;

            if (OperatingSystem.IsWindows() && pdh is PdhCounters counters) Safe(counters.Collect);

            var cpu = Cpu(processPercent, windowsHost, unavailable);
            var memory = Memory(unavailable);
            var system = SystemFacts(unavailable);
            var container = OperatingSystem.IsLinux() ? Safe(() => LinuxContainer(started, memory.HostTotalBytes)) : null;
            var (gpus, gpuStatus) = Gpus(started);
            var (volumeList, dataVolume) = Safe(() => volumes.Sample(dataDirectory));
            var disks = Disks(started, dataVolume, unavailable, elapsed);
            var interfaces = Safe(() => network.Sample(started)) ?? [];
            if (interfaces.Count == 0) unavailable[MetricGroups.Network] = UnavailableReasons.None;
            var temperatures = Temperatures(container, unavailable);
            var (processRead, processWrite) = ProcessIoRates(elapsed);
            var (hostRead, hostWrite) = HostDiskRates(disks);
            var counts = ProcessCounts();

            var snapshot = new ResourceSnapshot
            {
                Timestamp = DateTimeOffset.UtcNow,
                Platform = platform,
                Architecture = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
                OperatingSystem = RuntimeInformation.OSDescription,
                Runtime = RuntimeInformation.FrameworkDescription,
                Cpu = cpu,
                Memory = memory with
                {
                    ProcessWorkingSetBytes = Environment.WorkingSet, ProcessPrivateBytes = ProcessPrivateBytes(), GcHeapBytes = GC.GetTotalMemory(false),
                    GcCommittedBytes = GC.GetGCMemoryInfo().TotalCommittedBytes,
                },
                System = system,
                Container = container,
                Gpus = gpus,
                GpuStatus = gpuStatus,
                GpuEnvironment = gpuCollector.Environment,
                Disk = dataVolume is null && volumeList is null ? null : new DiskMetrics
                {
                    Volume = dataVolume?.Name ?? Path.GetPathRoot(Path.GetFullPath(dataDirectory)) ?? "",
                    TotalBytes = dataVolume?.TotalBytes, FreeBytes = dataVolume?.FreeBytes,
                    ReadBytesPerSecond = hostRead, WriteBytesPerSecond = hostWrite, ProcessReadBytesPerSecond = processRead, ProcessWriteBytesPerSecond = processWrite,
                },
                Disks = disks,
                Volumes = volumeList ?? [],
                Network = interfaces,
                Temperatures = temperatures,
                Process = new ProcessMetrics
                {
                    Id = Environment.ProcessId,
                    StartedAt = processStarted,
                    UptimeSeconds = Math.Round((DateTimeOffset.UtcNow - processStarted).TotalSeconds, 0),
                    Threads = counts.Threads,
                    Handles = counts.Handles,
                    ThreadPoolThreads = ThreadPool.ThreadCount,
                    ThreadPoolPendingWorkItems = ThreadPool.PendingWorkItemCount,
                    Gen0Collections = GC.CollectionCount(0),
                    Gen1Collections = GC.CollectionCount(1),
                    Gen2Collections = GC.CollectionCount(2),
                    GcPausePercent = GcPausePercent(),
                    AllocatedBytesPerSecond = allocationRate,
                    Version = ContextIndex.Core.Versioning.ProductInfo.Current.Version,
                },
                Unavailable = unavailable,
            };
            return snapshot with { CollectionMilliseconds = Math.Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds, 2) };
        }
    }

    // ---------------------------------------------------------------- CPU

    private CpuMetrics Cpu(double? processPercent, double? windowsHost, Dictionary<string, string> unavailable)
    {
        var (model, physical) = cpuInfo.Value;
        var cpu = new CpuMetrics { Model = model, PhysicalCores = physical, LogicalCores = Environment.ProcessorCount, ProcessPercent = processPercent };
        try
        {
            if (OperatingSystem.IsWindows()) cpu = WindowsCpu(cpu, windowsHost);
            else if (OperatingSystem.IsLinux()) cpu = LinuxCpu(cpu);
            else if (OperatingSystem.IsMacOS()) cpu = MacCpu(cpu);
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
        }
        if (cpu.Cores.Count == 0) unavailable[MetricGroups.CpuCores] = cpu.HostPercent is null ? UnavailableReasons.Warmup : OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() ? UnavailableReasons.Error : UnavailableReasons.Platform;
        if (cpu.FrequencyMhz is null) unavailable[MetricGroups.CpuFrequency] = OperatingSystem.IsMacOS() ? UnavailableReasons.Platform : UnavailableReasons.None;
        if (cpu.UserPercent is null) unavailable[MetricGroups.CpuBreakdown] = OperatingSystem.IsMacOS() || OperatingSystem.IsLinux() || OperatingSystem.IsWindows() ? UnavailableReasons.Warmup : UnavailableReasons.Platform;
        return cpu;
    }

    /// <summary>
    /// Windows: whole computer = busy share of processor time from <c>GetSystemTimes</c> (all processor groups), per logical
    /// processor = <c>Processor Information(*)\% Processor Time</c> — what Task Manager shows (see <see cref="CpuTimeShares"/>).
    /// </summary>
    [SupportedOSPlatform("windows")]
    private CpuMetrics WindowsCpu(CpuMetrics cpu, double? host)
    {
        if (pdh is not PdhCounters counters) return cpu with { HostPercent = host };
        var (user, kernel, interrupt) = Safe(counters.CpuTimes);
        var (frequency, baseFrequency) = Safe(counters.Frequency);
        return cpu with
        {
            HostPercent = host ?? Safe(counters.CpuTimePercent), Cores = Safe(counters.Cores) ?? [], UserPercent = user, KernelPercent = kernel,
            InterruptPercent = interrupt, FrequencyMhz = frequency, BaseFrequencyMhz = baseFrequency,
        };
    }

    [SupportedOSPlatform("windows")]
    private static CpuTimeShares.ProcessorTimes? WindowsSystemTimes()
    {
        try
        {
            return WindowsNative.GetSystemTimes(out var idle, out var kernel, out var user) ? new CpuTimeShares.ProcessorTimes(idle, kernel, user) : null;
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            return null;
        }
    }

    private CpuMetrics LinuxCpu(CpuMetrics cpu)
    {
        var text = LinuxSources.ReadText(Path.Combine(linuxRoot, "proc", "stat"));
        if (text is null) return cpu;
        var (total, cores) = LinuxSources.ParseProcStat(text);
        var shares = total is { } now && lastLinuxTotal is { } before ? LinuxSources.Shares(before, now) : null;
        lastLinuxTotal = total ?? lastLinuxTotal;
        var coreList = new List<CoreMetrics>();
        var next = new Dictionary<int, LinuxSources.CpuTicks>();
        foreach (var (index, ticks) in cores)
        {
            next[index] = ticks;
            if (lastLinuxCores.TryGetValue(index, out var previous) && LinuxSources.Shares(previous, ticks) is { } share)
                coreList.Add(new CoreMetrics(index, share.Busy, LinuxSources.CoreFrequencyMhz(linuxRoot, index)));
        }
        lastLinuxCores = next;
        var (baseMhz, maxMhz) = LinuxSources.FrequencyLimits(linuxRoot);
        var frequencies = coreList.Where(c => c.FrequencyMhz is not null).Select(c => c.FrequencyMhz!.Value).ToList();
        return cpu with
        {
            HostPercent = shares?.Busy, Cores = coreList.OrderBy(c => c.Index).ToList(), UserPercent = shares?.User, KernelPercent = shares?.System,
            InterruptPercent = shares?.Interrupt, IoWaitPercent = shares?.IoWait, StealPercent = shares?.Steal,
            FrequencyMhz = frequencies.Count > 0 ? Math.Round(frequencies.Average()) : null, BaseFrequencyMhz = baseMhz, MaxFrequencyMhz = maxMhz,
        };
    }

    [SupportedOSPlatform("macos")]
    private CpuMetrics MacCpu(CpuMetrics cpu)
    {
        var ticks = HostCpuTicks();
        double? host = ticks is { } current && lastHostCpu is { } previous && current.Total > previous.Total
            ? Math.Round(Math.Clamp(100.0 * (current.Busy - previous.Busy) / (current.Total - previous.Total), 0, 100), 1) : null;
        lastHostCpu = ticks ?? lastHostCpu;
        var cores = new List<CoreMetrics>();
        if (macHost != 0 && macTask != 0 && MacNative.host_processor_info(macHost, MacNative.ProcessorCpuLoadInfo, out var count, out var info, out var infoCount) == 0)
        {
            try
            {
                var next = new Dictionary<int, (ulong, ulong)>();
                for (var i = 0; i < count; i++)
                {
                    // CPU_STATE_USER, SYSTEM, IDLE, NICE (natural_t each).
                    ulong user = (uint)Marshal.ReadInt32(info, (i * 4 + 0) * 4), system = (uint)Marshal.ReadInt32(info, (i * 4 + 1) * 4);
                    ulong idle = (uint)Marshal.ReadInt32(info, (i * 4 + 2) * 4), nice = (uint)Marshal.ReadInt32(info, (i * 4 + 3) * 4);
                    var core = (Busy: user + system + nice, Total: user + system + nice + idle);
                    next[i] = core;
                    if (lastMacCores.TryGetValue(i, out var before) && core.Total > before.Item2)
                        cores.Add(new CoreMetrics(i, Math.Round(Math.Clamp(100.0 * (core.Busy - before.Item1) / (core.Total - before.Item2), 0, 100), 1)));
                }
                lastMacCores = next;
            }
            finally
            {
                MacNative.vm_deallocate(macTask, info, infoCount * sizeof(int));
            }
        }
        var frequency = MacNative.SysctlInteger("hw.cpufrequency") is > 0 and var hz ? Math.Round(hz / 1_000_000.0) : (double?)null;
        return cpu with { HostPercent = host, Cores = cores, BaseFrequencyMhz = frequency };
    }

    private (ulong Busy, ulong Total)? HostCpuTicks()
    {
        try
        {
            if (OperatingSystem.IsMacOS() && macHost != 0)
            {
                var info = new int[MacNative.HostCpuLoadInfoCount];
                var count = (uint)MacNative.HostCpuLoadInfoCount;
                if (MacNative.host_statistics(macHost, MacNative.HostCpuLoadInfo, info, ref count) != 0) return null;
                ulong user = (uint)info[0], system = (uint)info[1], idle = (uint)info[2], nice = (uint)info[3];
                return (user + system + nice, user + system + nice + idle);
            }
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
        }
        return null;
    }

    private (string? Model, int? PhysicalCores) ReadCpuInfo()
    {
        try
        {
            if (OperatingSystem.IsWindows()) return (WindowsCpuModel(), WindowsPhysicalCores());
            if (OperatingSystem.IsLinux()) return LinuxCpuInfo();
            if (OperatingSystem.IsMacOS())
                return (MacNative.SysctlString("machdep.cpu.brand_string"), (int?)MacNative.SysctlInteger("hw.physicalcpu"));
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
        }
        return (null, null);
    }

    [SupportedOSPlatform("windows")]
    private static string? WindowsCpuModel()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (key?.GetValue("ProcessorNameString") as string)?.Trim();
    }

    [SupportedOSPlatform("windows")]
    private static int? WindowsPhysicalCores()
    {
        const int relationProcessorCore = 0;
        uint length = 0;
        WindowsNative.GetLogicalProcessorInformationEx(relationProcessorCore, IntPtr.Zero, ref length);
        if (length == 0 || length > 16 * 1024 * 1024) return null;
        var buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!WindowsNative.GetLogicalProcessorInformationEx(relationProcessorCore, buffer, ref length)) return null;
            var cores = 0;
            for (var offset = 0; offset < length;)
            {
                // SYSTEM_LOGICAL_PROCESSOR_INFORMATION_EX: Relationship (int), Size (uint), ...
                var size = Marshal.ReadInt32(buffer + offset + 4);
                if (size <= 0) break;
                if (Marshal.ReadInt32(buffer + offset) == relationProcessorCore) cores++;
                offset += size;
            }
            return cores > 0 ? cores : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static (string? Model, int? PhysicalCores) LinuxCpuInfo()
    {
        string? model = null;
        var cores = new HashSet<(string, string)>();
        string physicalId = "0", coreId = "";
        foreach (var line in File.ReadLines("/proc/cpuinfo"))
        {
            var separator = line.IndexOf(':');
            if (separator < 0)
            {
                if (coreId.Length > 0) cores.Add((physicalId, coreId));
                physicalId = "0";
                coreId = "";
                continue;
            }
            var name = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();
            if (model is null && name is "model name" or "Model" or "cpu model" or "Hardware") model = value;
            else if (name == "physical id") physicalId = value;
            else if (name == "core id") coreId = value;
        }
        if (coreId.Length > 0) cores.Add((physicalId, coreId));
        if (cores.Count == 0)
        {
            // ARM and some virtual machines: topology from sysfs.
            foreach (var cpu in Directory.EnumerateDirectories("/sys/devices/system/cpu", "cpu*").Where(d => CpuDirectory().IsMatch(Path.GetFileName(d))))
            {
                var core = LinuxSources.ReadText(Path.Combine(cpu, "topology", "core_id"));
                var package = LinuxSources.ReadText(Path.Combine(cpu, "topology", "physical_package_id")) ?? "0";
                var cluster = LinuxSources.ReadText(Path.Combine(cpu, "topology", "cluster_id")) ?? "";
                if (core is not null) cores.Add((package + "/" + cluster, core));
            }
        }
        return (model, cores.Count > 0 ? cores.Count : null);
    }

    // ---------------------------------------------------------------- memory

    private MemoryMetrics Memory(Dictionary<string, string> unavailable)
    {
        var memory = new MemoryMetrics();
        try
        {
            if (OperatingSystem.IsWindows()) memory = WindowsMemory();
            else if (OperatingSystem.IsLinux() && LinuxSources.ReadText(Path.Combine(linuxRoot, "proc", "meminfo")) is { } meminfo)
                memory = LinuxSources.MemoryFrom(LinuxSources.ParseMeminfo(meminfo));
            else if (OperatingSystem.IsMacOS()) memory = MacMemory();
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
        }
        if (memory.SwapTotalBytes is null) unavailable[MetricGroups.Swap] = OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() ? UnavailableReasons.None : UnavailableReasons.Platform;
        if (memory.CommittedBytes is null) unavailable[MetricGroups.Commit] = UnavailableReasons.Platform;
        return memory;
    }

    [SupportedOSPlatform("windows")]
    private MemoryMetrics WindowsMemory()
    {
        var status = new WindowsNative.MemoryStatusEx { Length = (uint)Marshal.SizeOf<WindowsNative.MemoryStatusEx>() };
        var memory = WindowsNative.GlobalMemoryStatusEx(ref status) ? new MemoryMetrics { HostTotalBytes = (long)status.TotalPhys, HostAvailableBytes = (long)status.AvailPhys } : new MemoryMetrics();
        var info = PerformanceInfo();
        if (pdh is PdhCounters counters)
        {
            var (free, cached) = Safe(counters.Memory);
            var page = info is { } i ? (long)i.PageSize : Environment.SystemPageSize;
            var paging = Safe(counters.PagingFilePages);
            memory = memory with
            {
                HostFreeBytes = free, HostCachedBytes = cached,
                SwapTotalBytes = paging?.Total * page, SwapUsedBytes = paging?.Used * page,
            };
        }
        if (info is { } perf)
        {
            var page = (long)perf.PageSize;
            memory = memory with { CommittedBytes = (long)perf.CommitTotal * page, CommitLimitBytes = (long)perf.CommitLimit * page };
        }
        return memory;
    }

    /// <summary>
    /// Commit charge, process, thread and handle counts (GetPerformanceInfo walks all processes, so it is refreshed every
    /// 5 seconds instead of with every sample).
    /// </summary>
    [SupportedOSPlatform("windows")]
    private WindowsNative.PerformanceInformation? PerformanceInfo()
    {
        if (DateTime.UtcNow - performanceInfo.At < SlowRefresh) return performanceInfo.Info;
        var info = new WindowsNative.PerformanceInformation { Size = (uint)Marshal.SizeOf<WindowsNative.PerformanceInformation>() };
        performanceInfo = (WindowsNative.GetPerformanceInfo(ref info, info.Size) ? info : null, DateTime.UtcNow);
        return performanceInfo.Info;
    }

    [SupportedOSPlatform("macos")]
    private MemoryMetrics MacMemory()
    {
        var total = MacNative.SysctlInteger("hw.memsize");
        var pageSize = MacNative.SysctlInteger("hw.pagesize") ?? 4096;
        var memory = new MemoryMetrics { HostTotalBytes = total };
        if (macHost != 0)
        {
            var info = new int[MacNative.HostVmInfo64Count];
            var count = (uint)MacNative.HostVmInfo64Count;
            if (MacNative.host_statistics64(macHost, MacNative.HostVmInfo64, info, ref count) == 0)
            {
                // vm_statistics64: free (0), active (1), inactive (2), wire (3), ..., purgeable (22), speculative (23).
                var cachedPages = (long)(uint)info[2] + (uint)info[22] + (uint)info[23];
                var availablePages = (uint)info[0] + cachedPages;
                memory = memory with
                {
                    HostAvailableBytes = total is null ? null : Math.Min(total.Value, availablePages * pageSize),
                    HostFreeBytes = (uint)info[0] * pageSize, HostCachedBytes = cachedPages * pageSize,
                };
            }
        }
        // xsw_usage { u64 total; u64 avail; u64 used; u32 pagesize; bool encrypted; }
        if (MacNative.SysctlBytes("vm.swapusage") is { Length: >= 24 } swap)
            memory = memory with { SwapTotalBytes = BitConverter.ToInt64(swap, 0), SwapUsedBytes = BitConverter.ToInt64(swap, 16) };
        return memory;
    }

    // ---------------------------------------------------------------- system facts

    private SystemMetrics SystemFacts(Dictionary<string, string> unavailable)
    {
        var system = new SystemMetrics();
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var info = PerformanceInfo();
                system = new SystemMetrics
                {
                    UptimeSeconds = Math.Round(Environment.TickCount64 / 1000.0), BootTime = DateTimeOffset.UtcNow.AddMilliseconds(-Environment.TickCount64),
                    Processes = info is { } i ? (int)i.ProcessCount : null, Threads = info is { } t ? (int)t.ThreadCount : null, Handles = info is { } h ? (int)h.HandleCount : null,
                };
            }
            else if (OperatingSystem.IsLinux())
            {
                var load = LinuxSources.ReadText(Path.Combine(linuxRoot, "proc", "loadavg")) is { } text ? LinuxSources.ParseLoadAvg(text) : null;
                var uptime = LinuxSources.ReadText(Path.Combine(linuxRoot, "proc", "uptime")) is { } u ? LinuxSources.ParseUptime(u) : null;
                if (DateTime.UtcNow - linuxProcesses.At > SlowRefresh) linuxProcesses = (Safe(() => (int?)LinuxSources.CountProcesses(linuxRoot)), DateTime.UtcNow);
                system = new SystemMetrics
                {
                    UptimeSeconds = uptime is { } seconds ? Math.Round(seconds) : null, BootTime = uptime is { } s ? DateTimeOffset.UtcNow.AddSeconds(-s) : null,
                    Processes = linuxProcesses.Processes, Threads = load?.Threads,
                    LoadAverage1 = load?.One, LoadAverage5 = load?.Five, LoadAverage15 = load?.Fifteen,
                };
            }
            else if (OperatingSystem.IsMacOS())
            {
                var loads = new double[3];
                var hasLoad = MacNative.getloadavg(loads, 3) == 3;
                DateTimeOffset? boot = MacNative.SysctlBytes("kern.boottime") is { Length: >= 8 } tv ? DateTimeOffset.FromUnixTimeSeconds(BitConverter.ToInt64(tv, 0)) : null;
                system = new SystemMetrics
                {
                    BootTime = boot, UptimeSeconds = boot is { } b ? Math.Round((DateTimeOffset.UtcNow - b).TotalSeconds) : null,
                    LoadAverage1 = hasLoad ? Math.Round(loads[0], 2) : null, LoadAverage5 = hasLoad ? Math.Round(loads[1], 2) : null, LoadAverage15 = hasLoad ? Math.Round(loads[2], 2) : null,
                };
            }
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
        }
        if (system.LoadAverage1 is null) unavailable[MetricGroups.LoadAverage] = OperatingSystem.IsWindows() ? UnavailableReasons.Platform : UnavailableReasons.Error;
        if (system.Processes is null) unavailable[MetricGroups.Processes] = OperatingSystem.IsMacOS() ? UnavailableReasons.Platform : UnavailableReasons.Error;
        return system;
    }

    // ---------------------------------------------------------------- process

    private long? ProcessPrivateBytes()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var counters = new WindowsNative.ProcessMemoryCounters { Size = (uint)Marshal.SizeOf<WindowsNative.ProcessMemoryCounters>() };
                return WindowsNative.GetProcessMemoryInfo(WindowsNative.GetCurrentProcess(), ref counters, counters.Size) ? (long)counters.PrivateUsage : null;
            }
            using var process = Process.GetCurrentProcess();
            return process.PrivateMemorySize64;
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            return null;
        }
    }

    /// <summary>
    /// Thread and handle counts of this process. Windows reports the handle count cheaply with every sample; the thread count
    /// needs a snapshot of all processes (tens of milliseconds on a busy machine), so it — like the Linux/macOS handle count,
    /// which lists /proc/self/fd — is refreshed every 30 seconds.
    /// </summary>
    private (int Threads, int? Handles) ProcessCounts()
    {
        int? handles = OperatingSystem.IsWindows() && WindowsNative.GetProcessHandleCount(WindowsNative.GetCurrentProcess(), out var count) ? (int)count : processCounts.Handles;
        if (DateTime.UtcNow - processCounts.At < TimeSpan.FromSeconds(30)) return (processCounts.Threads, handles);
        try
        {
            using var process = Process.GetCurrentProcess();
            if (!OperatingSystem.IsWindows()) handles = Safe(() => (int?)process.HandleCount);
            processCounts = (Safe(() => (int?)process.Threads.Count) ?? 0, handles, DateTime.UtcNow);
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            processCounts = (processCounts.Threads, handles, DateTime.UtcNow);
        }
        return (processCounts.Threads, handles);
    }

    private double? GcPausePercent()
    {
        var uptime = (DateTimeOffset.UtcNow - processStarted).TotalMilliseconds;
        return uptime > 0 ? Math.Round(100.0 * GC.GetTotalPauseDuration().TotalMilliseconds / uptime, 3) : null;
    }

    private (double? Read, double? Write) ProcessIoRates(double elapsedSeconds)
    {
        (long Read, long Write)? current = null;
        try
        {
            if (OperatingSystem.IsWindows())
            {
                if (WindowsNative.GetProcessIoCounters(WindowsNative.GetCurrentProcess(), out var io)) current = ((long)io.ReadTransferCount, (long)io.WriteTransferCount);
            }
            else if (OperatingSystem.IsLinux() && LinuxSources.ReadText("/proc/self/io") is { } text)
            {
                long read = 0, write = 0;
                foreach (var line in text.Split('\n'))
                {
                    if (line.StartsWith("read_bytes:", StringComparison.Ordinal)) read = LinuxSources.Number(line[11..]) ?? 0;
                    else if (line.StartsWith("write_bytes:", StringComparison.Ordinal)) write = LinuxSources.Number(line[12..]) ?? 0;
                }
                current = (read, write);
            }
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
        }
        if (current is null) return (null, null);
        var previous = lastProcessIo;
        lastProcessIo = current;
        return previous is { } p && elapsedSeconds > CounterRates.MinimumSeconds
            ? (Math.Round(Math.Max(0, current.Value.Read - p.Read) / elapsedSeconds), Math.Round(Math.Max(0, current.Value.Write - p.Write) / elapsedSeconds))
            : (null, null);
    }

    // ---------------------------------------------------------------- containers (Linux cgroups)

    private ContainerMetrics? LinuxContainer(long timestamp, long? hostMemory)
    {
        var inContainer = LinuxSources.InContainer(linuxRoot);
        var reading = LinuxSources.ReadCgroup(linuxRoot);
        if (reading is null) return inContainer ? new ContainerMetrics { InContainer = true, HostLogicalCores = Environment.ProcessorCount, HostMemoryBytes = hostMemory } : null;
        double? usageCores = null;
        if (reading.CpuUsageMicroseconds is { } usage)
        {
            if (lastCgroupCpu is { } previous)
            {
                var seconds = (timestamp - previous.Timestamp) / (double)Stopwatch.Frequency;
                if (seconds >= CounterRates.MinimumSeconds && CounterRates.Delta(previous.Usage, usage) is { } delta) usageCores = Math.Round(delta / 1_000_000.0 / seconds, 2);
            }
            lastCgroupCpu = (usage, timestamp);
        }
        return new ContainerMetrics
        {
            InContainer = inContainer, CgroupVersion = reading.Version, CpuLimitCores = reading.CpuLimitCores, CpuUsageCores = usageCores,
            MemoryLimitBytes = reading.MemoryLimitBytes, MemoryUsageBytes = reading.MemoryUsageBytes, PidsCurrent = reading.PidsCurrent, PidsLimit = reading.PidsLimit,
            HostLogicalCores = Environment.ProcessorCount, HostMemoryBytes = hostMemory,
        };
    }

    // ---------------------------------------------------------------- helpers

    private static bool IsPlatformFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException or FormatException or OverflowException
            or InvalidOperationException or PlatformNotSupportedException or NotSupportedException or System.ComponentModel.Win32Exception or System.Security.SecurityException
            or ArgumentException or KeyNotFoundException or MarshalDirectiveException;

    private static T? Safe<T>(Func<T?> action)
    {
        try { return action(); }
        catch (Exception ex) when (IsPlatformFailure(ex)) { return default; }
    }

    private static void Safe(Action action)
    {
        try { action(); }
        catch (Exception ex) when (IsPlatformFailure(ex)) { }
    }

    [GeneratedRegex(@"^cpu\d+$")]
    private static partial Regex CpuDirectory();

    [GeneratedRegex(@"^card\d+$")]
    private static partial Regex CardDirectory();

    public void Dispose()
    {
        if (OperatingSystem.IsWindows() && pdh is PdhCounters counters) counters.Dispose();
    }
}
