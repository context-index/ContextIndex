// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.LiveUsage;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// The live model cards' data: a model's GPU is found among the system monitor's GPUs only by a shared id (LUID, UUID, PCI address) or a unique
/// name (never by position); vendors from PCI ids or names; all running indexing combined (percent in the indexing page's units, the slowest
/// run's time left, unknown while a run has no pace); the embedding calls in flight per profile; and the snapshot of the live service: which
/// profile indexes for which projects, where its model runs, that GPU's load, the process's figures, the database write speed, and "not
/// available" instead of 0 where a value is missing.
/// </summary>
public sealed class ModelLiveUsageTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 24, 9, 0, 0, TimeSpan.Zero);

    private static GpuMetrics Gpu(string name, string? luid = null, string? uuid = null, string? pci = null, double? busy = 40, string kind = "gpu") => new()
    {
        Name = name, Source = "test", Kind = kind, UtilizationPercent = busy, MemoryUsedBytes = 2L << 30, MemoryTotalBytes = 16L << 30, Luid = luid, Uuid = uuid,
        PciAddress = pci,
    };

    // ---------------------------------------------------------------- matching and vendors

    [Fact]
    public void A_gpu_is_matched_by_luid_uuid_pci_address_or_a_unique_name_never_by_position()
    {
        IReadOnlyList<GpuMetrics> windows = [Gpu("NVIDIA GeForce RTX 5080 Laptop GPU", luid: "0x00000000_0x0000b222"), Gpu("AMD Radeon(TM) 890M Graphics", luid: "0x00000000_0x0000a111")];
        Assert.Same(windows[1], LiveGpuMatcher.Match(new GpuIdentity("anything", 0x1002, Luid: "0x00000000_0x0000A111"), windows).Metrics);

        IReadOnlyList<GpuMetrics> nvml = [Gpu("NVIDIA A100", uuid: "8c5f1e2a0b1c4d5e9f00112233445566"), Gpu("NVIDIA A100", uuid: "00000000000000000000000000000001")];
        Assert.Same(nvml[0], LiveGpuMatcher.Match(new GpuIdentity("NVIDIA A100", 0x10DE, Uuid: "8C5F1E2A-0B1C-4D5E-9F00-112233445566"), nvml).Metrics);
        // Two identical cards without a shared id cannot be told apart: no figures rather than the other card's.
        var twins = LiveGpuMatcher.Match(new GpuIdentity("NVIDIA A100", 0x10DE), nvml);
        Assert.Null(twins.Metrics);
        Assert.Equal(LiveUnavailableReasons.NotMatched, twins.Unavailable);

        IReadOnlyList<GpuMetrics> sysfs = [Gpu("AMD (card0)", pci: "0000:03:00.0"), Gpu("AMD (card1)", pci: "0000:c5:00.0")];
        Assert.Same(sysfs[1], LiveGpuMatcher.Match(new GpuIdentity("AMD Radeon RX 7900 XTX", 0x1002, PciAddress: "0000:C5:00.0"), sysfs).Metrics);
        Assert.Equal(LiveUnavailableReasons.NotMatched, LiveGpuMatcher.Match(new GpuIdentity("AMD Radeon RX 7900 XTX", 0x1002), sysfs).Unavailable);

        Assert.Same(windows[0], LiveGpuMatcher.Match(new GpuIdentity(" nvidia geforce rtx 5080 laptop gpu "), windows).Metrics);
        // No GPU figures at all (macOS, a container), or only an NPU: "not available on this system".
        Assert.Equal(LiveUnavailableReasons.NoGpuMetrics, LiveGpuMatcher.Match(new GpuIdentity("Apple M4"), []).Unavailable);
        Assert.Equal(LiveUnavailableReasons.NoGpuMetrics, LiveGpuMatcher.Match(new GpuIdentity("NPU 0"), [Gpu("NPU 0", kind: "npu")]).Unavailable);
    }

    [Theory]
    [InlineData(0x10DEu, null, GpuVendors.Nvidia)]
    [InlineData(0x1002u, null, GpuVendors.Amd)]
    [InlineData(0x1022u, null, GpuVendors.Amd)]
    [InlineData(0x8086u, null, GpuVendors.Intel)]
    [InlineData(0x106Bu, null, GpuVendors.Apple)]
    [InlineData(0x5143u, null, GpuVendors.Qualcomm)]
    [InlineData(0u, "NVIDIA GeForce RTX 4060", GpuVendors.Nvidia)]
    [InlineData(0u, "AMD Radeon(TM) 890M Graphics", GpuVendors.Amd)]
    [InlineData(0u, "Intel(R) Arc(TM) A770 Graphics", GpuVendors.Intel)]
    [InlineData(0u, "Apple M4 Pro", GpuVendors.Apple)]
    [InlineData(0u, "llvmpipe (LLVM 17.0.6, 256 bits)", GpuVendors.Other)]
    [InlineData(0x1234u, null, GpuVendors.Other)]
    public void Vendors_come_from_the_pci_id_else_the_name(uint vendorId, string? name, string expected)
    {
        Assert.Equal(expected, GpuVendors.Of(vendorId, name));
        Assert.Contains(expected, GpuVendors.All);
    }

    // ---------------------------------------------------------------- all running indexing

    private static IndexProgress Run(string project, string phase, int filesDone, int files, int embeddingsDone, int embeddings, TimeSpan elapsed) => new()
    {
        RunId = Guid.NewGuid(), ProjectId = project, Phase = phase, FilesProcessed = filesDone, FilesTotal = files, EmbeddingsDone = embeddingsDone,
        EmbeddingsTotal = embeddings, StartedAt = Start - elapsed,
    };

    [Fact]
    public void All_running_indexing_weights_each_runs_percent_by_its_work_and_the_slowest_run_decides_the_time_left()
    {
        Assert.Same(LiveIndexing.None, LiveIndexing.Of([], Start));
        var alpha = Run("alpha", IndexPhases.Embedding, 100, 100, 50, 100, TimeSpan.FromSeconds(60));   // 150 of 200 in 60 s: 20 s left
        var beta = Run("beta", IndexPhases.Indexing, 10, 100, 0, 0, TimeSpan.FromSeconds(10));          // 10 of 100 in 10 s: 90 s left
        var done = Run("gamma", IndexPhases.Completed, 5, 5, 0, 0, TimeSpan.FromSeconds(5));
        var combined = LiveIndexing.Of([beta, alpha, done], Start);
        Assert.Equal(2, combined.Runs);
        Assert.Equal(["alpha", "beta"], combined.ProjectIds);
        Assert.Equal(160, combined.Done);
        Assert.Equal(300, combined.Total);
        // Each run's percent weighted by the seconds it takes in all (60 + 20 s and 10 + 90 s), not one share per run.
        Assert.Equal((75.0 * 80 + 10.0 * 100) / 180, combined.Percent, 6);
        Assert.Equal(TimeSpan.FromSeconds(90), combined.Remaining);
        // Each run's own percent is the indexing page's; one run combined is that run.
        Assert.Equal(alpha.Percent, LiveIndexing.Of([alpha], Start).Percent, 6);

        // A run still scanning (nothing known) or just started has no pace yet: the time left is unknown, the percent still shown.
        var scanning = Run("delta", IndexPhases.Scanning, 0, 0, 0, 0, TimeSpan.FromSeconds(30));
        Assert.Null(LiveIndexing.Of([alpha, scanning], Start).Remaining);
        Assert.Null(LiveIndexing.Of([Run("eps", IndexPhases.Indexing, 5, 10, 0, 0, TimeSpan.FromSeconds(1))], Start).Remaining);
        Assert.Equal(TimeSpan.Zero, LiveIndexing.RemainingOf(10, 10, TimeSpan.FromMinutes(1)));
    }

    // ---------------------------------------------------------------- embedding calls in flight

    [Fact]
    public void Embedding_calls_in_flight_and_recent_queries_are_tracked_per_profile_and_wake_live_views_only_when_starting()
    {
        var clock = new ManualTimeProvider(Start);
        var activity = new EmbeddingActivity(clock);
        var wakes = 0;
        activity.Changed += () => wakes++;
        Assert.Same(EmbeddingActivitySnapshot.Idle, activity.Of("default"));

        var first = activity.Begin("default", EmbeddingPurpose.Passage);
        var second = activity.Begin("default", EmbeddingPurpose.Passage);
        Assert.Equal(1, wakes);
        Assert.Equal(2, activity.Of("default").PassagesInFlight);
        Assert.True(activity.AnyInFlight);
        first.Dispose();
        first.Dispose();
        second.Dispose();
        Assert.Equal(0, activity.Of("default").PassagesInFlight);
        Assert.False(activity.AnyInFlight);

        for (var i = 0; i < 3; i++) activity.Begin("default", EmbeddingPurpose.Query).Dispose();
        var now = activity.Of("default");
        Assert.Equal(3, now.QueriesLastMinute);
        Assert.True(now.RecentQuery(clock.GetUtcNow(), ModelLiveUsageService.QueryWindow));
        clock.Advance(TimeSpan.FromSeconds(30));
        Assert.False(activity.Of("default").RecentQuery(clock.GetUtcNow(), ModelLiveUsageService.QueryWindow));
        Assert.Equal(3, activity.Of("default").QueriesLastMinute);
        clock.Advance(TimeSpan.FromSeconds(31));
        Assert.Equal(0, activity.Of("default").QueriesLastMinute);
        Assert.Equal(EmbeddingActivitySnapshot.Idle.PassagesInFlight, activity.Of("other").PassagesInFlight);
    }

    [Fact]
    public async Task The_metered_provider_marks_its_profile_busy_while_a_call_runs()
    {
        var activity = new EmbeddingActivity();
        var gate = new TaskCompletionSource();
        var inner = new BlockingProvider(gate.Task);
        var provider = new MeteredEmbeddingProvider(inner, "default", activity);
        var call = provider.EmbedAsync(["a", "b"], EmbeddingPurpose.Passage, CancellationToken.None);
        await inner.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(1, activity.Of("default").PassagesInFlight);
        gate.SetResult();
        await call;
        Assert.Equal(0, activity.Of("default").PassagesInFlight);
        Assert.NotNull(activity.Of("default").LastPassageAt);
    }

    private sealed class BlockingProvider(Task release) : IEmbeddingProvider
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string ModelKey => "test@1";
        public int Dimensions => 2;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await release;
            return inputs.Select(_ => new float[] { 1, 0 }).ToList();
        }
    }

    // ---------------------------------------------------------------- the live service

    private sealed class FixedProbe : IResourceProbe
    {
        public IReadOnlyList<GpuMetrics> Gpus { get; set; } = [];

        public ResourceSnapshot Sample(string dataDirectory) => new()
        {
            Platform = "windows", Architecture = "x64", OperatingSystem = "test", Runtime = "test",
            Cpu = new CpuMetrics { LogicalCores = 8, HostPercent = 50, ProcessPercent = 12.5 },
            Memory = new MemoryMetrics { HostTotalBytes = 32L << 30, HostAvailableBytes = 16L << 30, ProcessWorkingSetBytes = 900L << 20 },
            Process = new ProcessMetrics(), Gpus = Gpus, GpuStatus = Gpus.Count > 0 ? "available" : "unavailable",
        };

        public void Dispose()
        {
        }
    }

    private static Task<TestEnvironment> EnvironmentAsync(FixedProbe probe) => TestEnvironment.CreateAsync(configureServices: services =>
    {
        services.RemoveAll<IResourceProbe>();
        services.AddSingleton<IResourceProbe>(probe);
    });

    [Fact]
    public async Task The_snapshot_says_which_profile_indexes_for_which_projects_and_what_the_machine_does()
    {
        var probe = new FixedProbe();
        await using var env = await EnvironmentAsync(probe);
        await env.CreateProjectAsync("alpha");
        await env.CreateProjectAsync("beta");
        var service = env.Services.GetRequiredService<ModelLiveUsageService>();

        // Idle and no system sample yet: nothing in use, the machine's figures "monitoring off" rather than 0.
        var idle = await service.GetAsync();
        Assert.False(idle.Active);
        var profile = Assert.Single(idle.Embeddings);
        Assert.False(profile.InUse);
        Assert.Equal(LiveDeviceKinds.Server, profile.Device.Kind);
        Assert.Equal(LiveUnavailableReasons.MonitoringOff, idle.System.Unavailable);
        Assert.Null(idle.System.ProcessCpuPercent);

        // Indexing alpha (the default profile, which beta also uses), with writes into its database and a system sample.
        env.Services.GetRequiredService<ResourceMonitor>().SampleNow();
        env.Services.GetRequiredService<IIndexProgressTracker>().Report(new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "alpha", Phase = IndexPhases.Indexing, FilesTotal = 10, FilesProcessed = 4, StartedAt = DateTimeOffset.UtcNow.AddSeconds(-8),
        });
        env.Services.GetRequiredService<KnowledgeWriteMeter>().Record("alpha", 500, 50_000);
        env.Services.GetRequiredService<KnowledgeWriteMeter>().Record("other", 70, 7_000);
        await Task.Delay(1100);
        service.Invalidate();
        var busy = await service.GetAsync();
        Assert.True(busy.Active);
        var usage = Assert.Single(busy.Embeddings);
        Assert.True(usage.InUse);
        Assert.Equal(["alpha"], usage.Indexing.ProjectIds);
        Assert.Equal(40, usage.Indexing.Percent, 6);
        Assert.NotNull(usage.Indexing.Remaining);
        Assert.Equal(busy.Indexing.Percent, usage.Indexing.Percent, 6);
        Assert.True(usage.Writes.Writing);
        Assert.Equal(500 / (double)KnowledgeWriteMeter.WindowSeconds, usage.Writes.RowsPerSecond, 6);
        Assert.Equal(570 / (double)KnowledgeWriteMeter.WindowSeconds, busy.Writes.RowsPerSecond, 6);
        Assert.Equal(12.5, busy.System.ProcessCpuPercent);
        Assert.Equal(900L << 20, busy.System.ProcessWorkingSetBytes);
        Assert.Null(busy.System.Unavailable);

        env.Services.GetRequiredService<IIndexProgressTracker>().Complete("alpha");
        service.Invalidate();
        Assert.False(Assert.Single((await service.GetAsync()).Embeddings).Indexing.Running);
    }

    [Fact]
    public async Task A_local_model_shows_its_planned_or_loaded_device_and_that_gpus_load_or_why_not()
    {
        var probe = new FixedProbe();
        await using var env = await EnvironmentAsync(probe);
        await env.WithScopeAsync(async sp =>
        {
            var profiles = sp.GetRequiredService<IEmbeddingProfileStore>();
            var profile = (await profiles.GetDefaultAsync())!;
            profile.Provider = "onnx";
            profile.Model = ModelCatalog.DefaultModelId;
            await profiles.SaveAsync(profile);
            return 0;
        });
        var service = env.Services.GetRequiredService<ModelLiveUsageService>();
        env.Services.GetRequiredService<ResourceMonitor>().SampleNow();

        // The int8 default model runs on the CPU (planned: not loaded yet), with its memory estimate; no GPU figures are asked for.
        var usage = Assert.Single((await service.GetAsync()).Embeddings);
        Assert.True(usage.Local);
        Assert.Equal(LiveDeviceKinds.Cpu, usage.Device.Kind);
        Assert.False(usage.Device.Loaded);
        Assert.Null(usage.GpuUnavailable);
        Assert.Equal(2 * ModelCatalog.Find(ModelCatalog.DefaultModelId)!.TotalBytes, usage.ModelMemoryBytes);

        // A snapshot whose GPU cannot be found among the system monitor's GPUs says so; a matching one shows its load.
        var snapshot = new LiveUsageSnapshot
        {
            Gpus = [Gpu("NVIDIA GeForce RTX 5080 Laptop GPU", luid: "0x00000000_0x0000b222", busy: 73)],
            ChatDevices = [new GpuDevice { Index = 0, Name = "NVIDIA GeForce RTX 5080 Laptop GPU", VendorId = 0x10DE, Uuid = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", Luid = "0x00000000_0x0000b222" }],
        };
        var (device, match) = snapshot.ChatGpu("uuid:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "NVIDIA GeForce RTX 5080 Laptop GPU");
        Assert.Equal(GpuVendors.Nvidia, device.Vendor);
        Assert.Equal(73, match.Metrics?.UtilizationPercent);
        var (_, missing) = snapshot.ChatGpu("uuid:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "AMD Radeon RX 7900 XTX");
        Assert.Null(missing.Metrics);
        Assert.Equal(LiveUnavailableReasons.NotMatched, missing.Unavailable);
        var (_, off) = (snapshot with { System = new LiveSystem { Unavailable = LiveUnavailableReasons.MonitoringOff } }).ChatGpu(null, "NVIDIA GeForce RTX 5080 Laptop GPU");
        Assert.Equal(LiveUnavailableReasons.MonitoringOff, off.Unavailable);
    }

    [Fact]
    public async Task The_snapshot_is_shared_for_a_moment_and_built_without_a_query_per_tick()
    {
        var probe = new FixedProbe();
        await using var env = await EnvironmentAsync(probe);
        var service = env.Services.GetRequiredService<ModelLiveUsageService>();
        var first = await service.GetAsync();
        var second = await service.GetAsync();
        Assert.Same(first, second);
        await Task.Delay(ModelLiveUsageService.ShareFor + TimeSpan.FromMilliseconds(100));
        Assert.NotSame(first, await service.GetAsync());
    }
}
