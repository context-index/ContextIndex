// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.CompilerServices;
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>A fake Vulkan probe: returns a fixed result and counts the probes.</summary>
public sealed class FakeGpuProbe(GpuProbeResult result) : IGpuProbe
{
    public int Probes { get; private set; }
    public GpuProbeResult Result { get; set; } = result;
    public GpuProbeResult? Last { get; private set; }

    public Task<GpuProbeResult> ProbeAsync(bool refresh = false, CancellationToken cancellationToken = default)
    {
        if (!refresh && Last is not null) return Task.FromResult(Last);
        Probes++;
        Last = Result;
        return Task.FromResult(Result);
    }
}

/// <summary>
/// A clock that only moves when the fake native layer generates a token (by that token's delay): the GPU self-test measures the configured
/// speeds exactly, however loaded the machine is (no wall-clock timing). Measurements assume one generation at a time, as in the self-test.
/// </summary>
public sealed class TokenClock : TimeProvider
{
    private long ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Interlocked.Read(ref ticks);
    public void Advance(TimeSpan by) => Interlocked.Add(ref ticks, by.Ticks);
}

/// <summary>
/// A fake native layer: the "Vulkan build" registers the given ggml devices (or fails to load and the CPU build is used); models generate
/// ten tokens with a per-token delay that differs between GPU and CPU (also added to <see cref="Clock"/>, which the backend's self-test reads);
/// loads and tokens can be made to fail.
/// </summary>
public sealed class FakeLlamaRuntime : ILlamaRuntime
{
    /// <summary>The last generation's prompt and options.</summary>
    public (string Prompt, LlamaGenerateOptions Options)? LastGeneration { get; private set; }

    /// <summary>Pass to the backend (<c>time:</c>) to make the self-test's speed comparison deterministic.</summary>
    public TokenClock Clock { get; } = new();
    public bool VulkanBuildAvailable { get; set; } = true;
    public LlamaNativeInfo? Native { get; private set; }
    /// <summary>False: the Vulkan build cannot be loaded (missing vulkan-1 / libvulkan) and LLamaSharp falls back to the CPU build.</summary>
    public bool VulkanLoads { get; set; } = true;
    public List<LlamaDevice> VulkanDevices { get; } = [];
    public bool? InitializedWithVulkan { get; private set; }
    public IReadOnlyList<int> Visible { get; private set; } = [];
    public List<LlamaLoadOptions> Loads { get; } = [];
    /// <summary>The options of every generation (CPU or GPU, threads), in order.</summary>
    public List<LlamaGenerateOptions> Generations { get; } = [];
    public Func<LlamaLoadOptions, Exception?> LoadFailure { get; set; } = _ => null;
    public Func<LlamaLoadOptions, bool> ReadsImages { get; set; } = _ => true;
    /// <summary>(token index, on the GPU) → exception to throw instead of the token.</summary>
    public Func<int, bool, Exception?> TokenFailure { get; set; } = (_, _) => null;
    public TimeSpan GpuTokenDelay { get; set; } = TimeSpan.FromMilliseconds(1);
    public TimeSpan CpuTokenDelay { get; set; } = TimeSpan.FromMilliseconds(40);
    /// <summary>Tokens of one answer (at most the request's limit).</summary>
    public int TokensPerAnswer { get; set; } = 10;
    /// <summary>
    /// (generation index on this device kind, token index, on the GPU) → the token's delay instead of the fixed one (null: the fixed one):
    /// simulates one-time work such as CUDA compiling its kernels during the first GPU answer.
    /// </summary>
    public Func<int, int, bool, TimeSpan?> TokenDelayAt { get; set; } = (_, _, _) => null;
    public long FreeAfterLoad { get; set; } = 9L << 30;

    /// <summary>The acceleration pack's answer when the native runtime loads (null: no pack; e.g. <c>ChatNativeBackendHook.Select</c>).</summary>
    public Func<ChatNativeBackend?>? Pack { get; set; }
    /// <summary>The chat runtime's GPUs are the pack's (the native setup asks <c>ChatNativeBackendHook.Devices()</c>).</summary>
    public bool PackGpus { get; set; }
    /// <summary>False: the pack's build is chosen but lists no GPU (a missing vendor library, a driver that is too old).</summary>
    public bool PackLoads { get; set; } = true;
    /// <summary>The ggml devices the pack's build registers ("CUDA0", ...).</summary>
    public List<LlamaDevice> PackDevices { get; } = [];

    /// <summary>Like <c>LlamaSession.ConfigureNative</c>: the choice of <see cref="LlamaNativeSelection"/>, then the build it loads.</summary>
    public LlamaNativeInfo Initialize(bool preferVulkan, IReadOnlyList<int> visibleVulkanDevices, ILogger logger)
    {
        if (Native is not null) return Native;
        InitializedWithVulkan = preferVulkan;
        Visible = visibleVulkanDevices;
        var cpu = new LlamaDevice("CPU", "Test CPU", "cpu", 0, 0);
        var choice = LlamaNativeSelection.Choose(preferVulkan, PackGpus, Pack ?? (() => null));
        Native = choice.Pack is { } pack
            ? PackLoads
                ? new LlamaNativeInfo { Description = $"llama.cpp {pack.Name} (acceleration pack)", Devices = [cpu, .. PackDevices], PackBackend = pack.Name }
                : new LlamaNativeInfo
                {
                    Description = "llama.cpp CPU (AVX2)", Devices = [cpu], PackBackend = pack.Name,
                    PackFailure = $"the {pack.Name} build of the acceleration pack lists no GPU (native runtime: llama.cpp CPU (AVX2))",
                }
            : choice.Vulkan && VulkanLoads
                ? new LlamaNativeInfo { Vulkan = true, Description = "llama.cpp Vulkan (CPU AVX2)", Devices = [cpu, .. VulkanDevices], VisibleVulkanDevices = visibleVulkanDevices }
                : new LlamaNativeInfo { Vulkan = false, Description = "llama.cpp CPU (AVX2)", Devices = [cpu], PackFailure = choice.PackFailure };
        return Native;
    }

    public IReadOnlyList<LlamaDevice> Devices() =>
        Native is null ? [] : Native.Devices.Select(d => d.IsVulkan && Loads.Any(l => l.Device == d.Name) ? d with { FreeBytes = FreeAfterLoad } : d).ToList();

    public Task<ILlamaModel> LoadAsync(LlamaLoadOptions options, ILogger logger, CancellationToken cancellationToken)
    {
        Loads.Add(options);
        if (LoadFailure(options) is { } failure) throw failure;
        return Task.FromResult<ILlamaModel>(Track(new FakeModel(this, options)));
    }

    /// <summary>Progress ticks of llama.cpp's callback per load (0: the callback never fires), each after <see cref="TickDelay"/>.</summary>
    public int ProgressTicks { get; set; }
    public TimeSpan TickDelay { get; set; } = TimeSpan.FromMilliseconds(1);
    /// <summary>Ticks delivered (all loads) and loads the callback stopped (it returned false: cancelled).</summary>
    public int TicksDelivered;
    public int StoppedByCallback;

    /// <summary>
    /// Like llama.cpp: the callback is called synchronously on the loading thread (0..1 in <see cref="ProgressTicks"/> steps); when it returns
    /// false the load is aborted (LLamaSharp then throws a cancellation).
    /// </summary>
    public async Task<ILlamaModel> LoadAsync(LlamaLoadOptions options, IModelLoadProgress? progress, ILogger logger, CancellationToken cancellationToken)
    {
        if (progress is null || ProgressTicks <= 0) return await LoadAsync(options, logger, cancellationToken);
        lock (Loads) Loads.Add(options);
        if (LoadFailure(options) is { } failure) throw failure;
        await Task.Factory.StartNew(() =>
        {
            for (var i = 1; i <= ProgressTicks; i++)
            {
                Thread.Sleep(TickDelay);
                Interlocked.Increment(ref TicksDelivered);
                if (!progress.Report(i / (double)ProgressTicks))
                {
                    Interlocked.Increment(ref StoppedByCallback);
                    throw new OperationCanceledException("llama.cpp stopped loading: the progress callback returned false.");
                }
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        return Track(new FakeModel(this, options));
    }

    /// <summary>Every model this runtime loaded (disposed ones included): a cancelled load must leave none undisposed.</summary>
    public List<ILlamaModel> Created { get; } = [];

    /// <summary>The loaded models that were not disposed.</summary>
    public int Undisposed
    {
        get
        {
            lock (Created) return Created.Count(m => m is FakeModel { Disposed: false });
        }
    }

    private ILlamaModel Track(ILlamaModel model)
    {
        lock (Created) Created.Add(model);
        return model;
    }

    private sealed class FakeModel(FakeLlamaRuntime runtime, LlamaLoadOptions options) : ILlamaModel
    {
        public string Path => options.Path;
        public int GpuLayers => options.GpuLayers;
        public string? Device => options.Device;
        public bool ReadsImages => runtime.ReadsImages(options);
        public int LayerCount => 36;
        public bool Disposed { get; private set; }
        public int CountTokens(string text) => TokenEstimator.Estimate(text);
        public string ApplyTemplate(IReadOnlyList<ChatPromptMessage> messages) => string.Join("\n", messages.Select(m => m.Content));

        public async IAsyncEnumerable<string> GenerateAsync(string prompt, LlamaGenerateOptions generate, GenerationRequest request, GenerationStats stats,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            ObjectDisposedException.ThrowIf(Disposed, this);
            int generation;
            lock (runtime.Generations)
            {
                generation = runtime.Generations.Count(g => g.Gpu == generate.Gpu);
                runtime.Generations.Add(generate);
            }
            stats.PromptTokens = CountTokens(prompt);
            runtime.LastGeneration = (prompt, generate);
            for (var i = 0; i < Math.Min(runtime.TokensPerAnswer, request.MaxOutputTokens); i++)
            {
                var simulated = runtime.TokenDelayAt(generation, i, generate.Gpu);
                var delay = simulated ?? (generate.Gpu ? runtime.GpuTokenDelay : runtime.CpuTokenDelay);
                // A simulated delay only moves the token clock (seconds of compilation without waiting for them).
                await Task.Delay(simulated is null ? delay : TimeSpan.FromMilliseconds(1), cancellationToken);
                runtime.Clock.Advance(delay);
                if (runtime.TokenFailure(i, generate.Gpu) is { } failure) throw failure;
                stats.CompletionTokens++;
                yield return $"t{i} ";
            }
        }

        public void Dispose() => Disposed = true;
    }
}

/// <summary>An in-memory model store with the Qwen3 4B catalog model.</summary>
public sealed class FakeModelStore(string directory) : IChatModelStore
{
    public static readonly ChatCatalogModel Qwen = ChatModelCatalog.Find("qwen3-4b-q4km")!;
    public string ModelsDirectory => directory;

    public IReadOnlyList<InstalledChatModel> List() =>
    [
        new()
        {
            Id = Qwen.Id, DisplayName = Qwen.DisplayName, FileName = Qwen.FileName, FilePath = Path.Combine(directory, Qwen.Id, Qwen.FileName), SizeBytes = Qwen.SizeBytes,
            Source = ChatModelSources.Catalog, CatalogId = Qwen.Id, Verified = true,
        },
    ];

    public InstalledChatModel? Find(string id) => List().FirstOrDefault(m => m.Id == id);
}

/// <summary>
/// GPU selection, fit and fallbacks without a GPU: the planner over the hardware matrix (no device, iGPU only, small and large dGPU, two
/// dGPUs) and the backend with a faked native layer (initialization failure, failed load, device lost during an answer, a self-test slower
/// than the CPU, a crash marker, retry).
/// </summary>
public sealed class ChatGpuUnitTests : IDisposable
{
    private const long Gb = 1L << 30;
    private static readonly ChatModelRef Model = new("local", FakeModelStore.Qwen.Id);
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-gpu-" + Guid.NewGuid().ToString("N"));
    private static readonly SystemMemory Roomy = new(32 * Gb, 20 * Gb);

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }

    private static GpuDevice Discrete(int index, string name, long memory, long? free = null) =>
        new() { Index = index, Name = name, Kind = GpuDeviceKind.Discrete, MemoryBytes = memory, FreeMemoryBytes = free ?? memory - Gb, ApiVersion = "1.4.0", VendorId = 0x1234, DeviceId = (uint)index };

    private static GpuDevice Integrated(int index, string name, long memory, long? free = null) =>
        new() { Index = index, Name = name, Kind = GpuDeviceKind.Integrated, MemoryBytes = memory, FreeMemoryBytes = free, ApiVersion = "1.3.0", VendorId = 0x5678 };

    private static GpuProbeResult Probe(params GpuDevice[] devices) => new() { LoaderFound = true, InstanceVersion = "1.4.0", Devices = devices };

    private static ChatSettings Auto => new() { Enabled = true, DefaultModel = "local:" + FakeModelStore.Qwen.Id, ContextLength = 8192 };

    private static ModelShape Qwen4B => ModelShape.Of(FakeModelStore.Qwen, FakeModelStore.Qwen.SizeBytes, 8192);

    [Fact]
    public async Task Apple_silicon_registers_the_Metal_device_with_llama_cpp()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS() && LlamaNativeRuntime.NativeRid == "osx-arm64", "Requires macOS on Apple Silicon.");
        var runtime = new LlamaNativeRuntime();
        Assert.True(runtime.GpuBuildAvailable);
        var probe = await new VulkanGpuProbe(NullLogger<VulkanGpuProbe>.Instance).ProbeAsync();
        Assert.SkipWhen(probe.Reason == GpuFallbackReasons.NoDevice, "The host has no Metal device.");
        var gpu = Assert.Single(probe.Devices);
        Assert.Equal(GpuBackends.Metal, gpu.Backend);
        var native = runtime.Initialize(false, [], NullLogger.Instance);
        Assert.Equal(GpuBackends.Metal, LlamaCppChatBackend.MapDevice(native, gpu)?.Backend);
    }

    [Theory]
    [InlineData("MTL0", GpuBackends.Metal)]
    [InlineData("CUDA0", GpuBackends.Cuda)]
    [InlineData("Vulkan0", GpuBackends.Vulkan)]
    public void Native_device_matches_the_plan_and_response_diagnostics(string name, string backend)
    {
        var device = Discrete(0, "GPU A", 16 * Gb) with { Backend = backend };
        var nativeDevice = new LlamaDevice(name, device.Name, "GPU", 12 * Gb, 16 * Gb);
        var native = new LlamaNativeInfo { Description = name, Devices = [nativeDevice], Vulkan = backend == GpuBackends.Vulkan };
        Assert.True(native.HasGpuBackend);
        Assert.Equal(nativeDevice, LlamaCppChatBackend.MapDevice(native, device));
        Assert.Null(LlamaCppChatBackend.MapDevice(native, device with { Name = "GPU B" }));
        var plan = GpuPlanner.Plan(Auto, Probe(device), Qwen4B, 12);
        Assert.True(plan.UsesGpu);
        Assert.Equal(backend, plan.Backend);
        var accelerator = GpuNames.Accelerator(nativeDevice.Backend, device.Name);
        Assert.Equal(backend + ":" + device.Name, accelerator);
        Assert.Equal(device.Name, GpuNames.DeviceOf(accelerator));
    }

    // ---- The planner over the hardware matrix ----

    [Fact]
    public void No_loader_no_device_or_only_unusable_devices_stay_on_the_cpu()
    {
        Assert.Equal(GpuFallbackReasons.NoLoader, GpuPlanner.Plan(Auto, GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader), Qwen4B, 12).Reason);
        var none = GpuPlanner.Plan(Auto, new GpuProbeResult { LoaderFound = true, Reason = GpuFallbackReasons.NoDevice }, Qwen4B, 12);
        Assert.Equal((GpuBackends.Cpu, GpuFallbackReasons.NoDevice), (none.Backend, none.Reason));
        // A software renderer and a Vulkan 1.1 GPU cannot run llama.cpp.
        var unusable = GpuPlanner.Plan(Auto, Probe(
            new GpuDevice { Index = 0, Name = "llvmpipe", Kind = GpuDeviceKind.Cpu, MemoryBytes = 8 * Gb, Supported = false },
            new GpuDevice { Index = 1, Name = "Old iGPU", Kind = GpuDeviceKind.Integrated, MemoryBytes = Gb, ApiVersion = "1.1.0", Supported = false }), Qwen4B, 12);
        Assert.False(unusable.UsesGpu);
        Assert.Equal(GpuFallbackReasons.NoDevice, unusable.Reason);
        Assert.Equal(12, unusable.Threads);
        Assert.Equal(GpuFallbackReasons.Off, GpuPlanner.Plan(Auto with { GpuAcceleration = GpuAccelerationModes.Off }, Probe(Discrete(0, "Big", 16 * Gb)), Qwen4B, 12).Reason);
    }

    [Fact]
    public void A_large_discrete_gpu_takes_the_whole_model_and_few_threads()
    {
        var plan = GpuPlanner.Plan(Auto, Probe(Discrete(0, "Big GPU", 16 * Gb, 12 * Gb)), Qwen4B, 12, system: Roomy);
        Assert.True(plan.UsesGpu);
        Assert.True(plan.AllLayers);
        Assert.Equal(37, plan.GpuLayers);
        Assert.Equal(GpuPlanner.GpuThreads, plan.Threads);
        Assert.Null(plan.Reason);
        // The estimate counts weights, the cache for the context and the compute buffers.
        Assert.InRange(plan.EstimatedGpuBytes, FakeModelStore.Qwen.SizeBytes, FakeModelStore.Qwen.SizeBytes + 2 * Gb);
        // An explicit thread count wins.
        Assert.Equal(7, GpuPlanner.Plan(Auto with { Threads = 7 }, Probe(Discrete(0, "Big GPU", 16 * Gb)), Qwen4B, 12).Threads);
    }

    [Fact]
    public void A_small_discrete_gpu_offloads_partially_or_not_at_all()
    {
        // 4 GB free: about two thirds of the layers fit after the reserve (10 %, at least 512 MB) and the compute buffers.
        var partial = GpuPlanner.Plan(Auto, Probe(Discrete(0, "4 GB GPU", 4 * Gb, 4 * Gb)), Qwen4B, 12, system: Roomy);
        Assert.True(partial.UsesGpu);
        Assert.False(partial.AllLayers);
        Assert.InRange(partial.GpuLayers, 18, 35);
        Assert.Equal(12, partial.Threads);
        // 2 GB free: fewer than half of the layers fit - rarely faster than the CPU, so the CPU is used.
        var small = GpuPlanner.Plan(Auto, Probe(Discrete(0, "2 GB GPU", 2 * Gb, 2 * Gb)), Qwen4B, 12, system: Roomy);
        Assert.Equal((GpuBackends.Cpu, GpuFallbackReasons.FewLayers), (small.Backend, small.Reason));
        Assert.Contains("2 GB GPU", small.Detail, StringComparison.Ordinal);
        // 768 MB free: not a single layer.
        Assert.Equal(GpuFallbackReasons.NoMemory, GpuPlanner.Plan(Auto, Probe(Discrete(0, "Tiny", Gb, 768L << 20)), Qwen4B, 12).Reason);
        // The administrator's number of layers is used as given.
        var forced = GpuPlanner.Plan(Auto with { GpuLayers = 8 }, Probe(Discrete(0, "2 GB GPU", 2 * Gb, 2 * Gb)), Qwen4B, 12);
        Assert.Equal((true, 8), (forced.UsesGpu, forced.GpuLayers));
    }

    [Fact]
    public void Free_memory_counts_not_the_total_and_unknown_budgets_are_conservative()
    {
        // 16 GB card with only 1.5 GB free (other programs): CPU.
        Assert.False(GpuPlanner.Plan(Auto, Probe(Discrete(0, "Busy", 16 * Gb, 1536L << 20)), Qwen4B, 12).UsesGpu);
        // Without a budget, 70 % of the heap is assumed free.
        var unknown = Discrete(0, "No budget", 10 * Gb) with { FreeMemoryBytes = null };
        Assert.Equal((long)(10 * Gb * GpuPlanner.UnknownFreeShare), GpuPlanner.Free(unknown));
        var usable = GpuPlanner.Usable(Discrete(0, "x", 20 * Gb, 10 * Gb));
        Assert.Equal(10 * Gb - Gb - GpuPlanner.ComputeBytes, usable);
        Assert.Equal(2 * Gb - GpuPlanner.ReserveBytes - GpuPlanner.ComputeBytes, GpuPlanner.Usable(Discrete(0, "y", 4 * Gb, 2 * Gb)));
    }

    [Fact]
    public void An_integrated_gpu_is_capped_by_the_free_system_memory()
    {
        // The iGPU reports 16 GB of shared memory, but only 6 GB of the 16 GB system memory are free: the OS keeps 20 % (at least 2 GB).
        var igpu = Integrated(0, "Shared iGPU", 16 * Gb, 16 * Gb);
        var tight = new SystemMemory(16 * Gb, 6 * Gb);
        Assert.Equal(6 * Gb - (long)(16 * Gb * 0.2) - GpuPlanner.ComputeBytes, GpuPlanner.Usable(igpu, system: tight));
        var plan = GpuPlanner.Plan(Auto, Probe(igpu), Qwen4B, 12, system: tight);
        Assert.True(plan.UsesGpu);
        Assert.False(plan.AllLayers);
        // Little free system memory: the CPU, and the reason says the limit is the free system memory, not the GPU-visible memory.
        var starved = GpuPlanner.Plan(Auto, Probe(igpu), Qwen4B, 12, system: new SystemMemory(16 * Gb, 3 * Gb));
        Assert.Equal((false, GpuFallbackReasons.NoSystemMemory), (starved.UsesGpu, starved.Reason));
        Assert.Contains("Shared iGPU (integrated GPU, shares the system memory): 0.0 GB usable of the free system memory (3.0 GB free of 16.0 GB", starved.Detail,
            StringComparison.Ordinal);
        Assert.Contains("16.0 GB GPU-visible", starved.Detail, StringComparison.Ordinal);
        // Without the system figures the GPU's own memory is the limit (as for a discrete GPU).
        Assert.Equal(GpuFallbackReasons.NoMemory, GpuPlanner.Plan(Auto, Probe(Integrated(0, "Tiny iGPU", Gb, 768L << 20)), Qwen4B, 12).Reason);
        // A discrete GPU is never capped by system memory.
        Assert.True(GpuPlanner.Plan(Auto, Probe(Discrete(0, "dGPU", 16 * Gb, 12 * Gb)), Qwen4B, 12, system: new SystemMemory(16 * Gb, 3 * Gb)).AllLayers);
    }

    [Fact]
    public void Auto_prefers_a_discrete_gpu_then_the_most_free_memory_and_honours_an_explicit_choice()
    {
        var igpu = Integrated(0, "Big iGPU", 24 * Gb, 20 * Gb);
        var small = Discrete(1, "Small dGPU", 8 * Gb, 6 * Gb);
        var large = Discrete(2, "Large dGPU", 12 * Gb, 10 * Gb);
        // By Vulkan device type, not by name: the discrete GPUs win over the integrated one with more memory.
        Assert.Equal("Large dGPU", GpuPlanner.Choose([igpu, small, large], null, out _)!.Name);
        // Two discrete GPUs: the most free memory, not the largest total.
        var busyLarge = large with { FreeMemoryBytes = 2 * Gb };
        Assert.Equal("Small dGPU", GpuPlanner.Choose([igpu, small, busyLarge], null, out _)!.Name);
        // Only an integrated GPU: it is used.
        Assert.Equal("Big iGPU", GpuPlanner.Choose([igpu], null, out _)!.Name);
        // The administrator's choice (case-insensitive) wins, even an integrated GPU.
        Assert.Equal("Big iGPU", GpuPlanner.Choose([igpu, small, large], "big igpu", out var missing)!.Name);
        Assert.False(missing);
        // A configured GPU that is gone: the automatic choice, with the reason.
        var plan = GpuPlanner.Plan(Auto with { GpuDevice = "eGPU (unplugged)" }, Probe(igpu, small, large), Qwen4B, 12, system: Roomy);
        Assert.Equal(("Large dGPU", GpuFallbackReasons.DeviceMissing), (plan.Device!.Name, plan.Reason));
        Assert.True(plan.UsesGpu);
    }

    [Fact]
    public void Models_without_catalog_data_use_their_gguf_header_or_go_to_the_gpu_only_as_a_whole()
    {
        var path = Path.Combine(directory, "tiny.gguf");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(path, Gguf(("general.architecture", "llama"), ("llama.block_count", 22u), ("llama.attention.head_count", 32u),
            ("llama.attention.head_count_kv", 4u), ("llama.embedding_length", 2048u), ("llama.context_length", 2048u),
            ("tokenizer.ggml.tokens", new[] { "a", "b", "c" })));
        var header = GgufHeader.TryRead(path)!;
        Assert.Equal(("llama", 22, 4, 64, 2048), (header.Architecture, header.Layers, header.KeyValueHeads, header.HeadDimension, header.ContextLength));
        var shape = ModelShape.Of(600L << 20, 2048, header.Layers, header.KeyValueHeads, header.HeadDimension);
        Assert.Equal(2L * 4 * 64 * 2 * 22 * 2048, shape.KeyValueCacheBytes);
        Assert.Null(GgufHeader.TryRead(Path.Combine(directory, "missing.gguf")));
        File.WriteAllText(Path.Combine(directory, "not.gguf"), "not a gguf file");
        Assert.Null(GgufHeader.TryRead(Path.Combine(directory, "not.gguf")));
        // Unknown layers: all or nothing.
        Assert.Equal(int.MaxValue, GpuPlanner.LayersThatFit(new ModelShape(0, Gb, Gb / 4), 4 * Gb));
        Assert.Equal(0, GpuPlanner.LayersThatFit(new ModelShape(0, 4 * Gb, Gb), 4 * Gb));
    }

    [Fact]
    public void Gpu_names_are_shortened_for_display_only_and_the_self_test_compares_with_a_tolerance()
    {
        Assert.Equal("RTX 5080", GpuNames.Short("NVIDIA GeForce RTX 5080 Laptop GPU"));
        Assert.Equal("Radeon 890M", GpuNames.Short("AMD Radeon(TM) 890M Graphics"));
        Assert.Equal("Arc A770", GpuNames.Short("Intel(R) Arc(TM) A770 Graphics"));
        Assert.Equal("UHD Graphics 770", GpuNames.Short("Intel(R) UHD Graphics 770"));
        Assert.Equal("llvmpipe (LLVM 17.0.6, 256 bits)", GpuNames.Short("llvmpipe (LLVM 17.0.6, 256 bits)"));
        Assert.Equal("vulkan:Some GPU", GpuNames.Accelerator(GpuBackends.Vulkan, "Some GPU"));
        Assert.Equal("cpu", GpuNames.Accelerator(GpuBackends.Cpu, "Some GPU"));
        Assert.Equal("Some GPU", GpuNames.DeviceOf("vulkan:Some GPU"));
        Assert.Null(GpuNames.DeviceOf("cpu"));
        Assert.True(GpuSelfTest.Compare("g", true, 20, 21).Passed);
        var slower = GpuSelfTest.Compare("g", false, 15, 21);
        Assert.Equal((false, GpuFallbackReasons.SlowerThanCpu), (slower.Passed, slower.Reason));
    }

    // ---- The backend with a faked native layer ----

    private (LlamaCppChatBackend Backend, FakeLlamaRuntime Runtime, FakeGpuProbe Probe) Create(GpuProbeResult probe, params LlamaDevice[] ggml)
    {
        var runtime = new FakeLlamaRuntime();
        runtime.VulkanDevices.AddRange(ggml);
        var gpuProbe = new FakeGpuProbe(probe);
        // The self-test reads the fake's token clock: GPU and CPU speeds are compared exactly, never by wall-clock time under load.
        var backend = new LlamaCppChatBackend(new FakeModelStore(directory), new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, runtime, gpuProbe, runtime.Clock)
        {
            SystemMemoryProvider = () => Roomy,
        };
        return (backend, runtime, gpuProbe);
    }

    private static async Task<(string Text, GenerationStats Stats)> AskAsync(LlamaCppChatBackend backend, ChatSettings? settings = null)
    {
        var stats = new GenerationStats();
        var text = new StringBuilder();
        await foreach (var piece in backend.GenerateAsync(new GenerationRequest
                       {
                           Model = Model, Messages = [new ChatPromptMessage(ChatPromptMessage.User, "hello")], Settings = settings ?? Auto, MaxOutputTokens = 32,
                       }, stats, CancellationToken.None))
            text.Append(piece);
        return (text.ToString(), stats);
    }

    private static readonly GpuDevice Rtx = Discrete(0, "Discrete Test GPU", 16 * Gb, 14 * Gb);
    private static readonly LlamaDevice RtxGgml = new("Vulkan0", "Discrete Test GPU", "gpu", 14 * Gb, 16 * Gb);

    [Fact]
    public async Task A_large_gpu_runs_the_model_after_a_passed_self_test_and_answers_say_so()
    {
        var (backend, runtime, probe) = Create(Probe(Integrated(0, "Test iGPU", 2 * Gb, 2 * Gb), Rtx with { Index = 1 }),
            new LlamaDevice("Vulkan0", "Test iGPU", "igpu", 2 * Gb, 2 * Gb), RtxGgml with { Name = "Vulkan1" });
        using var owner = backend;
        // Status calls never probe or load anything native.
        var before = await backend.DescribeAccelerationAsync(Auto, null, false, CancellationToken.None);
        Assert.Equal(0, probe.Probes);
        Assert.False(before.Probed);
        Assert.False(backend.NativeRuntimeTouched);

        var (text, stats) = await AskAsync(backend);
        Assert.StartsWith("t0 t1", text, StringComparison.Ordinal);
        Assert.Equal("vulkan:Discrete Test GPU", stats.Accelerator);
        Assert.True(runtime.InitializedWithVulkan);
        // Every usable GPU is visible to ggml; the discrete one is selected per load.
        Assert.Equal([0, 1], runtime.Visible);
        var gpuLoad = runtime.Loads.First();
        Assert.Equal(("Vulkan1", 37), (gpuLoad.Device, gpuLoad.GpuLayers));
        // The self-test loaded the model a second time on the CPU and compared.
        Assert.Contains(runtime.Loads, l => l.GpuLayers == 0 && l.Device is null);
        var status = backend.GetStatus().Acceleration!;
        Assert.Equal((GpuBackends.Vulkan, "Discrete Test GPU", 37, 37, true), (status.Backend, status.DeviceName, status.LayersOffloaded, status.TotalLayers, status.Effective));
        Assert.True(status.SelfTest!.Passed);
        Assert.True(status.SelfTest.GpuTokensPerSecond > status.SelfTest.CpuTokensPerSecond);
        Assert.Equal(5L * Gb, status.VramUsedBytes);
        Assert.Equal(Math.Min(GpuPlanner.GpuThreads, LlamaCppChatBackend.DefaultThreads()), status.Threads);
        Assert.Null(status.Reason);
        Assert.True(File.Exists(Path.Combine(directory, ".gpu-selftest.json")));
        Assert.False(File.Exists(Path.Combine(directory, ".gpu-init")));
    }

    [Fact]
    public async Task No_vulkan_loader_keeps_the_cpu_build_and_never_tries_the_vulkan_library()
    {
        var (backend, runtime, _) = Create(GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader, "vulkan-1.dll was not found."));
        using var owner = backend;
        var (text, stats) = await AskAsync(backend);
        Assert.NotEmpty(text);
        Assert.Equal("cpu", stats.Accelerator);
        Assert.False(runtime.InitializedWithVulkan);
        var status = backend.GetStatus().Acceleration!;
        Assert.Equal((GpuBackends.Cpu, GpuFallbackReasons.NoLoader), (status.Backend, status.Reason));
        Assert.Equal(LlamaCppChatBackend.DefaultThreads(), status.Threads);
        Assert.All(runtime.Loads, l => Assert.Equal(0, l.GpuLayers));
    }

    [Fact]
    public async Task A_build_without_the_vulkan_backend_and_the_off_setting_never_probe()
    {
        var (backend, runtime, probe) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        runtime.VulkanBuildAvailable = false;
        await AskAsync(backend);
        Assert.Equal(0, probe.Probes);
        Assert.Equal(GpuFallbackReasons.NoBackend, backend.GetStatus().Acceleration!.Reason);

        var (off, offRuntime, offProbe) = Create(Probe(Rtx), RtxGgml);
        using var owner2 = off;
        await AskAsync(off, Auto with { GpuAcceleration = GpuAccelerationModes.Off });
        Assert.Equal(0, offProbe.Probes);
        Assert.False(offRuntime.InitializedWithVulkan);
        Assert.Equal(GpuFallbackReasons.Off, off.GetStatus().Acceleration!.Reason);
        // GPU switched on later in the same process: the CPU build stays until a restart.
        await AskAsync(off, Auto);
        Assert.Equal(GpuFallbackReasons.RestartRequired, off.GetStatus().Acceleration!.Reason);
    }

    [Fact]
    public async Task A_vulkan_build_that_cannot_load_or_initialize_the_device_falls_back_to_the_cpu()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        runtime.VulkanLoads = false;
        var (_, stats) = await AskAsync(backend);
        Assert.Equal("cpu", stats.Accelerator);
        Assert.Equal(GpuFallbackReasons.LibraryFailed, backend.GetStatus().Acceleration!.Reason);

        // The Vulkan build loads, but ggml registers no GPU (device initialization failed).
        var (noDevice, _, _) = Create(Probe(Rtx));
        using var owner2 = noDevice;
        var (_, noDeviceStats) = await AskAsync(noDevice);
        Assert.Equal("cpu", noDeviceStats.Accelerator);
        Assert.Equal(GpuFallbackReasons.DeviceInitFailed, noDevice.GetStatus().Acceleration!.Reason);
    }

    [Fact]
    public async Task A_failing_gpu_load_loads_the_model_on_the_cpu()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        runtime.LoadFailure = options => options.GpuLayers > 0 ? new InvalidOperationException("ErrorOutOfDeviceMemory") : null;
        var (text, stats) = await AskAsync(backend);
        Assert.NotEmpty(text);
        Assert.Equal("cpu", stats.Accelerator);
        var status = backend.GetStatus().Acceleration!;
        Assert.Equal((GpuFallbackReasons.LoadFailed, "ErrorOutOfDeviceMemory"), (status.Reason, status.ReasonDetail));
        Assert.True(status.CanRetry);

        // Remembered: the next process never shows the device to llama.cpp again (a device the driver could not create stays untouched).
        var (again, againRuntime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner2 = again;
        Assert.Equal("cpu", (await AskAsync(again)).Stats.Accelerator);
        Assert.False(againRuntime.InitializedWithVulkan);
        Assert.Equal(GpuFallbackReasons.LoadFailed, again.GetStatus().Acceleration!.Reason);
        Assert.Contains("ErrorOutOfDeviceMemory", again.GetStatus().Acceleration!.ReasonDetail, StringComparison.Ordinal);
        // With a second, working GPU the automatic choice skips the failed one.
        var other = Discrete(1, "Second Test GPU", 8 * Gb, 7 * Gb);
        var (both, bothRuntime, _) = Create(Probe(Rtx, other), new LlamaDevice("Vulkan0", "Second Test GPU", "gpu", 7 * Gb, 8 * Gb));
        using var owner3 = both;
        Assert.Equal("vulkan:Second Test GPU", (await AskAsync(both)).Stats.Accelerator);
        Assert.Equal([1], bothRuntime.Visible);
    }

    [Fact]
    public async Task A_gpu_slower_than_the_cpu_in_the_self_test_is_remembered_until_retry()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        // Measured on the token clock: exact, also on a loaded machine.
        runtime.GpuTokenDelay = TimeSpan.FromMilliseconds(30);
        runtime.CpuTokenDelay = TimeSpan.FromMilliseconds(1);
        var (_, stats) = await AskAsync(backend);
        Assert.Equal("cpu", stats.Accelerator);
        var status = backend.GetStatus().Acceleration!;
        Assert.Equal(GpuFallbackReasons.SlowerThanCpu, status.Reason);
        Assert.False(status.SelfTest!.Passed);
        Assert.Contains("Discrete Test GPU", status.ReasonDetail, StringComparison.Ordinal);
        backend.Dispose();

        // Another process (a restart) remembers the verdict: no GPU load, no second self-test.
        var (again, againRuntime, _) = Create(Probe(Rtx), RtxGgml);
        await AskAsync(again);
        Assert.All(againRuntime.Loads, l => Assert.Equal(0, l.GpuLayers));
        Assert.Equal(GpuFallbackReasons.SlowerThanCpu, again.GetStatus().Acceleration!.Reason);
        // The administrator retries: the verdict is forgotten and the next load tests the GPU again.
        againRuntime.GpuTokenDelay = TimeSpan.FromMilliseconds(1);
        await again.RetryGpuAsync(Auto, CancellationToken.None);
        Assert.False(File.Exists(Path.Combine(directory, ".gpu-selftest.json")));
        again.Dispose();
        var (third, thirdRuntime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = third;
        Assert.Equal("vulkan:Discrete Test GPU", (await AskAsync(third)).Stats.Accelerator);
    }

    [Fact]
    public async Task One_time_kernel_compilation_in_the_first_gpu_answer_is_a_warm_up_and_never_makes_the_gpu_slower_than_the_cpu()
    {
        // Like a CUDA build without native code for the GPU: the driver compiles the kernels during the first GPU answer (seconds per token),
        // then the GPU is many times faster than the CPU.
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        runtime.GpuTokenDelay = TimeSpan.FromMilliseconds(5);
        runtime.CpuTokenDelay = TimeSpan.FromMilliseconds(40);
        runtime.TokenDelayAt = (generation, _, gpu) => gpu && generation == 0 ? TimeSpan.FromSeconds(3) : null;
        var (_, stats) = await AskAsync(backend);
        Assert.Equal("vulkan:Discrete Test GPU", stats.Accelerator);
        var test = backend.GetStatus().Acceleration!.SelfTest!;
        Assert.True(test.Passed);
        Assert.Equal(200, test.GpuTokensPerSecond);
        Assert.Equal(25, test.CpuTokensPerSecond);
        Assert.Null(backend.GetStatus().Acceleration!.Reason);
    }

    [Fact]
    public async Task A_single_stall_during_the_measured_gpu_answer_does_not_count()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        runtime.GpuTokenDelay = TimeSpan.FromMilliseconds(5);
        runtime.CpuTokenDelay = TimeSpan.FromMilliseconds(100);
        // A kernel the warm-up did not reach compiles at the measured answer's third token: the median time between tokens ignores it.
        runtime.TokenDelayAt = (generation, token, gpu) => gpu && generation == 1 && token == 2 ? TimeSpan.FromSeconds(20) : null;
        var (_, stats) = await AskAsync(backend);
        Assert.Equal("vulkan:Discrete Test GPU", stats.Accelerator);
        Assert.Equal(200, backend.GetStatus().Acceleration!.SelfTest!.GpuTokensPerSecond);
    }

    [Fact]
    public async Task A_gpu_that_looks_slower_once_is_measured_again_and_kept_when_the_second_measurement_is_fast()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        runtime.GpuTokenDelay = TimeSpan.FromMilliseconds(5);
        runtime.CpuTokenDelay = TimeSpan.FromMilliseconds(100);
        // The whole first measured answer is slow (the warm-up and the measurement both hit one-time work): the second measurement counts.
        runtime.TokenDelayAt = (generation, _, gpu) => gpu && generation <= 1 ? TimeSpan.FromSeconds(1) : null;
        var (_, stats) = await AskAsync(backend);
        Assert.Equal("vulkan:Discrete Test GPU", stats.Accelerator);
        Assert.Equal(200, backend.GetStatus().Acceleration!.SelfTest!.GpuTokensPerSecond);
        // Warm-up, first measurement, second measurement on the GPU (before the answer itself).
        Assert.True(runtime.Generations.Count(g => g.Gpu) >= 3);
    }

    [Fact]
    public async Task A_consistently_slow_gpu_goes_to_the_cpu_after_the_warm_up_and_a_second_measurement()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        runtime.GpuTokenDelay = TimeSpan.FromMilliseconds(30);
        runtime.CpuTokenDelay = TimeSpan.FromMilliseconds(13);
        var (_, stats) = await AskAsync(backend);
        Assert.Equal("cpu", stats.Accelerator);
        var status = backend.GetStatus().Acceleration!;
        Assert.Equal(GpuFallbackReasons.SlowerThanCpu, status.Reason);
        Assert.Equal("Discrete Test GPU: 33.3 tokens/s on the GPU, 76.9 tokens/s on the CPU.", status.ReasonDetail);
        // Warm-up and two measurements on the GPU, one on the CPU; the answer itself runs on the CPU.
        Assert.Equal(3, runtime.Generations.Count(g => g.Gpu));
    }

    [Fact]
    public async Task Too_few_tokens_to_compare_keep_the_gpu()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        runtime.GpuTokenDelay = TimeSpan.FromMilliseconds(30);
        runtime.CpuTokenDelay = TimeSpan.FromMilliseconds(1);
        // The model stops after four tokens: three times between tokens are not enough to send the GPU to the CPU.
        runtime.TokensPerAnswer = 4;
        var (_, stats) = await AskAsync(backend);
        Assert.Equal("vulkan:Discrete Test GPU", stats.Accelerator);
        var test = backend.GetStatus().Acceleration!.SelfTest!;
        Assert.True(test.Passed);
        Assert.Contains("too few tokens", test.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_CUDA_kernel_cache_is_kept_in_the_data_folder_unless_the_operator_set_one()
    {
        var saved = (Path: Environment.GetEnvironmentVariable("CUDA_CACHE_PATH"), Size: Environment.GetEnvironmentVariable("CUDA_CACHE_MAXSIZE"));
        try
        {
            var cache = Path.Combine(directory, LlamaNativeRuntime.CudaCacheFolder);
            Environment.SetEnvironmentVariable("CUDA_CACHE_PATH", "/operator/cache");
            Environment.SetEnvironmentVariable("CUDA_CACHE_MAXSIZE", null);
            LlamaSession.ConfigureCudaCache(cache, NullLogger.Instance);
            Assert.Equal(("/operator/cache", null), (Environment.GetEnvironmentVariable("CUDA_CACHE_PATH"), Environment.GetEnvironmentVariable("CUDA_CACHE_MAXSIZE")));
            Assert.False(Directory.Exists(cache));

            Environment.SetEnvironmentVariable("CUDA_CACHE_PATH", null);
            LlamaSession.ConfigureCudaCache(cache, NullLogger.Instance);
            Assert.True(Directory.Exists(cache));
            Assert.Equal(cache, Environment.GetEnvironmentVariable("CUDA_CACHE_PATH"));
            Assert.Equal("4294967296", Environment.GetEnvironmentVariable("CUDA_CACHE_MAXSIZE"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("CUDA_CACHE_PATH", saved.Path);
            Environment.SetEnvironmentVariable("CUDA_CACHE_MAXSIZE", saved.Size);
        }
    }

    [Fact]
    public void Speed_is_one_token_per_median_time_between_tokens()
    {
        Assert.Equal(0, GpuSelfTest.TokensPerSecond([]));
        Assert.Equal(10, GpuSelfTest.TokensPerSecond([0.1, 0.1, 30, 0.1, 0.1]), 6);
        Assert.Equal(4, GpuSelfTest.TokensPerSecond([0.2, 0.3]), 6);
        Assert.False(GpuSelfTest.Compare("g", true, 1, 10).Passed);
        Assert.True(GpuSelfTest.Compare("g", true, 1, 10, conclusive: false).Passed);
    }

    [Theory]
    // GPU and CPU per-token delays in ms: within the tolerance (GPU at most 10 % slower) the GPU is kept, beyond it the CPU is chosen.
    [InlineData(10, 10, true)]
    [InlineData(11, 10, true)]
    [InlineData(12, 10, false)]
    public async Task The_self_test_compares_the_measured_speeds_exactly_against_the_tolerance(int gpuMs, int cpuMs, bool keepsGpu)
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        runtime.GpuTokenDelay = TimeSpan.FromMilliseconds(gpuMs);
        runtime.CpuTokenDelay = TimeSpan.FromMilliseconds(cpuMs);
        var (_, stats) = await AskAsync(backend);
        var test = backend.GetStatus().Acceleration!.SelfTest!;
        Assert.Equal(Math.Round(1000.0 / gpuMs, 1), test.GpuTokensPerSecond);
        Assert.Equal(Math.Round(1000.0 / cpuMs, 1), test.CpuTokensPerSecond);
        Assert.Equal(keepsGpu, test.Passed);
        Assert.Equal(keepsGpu ? "vulkan:Discrete Test GPU" : "cpu", stats.Accelerator);
    }

    [Fact]
    public async Task A_device_lost_during_an_answer_ends_it_clearly_and_the_next_answer_runs_on_the_cpu()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        await AskAsync(backend);
        Assert.True(backend.GetStatus().Acceleration!.UsesGpu);
        runtime.TokenFailure = (index, gpu) => gpu && index == 3 ? new InvalidOperationException("ErrorDeviceLost") : null;
        var failure = await Assert.ThrowsAsync<ChatModelUnavailableException>(() => AskAsync(backend));
        Assert.Contains("GPU failed during this answer", failure.Message, StringComparison.Ordinal);
        Assert.Contains("next answer runs on the CPU", failure.Message, StringComparison.Ordinal);
        var lost = await backend.DescribeAccelerationAsync(Auto, null, false, CancellationToken.None);
        Assert.Equal(GpuFallbackReasons.DeviceLost, lost.Reason);
        Assert.True(lost.CanRetry);
        // The next answer reloads on the CPU and succeeds.
        var (text, stats) = await AskAsync(backend);
        Assert.Equal("cpu", stats.Accelerator);
        Assert.StartsWith("t0", text, StringComparison.Ordinal);
        Assert.Equal(GpuFallbackReasons.DeviceLost, backend.GetStatus().Acceleration!.Reason);
        Assert.Equal(0, runtime.Loads[^1].GpuLayers);
        // Retry: the GPU is planned again.
        runtime.TokenFailure = (_, _) => null;
        var retried = await backend.RetryGpuAsync(Auto, CancellationToken.None);
        Assert.Equal(GpuBackends.Vulkan, retried.Backend);
        Assert.Equal("vulkan:Discrete Test GPU", (await AskAsync(backend)).Stats.Accelerator);
    }

    [Fact]
    public async Task A_gpu_failure_before_the_first_token_continues_the_same_answer_on_the_cpu()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        await AskAsync(backend);
        runtime.TokenFailure = (index, gpu) => gpu && index == 0 ? new InvalidOperationException("ErrorOutOfDeviceMemory: KV cache") : null;
        var (text, stats) = await AskAsync(backend);
        Assert.StartsWith("t0 t1", text, StringComparison.Ordinal);
        Assert.Equal("cpu", stats.Accelerator);
        Assert.Equal(10, stats.CompletionTokens);
        Assert.Equal(GpuFallbackReasons.LoadFailed, backend.GetStatus().Acceleration!.Reason);
    }

    [Fact]
    public async Task An_unreadable_image_is_no_gpu_failure()
    {
        var (backend, runtime, _) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        await AskAsync(backend);
        runtime.TokenFailure = (index, _) => index == 0 ? new ChatModelUnavailableException("unreadable image") : null;
        var failure = await Assert.ThrowsAsync<ChatModelUnavailableException>(() => AskAsync(backend));
        Assert.Equal("unreadable image", failure.Message);
        Assert.True(backend.GetStatus().Acceleration!.UsesGpu);
    }

    [Fact]
    public async Task An_initialization_that_ended_the_process_keeps_the_gpu_off_until_retry()
    {
        Directory.CreateDirectory(directory);
        // A marker of an ended process (pid 0 never runs).
        await File.WriteAllTextAsync(Path.Combine(directory, ".gpu-init"), "0\nnative\n2026-01-01T00:00:00Z\n");
        var (backend, runtime, probe) = Create(Probe(Rtx), RtxGgml);
        using var owner = backend;
        var planned = await backend.DescribeAccelerationAsync(Auto, null, true, CancellationToken.None);
        Assert.Equal((GpuBackends.Cpu, GpuFallbackReasons.PreviousAttemptFailed), (planned.Backend, planned.Reason));
        Assert.Contains("native", planned.ReasonDetail, StringComparison.Ordinal);
        Assert.Equal(0, probe.Probes);
        var retried = await backend.RetryGpuAsync(Auto, CancellationToken.None);
        Assert.Equal(GpuBackends.Vulkan, retried.Backend);
        Assert.False(File.Exists(Path.Combine(directory, ".gpu-init")));
        Assert.Equal("vulkan:Discrete Test GPU", (await AskAsync(backend)).Stats.Accelerator);
        Assert.True(runtime.InitializedWithVulkan);
    }

    [Fact]
    public void The_ggml_device_is_found_by_position_and_confirmed_by_name()
    {
        var native = new LlamaNativeInfo
        {
            Vulkan = true, Description = "x", VisibleVulkanDevices = [3, 1],
            Devices = [new("CPU", "cpu", "cpu", 0, 0), new("Vulkan0", "GPU three", "gpu", 1, 1), new("Vulkan1", "GPU one", "igpu", 1, 1)],
        };
        Assert.Equal("Vulkan1", LlamaCppChatBackend.MapDevice(native, Discrete(1, "GPU one", Gb))!.Name);
        Assert.Equal("Vulkan0", LlamaCppChatBackend.MapDevice(native, Discrete(3, "GPU three", Gb))!.Name);
        // The name decides when the positions disagree (an operator's own GGML_VK_VISIBLE_DEVICES).
        Assert.Equal("Vulkan0", LlamaCppChatBackend.MapDevice(native with { VisibleVulkanDevices = [] }, Discrete(7, "gpu THREE", Gb))!.Name);
        Assert.Null(LlamaCppChatBackend.MapDevice(native, Discrete(5, "Unknown", Gb)));
    }

    /// <summary>A minimal GGUF file: header and metadata only (no tensors).</summary>
    internal static byte[] Gguf(params (string Key, object Value)[] entries)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8);
        void Text(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            writer.Write((ulong)bytes.Length);
            writer.Write(bytes);
        }
        writer.Write(0x46554747u);
        writer.Write(3u);
        writer.Write(0ul);
        writer.Write((ulong)entries.Length);
        foreach (var (key, value) in entries)
        {
            Text(key);
            switch (value)
            {
                case string s:
                    writer.Write(8u);
                    Text(s);
                    break;
                case uint u:
                    writer.Write(4u);
                    writer.Write(u);
                    break;
                case string[] array:
                    writer.Write(9u);
                    writer.Write(8u);
                    writer.Write((ulong)array.Length);
                    foreach (var item in array) Text(item);
                    break;
                case int[] numbers:
                    writer.Write(9u);
                    writer.Write(5u);
                    writer.Write((ulong)numbers.Length);
                    foreach (var number in numbers) writer.Write(number);
                    break;
            }
        }
        return stream.ToArray();
    }
}
