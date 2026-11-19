using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>Takes resource samples. Rates (CPU %, disk throughput) are computed between consecutive samples.</summary>
public interface IResourceProbe : IDisposable
{
    ResourceSnapshot Sample(string dataDirectory);
}

/// <summary>
/// Cross-platform probe: process statistics from .NET; host statistics from platform APIs that ship with the operating
/// system (Windows: kernel32 and performance counters; Linux: /proc, /sys and cgroups; macOS: sysctl and Mach host
/// statistics); GPUs from the NVIDIA driver library when present, Windows GPU performance counters or Linux DRM sysfs.
/// Every platform call is guarded: what cannot be read is reported as null/unavailable.
/// </summary>
public sealed partial class ResourceProbe : IResourceProbe
{
    private readonly object gate = new();
    private readonly string platform;
    private readonly Lazy<(string? Model, int? PhysicalCores)> cpuInfo;
    private readonly Nvml? nvml;
    private readonly object? pdh; // PdhCounters on Windows
    private readonly string gpuUnavailableReason;
    private uint macHost;

    private long lastTimestamp;
    private TimeSpan lastProcessCpu;
    private (ulong Busy, ulong Total)? lastHostCpu;
    private (long Read, long Write)? lastProcessIo;
    private (long Read, long Write)? lastHostIo;

    public ResourceProbe(bool collectGpu = true)
    {
        platform = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsLinux() ? "linux" : OperatingSystem.IsMacOS() ? "macos" : "other";
        cpuInfo = new Lazy<(string?, int?)>(ReadCpuInfo);
        gpuUnavailableReason = "GPU metrics are not collected on this platform.";
        if (collectGpu && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())) nvml = Safe(Nvml.TryLoad);
        if (OperatingSystem.IsWindows())
        {
            try { pdh = PdhCounters.TryCreate(includeGpu: collectGpu && nvml is null); }
            catch (Exception ex) when (IsPlatformFailure(ex)) { pdh = null; }
        }
        if (OperatingSystem.IsMacOS()) macHost = Safe(MacNative.mach_host_self);
        if (!collectGpu) gpuUnavailableReason = "GPU metrics are disabled.";
        else if (OperatingSystem.IsMacOS()) gpuUnavailableReason = "GPU metrics are unavailable on macOS (they require IOKit/Metal performance APIs).";
        else if (OperatingSystem.IsWindows()) gpuUnavailableReason = "No GPU reported by the NVIDIA driver library or the Windows GPU performance counters.";
        else if (OperatingSystem.IsLinux()) gpuUnavailableReason = "No GPU reported by the NVIDIA driver library or /sys/class/drm.";
        lastTimestamp = Stopwatch.GetTimestamp();
        lastProcessCpu = Environment.CpuUsage.TotalTime;
        lastHostCpu = HostCpuTicks();
    }

    public ResourceSnapshot Sample(string dataDirectory)
    {
        lock (gate)
        {
            var now = Stopwatch.GetTimestamp();
            var elapsed = Stopwatch.GetElapsedTime(lastTimestamp, now).TotalSeconds;
            lastTimestamp = now;

            var processCpu = Environment.CpuUsage.TotalTime;
            double? processPercent = elapsed > 0.05
                ? Math.Round(Math.Clamp((processCpu - lastProcessCpu).TotalSeconds / elapsed / Environment.ProcessorCount * 100, 0, 100), 1) : null;
            lastProcessCpu = processCpu;

            var hostTicks = HostCpuTicks();
            double? hostPercent = null;
            if (hostTicks is { } current && lastHostCpu is { } previous && current.Total > previous.Total)
                hostPercent = Math.Round(Math.Clamp(100.0 * (current.Busy - previous.Busy) / (current.Total - previous.Total), 0, 100), 1);
            lastHostCpu = hostTicks ?? lastHostCpu;

            if (OperatingSystem.IsWindows() && pdh is PdhCounters counters)
            {
                Safe(counters.Collect);
                // Prefer the frequency-aware utility counter (matches Task Manager); GetSystemTimes is the fallback.
                if (Safe(counters.CpuUtilityPercent) is { } utility) hostPercent = Math.Round(utility, 1);
            }

            var (hostTotal, hostAvailable) = HostMemory();
            using var process = Process.GetCurrentProcess();
            var gcInfo = GC.GetGCMemoryInfo();
            var (gpus, gpuStatus) = Gpus();
            var (model, physical) = cpuInfo.Value;
            return new ResourceSnapshot
            {
                Timestamp = DateTimeOffset.UtcNow,
                Platform = platform,
                Architecture = RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(),
                OperatingSystem = RuntimeInformation.OSDescription,
                Runtime = RuntimeInformation.FrameworkDescription,
                Cpu = new CpuMetrics
                {
                    Model = model, PhysicalCores = physical, LogicalCores = Environment.ProcessorCount, HostPercent = hostPercent, ProcessPercent = processPercent,
                },
                Memory = new MemoryMetrics
                {
                    HostTotalBytes = hostTotal, HostAvailableBytes = hostAvailable, ProcessWorkingSetBytes = process.WorkingSet64,
                    ProcessPrivateBytes = Safe(() => (long?)process.PrivateMemorySize64), GcHeapBytes = GC.GetTotalMemory(false),
                    GcCommittedBytes = gcInfo.TotalCommittedBytes,
                },
                Container = OperatingSystem.IsLinux() ? Safe(LinuxContainer) : null,
                Gpus = gpus,
                GpuStatus = gpuStatus,
                Disk = Disk(dataDirectory, elapsed),
                Process = new ProcessMetrics
                {
                    Id = Environment.ProcessId,
                    StartedAt = Safe(() => (DateTimeOffset?)new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero)) ?? DateTimeOffset.UtcNow,
                    UptimeSeconds = Math.Round(Safe(() => (double?)(DateTime.Now - process.StartTime).TotalSeconds) ?? Environment.TickCount64 / 1000.0, 0),
                    Threads = Safe(() => (int?)process.Threads.Count) ?? 0,
                    ThreadPoolThreads = ThreadPool.ThreadCount,
                    ThreadPoolPendingWorkItems = ThreadPool.PendingWorkItemCount,
                    Gen0Collections = GC.CollectionCount(0),
                    Gen2Collections = GC.CollectionCount(2),
                    Version = typeof(ResourceProbe).Assembly.GetName().Version?.ToString(3) ?? "",
                },
            };
        }
    }

    // ---------------------------------------------------------------- CPU

    private (ulong Busy, ulong Total)? HostCpuTicks()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                if (!WindowsNative.GetSystemTimes(out var idle, out var kernel, out var user)) return null;
                var total = (ulong)(kernel + user); // kernel time includes idle time
                return (total - (ulong)idle, total);
            }
            if (OperatingSystem.IsLinux())
            {
                var line = File.ReadLines("/proc/stat").FirstOrDefault(l => l.StartsWith("cpu ", StringComparison.Ordinal));
                if (line is null) return null;
                var values = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Take(8)
                    .Select(v => ulong.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                if (values.Length < 5) return null;
                var total = values.Aggregate(0UL, (a, b) => a + b);
                var idle = values[3] + values[4]; // idle + iowait
                return (total - idle, total);
            }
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

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static string? WindowsCpuModel()
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
        return (key?.GetValue("ProcessorNameString") as string)?.Trim();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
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
                var core = ReadText(Path.Combine(cpu, "topology", "core_id"));
                var package = ReadText(Path.Combine(cpu, "topology", "physical_package_id")) ?? "0";
                var cluster = ReadText(Path.Combine(cpu, "topology", "cluster_id")) ?? "";
                if (core is not null) cores.Add((package + "/" + cluster, core));
            }
        }
        return (model, cores.Count > 0 ? cores.Count : null);
    }

    // ---------------------------------------------------------------- memory

    private (long? Total, long? Available) HostMemory()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var status = new WindowsNative.MemoryStatusEx { Length = (uint)Marshal.SizeOf<WindowsNative.MemoryStatusEx>() };
                return WindowsNative.GlobalMemoryStatusEx(ref status) ? ((long)status.TotalPhys, (long)status.AvailPhys) : (null, null);
            }
            if (OperatingSystem.IsLinux())
            {
                long? total = null, available = null;
                foreach (var line in File.ReadLines("/proc/meminfo"))
                {
                    if (line.StartsWith("MemTotal:", StringComparison.Ordinal)) total = KiloBytes(line);
                    else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal)) available = KiloBytes(line);
                    if (total is not null && available is not null) break;
                }
                return (total, available);
            }
            if (OperatingSystem.IsMacOS() && macHost != 0)
            {
                var total = MacNative.SysctlInteger("hw.memsize");
                var pageSize = MacNative.SysctlInteger("hw.pagesize") ?? 4096;
                var info = new int[MacNative.HostVmInfo64Count];
                var count = (uint)MacNative.HostVmInfo64Count;
                if (MacNative.host_statistics64(macHost, MacNative.HostVmInfo64, info, ref count) != 0) return (total, null);
                // vm_statistics64: free (0), active (1), inactive (2), wire (3), ..., purgeable (22), speculative (23).
                var availablePages = (long)(uint)info[0] + (uint)info[2] + (uint)info[22] + (uint)info[23];
                return (total, total is null ? null : Math.Min(total.Value, availablePages * pageSize));
            }
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
        }
        return (null, null);
    }

    // ---------------------------------------------------------------- containers (Linux cgroups)

    private static ContainerMetrics? LinuxContainer()
    {
        var inContainer = File.Exists("/.dockerenv") || File.Exists("/run/.containerenv")
                          || string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase)
                          || (ReadText("/proc/1/cgroup") is { } cgroup && ContainerCgroup().IsMatch(cgroup));
        if (File.Exists("/sys/fs/cgroup/cgroup.controllers"))
        {
            double? cpu = null;
            if (ReadText("/sys/fs/cgroup/cpu.max")?.Split(' ') is [var quota, var period] && quota != "max"
                && double.TryParse(quota, CultureInfo.InvariantCulture, out var q) && double.TryParse(period, CultureInfo.InvariantCulture, out var p) && p > 0)
                cpu = Math.Round(q / p, 2);
            return new ContainerMetrics
            {
                InContainer = inContainer, CgroupVersion = 2, CpuLimitCores = cpu,
                MemoryLimitBytes = Limit(ReadText("/sys/fs/cgroup/memory.max")), MemoryUsageBytes = Number(ReadText("/sys/fs/cgroup/memory.current")),
            };
        }
        if (Directory.Exists("/sys/fs/cgroup/memory") || Directory.Exists("/sys/fs/cgroup/cpu"))
        {
            double? cpu = null;
            if (Number(ReadText("/sys/fs/cgroup/cpu/cpu.cfs_quota_us")) is > 0 and var quota && Number(ReadText("/sys/fs/cgroup/cpu/cpu.cfs_period_us")) is > 0 and var period)
                cpu = Math.Round((double)quota / period, 2);
            return new ContainerMetrics
            {
                InContainer = inContainer, CgroupVersion = 1, CpuLimitCores = cpu,
                MemoryLimitBytes = Limit(ReadText("/sys/fs/cgroup/memory/memory.limit_in_bytes")),
                MemoryUsageBytes = Number(ReadText("/sys/fs/cgroup/memory/memory.usage_in_bytes")),
            };
        }
        return inContainer ? new ContainerMetrics { InContainer = true } : null;

        // Values close to long.MaxValue (page-aligned) mean "no limit" in cgroup v1.
        static long? Limit(string? text) => text is null or "max" ? null : Number(text) is { } value && value < long.MaxValue / 2 ? value : null;
    }

    // ---------------------------------------------------------------- GPU

    private (IReadOnlyList<GpuMetrics> Gpus, string Status) Gpus()
    {
        try
        {
            if (nvml is not null && nvml.Sample() is { Count: > 0 } nvidia) return (nvidia, "available");
            if (OperatingSystem.IsWindows() && pdh is PdhCounters { HasGpuCounters: true } counters && counters.Gpus() is { Count: > 0 } windows)
                return (windows, "available (Windows performance counters: utilization and dedicated memory in use; no temperature or total memory)");
            if (OperatingSystem.IsLinux() && LinuxDrmGpus() is { Count: > 0 } drm) return (drm, "available");
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
        }
        return ([], gpuUnavailableReason);
    }

    private static List<GpuMetrics> LinuxDrmGpus()
    {
        var list = new List<GpuMetrics>();
        if (!Directory.Exists("/sys/class/drm")) return list;
        foreach (var card in Directory.EnumerateDirectories("/sys/class/drm", "card*").Where(d => CardDirectory().IsMatch(Path.GetFileName(d))).Order(StringComparer.Ordinal))
        {
            var device = Path.Combine(card, "device");
            var busy = Number(ReadText(Path.Combine(device, "gpu_busy_percent")));
            var used = Number(ReadText(Path.Combine(device, "mem_info_vram_used")));
            var total = Number(ReadText(Path.Combine(device, "mem_info_vram_total")));
            if (busy is null && used is null) continue;
            double? temperature = null;
            var hwmon = Path.Combine(device, "hwmon");
            if (Directory.Exists(hwmon))
                foreach (var sensor in Directory.EnumerateDirectories(hwmon))
                    if (Number(ReadText(Path.Combine(sensor, "temp1_input"))) is { } milli) { temperature = milli / 1000.0; break; }
            var vendor = ReadText(Path.Combine(device, "vendor")) switch
            {
                "0x1002" => "AMD",
                "0x8086" => "Intel",
                "0x10de" => "NVIDIA",
                _ => "GPU",
            };
            list.Add(new GpuMetrics
            {
                Name = $"{vendor} ({Path.GetFileName(card)})", Source = "sysfs", UtilizationPercent = busy, MemoryUsedBytes = used, MemoryTotalBytes = total,
                TemperatureCelsius = temperature,
            });
        }
        return list;
    }

    // ---------------------------------------------------------------- disk

    private DiskMetrics? Disk(string dataDirectory, double elapsedSeconds)
    {
        try
        {
            var full = Path.GetFullPath(dataDirectory);
            var drive = DriveInfo.GetDrives()
                .Where(d => SafeIsReady(d) && full.StartsWith(d.RootDirectory.FullName, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                .OrderByDescending(d => d.RootDirectory.FullName.Length).FirstOrDefault();
            var (hostRead, hostWrite) = HostDiskRates(elapsedSeconds);
            var (processRead, processWrite) = ProcessIoRates(elapsedSeconds);
            return new DiskMetrics
            {
                Volume = drive?.RootDirectory.FullName ?? Path.GetPathRoot(full) ?? "",
                TotalBytes = drive?.TotalSize, FreeBytes = drive?.AvailableFreeSpace,
                ReadBytesPerSecond = hostRead, WriteBytesPerSecond = hostWrite, ProcessReadBytesPerSecond = processRead, ProcessWriteBytesPerSecond = processWrite,
            };
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            return null;
        }

        static bool SafeIsReady(DriveInfo drive)
        {
            try { return drive.IsReady && drive.TotalSize > 0; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    private (double? Read, double? Write) HostDiskRates(double elapsedSeconds)
    {
        if (OperatingSystem.IsWindows() && pdh is PdhCounters counters)
        {
            var (read, write) = counters.DiskBytesPerSecond();
            return (Round(read), Round(write));
        }
        if (!OperatingSystem.IsLinux() || !File.Exists("/proc/diskstats")) return (null, null);
        long read512 = 0, write512 = 0;
        foreach (var line in File.ReadLines("/proc/diskstats"))
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 10 || !WholeDisk().IsMatch(fields[2])) continue;
            read512 += long.Parse(fields[5], CultureInfo.InvariantCulture);
            write512 += long.Parse(fields[9], CultureInfo.InvariantCulture);
        }
        var current = (read512 * 512, write512 * 512);
        var rates = Rates(lastHostIo, current, elapsedSeconds);
        lastHostIo = current;
        return rates;
    }

    private (double? Read, double? Write) ProcessIoRates(double elapsedSeconds)
    {
        (long Read, long Write)? current = null;
        if (OperatingSystem.IsWindows())
        {
            if (WindowsNative.GetProcessIoCounters(WindowsNative.GetCurrentProcess(), out var io)) current = ((long)io.ReadTransferCount, (long)io.WriteTransferCount);
        }
        else if (OperatingSystem.IsLinux() && ReadText("/proc/self/io") is { } text)
        {
            long read = 0, write = 0;
            foreach (var line in text.Split('\n'))
            {
                if (line.StartsWith("read_bytes:", StringComparison.Ordinal)) read = Number(line[11..]) ?? 0;
                else if (line.StartsWith("write_bytes:", StringComparison.Ordinal)) write = Number(line[12..]) ?? 0;
            }
            current = (read, write);
        }
        if (current is null) return (null, null);
        var rates = Rates(lastProcessIo, current.Value, elapsedSeconds);
        lastProcessIo = current;
        return rates;
    }

    private static (double?, double?) Rates((long Read, long Write)? previous, (long Read, long Write) current, double elapsedSeconds) =>
        previous is { } p && elapsedSeconds > 0.05
            ? (Round(Math.Max(0, current.Read - p.Read) / elapsedSeconds), Round(Math.Max(0, current.Write - p.Write) / elapsedSeconds))
            : (null, null);

    // ---------------------------------------------------------------- helpers

    private static double? Round(double? value) => value is { } v ? Math.Round(v, 0) : null;

    private static long? KiloBytes(string line) =>
        line.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [_, var value, ..] && long.TryParse(value, CultureInfo.InvariantCulture, out var kb) ? kb * 1024 : null;

    private static long? Number(string? text) =>
        text is not null && long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string? ReadText(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static bool IsPlatformFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException or FormatException or OverflowException
            or InvalidOperationException or PlatformNotSupportedException or NotSupportedException or System.ComponentModel.Win32Exception or System.Security.SecurityException;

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

    [GeneratedRegex(@"^(sd[a-z]+|hd[a-z]+|vd[a-z]+|xvd[a-z]+|nvme\d+n\d+|mmcblk\d+)$")]
    private static partial Regex WholeDisk();

    [GeneratedRegex("docker|kubepods|containerd|libpod|lxc")]
    private static partial Regex ContainerCgroup();

    public void Dispose()
    {
        if (OperatingSystem.IsWindows() && pdh is PdhCounters counters) counters.Dispose();
    }
}
