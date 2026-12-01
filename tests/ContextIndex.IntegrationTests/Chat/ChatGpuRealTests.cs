// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Opt-in, on a real machine: <c>CONTEXTINDEX_TEST_GPU=1</c> with <c>CONTEXTINDEX_TEST_REASONING_MODELS_DIR</c> (a chat models folder with
/// <c>&lt;model id&gt;/&lt;catalog file&gt;</c>) and <c>CONTEXTINDEX_TEST_REASONING_MODEL</c> (default <c>qwen3-4b-q4km</c>).
/// <c>CONTEXTINDEX_TEST_GPU_MODE</c> = <c>auto</c> (default), <c>off</c> (CPU) or a GPU name as detected (e.g. an integrated GPU). The model is
/// loaded through the real backend (probe, Vulkan or CPU build, self-test), then a short and a long prompt are answered greedily
/// (temperature 0, fixed seed): time to the first token, prompt processing and generation speed, video memory and the answers are written to
/// the test output and appended as a JSON line to <c>CONTEXTINDEX_TEST_GPU_RESULTS</c>. The native runtime is chosen once per process: run one
/// mode per test process.
/// </summary>
public sealed class ChatGpuRealTests : IAsyncLifetime
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU") == "1";
    private static readonly string ModelId = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODEL") is { Length: > 0 } id ? id : "qwen3-4b-q4km";
    private static readonly string? ModelsDirectory = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODELS_DIR") is { Length: > 0 } path
                                                       && ChatModelCatalog.Find(ModelId) is { } model && File.Exists(Path.Combine(path, ModelId, model.FileName)) ? path : null;
    private static readonly string Mode = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_MODE") is { Length: > 0 } mode ? mode : "auto";
    private Factory? factory;

    private sealed class Factory(string modelsDirectory) : ChatTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:Chat:ModelsDirectory"] = modelsDirectory };
    }

    public async ValueTask InitializeAsync()
    {
        if (!Enabled || ModelsDirectory is null) return;
        factory = new Factory(ModelsDirectory);
        await factory.EnsureAdminAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (factory is not null) await factory.DisposeAsync();
    }

    /// <summary><c>CONTEXTINDEX_TEST_GPU_LAYERS</c>: an explicit layer count (the administrator's override, e.g. for an integrated GPU).</summary>
    private static readonly int Layers = int.TryParse(Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_LAYERS"), out var layers) ? layers : 0;

    private static ChatSettings Settings() => new()
    {
        Enabled = true, DefaultModel = "local:" + ModelId, ContextLength = 4096, GenerationTimeoutSeconds = 900, Runtime = new ChatRuntimeSettings { EnergySaving = false },
        GpuAcceleration = Mode == "off" ? GpuAccelerationModes.Off : GpuAccelerationModes.Auto,
        GpuDevice = Mode is "off" or "auto" ? null : Mode, GpuLayers = Layers,
    };

    /// <summary>About 1,500 tokens of technical prose (prompt processing dominates).</summary>
    private static string LongText()
    {
        var paragraph = "ContextIndex indexes source folders into a knowledge database: files are read, analyzers extract entities such as classes, " +
                        "methods, tables and documentation sections, relations connect them, and text chunks receive embeddings for semantic search. " +
                        "A project can combine several folders, each with its own include and exclude rules, and every run records what changed. ";
        var text = new StringBuilder();
        for (var i = 1; i <= 16; i++) text.Append("Section ").Append(i).Append(": ").Append(paragraph).Append('\n');
        return text.ToString();
    }

    private async Task<Dictionary<string, object?>> AskAsync(LlamaCppChatBackend backend, string label, string question, int maxTokens)
    {
        var stats = new GenerationStats();
        var request = new GenerationRequest
        {
            Model = ChatModelRef.Parse("local:" + ModelId), Messages = [new ChatPromptMessage(ChatPromptMessage.User, question + " /no_think")], Temperature = 0,
            MaxOutputTokens = maxTokens, Settings = Settings(), Seed = 1, TopK = 1, RepeatPenalty = 1,
        };
        var answer = new StringBuilder();
        var watch = Stopwatch.StartNew();
        double first = -1;
        await foreach (var piece in backend.GenerateAsync(request, stats, CancellationToken.None))
        {
            if (first < 0) first = watch.Elapsed.TotalMilliseconds;
            answer.Append(piece);
        }
        var total = watch.Elapsed.TotalMilliseconds;
        return new Dictionary<string, object?>
        {
            ["prompt"] = label, ["promptTokens"] = stats.PromptTokens, ["completionTokens"] = stats.CompletionTokens, ["firstTokenMs"] = Math.Round(first),
            ["promptTokensPerSecond"] = first > 0 ? Math.Round(stats.PromptTokens * 1000.0 / first, 1) : 0,
            ["generationTokensPerSecond"] = total - first > 0 && stats.CompletionTokens > 1 ? Math.Round((stats.CompletionTokens - 1) * 1000.0 / (total - first), 1) : 0,
            ["totalMs"] = Math.Round(total), ["accelerator"] = stats.Accelerator, ["answer"] = answer.ToString().Trim(),
        };
    }

    [Fact]
    public async Task A_real_model_runs_on_the_selected_backend_and_reports_its_speed()
    {
        Assert.SkipWhen(!Enabled || ModelsDirectory is null,
            "Set CONTEXTINDEX_TEST_GPU=1 and CONTEXTINDEX_TEST_REASONING_MODELS_DIR (optionally CONTEXTINDEX_TEST_REASONING_MODEL, CONTEXTINDEX_TEST_GPU_MODE).");
        var backend = factory!.Services.GetRequiredService<LlamaCppChatBackend>();
        // CONTEXTINDEX_TEST_GPU_FORCE=1 measures the raw device: a passed self-test is recorded first, so the GPU is used even when it is slower.
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_FORCE") == "1" && Mode is not ("off" or "auto"))
        {
            var probe = await factory.Services.GetRequiredService<IGpuProbe>().ProbeAsync();
            var device = probe.Devices.Single(d => d.Name == Mode);
            var tests = new GpuSelfTestStore(ModelsDirectory!);
            foreach (var all in new[] { true, false })
                tests.Save(GpuSelfTestStore.Key(device, all), new GpuSelfTest { Device = device.Name, AllLayers = all, Passed = true, Detail = "forced by the benchmark" });
        }
        var load = Stopwatch.StartNew();
        await backend.LoadAsync(ChatModelRef.Parse("local:" + ModelId), Settings(), CancellationToken.None);
        load.Stop();
        var status = backend.GetStatus();
        var acceleration = status.Acceleration!;
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_EXPECT_BACKEND") is { Length: > 0 } expected)
        {
            Assert.Equal(expected, acceleration.Backend);
            Assert.True(acceleration.LayersOffloaded > 0, acceleration.ReasonDetail);
        }
        if (Mode == "off") Assert.Equal(GpuBackends.Cpu, acceleration.Backend);
        // Warm-up (shader compilation, caches), then the measured prompts.
        await AskAsync(backend, "warm-up", "Say hello.", 8);
        var results = new List<Dictionary<string, object?>>
        {
            await AskAsync(backend, "short", "Explain in three sentences what a hash table is.", 160),
            await AskAsync(backend, "long", LongText() + "\nSummarize the text above in two sentences.", 160),
            // The same long prompt again: the first large batch compiles the GPU's matrix kernels (Vulkan pipelines are built on first use).
            await AskAsync(backend, "long-again", LongText() + "\nSummarize the text above in two sentences.", 160),
        };
        acceleration = (await backend.DescribeAccelerationAsync(Settings(), null, false, CancellationToken.None));
        var line = new Dictionary<string, object?>
        {
            ["model"] = ModelId, ["mode"] = Mode, ["native"] = status.NativeLibrary, ["backend"] = acceleration.Backend, ["device"] = acceleration.DeviceName,
            ["layers"] = $"{acceleration.LayersOffloaded}/{acceleration.TotalLayers}", ["vramUsedMb"] = acceleration.VramUsedBytes / 1048576,
            ["threads"] = acceleration.Threads, ["reason"] = acceleration.Reason, ["reasonDetail"] = acceleration.ReasonDetail,
            ["selfTest"] = acceleration.SelfTest is { } test ? $"GPU {test.GpuTokensPerSecond} / CPU {test.CpuTokensPerSecond} tok/s, passed {test.Passed}" : null,
            ["loadMs"] = load.ElapsedMilliseconds, ["results"] = results,
        };
        var json = JsonSerializer.Serialize(line);
        TestContext.Current.SendDiagnosticMessage(json);
        Console.WriteLine("[gpu] " + json);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_RESULTS") is { Length: > 0 } file) await File.AppendAllTextAsync(file, json + "\n");
        Assert.All(results, r => Assert.False(string.IsNullOrWhiteSpace((string?)r["answer"])));
        if (acceleration.UsesGpu) Assert.All(results, r => Assert.StartsWith(acceleration.Backend + ":", (string?)r["accelerator"], StringComparison.Ordinal));
        await backend.UnloadAsync();
    }
}
