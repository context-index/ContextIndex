using ContextIndex.Core.Indexing;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing.Coordination;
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
            Assert.Empty(sample.Gpus);
            Assert.Contains("macOS", sample.GpuStatus, StringComparison.Ordinal);
        }
        if (!OperatingSystem.IsLinux()) Assert.Null(sample.Container);
        foreach (var gpu in sample.Gpus)
        {
            Assert.False(string.IsNullOrWhiteSpace(gpu.Name));
            if (gpu.UtilizationPercent is { } load) Assert.InRange(load, 0, 100);
        }
    }

    [Fact]
    public async Task Windows_host_cpu_uses_the_task_manager_utility_counter()
    {
        if (!OperatingSystem.IsWindows()) Assert.Skip("Windows performance counters only.");
        else await AssertUtilityCounterAsync();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static async Task AssertUtilityCounterAsync()
    {
        using var counters = PdhCounters.TryCreate(includeGpu: false);
        Assert.SkipWhen(counters is null, "PDH is unavailable.");
        await Task.Delay(1100, TestContext.Current.CancellationToken);
        counters!.Collect();
        var utility = counters.CpuUtilityPercent();
        Assert.NotNull(utility);
        Assert.InRange(utility!.Value, 0, 100);
    }

    [Fact]
    public void Gpu_collection_can_be_disabled()
    {
        using var probe = new ResourceProbe(collectGpu: false);
        var sample = probe.Sample(Path.GetTempPath());
        Assert.Empty(sample.Gpus);
        Assert.Equal("GPU metrics are disabled.", sample.GpuStatus);
    }
}

public sealed class PathRedactorTests
{
    [Fact]
    public void Folder_roots_and_absolute_paths_are_replaced()
    {
        var root = OperatingSystem.IsWindows() ? @"C:\work\shop" : "/home/dev/shop";
        var text = $"Could not read '{root}{Path.DirectorySeparatorChar}docs{Path.DirectorySeparatorChar}a.md': denied. Also D:\\secret\\x.txt and /Users/me/key.pem, see https://example.org/a/b and /api/v1/search.";
        var redacted = PathRedactor.Redact(text, [(root, "<shop/docs>")]);
        Assert.DoesNotContain(root, redacted, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("<shop/docs>", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain(@"D:\secret", redacted, StringComparison.Ordinal);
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
