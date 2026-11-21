using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The local backend with a faked native layer and placement targets: a pinned GPU by its stable identity, a pinned GPU that llama.cpp does not
/// initialize (an integrated GPU whose Vulkan device fails) falling back to the automatic choice with the reason, CPU-only pins, two models
/// sharing one GPU's video memory, a layer split (main GPU, split mode layer, tensor split ratios, the visible devices) and replicas.
/// </summary>
public sealed class LlamaCppPlacementTests : IDisposable
{
    private const long Gb = 1L << 30;
    private static readonly ChatCatalogModel Big = ChatModelCatalog.Find("qwen3-4b-q4km")!;
    private static readonly ChatCatalogModel Small = ChatModelCatalog.Find("qwen3-1.7b-q8")!;
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-place-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }

    private sealed class Store(string directory) : IChatModelStore
    {
        public string ModelsDirectory => directory;

        public IReadOnlyList<InstalledChatModel> List() =>
            new[] { Big, Small }.Select(m => new InstalledChatModel
            {
                Id = m.Id, DisplayName = m.DisplayName, FileName = m.FileName, FilePath = Path.Combine(directory, m.Id, m.FileName), SizeBytes = m.SizeBytes,
                Source = ChatModelSources.Catalog, CatalogId = m.Id, Verified = true,
            }).ToList();

        public InstalledChatModel? Find(string id) => List().FirstOrDefault(m => m.Id == id);
    }

    private static readonly GpuDevice Rtx = ModelPlacementTests.Gpu(0, "NVIDIA GeForce RTX 5080 Laptop GPU", "8f3a0c1e5b7d4e2f9a6b3c8d1e0f2a4b", memory: 16 * Gb, free: 15 * Gb);
    private static readonly GpuDevice Second = ModelPlacementTests.Gpu(1, "NVIDIA GeForce RTX 4070", "4070407040704070407040704070abcd", memory: 12 * Gb, free: 11 * Gb);
    private static readonly GpuDevice Igpu = ModelPlacementTests.Gpu(1, "AMD Radeon(TM) 890M Graphics", null, memory: 16 * Gb, free: 12 * Gb, kind: GpuDeviceKind.Integrated,
        pci: "0000:c5:00.0") with { VendorId = 0x1002, DeviceId = 0x150e };

    private (LlamaCppChatBackend Backend, FakeLlamaRuntime Runtime) Create(GpuDevice[] probed, params LlamaDevice[] ggml)
    {
        var runtime = new FakeLlamaRuntime();
        runtime.VulkanDevices.AddRange(ggml);
        var backend = new LlamaCppChatBackend(new Store(directory), new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, runtime,
            new FakeGpuProbe(new GpuProbeResult { LoaderFound = true, InstanceVersion = "1.4.0", Devices = probed }), runtime.Clock)
        {
            SystemMemoryProvider = () => new SystemMemory(32 * Gb, 24 * Gb),
        };
        return (backend, runtime);
    }

    private static ChatSettings Settings => new() { Enabled = true, ContextLength = 8192 };

    private static ModelInstanceLoad Load(ChatCatalogModel model, InstanceTarget target, string instance = ModelInstances.Default, int slots = 1) =>
        new(new ChatModelRef("local", model.Id), instance, Settings, slots, target);

    [Fact]
    public async Task A_model_pinned_to_a_gpu_loads_on_it_by_its_stable_identity_and_a_cpu_pin_on_the_cpu()
    {
        var (backend, runtime) = Create([Rtx, Second], new LlamaDevice("Vulkan0", Rtx.Name, "gpu", 15 * Gb, 16 * Gb), new LlamaDevice("Vulkan1", Second.Name, "gpu", 11 * Gb, 12 * Gb));
        using var owner = backend;
        // Automatic would choose the RTX 5080 (more free memory); the pin says the 4070.
        var placement = await backend.LoadInstanceAsync(Load(Small, InstanceTarget.OnDevice(Second, pinned: true)), CancellationToken.None);
        Assert.True(placement.UsesGpu, placement.Reason);
        Assert.Equal((Second.Name, Second.StableId, true, (string?)null), (placement.DeviceName, placement.DeviceId, placement.Pinned, placement.Notice));
        // The GPU load named only the 4070 (the CPU load after it is the self-test's comparison).
        Assert.Equal(["Vulkan1"], runtime.Loads.Where(l => l.GpuLayers > 0).Select(l => l.Device));
        // CPU only: no GPU layers, the reason is the pin.
        var cpu = await backend.LoadInstanceAsync(Load(Big, InstanceTarget.Cpu(pinned: true)), CancellationToken.None);
        Assert.Equal((false, GpuFallbackReasons.PinnedCpu, true), (cpu.UsesGpu, cpu.Reason, cpu.Pinned));
        Assert.Equal(0, runtime.Loads.Last().GpuLayers);
        // The pinned model reserves video memory on the 4070 only.
        var budgets = (await backend.DeviceBudgetsAsync(Settings, CancellationToken.None)).ToDictionary(b => b.Device.StableId);
        Assert.True(budgets[Second.StableId].ReservedBytes > 0);
        Assert.Equal(0, budgets[Rtx.StableId].ReservedBytes);
        // After a driver update the loader lists the GPUs the other way round: the pin still finds the 4070.
        var reordered = DeviceIdentity.Find([Second with { Index = 0 }, Rtx with { Index = 1 }], Second.StableId, Second.Name);
        Assert.Equal((Second.Name, 0), (reordered!.Name, reordered.Index));
    }

    [Fact]
    public async Task A_pinned_gpu_that_llama_cpp_does_not_initialize_falls_back_to_the_automatic_choice_with_the_reason()
    {
        // The integrated GPU is listed by Vulkan but llama.cpp's Vulkan backend does not offer it (its device initialization fails).
        var (backend, runtime) = Create([Rtx, Igpu], new LlamaDevice("Vulkan0", Rtx.Name, "gpu", 15 * Gb, 16 * Gb));
        using var owner = backend;
        var placement = await backend.LoadInstanceAsync(Load(Small, InstanceTarget.OnDevice(Igpu, pinned: true)), CancellationToken.None);
        Assert.True(placement.UsesGpu, placement.Reason);
        Assert.Equal((Rtx.Name, GpuFallbackReasons.DeviceInitFailed), (placement.DeviceName, placement.Notice));
        // It does not run where it was pinned: not shown as pinned on the RTX.
        Assert.False(placement.Pinned);
        Assert.Contains("890M", placement.NoticeDetail, StringComparison.Ordinal);
        Assert.Contains("automatic placement", placement.NoticeDetail, StringComparison.Ordinal);
        Assert.Equal(["Vulkan0"], runtime.Loads.Where(l => l.GpuLayers > 0).Select(l => l.Device));
        // The device list now knows that llama.cpp did not initialize the iGPU: the runtime warns before the next load.
        var budgets = await backend.DeviceBudgetsAsync(Settings, CancellationToken.None);
        var igpu = Assert.Single(budgets, b => b.Device.StableId == Igpu.StableId);
        Assert.Equal((false, GpuFallbackReasons.DeviceInitFailed), (igpu.Usable, igpu.Reason));
        Assert.True(Assert.Single(budgets, b => b.Device.StableId == Rtx.StableId).Usable);
    }

    [Fact]
    public async Task Two_models_on_one_gpu_share_its_video_memory()
    {
        // 6 GB free: the 4B model fits on its own; next to it, the 1.7B model gets fewer layers (or the CPU).
        var gpu = ModelPlacementTests.Gpu(0, "Test GPU", "77777777777777777777777777777777", memory: 8 * Gb, free: 6 * Gb);
        var (backend, runtime) = Create([gpu], new LlamaDevice("Vulkan0", gpu.Name, "gpu", 6 * Gb, 8 * Gb));
        using var owner = backend;
        runtime.FreeAfterLoad = 6 * Gb;
        var small = new ChatModelRef("local", Small.Id);
        var pin = InstanceTarget.OnDevice(gpu, pinned: true);
        await backend.LoadInstanceAsync(Load(Small, pin), CancellationToken.None);
        var alone = backend.EstimateInstance(small, Settings, 1, pin)!;
        await backend.UnloadModelAsync(small);
        var alonePlan = backend.EstimateInstance(small, Settings, 1, pin)!;
        Assert.True(alonePlan.VramBytes > 0);

        var big = await backend.LoadInstanceAsync(Load(Big, pin), CancellationToken.None);
        Assert.True(big.UsesGpu);
        var budget = Assert.Single(await backend.DeviceBudgetsAsync(Settings, CancellationToken.None));
        Assert.True(budget.ReservedBytes > 2 * Gb, $"{budget.ReservedBytes / (double)Gb:0.0} GB reserved");
        Assert.Equal(Math.Max(0, 6 * Gb - budget.ReservedBytes), budget.FreeBytes);
        var shared = backend.EstimateInstance(small, Settings, 1, pin)!;
        Assert.True(shared.VramBytes < alonePlan.VramBytes, $"{shared.VramBytes} next to the 4B model, {alonePlan.VramBytes} alone");
        Assert.True(shared.RamBytes > alonePlan.RamBytes);
        Assert.True(alone.VramBytes > 0);
    }

    [Fact]
    public async Task A_layer_split_loads_on_all_its_gpus_with_the_main_gpu_and_the_ratios()
    {
        var (backend, runtime) = Create([Rtx, Second], new LlamaDevice("Vulkan0", Rtx.Name, "gpu", 15 * Gb, 16 * Gb), new LlamaDevice("Vulkan1", Second.Name, "gpu", 11 * Gb, 12 * Gb));
        using var owner = backend;
        var split = new InstanceTarget { Kind = PlacementKinds.Split, Main = Second, Shares = [new SplitShare(Rtx, 0.6), new SplitShare(Second, 0.4)] };
        var placement = await backend.LoadInstanceAsync(Load(Big, split), CancellationToken.None);
        var options = runtime.Loads.Last();
        Assert.True(options.IsSplit);
        Assert.Equal(["Vulkan0", "Vulkan1"], options.SplitDevices!);
        Assert.Equal((1, "Vulkan1"), (options.MainGpu, options.Device));
        Assert.Equal([0.6f, 0.4f], options.TensorSplit!);
        Assert.True(options.GpuLayers > Big.Layers);
        Assert.True(placement.UsesGpu);
        Assert.Equal([(Rtx.StableId, 0.6), (Second.StableId, 0.4)], placement.Split.Select(s => (s.DeviceId, s.Ratio)));
        Assert.Equal("GPU split NVIDIA GeForce RTX 5080 Laptop GPU 60 % + NVIDIA GeForce RTX 4070 40 %, 37/37 layers, 1 parallel", ChatModelRuntime.Describe(placement));
        // Both GPUs carry their share.
        var budgets = await backend.DeviceBudgetsAsync(Settings, CancellationToken.None);
        var reserved = budgets.ToDictionary(b => b.Device.StableId, b => b.ReservedBytes);
        Assert.True(reserved[Rtx.StableId] > reserved[Second.StableId] && reserved[Second.StableId] > 0);
        // A second instance of the same model (a replica) is a separate load.
        await backend.LoadInstanceAsync(Load(Big, InstanceTarget.OnDevice(Rtx), instance: "1"), CancellationToken.None);
        Assert.NotNull(backend.InstancePlacement(new ChatModelRef("local", Big.Id), "1"));
        Assert.Equal([Big.Id], backend.GetStatus().LoadedModels);
        await backend.UnloadInstanceAsync(new ChatModelRef("local", Big.Id), "1");
        Assert.Null(backend.InstancePlacement(new ChatModelRef("local", Big.Id), "1"));
        Assert.NotNull(backend.Placement(new ChatModelRef("local", Big.Id)));
    }

    [Fact]
    public async Task A_split_over_a_gpu_that_llama_cpp_does_not_offer_fails_so_that_the_runtime_falls_back()
    {
        var (backend, _) = Create([Rtx, Igpu], new LlamaDevice("Vulkan0", Rtx.Name, "gpu", 15 * Gb, 16 * Gb));
        using var owner = backend;
        var split = new InstanceTarget { Kind = PlacementKinds.Split, Main = Rtx, Shares = [new SplitShare(Rtx, 0.5), new SplitShare(Igpu, 0.5)] };
        var error = await Assert.ThrowsAsync<ChatModelUnavailableException>(() => backend.LoadInstanceAsync(Load(Big, split), CancellationToken.None));
        Assert.Contains("890M", error.Message, StringComparison.Ordinal);
        Assert.Empty(backend.GetStatus().LoadedModels);
    }
}
