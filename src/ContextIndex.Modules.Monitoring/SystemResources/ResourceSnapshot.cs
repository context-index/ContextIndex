// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// One sample of host, process, container, GPU, disk, network and sensor resources. Values a platform cannot provide are
/// null or empty; <see cref="Unavailable"/> (and <see cref="GpuStatus"/>) explain why. Rates (CPU %, bytes per second, IOPS)
/// are computed between two consecutive samples, so the first sample after start has no rates.
/// </summary>
public sealed record ResourceSnapshot
{
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.UtcNow;
    /// <summary>windows, linux, macos or other.</summary>
    public required string Platform { get; init; }
    public required string Architecture { get; init; }
    public required string OperatingSystem { get; init; }
    public required string Runtime { get; init; }
    public required CpuMetrics Cpu { get; init; }
    public required MemoryMetrics Memory { get; init; }
    public SystemMetrics System { get; init; } = new();
    public ContainerMetrics? Container { get; init; }
    public IReadOnlyList<GpuMetrics> Gpus { get; init; } = [];
    /// <summary>"available", or why GPU metrics are unavailable.</summary>
    public string GpuStatus { get; init; } = "unavailable";
    /// <summary>
    /// Linux: where the process runs as far as the GPUs are concerned (<see cref="GpuEnvironments"/>: <c>native</c>, <c>wsl2</c> - the GPUs of
    /// Windows through <c>/dev/dxg</c> - or <c>container</c>); null on other systems or before the first GPU sample.
    /// </summary>
    public string? GpuEnvironment { get; init; }
    /// <summary>The volume holding the data directory.</summary>
    public DiskMetrics? Disk { get; init; }
    /// <summary>Physical disks (block devices) with throughput, IOPS, active time and queue length.</summary>
    public IReadOnlyList<DiskDeviceMetrics> Disks { get; init; } = [];
    /// <summary>Mounted fixed volumes with capacity and free space (the data directory's volume is flagged).</summary>
    public IReadOnlyList<VolumeMetrics> Volumes { get; init; } = [];
    /// <summary>Network interfaces (loopback, tunnels and — unless configured — virtual adapters are skipped).</summary>
    public IReadOnlyList<NetworkInterfaceMetrics> Network { get; init; } = [];
    /// <summary>Temperature sensors the operating system exposes without elevated rights (GPU temperatures are on the GPU).</summary>
    public IReadOnlyList<TemperatureMetrics> Temperatures { get; init; } = [];
    public required ProcessMetrics Process { get; init; }
    /// <summary>
    /// Metric groups that are not available, with a reason code: <c>platform</c> (not provided on this operating system),
    /// <c>container</c> (not visible inside a container), <c>none</c> (the operating system reports no such device or sensor),
    /// <c>disabled</c> (switched off in the configuration), <c>warmup</c> (rates need a second sample) or <c>error</c> (reading failed).
    /// Keys: see <see cref="MetricGroups"/>.
    /// </summary>
    public IReadOnlyDictionary<string, string> Unavailable { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    /// <summary>Wall-clock time the probe needed for this sample (overhead indicator).</summary>
    public double CollectionMilliseconds { get; init; }

    // ---------------------------------------------------------------- totals (history, indicator, alerts)

    /// <summary>Busiest GPU (neural processing units excluded), or null without GPU metrics.</summary>
    public double? GpuUtilizationPercent => Gpus.Where(g => g.Kind == GpuKinds.Gpu).Max(g => g.UtilizationPercent);

    /// <summary>All shown interfaces together (null until rates are available).</summary>
    public double? NetworkReceiveBytesPerSecond => Sum(Network.Select(n => n.ReceiveBytesPerSecond));

    public double? NetworkSendBytesPerSecond => Sum(Network.Select(n => n.SendBytesPerSecond));

    public double? NetworkErrorsPerSecond => Sum(Network.Select(n => n.ErrorsPerSecond));

    /// <summary>Busiest physical disk (active time).</summary>
    public double? DiskActivePercent => Disks.Max(d => d.ActivePercent);

    /// <summary>Hottest sensor or GPU.</summary>
    public double? TemperatureMaxCelsius =>
        Temperatures.Select(t => (double?)t.Celsius).Concat(Gpus.Select(g => g.TemperatureCelsius)).Max();

    private static double? Sum(IEnumerable<double?> values)
    {
        double? total = null;
        foreach (var value in values)
            if (value is { } v) total = (total ?? 0) + v;
        return total;
    }
}

/// <summary>Keys of <see cref="ResourceSnapshot.Unavailable"/>.</summary>
public static class MetricGroups
{
    public const string CpuCores = "cpu.cores";
    public const string CpuFrequency = "cpu.frequency";
    public const string CpuBreakdown = "cpu.breakdown";
    public const string Swap = "memory.swap";
    public const string Commit = "memory.commit";
    public const string Disks = "disks";
    public const string Network = "network";
    public const string Sensors = "sensors";
    public const string LoadAverage = "system.load";
    public const string Processes = "system.processes";
}

/// <summary>Reason codes of <see cref="ResourceSnapshot.Unavailable"/>.</summary>
public static class UnavailableReasons
{
    public const string Platform = "platform";
    public const string Container = "container";
    public const string None = "none";
    public const string Disabled = "disabled";
    public const string Warmup = "warmup";
    public const string Error = "error";
}

public sealed record CpuMetrics
{
    public string? Model { get; init; }
    public int? PhysicalCores { get; init; }
    public int LogicalCores { get; init; }
    /// <summary>
    /// Whole host (all processes), percent of all logical processors: the busy share of processor time on every platform — on
    /// Windows exactly what Task Manager shows (<see cref="CpuTimeShares"/>; not the clock-scaled "% Processor Utility").
    /// </summary>
    public double? HostPercent { get; init; }
    /// <summary>
    /// The ContextIndex process, percent of all logical processors (its CPU time ÷ elapsed processor time; on Windows with the
    /// same denominator as <see cref="HostPercent"/>, so ContextIndex + other programs = whole computer).
    /// </summary>
    public double? ProcessPercent { get; init; }
    /// <summary>Per logical processor (same method as <see cref="HostPercent"/>), ordered by index.</summary>
    public IReadOnlyList<CoreMetrics> Cores { get; init; } = [];
    /// <summary>Time-based share of user mode (Linux: user + nice), percent of all logical processors.</summary>
    public double? UserPercent { get; init; }
    /// <summary>Time-based share of kernel mode (Windows: privileged time; Linux: system).</summary>
    public double? KernelPercent { get; init; }
    /// <summary>Interrupt handling (Windows: interrupt + DPC time; Linux: irq + softirq).</summary>
    public double? InterruptPercent { get; init; }
    /// <summary>Linux only: waiting for I/O (counted as idle in <see cref="HostPercent"/>).</summary>
    public double? IoWaitPercent { get; init; }
    /// <summary>Linux only: time stolen by the hypervisor.</summary>
    public double? StealPercent { get; init; }
    /// <summary>Current average clock (Windows: base frequency × "% Processor Performance", as Task Manager's "Speed").</summary>
    public double? FrequencyMhz { get; init; }
    /// <summary>Nominal (base) clock.</summary>
    public double? BaseFrequencyMhz { get; init; }
    /// <summary>Highest clock the platform reports (Linux cpufreq maximum).</summary>
    public double? MaxFrequencyMhz { get; init; }
}

public sealed record CoreMetrics(int Index, double Percent, double? FrequencyMhz = null);

public sealed record MemoryMetrics
{
    public long? HostTotalBytes { get; init; }
    public long? HostAvailableBytes { get; init; }
    public long? HostUsedBytes => HostTotalBytes is { } total && HostAvailableBytes is { } available ? Math.Max(0, total - available) : null;
    public double? HostUsedPercent => HostTotalBytes is > 0 && HostUsedBytes is { } used ? Math.Round(100.0 * used / HostTotalBytes.Value, 1) : null;
    /// <summary>Unused memory (Windows: free and zero page lists; Linux: MemFree; macOS: free pages).</summary>
    public long? HostFreeBytes { get; init; }
    /// <summary>
    /// File cache as the operating system reports it (Windows: standby + modified lists, Task Manager's "Cached"; Linux: buffers +
    /// page cache + reclaimable slab, as <c>free</c>; macOS: inactive + purgeable + speculative pages).
    /// </summary>
    public long? HostCachedBytes { get; init; }
    /// <summary>Available memory that currently holds cache (available − free): the part of the cache that can be reclaimed at once.</summary>
    public long? HostReclaimableBytes => HostAvailableBytes is { } available && HostFreeBytes is { } free ? Math.Max(0, available - free) : null;
    /// <summary>Committed virtual memory (Windows: commit charge; Linux: Committed_AS).</summary>
    public long? CommittedBytes { get; init; }
    public long? CommitLimitBytes { get; init; }
    /// <summary>Swap space / page files.</summary>
    public long? SwapTotalBytes { get; init; }
    public long? SwapUsedBytes { get; init; }
    public double? SwapUsedPercent => SwapTotalBytes is > 0 && SwapUsedBytes is { } used ? Math.Round(100.0 * used / SwapTotalBytes.Value, 1) : null;
    public long ProcessWorkingSetBytes { get; init; }
    public long? ProcessPrivateBytes { get; init; }
    public long GcHeapBytes { get; init; }
    public long GcCommittedBytes { get; init; }
}

/// <summary>Host-wide facts that are not CPU or memory.</summary>
public sealed record SystemMetrics
{
    public double? UptimeSeconds { get; init; }
    public DateTimeOffset? BootTime { get; init; }
    public int? Processes { get; init; }
    public int? Threads { get; init; }
    /// <summary>Windows only: open handles of all processes.</summary>
    public int? Handles { get; init; }
    /// <summary>Linux and macOS: run-queue load averages over 1, 5 and 15 minutes.</summary>
    public double? LoadAverage1 { get; init; }
    public double? LoadAverage5 { get; init; }
    public double? LoadAverage15 { get; init; }
}

/// <summary>Limits of the Linux control group the process runs in (containers, systemd slices) next to the host totals.</summary>
public sealed record ContainerMetrics
{
    public bool InContainer { get; init; }
    /// <summary>1 or 2.</summary>
    public int? CgroupVersion { get; init; }
    public double? CpuLimitCores { get; init; }
    /// <summary>CPU used by the control group, in cores (1.0 = one logical processor fully busy).</summary>
    public double? CpuUsageCores { get; init; }
    public long? MemoryLimitBytes { get; init; }
    public long? MemoryUsageBytes { get; init; }
    public long? PidsCurrent { get; init; }
    public long? PidsLimit { get; init; }
    /// <summary>Logical processors and memory of the host, as the kernel reports them inside the container.</summary>
    public int HostLogicalCores { get; init; }
    public long? HostMemoryBytes { get; init; }
}

/// <summary>
/// One graphics adapter or neural processing unit of any vendor (see <see cref="GpuCollector"/> for the sources per operating system).
/// A device the operating system lists is always reported, also when no utilization figure exists for it (<see cref="HasUtilization"/>).
/// </summary>
public sealed record GpuMetrics
{
    /// <summary>
    /// Identifies the device within the running process: <c>luid:…</c> (Windows adapter LUID), <c>pci:…</c> (Linux PCI address),
    /// <c>drm:card0</c> / <c>accel:accel0</c> (Linux devices without PCI address), <c>uuid:…</c> (NVIDIA library only) or <c>iokit:…</c>
    /// (macOS). LUIDs change on reboot and driver restarts: never stored.
    /// </summary>
    public string Id { get; init; } = "";
    public required string Name { get; init; }
    /// <summary>
    /// Where the figures come from, joined with "+": <c>dxcore</c> (Windows adapter list), <c>pdh</c> (Windows GPU performance counters),
    /// <c>kmt</c> (Windows kernel adapter data: temperature), <c>nvml</c> (NVIDIA driver library), <c>sysfs</c> (Linux DRM and accel),
    /// <c>fdinfo</c> (Linux per-client engine times), <c>iokit</c> (macOS accelerator statistics), <c>registry</c> (Windows adapter registry).
    /// </summary>
    public required string Source { get; init; }
    /// <summary>gpu, or npu for a neural processing unit (a compute-only accelerator without display output).</summary>
    public string Kind { get; init; } = GpuKinds.Gpu;
    /// <summary>discrete, integrated, npu or unknown (see <see cref="GpuDeviceTypes"/>).</summary>
    public string DeviceType { get; init; } = GpuDeviceTypes.Unknown;
    /// <summary>Vendor code (see <see cref="GpuVendorCodes"/>): nvidia, amd, intel, apple, qualcomm, microsoft, arm or other.</summary>
    public string Vendor { get; init; } = GpuVendorCodes.Other;
    /// <summary>PCI vendor id (0x10de, 0x1002, 0x8086, …) when the platform reports it.</summary>
    public int? VendorId { get; init; }
    public string? DriverVersion { get; init; }
    /// <summary>
    /// True when a utilization source covers this device (it may still be null on the first sample, which has no rates yet); false
    /// when the operating system lists the device but reports no utilization for it ("no utilization data on this system").
    /// </summary>
    public bool HasUtilization { get; init; } = true;
    /// <summary>Busiest engine (Windows, as Task Manager; Linux per-client engine times) or the driver's device-wide utilization.</summary>
    public double? UtilizationPercent { get; init; }
    /// <summary>
    /// The utilization caused by the ContextIndex process alone (its busiest engine on this device; Windows GPU counters), the share the GPU
    /// limit controls. Null where the operating system does not report it per process.
    /// </summary>
    public double? ProcessUtilizationPercent { get; init; }
    /// <summary>Utilization per engine type (Windows): 3d, compute, copy, video-decode, video-encode, other.</summary>
    public IReadOnlyList<GpuEngineMetrics> Engines { get; init; } = [];
    /// <summary>Dedicated (video) memory in use and its size.</summary>
    public long? MemoryUsedBytes { get; init; }
    public long? MemoryTotalBytes { get; init; }
    public double? MemoryUsedPercent => MemoryTotalBytes is > 0 && MemoryUsedBytes is { } used ? Math.Round(100.0 * used / MemoryTotalBytes.Value, 1) : null;
    /// <summary>System memory shared with the device, in use and its limit (Windows shared GPU memory, Linux GTT, macOS unified memory in use).</summary>
    public long? SharedMemoryUsedBytes { get; init; }
    public long? SharedMemoryTotalBytes { get; init; }
    public double? TemperatureCelsius { get; init; }
    public double? PowerWatts { get; init; }
    /// <summary>
    /// Windows: the adapter LUID of the performance counters ("0x00000000_0x0001b2c3", lower case), the same value DXGI (DirectML) and Vulkan
    /// report, so a model's GPU is matched to these figures exactly. Null elsewhere. It changes on reboot: never stored.
    /// </summary>
    public string? Luid { get; init; }
    /// <summary>NVIDIA (NVML): the device UUID as 32 lower-case hex digits (Vulkan's <c>deviceUUID</c> of the same GPU).</summary>
    public string? Uuid { get; init; }
    /// <summary>
    /// The PCI address <c>domain:bus:device.function</c> (Linux sysfs, Windows kernel adapter address, NVIDIA library; Vulkan's
    /// <c>VK_EXT_pci_bus_info</c> of the same GPU), lower case.
    /// </summary>
    public string? PciAddress { get; init; }
}

public sealed record GpuEngineMetrics(string Type, double Percent);

/// <summary>The volume holding the data directory (database, models, keys).</summary>
public sealed record DiskMetrics
{
    /// <summary>Mount point or drive of the data directory.</summary>
    public required string Volume { get; init; }
    public long? TotalBytes { get; init; }
    public long? FreeBytes { get; init; }
    public double? FreePercent => TotalBytes is > 0 && FreeBytes is { } free ? Math.Round(100.0 * free / TotalBytes.Value, 1) : null;
    /// <summary>All physical disks of the host (bytes per second); null where the platform offers no counters.</summary>
    public double? ReadBytesPerSecond { get; init; }
    public double? WriteBytesPerSecond { get; init; }
    /// <summary>I/O of the ContextIndex process (bytes per second).</summary>
    public double? ProcessReadBytesPerSecond { get; init; }
    public double? ProcessWriteBytesPerSecond { get; init; }
}

/// <summary>One physical disk / block device.</summary>
public sealed record DiskDeviceMetrics
{
    /// <summary>Windows: "0 C:"; Linux: the kernel name (sda, nvme0n1).</summary>
    public required string Name { get; init; }
    public double? ReadBytesPerSecond { get; init; }
    public double? WriteBytesPerSecond { get; init; }
    public double? ReadsPerSecond { get; init; }
    public double? WritesPerSecond { get; init; }
    /// <summary>Share of time the disk was busy (Task Manager's "Active time"; Linux: io_ticks).</summary>
    public double? ActivePercent { get; init; }
    /// <summary>Average number of requests queued or in service.</summary>
    public double? QueueLength { get; init; }
    /// <summary>Average time per completed request.</summary>
    public double? LatencyMilliseconds { get; init; }
    /// <summary>True when the data directory lives on this disk (where the platform can tell).</summary>
    public bool HoldsDataDirectory { get; init; }
}

public sealed record VolumeMetrics
{
    /// <summary>Drive (C:\) or mount point (/, /data).</summary>
    public required string Name { get; init; }
    public string? Label { get; init; }
    public string? Format { get; init; }
    public long TotalBytes { get; init; }
    public long FreeBytes { get; init; }
    public long UsedBytes => Math.Max(0, TotalBytes - FreeBytes);
    public double UsedPercent => TotalBytes > 0 ? Math.Round(100.0 * UsedBytes / TotalBytes, 1) : 0;
    public bool IsDataVolume { get; init; }
}

public sealed record NetworkInterfaceMetrics
{
    public required string Name { get; init; }
    /// <summary>Adapter description (Windows) when it differs from the name.</summary>
    public string? Description { get; init; }
    /// <summary>ethernet, wifi, cellular, virtual or other.</summary>
    public string Kind { get; init; } = "other";
    public bool Up { get; init; } = true;
    public double? ReceiveBytesPerSecond { get; init; }
    public double? SendBytesPerSecond { get; init; }
    public double? ReceivePacketsPerSecond { get; init; }
    public double? SendPacketsPerSecond { get; init; }
    /// <summary>Receive + send errors per second.</summary>
    public double? ErrorsPerSecond { get; init; }
    /// <summary>Receive + send discards (drops) per second.</summary>
    public double? DiscardsPerSecond { get; init; }
    /// <summary>Link speed in bits per second (null when unknown).</summary>
    public long? LinkSpeedBitsPerSecond { get; init; }
}

public sealed record TemperatureMetrics
{
    /// <summary>Sensor name (Windows ACPI thermal zone, Linux hwmon chip and label).</summary>
    public required string Name { get; init; }
    /// <summary>acpi (Windows thermal zones), hwmon or thermal (Linux sysfs).</summary>
    public required string Source { get; init; }
    public double Celsius { get; init; }
    /// <summary>Critical or maximum temperature reported by the sensor, when known.</summary>
    public double? CriticalCelsius { get; init; }
}

public sealed record ProcessMetrics
{
    public int Id { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public double UptimeSeconds { get; init; }
    public int Threads { get; init; }
    public int? Handles { get; init; }
    public int ThreadPoolThreads { get; init; }
    public long ThreadPoolPendingWorkItems { get; init; }
    public int Gen0Collections { get; init; }
    public int Gen1Collections { get; init; }
    public int Gen2Collections { get; init; }
    /// <summary>Share of time the runtime paused for garbage collections since start.</summary>
    public double? GcPausePercent { get; init; }
    /// <summary>Managed allocations per second.</summary>
    public double? AllocatedBytesPerSecond { get; init; }
    public string Version { get; init; } = "";
}

/// <summary>Names of the stored resource time series.</summary>
public static class ResourceMetrics
{
    public const string HostCpuPercent = "host.cpu.percent";
    public const string ProcessCpuPercent = "process.cpu.percent";
    public const string HostCpuFrequencyMhz = "host.cpu.frequency_mhz";
    public const string HostMemoryUsedPercent = "host.memory.used_percent";
    public const string HostMemoryUsedBytes = "host.memory.used_bytes";
    public const string HostMemoryCachedBytes = "host.memory.cached_bytes";
    public const string HostSwapUsedBytes = "host.swap.used_bytes";
    public const string ProcessWorkingSetBytes = "process.memory.working_set_bytes";
    public const string ProcessPrivateBytes = "process.memory.private_bytes";
    public const string ProcessGcHeapBytes = "process.memory.gc_heap_bytes";
    public const string GpuUtilizationPercent = "gpu.utilization_percent";
    public const string GpuMemoryUsedBytes = "gpu.memory.used_bytes";
    public const string GpuTemperatureCelsius = "gpu.temperature_celsius";
    public const string DiskFreeBytes = "disk.free_bytes";
    public const string DiskReadBytesPerSecond = "disk.read_bytes_per_second";
    public const string DiskWriteBytesPerSecond = "disk.write_bytes_per_second";
    public const string DiskActivePercent = "disk.active_percent";
    public const string NetworkReceiveBytesPerSecond = "network.receive_bytes_per_second";
    public const string NetworkSendBytesPerSecond = "network.send_bytes_per_second";
    public const string NetworkErrorsPerSecond = "network.errors_per_second";
    public const string TemperatureMaxCelsius = "sensors.temperature_max_celsius";
    public const string ProcessThreads = "process.threads";
    public const string ProcessHandles = "process.handles";
    public const string IndexingActiveRuns = "indexing.active_runs";
    /// <summary>Rows written per second into the knowledge databases (recorded only while something is written: the average of a bucket is the speed while writing).</summary>
    public const string IndexingDbWriteRowsPerSecond = "indexing.db_write_rows_per_second";
    /// <summary>Estimated payload written per second into the knowledge databases (bytes; recorded like the rows).</summary>
    public const string IndexingDbWriteBytesPerSecond = "indexing.db_write_bytes_per_second";
    public const string ContainerMemoryUsedBytes = "container.memory.used_bytes";
    public const string ContainerCpuUsageCores = "container.cpu.usage_cores";

    public static readonly IReadOnlyList<string> All =
    [
        HostCpuPercent, ProcessCpuPercent, HostCpuFrequencyMhz, HostMemoryUsedPercent, HostMemoryUsedBytes, HostMemoryCachedBytes, HostSwapUsedBytes,
        ProcessWorkingSetBytes, ProcessPrivateBytes, ProcessGcHeapBytes, GpuUtilizationPercent, GpuMemoryUsedBytes, GpuTemperatureCelsius, DiskFreeBytes,
        DiskReadBytesPerSecond, DiskWriteBytesPerSecond, DiskActivePercent, NetworkReceiveBytesPerSecond, NetworkSendBytesPerSecond, NetworkErrorsPerSecond,
        TemperatureMaxCelsius, ProcessThreads, ProcessHandles, IndexingActiveRuns, IndexingDbWriteRowsPerSecond, IndexingDbWriteBytesPerSecond,
        ContainerMemoryUsedBytes, ContainerCpuUsageCores,
    ];
}
