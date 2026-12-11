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
/// Opt-in: two real models in parallel through the shared runtime and llama.cpp. <c>CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR</c> contains the catalog
/// files of Qwen3 1.7B Q8_0 (<c>qwen3-1.7b-q8/</c>) and Gemma 3 4B Q4_K_M (<c>gemma-3-4b-it-q4km/</c>); <c>CONTEXTINDEX_TEST_GPU_MODE=off</c> keeps
/// the CPU. Measures each model alone, both models at the same time, and one model with two parallel chats (tokens per second, working set,
/// video memory) and writes the figures to the test output.
/// </summary>
public sealed class ChatParallelRealTests
{
    private static readonly string? Directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR") is { Length: > 0 } path
                                                 && File.Exists(Path.Combine(path, "qwen3-1.7b-q8", "Qwen3-1.7B-Q8_0.gguf")) ? path : null;
    private static readonly ChatCatalogModel Qwen = ChatModelCatalog.Find("qwen3-1.7b-q8")!;
    private static readonly ChatCatalogModel Gemma = ChatModelCatalog.Find("gemma-3-4b-it-q4km")!;

    private sealed class Store(string directory) : IChatModelStore
    {
        public string ModelsDirectory => directory;

        public IReadOnlyList<InstalledChatModel> List() =>
            new[] { Qwen, Gemma }.Where(m => File.Exists(Path.Combine(directory, m.Id, m.FileName))).Select(m => new InstalledChatModel
            {
                Id = m.Id, DisplayName = m.DisplayName, FileName = m.FileName, FilePath = Path.Combine(directory, m.Id, m.FileName), SizeBytes = m.SizeBytes,
                Source = ChatModelSources.Catalog, CatalogId = m.Id, Verified = true,
            }).ToList();

        public InstalledChatModel? Find(string id) => List().FirstOrDefault(m => m.Id == id);
    }

    private static async Task<(int Tokens, double Seconds, double FirstTokenSeconds)> AskAsync(ChatModelRuntime runtime, ChatModelRef model, ChatSettings settings, string question)
    {
        var stats = new GenerationStats();
        var watch = Stopwatch.StartNew();
        double first = 0;
        await foreach (var _ in runtime.GenerateAsync(new GenerationRequest
                       {
                           Model = model, Settings = settings, Temperature = 0, Seed = 1, MaxOutputTokens = 160,
                           Messages = [new ChatPromptMessage(ChatPromptMessage.User, question + " /no_think")],
                       }, stats, new GenerationProgress(), CancellationToken.None))
            if (first == 0) first = watch.Elapsed.TotalSeconds;
        return (stats.CompletionTokens, watch.Elapsed.TotalSeconds - first, first);
    }

    private static string Rate((int Tokens, double Seconds, double First) r) => $"{r.Tokens} tokens, {(r.Tokens - 1) / Math.Max(0.001, r.Seconds):0.0} tokens/s, first token {r.First:0.00} s";

    [Fact]
    public async Task Two_real_models_answer_in_parallel_and_one_model_serves_two_chats()
    {
        Assert.SkipWhen(Directory is null, "Set CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR to a folder with the Qwen3 1.7B and Gemma 3 4B catalog files.");
        var output = TestContext.Current.TestOutputHelper!;
        var off = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_MODE") == "off";
        using var backend = new LlamaCppChatBackend(new Store(Directory!), new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, new LlamaNativeRuntime(),
            new VulkanGpuProbe(NullLogger<VulkanGpuProbe>.Instance));
        var runtime = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance);
        var settings = new ChatSettings
        {
            Enabled = true, ContextLength = 4096, GenerationTimeoutSeconds = 900, MaxConcurrentGenerations = 4,
            GpuAcceleration = off ? GpuAccelerationModes.Off : GpuAccelerationModes.Auto,
            Runtime = new ChatRuntimeSettings { DefaultParallelChats = 2, MaxLoadedModels = 2, EnergySaving = false },
        };
        var qwen = new ChatModelRef("local", Qwen.Id);
        var gemma = new ChatModelRef("local", Gemma.Id);
        const string question = "Explain in five sentences how a hash table handles collisions.";
        var process = Process.GetCurrentProcess();
        process.Refresh();
        var before = process.WorkingSet64;

        // Load both and warm up (first GPU use compiles shaders).
        await AskAsync(runtime, qwen, settings, "Say hello.");
        process.Refresh();
        var afterQwen = process.WorkingSet64;
        await AskAsync(runtime, gemma, settings, "Say hello.");
        process.Refresh();
        var afterBoth = process.WorkingSet64;
        var status = runtime.GetStatus(settings);
        foreach (var model in status.Models)
            output.WriteLine($"{model.Ref}: {model.State}, {ChatModelRuntime.Describe(model.Placement!)}, RAM estimate {model.Memory!.RamBytes / 1048576.0:0} MB, " +
                             $"VRAM {model.Placement!.VramBytes / 1048576.0:0} MB ({(model.Placement.VramMeasured ? "measured" : "estimate")}), per chat {model.Memory.SlotBytes / 1048576.0:0} MB, load {model.LastLoadMs} ms");
        output.WriteLine($"Working set: {before / 1048576.0:0} MB before, {afterQwen / 1048576.0:0} MB with Qwen3 1.7B, {afterBoth / 1048576.0:0} MB with both");
        Assert.Equal(2, status.LoadedModels);

        var qwenAlone = await AskAsync(runtime, qwen, settings, question);
        var gemmaAlone = await AskAsync(runtime, gemma, settings, question);
        output.WriteLine($"Alone: Qwen3 1.7B {Rate(qwenAlone)}; Gemma 3 4B {Rate(gemmaAlone)}");

        var watch = Stopwatch.StartNew();
        var both = await Task.WhenAll(AskAsync(runtime, qwen, settings, question), AskAsync(runtime, gemma, settings, question));
        output.WriteLine($"Both models at once ({watch.Elapsed.TotalSeconds:0.0} s wall): Qwen3 1.7B {Rate(both[0])}; Gemma 3 4B {Rate(both[1])}");

        watch.Restart();
        var twoChats = await Task.WhenAll(AskAsync(runtime, qwen, settings, question), AskAsync(runtime, qwen, settings, question + " Use an example."));
        process.Refresh();
        output.WriteLine($"Qwen3 1.7B, two parallel chats ({watch.Elapsed.TotalSeconds:0.0} s wall): {Rate(twoChats[0])}; {Rate(twoChats[1])}; " +
                         $"working set {process.WorkingSet64 / 1048576.0:0} MB, peak {process.PeakWorkingSet64 / 1048576.0:0} MB");
        Assert.All(both.Concat(twoChats), r => Assert.True(r.Tokens > 10));
        Assert.Equal(0, runtime.Load.Active);
        await runtime.UnloadAllAsync();
        Assert.Empty(backend.GetStatus().LoadedModels);
    }
}
