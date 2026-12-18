// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The local backend holding several models at once (faked native layer): two models loaded side by side and generating in parallel, one
/// unloaded without touching the other, and the memory estimate per parallel chat (a key/value cache per chat), also on the GPU where more
/// parallel chats leave room for fewer layers.
/// </summary>
public sealed class LlamaCppMultiModelTests : IDisposable
{
    private const long Gb = 1L << 30;
    private static readonly ChatCatalogModel Big = ChatModelCatalog.Find("qwen3-4b-q4km")!;
    private static readonly ChatCatalogModel Small = ChatModelCatalog.Find("qwen3-1.7b-q8")!;
    private readonly string directory = Path.Combine(Path.GetTempPath(), "ci-multi-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }

    private sealed class TwoModelStore(string directory) : IChatModelStore
    {
        public string ModelsDirectory => directory;

        public IReadOnlyList<InstalledChatModel> List() =>
            new[] { Big, Small }.Select(m => new InstalledChatModel
            {
                Id = m.Id, DisplayName = m.DisplayName, FileName = m.FileName, FilePath = Path.Combine(directory, m.Id, m.FileName), SizeBytes = m.SizeBytes,
                Source = ChatModelSources.Catalog, CatalogId = m.Id, Verified = true,
            }).ToList();

        public InstalledChatModel? Find(string id) => List().FirstOrDefault(m => m.Id == id) is { } model && id == Small.Id
            ? model with { ProjectorFileName = "mmproj-small.gguf" } : List().FirstOrDefault(m => m.Id == id);
    }

    private (LlamaCppChatBackend Backend, FakeLlamaRuntime Runtime) Create(GpuProbeResult probe, params LlamaDevice[] ggml)
    {
        var runtime = new FakeLlamaRuntime();
        runtime.VulkanDevices.AddRange(ggml);
        var backend = new LlamaCppChatBackend(new TwoModelStore(directory), new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, runtime, new FakeGpuProbe(probe))
        {
            SystemMemoryProvider = () => new SystemMemory(32 * Gb, 20 * Gb),
        };
        return (backend, runtime);
    }

    private static ChatSettings Settings => new() { Enabled = true, ContextLength = 8192, GpuAcceleration = GpuAccelerationModes.Off };

    private static async Task<string> AskAsync(LlamaCppChatBackend backend, string model, ChatSettings settings)
    {
        var text = new System.Text.StringBuilder();
        await foreach (var piece in backend.GenerateAsync(new GenerationRequest
                       {
                           Model = new ChatModelRef("local", model), Messages = [new ChatPromptMessage(ChatPromptMessage.User, "hello")], Settings = settings, MaxOutputTokens = 8,
                       }, new GenerationStats(), CancellationToken.None))
            text.Append(piece);
        return text.ToString();
    }

    [Fact]
    public async Task Attached_images_reach_the_model_as_markers_and_its_projector()
    {
        var (backend, runtime) = Create(GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader, "none"));
        using var owner = backend;
        Assert.True(((IChatBackend)backend).AcceptsImages);
        var image = new ContextIndex.Core.Plugins.ChatAttachmentImage("image/png", [1, 2, 3]);
        var question = new ChatPromptMessage(ChatPromptMessage.User, "what is <__media__> this?") { Images = [image, image] };
        var tokens = 0;
        await foreach (var _ in backend.GenerateAsync(new GenerationRequest
                       {
                           Model = new ChatModelRef("local", Small.Id), Messages = [question], Settings = Settings, MaxOutputTokens = 4,
                       }, new GenerationStats(), CancellationToken.None))
            tokens++;
        Assert.True(tokens > 0);
        // One marker per image; the one typed by the user is gone.
        var generation = Assert.NotNull(runtime.LastGeneration);
        Assert.Equal("<__media__><__media__>what is  this?", generation.Prompt);
        Assert.Equal(Path.Join(directory, Small.Id, "mmproj-small.gguf"), generation.Options.ProjectorPath);
        // Without images nothing is changed.
        Assert.Equal("say <__media__>", Assert.Single(LlamaCppChatBackend.WithImageMarkers([new ChatPromptMessage(ChatPromptMessage.User, "say <__media__>")])).Content);
    }

    [Fact]
    public async Task Two_models_stay_loaded_side_by_side_and_answer_in_parallel()
    {
        var (backend, runtime) = Create(GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader, "none"));
        using var owner = backend;
        var big = await backend.LoadModelAsync(new ChatModelRef("local", Big.Id), Settings, 2, CancellationToken.None);
        var small = await backend.LoadModelAsync(new ChatModelRef("local", Small.Id), Settings, 1, CancellationToken.None);
        Assert.Equal((GpuBackends.Cpu, 2), (big.Backend, big.Slots));
        Assert.Equal(1, small.Slots);
        Assert.Equal(new[] { Big.Id, Small.Id }.Order(StringComparer.Ordinal), backend.GetStatus().LoadedModels.Order(StringComparer.Ordinal));
        // Both answer at the same time; neither is loaded again.
        var answers = await Task.WhenAll(AskAsync(backend, Big.Id, Settings), AskAsync(backend, Small.Id, Settings), AskAsync(backend, Big.Id, Settings));
        Assert.All(answers, a => Assert.StartsWith("t0 t1", a, StringComparison.Ordinal));
        Assert.Equal(2, runtime.Loads.Count);
        // Unloading one keeps the other.
        await backend.UnloadModelAsync(new ChatModelRef("local", Big.Id));
        Assert.Equal([Small.Id], backend.GetStatus().LoadedModels);
        Assert.Null(backend.Placement(new ChatModelRef("local", Big.Id)));
        Assert.NotNull(backend.Placement(new ChatModelRef("local", Small.Id)));
        // Loading with other parallel chats loads again (a new plan), with the same settings it does not.
        await backend.LoadModelAsync(new ChatModelRef("local", Small.Id), Settings, 1, CancellationToken.None);
        Assert.Equal(2, runtime.Loads.Count);
        await backend.LoadModelAsync(new ChatModelRef("local", Small.Id), Settings, 3, CancellationToken.None);
        Assert.Equal(3, runtime.Loads.Count);
        Assert.Equal(3, backend.Placement(new ChatModelRef("local", Small.Id))!.Slots);
    }

    [Fact]
    public void Every_parallel_chat_adds_its_own_cache_and_buffers_to_the_estimate()
    {
        var (backend, _) = Create(GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader, "none"));
        using var owner = backend;
        var model = new ChatModelRef("local", Big.Id);
        var one = backend.EstimateMemory(model, Settings, 1)!;
        var four = backend.EstimateMemory(model, Settings, 4)!;
        var cache = ChatModelResources.KeyValueCacheBytes(Big, 8192);
        Assert.Equal(cache + ChatModelResources.PerContextBufferBytes, one.SlotBytes);
        // One parallel chat is the catalog's estimate; each further one adds a cache and buffers.
        Assert.Equal(ChatModelResources.EstimateBytes(Big, 8192), one.RamBytes);
        Assert.Equal(one.RamBytes + 3 * one.SlotBytes, four.RamBytes);
        Assert.Equal(0, four.VramBytes);
        Assert.Null(backend.EstimateMemory(new ChatModelRef("local", "missing"), Settings, 1));
    }

    [Fact]
    public async Task On_the_gpu_more_parallel_chats_leave_room_for_fewer_layers()
    {
        // 6 GB free on the GPU: the 4B model with one 8k cache fits completely, with eight caches only partly.
        var gpu = new GpuDevice
        {
            Index = 0, Name = "Test GPU", Kind = GpuDeviceKind.Discrete, MemoryBytes = 8 * Gb, FreeMemoryBytes = 6 * Gb, ApiVersion = "1.4.0", VendorId = 1, DeviceId = 1,
        };
        var (backend, runtime) = Create(new GpuProbeResult { LoaderFound = true, InstanceVersion = "1.4.0", Devices = [gpu] },
            new LlamaDevice("Vulkan0", "Test GPU", "gpu", 6 * Gb, 8 * Gb));
        runtime.GpuTokenDelay = TimeSpan.FromMilliseconds(1);
        runtime.CpuTokenDelay = TimeSpan.FromMilliseconds(60);
        using var owner = backend;
        var auto = Settings with { GpuAcceleration = GpuAccelerationModes.Auto };
        var model = new ChatModelRef("local", Big.Id);
        var one = await backend.LoadModelAsync(model, auto, 1, CancellationToken.None);
        Assert.True(one.UsesGpu, one.Reason + " " + backend.GetStatus().Acceleration?.ReasonDetail);
        Assert.Equal(one.TotalLayers, one.LayersOffloaded);
        var eight = await backend.LoadModelAsync(model, auto, 8, CancellationToken.None);
        Assert.True(eight.LayersOffloaded < one.LayersOffloaded, $"{eight.LayersOffloaded} of {eight.TotalLayers} layers with eight caches");
        // Eight caches do not fit next to the weights: a partial offload or (less than half of the layers) the CPU; the estimate says which.
        var estimate = backend.EstimateMemory(model, auto, 8)!;
        Assert.Equal(eight.UsesGpu, estimate.VramBytes > 0);
        var single = backend.EstimateMemory(model, auto, 1)!;
        Assert.True(single.VramBytes > 0);
        Assert.True(estimate.TotalBytes >= single.TotalBytes + 7 * ChatModelResources.KeyValueCacheBytes(Big, 8192));
    }
}
