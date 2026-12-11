// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Opt-in, real llama.cpp: the first model of the process is pinned to the CPU, the second to the first usable discrete GPU (else any usable
/// GPU). <c>CONTEXTINDEX_TEST_PINNED_MODELS_DIR</c> contains the catalog files of Qwen3 4B Q4_K_M (<c>qwen3-4b-q4km/</c>) and Gemma 3 4B Q4_K_M
/// (<c>gemma-3-4b-it-q4km/</c>); the files are only read (the GPU markers and self-test results go to a temporary folder). The native runtime is
/// chosen by the first load: it must be the Vulkan build whenever a usable GPU exists, so that the GPU model needs no restart, and the Vulkan
/// build must run the CPU-pinned model on the CPU (0 GPU layers). <c>CONTEXTINDEX_TEST_GPU_MODE=off</c> measures the CPU build instead (the
/// baseline for the CPU-pinned speed). The figures (tokens per second, placement) go to the test output.
/// </summary>
public sealed class ChatCpuPinnedFirstRealTests : IDisposable
{
    private static readonly string? Source = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_PINNED_MODELS_DIR") is { Length: > 0 } path
                                              && File.Exists(Path.Combine(path, "qwen3-4b-q4km", "Qwen3-4B-Q4_K_M.gguf"))
                                              && File.Exists(Path.Combine(path, "gemma-3-4b-it-q4km", "gemma-3-4b-it-Q4_K_M.gguf")) ? path : null;
    private static readonly ChatCatalogModel Qwen = ChatModelCatalog.Find("qwen3-4b-q4km")!;
    private static readonly ChatCatalogModel Gemma = ChatModelCatalog.Find("gemma-3-4b-it-q4km")!;
    private readonly string markers = Path.Combine(Path.GetTempPath(), "ci-pinned-real-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(markers)) Directory.Delete(markers, recursive: true);
    }

    /// <summary>The models from the (read-only) source folder; the backend's own files (GPU marker, self-test results) in <paramref name="markers"/>.</summary>
    private sealed class Store(string source, string markers) : IChatModelStore
    {
        public string ModelsDirectory => markers;

        public IReadOnlyList<InstalledChatModel> List() =>
            new[] { Qwen, Gemma }.Select(m => new InstalledChatModel
            {
                Id = m.Id, DisplayName = m.DisplayName, FileName = m.FileName, FilePath = Path.Combine(source, m.Id, m.FileName), SizeBytes = new FileInfo(Path.Combine(source, m.Id, m.FileName)).Length,
                Source = ChatModelSources.Catalog, CatalogId = m.Id, Verified = true,
            }).ToList();

        public InstalledChatModel? Find(string id) => List().FirstOrDefault(m => m.Id == id);
    }

    private static async Task<(int Tokens, double Seconds)> AskAsync(ChatModelRuntime runtime, ChatModelRef model, ChatSettings settings, string question)
    {
        var stats = new GenerationStats();
        var watch = Stopwatch.StartNew();
        double first = 0;
        await foreach (var _ in runtime.GenerateAsync(new GenerationRequest
                       {
                           Model = model, Settings = settings, Temperature = 0, Seed = 1, MaxOutputTokens = 128,
                           Messages = [new ChatPromptMessage(ChatPromptMessage.User, question + " /no_think")],
                       }, stats, new GenerationProgress(), CancellationToken.None))
            if (first == 0) first = watch.Elapsed.TotalSeconds;
        return (stats.CompletionTokens, watch.Elapsed.TotalSeconds - first);
    }

    private static string Rate((int Tokens, double Seconds) r) => $"{r.Tokens} tokens, {(r.Tokens - 1) / Math.Max(0.001, r.Seconds):0.0} tokens/s";

    [Fact]
    public async Task A_cpu_pinned_first_model_leaves_the_vulkan_build_to_a_gpu_pinned_model_loaded_after_it()
    {
        Assert.SkipWhen(Source is null, "Set CONTEXTINDEX_TEST_PINNED_MODELS_DIR to a folder with the Qwen3 4B and Gemma 3 4B catalog files.");
        var output = TestContext.Current.TestOutputHelper!;
        var off = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_MODE") == "off";
        var probe = new VulkanGpuProbe(NullLogger<VulkanGpuProbe>.Instance);
        var runtime = new LlamaNativeRuntime();
        using var backend = new LlamaCppChatBackend(new Store(Source!, markers), new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, runtime, probe);
        var shared = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance);
        var devices = off ? [] : (await probe.ProbeAsync()).Devices.Where(d => d.Supported).ToList();
        var gpu = devices.OrderByDescending(d => d.Kind == GpuDeviceKind.Discrete).FirstOrDefault();
        var qwen = new ChatModelRef("local", Qwen.Id);
        var gemma = new ChatModelRef("local", Gemma.Id);
        var overrides = new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal) { [qwen.ToString()] = new() { Device = ModelDevicePins.Cpu } };
        if (gpu is not null) overrides[gemma.ToString()] = new() { Device = ModelDevicePins.Gpu(gpu), DeviceName = gpu.Name };
        var settings = new ChatSettings
        {
            Enabled = true, ContextLength = 4096, GenerationTimeoutSeconds = 900, GpuAcceleration = off ? GpuAccelerationModes.Off : GpuAccelerationModes.Auto,
            Runtime = new ChatRuntimeSettings { MaxLoadedModels = 2, EnergySaving = false, Models = overrides },
        };
        shared.Apply(settings);
        const string question = "Explain in five sentences how a hash table handles collisions.";

        // The first load of the process: the CPU-pinned model.
        await AskAsync(shared, qwen, settings, "Say hello.");
        output.WriteLine($"Native runtime after the CPU-pinned first load: {runtime.Native?.Description} (Vulkan: {runtime.Native?.Vulkan}); GPUs: " +
                         string.Join(", ", devices.Select(d => d.Name)));
        var qwenRate = await AskAsync(shared, qwen, settings, question);
        var qwenCard = shared.GetStatus(settings).Models.Single(m => m.Ref == qwen.ToString());
        output.WriteLine($"Qwen3 4B pinned to the CPU: {ChatModelRuntime.Describe(qwenCard.Placement!)}, threads {qwenCard.Placement!.Threads}: {Rate(qwenRate)}");
        Assert.False(qwenCard.Placement.UsesGpu);
        Assert.Equal(0, qwenCard.Placement.LayersOffloaded);
        Assert.Equal(!off && gpu is not null, runtime.Native!.Vulkan);

        // The second model, pinned to the GPU: on the GPU without a restart.
        await AskAsync(shared, gemma, settings, "Say hello.");
        var gemmaRate = await AskAsync(shared, gemma, settings, question);
        var gemmaCard = shared.GetStatus(settings).Models.Single(m => m.Ref == gemma.ToString());
        output.WriteLine($"Gemma 3 4B {(gpu is null ? "automatic" : "pinned to " + gpu.Name)}: {ChatModelRuntime.Describe(gemmaCard.Placement!)}: {Rate(gemmaRate)}" +
                         (gemmaCard.PinNotice is { } notice ? $"; pin notice {notice.Reason}: {notice.Detail}" : ""));
        if (!off && gpu is not null)
        {
            Assert.True(gemmaCard.Placement!.UsesGpu, gemmaCard.Placement.Reason);
            Assert.Null(gemmaCard.PinNotice);
            Assert.NotEqual(GpuFallbackReasons.RestartRequired, gemmaCard.Placement.Notice);
        }
        // The CPU model still answers after the GPU model was loaded.
        var again = await AskAsync(shared, qwen, settings, question);
        output.WriteLine($"Qwen3 4B on the CPU again (next to the GPU model): {Rate(again)}");
        Assert.All(new[] { qwenRate, gemmaRate, again }, r => Assert.True(r.Tokens > 10));
        await shared.UnloadAllAsync();
    }
}
