// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Extensions;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.IntegrationTests.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Monitoring.SystemResources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Extensions;

/// <summary>
/// A machine whose only GPU path is CUDA (Docker with <c>NVIDIA_DRIVER_CAPABILITIES=compute,utility</c>, Kaggle's two Tesla T4: no Vulkan ICD,
/// so the Vulkan probe lists no GPU) with the NVIDIA acceleration pack active (a fake pack, no CUDA): the embedding planner plans on the
/// pack's GPU, the chat runtime's GPU probe lists the pack's CUDA devices and llama.cpp offloads all layers to them, and a provider that
/// cannot be loaded leaves the CPU with the reason. Every path of other hardware stays what it was.
/// </summary>
[Collection(CudaOnlyAccelerationCollection.Name)]
public sealed class CudaOnlyAccelerationTests : IDisposable
{
    private const long Gb = 1L << 30;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-cuda-" + Guid.NewGuid().ToString("N"));

    public CudaOnlyAccelerationTests() => Directory.CreateDirectory(directory);

    public void Dispose()
    {
        ChatNativeBackendHook.DeviceProbe = null;
        ChatNativeBackendHook.Selector = null;
        ChatNativeBackendHook.Failed = null;
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }

    private static readonly LinuxNvidiaGpu T4First = new(0, "Tesla T4", "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "0000:00:04.0", 15L * Gb, null, null, "580.178.04", "nvidia-smi");
    private static readonly LinuxNvidiaGpu T4Second = new(1, "Tesla T4", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "0000:00:05.0", 15L * Gb, null, null, "580.178.04", "nvidia-smi");

    /// <summary>What a Kaggle T4 x2 notebook shows: a container, libcuda, nvidia-smi with both GPUs.</summary>
    private static LinuxGpuReport Kaggle { get; } = new(GpuEnvironments.Container, true, "580.178.04", "/usr/lib/x86_64-linux-gnu/libcuda.so.1", [T4First, T4Second],
        ["libcuda", "nvidia-smi"]);

    private sealed class WebGpuDetector(LinuxGpuReport? report = null) : IEmbeddingGpuDetector
    {
        public string? GpuUnsupported() => null;
        public IReadOnlyList<DxgiAdapter> Adapters() => [];
        public EmbeddingGpuBackend Backend => EmbeddingGpuBackend.WebGPU;
        public LinuxGpuReport? LinuxGpus() => report;
    }

    private sealed record Machine(ServiceProvider Services, ExecutionProviderHost Host, EmbeddingHardwareProbe Probe, FakeExtensionResolver Resolver, FakeGpuProbe Vulkan) : IDisposable
    {
        public void Dispose() => Services.Dispose();
    }

    private static Machine Build(GpuProbeResult vulkan, LinuxGpuReport report)
    {
        var resolver = new FakeExtensionResolver();
        var detector = new WebGpuDetector(report);
        var fake = new FakeGpuProbe(vulkan);
        var services = new ServiceCollection();
        services.AddSingleton<IGpuProbe>(fake);
        services.AddSingleton(sp => new ExecutionProviderHost(resolver, detector, NullLogger<ExecutionProviderHost>.Instance, null, sp) { LinuxReport = () => report });
        services.AddSingleton(sp => new EmbeddingHardwareProbe(new ContextIndexOptions(), sp, NullLogger<EmbeddingHardwareProbe>.Instance, detector));
        var provider = services.BuildServiceProvider();
        return new Machine(provider, provider.GetRequiredService<ExecutionProviderHost>(), provider.GetRequiredService<EmbeddingHardwareProbe>(), resolver, fake);
    }

    private static GpuProbeResult NoVulkan { get; } = GpuProbeResult.Unavailable(GpuFallbackReasons.ProbeFailed, "vkCreateInstance failed (VkResult -9).");

    private string Library()
    {
        var path = Path.Combine(directory, OperatingSystem.IsWindows() ? "llama.dll" : "libllama.so");
        File.WriteAllText(path, "");
        return path;
    }

    // ---- Embeddings ----

    [Fact]
    public async Task Embeddings_are_planned_on_the_pack_s_CUDA_GPU_when_Vulkan_lists_none_and_without_the_pack_the_reason_stays()
    {
        using var machine = Build(NoVulkan, Kaggle);

        // Without a pack nothing changes: no WebGPU adapter, the CPU, the reason of before.
        var before = await machine.Probe.GetAsync(cancellationToken: Ct);
        Assert.Equal(EmbeddingHardwareReasons.NoWebGpu, before.GpuUnsupported);
        Assert.Empty(before.Gpus);
        var cpu = EmbeddingHardwareResolver.Resolve(before, EmbeddingDeviceChoices.Auto, EmbeddingDeviceSource.Default, ModelCatalog.Fp16ModelId);
        Assert.False(cpu.UsesGpu);
        Assert.Equal(EmbeddingHardwareReasons.NoWebGpu, cpu.Reason);

        // The pack becomes active after the first detection (a plugin that is activated late): the next plan sees it, without a refresh.
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
        var environment = await machine.Probe.GetAsync(cancellationToken: Ct);
        Assert.Null(environment.GpuUnsupported);
        Assert.Equal(["Tesla T4", "Tesla T4"], environment.Gpus.Select(g => g.Name));
        Assert.All(environment.Gpus, g => Assert.Equal((EmbeddingGpuBackend.ExecutionProvider, 15L * Gb, GpuDeviceKind.Discrete), (g.Backend, g.DedicatedMemoryBytes, g.Kind)));
        Assert.True(environment.GpuSelectable);

        var plan = EmbeddingHardwareResolver.Resolve(environment, EmbeddingDeviceChoices.Auto, EmbeddingDeviceSource.Default, ModelCatalog.Fp16ModelId);
        Assert.True(plan.UsesGpu);
        Assert.Null(plan.Reason);
        Assert.Equal(EmbeddingGpuBackend.ExecutionProvider, plan.Gpu!.Backend);
        // The plan says which provider by which pack (the UI shows "CUDA by <pack> pack").
        Assert.Equal(("cuda", "Test plugin"), machine.Host.EffectiveProvider(plan.Gpu.StableId)!.Value);

        // The pack's GPUs are the host's own: the report the packs see lists them too.
        Assert.Equal(2, machine.Host.Describe().Devices.Count(d => d.VendorId == 0x10DE));
    }

    [Fact]
    public async Task A_GPU_Vulkan_lists_is_not_listed_twice_and_a_pack_that_cannot_use_a_GPU_leaves_the_CPU()
    {
        // Vulkan lists the first T4 (by its UUID); the report names both: only the second one is a further GPU.
        var vulkan = new GpuProbeResult
        {
            LoaderFound = true,
            Devices = [new GpuDevice { Index = 0, Name = "Tesla T4", Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DeviceId = 0x1EB8, Uuid = T4First.Uuid, MemoryBytes = 15L * Gb }],
        };
        using (var machine = Build(vulkan, Kaggle))
        {
            machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
            var environment = await machine.Probe.GetAsync(cancellationToken: Ct);
            Assert.Equal(2, environment.Gpus.Count);
            Assert.Equal(2, environment.Gpus.Select(g => g.StableId).Distinct().Count());
        }

        // A pack that offers no provider for the GPUs (not installed yet): the CPU with the old reason, never a GPU nothing can drive.
        using var bare = Build(NoVulkan, Kaggle);
        bare.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library(), installed: false), plugin: "contextindex.nvidia-acceleration");
        var none = await bare.Probe.GetAsync(cancellationToken: Ct);
        Assert.Equal(EmbeddingHardwareReasons.NoWebGpu, none.GpuUnsupported);
        Assert.Empty(none.Gpus);

        // The host lists the GPUs itself (the report), also without a hardware probe result.
        using var many = Build(NoVulkan, Kaggle);
        many.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
        Assert.Equal(2, many.Host.PackOnlyGpus([]).Count);
    }

    [Fact]
    public async Task Without_Vulkan_and_without_a_pack_the_overview_still_lists_the_NVIDIA_GPUs_of_the_driver_with_the_environment()
    {
        using var machine = Build(NoVulkan, Kaggle);
        var environment = await machine.Probe.GetAsync(cancellationToken: Ct);

        // Not selectable (nothing can drive them), but listed: PCI bus order, NVML's memory and driver, the id the packs know them by.
        Assert.Empty(environment.Gpus);
        Assert.Equal(GpuEnvironments.Container, environment.GpuEnvironment);
        Assert.False(environment.HasVulkanAdapter);
        Assert.Equal(["nvidia:" + T4First.Uuid, "nvidia:" + T4Second.Uuid], environment.SystemGpus.Select(g => g.StableId));
        Assert.All(environment.SystemGpus, g => Assert.Equal((true, 15L * Gb, "580.178.04", GpuDeviceKind.Discrete), (g.NvmlOnly, g.DedicatedMemoryBytes, g.DriverVersion, g.Kind)));

        // The packs' device list is the same one (no GPU twice), whichever of the two builds it.
        Assert.Equal(2, machine.Host.Devices().Count(d => d.VendorId == 0x10DE));
        Assert.Equal(["nvidia:" + T4First.Uuid, "nvidia:" + T4Second.Uuid], machine.Host.Devices().Select(d => d.Id));
    }

    [Fact]
    public async Task A_GPU_Vulkan_and_the_driver_both_list_is_one_GPU_that_keeps_its_Vulkan_identity_and_gets_NVML_s_memory_and_a_GPU_only_the_driver_lists_is_added()
    {
        var vulkan = new GpuProbeResult
        {
            LoaderFound = true,
            Devices = [new GpuDevice { Index = 0, Name = "Tesla T4", Kind = GpuDeviceKind.Discrete, VendorId = 0x10DE, DeviceId = 0x1EB8, PciAddress = T4First.PciAddress, MemoryBytes = 0, DriverVersion = 0 }],
        };
        using var machine = Build(vulkan, Kaggle);
        var environment = await machine.Probe.GetAsync(cancellationToken: Ct);
        Assert.True(environment.HasVulkanAdapter);
        Assert.Equal(["pci:" + T4First.PciAddress, "nvidia:" + T4Second.Uuid], environment.SystemGpus.Select(g => g.StableId));
        Assert.Equal([false, true], environment.SystemGpus.Select(g => g.NvmlOnly));
        Assert.Equal((0, 15L * Gb, "580.178.04"), (environment.SystemGpus[0].VulkanIndex, environment.SystemGpus[0].DedicatedMemoryBytes, environment.SystemGpus[0].DriverVersion));
    }

    [Fact]
    public async Task With_a_pack_the_GPUs_the_driver_alone_lists_are_the_pack_s_GPUs_and_marked_as_found_without_Vulkan()
    {
        using var machine = Build(NoVulkan, Kaggle with { Environment = GpuEnvironments.Wsl2 });
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
        var environment = await machine.Probe.GetAsync(cancellationToken: Ct);
        Assert.Equal(GpuEnvironments.Wsl2, environment.GpuEnvironment);
        Assert.Equal(2, environment.Gpus.Count);
        Assert.All(environment.Gpus, g => Assert.Equal((EmbeddingGpuBackend.ExecutionProvider, true), (g.Backend, g.NvmlOnly)));
        Assert.Equal(environment.Gpus.Select(g => g.StableId), environment.SystemGpus.Select(g => g.StableId));
    }

    [Fact]
    public async Task A_provider_that_fails_on_the_GPU_is_reported_and_no_longer_in_use()
    {
        using var machine = Build(NoVulkan, Kaggle);
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
        var environment = await machine.Probe.GetAsync(cancellationToken: Ct);
        var gpu = environment.Gpus[0];
        Assert.NotNull(machine.Host.EffectiveProvider(gpu.StableId));

        machine.Host.ReportSessionFailure(gpu, "cuda", "CUDA failure 100: no CUDA-capable device is detected");
        Assert.Null(machine.Host.EffectiveProvider(gpu.StableId));
        Assert.Contains(machine.Resolver.Fallbacks, f => f.Reason.Contains("no CUDA-capable device", StringComparison.Ordinal));
        Assert.Contains("could not run on this GPU", machine.Host.Describe().Choices.First(c => c.DeviceId == gpu.StableId).Reason, StringComparison.Ordinal);
    }

    // ---- Chat ----

    [Fact]
    public void The_chat_runtime_gets_the_CUDA_devices_of_the_pack_named_sized_and_numbered_like_llama_cpp()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), "macOS has Metal, never the pack's CUDA devices.");
        using var machine = Build(NoVulkan, Kaggle);
        var library = Library();
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(library), plugin: "contextindex.nvidia-acceleration");

        var devices = machine.Host.ChatDevices();
        Assert.Equal(["Tesla T4", "Tesla T4"], devices.Select(d => d.Name));
        Assert.Equal([0, 1], devices.Select(d => d.Index));
        Assert.All(devices, d => Assert.Equal((GpuBackends.Cuda, GpuDeviceKind.Discrete, 15L * Gb, false), (d.Backend, d.Kind, d.MemoryBytes, d.MatchByIndex)));
        Assert.Equal(["uuid:" + T4First.Uuid, "uuid:" + T4Second.Uuid], devices.Select(d => d.StableId));
        Assert.All(devices, d => Assert.True(d.Supported));

        // The Vulkan probe adds them when it lists no usable GPU (also the result it cached before the pack was active), never when it lists one.
        ChatNativeBackendHook.DeviceProbe = machine.Host.ChatDevices;
        var added = VulkanGpuProbe.WithPackDevices(NoVulkan with { NvidiaVulkanReason = "NVIDIA_DRIVER_CAPABILITIES does not include graphics." });
        Assert.Equal(devices.Select(d => d.StableId), added.Devices.Select(d => d.StableId));
        Assert.True(added.LoaderFound);
        Assert.Equal("NVIDIA_DRIVER_CAPABILITIES does not include graphics.", added.NvidiaVulkanReason);
        var vulkan = new GpuProbeResult { LoaderFound = true, Devices = [new GpuDevice { Index = 0, Name = "AMD Radeon", Kind = GpuDeviceKind.Discrete, VendorId = 0x1002, MemoryBytes = 8 * Gb }] };
        Assert.Same(vulkan, VulkanGpuProbe.WithPackDevices(vulkan));
    }

    [Fact]
    public void Without_a_ready_llama_cpp_build_the_chat_runtime_gets_no_devices_and_a_DRM_card_is_named_by_nvidia_smi()
    {
        using var machine = Build(NoVulkan, Kaggle);
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library(), chatReady: false), plugin: "contextindex.nvidia-acceleration");
        Assert.Empty(machine.Host.ChatDevices());

        // DRM cards of the NVIDIA driver carry neither name nor memory: nvidia-smi's entry with the same PCI address supplies them, the ids stay.
        var cards = new List<ExecutionDevice>
        {
            new("pci:0000:00:05.0", "NVIDIA (card1)", "nvidia", -1, 0, false) { VendorId = 0x10DE },
            new("pci:0000:00:04.0", "NVIDIA (card0)", "nvidia", -1, 0, false) { VendorId = 0x10DE },
        };
        var named = ExecutionProviderHost.WithLinuxNvidia(cards, Kaggle);
        Assert.Equal([("pci:0000:00:05.0", "Tesla T4", 15L * Gb), ("pci:0000:00:04.0", "Tesla T4", 15L * Gb)], named.Select(d => (d.Id, d.Name, d.MemoryBytes)));

        // llama.cpp numbers the CUDA devices in PCI order: the first address is CUDA0 whatever order the cards were listed in.
        var chat = ExecutionProviderHost.CudaChatDevices(named, Kaggle);
        Assert.Equal([("0000:00:04.0", 0), ("0000:00:05.0", 1)], chat.Select(d => (d.PciAddress!, d.Index)));

        // Without nvidia-smi the name is unknown: the device is matched to llama.cpp's by its position.
        var unnamed = ExecutionProviderHost.CudaChatDevices(cards, LinuxGpuReport.None);
        Assert.All(unnamed, d => Assert.True(d.MatchByIndex));
        Assert.Equal(["0000:00:04.0", "0000:00:05.0"], unnamed.Select(d => d.PciAddress));
    }

    [Fact]
    public void The_pack_s_and_the_chat_runtime_s_GPUs_list_each_GPU_once_whichever_ids_the_sources_gave_it()
    {
        ExecutionDevice T4(string id) => new(id, "Tesla T4", "NVIDIA", -1, 15L * Gb, false) { VendorId = 0x10DE };
        // Kaggle run 5 after the restart: the hardware probe's earlier result (uuid:), the driver's ids (nvidia:) and name-only copies.
        var mixed = new List<ExecutionDevice>
        {
            T4("uuid:" + T4First.Uuid), T4("uuid:" + T4Second.Uuid), T4("nvidia:" + T4First.Uuid), T4("nvidia:" + T4Second.Uuid),
            T4("name:10de:0000:tesla-t4"), T4("name:10de:0000:tesla-t4#2"),
        };
        var chat = ExecutionProviderHost.CudaChatDevices(mixed, Kaggle);
        Assert.Equal(["uuid:" + T4First.Uuid, "uuid:" + T4Second.Uuid], chat.Select(d => d.StableId));
        Assert.Equal([("0000:00:04.0", 0), ("0000:00:05.0", 1)], chat.Select(d => (d.PciAddress!, d.Index)));
        Assert.Equal(["uuid:" + T4First.Uuid, "uuid:" + T4Second.Uuid], ExecutionProviderHost.WithLinuxNvidia(mixed, Kaggle).Select(d => d.Id));

        // The ids the hardware probe gave them come back the same: a second round changes nothing.
        var again = ExecutionProviderHost.CudaChatDevices(chat.Select(d => T4(d.StableId)).ToList(), Kaggle);
        Assert.Equal(chat.Select(d => d.StableId), again.Select(d => d.StableId));

        // Name-only devices the driver does not account for otherwise stay (paired by name in order).
        Assert.Equal(2, ExecutionProviderHost.DistinctNvidia([T4("name:10de:0000:tesla-t4"), T4("name:10de:0000:tesla-t4#2")], Kaggle).Count);
    }

    [Fact]
    public async Task After_a_restart_with_the_pack_the_hardware_lists_two_T4_not_four()
    {
        Assert.SkipWhen(OperatingSystem.IsMacOS(), "macOS has Metal, never the pack's CUDA devices.");
        using var machine = Build(NoVulkan, Kaggle);
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
        // The chat runtime's GPU probe adds the pack's CUDA devices (Vulkan lists none), as VulkanGpuProbe.WithPackDevices does.
        ChatNativeBackendHook.DeviceProbe = machine.Host.ChatDevices;
        for (var round = 0; round < 3; round++)
        {
            machine.Vulkan.Result = VulkanGpuProbe.WithPackDevices(NoVulkan);
            var environment = await machine.Probe.GetAsync(refresh: true, cancellationToken: Ct);
            Assert.Equal(2, environment.Gpus.Count);
            Assert.Equal(2, environment.SystemGpus.Count);
            Assert.Equal(2, machine.Host.ChatDevices().Count);
            ChatNativeBackendHook.Reset();
        }
    }

    [Fact]
    public void Identical_cards_are_matched_to_llama_cpp_s_CUDA_devices_by_position()
    {
        var chat = ExecutionProviderHost.CudaChatDevices(
            [new("nvidia:" + T4Second.Uuid, "Tesla T4", "NVIDIA", -1, 15L * Gb, false) { VendorId = 0x10DE }, new("nvidia:" + T4First.Uuid, "Tesla T4", "NVIDIA", -1, 15L * Gb, false) { VendorId = 0x10DE }],
            Kaggle);
        var native = new LlamaNativeInfo
        {
            Description = "llama.cpp CUDA 12 (acceleration pack)",
            Devices = [new LlamaDevice("CPU", "CPU", "cpu", 0, 0), new LlamaDevice("CUDA0", "Tesla T4", "gpu", 14 * Gb, 15 * Gb), new LlamaDevice("CUDA1", "Tesla T4", "gpu", 14 * Gb, 15 * Gb)],
        };
        Assert.Equal(["CUDA0", "CUDA1"], chat.Select(d => LlamaCppChatBackend.MapDevice(native, d)?.Name));
        // A name nothing confirms is never matched to a device by name alone, only by the position of a device that is known to be unnamed.
        Assert.Null(LlamaCppChatBackend.MapDevice(native, chat[0] with { Name = "Other GPU" }));
        Assert.Equal("CUDA1", LlamaCppChatBackend.MapDevice(native, chat[1] with { Name = "NVIDIA (card1)", MatchByIndex = true })?.Name);
    }

    private static ChatSettings Auto => new() { Enabled = true, DefaultModel = "local:" + FakeModelStore.Qwen.Id, ContextLength = 8192 };

    private LlamaCppChatBackend CreateBackend(GpuProbeResult probe, FakeLlamaRuntime runtime) =>
        new(new FakeModelStore(directory), new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, runtime, new FakeGpuProbe(probe), runtime.Clock)
        {
            SystemMemoryProvider = () => new SystemMemory(32 * Gb, 20 * Gb),
        };

    private static async Task<GenerationStats> AskAsync(LlamaCppChatBackend backend)
    {
        var stats = new GenerationStats();
        var text = new StringBuilder();
        await foreach (var piece in backend.GenerateAsync(new GenerationRequest
                       {
                           Model = new ChatModelRef("local", FakeModelStore.Qwen.Id), Messages = [new ChatPromptMessage(ChatPromptMessage.User, "hello")], Settings = Auto, MaxOutputTokens = 32,
                       }, stats, CancellationToken.None))
            text.Append(piece);
        Assert.NotEmpty(text.ToString());
        return stats;
    }

    [Fact]
    public async Task Chat_uses_the_pack_s_CUDA_backend_and_offloads_all_layers_without_Vulkan()
    {
        using var machine = Build(NoVulkan, Kaggle);
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
        // What the runtime's GPU probe reports once the pack is active: Vulkan failed, the pack's two CUDA devices stand in.
        var probe = new GpuProbeResult { LoaderFound = true, Devices = machine.Host.ChatDevices(), NvidiaVulkanReason = "NVIDIA_DRIVER_CAPABILITIES does not include graphics." };
        ChatNativeBackendHook.Selector = machine.Host.SelectChatBackend;
        var runtime = new FakeLlamaRuntime { Pack = ChatNativeBackendHook.Select, PackGpus = true };
        runtime.PackDevices.AddRange([new LlamaDevice("CUDA0", "Tesla T4", "gpu", 14 * Gb, 15 * Gb), new LlamaDevice("CUDA1", "Tesla T4", "gpu", 14 * Gb, 15 * Gb)]);
        using var backend = CreateBackend(probe, runtime);

        var stats = await AskAsync(backend);
        // The pack's CUDA build, never the Vulkan build (no Vulkan GPU here), and no CUDA index as a Vulkan loader index.
        Assert.False(runtime.InitializedWithVulkan);
        Assert.Empty(runtime.Visible);
        Assert.Equal("CUDA 12", runtime.Native!.PackBackend);
        Assert.Equal("cuda:Tesla T4", stats.Accelerator);
        var gpuLoad = runtime.Loads.First();
        Assert.StartsWith("CUDA", gpuLoad.Device, StringComparison.Ordinal);
        Assert.True(gpuLoad.GpuLayers > 0);
        var status = backend.GetStatus().Acceleration!;
        Assert.Equal((GpuBackends.Cuda, "Tesla T4", true), (status.Backend, status.DeviceName, status.Effective));
        Assert.Equal(status.TotalLayers, status.LayersOffloaded);
        Assert.Null(status.Reason);
    }

    [Theory]
    // Kaggle run 6: the pack's CUDA build compiled its kernels during the first GPU answer (3.5 tokens/s against 7.7 on two CPU threads) and
    // the T4 was sent to the CPU, reported as "NVIDIA_DRIVER_CAPABILITIES does not include graphics". The warm-up keeps the GPU; a GPU that
    // is slow on every token still goes to the CPU, with the self-test's reason and never the Vulkan diagnosis.
    [InlineData(false)]
    [InlineData(true)]
    public async Task With_the_pack_s_CUDA_build_kernel_compilation_is_a_warm_up_and_the_status_never_reports_the_Vulkan_reason(bool slowGpu)
    {
        using var machine = Build(NoVulkan, Kaggle);
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
        var probe = new GpuProbeResult { LoaderFound = true, Devices = machine.Host.ChatDevices(), NvidiaVulkanReason = "NVIDIA_DRIVER_CAPABILITIES does not include graphics." };
        ChatNativeBackendHook.Selector = machine.Host.SelectChatBackend;
        var runtime = new FakeLlamaRuntime { Pack = ChatNativeBackendHook.Select, PackGpus = true };
        runtime.PackDevices.AddRange([new LlamaDevice("CUDA0", "Tesla T4", "gpu", 14 * Gb, 15 * Gb), new LlamaDevice("CUDA1", "Tesla T4", "gpu", 14 * Gb, 15 * Gb)]);
        runtime.GpuTokenDelay = TimeSpan.FromMilliseconds(slowGpu ? 30 : 2);
        runtime.CpuTokenDelay = TimeSpan.FromMilliseconds(13);
        runtime.TokenDelayAt = (generation, _, gpu) => gpu && generation == 0 ? TimeSpan.FromMilliseconds(290) : null;
        using var backend = CreateBackend(probe, runtime);

        var stats = await AskAsync(backend);
        var status = backend.GetStatus().Acceleration!;
        Assert.Null(status.NvidiaVulkanReason);
        Assert.Contains("acceleration pack", status.NativeLibrary, StringComparison.Ordinal);
        if (slowGpu)
        {
            Assert.Equal("cpu", stats.Accelerator);
            Assert.Equal(GpuFallbackReasons.SlowerThanCpu, status.Reason);
            Assert.StartsWith("Tesla T4: 33.3 tokens/s on the GPU, 76.9 tokens/s on the CPU", status.ReasonDetail, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal("cuda:Tesla T4", stats.Accelerator);
            Assert.Null(status.Reason);
            Assert.Equal(500, status.SelfTest!.GpuTokensPerSecond);
        }
        var described = await backend.DescribeAccelerationAsync(new ChatSettings { Enabled = true }, null, false, CancellationToken.None);
        Assert.Null(described.NvidiaVulkanReason);
    }

    [Fact]
    public async Task A_pack_backend_that_cannot_be_loaded_leaves_the_CPU_with_the_reason()
    {
        using var machine = Build(NoVulkan, Kaggle);
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
        var probe = new GpuProbeResult { LoaderFound = true, Devices = machine.Host.ChatDevices() };
        ChatNativeBackendHook.Selector = machine.Host.SelectChatBackend;
        var runtime = new FakeLlamaRuntime { Pack = ChatNativeBackendHook.Select, PackGpus = true, PackLoads = false };
        runtime.PackDevices.Add(new LlamaDevice("CUDA0", "Tesla T4", "gpu", 14 * Gb, 15 * Gb));
        using var backend = CreateBackend(probe, runtime);

        var stats = await AskAsync(backend);
        Assert.Equal("cpu", stats.Accelerator);
        var status = backend.GetStatus().Acceleration!;
        Assert.Equal((GpuBackends.Cpu, GpuFallbackReasons.LibraryFailed), (status.Backend, status.Reason));
        Assert.Contains("CUDA 12 build of the acceleration pack lists no GPU", status.ReasonDetail, StringComparison.Ordinal);
        Assert.All(runtime.Loads, l => Assert.Equal(0, l.GpuLayers));

        // The host reports the failure against the pack (audited like every fallback of an extension point).
        ChatNativeBackendHook.Failed = machine.Host.ReportChatBackendFailure;
        ChatNativeBackendHook.ReportFailure("CUDA 12", "the native runtime is llama.cpp CPU (AVX2)");
        Assert.Contains(machine.Resolver.Fallbacks, f => f.Key == "contextindex.nvidia-acceleration/nvidia" || f.Key == "CUDA 12");
        Assert.Contains(machine.Resolver.Fallbacks, f => f.Reason.Contains("chat models run on the CPU", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_pack_that_offers_its_GPUs_but_no_build_when_the_runtime_loads_leaves_the_CPU_with_the_reason_never_the_Vulkan_build()
    {
        // Kaggle run 5: the GPU probe listed the pack's CUDA devices, the pack refused its build when the native runtime loaded, and the
        // Vulkan build (which lists no GPU here) was loaded instead: "device-init-failed: llama.cpp lists no GPU", 0 layers.
        using var machine = Build(NoVulkan, Kaggle);
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()), plugin: "contextindex.nvidia-acceleration");
        var probe = new GpuProbeResult { LoaderFound = true, Devices = machine.Host.ChatDevices() };
        Assert.Equal(2, probe.Devices.Count);
        ChatNativeBackendHook.Failed = machine.Host.ReportChatBackendFailure;
        var runtime = new FakeLlamaRuntime { Pack = () => null, PackGpus = true };
        runtime.VulkanDevices.Add(new LlamaDevice("Vulkan0", "llvmpipe", "cpu", 0, 0));
        using var backend = CreateBackend(probe, runtime);

        var stats = await AskAsync(backend);
        Assert.Equal("cpu", stats.Accelerator);
        Assert.False(runtime.InitializedWithVulkan);
        Assert.False(runtime.Native!.Vulkan);
        var status = backend.GetStatus().Acceleration!;
        Assert.Equal((GpuBackends.Cpu, GpuFallbackReasons.LibraryFailed), (status.Backend, status.Reason));
        Assert.Contains("offered its GPUs for chat models but no llama.cpp build", status.ReasonDetail, StringComparison.Ordinal);
    }

    [Fact]
    public void The_native_build_is_the_pack_s_without_a_Vulkan_GPU_the_core_s_Vulkan_build_without_a_pack_and_the_CPU_with_the_reason_when_the_pack_fails()
    {
        var cuda = new ChatNativeBackend("CUDA 12", "/data/libllama.so", UseCuda: true);

        // No Vulkan GPU, the pack's GPUs and its build: the pack's build.
        var pack = LlamaNativeSelection.Choose(vulkanGpu: false, packGpus: true, () => cuda);
        Assert.Equal((cuda, false, (string?)null), (pack.Pack, pack.Vulkan, pack.PackFailure));
        // A Vulkan GPU too: the pack's CUDA build still wins (it serves the NVIDIA GPU; Vulkan is not loaded beside it).
        Assert.Equal((cuda, false), (LlamaNativeSelection.Choose(true, true, () => cuda).Pack, LlamaNativeSelection.Choose(true, true, () => cuda).Vulkan));
        // A Vulkan GPU and no pack: the core's Vulkan build, no failure.
        Assert.Equal(((ChatNativeBackend?)null, true, (string?)null), ToTuple(LlamaNativeSelection.Choose(true, false, () => null)));
        // Neither: the CPU build, no failure.
        Assert.Equal(((ChatNativeBackend?)null, false, (string?)null), ToTuple(LlamaNativeSelection.Choose(false, false, () => null)));
        // The pack's GPUs but no build now, or the pack throws: the CPU build (never Vulkan for the pack's GPUs) with the reason.
        var refused = LlamaNativeSelection.Choose(false, true, () => null);
        Assert.Equal((null, false), (refused.Pack, refused.Vulkan));
        Assert.Contains("no llama.cpp build", refused.PackFailure, StringComparison.Ordinal);
        var thrown = LlamaNativeSelection.Choose(false, true, () => throw new InvalidOperationException("broken store"));
        Assert.Equal((null, false), (thrown.Pack, thrown.Vulkan));
        Assert.Contains("broken store", thrown.PackFailure, StringComparison.Ordinal);

        static (ChatNativeBackend?, bool, string?) ToTuple(LlamaNativeChoice c) => (c.Pack, c.Vulkan, c.PackFailure);
    }

    [Fact]
    public void The_pack_is_told_the_LLamaSharp_package_version_in_the_GPU_probe_and_when_the_runtime_loads()
    {
        // LLamaSharp's assembly version is 0.0.0.0: the host names the package version, the same before and after LLamaSharp is loaded.
        var props = File.ReadAllText(Path.Combine(RepositoryRoot(), "Directory.Packages.props"));
        var version = System.Text.RegularExpressions.Regex.Match(props, "Include=\"LLamaSharp\" Version=\"([^\"]+)\"").Groups[1].Value;
        Assert.Equal(ExecutionProviderHost.LlamaSharpVersion, version);

        using var machine = Build(NoVulkan, Kaggle);
        var seen = new List<string?>();
        machine.Resolver.Add(PluginExtensionPoints.ExecutionProviders, new CudaPack(Library()) { Requests = seen }, plugin: "contextindex.nvidia-acceleration");
        Assert.NotEmpty(machine.Host.ChatDevices());
        _ = typeof(LLama.Native.NativeApi).Assembly; // LLamaSharp is loaded now, as it is when the native runtime loads
        Assert.NotNull(machine.Host.SelectChatBackend());
        Assert.NotEmpty(seen);
        Assert.All(seen, v => Assert.Equal(version, v));
    }

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Directory.Packages.props"))) folder = folder.Parent;
        return folder?.FullName ?? throw new InvalidOperationException("Directory.Packages.props not found");
    }

    // ---- The pack ----

    /// <summary>
    /// A fake NVIDIA pack: CUDA is ready for its GPUs (or not installed yet), the llama.cpp build is ready (or not); the host finds the GPUs
    /// itself, the pack never needs a Vulkan device.
    /// </summary>
    private sealed class CudaPack(string library, bool installed = true, bool chatReady = true) : IExecutionProviderPack
    {
        public string Id => "nvidia";
        public string DisplayName => "NVIDIA acceleration (CUDA)";
        public int ContractVersion => 2;
        public IReadOnlyList<string> Providers => ["cuda"];

        public ExecutionProviderDetection Detect(ExecutionProviderDetectionRequest request)
        {
            var mine = request.Devices.Where(d => d.VendorId == 0x10DE).ToList();
            var state = installed ? ExecutionProviderStates.Ready : ExecutionProviderStates.NotInstalled;
            return new ExecutionProviderDetection(installed ? mine.ToDictionary(d => d.Id, _ => "cuda") : new Dictionary<string, string>(), [])
            {
                Offers = mine.Select(d => new ExecutionProviderOffer(d.Id, "cuda", "CUDA", state, [], null)).ToList(),
            };
        }

        public ExecutionProviderResult ConfigureEmbeddingSession(EmbeddingSessionRequest request) => ExecutionProviderResult.Declined;

        public ExecutionProviderSessionPlan? PlanEmbeddingSession(EmbeddingSessionRequest request) =>
            new("cuda", "CUDAExecutionProvider", new Dictionary<string, string>());

        /// <summary>Records the LLamaSharp version of every chat backend request.</summary>
        public List<string?>? Requests { get; init; }

        public ChatNativeBackend? SelectChatBackend(ChatBackendRequest request)
        {
            Requests?.Add(request.LlamaSharpVersion);
            return chatReady && request.Devices.Any(d => d.VendorId == 0x10DE) ? new ChatNativeBackend("CUDA 12", library, UseCuda: true) : null;
        }
    }
}

/// <summary>
/// The tests set the process-wide chat hooks (<see cref="ChatNativeBackendHook"/>), which every test host sets when it starts: the class never runs
/// in parallel with other tests.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CudaOnlyAccelerationCollection
{
    public const string Name = "CUDA-only acceleration (process-wide chat hooks, not parallel)";
}
