using System.Runtime.Versioning;

namespace ContextIndex.Modules.Monitoring.SystemResources;

public sealed partial class ResourceProbe
{
    // ---------------------------------------------------------------- GPU

    private (IReadOnlyList<GpuMetrics> Gpus, string Status) Gpus()
    {
        if (!options.CollectGpu) return ([], gpuUnavailableReason);
        try
        {
            if (OperatingSystem.IsWindows() && pdh is PdhCounters { HasGpuCounters: true } counters && WindowsGpus(counters) is { Count: > 0 } windows)
                return (windows, "available");
            if (nvml is not null && nvml.Sample() is { Count: > 0 } nvidia) return (nvidia, "available");
            if (OperatingSystem.IsLinux() && LinuxDrmGpus() is { Count: > 0 } drm) return (drm, "available");
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
        }
        return ([], gpuUnavailableReason);
    }

    /// <summary>
    /// Every hardware adapter the Windows GPU counters report (any vendor), named from the DirectX adapter registry; NVIDIA
    /// adapters are enriched with temperature, power and total memory from NVML (at most every NvidiaQueryIntervalSeconds).
    /// </summary>
    [SupportedOSPlatform("windows")]
    private List<GpuMetrics> WindowsGpus(PdhCounters counters)
    {
        var adapters = counters.GpuAdapters();
        if (adapters.Count == 0) return [];
        if (DateTime.UtcNow - adapterNames.At > TimeSpan.FromMinutes(5)) adapterNames = (Safe(WindowsGpu.RegisteredAdapters) ?? new(StringComparer.Ordinal), DateTime.UtcNow);
        IReadOnlyList<GpuMetrics> nvidia = [];
        if (nvml is not null && options.NvidiaQueryIntervalSeconds > 0)
        {
            if (DateTime.UtcNow - nvmlCache.At >= TimeSpan.FromSeconds(options.NvidiaQueryIntervalSeconds)) nvmlCache = (Safe(nvml.Sample) ?? [], DateTime.UtcNow);
            nvidia = nvmlCache.Gpus;
        }
        var used = new HashSet<GpuMetrics>();
        var list = new List<GpuMetrics>();
        var unnamed = 0;
        var npus = 0;
        foreach (var adapter in adapters)
        {
            adapterNames.Adapters.TryGetValue(adapter.Luid, out var info);
            if (info is { Software: true }) continue;
            // Counter instances without a registered adapter and without engines are display-only or stale entries.
            if (info is null && adapter.Engines.Count == 0) continue;
            // Compute-only adapters that DXGI does not list are neural processing units (Task Manager shows them as "NPU").
            var npu = info is null && adapter.Engines.All(e => e.Type == "compute");
            var name = info?.Name ?? (npu ? $"NPU {npus++}" : $"GPU {++unnamed}");
            var match = nvidia.FirstOrDefault(g => !used.Contains(g) && string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
            if (match is not null) used.Add(match);
            list.Add(new GpuMetrics
            {
                Name = name, Source = match is null ? "pdh" : "pdh+nvml", Kind = npu ? "npu" : "gpu",
                UtilizationPercent = adapter.Utilization, Engines = adapter.Engines,
                MemoryUsedBytes = adapter.Dedicated, MemoryTotalBytes = match?.MemoryTotalBytes ?? info?.DedicatedBytes,
                SharedMemoryUsedBytes = adapter.Shared, SharedMemoryTotalBytes = info?.SharedBytes,
                TemperatureCelsius = match?.TemperatureCelsius, PowerWatts = match?.PowerWatts, Luid = adapter.Luid, Uuid = match?.Uuid,
            });
        }
        list.AddRange(nvidia.Where(g => !used.Contains(g)));
        return list;
    }

    private static List<GpuMetrics> LinuxDrmGpus()
    {
        var list = new List<GpuMetrics>();
        if (!Directory.Exists("/sys/class/drm")) return list;
        foreach (var card in Directory.EnumerateDirectories("/sys/class/drm", "card*").Where(d => CardDirectory().IsMatch(Path.GetFileName(d))).Order(StringComparer.Ordinal))
        {
            var device = Path.Combine(card, "device");
            var busy = LinuxSources.Number(LinuxSources.ReadText(Path.Combine(device, "gpu_busy_percent")));
            var usedVram = LinuxSources.Number(LinuxSources.ReadText(Path.Combine(device, "mem_info_vram_used")));
            var total = LinuxSources.Number(LinuxSources.ReadText(Path.Combine(device, "mem_info_vram_total")));
            if (busy is null && usedVram is null) continue;
            double? temperature = null, power = null;
            var hwmon = Path.Combine(device, "hwmon");
            if (Directory.Exists(hwmon))
                foreach (var sensor in Directory.EnumerateDirectories(hwmon))
                {
                    if (temperature is null && LinuxSources.Number(LinuxSources.ReadText(Path.Combine(sensor, "temp1_input"))) is { } milli) temperature = milli / 1000.0;
                    // amdgpu: average power in microwatts.
                    if (power is null && LinuxSources.Number(LinuxSources.ReadText(Path.Combine(sensor, "power1_average")) ?? LinuxSources.ReadText(Path.Combine(sensor, "power1_input"))) is > 0 and var micro)
                        power = Math.Round(micro / 1_000_000.0, 1);
                }
            var vendor = LinuxSources.ReadText(Path.Combine(device, "vendor")) switch
            {
                "0x1002" => "AMD",
                "0x8086" => "Intel",
                "0x10de" => "NVIDIA",
                _ => "GPU",
            };
            list.Add(new GpuMetrics
            {
                Name = $"{vendor} ({Path.GetFileName(card)})", Source = "sysfs", UtilizationPercent = busy, MemoryUsedBytes = usedVram, MemoryTotalBytes = total,
                TemperatureCelsius = temperature, PowerWatts = power, PciAddress = PciAddressOf(device),
            });
        }
        return list;
    }

    /// <summary>"0000:01:00.0" from the card's <c>device</c> link (<c>../../../0000:01:00.0</c>), or null (not a PCI device, no link).</summary>
    internal static string? PciAddressOf(string device)
    {
        try
        {
            var target = new DirectoryInfo(device).LinkTarget;
            return PciAddress(target is null ? null : Path.GetFileName(target.TrimEnd('/')));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The name if it is a PCI address (<c>domain:bus:device.function</c>, lower case), else null.</summary>
    internal static string? PciAddress(string? name) =>
        name is { Length: 12 } n && PciName().IsMatch(n) ? n.ToLowerInvariant() : null;

    [System.Text.RegularExpressions.GeneratedRegex("^[0-9a-fA-F]{4}:[0-9a-fA-F]{2}:[0-9a-fA-F]{2}\\.[0-7]$")]
    private static partial System.Text.RegularExpressions.Regex PciName();

    // ---------------------------------------------------------------- disks

    private IReadOnlyList<DiskDeviceMetrics> Disks(long timestamp, VolumeMetrics? dataVolume, Dictionary<string, string> unavailable, double elapsed)
    {
        IReadOnlyList<DiskDeviceMetrics> disks = [];
        try
        {
            if (OperatingSystem.IsWindows() && pdh is PdhCounters counters)
            {
                disks = counters.Disks();
                // "0 C:" instances name the drive letters of the disk.
                var letter = dataVolume?.Name.Length >= 2 && dataVolume.Name[1] == ':' ? dataVolume.Name[..2] : null;
                if (letter is not null)
                    disks = disks.Select(d => d.Name.Split(' ').Skip(1).Contains(letter, StringComparer.OrdinalIgnoreCase) ? d with { HoldsDataDirectory = true } : d).ToList();
                if (elapsed <= 0 || disks.All(d => d.ReadBytesPerSecond is null)) unavailable[MetricGroups.Disks] = UnavailableReasons.Warmup;
            }
            else if (OperatingSystem.IsLinux() && linuxDisks is not null)
            {
                if (DateTime.UtcNow - linuxDataDisk.At > TimeSpan.FromMinutes(1))
                    linuxDataDisk = (dataVolume is null ? null : Safe(() => LinuxSources.DiskOfPath(linuxRoot, dataVolume.Name)), DateTime.UtcNow);
                var (list, available) = linuxDisks.Sample(timestamp, linuxDataDisk.Disk);
                disks = list;
                if (!available) unavailable[MetricGroups.Disks] = LinuxSources.InContainer(linuxRoot) ? UnavailableReasons.Container : UnavailableReasons.Error;
            }
            else
            {
                unavailable[MetricGroups.Disks] = UnavailableReasons.Platform;
            }
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            unavailable[MetricGroups.Disks] = UnavailableReasons.Error;
        }
        if (disks.Count == 0) unavailable.TryAdd(MetricGroups.Disks, UnavailableReasons.None);
        return disks;
    }

    /// <summary>All physical disks together (Windows: the _Total instance; Linux: the sum of whole disks).</summary>
    private (double? Read, double? Write) HostDiskRates(IReadOnlyList<DiskDeviceMetrics> disks)
    {
        if (OperatingSystem.IsWindows() && pdh is PdhCounters counters)
        {
            var (read, write) = Safe(counters.DiskBytesPerSecond);
            return (read is { } r ? Math.Round(r) : null, write is { } w ? Math.Round(w) : null);
        }
        var measured = disks.Where(d => d.ReadBytesPerSecond is not null).ToList();
        return measured.Count == 0 ? (null, null) : (Math.Round(measured.Sum(d => d.ReadBytesPerSecond!.Value)), Math.Round(measured.Sum(d => d.WriteBytesPerSecond ?? 0)));
    }

    // ---------------------------------------------------------------- sensors

    private IReadOnlyList<TemperatureMetrics> Temperatures(ContainerMetrics? container, Dictionary<string, string> unavailable)
    {
        if (!options.CollectSensors)
        {
            unavailable[MetricGroups.Sensors] = UnavailableReasons.Disabled;
            return [];
        }
        IReadOnlyList<TemperatureMetrics> list = [];
        try
        {
            if (OperatingSystem.IsWindows() && pdh is PdhCounters { HasThermalCounters: true } counters) list = counters.Temperatures();
            else if (OperatingSystem.IsLinux())
            {
                var hwmon = LinuxSources.ReadHwmon(linuxRoot);
                list = hwmon.Count > 0 ? hwmon : LinuxSources.ReadThermalZones(linuxRoot);
            }
            else if (!OperatingSystem.IsWindows())
            {
                unavailable[MetricGroups.Sensors] = UnavailableReasons.Platform;
                return [];
            }
        }
        catch (Exception ex) when (IsPlatformFailure(ex))
        {
            unavailable[MetricGroups.Sensors] = UnavailableReasons.Error;
            return [];
        }
        if (list.Count == 0) unavailable[MetricGroups.Sensors] = container is { InContainer: true } ? UnavailableReasons.Container : UnavailableReasons.None;
        return list;
    }
}
