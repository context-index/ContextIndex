// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Parsers for the Linux kernel interfaces the probe reads (procfs, sysfs, cgroup files). Pure functions over text or over a
/// directory tree below <c>root</c> (default <c>/</c>), so they are tested with fixture files on any platform.
/// </summary>
internal static partial class LinuxSources
{
    // ---------------------------------------------------------------- /proc/stat

    /// <summary>Cumulative CPU time of one line of /proc/stat in clock ticks (USER_HZ).</summary>
    internal readonly record struct CpuTicks(ulong User, ulong Nice, ulong System, ulong Idle, ulong IoWait, ulong Irq, ulong SoftIrq, ulong Steal)
    {
        /// <summary>All time except guest time (guest is already part of user and nice).</summary>
        public ulong Total => User + Nice + System + Idle + IoWait + Irq + SoftIrq + Steal;

        /// <summary>Busy time: everything but idle and iowait (a CPU waiting for I/O is idle and could run other work).</summary>
        public ulong Busy => Total - Idle - IoWait;
    }

    /// <summary>The aggregate <c>cpu</c> line and the per-processor <c>cpuN</c> lines (offline processors are absent).</summary>
    internal static (CpuTicks? Total, IReadOnlyList<(int Index, CpuTicks Ticks)> Cores) ParseProcStat(string text)
    {
        CpuTicks? total = null;
        var cores = new List<(int, CpuTicks)>();
        foreach (var line in text.Split('\n'))
        {
            if (!line.StartsWith("cpu", StringComparison.Ordinal)) continue;
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 5) continue;
            var values = new ulong[8];
            for (var i = 0; i < 8 && i + 1 < fields.Length; i++)
                if (!ulong.TryParse(fields[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i])) values[i] = 0;
            var ticks = new CpuTicks(values[0], values[1], values[2], values[3], values[4], values[5], values[6], values[7]);
            if (fields[0] == "cpu") total = ticks;
            else if (int.TryParse(fields[0].AsSpan(3), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)) cores.Add((index, ticks));
        }
        return (total, cores);
    }

    /// <summary>CPU shares (percent of all time) between two readings: busy, user (+nice), system, irq (+softirq), iowait, steal.</summary>
    internal static (double Busy, double User, double System, double Interrupt, double IoWait, double Steal)? Shares(CpuTicks previous, CpuTicks current)
    {
        if (current.Total <= previous.Total) return null;
        double span = current.Total - previous.Total;
        double Share(ulong now, ulong before) => Math.Round(Math.Clamp(100.0 * (now >= before ? now - before : 0) / span, 0, 100), 1);
        return (Share(current.Busy, previous.Busy), Share(current.User + current.Nice, previous.User + previous.Nice), Share(current.System, previous.System),
            Share(current.Irq + current.SoftIrq, previous.Irq + previous.SoftIrq), Share(current.IoWait, previous.IoWait), Share(current.Steal, previous.Steal));
    }

    // ---------------------------------------------------------------- /proc/meminfo

    /// <summary>Fields of /proc/meminfo in bytes (values given in kB are converted; unit-less values such as HugePages_Total stay counts).</summary>
    internal static Dictionary<string, long> ParseMeminfo(string text)
    {
        var values = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var line in text.Split('\n'))
        {
            var separator = line.IndexOf(':');
            if (separator <= 0) continue;
            // Lines may end with "\r\n" (fixtures checked out on Windows); /proc itself uses "\n".
            var parts = line[(separator + 1)..].Split([' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || !long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)) continue;
            values[line[..separator].Trim()] = parts.Length > 1 && parts[1].Equals("kB", StringComparison.OrdinalIgnoreCase) ? value * 1024 : value;
        }
        return values;
    }

    /// <summary>Host memory from /proc/meminfo (used = total − available, cache as <c>free</c> reports buff/cache).</summary>
    internal static MemoryMetrics MemoryFrom(Dictionary<string, long> meminfo)
    {
        long? Get(string key) => meminfo.TryGetValue(key, out var value) ? value : null;
        var total = Get("MemTotal");
        var free = Get("MemFree");
        // MemAvailable exists since Linux 3.14; older kernels: free + buffers + page cache.
        var available = Get("MemAvailable") ?? (free + (Get("Buffers") ?? 0) + (Get("Cached") ?? 0));
        var cached = Get("Cached") is { } pageCache ? pageCache + (Get("Buffers") ?? 0) + (Get("SReclaimable") ?? 0) : (long?)null;
        var swapTotal = Get("SwapTotal");
        return new MemoryMetrics
        {
            HostTotalBytes = total, HostAvailableBytes = total is { } t && available is { } a ? Math.Min(t, a) : available, HostFreeBytes = free,
            HostCachedBytes = cached, CommittedBytes = Get("Committed_AS"), CommitLimitBytes = Get("CommitLimit"),
            SwapTotalBytes = swapTotal, SwapUsedBytes = swapTotal is { } st && Get("SwapFree") is { } sf ? Math.Max(0, st - sf) : null,
        };
    }

    // ---------------------------------------------------------------- /proc/diskstats

    /// <summary>One line of /proc/diskstats (cumulative since boot; sectors are always 512 bytes).</summary>
    internal readonly record struct DiskStat(string Name, ulong Reads, ulong SectorsRead, ulong ReadMs, ulong Writes, ulong SectorsWritten, ulong WriteMs,
        ulong InFlight, ulong IoMs, ulong WeightedMs);

    internal static List<DiskStat> ParseDiskstats(string text)
    {
        var list = new List<DiskStat>();
        foreach (var line in text.Split('\n'))
        {
            var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            // major minor name + at least 11 statistics (kernel 4.18+ adds discard and flush fields, which are ignored).
            if (f.Length < 14) continue;
            var v = new ulong[11];
            var ok = true;
            for (var i = 0; i < 11; i++) ok &= ulong.TryParse(f[i + 3], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]);
            if (!ok) continue;
            // reads, reads merged, sectors read, ms reading, writes, writes merged, sectors written, ms writing, in flight, ms doing I/O, weighted ms.
            list.Add(new DiskStat(f[2], v[0], v[2], v[3], v[4], v[6], v[7], v[8], v[9], v[10]));
        }
        return list;
    }

    /// <summary>
    /// Whole disks worth showing: devices with a /sys/block entry (partitions have none) except loop, ram, zram, floppy and optical
    /// devices. Without sysfs (tests, unusual setups) the kernel naming of common whole disks decides.
    /// </summary>
    internal static bool IsPhysicalDisk(string name, IReadOnlySet<string>? sysBlock)
    {
        if (IgnoredBlockDevice().IsMatch(name)) return false;
        return sysBlock is { Count: > 0 } ? sysBlock.Contains(name) : WholeDisk().IsMatch(name);
    }

    /// <summary>Per-second values of a disk between two readings.</summary>
    internal static DiskDeviceMetrics DiskRates(DiskStat previous, DiskStat current, double seconds)
    {
        double? Rate(ulong before, ulong now) => CounterRates.PerSecond(before, now, seconds);
        var ms = seconds * 1000;
        var ios = CounterRates.Delta(previous.Reads + previous.Writes, current.Reads + current.Writes);
        var ioTime = CounterRates.Delta(previous.ReadMs + previous.WriteMs, current.ReadMs + current.WriteMs);
        return new DiskDeviceMetrics
        {
            Name = current.Name,
            ReadBytesPerSecond = Rate(previous.SectorsRead, current.SectorsRead) * 512,
            WriteBytesPerSecond = Rate(previous.SectorsWritten, current.SectorsWritten) * 512,
            ReadsPerSecond = Rate(previous.Reads, current.Reads), WritesPerSecond = Rate(previous.Writes, current.Writes),
            ActivePercent = CounterRates.Delta(previous.IoMs, current.IoMs) is { } busy && ms > 0 ? Math.Round(Math.Clamp(100.0 * busy / ms, 0, 100), 1) : null,
            QueueLength = CounterRates.Delta(previous.WeightedMs, current.WeightedMs) is { } weighted && ms > 0 ? Math.Round(weighted / ms, 2) : null,
            LatencyMilliseconds = ios is > 0 && ioTime is { } t ? Math.Round(t / (double)ios.Value, 2) : ios == 0 ? 0 : null,
        };
    }

    /// <summary>
    /// The whole disk holding <paramref name="path"/>: the mount with the longest matching mount point in
    /// <c>/proc/self/mountinfo</c> gives the device number, <c>/sys/dev/block/MAJ:MIN</c> the device (its parent for a partition).
    /// Null for network, overlay or device-mapper setups that cannot be resolved.
    /// </summary>
    internal static string? DiskOfPath(string root, string path)
    {
        var mountinfo = ReadText(Path.Combine(root, "proc", "self", "mountinfo"));
        if (mountinfo is null) return null;
        string? device = null;
        var best = -1;
        foreach (var line in mountinfo.Split('\n'))
        {
            // id parent MAJ:MIN root mount-point options ... - fstype source
            var f = line.Split(' ');
            if (f.Length < 5) continue;
            var mount = f[4].Replace("\\040", " ", StringComparison.Ordinal);
            var inside = path == mount || path.StartsWith(mount.EndsWith('/') ? mount : mount + "/", StringComparison.Ordinal);
            if (inside && mount.Length > best)
            {
                best = mount.Length;
                device = f[2];
            }
        }
        if (device is null) return null;
        var sys = Path.Combine(root, "sys", "dev", "block", device);
        try
        {
            var target = new DirectoryInfo(sys).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? sys;
            if (!Directory.Exists(target)) return null;
            var name = Path.GetFileName(target);
            return File.Exists(Path.Combine(target, "partition")) ? Path.GetFileName(Path.GetDirectoryName(target)) : name;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // ---------------------------------------------------------------- /proc/net/dev

    internal readonly record struct NetDevStat(string Name, ulong RxBytes, ulong RxPackets, ulong RxErrors, ulong RxDrops, ulong TxBytes, ulong TxPackets,
        ulong TxErrors, ulong TxDrops);

    internal static List<NetDevStat> ParseNetDev(string text)
    {
        var list = new List<NetDevStat>();
        foreach (var line in text.Split('\n'))
        {
            var separator = line.IndexOf(':');
            if (separator <= 0) continue;
            var name = line[..separator].Trim();
            var f = line[(separator + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (name.Length == 0 || f.Length < 16) continue;
            var v = new ulong[16];
            var ok = true;
            for (var i = 0; i < 16; i++) ok &= ulong.TryParse(f[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out v[i]);
            // Receive: bytes packets errs drop fifo frame compressed multicast; transmit: bytes packets errs drop fifo colls carrier compressed.
            if (ok) list.Add(new NetDevStat(name, v[0], v[1], v[2], v[3], v[8], v[9], v[10], v[11]));
        }
        return list;
    }

    /// <summary>Virtual interfaces live under /sys/devices/virtual/net (bridges, veth, docker0, tun/tap, wireguard, loopback).</summary>
    internal static bool IsVirtualInterface(string root, string name) =>
        name == "lo" || Directory.Exists(Path.Combine(root, "sys", "devices", "virtual", "net", name));

    internal static string InterfaceKind(string root, string name)
    {
        if (IsVirtualInterface(root, name)) return "virtual";
        if (Directory.Exists(Path.Combine(root, "sys", "class", "net", name, "wireless"))) return "wifi";
        return ReadText(Path.Combine(root, "sys", "class", "net", name, "type")) == "1" ? "ethernet" : "other";
    }

    /// <summary>Link speed (sysfs reports Mbit/s, −1 or an error when unknown).</summary>
    internal static long? LinkSpeedBits(string root, string name) =>
        Number(ReadText(Path.Combine(root, "sys", "class", "net", name, "speed"))) is > 0 and var mbit ? mbit * 1_000_000 : null;

    internal static bool InterfaceUp(string root, string name) =>
        ReadText(Path.Combine(root, "sys", "class", "net", name, "operstate")) is not ("down" or "lowerlayerdown" or "notpresent");

    // ---------------------------------------------------------------- load, uptime, processes

    /// <summary>/proc/loadavg: "0.52 0.58 0.59 2/1024 12345" → load averages and the number of scheduling entities (threads).</summary>
    internal static (double One, double Five, double Fifteen, int? Threads)? ParseLoadAvg(string text)
    {
        var f = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (f.Length < 3 || !double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var one)
            || !double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var five)
            || !double.TryParse(f[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var fifteen)) return null;
        int? threads = f.Length > 3 && f[3].Split('/') is [_, var all] && int.TryParse(all, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : null;
        return (one, five, fifteen, threads);
    }

    /// <summary>/proc/uptime: "12345.67 54321.00" → seconds since boot.</summary>
    internal static double? ParseUptime(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var first, ..] && double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
            ? seconds : null;

    /// <summary>Processes visible in /proc (numeric directories; inside a container only the container's processes).</summary>
    internal static int CountProcesses(string root)
    {
        var count = 0;
        foreach (var directory in Directory.EnumerateDirectories(Path.Combine(root, "proc")))
        {
            var name = Path.GetFileName(directory.AsSpan());
            if (name.Length > 0 && char.IsAsciiDigit(name[0]) && int.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) count++;
        }
        return count;
    }

    // ---------------------------------------------------------------- CPU frequency (cpufreq)

    /// <summary>Current clock per logical processor in MHz (scaling_cur_freq, kHz in sysfs), null where cpufreq is absent.</summary>
    internal static double? CoreFrequencyMhz(string root, int index) =>
        Number(ReadText(Path.Combine(root, "sys", "devices", "system", "cpu", "cpu" + index.ToString(CultureInfo.InvariantCulture), "cpufreq", "scaling_cur_freq"))) is > 0 and var khz
            ? Math.Round(khz / 1000.0) : null;

    /// <summary>Base (base_frequency, intel_pstate/amd-pstate) and maximum (cpuinfo_max_freq) clock of processor 0 in MHz.</summary>
    internal static (double? Base, double? Max) FrequencyLimits(string root)
    {
        var cpufreq = Path.Combine(root, "sys", "devices", "system", "cpu", "cpu0", "cpufreq");
        double? Mhz(string file) => Number(ReadText(Path.Combine(cpufreq, file))) is > 0 and var khz ? Math.Round(khz / 1000.0) : null;
        return (Mhz("base_frequency"), Mhz("cpuinfo_max_freq"));
    }

    // ---------------------------------------------------------------- temperatures (hwmon, thermal zones)

    /// <summary>
    /// hwmon temperature inputs (<c>/sys/class/hwmon/hwmon*/temp*_input</c>, millidegrees Celsius) with the chip name and the
    /// channel label; <c>temp*_crit</c> or <c>temp*_max</c> as the critical value. GPU chips (amdgpu, nouveau, i915/xe) are
    /// skipped: their temperature is shown on the GPU.
    /// </summary>
    internal static List<TemperatureMetrics> ReadHwmon(string root)
    {
        var list = new List<TemperatureMetrics>();
        var hwmon = Path.Combine(root, "sys", "class", "hwmon");
        if (!Directory.Exists(hwmon)) return list;
        foreach (var chip in Directory.EnumerateDirectories(hwmon).Order(StringComparer.Ordinal))
        {
            var chipName = ReadText(Path.Combine(chip, "name")) ?? Path.GetFileName(chip);
            if (chipName is "amdgpu" or "nouveau" or "i915" or "xe" or "radeon") continue;
            foreach (var input in Directory.EnumerateFiles(chip, "temp*_input").Order(StringComparer.Ordinal))
            {
                if (Number(ReadText(input)) is not { } milli) continue;
                var celsius = milli / 1000.0;
                // Disconnected channels report nonsense (−273 °C, 0, 127/255 °C); keep the physically plausible range.
                if (celsius is <= -40 or >= 150) continue;
                var prefix = Path.GetFileName(input)[..^"_input".Length];
                var label = ReadText(Path.Combine(chip, prefix + "_label"));
                var critical = Number(ReadText(Path.Combine(chip, prefix + "_crit"))) ?? Number(ReadText(Path.Combine(chip, prefix + "_max")));
                list.Add(new TemperatureMetrics
                {
                    Name = label is null ? $"{chipName} {prefix}" : $"{chipName} {label}", Source = "hwmon", Celsius = Math.Round(celsius, 1),
                    CriticalCelsius = critical is > 0 and < 200_000 ? Math.Round(critical.Value / 1000.0, 1) : null,
                });
            }
        }
        return list;
    }

    /// <summary>Thermal zones (<c>/sys/class/thermal/thermal_zone*/temp</c>, millidegrees), used when no hwmon sensor answers.</summary>
    internal static List<TemperatureMetrics> ReadThermalZones(string root)
    {
        var list = new List<TemperatureMetrics>();
        var thermal = Path.Combine(root, "sys", "class", "thermal");
        if (!Directory.Exists(thermal)) return list;
        foreach (var zone in Directory.EnumerateDirectories(thermal, "thermal_zone*").Order(StringComparer.Ordinal))
        {
            if (Number(ReadText(Path.Combine(zone, "temp"))) is not { } milli || milli / 1000.0 is <= -40 or >= 150) continue;
            list.Add(new TemperatureMetrics { Name = ReadText(Path.Combine(zone, "type")) ?? Path.GetFileName(zone), Source = "thermal", Celsius = Math.Round(milli / 1000.0, 1) });
        }
        return list;
    }

    // ---------------------------------------------------------------- cgroups

    /// <summary>Raw control group readings; CPU usage is cumulative (microseconds) and turned into cores by the probe.</summary>
    internal sealed record CgroupReading(int Version, double? CpuLimitCores, ulong? CpuUsageMicroseconds, long? MemoryLimitBytes, long? MemoryUsageBytes,
        long? PidsCurrent, long? PidsLimit);

    /// <summary>
    /// The control group of this process: cgroup v2 (unified, <c>cgroup.controllers</c> present) at the path from
    /// <c>/proc/self/cgroup</c> ("0::/path", the root inside a container with its own cgroup namespace), else cgroup v1
    /// controllers (cpu, cpuacct, memory, pids). Null without a cgroup file system.
    /// </summary>
    internal static CgroupReading? ReadCgroup(string root)
    {
        var cgroupRoot = Path.Combine(root, "sys", "fs", "cgroup");
        if (File.Exists(Path.Combine(cgroupRoot, "cgroup.controllers")))
        {
            var self = ReadText(Path.Combine(root, "proc", "self", "cgroup"))?.Split('\n').FirstOrDefault(l => l.StartsWith("0::", StringComparison.Ordinal))?[3..].Trim('/');
            var directory = string.IsNullOrEmpty(self) ? cgroupRoot : Path.Combine(cgroupRoot, self);
            if (!Directory.Exists(directory)) directory = cgroupRoot;
            double? cpu = null;
            if (ReadText(Path.Combine(directory, "cpu.max"))?.Split(' ') is [var quota, var period] && quota != "max"
                && double.TryParse(quota, CultureInfo.InvariantCulture, out var q) && double.TryParse(period, CultureInfo.InvariantCulture, out var p) && p > 0)
                cpu = Math.Round(q / p, 2);
            ulong? usage = null;
            foreach (var line in (ReadText(Path.Combine(directory, "cpu.stat")) ?? "").Split('\n'))
                if (line.StartsWith("usage_usec ", StringComparison.Ordinal) && ulong.TryParse(line[11..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var us))
                    usage = us;
            return new CgroupReading(2, cpu, usage, Limit(ReadText(Path.Combine(directory, "memory.max"))), Number(ReadText(Path.Combine(directory, "memory.current"))),
                Number(ReadText(Path.Combine(directory, "pids.current"))), Limit(ReadText(Path.Combine(directory, "pids.max"))));
        }
        if (Directory.Exists(Path.Combine(cgroupRoot, "memory")) || Directory.Exists(Path.Combine(cgroupRoot, "cpu")) || Directory.Exists(Path.Combine(cgroupRoot, "cpuacct")))
        {
            double? cpu = null;
            var cpuDirectory = Directory.Exists(Path.Combine(cgroupRoot, "cpu")) ? Path.Combine(cgroupRoot, "cpu") : Path.Combine(cgroupRoot, "cpu,cpuacct");
            if (Number(ReadText(Path.Combine(cpuDirectory, "cpu.cfs_quota_us"))) is > 0 and var quota && Number(ReadText(Path.Combine(cpuDirectory, "cpu.cfs_period_us"))) is > 0 and var period)
                cpu = Math.Round((double)quota / period, 2);
            var acct = new[] { "cpuacct", "cpu,cpuacct", "cpu" }.Select(d => Path.Combine(cgroupRoot, d, "cpuacct.usage")).FirstOrDefault(File.Exists);
            ulong? usage = acct is not null && ulong.TryParse(ReadText(acct), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ns) ? ns / 1000 : null;
            return new CgroupReading(1, cpu, usage, Limit(ReadText(Path.Combine(cgroupRoot, "memory", "memory.limit_in_bytes"))),
                Number(ReadText(Path.Combine(cgroupRoot, "memory", "memory.usage_in_bytes"))), Number(ReadText(Path.Combine(cgroupRoot, "pids", "pids.current"))),
                Limit(ReadText(Path.Combine(cgroupRoot, "pids", "pids.max"))));
        }
        return null;

        // "max" means unlimited; values close to long.MaxValue (page-aligned) mean "no limit" in cgroup v1.
        static long? Limit(string? text) => text is null or "max" ? null : Number(text) is { } value && value < long.MaxValue / 2 ? value : null;
    }

    /// <summary>Docker, Podman, containerd and Kubernetes markers.</summary>
    internal static bool InContainer(string root) =>
        File.Exists(Path.Combine(root, ".dockerenv")) || File.Exists(Path.Combine(root, "run", ".containerenv"))
        || string.Equals(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"), "true", StringComparison.OrdinalIgnoreCase)
        || (ReadText(Path.Combine(root, "proc", "1", "cgroup")) is { } cgroup && ContainerCgroup().IsMatch(cgroup));

    // ---------------------------------------------------------------- helpers

    internal static long? Number(string? text) =>
        text is not null && long.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    internal static string? ReadText(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path).Trim() : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    [GeneratedRegex(@"^(loop\d+|ram\d+|zram\d+|fd\d+|sr\d+|nbd\d+)$")]
    private static partial Regex IgnoredBlockDevice();

    [GeneratedRegex(@"^(sd[a-z]+|hd[a-z]+|vd[a-z]+|xvd[a-z]+|nvme\d+n\d+|mmcblk\d+|dm-\d+|md\d+)$")]
    private static partial Regex WholeDisk();

    [GeneratedRegex("docker|kubepods|containerd|libpod|lxc")]
    private static partial Regex ContainerCgroup();
}
