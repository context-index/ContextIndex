namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// One sample of host, process, container, GPU and disk resources. Values a platform cannot provide are null; the
/// <c>*Status</c> texts explain why (e.g. GPU metrics unavailable on this platform).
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
    public ContainerMetrics? Container { get; init; }
    public IReadOnlyList<GpuMetrics> Gpus { get; init; } = [];
    /// <summary>"available", or why GPU metrics are unavailable.</summary>
    public string GpuStatus { get; init; } = "unavailable";
    public DiskMetrics? Disk { get; init; }
    public required ProcessMetrics Process { get; init; }
}

public sealed record CpuMetrics
{
    public string? Model { get; init; }
    public int? PhysicalCores { get; init; }
    public int LogicalCores { get; init; }
    /// <summary>Whole host (all processes), percent of all logical processors.</summary>
    public double? HostPercent { get; init; }
    /// <summary>The ContextIndex process, percent of all logical processors.</summary>
    public double? ProcessPercent { get; init; }
}

public sealed record MemoryMetrics
{
    public long? HostTotalBytes { get; init; }
    public long? HostAvailableBytes { get; init; }
    public long? HostUsedBytes => HostTotalBytes is { } total && HostAvailableBytes is { } available ? Math.Max(0, total - available) : null;
    public double? HostUsedPercent => HostTotalBytes is > 0 && HostUsedBytes is { } used ? Math.Round(100.0 * used / HostTotalBytes.Value, 1) : null;
    public long ProcessWorkingSetBytes { get; init; }
    public long? ProcessPrivateBytes { get; init; }
    public long GcHeapBytes { get; init; }
    public long GcCommittedBytes { get; init; }
}

/// <summary>Limits of the Linux control group the process runs in (containers, systemd slices).</summary>
public sealed record ContainerMetrics
{
    public bool InContainer { get; init; }
    /// <summary>1 or 2.</summary>
    public int? CgroupVersion { get; init; }
    public double? CpuLimitCores { get; init; }
    public long? MemoryLimitBytes { get; init; }
    public long? MemoryUsageBytes { get; init; }
}

public sealed record GpuMetrics
{
    public required string Name { get; init; }
    /// <summary>nvml (NVIDIA driver library), pdh (Windows performance counters) or sysfs (Linux DRM).</summary>
    public required string Source { get; init; }
    public double? UtilizationPercent { get; init; }
    public long? MemoryUsedBytes { get; init; }
    public long? MemoryTotalBytes { get; init; }
    public double? TemperatureCelsius { get; init; }
}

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

public sealed record ProcessMetrics
{
    public int Id { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public double UptimeSeconds { get; init; }
    public int Threads { get; init; }
    public int ThreadPoolThreads { get; init; }
    public long ThreadPoolPendingWorkItems { get; init; }
    public int Gen0Collections { get; init; }
    public int Gen2Collections { get; init; }
    public string Version { get; init; } = "";
}

/// <summary>Names of the stored resource time series.</summary>
public static class ResourceMetrics
{
    public const string HostCpuPercent = "host.cpu.percent";
    public const string ProcessCpuPercent = "process.cpu.percent";
    public const string HostMemoryUsedPercent = "host.memory.used_percent";
    public const string HostMemoryUsedBytes = "host.memory.used_bytes";
    public const string ProcessWorkingSetBytes = "process.memory.working_set_bytes";
    public const string ProcessGcHeapBytes = "process.memory.gc_heap_bytes";
    public const string GpuUtilizationPercent = "gpu.utilization_percent";
    public const string GpuMemoryUsedBytes = "gpu.memory.used_bytes";
    public const string GpuTemperatureCelsius = "gpu.temperature_celsius";
    public const string DiskFreeBytes = "disk.free_bytes";
    public const string DiskReadBytesPerSecond = "disk.read_bytes_per_second";
    public const string DiskWriteBytesPerSecond = "disk.write_bytes_per_second";
    public const string ProcessThreads = "process.threads";
    public const string IndexingActiveRuns = "indexing.active_runs";
    public const string ContainerMemoryUsedBytes = "container.memory.used_bytes";

    public static readonly IReadOnlyList<string> All =
    [
        HostCpuPercent, ProcessCpuPercent, HostMemoryUsedPercent, HostMemoryUsedBytes, ProcessWorkingSetBytes, ProcessGcHeapBytes,
        GpuUtilizationPercent, GpuMemoryUsedBytes, GpuTemperatureCelsius, DiskFreeBytes, DiskReadBytesPerSecond, DiskWriteBytesPerSecond,
        ProcessThreads, IndexingActiveRuns, ContainerMemoryUsedBytes,
    ];
}
