// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics.Metrics;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Monitoring.Telemetry;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Monitoring.SystemResources;

/// <summary>
/// Samples resources at the configured interval (default every second; web host only), keeps the latest snapshot and the
/// most recent <see cref="RecentCapacity"/> samples in memory (live views, alerts, the indexing throttle), raises
/// <see cref="Sampled"/> for live views and feeds minute buckets (count, sum, min, max) to the <see cref="MetricAggregator"/>.
/// </summary>
public sealed class ResourceMonitor : BackgroundService
{
    /// <summary>Samples kept in memory: 15 minutes at one per second (longer at slower intervals).</summary>
    public const int RecentCapacity = 900;
    private readonly IResourceProbe probe;
    private readonly IMonitoringHostInfo host;
    private readonly IMonitoringSettingsStore settings;
    private readonly MetricAggregator aggregator;
    private readonly MonitoringOptions options;
    private readonly IIndexingCoordinator? coordinator;
    private readonly KnowledgeWriteMeter? writes;
    private readonly ContextIndex.Core.Usage.FeatureUsageCounters? usage;
    private readonly HashSet<string> countedGpus = new(StringComparer.Ordinal);
    private readonly ILogger<ResourceMonitor> logger;
    private readonly Lock gate = new();
    private readonly Queue<ResourceSnapshot> recent = new();
    private ResourceSnapshot? latest;

    public ResourceMonitor(IResourceProbe probe, IMonitoringHostInfo host, IMonitoringSettingsStore settings, MetricAggregator aggregator,
        MonitoringOptions options, ILogger<ResourceMonitor> logger, IIndexingCoordinator? coordinator = null, KnowledgeWriteMeter? writes = null,
        ContextIndex.Core.Usage.FeatureUsageCounters? usage = null)
    {
        this.probe = probe;
        this.host = host;
        this.settings = settings;
        this.aggregator = aggregator;
        this.options = options;
        this.coordinator = coordinator;
        this.writes = writes;
        this.usage = usage;
        this.logger = logger;
        active = this;
        _ = Gauges.Value;
    }

    // Observable gauges of the ContextIndex meter read the most recently started monitor (one per process in production).
    private static volatile ResourceMonitor? active;
    private static readonly Lazy<bool> Gauges = new(() =>
    {
        ContextIndexMetrics.Meter.CreateObservableGauge("contextindex.process.cpu", () => active?.Latest?.Cpu.ProcessPercent ?? 0, "%", "Process CPU use (all logical processors = 100).");
        ContextIndexMetrics.Meter.CreateObservableGauge("contextindex.host.cpu", () => active?.Latest?.Cpu.HostPercent ?? 0, "%", "Host CPU use.");
        ContextIndexMetrics.Meter.CreateObservableGauge("contextindex.process.working_set", () => active?.Latest?.Memory.ProcessWorkingSetBytes ?? 0, "By", "Process working set.");
        ContextIndexMetrics.Meter.CreateObservableGauge("contextindex.host.memory.used", () => active?.Latest?.Memory.HostUsedBytes ?? 0, "By", "Host memory in use.");
        ContextIndexMetrics.Meter.CreateObservableGauge("contextindex.host.network.receive", () => active?.Latest?.NetworkReceiveBytesPerSecond ?? 0, "By/s", "Received bytes per second (shown interfaces).");
        ContextIndexMetrics.Meter.CreateObservableGauge("contextindex.host.network.send", () => active?.Latest?.NetworkSendBytesPerSecond ?? 0, "By/s", "Sent bytes per second (shown interfaces).");
        ContextIndexMetrics.Meter.CreateObservableGauge("contextindex.host.disk.active", () => active?.Latest?.DiskActivePercent ?? 0, "%", "Active time of the busiest physical disk.");
        // OpenTelemetry semantic conventions (system.*, process.*, hw.*), from the same samples as the system monitor: the CPU value is the
        // one Task Manager, Activity Monitor and the Linux monitors show. Values a platform does not report are left out.
        var meter = ContextIndexMetrics.Meter;
        meter.CreateObservableGauge("system.cpu.utilization", () => Ratio(active?.Latest?.Cpu.HostPercent), "1", "Host CPU use (0-1, as the operating system's monitor).");
        meter.CreateObservableGauge("process.cpu.utilization", () => Ratio(active?.Latest?.Cpu.ProcessPercent), "1", "ContextIndex process CPU use (0-1 of all logical processors).");
        meter.CreateObservableGauge("system.memory.usage", Memory, "By", "Host memory by state (used, free, cached).");
        meter.CreateObservableGauge("system.memory.limit", () => Bytes(active?.Latest?.Memory.HostTotalBytes), "By", "Host memory in total.");
        meter.CreateObservableGauge("process.memory.usage", () => Bytes(active?.Latest?.Memory.ProcessWorkingSetBytes), "By", "Working set of the ContextIndex process.");
        meter.CreateObservableGauge("system.filesystem.usage", DataVolume, "By", "Used and free space of the data directory's volume.");
        meter.CreateObservableGauge("system.filesystem.limit", () => active?.Latest?.Disk is { TotalBytes: { } total } disk
            ? [new Measurement<long>(total, new KeyValuePair<string, object?>("system.filesystem.mountpoint", disk.Volume))] : Array.Empty<Measurement<long>>(), "By",
            "Size of the data directory's volume.");
        meter.CreateObservableGauge("hw.gpu.utilization", () => Gpus(g => g.UtilizationPercent is { } p ? p / 100.0 : null), "1", "GPU (and NPU) use, busiest engine (0-1).");
        meter.CreateObservableGauge("hw.gpu.memory.usage", () => Gpus(g => g.MemoryUsedBytes), "By", "Dedicated GPU memory in use.");
        meter.CreateObservableGauge("hw.gpu.memory.limit", () => Gpus(g => g.MemoryTotalBytes), "By", "Dedicated GPU memory in total.");
        meter.CreateObservableGauge("hw.gpu.memory.shared.usage", () => Gpus(g => g.SharedMemoryUsedBytes), "By", "System memory the GPU or NPU uses (shared GPU memory).");
        meter.CreateObservableGauge("hw.temperature", Temperatures, "Cel", "GPU and sensor temperatures where the driver reports them.");
        return true;
    });

    private static IEnumerable<Measurement<double>> Ratio(double? percent) => percent is { } p ? [new Measurement<double>(Math.Clamp(p / 100.0, 0, 1))] : [];

    private static IEnumerable<Measurement<long>> Bytes(long? value) => value is { } v ? [new Measurement<long>(v)] : [];

    private static IEnumerable<Measurement<long>> Memory()
    {
        if (active?.Latest?.Memory is not { } memory) yield break;
        if (memory.HostUsedBytes is { } used) yield return new(used, new KeyValuePair<string, object?>("system.memory.state", "used"));
        if (memory.HostFreeBytes is { } free) yield return new(free, new KeyValuePair<string, object?>("system.memory.state", "free"));
        if (memory.HostCachedBytes is { } cached) yield return new(cached, new KeyValuePair<string, object?>("system.memory.state", "cached"));
    }

    private static IEnumerable<Measurement<long>> DataVolume()
    {
        if (active?.Latest?.Disk is not { TotalBytes: { } total, FreeBytes: { } free } disk) yield break;
        var mount = new KeyValuePair<string, object?>("system.filesystem.mountpoint", disk.Volume);
        yield return new(Math.Max(0, total - free), mount, new("system.filesystem.state", "used"));
        yield return new(free, mount, new("system.filesystem.state", "free"));
    }

    /// <summary>One measurement per GPU/NPU of every vendor: hw.id (the device id), hw.name, hw.vendor, hw.type (gpu or npu), hw.gpu.kind.</summary>
    private static IEnumerable<Measurement<double>> Gpus(Func<GpuMetrics, double?> value)
    {
        var gpus = active?.Latest?.Gpus ?? [];
        for (var i = 0; i < gpus.Count; i++)
            if (value(gpus[i]) is { } v)
                yield return new(v, GpuTags(gpus[i], i));
    }

    private static IEnumerable<Measurement<long>> Gpus(Func<GpuMetrics, long?> value)
    {
        var gpus = active?.Latest?.Gpus ?? [];
        for (var i = 0; i < gpus.Count; i++)
            if (value(gpus[i]) is { } v)
                yield return new(v, GpuTags(gpus[i], i));
    }

    private static KeyValuePair<string, object?>[] GpuTags(GpuMetrics gpu, int index) =>
    [
        new("hw.id", gpu.Id.Length > 0 ? gpu.Id : index.ToString(System.Globalization.CultureInfo.InvariantCulture)), new("hw.name", gpu.Name),
        new("hw.vendor", GpuVendorCodes.DisplayName(gpu.Vendor) is { Length: > 0 } vendor ? vendor : gpu.Vendor), new("hw.type", gpu.Kind),
        new("hw.gpu.kind", gpu.DeviceType),
    ];

    private static IEnumerable<Measurement<double>> Temperatures()
    {
        var latest = active?.Latest;
        if (latest is null) yield break;
        for (var i = 0; i < latest.Gpus.Count; i++)
            if (latest.Gpus[i].TemperatureCelsius is { } celsius)
                yield return new(celsius, new("hw.id", latest.Gpus[i].Id.Length > 0 ? latest.Gpus[i].Id : "gpu" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    new("hw.name", latest.Gpus[i].Name), new("hw.type", latest.Gpus[i].Kind));
        foreach (var sensor in latest.Temperatures)
            yield return new(sensor.Celsius, new("hw.id", sensor.Name), new("hw.type", "temperature"));
    }

    /// <summary>The most recent sample (null before the first sample or when monitoring is disabled).</summary>
    public ResourceSnapshot? Latest
    {
        get { lock (gate) return latest; }
    }

    /// <summary>Samples within <paramref name="window"/> of the ones kept in memory (oldest first).</summary>
    public IReadOnlyList<ResourceSnapshot> Recent(TimeSpan window)
    {
        var since = DateTimeOffset.UtcNow - window;
        lock (gate) return recent.Where(s => s.Timestamp >= since).ToList();
    }

    /// <summary>
    /// Raised after every sample (on the sampler's thread; handlers must be fast and must not throw). Live views subscribe
    /// instead of polling, so a sample reaches the browser as soon as it is taken.
    /// </summary>
    public event Action<ResourceSnapshot>? Sampled;

    /// <summary>The current sampling interval in seconds (from the monitoring settings).</summary>
    public int IntervalSeconds { get; private set; } = 1;

    /// <summary>Takes a sample now (on-demand views before the first scheduled sample).</summary>
    public ResourceSnapshot SampleNow()
    {
        var snapshot = probe.Sample(host.DataDirectory);
        Store(snapshot);
        return snapshot;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        await Task.Yield();
        // Samples are aligned to a fixed schedule (next = previous + interval), so the time the probe takes does not drift the rate.
        var next = DateTime.UtcNow;
        while (!stoppingToken.IsCancellationRequested)
        {
            var current = await SafeSettingsAsync(stoppingToken);
            IntervalSeconds = Math.Clamp(current.ResourceSampleIntervalSeconds, 1, 300);
            try
            {
                // The device classes are counted by the scheduled sampler only (once per device and process), never by on-demand samples.
                if (current.CollectionEnabled) GpuUsage.Count(usage, SampleNow(), countedGpus);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "Resource sample failed");
            }
            var now = DateTime.UtcNow;
            next = next.AddSeconds(IntervalSeconds);
            if (next <= now || next - now > TimeSpan.FromSeconds(IntervalSeconds)) next = now.AddSeconds(IntervalSeconds);
            try { await Task.Delay(next - now, stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task<MonitoringSettings> SafeSettingsAsync(CancellationToken cancellationToken)
    {
        try { return await settings.GetAsync(cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return settings.Current; }
    }

    private void Store(ResourceSnapshot snapshot)
    {
        lock (gate)
        {
            latest = snapshot;
            recent.Enqueue(snapshot);
            while (recent.Count > RecentCapacity) recent.Dequeue();
        }
        var at = snapshot.Timestamp;
        aggregator.Add(ResourceMetrics.HostCpuPercent, snapshot.Cpu.HostPercent, at);
        aggregator.Add(ResourceMetrics.ProcessCpuPercent, snapshot.Cpu.ProcessPercent, at);
        aggregator.Add(ResourceMetrics.HostCpuFrequencyMhz, snapshot.Cpu.FrequencyMhz, at);
        aggregator.Add(ResourceMetrics.HostMemoryUsedPercent, snapshot.Memory.HostUsedPercent, at);
        aggregator.Add(ResourceMetrics.HostMemoryUsedBytes, snapshot.Memory.HostUsedBytes, at);
        // The cache that is available at once (available − free; Windows standby lists): used + this stacks to at most the total.
        aggregator.Add(ResourceMetrics.HostMemoryCachedBytes, snapshot.Memory.HostReclaimableBytes ?? snapshot.Memory.HostCachedBytes, at);
        aggregator.Add(ResourceMetrics.HostSwapUsedBytes, snapshot.Memory.SwapUsedBytes, at);
        aggregator.Add(ResourceMetrics.ProcessWorkingSetBytes, snapshot.Memory.ProcessWorkingSetBytes, at);
        aggregator.Add(ResourceMetrics.ProcessPrivateBytes, snapshot.Memory.ProcessPrivateBytes, at);
        aggregator.Add(ResourceMetrics.ProcessGcHeapBytes, snapshot.Memory.GcHeapBytes, at);
        aggregator.Add(ResourceMetrics.ProcessThreads, snapshot.Process.Threads, at);
        aggregator.Add(ResourceMetrics.ProcessHandles, snapshot.Process.Handles, at);
        var gpus = snapshot.Gpus.Where(g => g.Kind == "gpu").ToList();
        if (gpus.Count > 0)
        {
            aggregator.Add(ResourceMetrics.GpuUtilizationPercent, snapshot.GpuUtilizationPercent, at);
            aggregator.Add(ResourceMetrics.GpuMemoryUsedBytes, gpus.Sum(g => g.MemoryUsedBytes ?? 0), at);
            aggregator.Add(ResourceMetrics.GpuTemperatureCelsius, gpus.Max(g => g.TemperatureCelsius), at);
        }
        // Every GPU and NPU on its own (the System monitor's per-device charts over stored ranges).
        if (snapshot.Gpus.Count > 0)
        {
            var keys = GpuDeviceHistory.Keys(snapshot.Gpus);
            foreach (var device in snapshot.Gpus)
            {
                if (!keys.TryGetValue(device.Id, out var key)) continue;
                if (device.HasUtilization) aggregator.Add(GpuDeviceHistory.Utilization(key), device.UtilizationPercent, at);
                aggregator.Add(GpuDeviceHistory.Memory(key), GpuDeviceHistory.MemoryFigure(device)?.Percent, at);
            }
        }
        aggregator.Add(ResourceMetrics.DiskFreeBytes, snapshot.Disk?.FreeBytes, at);
        aggregator.Add(ResourceMetrics.DiskReadBytesPerSecond, snapshot.Disk?.ReadBytesPerSecond, at);
        aggregator.Add(ResourceMetrics.DiskWriteBytesPerSecond, snapshot.Disk?.WriteBytesPerSecond, at);
        aggregator.Add(ResourceMetrics.DiskActivePercent, snapshot.DiskActivePercent, at);
        aggregator.Add(ResourceMetrics.NetworkReceiveBytesPerSecond, snapshot.NetworkReceiveBytesPerSecond, at);
        aggregator.Add(ResourceMetrics.NetworkSendBytesPerSecond, snapshot.NetworkSendBytesPerSecond, at);
        aggregator.Add(ResourceMetrics.NetworkErrorsPerSecond, snapshot.NetworkErrorsPerSecond, at);
        aggregator.Add(ResourceMetrics.TemperatureMaxCelsius, snapshot.TemperatureMaxCelsius, at);
        aggregator.Add(ResourceMetrics.ContainerMemoryUsedBytes, snapshot.Container?.MemoryUsageBytes, at);
        aggregator.Add(ResourceMetrics.ContainerCpuUsageCores, snapshot.Container?.CpuUsageCores, at);
        aggregator.Add(ResourceMetrics.IndexingActiveRuns, coordinator?.RunningRuns.Count ?? 0, at);
        // The write speed of the knowledge databases only while something is written: a bucket's average is the speed while writing.
        if (writes?.Rate() is { Writing: true } rate)
        {
            aggregator.Add(ResourceMetrics.IndexingDbWriteRowsPerSecond, rate.RowsPerSecond, at);
            aggregator.Add(ResourceMetrics.IndexingDbWriteBytesPerSecond, rate.BytesPerSecond, at);
        }
        var handlers = Sampled;
        if (handlers is null) return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action<ResourceSnapshot>>())
        {
            try { handler(snapshot); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Resource sample subscriber failed"); }
        }
    }

    public override void Dispose()
    {
        // The process-wide gauges stop reading a disposed monitor (and through it its host's services).
        Interlocked.CompareExchange(ref active, null, this);
        probe.Dispose();
        base.Dispose();
    }
}

/// <summary>
/// Indexing resource budget (<see cref="ResourceBudgetOptions"/>): before each changed file the pipeline waits while the
/// process is above its CPU or memory budget, up to <see cref="ResourceBudgetOptions.MaxThrottleDelayMs"/> per file.
/// </summary>
public sealed class IndexingThrottle(ResourceMonitor monitor, MonitoringOptions options) : IIndexingThrottle
{
    private static readonly Counter<long> Throttled = ContextIndexMetrics.Meter.CreateCounter<long>("contextindex.indexing.throttled", "{wait}",
        "Indexing pauses because a resource budget was exceeded.");
    private long waits;

    /// <summary>Pauses since start (diagnostics and budgets view).</summary>
    public long Waits => Interlocked.Read(ref waits);

    public bool Active => options.Budgets.IndexingCpuLimitPercent > 0 || options.Budgets.IndexingMemoryLimitMb > 0;

    public async ValueTask WaitAsync(CancellationToken cancellationToken)
    {
        if (!Active) return;
        var budget = TimeSpan.FromMilliseconds(Math.Clamp(options.Budgets.MaxThrottleDelayMs, 0, 60_000));
        var waited = TimeSpan.Zero;
        var step = TimeSpan.FromMilliseconds(250);
        while (waited < budget && OverBudget())
        {
            if (waited == TimeSpan.Zero)
            {
                Interlocked.Increment(ref waits);
                Throttled.Add(1);
            }
            await Task.Delay(step, cancellationToken);
            waited += step;
        }
    }

    private bool OverBudget()
    {
        var snapshot = monitor.Latest;
        if (snapshot is null) return false;
        var cpuLimit = options.Budgets.IndexingCpuLimitPercent;
        var memoryLimit = options.Budgets.IndexingMemoryLimitMb;
        return (cpuLimit > 0 && snapshot.Cpu.ProcessPercent > cpuLimit && DateTimeOffset.UtcNow - snapshot.Timestamp < TimeSpan.FromMinutes(1))
               || (memoryLimit > 0 && Environment.WorkingSet > memoryLimit * 1024 * 1024);
    }
}
