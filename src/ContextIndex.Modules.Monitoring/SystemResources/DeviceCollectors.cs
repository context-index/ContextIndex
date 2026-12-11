// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.RegularExpressions;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Network interface throughput, packets, errors and discards. Linux: <c>/proc/net/dev</c> plus sysfs (virtual interfaces,
/// link speed, state); Windows and macOS: the interface statistics of .NET (Windows <c>GetIfEntry2</c>, the counters Task
/// Manager shows; macOS <c>getifaddrs</c>/sysctl). The interface list is refreshed every 30 seconds, statistics every sample.
/// Loopback and tunnels are never shown; virtual adapters only when configured.
/// </summary>
internal sealed partial class NetworkCollector(SystemMonitorOptions options, string linuxRoot = "/")
{
    private static readonly TimeSpan ListRefresh = TimeSpan.FromSeconds(30);
    private readonly RateTracker<string> rates = new(StringComparer.Ordinal);
    private readonly Regex? excluded = Wildcards(options.ExcludedNetworkInterfaces);
    private NetworkInterface[] interfaces = [];
    private DateTime listedAt = DateTime.MinValue;

    public IReadOnlyList<NetworkInterfaceMetrics> Sample(long timestamp)
    {
        var result = new List<NetworkInterfaceMetrics>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        if (OperatingSystem.IsLinux() || linuxRoot != "/")
        {
            var text = LinuxSources.ReadText(Path.Combine(linuxRoot, "proc", "net", "dev"));
            if (text is null) return result;
            foreach (var stat in LinuxSources.ParseNetDev(text))
            {
                var kind = LinuxSources.InterfaceKind(linuxRoot, stat.Name);
                if (stat.Name == "lo" || (kind == "virtual" && !options.IncludeVirtualNetworkInterfaces) || Excluded(stat.Name, null)) continue;
                seen.Add(stat.Name);
                var r = rates.Update(stat.Name, [stat.RxBytes, stat.TxBytes, stat.RxPackets, stat.TxPackets, stat.RxErrors + stat.TxErrors, stat.RxDrops + stat.TxDrops], timestamp);
                result.Add(Metrics(stat.Name, null, kind, LinuxSources.InterfaceUp(linuxRoot, stat.Name), r, LinuxSources.LinkSpeedBits(linuxRoot, stat.Name)));
            }
        }
        else if (!OperatingSystem.IsLinux())
        {
            if (DateTime.UtcNow - listedAt > ListRefresh)
            {
                interfaces = NetworkInterface.GetAllNetworkInterfaces();
                listedAt = DateTime.UtcNow;
            }
            foreach (var nic in interfaces)
            {
                // Loopback, tunnels and NDIS filter layers ("Ethernet-QoS Packet Scheduler-0000": they repeat the traffic of their adapter) are never shown.
                if (nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel || FilterLayer().IsMatch(nic.Name)) continue;
                var kind = Kind(nic);
                if ((kind == "virtual" && !options.IncludeVirtualNetworkInterfaces) || Excluded(nic.Name, nic.Description)) continue;
                IPInterfaceStatistics statistics;
                OperationalStatus status;
                try
                {
                    status = nic.OperationalStatus;
                    // Down adapters (unplugged cable, disabled Wi-Fi Direct ports) carry no traffic; they are listed again when up.
                    if (status != OperationalStatus.Up) continue;
                    statistics = nic.GetIPStatistics();
                }
                catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException or InvalidOperationException)
                {
                    continue;
                }
                var key = nic.Id;
                seen.Add(key);
                ulong[] values;
                try
                {
                    values = Counters(statistics);
                }
                catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException)
                {
                    continue;
                }
                var r = rates.Update(key, values, timestamp);
                long? speed = Safe(() => nic.Speed) is > 0 and var s ? s : null;
                result.Add(Metrics(nic.Name, nic.Description != nic.Name ? nic.Description : null, kind, true, r, speed));
            }
        }
        rates.Retain(seen);
        return result;
    }

    /// <summary>Bytes in/out, packets in/out, errors and discards (macOS has no outgoing discard counter).</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("linux")]
    private static ulong[] Counters(IPInterfaceStatistics s)
    {
        var discards = s.IncomingPacketsDiscarded;
        if (!OperatingSystem.IsMacOS()) discards += s.OutgoingPacketsDiscarded;
        return
        [
            Unsigned(s.BytesReceived), Unsigned(s.BytesSent), Unsigned(s.UnicastPacketsReceived + s.NonUnicastPacketsReceived),
            Unsigned(s.UnicastPacketsSent + s.NonUnicastPacketsSent), Unsigned(s.IncomingPacketsWithErrors + s.OutgoingPacketsWithErrors), Unsigned(discards),
        ];

        static ulong Unsigned(long value) => value < 0 ? 0 : (ulong)value;
    }

    private static long Safe(Func<long> read)
    {
        try { return read(); }
        catch (PlatformNotSupportedException) { return 0; }
    }

    private static NetworkInterfaceMetrics Metrics(string name, string? description, string kind, bool up, double?[] r, long? speed) => new()
    {
        Name = name, Description = description, Kind = kind, Up = up,
        ReceiveBytesPerSecond = Round(r[0]), SendBytesPerSecond = Round(r[1]), ReceivePacketsPerSecond = Round(r[2], 1), SendPacketsPerSecond = Round(r[3], 1),
        ErrorsPerSecond = Round(r[4], 2), DiscardsPerSecond = Round(r[5], 2), LinkSpeedBitsPerSecond = speed,
    };

    private static double? Round(double? value, int digits = 0) => value is { } v ? Math.Round(v, digits) : null;

    private bool Excluded(string name, string? description) =>
        excluded is not null && (excluded.IsMatch(name) || (description is not null && excluded.IsMatch(description)));

    internal static string Kind(NetworkInterface nic)
    {
        if (VirtualAdapter().IsMatch(nic.Description) || VirtualAdapter().IsMatch(nic.Name)) return "virtual";
        return nic.NetworkInterfaceType switch
        {
            NetworkInterfaceType.Wireless80211 => "wifi",
            NetworkInterfaceType.Wwanpp or NetworkInterfaceType.Wwanpp2 => "cellular",
            NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx
                or NetworkInterfaceType.Ethernet3Megabit => "ethernet",
            _ => "other",
        };
    }

    /// <summary>"*" and "?" wildcards, case-insensitive, matched against the whole name.</summary>
    internal static Regex? Wildcards(IReadOnlyCollection<string>? patterns)
    {
        var parts = patterns?.Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => "^" + Regex.Escape(p.Trim()).Replace(@"\*", ".*", StringComparison.Ordinal).Replace(@"\?", ".", StringComparison.Ordinal) + "$").ToList();
        return parts is { Count: > 0 } ? new Regex(string.Join('|', parts), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)) : null;
    }

    // Hyper-V/WSL/Docker switches, hypervisor adapters, VPN/tunnel drivers, packet-capture loopback, Wi-Fi Direct ports and
    // macOS pseudo interfaces (AirDrop/AWDL, low-latency WLAN, bridges, utun).
    [GeneratedRegex(@"(?i)hyper-v|vethernet|virtual|vmware|virtualbox|vbox|wsl|docker|npcap|loopback|wintun|wireguard|tailscale|zerotier|tap-windows|openvpn|wi-fi direct|wan miniport|kernel debug|teredo|isatap|6to4|^(awdl|llw|utun|bridge|gif|stf|anpi|ap)\d")]
    private static partial Regex VirtualAdapter();

    [GeneratedRegex(@"-\d{4}$")]
    private static partial Regex FilterLayer();
}

/// <summary>
/// Mounted volumes with capacity and free space (refreshed every 10 seconds: capacity changes slowly and network drives can be
/// slow to answer). Windows: fixed and removable drives (network shares and optical drives are skipped); Linux and macOS:
/// mounts of real file systems (pseudo and in-memory file systems are skipped; bind mounts of the same file system are shown once).
/// </summary>
internal sealed class VolumeCollector
{
    private static readonly TimeSpan Refresh = TimeSpan.FromSeconds(10);
    private static readonly HashSet<string> PseudoFileSystems = new(StringComparer.OrdinalIgnoreCase)
    {
        "proc", "sysfs", "devtmpfs", "devpts", "tmpfs", "ramfs", "cgroup", "cgroup2", "securityfs", "pstore", "bpf", "debugfs", "tracefs", "configfs",
        "fusectl", "mqueue", "hugetlbfs", "autofs", "binfmt_misc", "nsfs", "efivarfs", "squashfs", "overlay", "aufs", "rpc_pipefs", "nfsd", "devfs",
        "fdescfs", "selinuxfs", "fuse.gvfsd-fuse", "fuse.portal", "fuse.lxcfs", "iso9660", "udf",
    };
    private IReadOnlyList<VolumeMetrics> volumes = [];
    private string dataVolume = "";
    private DateTime readAt = DateTime.MinValue;

    public (IReadOnlyList<VolumeMetrics> Volumes, VolumeMetrics? Data) Sample(string dataDirectory)
    {
        if (DateTime.UtcNow - readAt > Refresh || volumes.Count == 0)
        {
            readAt = DateTime.UtcNow;
            (volumes, dataVolume) = Read(dataDirectory);
        }
        return (volumes, volumes.FirstOrDefault(v => v.IsDataVolume));
    }

    private static (IReadOnlyList<VolumeMetrics>, string) Read(string dataDirectory)
    {
        var full = Path.GetFullPath(dataDirectory);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var candidates = new List<(DriveInfo Drive, long Total, long Free)>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (OperatingSystem.IsWindows() ? drive.DriveType is not (DriveType.Fixed or DriveType.Removable) : drive.DriveType is DriveType.Ram or DriveType.CDRom) continue;
                if (!OperatingSystem.IsWindows() && (PseudoFileSystems.Contains(drive.DriveFormat) || IsSystemMount(drive.RootDirectory.FullName))) continue;
                if (!drive.IsReady || drive.TotalSize <= 0) continue;
                candidates.Add((drive, drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
            }
        }
        // The data directory's volume: the longest mount point that contains it (also when it is a pseudo/overlay mount).
        var data = candidates.Where(c => full.StartsWith(c.Drive.RootDirectory.FullName, comparison)).OrderByDescending(c => c.Drive.RootDirectory.FullName.Length)
            .Select(c => c.Drive.RootDirectory.FullName).FirstOrDefault();
        if (data is null)
        {
            try
            {
                var root = DriveInfo.GetDrives().Where(d => full.StartsWith(d.RootDirectory.FullName, comparison) && d.IsReady)
                    .OrderByDescending(d => d.RootDirectory.FullName.Length).FirstOrDefault();
                if (root is not null && root.TotalSize > 0)
                {
                    candidates.Add((root, root.TotalSize, root.AvailableFreeSpace));
                    data = root.RootDirectory.FullName;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
        var list = candidates
            // Bind mounts of one file system (containers mount /etc/hosts etc. from the host disk) are shown once, as the shortest path or the data volume.
            .GroupBy(c => OperatingSystem.IsWindows() ? c.Drive.RootDirectory.FullName : $"{c.Drive.DriveFormat}|{c.Total}")
            .Select(g => g.OrderByDescending(c => c.Drive.RootDirectory.FullName == data).ThenBy(c => c.Drive.RootDirectory.FullName.Length).First())
            .Select(c => new VolumeMetrics
            {
                Name = c.Drive.RootDirectory.FullName, Label = SafeLabel(c.Drive), Format = SafeFormat(c.Drive), TotalBytes = c.Total, FreeBytes = c.Free,
                IsDataVolume = string.Equals(c.Drive.RootDirectory.FullName, data, comparison),
            })
            .OrderByDescending(v => v.IsDataVolume).ThenBy(v => v.Name, StringComparer.Ordinal).Take(32).ToList();
        return (list, data ?? "");
    }

    private static bool IsSystemMount(string path) =>
        path.StartsWith("/proc", StringComparison.Ordinal) || path.StartsWith("/sys", StringComparison.Ordinal) || path.StartsWith("/dev", StringComparison.Ordinal)
        || path.StartsWith("/run", StringComparison.Ordinal) || path.StartsWith("/snap/", StringComparison.Ordinal) || path.StartsWith("/etc/", StringComparison.Ordinal)
        || path.StartsWith("/System/Volumes/", StringComparison.Ordinal) && path != "/System/Volumes/Data";

    private static string? SafeLabel(DriveInfo drive)
    {
        try { return string.IsNullOrWhiteSpace(drive.VolumeLabel) || drive.VolumeLabel == drive.RootDirectory.FullName ? null : drive.VolumeLabel; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { return null; }
    }

    private static string? SafeFormat(DriveInfo drive)
    {
        try { return drive.DriveFormat; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }
}

/// <summary>Linux block device statistics (<c>/proc/diskstats</c>) as per-second rates per whole disk.</summary>
internal sealed class LinuxDiskCollector(string root = "/")
{
    private readonly Dictionary<string, (LinuxSources.DiskStat Stat, long Timestamp)> last = new(StringComparer.Ordinal);
    private HashSet<string>? sysBlock;
    private DateTime sysBlockAt = DateTime.MinValue;

    public (IReadOnlyList<DiskDeviceMetrics> Disks, bool Available) Sample(long timestamp, string? dataDisk)
    {
        var text = LinuxSources.ReadText(Path.Combine(root, "proc", "diskstats"));
        if (text is null) return ([], false);
        if (DateTime.UtcNow - sysBlockAt > TimeSpan.FromSeconds(60))
        {
            sysBlockAt = DateTime.UtcNow;
            var block = Path.Combine(root, "sys", "block");
            sysBlock = Directory.Exists(block) ? Directory.EnumerateFileSystemEntries(block).Select(Path.GetFileName).OfType<string>().ToHashSet(StringComparer.Ordinal) : null;
        }
        var result = new List<DiskDeviceMetrics>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var stat in LinuxSources.ParseDiskstats(text))
        {
            if (!LinuxSources.IsPhysicalDisk(stat.Name, sysBlock)) continue;
            seen.Add(stat.Name);
            if (last.TryGetValue(stat.Name, out var previous))
            {
                var seconds = (timestamp - previous.Timestamp) / (double)Stopwatch.Frequency;
                if (seconds >= CounterRates.MinimumSeconds)
                    result.Add(LinuxSources.DiskRates(previous.Stat, stat, seconds) with { HoldsDataDirectory = stat.Name == dataDisk });
            }
            else
            {
                result.Add(new DiskDeviceMetrics { Name = stat.Name, HoldsDataDirectory = stat.Name == dataDisk });
            }
            last[stat.Name] = (stat, timestamp);
        }
        foreach (var gone in last.Keys.Where(k => !seen.Contains(k)).ToList()) last.Remove(gone);
        return (result, true);
    }
}
