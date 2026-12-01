// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Linux GPUs and NPUs from sysfs, read below a root directory (<c>/</c>; tests use a fake tree):
/// <list type="bullet">
/// <item><c>/sys/class/drm/cardN</c>: every GPU with a kernel driver. amdgpu reports the device-wide busy share
/// (<c>gpu_busy_percent</c>, what <c>amdgpu_top</c> and the desktop monitors show), VRAM and GTT (shared) memory; NVIDIA's figures come
/// from NVML (matched by PCI address); other drivers (i915, xe, nouveau, msm, panfrost, v3d, …) get the busiest engine from the
/// per-client engine times in <c>/proc/*/fdinfo</c> (as <c>intel_gpu_top</c>, nvtop and gputop; only processes this user can read).</item>
/// <item><c>/sys/class/accel/accelN</c>: NPUs (intel_vpu with <c>npu_busy_time_us</c>, amdxdna, qaic).</item>
/// <item>hwmon of the device: temperature and power; names from the PCI id database (<c>pci.ids</c>) when installed.</item>
/// </list>
/// </summary>
internal sealed partial class LinuxGpus(string root)
{
    private static readonly string[] SimpleFramebuffers = ["simpledrm", "simple-framebuffer", "efifb", "vesafb", "vkms", "vgem"];
    /// <summary>Drivers that publish per-client engine times in fdinfo (kernel DRM usage stats).</summary>
    private static readonly HashSet<string> FdinfoDrivers = new(StringComparer.Ordinal)
    {
        "i915", "xe", "amdgpu", "msm", "panfrost", "panthor", "v3d", "etnaviv", "lima", "powervr", "nouveau", "asahi", "virtio_gpu",
    };

    private readonly DrmClients clients = new(root);
    private readonly Dictionary<string, (long BusyMicroseconds, long Timestamp)> npuBusy = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Vendor, int Device), string?> names = [];

    internal List<GpuMetrics> Cards()
    {
        var list = new List<GpuMetrics>();
        var drm = Path.Combine(root, "sys/class/drm");
        var cards = Directory.Exists(drm)
            ? Directory.EnumerateDirectories(drm, "card*").Where(d => CardName().IsMatch(Path.GetFileName(d))).Order(StringComparer.Ordinal).ToList()
            : [];
        foreach (var card in cards)
        {
            var gpu = Card(card);
            if (gpu is null) continue;
            list.Add(gpu);
        }
        return list;
    }

    public IReadOnlyList<GpuMetrics> Read(long timestamp)
    {
        var list = Cards();
        // Engine times of the clients, only for devices whose driver has no device-wide busy figure (and only when one exists).
        var needClients = list.Where(g => g.UtilizationPercent is null && g.Source == "sysfs" && g.PciAddress is not null && g.HasUtilization).ToList();
        if (needClients.Count > 0)
        {
            var engines = clients.Sample(timestamp);
            for (var i = 0; i < list.Count; i++)
            {
                var gpu = list[i];
                if (!needClients.Contains(gpu)) continue;
                if (engines is null)
                {
                    list[i] = gpu with { HasUtilization = false };
                    continue;
                }
                var mine = engines.TryGetValue(gpu.PciAddress!, out var found) ? found : null;
                list[i] = gpu with
                {
                    Source = "sysfs+fdinfo", Engines = mine ?? [],
                    // No client of this device: idle (after the first sample, which has no rates).
                    UtilizationPercent = clients.HasRates ? (mine is { Count: > 0 } ? mine.Max(e => e.Percent) : 0) : null,
                };
            }
        }
        list.AddRange(Accelerators(timestamp));
        return list;
    }

    private GpuMetrics? Card(string card)
    {
        var device = Path.Combine(card, "device");
        if (!Directory.Exists(device)) return null;
        var uevent = Uevent(Path.Combine(device, "uevent"));
        var driver = uevent.GetValueOrDefault("DRIVER") ?? DriverOf(device);
        if (driver is not null && SimpleFramebuffers.Contains(driver, StringComparer.Ordinal)) return null;
        var pci = ResourceProbe.PciAddress(uevent.GetValueOrDefault("PCI_SLOT_NAME")) ?? ResourceProbe.PciAddressOf(device);
        var (vendorId, deviceId) = PciIds(uevent.GetValueOrDefault("PCI_ID"), device);
        var vendor = GpuVendorCodes.Of(vendorId, null, driver);

        var busy = Number(device, "gpu_busy_percent");
        long? vramUsed = Number(device, "mem_info_vram_used"), vramTotal = Number(device, "mem_info_vram_total");
        long? gttUsed = Number(device, "mem_info_gtt_used"), gttTotal = Number(device, "mem_info_gtt_total");
        var (temperature, power) = Hwmon(device);
        var integrated = Integrated(device, driver, pci, busy);
        var name = Name(device, vendorId, deviceId, vendor, Path.GetFileName(card));
        var hasUtilization = busy is not null || driver is "nvidia" || (driver is not null && FdinfoDrivers.Contains(driver) && pci is not null);
        return new GpuMetrics
        {
            Id = pci is not null ? "pci:" + pci : "drm:" + Path.GetFileName(card),
            Name = name, Source = "sysfs", Kind = GpuKinds.Gpu,
            DeviceType = integrated switch { true => GpuDeviceTypes.Integrated, false => GpuDeviceTypes.Discrete, _ => GpuDeviceTypes.Unknown },
            Vendor = vendor, VendorId = vendorId, DriverVersion = DriverVersion(device, driver),
            HasUtilization = hasUtilization && driver is not "nvidia", // NVML fills NVIDIA's figures (the collector sets it then)
            UtilizationPercent = busy,
            MemoryUsedBytes = vramUsed, MemoryTotalBytes = vramTotal,
            SharedMemoryUsedBytes = gttUsed, SharedMemoryTotalBytes = gttTotal,
            TemperatureCelsius = temperature, PowerWatts = power, PciAddress = pci,
        };
    }

    /// <summary>
    /// Integrated (true), discrete (false) or unknown (null) from what the kernel reports, never guessed from names or sizes:
    /// <list type="bullet">
    /// <item>amdgpu: <c>mem_info_vram_vendor</c> exists only for boards with their own VRAM chips (discrete); an APU has neither it nor
    /// <c>mem_busy_percent</c> while it reports <c>gpu_busy_percent</c> (integrated); anything else is unknown.</item>
    /// <item>i915 / xe: Intel's integrated GPU is the root-complex device 00:02.0; Intel discrete GPUs (Arc, Data Center) sit behind a
    /// PCIe port.</item>
    /// <item>nvidia: the proprietary driver supports discrete GPUs only.</item>
    /// <item>A GPU without a PCI address is part of the system on chip (integrated). Other drivers: unknown.</item>
    /// </list>
    /// </summary>
    internal static bool? Integrated(string device, string? driver, string? pci, long? busy)
    {
        switch (driver)
        {
            case "amdgpu":
                if (File.Exists(Path.Combine(device, "mem_info_vram_vendor"))) return false;
                return busy is not null && !File.Exists(Path.Combine(device, "mem_busy_percent")) ? true : null;
            case "i915" or "xe":
                return pci?.EndsWith(":00:02.0", StringComparison.Ordinal);
            case "nvidia":
                return false;
            default:
                return pci is null && driver is not null ? true : null;
        }
    }

    /// <summary>NPUs and other compute accelerators of the accel subsystem (Linux 6.2+).</summary>
    private List<GpuMetrics> Accelerators(long timestamp)
    {
        var list = new List<GpuMetrics>();
        var accel = Path.Combine(root, "sys/class/accel");
        if (!Directory.Exists(accel)) return list;
        foreach (var node in Directory.EnumerateDirectories(accel, "accel*").Where(d => AccelName().IsMatch(Path.GetFileName(d))).Order(StringComparer.Ordinal))
        {
            var device = Path.Combine(node, "device");
            if (!Directory.Exists(device)) continue;
            var uevent = Uevent(Path.Combine(device, "uevent"));
            var driver = uevent.GetValueOrDefault("DRIVER") ?? DriverOf(device);
            var pci = ResourceProbe.PciAddress(uevent.GetValueOrDefault("PCI_SLOT_NAME")) ?? ResourceProbe.PciAddressOf(device);
            var (vendorId, deviceId) = PciIds(uevent.GetValueOrDefault("PCI_ID"), device);
            var vendor = GpuVendorCodes.Of(vendorId, null, driver);
            var key = Path.GetFileName(node);
            // intel_vpu: total busy time in microseconds; the share of the elapsed time is the utilization.
            double? utilization = null;
            var busy = Number(device, "npu_busy_time_us");
            if (busy is { } micro)
            {
                if (npuBusy.TryGetValue(key, out var previous))
                {
                    var seconds = Stopwatch.GetElapsedTime(previous.Timestamp, timestamp).TotalSeconds;
                    if (seconds > CounterRates.MinimumSeconds && micro >= previous.BusyMicroseconds)
                        utilization = Math.Round(Math.Clamp((micro - previous.BusyMicroseconds) / 1_000_000.0 / seconds * 100, 0, 100), 1);
                }
                npuBusy[key] = (micro, timestamp);
            }
            var (temperature, power) = Hwmon(device);
            var name = Name(device, vendorId, deviceId, vendor, key);
            list.Add(new GpuMetrics
            {
                Id = pci is not null ? "pci:" + pci : "accel:" + key,
                Name = name, Source = "sysfs", Kind = GpuKinds.Npu, DeviceType = GpuDeviceTypes.Npu, Vendor = vendor, VendorId = vendorId,
                DriverVersion = DriverVersion(device, driver), HasUtilization = busy is not null, UtilizationPercent = utilization,
                MemoryUsedBytes = Number(device, "npu_memory_utilization"), TemperatureCelsius = temperature, PowerWatts = power, PciAddress = pci,
            });
        }
        return list;
    }

    private (double? Temperature, double? Power) Hwmon(string device)
    {
        double? temperature = null, power = null;
        var hwmon = Path.Combine(device, "hwmon");
        if (!Directory.Exists(hwmon)) return (null, null);
        foreach (var sensor in Directory.EnumerateDirectories(hwmon).Order(StringComparer.Ordinal))
        {
            if (temperature is null && Number(sensor, "temp1_input") is > 0 and var milli) temperature = Math.Round(milli / 1000.0, 1);
            // Average power in microwatts (amdgpu, i915/xe on discrete cards).
            if (power is null && (Number(sensor, "power1_average") ?? Number(sensor, "power1_input")) is > 0 and var micro) power = Math.Round(micro / 1_000_000.0, 1);
        }
        return (temperature, power);
    }

    /// <summary>product_name (amdgpu boards), the PCI id database, else "{vendor} GPU ({card})".</summary>
    private string Name(string device, int? vendorId, int? deviceId, string vendor, string node)
    {
        if (LinuxSources.ReadText(Path.Combine(device, "product_name")) is { Length: > 0 } product) return product;
        if (vendorId is { } v && deviceId is { } d)
        {
            if (!names.TryGetValue((v, d), out var known)) names[(v, d)] = known = PciIdsName(v, d);
            if (known is not null) return known;
        }
        var display = GpuVendorCodes.DisplayName(vendor);
        return string.IsNullOrEmpty(display) ? node : $"{display} ({node})";
    }

    /// <summary>"{Vendor} {Device}" from the first pci.ids found (hwdata, pciutils), or null.</summary>
    private string? PciIdsName(int vendorId, int deviceId)
    {
        foreach (var candidate in new[] { "usr/share/hwdata/pci.ids", "usr/share/misc/pci.ids", "usr/share/pci.ids" })
        {
            var path = Path.Combine(root, candidate);
            if (!File.Exists(path)) continue;
            try { return LookupPciIds(File.ReadLines(path), vendorId, deviceId); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
        return null;
    }

    /// <summary>pci.ids: "vvvv  Vendor name" lines, device lines indented by one tab ("\tdddd  Device name").</summary>
    internal static string? LookupPciIds(IEnumerable<string> lines, int vendorId, int deviceId)
    {
        var vendorKey = vendorId.ToString("x4", CultureInfo.InvariantCulture);
        var deviceKey = deviceId.ToString("x4", CultureInfo.InvariantCulture);
        string? vendorName = null;
        foreach (var line in lines)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            if (line[0] != '\t')
            {
                if (vendorName is not null) return null; // past the vendor's block
                if (line.StartsWith(vendorKey + "  ", StringComparison.OrdinalIgnoreCase)) vendorName = line[6..].Trim();
                continue;
            }
            if (vendorName is null || line.Length < 2 || line[1] == '\t') continue;
            if (line.AsSpan(1).StartsWith(deviceKey + "  ", StringComparison.OrdinalIgnoreCase))
            {
                var device = line[7..].Trim();
                // "Advanced Micro Devices, Inc. [AMD/ATI]" → the bracketed short name when present.
                var shortVendor = vendorName.IndexOf('[', StringComparison.Ordinal) is >= 0 and var open && vendorName.IndexOf(']', open) is > 0 and var close
                    ? vendorName[(open + 1)..close] : vendorName.Split(' ')[0].TrimEnd(',');
                if (shortVendor.StartsWith("AMD", StringComparison.Ordinal)) shortVendor = "AMD"; // "AMD/ATI"
                var model = device.IndexOf('[', StringComparison.Ordinal) is >= 0 and var o && device.IndexOf(']', o) is > 0 and var c ? device[(o + 1)..c] : device;
                return $"{shortVendor} {model}";
            }
        }
        return null;
    }

    private static (int? Vendor, int? Device) PciIds(string? pciId, string device)
    {
        // uevent PCI_ID=1002:150E, else the vendor and device files (0x1002).
        if (pciId?.Split(':') is [var v, var d] && int.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var vendor)
            && int.TryParse(d, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id)) return (vendor, id);
        return (Hex(LinuxSources.ReadText(Path.Combine(device, "vendor"))), Hex(LinuxSources.ReadText(Path.Combine(device, "device"))));

        static int? Hex(string? text) =>
            text is { Length: > 2 } t && t.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(t[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static string? DriverVersion(string device, string? driver)
    {
        // The module version where the driver has one (nvidia, out-of-tree builds); in-tree drivers follow the kernel.
        if (driver is null) return null;
        var module = Path.Combine(device, "driver", "module", "version");
        return LinuxSources.ReadText(module) is { Length: > 0 } version ? version : null;
    }

    private static string? DriverOf(string device)
    {
        try
        {
            var target = new DirectoryInfo(Path.Combine(device, "driver")).LinkTarget;
            return target is null ? null : Path.GetFileName(target.TrimEnd('/'));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    internal static Dictionary<string, string> Uevent(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (LinuxSources.ReadText(path) is not { } text) return result;
        foreach (var line in text.Split('\n'))
        {
            var equals = line.IndexOf('=', StringComparison.Ordinal);
            if (equals > 0) result[line[..equals].Trim()] = line[(equals + 1)..].Trim();
        }
        return result;
    }

    private static long? Number(string directory, string file) => LinuxSources.Number(LinuxSources.ReadText(Path.Combine(directory, file)));

    [GeneratedRegex(@"^card\d+$")]
    private static partial Regex CardName();

    [GeneratedRegex(@"^accel\d+$")]
    private static partial Regex AccelName();
}

/// <summary>
/// Per-client GPU engine times from <c>/proc/[pid]/fdinfo</c> (the kernel's DRM client usage stats): every open DRM file reports
/// <c>drm-pdev</c> (PCI address), <c>drm-client-id</c> and per engine <c>drm-engine-&lt;name&gt;: N ns</c> (with
/// <c>drm-engine-capacity-&lt;name&gt;</c> engines of that class) or, for xe, <c>drm-cycles-&lt;name&gt;</c> /
/// <c>drm-total-cycles-&lt;name&gt;</c>. Busy share per engine = Σ client time ÷ elapsed time ÷ capacity; the device's utilization is its
/// busiest engine (as Task Manager and intel_gpu_top). A client open in several processes (shared file) is counted once.
/// </summary>
internal sealed class DrmClients(string root)
{
    private static readonly TimeSpan RescanInterval = TimeSpan.FromSeconds(15);
    private Dictionary<(string Pdev, string Client, string Engine), (double Value, double Total)> previous = [];
    private long previousTimestamp;
    private readonly Dictionary<int, List<string>> drmFiles = [];
    private DateTime lastScan = DateTime.MinValue;

    /// <summary>True once two samples exist (rates need two).</summary>
    public bool HasRates { get; private set; }

    /// <summary>Busy share per engine type and PCI address, or null when /proc cannot be read.</summary>
    public Dictionary<string, List<GpuEngineMetrics>>? Sample(long timestamp)
    {
        var proc = Path.Combine(root, "proc");
        if (!Directory.Exists(proc)) return null;
        var current = new Dictionary<(string, string, string), (double, double)>();
        var capacities = new Dictionary<(string Pdev, string Engine), int>();
        try
        {
            var rescan = DateTime.UtcNow - lastScan > RescanInterval;
            var pids = new HashSet<int>();
            foreach (var dir in Directory.EnumerateDirectories(proc))
            {
                if (!int.TryParse(Path.GetFileName(dir), NumberStyles.None, CultureInfo.InvariantCulture, out var pid)) continue;
                pids.Add(pid);
                if (rescan || !drmFiles.ContainsKey(pid)) drmFiles[pid] = DrmDescriptors(dir);
                foreach (var fd in drmFiles[pid])
                    Parse(LinuxSources.ReadText(Path.Combine(dir, "fdinfo", fd)), current, capacities);
            }
            if (rescan) lastScan = DateTime.UtcNow;
            foreach (var gone in drmFiles.Keys.Where(p => !pids.Contains(p)).ToList()) drmFiles.Remove(gone);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        var result = Rates(previous, current, capacities, previousTimestamp == 0 ? 0 : Stopwatch.GetElapsedTime(previousTimestamp, timestamp).TotalSeconds);
        HasRates = previousTimestamp != 0;
        previous = current;
        previousTimestamp = timestamp;
        return result;
    }

    /// <summary>The fd numbers of a process that are DRM device files (/dev/dri/*).</summary>
    private static List<string> DrmDescriptors(string processDirectory)
    {
        var list = new List<string>();
        try
        {
            foreach (var fd in Directory.EnumerateFileSystemEntries(Path.Combine(processDirectory, "fd")))
            {
                string? target;
                try { target = new FileInfo(fd).LinkTarget; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                if (target is not null && target.StartsWith("/dev/dri/", StringComparison.Ordinal)) list.Add(Path.GetFileName(fd));
                // Test trees have no links: a plain "fd" entry whose fdinfo has drm keys is accepted by Parse.
                else if (target is null && File.Exists(Path.Combine(processDirectory, "fdinfo", Path.GetFileName(fd)))) list.Add(Path.GetFileName(fd));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
        return list;
    }

    internal static void Parse(string? text, Dictionary<(string, string, string), (double, double)> into, Dictionary<(string, string), int> capacities)
    {
        if (text is null || !text.Contains("drm-", StringComparison.Ordinal)) return;
        string? pdev = null, client = null;
        var engines = new Dictionary<string, (double Value, double Total)>(StringComparer.Ordinal);
        var caps = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var raw in text.Split('\n'))
        {
            var colon = raw.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0) continue;
            var key = raw[..colon].Trim();
            var value = raw[(colon + 1)..].Trim();
            if (key == "drm-pdev") pdev = ResourceProbe.PciAddress(value);
            else if (key == "drm-client-id") client = value;
            else if (key.StartsWith("drm-engine-capacity-", StringComparison.Ordinal)) caps[key[20..]] = (int)(LinuxSources.Number(value) ?? 1);
            else if (key.StartsWith("drm-engine-", StringComparison.Ordinal) && Nanoseconds(value) is { } ns) engines[key[11..]] = (ns, 0);
            else if (key.StartsWith("drm-total-cycles-", StringComparison.Ordinal) && LinuxSources.Number(value) is { } total)
                engines[key[17..]] = (engines.GetValueOrDefault(key[17..]).Value, total);
            else if (key.StartsWith("drm-cycles-", StringComparison.Ordinal) && LinuxSources.Number(value) is { } cycles)
                engines[key[11..]] = (cycles, engines.GetValueOrDefault(key[11..]).Total);
        }
        if (pdev is null || client is null) return;
        foreach (var (engine, reading) in engines) into[(pdev, client, engine)] = reading;
        foreach (var (engine, capacity) in caps) capacities[(pdev, engine)] = Math.Max(1, capacity);
    }

    /// <summary>
    /// Per device and engine type the busiest engine class: ns engines Σ Δtime ÷ elapsed ÷ capacity; xe Σ Δcycles ÷ Δtotal cycles.
    /// Clients that appeared since the previous sample have no delta and are skipped.
    /// </summary>
    internal static Dictionary<string, List<GpuEngineMetrics>> Rates(Dictionary<(string Pdev, string Client, string Engine), (double Value, double Total)> before,
        Dictionary<(string Pdev, string Client, string Engine), (double Value, double Total)> now, Dictionary<(string Pdev, string Engine), int> capacities, double seconds)
    {
        var busy = new Dictionary<(string Pdev, string Engine), (double Busy, double Total, bool Cycles)>();
        foreach (var (key, reading) in now)
        {
            var slot = (key.Pdev, key.Engine);
            if (!busy.ContainsKey(slot)) busy[slot] = (0, 0, reading.Total > 0);
            if (!before.TryGetValue(key, out var old) || reading.Value < old.Value) continue;
            var entry = busy[slot];
            entry.Busy += reading.Value - old.Value;
            entry.Total = Math.Max(entry.Total, reading.Total - old.Total);
            busy[slot] = entry;
        }
        var result = new Dictionary<string, List<GpuEngineMetrics>>(StringComparer.Ordinal);
        foreach (var ((pdev, engine), (value, total, cycles)) in busy)
        {
            double? percent = cycles
                ? total > 0 ? value / total * 100 : null
                : seconds > CounterRates.MinimumSeconds ? value / (seconds * 1e9) / capacities.GetValueOrDefault((pdev, engine), 1) * 100 : null;
            if (percent is null) continue;
            if (!result.TryGetValue(pdev, out var list)) result[pdev] = list = [];
            var type = EngineType(engine);
            var rounded = Math.Round(Math.Clamp(percent.Value, 0, 100), 1);
            var existing = list.FindIndex(e => e.Type == type);
            if (existing < 0) list.Add(new GpuEngineMetrics(type, rounded));
            else if (list[existing].Percent < rounded) list[existing] = new GpuEngineMetrics(type, rounded);
        }
        foreach (var list in result.Values) list.Sort((a, b) => WindowsGpu.TypeOrder(a.Type).CompareTo(WindowsGpu.TypeOrder(b.Type)));
        return result;
    }

    /// <summary>Kernel engine class names → the engine type codes of the Windows counters.</summary>
    internal static string EngineType(string engine) => engine.ToLowerInvariant() switch
    {
        "render" or "gfx" or "rcs" or "3d" => "3d",
        "compute" or "ccs" or "comp" => "compute",
        "copy" or "bcs" or "sdma" or "dma" or "blit" => "copy",
        "video" or "vcs" or "dec" or "vcn" or "jpeg" or "video-decode" => "video-decode",
        "enc" or "video-encode" or "venc" => "video-encode",
        _ => "other",
    };

    private static double? Nanoseconds(string value)
    {
        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return null;
        return parts.Length > 1 && parts[1] != "ns" ? null : number;
    }
}
