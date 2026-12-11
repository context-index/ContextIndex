// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring;
using ContextIndex.Modules.Monitoring.Analytics;
using ContextIndex.Modules.Monitoring.Diagnostics;
using ContextIndex.Modules.Monitoring.SystemResources;

namespace ContextIndex.IntegrationTests.Monitoring;

public sealed class ResourceProbeTests
{
    [Fact]
    public async Task Samples_report_process_and_host_metrics_of_the_current_platform()
    {
        using var probe = new ResourceProbe();
        var dataDirectory = Path.GetTempPath();
        probe.Sample(dataDirectory);
        // Burn some CPU so the second sample has a measurable process CPU delta.
        var until = DateTime.UtcNow.AddMilliseconds(300);
        var spin = 0L;
        while (DateTime.UtcNow < until) spin++;
        await Task.Delay(200, TestContext.Current.CancellationToken);
        var sample = probe.Sample(dataDirectory);
        // Host CPU comes from tick counters: on a loaded shared runner one short interval can show no new ticks, which the probe
        // reports as warm-up (null). Sample again for up to two seconds instead of failing on that one interval.
        for (var attempt = 0; attempt < 10 && (sample.Cpu.HostPercent is null || sample.Cpu.ProcessPercent is null); attempt++)
        {
            await Task.Delay(200, TestContext.Current.CancellationToken);
            sample = probe.Sample(dataDirectory);
        }

        Assert.True(spin > 0);
        Assert.Equal(Environment.ProcessorCount, sample.Cpu.LogicalCores);
        Assert.True(sample.Memory.ProcessWorkingSetBytes > 0);
        Assert.True(sample.Memory.GcHeapBytes > 0);
        Assert.Equal(Environment.ProcessId, sample.Process.Id);
        Assert.InRange(sample.Cpu.ProcessPercent ?? -1, 0, 100);
        Assert.False(string.IsNullOrWhiteSpace(sample.GpuStatus));
        Assert.NotNull(sample.Disk);
        Assert.True(sample.Disk!.TotalBytes > 0, "data directory volume capacity");
        Assert.InRange(sample.Disk.FreePercent ?? -1, 0, 100);

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
        {
            // Host CPU, memory, processor model and physical cores come from platform APIs on all CI platforms.
            Assert.InRange(sample.Cpu.HostPercent ?? -1, 0, 100);
            Assert.True(sample.Memory.HostTotalBytes > 0);
            Assert.InRange(sample.Memory.HostAvailableBytes ?? -1, 0, sample.Memory.HostTotalBytes!.Value);
            Assert.InRange(sample.Memory.HostUsedPercent ?? -1, 0, 100);
            // Physical cores of the host; the process may see fewer logical processors (affinity, container limits).
            Assert.InRange(sample.Cpu.PhysicalCores ?? 1, 1, 4096);
        }
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
        {
            Assert.NotNull(sample.Disk.ProcessReadBytesPerSecond);
        }
        if (OperatingSystem.IsMacOS())
        {
            Assert.Equal("available", sample.GpuStatus);
            Assert.All(sample.Gpus, gpu =>
            {
                Assert.Equal("iokit", gpu.Source);
                Assert.StartsWith("iokit:", gpu.Id, StringComparison.Ordinal);
            });
        }
        if (!OperatingSystem.IsLinux()) Assert.Null(sample.Container);
        foreach (var gpu in sample.Gpus)
        {
            Assert.False(string.IsNullOrWhiteSpace(gpu.Name));
            if (gpu.UtilizationPercent is { } load) Assert.InRange(load, 0, 100);
        }
    }

    /// <summary>
    /// Windows: the probe reports Task Manager's CPU values — the busy share of processor time — in total and per logical
    /// processor. Compared with an independent PDH query of "\Processor Information(*)\% Processor Time" collected right after
    /// each sample (same 1 s intervals), and never the clock-scaled "% Processor Utility" (which exceeds 100 with turbo boost).
    /// </summary>
    [Fact]
    public async Task Windows_cpu_matches_the_processor_time_counters_task_manager_shows()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("Windows performance counters only.");
        else await AssertProcessorTimeAsync();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static async Task AssertProcessorTimeAsync()
    {
        Assert.SkipWhen(WindowsNative.PdhOpenQuery(null, IntPtr.Zero, out var query) != 0, "PDH is unavailable.");
        try
        {
            Assert.Equal(0u, WindowsNative.PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% Processor Time", IntPtr.Zero, out var total));
            Assert.Equal(0u, WindowsNative.PdhAddEnglishCounter(query, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out var utility));
            using var probe = new ResourceProbe(new SystemMonitorOptions { CollectGpu = false, CollectSensors = false });
            var dataDirectory = AppContext.BaseDirectory;
            probe.Sample(dataDirectory);
            WindowsNative.PdhCollectQueryData(query);
            var differences = new List<double>();
            for (var i = 0; i < 5; i++)
            {
                await Task.Delay(1000, TestContext.Current.CancellationToken);
                var s = probe.Sample(dataDirectory);
                WindowsNative.PdhCollectQueryData(query);
                var reference = Value(total);
                Assert.NotNull(reference);
                Assert.NotNull(s.Cpu.HostPercent);
                differences.Add(Math.Abs(s.Cpu.HostPercent!.Value - reference!.Value));

                // Per logical processor: the same time share, so their mean is the whole computer.
                Assert.NotEmpty(s.Cpu.Cores);
                Assert.All(s.Cpu.Cores, c => Assert.InRange(c.Percent, 0, 100));
                Assert.InRange(s.Cpu.Cores.Average(c => c.Percent), reference.Value - 10, reference.Value + 10);
                // ContextIndex (here: the test host) and the whole computer share one scale: the process never exceeds the host.
                Assert.InRange(s.Cpu.ProcessPercent ?? -1, 0, s.Cpu.HostPercent.Value + 0.2);
                // The utility counter may exceed 100 (turbo boost); the reported value never does.
                if (Value(utility) is > 100.5) Assert.InRange(s.Cpu.HostPercent.Value, 0, 100);
            }
            // Readings a few milliseconds apart on a machine that may be busy: close on average, never far apart.
            Assert.True(differences.Average() < 3, $"mean |probe − % Processor Time| = {differences.Average():0.00} ({string.Join(", ", differences.Select(d => d.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)))})");
            Assert.All(differences, d => Assert.True(d < 15, $"|probe − % Processor Time| = {d:0.0}"));
        }
        finally
        {
            WindowsNative.PdhCloseQuery(query);
        }

        static double? Value(IntPtr counter) =>
            WindowsNative.PdhGetFormattedCounterValue(counter, WindowsNative.PdhFmtDouble | WindowsNative.PdhFmtNoCap100, out _, out var value) == 0 && value.CStatus is 0 or 1
                ? value.DoubleValue : null;
    }

    [Fact]
    public void Gpu_collection_can_be_disabled()
    {
        using var probe = new ResourceProbe(collectGpu: false);
        var sample = probe.Sample(Path.GetTempPath());
        Assert.Empty(sample.Gpus);
        Assert.Equal("GPU metrics are disabled.", sample.GpuStatus);
    }

    /// <summary>
    /// The real performance counters of this machine (Windows): per-core processor time, clock, memory lists, paging file, physical
    /// disks, interfaces and volumes, cross-checked with independent APIs (GlobalMemoryStatusEx via .NET, DriveInfo).
    /// </summary>
    [Fact]
    public async Task Windows_probe_reads_task_manager_counters_of_this_machine()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("Windows performance counters only.");
        var dataDirectory = AppContext.BaseDirectory;
        using var probe = new ResourceProbe(new SystemMonitorOptions());
        probe.Sample(dataDirectory);
        await Task.Delay(1100, TestContext.Current.CancellationToken);
        var s = probe.Sample(dataDirectory);

        // CPU: Task Manager's busy share of processor time in total and per logical processor (one group up to 64 processors).
        Assert.InRange(s.Cpu.HostPercent ?? -1, 0, 100);
        if (Environment.ProcessorCount <= 64) Assert.Equal(Environment.ProcessorCount, s.Cpu.Cores.Count);
        Assert.All(s.Cpu.Cores, c => Assert.InRange(c.Percent, 0, 100));
        Assert.Equal(Enumerable.Range(0, s.Cpu.Cores.Count), s.Cpu.Cores.Select(c => c.Index));
        Assert.True(s.Cpu.BaseFrequencyMhz > 100, "nominal clock");
        Assert.True(s.Cpu.FrequencyMhz > 100, "current clock");
        Assert.InRange(s.Cpu.UserPercent ?? -1, 0, 100);
        Assert.InRange(s.Cpu.KernelPercent ?? -1, 0, 100);

        // Memory: the counters agree with the memory status the runtime sees.
        var gcTotal = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        Assert.InRange(s.Memory.HostTotalBytes ?? 0, gcTotal * 0.9, gcTotal * 1.1);
        Assert.InRange(s.Memory.HostFreeBytes ?? -1, 0, s.Memory.HostAvailableBytes!.Value);
        Assert.InRange(s.Memory.HostCachedBytes ?? -1, 0, s.Memory.HostTotalBytes!.Value);
        Assert.True(s.Memory.CommittedBytes > 0 && s.Memory.CommitLimitBytes >= s.Memory.CommittedBytes);
        if (s.Memory.SwapTotalBytes is { } swap) Assert.InRange(s.Memory.SwapUsedBytes ?? -1, 0, swap);
        Assert.True(s.Memory.ProcessPrivateBytes > 0);

        // System: processes, threads and handles of the whole machine; uptime from the tick count.
        Assert.True(s.System.Processes > 10);
        Assert.True(s.System.Threads > s.System.Processes);
        Assert.True(s.System.Handles > 0);
        Assert.True(s.System.UptimeSeconds > 0);
        Assert.Null(s.System.LoadAverage1);
        Assert.Equal(UnavailableReasons.Platform, s.Unavailable[MetricGroups.LoadAverage]);
        Assert.True(s.Process.Handles > 0);

        // Disks: physical disks with Task Manager's active time; the data directory's disk is marked.
        Assert.NotEmpty(s.Disks);
        Assert.All(s.Disks, d =>
        {
            Assert.InRange(d.ActivePercent ?? -1, 0, 100);
            Assert.True(d.ReadBytesPerSecond >= 0 && d.WriteBytesPerSecond >= 0 && d.QueueLength >= 0);
        });
        Assert.Contains(s.Disks, d => d.HoldsDataDirectory);

        // Volumes: the data directory's volume, with the same capacity DriveInfo reports.
        var volume = Assert.Single(s.Volumes, v => v.IsDataVolume);
        var drive = new DriveInfo(Path.GetPathRoot(dataDirectory)!);
        Assert.Equal(drive.TotalSize, volume.TotalBytes);
        Assert.Equal(volume.Name, s.Disk!.Volume);

        // Network: shown interfaces are up, never loopback, and have rates from the second sample on.
        Assert.All(s.Network, n =>
        {
            Assert.True(n.Up);
            Assert.DoesNotContain("Loopback", n.Description ?? n.Name, StringComparison.OrdinalIgnoreCase);
            Assert.True(n.ReceiveBytesPerSecond >= 0 && n.SendBytesPerSecond >= 0);
        });

        // GPUs (any vendor through the GPU counters): utilization and per-engine values in range.
        foreach (var gpu in s.Gpus)
        {
            Assert.InRange(gpu.UtilizationPercent ?? 0, 0, 100);
            Assert.All(gpu.Engines, e => Assert.InRange(e.Percent, 0, 100));
            if (gpu.Engines.Count > 0) Assert.Equal(gpu.Engines.Max(e => e.Percent), gpu.UtilizationPercent);
        }
        // Thermal zones are optional (many desktops have none); when present they are plausible.
        Assert.All(s.Temperatures, t => Assert.InRange(t.Celsius, -40, 150));
        Assert.True(s.CollectionMilliseconds > 0);
    }

    /// <summary>
    /// Sampling once per second must stay well below 1 % CPU (Task Manager's normalization: share of all logical processors).
    /// The CPU time of the sampling thread is measured; set CONTEXTINDEX_OVERHEAD_REPORT to a file to keep the numbers.
    /// </summary>
    [Fact]
    [Trait("Category", "Performance")]
    public async Task Sampling_every_second_costs_well_below_one_percent_cpu()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsLinux()) Assert.Skip("Thread CPU time is measured on Windows and Linux.");
        var dataDirectory = AppContext.BaseDirectory;
        using var probe = new ResourceProbe(new SystemMonitorOptions());
        // Warm up (JIT, first counter collections, volume and interface lists).
        for (var i = 0; i < 5; i++)
        {
            probe.Sample(dataDirectory);
            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
        const int samples = 12;
        var cpu = TimeSpan.Zero;
        var wall = 0.0;
        var thread = new Thread(() =>
        {
            for (var i = 0; i < samples; i++)
            {
                Thread.Sleep(1000);
                var before = ThreadCpu();
                var snapshot = probe.Sample(dataDirectory);
                cpu += ThreadCpu() - before;
                wall += snapshot.CollectionMilliseconds;
            }
        });
        thread.Start();
        while (thread.IsAlive) await Task.Delay(100, TestContext.Current.CancellationToken);

        var perSampleMs = cpu.TotalMilliseconds / samples;
        // One sample per second: CPU milliseconds per second / 10 = percent of one logical processor.
        var oneCorePercent = perSampleMs / 10;
        var hostPercent = oneCorePercent / Environment.ProcessorCount;
        var report = string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"resource probe, {samples} samples at 1 s: CPU {perSampleMs:0.00} ms per sample (wall {wall / samples:0.00} ms) = {oneCorePercent:0.000} % of one logical processor = {hostPercent:0.0000} % of the host ({Environment.ProcessorCount} logical processors)");
        TestContext.Current.SendDiagnosticMessage(report);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_OVERHEAD_REPORT") is { Length: > 0 } path) await File.AppendAllTextAsync(path, report + Environment.NewLine, TestContext.Current.CancellationToken);
        Assert.True(hostPercent < 1, report);
        // Even relative to a single logical processor the probe stays small (generous bound for busy CI machines).
        Assert.True(oneCorePercent < 10, report);
    }

    private static TimeSpan ThreadCpu()
    {
        if (OperatingSystem.IsWindows())
        {
            ThreadTimes.GetThreadTimes(ThreadTimes.GetCurrentThread(), out _, out _, out var kernel, out var user);
            return TimeSpan.FromTicks(kernel + user);
        }
        // Linux: utime + stime of this thread (clock ticks, USER_HZ = 100).
        var stat = File.ReadAllText($"/proc/thread-self/stat");
        var fields = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
        return TimeSpan.FromMilliseconds((long.Parse(fields[11], System.Globalization.CultureInfo.InvariantCulture) + long.Parse(fields[12], System.Globalization.CultureInfo.InvariantCulture)) * 10);
    }
}

internal static class ThreadTimes
{
#pragma warning disable SYSLIB1054 // The test project does not allow unsafe code (needed by LibraryImport).
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    internal static extern bool GetThreadTimes(IntPtr thread, out long creation, out long exit, out long kernel, out long user);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    internal static extern IntPtr GetCurrentThread();
#pragma warning restore SYSLIB1054
}

public sealed class PathRedactorTests
{
    [Fact]
    public void Folder_roots_and_absolute_paths_are_replaced()
    {
        var root = OperatingSystem.IsWindows() ? @"C:\work\shop" : "/home/dev/shop";
        var text = $"Could not read '{root}{Path.DirectorySeparatorChar}docs{Path.DirectorySeparatorChar}a.md': denied. Also C:\\secret\\x.txt and /Users/me/key.pem, see https://example.org/a/b and /api/v1/search.";
        var redacted = PathRedactor.Redact(text, [(root, "<shop/docs>")]);
        Assert.DoesNotContain(root, redacted, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<shop/docs>", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain(@"C:\secret", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("/Users/me", redacted, StringComparison.Ordinal);
        Assert.Contains("https://example.org/a/b", redacted, StringComparison.Ordinal);
        Assert.Contains("/api/v1/search", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void Relative_document_paths_stay_visible()
    {
        Assert.Equal("Skipped docs/guide/setup.md (line 3).", PathRedactor.Redact("Skipped docs/guide/setup.md (line 3).", []));
    }
}

public sealed class IndexRunMetricsTests
{
    private static IndexRun Run(IndexRunStatus status = IndexRunStatus.Succeeded, bool full = false, int discovered = 0) => new()
    {
        ProjectId = "p", Trigger = IndexTrigger.Manual, Status = status, FullRebuild = full, FilesDiscovered = discovered,
        QueuedAt = new DateTimeOffset(2026, 11, 19, 10, 0, 0, TimeSpan.Zero),
        StartedAt = new DateTimeOffset(2026, 11, 19, 10, 0, 2, TimeSpan.Zero),
        FinishedAt = new DateTimeOffset(2026, 11, 19, 10, 0, 12, TimeSpan.Zero),
        FilesAdded = 20, FilesChanged = 5, ChunksEmbedded = 300, ScanMs = 100, ReadMs = 200, ParseMs = 3000, StoreMs = 1500, LinkMs = 400, EmbedMs = 3000,
        CpuTimeMs = 5000, PeakWorkingSetBytes = 512L * 1024 * 1024, BytesRead = 2 * 1024 * 1024, Summary = "ok",
    };

    [Fact]
    public void Timings_derive_queue_wait_throughput_and_cpu_share()
    {
        var timings = IndexRunTimings.From(Run())!;
        Assert.Equal(2000, timings.QueueWaitMs);
        Assert.Equal(2.5, timings.FilesPerSecond);
        Assert.Equal(100, timings.EmbeddingsPerSecond);
        Assert.Equal(Math.Round(100.0 * 5 / 10 / Environment.ProcessorCount, 1), timings.CpuPercent);
        Assert.Null(IndexRunTimings.From(new IndexRun { ProjectId = "old" }));
    }

    [Fact]
    public void Lifecycle_entries_cover_queue_start_phases_and_outcome()
    {
        var entries = IndexingLogService.Lifecycle(Run(IndexRunStatus.Failed)).ToList();
        Assert.Equal(LogLevels.Information, entries[0].Level);
        Assert.Contains("queued", entries[0].Message, StringComparison.Ordinal);
        Assert.Contains("2.0 s in the queue", entries[1].Message, StringComparison.Ordinal);
        Assert.Equal(8, entries.Count(e => e.Level == LogLevels.Debug));
        Assert.Contains(entries, e => e.Stage == "embed" && e.Message.Contains("3000 ms", StringComparison.Ordinal));
        Assert.Equal(LogLevels.Error, entries[^1].Level);
        Assert.All(entries, e => Assert.Null(e.Path));
    }

    [Fact]
    public void Reindex_estimate_scales_the_last_full_rebuild_or_uses_throughput()
    {
        var stats = new ProjectKnowledgeStatistics { ProjectId = "p", Documents = 200, Chunks = 1000, ContentBytes = 5000 };
        var full = Run(full: true, discovered: 100);
        Assert.Equal(20, IndexingAnalyticsService.Estimate(stats, full, null, null).EstimatedSeconds);
        Assert.Equal(200 / 4.0 + 1000 / 50.0, IndexingAnalyticsService.Estimate(stats, null, 4, 50).EstimatedSeconds);
        Assert.Null(IndexingAnalyticsService.Estimate(stats, null, null, null).EstimatedSeconds);
    }

    [Theory]
    [InlineData("debug", LogLevels.Debug)]
    [InlineData("INFO", LogLevels.Information)]
    [InlineData("warning", LogLevels.Warning)]
    [InlineData("error", LogLevels.Error)]
    public void Log_levels_parse(string value, string expected) => Assert.Equal(expected, LogLevels.Parse(value));
}
