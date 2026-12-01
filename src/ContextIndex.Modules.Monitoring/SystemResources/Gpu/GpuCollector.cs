// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>One NVIDIA GPU as the driver library (NVML) reports it.</summary>
internal sealed record NvidiaDevice(string Name, string? Uuid, string? PciAddress, double? UtilizationPercent, long? MemoryUsedBytes, long? MemoryTotalBytes,
    double? TemperatureCelsius, double? PowerWatts);

/// <summary>The NVIDIA driver library (fakeable for tests).</summary>
internal interface INvidiaLibrary
{
    IReadOnlyList<NvidiaDevice> Sample();
}

/// <summary>The platform readers the collector combines; null where a platform does not have them.</summary>
internal sealed class GpuSources
{
    public required string Platform { get; init; }
    public IWindowsAdapters? WindowsAdapters { get; init; }
    /// <summary>The Windows GPU performance counters per adapter (null: the counters are not available).</summary>
    public Func<List<WindowsGpu.Adapter>?>? WindowsCounters { get; init; }
    public INvidiaLibrary? Nvidia { get; init; }
    public LinuxGpus? Linux { get; init; }
    /// <summary>
    /// Linux: the environment and the NVIDIA GPUs found without the DRM inventory (<see cref="LinuxGpuEnvironment"/>); the argument asks for
    /// nvidia-smi too. Null: not read.
    /// </summary>
    public Func<bool, LinuxGpuReport>? LinuxEnvironment { get; init; }
    public IMacAccelerators? Mac { get; init; }
}

/// <summary>
/// The vendor-neutral GPU and NPU inventory with utilization (behind <see cref="ResourceProbe"/> and <see cref="IGpuUtilizationSource"/>).
/// The device list comes from the operating system's adapter inventory; utilization sources only add figures, so a device never
/// disappears because a counter could not be read, and a device without figures is still listed (<see cref="GpuMetrics.HasUtilization"/>):
/// <list type="bullet">
/// <item>Windows: DXCore lists every GPU, NPU and compute accelerator (name, vendor, driver version, integrated or discrete, memory
/// sizes); the GPU performance counters Task Manager reads give utilization (busiest engine per adapter LUID, per engine type) and
/// dedicated / shared memory in use; the kernel adapter data the temperature; NVML adds power (and temperature where the kernel
/// reports none) to NVIDIA GPUs, matched by PCI address, else by name, so a GPU is never listed twice.</item>
/// <item>Linux: <see cref="LinuxGpus"/> (DRM cards, accel NPUs, fdinfo engine times) plus NVML for NVIDIA, matched by PCI address. When
/// neither lists an NVIDIA GPU (WSL 2 has no <c>/sys/class/drm</c>; a container or an image without NVML), the NVIDIA GPUs of
/// <see cref="LinuxGpuEnvironment"/> (nvidia-smi, the kernel driver's procfs, WSL 2's driver library) are listed without utilization.</item>
/// <item>macOS: the IOAccelerator statistics of IOKit (<see cref="MacGpus"/>).</item>
/// </list>
/// </summary>
internal sealed class GpuCollector(SystemMonitorOptions options, GpuSources sources)
{
    private static readonly TimeSpan InventoryRefresh = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan InventoryRetry = TimeSpan.FromSeconds(10);
    private (IReadOnlyList<WindowsAdapterInfo> Adapters, DateTime At) inventory = ([], DateTime.MinValue);
    private readonly Dictionary<string, (WindowsAdapterInfo? Adapter, DateTime At)> byLuid = new(StringComparer.Ordinal);
    private (IReadOnlyList<NvidiaDevice> Devices, DateTime At) nvidia = ([], DateTime.MinValue);
    private (Dictionary<string, double?> Values, DateTime At) temperatures = (new(StringComparer.Ordinal), DateTime.MinValue);
    private (LinuxGpuReport Report, bool WithSmi, DateTime At)? linuxReport;

    /// <summary>Linux: where the process runs (<see cref="GpuEnvironments"/>) after the first sample; null elsewhere.</summary>
    public string? Environment { get; private set; }

    public (IReadOnlyList<GpuMetrics> Gpus, string Status) Sample(long timestamp)
    {
        if (!options.CollectGpu) return ([], "GPU metrics are disabled.");
        return sources.Platform switch
        {
            "windows" => (Windows(), "available"),
            "linux" => Linux(timestamp),
            "macos" => sources.Mac is { } mac ? (MacGpus.Map(mac.Read()), "available") : ([], "GPU metrics are not collected on this platform."),
            _ => ([], "GPU metrics are not collected on this platform."),
        };
    }

    // ---------------------------------------------------------------- Windows

    private List<GpuMetrics> Windows()
    {
        var counters = Safe(() => sources.WindowsCounters?.Invoke());
        var adapters = Inventory(counters);
        var nvidiaDevices = Nvidia(windows: true);
        if (options.AdapterQueryIntervalSeconds > 0 && sources.WindowsAdapters is { } kernel
            && DateTime.UtcNow - temperatures.At >= TimeSpan.FromSeconds(options.AdapterQueryIntervalSeconds))
        {
            var values = new Dictionary<string, double?>(StringComparer.Ordinal);
            foreach (var adapter in adapters.Where(a => a.Hardware)) values[adapter.Luid] = Safe(() => kernel.TemperatureCelsius(adapter.Luid));
            temperatures = (values, DateTime.UtcNow);
        }
        return MergeWindows(adapters, counters, nvidiaDevices, temperatures.Values);
    }

    /// <summary>The cached adapter list, enumerated again every minute or when the counters report an adapter it does not know (LUIDs change on driver restarts).</summary>
    private IReadOnlyList<WindowsAdapterInfo> Inventory(List<WindowsGpu.Adapter>? counters)
    {
        if (sources.WindowsAdapters is not { } windows) return [];
        var now = DateTime.UtcNow;
        List<string> Unknown() => counters?.Select(c => c.Luid).Where(luid => inventory.Adapters.All(a => a.Luid != luid)).ToList() ?? [];
        var unknown = Unknown();
        if (now - inventory.At > InventoryRefresh || (unknown.Count > 0 && now - inventory.At > InventoryRetry))
        {
            inventory = (Safe(windows.Enumerate) ?? inventory.Adapters, now);
            unknown = Unknown();
        }
        foreach (var luid in unknown)
            if (!byLuid.TryGetValue(luid, out var cached) || now - cached.At > InventoryRefresh)
                byLuid[luid] = (Safe(() => windows.ByLuid(luid)), now);
        // Looked-up adapters stay listed while the counters fail; they are forgotten once the counters no longer report them.
        if (counters is not null)
            foreach (var gone in byLuid.Where(e => counters.All(c => c.Luid != e.Key) && now - e.Value.At > InventoryRefresh).Select(e => e.Key).ToList())
                byLuid.Remove(gone);
        var extra = byLuid.Values.Select(v => v.Adapter).OfType<WindowsAdapterInfo>().Where(a => inventory.Adapters.All(i => i.Luid != a.Luid)).ToList();
        return extra.Count == 0 ? inventory.Adapters : [.. inventory.Adapters, .. extra];
    }

    /// <summary>
    /// Adapters (hardware only, GPUs before NPUs, in the inventory's order) with their counter figures; counter adapters the inventory
    /// does not know are kept when they have engines (named "GPU n" / "NPU n"); NVIDIA library figures are matched in, unmatched NVIDIA
    /// devices are added only when no NVIDIA adapter is left without a match.
    /// </summary>
    internal static List<GpuMetrics> MergeWindows(IReadOnlyList<WindowsAdapterInfo> adapters, IReadOnlyList<WindowsGpu.Adapter>? counters,
        IReadOnlyList<NvidiaDevice> nvidia, IReadOnlyDictionary<string, double?> temperatures)
    {
        var byLuid = (counters ?? []).GroupBy(c => c.Luid, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        // Rates exist once any engine reported a valid value; an adapter without engine instances is then idle (no process uses it).
        var rates = counters?.Any(c => c.Engines.Count > 0) == true;
        var known = new HashSet<string>(adapters.Select(a => a.Luid), StringComparer.Ordinal);
        var list = new List<GpuMetrics>();
        foreach (var adapter in adapters.Where(a => a.Hardware).OrderBy(a => a.Npu ? 1 : 0))
        {
            byLuid.TryGetValue(adapter.Luid, out var counter);
            var temperature = temperatures.TryGetValue(adapter.Luid, out var t) ? t : null;
            var sources = new List<string> { adapter.Source };
            if (counter is not null) sources.Add("pdh");
            if (temperature is not null) sources.Add("kmt");
            var dedicatedUsed = counter?.Dedicated;
            if (adapter.DedicatedBytes is null && dedicatedUsed is 0) dedicatedUsed = null; // NPUs and integrated GPUs without own memory
            list.Add(new GpuMetrics
            {
                Id = "luid:" + adapter.Luid,
                Name = adapter.Name.Length > 0 ? adapter.Name : adapter.Npu ? "NPU" : "GPU",
                Source = string.Join('+', sources),
                Kind = adapter.Npu ? GpuKinds.Npu : GpuKinds.Gpu,
                DeviceType = adapter.Npu ? GpuDeviceTypes.Npu : adapter.Integrated switch
                {
                    true => GpuDeviceTypes.Integrated,
                    false => GpuDeviceTypes.Discrete,
                    _ => GpuDeviceTypes.Unknown,
                },
                Vendor = GpuVendorCodes.Of(adapter.VendorId, adapter.Name), VendorId = adapter.VendorId, DriverVersion = adapter.DriverVersion,
                HasUtilization = counter is not null,
                UtilizationPercent = counter?.Utilization ?? (counter is not null && rates ? 0 : null),
                ProcessUtilizationPercent = counter?.ProcessUtilization ?? (counter is not null && rates ? 0 : null),
                Engines = counter?.Engines ?? [],
                MemoryUsedBytes = dedicatedUsed, MemoryTotalBytes = adapter.DedicatedBytes,
                SharedMemoryUsedBytes = counter?.Shared, SharedMemoryTotalBytes = adapter.SharedBytes,
                TemperatureCelsius = temperature, Luid = adapter.Luid, PciAddress = adapter.PciAddress,
            });
        }
        // Counter adapters the inventory does not know (no DXCore, or a lookup that failed): kept when they have engines.
        var unnamedGpus = 0;
        var unnamedNpus = 0;
        foreach (var counter in counters ?? [])
        {
            if (known.Contains(counter.Luid) || counter.Engines.Count == 0) continue;
            var npu = counter.Engines.All(e => e.Type == "compute");
            list.Add(new GpuMetrics
            {
                Id = "luid:" + counter.Luid, Name = npu ? $"NPU {unnamedNpus++}" : $"GPU {unnamedGpus++}", Source = "pdh",
                Kind = npu ? GpuKinds.Npu : GpuKinds.Gpu, DeviceType = npu ? GpuDeviceTypes.Npu : GpuDeviceTypes.Unknown,
                UtilizationPercent = counter.Utilization, ProcessUtilizationPercent = counter.ProcessUtilization, Engines = counter.Engines, MemoryUsedBytes = counter.Dedicated is 0 ? null : counter.Dedicated,
                SharedMemoryUsedBytes = counter.Shared, Luid = counter.Luid,
            });
        }
        return MergeNvidia(list, nvidia, windows: true);
    }

    // ---------------------------------------------------------------- Linux

    private (IReadOnlyList<GpuMetrics>, string) Linux(long timestamp)
    {
        var sysfs = sources.Linux is { } linux ? Safe(() => linux.Read(timestamp)) ?? [] : [];
        var list = MergeNvidia(sysfs.ToList(), Nvidia(windows: false), windows: false);
        if (sources.LinuxEnvironment is { } read)
        {
            // nvidia-smi starts a process: asked at most once a minute, and only while nothing else lists an NVIDIA GPU.
            var needSmi = list.All(g => g.Vendor != GpuVendorCodes.Nvidia);
            if (linuxReport is not { } cached || DateTime.UtcNow - cached.At >= InventoryRefresh || (needSmi && !cached.WithSmi))
                linuxReport = (Safe(() => read(needSmi)) ?? LinuxGpuReport.None, needSmi, DateTime.UtcNow);
            var report = linuxReport.Value.Report;
            Environment = report.Environment;
            if (needSmi) list.AddRange(report.Nvidia.Select(FromReport));
        }
        return (list, "available");
    }

    /// <summary>An NVIDIA GPU of <see cref="LinuxGpuEnvironment"/>: listed with its size, without figures (they would be a minute old).</summary>
    internal static GpuMetrics FromReport(LinuxNvidiaGpu gpu) => new()
    {
        Id = gpu.PciAddress is { } pci ? "pci:" + pci : gpu.Uuid is { } uuid ? "uuid:" + uuid : "nvidia:" + gpu.Index.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Name = gpu.Name, Source = gpu.Source, Kind = GpuKinds.Gpu, DeviceType = GpuDeviceTypes.Discrete, Vendor = GpuVendorCodes.Nvidia, VendorId = 0x10DE,
        DriverVersion = gpu.DriverVersion, HasUtilization = false, MemoryTotalBytes = gpu.MemoryTotalBytes, Uuid = gpu.Uuid, PciAddress = gpu.PciAddress,
    };

    // ---------------------------------------------------------------- NVIDIA

    private IReadOnlyList<NvidiaDevice> Nvidia(bool windows)
    {
        if (sources.Nvidia is not { } library) return [];
        // Windows: the counters already report the adapter; the library is asked at most every NvidiaQueryIntervalSeconds (on hybrid
        // laptops driver queries can keep the discrete GPU awake). Linux: it is the only source of NVIDIA figures, asked every sample.
        if (!windows) return Safe(library.Sample) ?? [];
        if (options.NvidiaQueryIntervalSeconds <= 0) return [];
        if (DateTime.UtcNow - nvidia.At >= TimeSpan.FromSeconds(options.NvidiaQueryIntervalSeconds)) nvidia = (Safe(library.Sample) ?? [], DateTime.UtcNow);
        return nvidia.Devices;
    }

    /// <summary>
    /// NVML figures onto the listed devices: by PCI address, else by a name only one device on each side has, else the only NVIDIA
    /// device left on each side. Windows keeps the counters' utilization (Task Manager's value) and takes power, the UUID and missing
    /// values from NVML; Linux takes NVML's utilization, memory and name (sysfs has none for NVIDIA). Unmatched NVML devices are added
    /// only when no NVIDIA device is left without a match, so a GPU is never listed twice.
    /// </summary>
    internal static List<GpuMetrics> MergeNvidia(List<GpuMetrics> list, IReadOnlyList<NvidiaDevice> nvidia, bool windows)
    {
        if (nvidia.Count == 0) return list;
        var matched = new HashSet<int>();
        var unmatched = new List<NvidiaDevice>();
        foreach (var device in nvidia)
        {
            var index = device.PciAddress is { } pci
                ? Enumerable.Range(0, list.Count).FirstOrDefault(i => !matched.Contains(i) && string.Equals(list[i].PciAddress, pci, StringComparison.OrdinalIgnoreCase), -1)
                : -1;
            if (index < 0)
            {
                var named = Enumerable.Range(0, list.Count).Where(i => !matched.Contains(i) && string.Equals(list[i].Name, device.Name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (named.Count == 1 && nvidia.Count(n => string.Equals(n.Name, device.Name, StringComparison.OrdinalIgnoreCase)) == 1) index = named[0];
            }
            if (index < 0)
            {
                unmatched.Add(device);
                continue;
            }
            matched.Add(index);
            list[index] = Enrich(list[index], device, windows);
        }
        if (unmatched.Count == 0) return list;
        var openNvidia = Enumerable.Range(0, list.Count).Where(i => !matched.Contains(i) && list[i].Vendor == GpuVendorCodes.Nvidia).ToList();
        if (openNvidia.Count == 1 && unmatched.Count == 1)
        {
            list[openNvidia[0]] = Enrich(list[openNvidia[0]], unmatched[0], windows);
            return list;
        }
        if (openNvidia.Count > 0) return list; // cannot tell which is which: never list a GPU twice
        foreach (var device in unmatched)
            list.Add(new GpuMetrics
            {
                Id = device.PciAddress is { } pci ? "pci:" + pci : device.Uuid is { } uuid ? "uuid:" + uuid : "nvml:" + device.Name,
                Name = device.Name, Source = "nvml", Kind = GpuKinds.Gpu, DeviceType = GpuDeviceTypes.Discrete, Vendor = GpuVendorCodes.Nvidia, VendorId = 0x10DE,
                HasUtilization = device.UtilizationPercent is not null, UtilizationPercent = device.UtilizationPercent,
                MemoryUsedBytes = device.MemoryUsedBytes, MemoryTotalBytes = device.MemoryTotalBytes, TemperatureCelsius = device.TemperatureCelsius,
                PowerWatts = device.PowerWatts, Uuid = device.Uuid, PciAddress = device.PciAddress,
            });
        return list;
    }

    private static GpuMetrics Enrich(GpuMetrics gpu, NvidiaDevice device, bool windows) => windows
        ? gpu with
        {
            Source = gpu.Source + "+nvml",
            HasUtilization = gpu.HasUtilization || device.UtilizationPercent is not null,
            UtilizationPercent = gpu.HasUtilization ? gpu.UtilizationPercent : device.UtilizationPercent,
            MemoryUsedBytes = gpu.MemoryUsedBytes ?? device.MemoryUsedBytes, MemoryTotalBytes = gpu.MemoryTotalBytes ?? device.MemoryTotalBytes,
            TemperatureCelsius = gpu.TemperatureCelsius ?? device.TemperatureCelsius, PowerWatts = gpu.PowerWatts ?? device.PowerWatts,
            Uuid = device.Uuid, PciAddress = gpu.PciAddress ?? device.PciAddress, Vendor = GpuVendorCodes.Nvidia,
        }
        : gpu with
        {
            Name = device.Name, Source = gpu.Source + "+nvml", Vendor = GpuVendorCodes.Nvidia, DeviceType = GpuDeviceTypes.Discrete,
            HasUtilization = device.UtilizationPercent is not null || gpu.HasUtilization,
            UtilizationPercent = device.UtilizationPercent ?? gpu.UtilizationPercent,
            MemoryUsedBytes = device.MemoryUsedBytes ?? gpu.MemoryUsedBytes, MemoryTotalBytes = device.MemoryTotalBytes ?? gpu.MemoryTotalBytes,
            TemperatureCelsius = device.TemperatureCelsius ?? gpu.TemperatureCelsius, PowerWatts = device.PowerWatts ?? gpu.PowerWatts, Uuid = device.Uuid,
        };

    private static T? Safe<T>(Func<T?> read)
    {
        try { return read(); }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or IOException
                                       or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception
                                       or System.Runtime.InteropServices.MarshalDirectiveException or System.Runtime.InteropServices.SEHException
                                       or ArgumentException or FormatException or OverflowException)
        {
            return default;
        }
    }
}
