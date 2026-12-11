// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>Parsers of the Linux kernel interfaces, fed with fixture text / fixture directory trees (run on every platform).</summary>
public sealed class LinuxSourcesTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-linux-fixture-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private void WriteFile(string relative, string content)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private const string ProcStatBefore = """
        cpu  10000 500 3000 80000 1000 200 300 50 0 0
        cpu0 5000 250 1500 40000 500 100 150 25 0 0
        cpu1 5000 250 1500 40000 500 100 150 25 0 0
        intr 123456 0 0
        ctxt 987654
        btime 1700000000
        processes 4242
        procs_running 2
        procs_blocked 0
        """;

    private const string ProcStatAfter = """
        cpu  10600 500 3200 80900 1100 250 350 100 0 0
        cpu0 5550 250 1600 40100 550 125 175 50 0 0
        cpu1 5050 250 1600 40800 550 125 175 50 0 0
        """;

    [Fact]
    public void Proc_stat_gives_total_and_per_core_shares()
    {
        var (before, beforeCores) = LinuxSources.ParseProcStat(ProcStatBefore);
        var (after, afterCores) = LinuxSources.ParseProcStat(ProcStatAfter);
        Assert.NotNull(before);
        Assert.Equal([0, 1], beforeCores.Select(c => c.Index));
        Assert.Equal(10000UL, before!.Value.User);
        Assert.Equal(50UL, before.Value.Steal);

        // Δ: user 600, system 200, idle 900, iowait 100, irq 50, softirq 50, steal 50 → total 1950, busy 950.
        var shares = LinuxSources.Shares(before.Value, after!.Value)!.Value;
        Assert.Equal(Math.Round(100.0 * 950 / 1950, 1), shares.Busy);
        Assert.Equal(Math.Round(100.0 * 600 / 1950, 1), shares.User);
        Assert.Equal(Math.Round(100.0 * 200 / 1950, 1), shares.System);
        Assert.Equal(Math.Round(100.0 * 100 / 1950, 1), shares.Interrupt);
        Assert.Equal(Math.Round(100.0 * 100 / 1950, 1), shares.IoWait);
        Assert.Equal(Math.Round(100.0 * 50 / 1950, 1), shares.Steal);

        // cpu0: Δ busy 550+100+25+25+25 = 725 of 725+100+50 = 875; cpu1: busy 225 of 225+800+50 = 1075.
        Assert.Equal(Math.Round(100.0 * 725 / 875, 1), LinuxSources.Shares(beforeCores[0].Ticks, afterCores[0].Ticks)!.Value.Busy);
        Assert.Equal(Math.Round(100.0 * 225 / 1075, 1), LinuxSources.Shares(beforeCores[1].Ticks, afterCores[1].Ticks)!.Value.Busy);
        // No time passed: no share instead of a division by zero.
        Assert.Null(LinuxSources.Shares(before.Value, before.Value));
    }

    [Fact]
    public void Meminfo_gives_available_cache_commit_and_swap()
    {
        const string meminfo = """
            MemTotal:       16303428 kB
            MemFree:         1204560 kB
            MemAvailable:    9876544 kB
            Buffers:          402312 kB
            Cached:          7654320 kB
            SwapCached:        12000 kB
            Shmem:            321000 kB
            SReclaimable:     512000 kB
            SwapTotal:       2097148 kB
            SwapFree:        1048574 kB
            CommitLimit:    10248860 kB
            Committed_AS:   12345678 kB
            HugePages_Total:       0
            """;
        var values = LinuxSources.ParseMeminfo(meminfo);
        Assert.Equal(16303428L * 1024, values["MemTotal"]);
        Assert.Equal(0L, values["HugePages_Total"]);
        var memory = LinuxSources.MemoryFrom(values);
        Assert.Equal(16303428L * 1024, memory.HostTotalBytes);
        Assert.Equal(9876544L * 1024, memory.HostAvailableBytes);
        Assert.Equal((16303428L - 9876544) * 1024, memory.HostUsedBytes);
        Assert.Equal(1204560L * 1024, memory.HostFreeBytes);
        // buff/cache as `free` reports it: buffers + page cache + reclaimable slab.
        Assert.Equal((402312L + 7654320 + 512000) * 1024, memory.HostCachedBytes);
        Assert.Equal((9876544L - 1204560) * 1024, memory.HostReclaimableBytes);
        Assert.Equal(12345678L * 1024, memory.CommittedBytes);
        Assert.Equal(10248860L * 1024, memory.CommitLimitBytes);
        Assert.Equal(2097148L * 1024, memory.SwapTotalBytes);
        Assert.Equal((2097148L - 1048574) * 1024, memory.SwapUsedBytes);
        Assert.Equal(50.0, memory.SwapUsedPercent);
    }

    [Fact]
    public void Meminfo_of_old_kernels_without_mem_available_falls_back_to_free_plus_cache()
    {
        var memory = LinuxSources.MemoryFrom(LinuxSources.ParseMeminfo("MemTotal: 1000 kB\nMemFree: 100 kB\nBuffers: 50 kB\nCached: 250 kB\n"));
        Assert.Equal(400L * 1024, memory.HostAvailableBytes);
        Assert.Null(memory.SwapTotalBytes);
    }

    [Fact]
    public void Diskstats_rates_cover_throughput_iops_utilization_queue_and_latency()
    {
        const string before = """
             259       0 nvme0n1 1000 10 200000 500 2000 20 400000 1500 0 1800 2100 0 0 0 0
             259       1 nvme0n1p1 900 10 180000 450 1900 20 380000 1400 0 1700 1900
               7       0 loop0 50 0 400 10 0 0 0 0 0 10 10
               8       0 sda 10 0 80 5 0 0 0 0 0 5 5
            """;
        const string after = """
             259       0 nvme0n1 1100 10 220000 600 2300 20 460000 1800 1 2300 2900 0 0 0 0
             259       1 nvme0n1p1 1000 10 200000 550 2200 20 440000 1700 1 2200 2700
               7       0 loop0 50 0 400 10 0 0 0 0 0 10 10
            """;
        var first = LinuxSources.ParseDiskstats(before);
        Assert.Equal(["nvme0n1", "nvme0n1p1", "loop0", "sda"], first.Select(d => d.Name));
        var sysBlock = new HashSet<string>(StringComparer.Ordinal) { "nvme0n1", "loop0", "sda" };
        Assert.True(LinuxSources.IsPhysicalDisk("nvme0n1", sysBlock));
        Assert.False(LinuxSources.IsPhysicalDisk("nvme0n1p1", sysBlock));
        Assert.False(LinuxSources.IsPhysicalDisk("loop0", sysBlock));
        // Without sysfs the kernel naming decides.
        Assert.True(LinuxSources.IsPhysicalDisk("sdb", null));
        Assert.False(LinuxSources.IsPhysicalDisk("sdb1", null));

        var disk = LinuxSources.DiskRates(first[0], LinuxSources.ParseDiskstats(after)[0], seconds: 1.0);
        Assert.Equal(20000 * 512.0, disk.ReadBytesPerSecond);
        Assert.Equal(60000 * 512.0, disk.WriteBytesPerSecond);
        Assert.Equal(100, disk.ReadsPerSecond);
        Assert.Equal(300, disk.WritesPerSecond);
        // io_ticks +500 ms of 1000 ms; weighted time +800 ms → queue 0.8; (100 + 300) ms over 400 requests → 1 ms.
        Assert.Equal(50, disk.ActivePercent);
        Assert.Equal(0.8, disk.QueueLength);
        Assert.Equal(1, disk.LatencyMilliseconds);
    }

    [Fact]
    public void Net_dev_rates_skip_virtual_interfaces_and_survive_counter_resets()
    {
        const string header = """
            Inter-|   Receive                                                |  Transmit
             face |bytes    packets errs drop fifo frame compressed multicast|bytes    packets errs colls carrier compressed

            """;
        var first = LinuxSources.ParseNetDev(header + """
                lo: 1000 10 0 0 0 0 0 0 1000 10 0 0 0 0 0 0
              eth0: 5000000 4000 1 2 0 0 0 10 3000000 2500 0 1 0 0 0 0
            docker0: 100 1 0 0 0 0 0 0 100 1 0 0 0 0 0 0
            """);
        Assert.Equal(["lo", "eth0", "docker0"], first.Select(n => n.Name));
        Assert.Equal(5000000UL, first[1].RxBytes);
        Assert.Equal(2UL, first[1].RxDrops);
        Assert.Equal(1UL, first[1].TxDrops);

        WriteFile("proc/net/dev", header + "  eth0: 5000000 4000 1 2 0 0 0 10 3000000 2500 0 1 0 0 0 0\n  lo: 1 1 0 0 0 0 0 0 1 1 0 0 0 0 0 0\ndocker0: 100 1 0 0 0 0 0 0 100 1 0 0 0 0 0 0\n");
        Directory.CreateDirectory(Path.Combine(root, "sys", "devices", "virtual", "net", "docker0"));
        WriteFile("sys/class/net/eth0/type", "1");
        WriteFile("sys/class/net/eth0/speed", "1000");
        WriteFile("sys/class/net/eth0/operstate", "up");
        Assert.Equal("virtual", LinuxSources.InterfaceKind(root, "docker0"));
        Assert.Equal("ethernet", LinuxSources.InterfaceKind(root, "eth0"));
        Assert.Equal(1_000_000_000L, LinuxSources.LinkSpeedBits(root, "eth0"));

        var collector = new NetworkCollector(new SystemMonitorOptions(), root);
        var start = Stopwatch.GetTimestamp();
        var initial = collector.Sample(start);
        Assert.Equal(["eth0"], initial.Select(n => n.Name));
        Assert.Null(initial[0].ReceiveBytesPerSecond);

        WriteFile("proc/net/dev", header + "  eth0: 5250000 4200 3 2 0 0 0 10 3100000 2600 0 1 0 0 0 0\n");
        var second = collector.Sample(start + 2 * Stopwatch.Frequency);
        Assert.Equal(125000, second[0].ReceiveBytesPerSecond);
        Assert.Equal(50000, second[0].SendBytesPerSecond);
        Assert.Equal(100, second[0].ReceivePacketsPerSecond);
        Assert.Equal(1, second[0].ErrorsPerSecond);

        // The driver was reloaded: counters restart near zero. No negative or gigantic spike, just no rate for this interval.
        WriteFile("proc/net/dev", header + "  eth0: 1000 10 0 0 0 0 0 0 500 5 0 0 0 0 0 0\n");
        var reset = collector.Sample(start + 3 * Stopwatch.Frequency);
        Assert.Null(reset[0].ReceiveBytesPerSecond);

        // The interface disappears and comes back: it starts again without a rate.
        WriteFile("proc/net/dev", header);
        Assert.Empty(collector.Sample(start + 4 * Stopwatch.Frequency));
        WriteFile("proc/net/dev", header + "  eth0: 9000000 9000 0 0 0 0 0 0 9000000 9000 0 0 0 0 0 0\n");
        Assert.Null(collector.Sample(start + 5 * Stopwatch.Frequency)[0].ReceiveBytesPerSecond);

        // Virtual interfaces on request; exclusions by wildcard.
        var all = new NetworkCollector(new SystemMonitorOptions { IncludeVirtualNetworkInterfaces = true, ExcludedNetworkInterfaces = ["eth*"] }, root);
        WriteFile("proc/net/dev", header + "  eth0: 1 1 0 0 0 0 0 0 1 1 0 0 0 0 0 0\ndocker0: 100 1 0 0 0 0 0 0 100 1 0 0 0 0 0 0\n");
        Assert.Equal(["docker0"], all.Sample(start).Select(n => n.Name));
    }

    [Fact]
    public void Load_average_uptime_and_processes()
    {
        var load = LinuxSources.ParseLoadAvg("0.52 1.05 2.50 3/1234 56789")!.Value;
        Assert.Equal((0.52, 1.05, 2.50, 1234), (load.One, load.Five, load.Fifteen, load.Threads));
        Assert.Null(LinuxSources.ParseLoadAvg("garbage"));
        Assert.Equal(12345.67, LinuxSources.ParseUptime("12345.67 54321.00"));
        Directory.CreateDirectory(Path.Combine(root, "proc", "1"));
        Directory.CreateDirectory(Path.Combine(root, "proc", "42"));
        Directory.CreateDirectory(Path.Combine(root, "proc", "self"));
        Directory.CreateDirectory(Path.Combine(root, "proc", "sys"));
        Assert.Equal(2, LinuxSources.CountProcesses(root));
    }

    [Fact]
    public void Hwmon_temperatures_with_labels_critical_values_and_skipped_gpu_chips()
    {
        WriteFile("sys/class/hwmon/hwmon0/name", "k10temp");
        WriteFile("sys/class/hwmon/hwmon0/temp1_input", "54900");
        WriteFile("sys/class/hwmon/hwmon0/temp1_label", "Tctl");
        WriteFile("sys/class/hwmon/hwmon0/temp1_crit", "100000");
        WriteFile("sys/class/hwmon/hwmon1/name", "nvme");
        WriteFile("sys/class/hwmon/hwmon1/temp1_input", "41800");
        WriteFile("sys/class/hwmon/hwmon1/temp1_max", "81800");
        WriteFile("sys/class/hwmon/hwmon1/temp2_input", "-273150"); // disconnected channel
        WriteFile("sys/class/hwmon/hwmon2/name", "amdgpu");
        WriteFile("sys/class/hwmon/hwmon2/temp1_input", "60000");

        var sensors = LinuxSources.ReadHwmon(root);
        Assert.Equal(2, sensors.Count);
        Assert.Equal(("k10temp Tctl", 54.9, 100.0), (sensors[0].Name, sensors[0].Celsius, sensors[0].CriticalCelsius!.Value));
        Assert.Equal(("nvme temp1", 41.8, 81.8), (sensors[1].Name, sensors[1].Celsius, sensors[1].CriticalCelsius!.Value));
        Assert.All(sensors, s => Assert.Equal("hwmon", s.Source));

        WriteFile("sys/class/thermal/thermal_zone0/type", "x86_pkg_temp");
        WriteFile("sys/class/thermal/thermal_zone0/temp", "47000");
        var zones = LinuxSources.ReadThermalZones(root);
        Assert.Equal(("x86_pkg_temp", 47.0, "thermal"), (zones.Single().Name, zones.Single().Celsius, zones.Single().Source));
    }

    [Fact]
    public void Cgroup_v2_limits_usage_and_pids_at_the_path_of_this_process()
    {
        WriteFile("sys/fs/cgroup/cgroup.controllers", "cpu memory pids");
        WriteFile("proc/self/cgroup", "0::/system.slice/contextindex.service\n");
        WriteFile("sys/fs/cgroup/system.slice/contextindex.service/cpu.max", "150000 100000");
        WriteFile("sys/fs/cgroup/system.slice/contextindex.service/cpu.stat", "usage_usec 123456789\nuser_usec 100000000\nsystem_usec 23456789\n");
        WriteFile("sys/fs/cgroup/system.slice/contextindex.service/memory.max", "2147483648");
        WriteFile("sys/fs/cgroup/system.slice/contextindex.service/memory.current", "536870912");
        WriteFile("sys/fs/cgroup/system.slice/contextindex.service/pids.current", "37");
        WriteFile("sys/fs/cgroup/system.slice/contextindex.service/pids.max", "max");

        var reading = LinuxSources.ReadCgroup(root)!;
        Assert.Equal(2, reading.Version);
        Assert.Equal(1.5, reading.CpuLimitCores);
        Assert.Equal(123456789UL, reading.CpuUsageMicroseconds);
        Assert.Equal(2147483648L, reading.MemoryLimitBytes);
        Assert.Equal(536870912L, reading.MemoryUsageBytes);
        Assert.Equal(37L, reading.PidsCurrent);
        Assert.Null(reading.PidsLimit);
    }

    [Fact]
    public void Cgroup_v2_container_root_without_limits()
    {
        WriteFile("sys/fs/cgroup/cgroup.controllers", "cpu memory");
        WriteFile("proc/self/cgroup", "0::/\n");
        WriteFile("sys/fs/cgroup/cpu.max", "max 100000");
        WriteFile("sys/fs/cgroup/memory.max", "max");
        WriteFile("sys/fs/cgroup/memory.current", "1000");
        var reading = LinuxSources.ReadCgroup(root)!;
        Assert.Null(reading.CpuLimitCores);
        Assert.Null(reading.MemoryLimitBytes);
        Assert.Equal(1000L, reading.MemoryUsageBytes);
    }

    [Fact]
    public void Cgroup_v1_quota_cpuacct_and_unlimited_memory()
    {
        WriteFile("sys/fs/cgroup/cpu,cpuacct/cpu.cfs_quota_us", "200000");
        WriteFile("sys/fs/cgroup/cpu,cpuacct/cpu.cfs_period_us", "100000");
        WriteFile("sys/fs/cgroup/cpu,cpuacct/cpuacct.usage", "5000000000");
        WriteFile("sys/fs/cgroup/memory/memory.limit_in_bytes", "9223372036854771712");
        WriteFile("sys/fs/cgroup/memory/memory.usage_in_bytes", "104857600");
        var reading = LinuxSources.ReadCgroup(root)!;
        Assert.Equal(1, reading.Version);
        Assert.Equal(2, reading.CpuLimitCores);
        Assert.Equal(5_000_000UL, reading.CpuUsageMicroseconds);
        Assert.Null(reading.MemoryLimitBytes);
        Assert.Equal(104857600L, reading.MemoryUsageBytes);
        Assert.Null(LinuxSources.ReadCgroup(Path.Combine(root, "missing")));
    }

    [Fact]
    public void Cpufreq_reports_current_base_and_maximum_clock()
    {
        WriteFile("sys/devices/system/cpu/cpu0/cpufreq/scaling_cur_freq", "3456789");
        WriteFile("sys/devices/system/cpu/cpu0/cpufreq/base_frequency", "2000000");
        WriteFile("sys/devices/system/cpu/cpu0/cpufreq/cpuinfo_max_freq", "5100000");
        Assert.Equal(3457, LinuxSources.CoreFrequencyMhz(root, 0));
        Assert.Null(LinuxSources.CoreFrequencyMhz(root, 1));
        var (baseMhz, maxMhz) = LinuxSources.FrequencyLimits(root);
        Assert.Equal(2000, baseMhz);
        Assert.Equal(5100, maxMhz);
    }
}
