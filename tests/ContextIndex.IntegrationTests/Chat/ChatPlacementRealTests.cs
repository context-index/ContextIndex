// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Opt-in, on a real machine: <c>CONTEXTINDEX_TEST_GPU_PLACEMENT=1</c> with <c>CONTEXTINDEX_TEST_REASONING_MODELS_DIR</c> (a chat models folder
/// with <c>&lt;model id&gt;/&lt;catalog file&gt;</c>) and <c>CONTEXTINDEX_TEST_REASONING_MODEL</c> (default <c>qwen3-1.7b-q8</c>). In one process
/// (the native runtime is chosen once): the model pinned to the first discrete GPU, then to the CPU, then to an integrated GPU when one is
/// detected - each loaded through the real runtime and backend and answering a short prompt greedily. The status (device, pin, notice) and the
/// speed of each step are written to the test output and appended as JSON lines to <c>CONTEXTINDEX_TEST_GPU_RESULTS</c>.
/// </summary>
public sealed class ChatPlacementRealTests : IAsyncLifetime
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_PLACEMENT") == "1";
    private static readonly string ModelId = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODEL") is { Length: > 0 } id ? id : "qwen3-1.7b-q8";
    private static readonly string? ModelsDirectory = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODELS_DIR") is { Length: > 0 } path
                                                       && ChatModelCatalog.Find(ModelId) is { } model && File.Exists(Path.Combine(path, ModelId, model.FileName)) ? path : null;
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

    private static ChatModelRef Model => ChatModelRef.Parse("local:" + ModelId);

    private static ChatSettings Settings(string? pin, string? name) => new()
    {
        Enabled = true, DefaultModel = Model.ToString(), ContextLength = 4096, GenerationTimeoutSeconds = 900,
        Runtime = new ChatRuntimeSettings
        {
            EnergySaving = false,
            Models = pin is null ? new Dictionary<string, ModelRuntimeOverride>()
                : new Dictionary<string, ModelRuntimeOverride>(StringComparer.Ordinal) { [Model.ToString()] = new() { Device = pin, DeviceName = name } },
        },
    };

    private static async Task<(string Answer, GenerationStats Stats, double Seconds)> AskAsync(ChatModelRuntime runtime, ChatSettings settings, ChatModelRef? model = null)
    {
        var stats = new GenerationStats();
        var answer = new StringBuilder();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        await foreach (var piece in runtime.GenerateAsync(new GenerationRequest
                       {
                           Model = model ?? Model, Messages = [new ChatPromptMessage(ChatPromptMessage.User, "Explain in three sentences what a hash table is. /no_think")],
                           Temperature = 0, MaxOutputTokens = 160, Settings = settings, Seed = 1, TopK = 1, RepeatPenalty = 1,
                       }, stats, new GenerationProgress(), CancellationToken.None))
            answer.Append(piece);
        return (answer.ToString().Trim(), stats, watch.Elapsed.TotalSeconds);
    }

    private static async Task ReportAsync(Dictionary<string, object?> line)
    {
        var json = JsonSerializer.Serialize(line);
        TestContext.Current.SendDiagnosticMessage(json);
        Console.WriteLine("[placement] " + json);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_RESULTS") is { Length: > 0 } file) await File.AppendAllTextAsync(file, json + "\n");
    }

    private async Task<ModelRuntimeStatus> StepAsync(ChatModelRuntime runtime, string step, ChatSettings settings)
    {
        if (runtime.IsLoaded(Model)) await runtime.ReloadAsync(Model, settings, "real-test", null, CancellationToken.None);
        else await runtime.LoadAsync(Model, settings, "real-test", null, CancellationToken.None);
        await AskAsync(runtime, settings); // warm-up (Vulkan pipelines are built on first use)
        var (answer, stats, seconds) = await AskAsync(runtime, settings);
        var status = Assert.Single(runtime.GetStatus(settings).Models, m => m.Ref == Model.ToString());
        await ReportAsync(new Dictionary<string, object?>
        {
            ["step"] = step, ["pin"] = status.DevicePin, ["pinName"] = status.DevicePinName, ["backend"] = status.Placement?.Backend, ["device"] = status.Placement?.DeviceName,
            ["deviceId"] = status.Placement?.DeviceId, ["pinned"] = status.Placement?.Pinned, ["layers"] = $"{status.Placement?.LayersOffloaded}/{status.Placement?.TotalLayers}",
            ["reason"] = status.Placement?.Reason, ["notice"] = status.Placement?.Notice, ["noticeDetail"] = status.Placement?.NoticeDetail,
            ["pinNotice"] = status.PinNotice?.Reason, ["pinNoticeDetail"] = status.PinNotice?.Detail, ["accelerator"] = stats.Accelerator,
            ["tokensPerSecond"] = status.LastTokensPerSecond, ["completionTokens"] = stats.CompletionTokens, ["seconds"] = Math.Round(seconds, 2),
            ["instances"] = status.Instances.Count, ["answer"] = answer.Length > 120 ? answer[..120] : answer,
        });
        Assert.False(string.IsNullOrWhiteSpace(answer));
        return status;
    }

    [Fact]
    public async Task A_real_model_pinned_to_the_discrete_gpu_then_the_cpu_then_the_integrated_gpu()
    {
        Assert.SkipWhen(!Enabled || ModelsDirectory is null,
            "Set CONTEXTINDEX_TEST_GPU_PLACEMENT=1 and CONTEXTINDEX_TEST_REASONING_MODELS_DIR (optionally CONTEXTINDEX_TEST_REASONING_MODEL).");
        var probe = await factory!.Services.GetRequiredService<IGpuProbe>().ProbeAsync();
        await ReportAsync(new Dictionary<string, object?>
        {
            ["step"] = "probe", ["devices"] = probe.Devices.Select(d => $"#{d.Index} {d.Name} ({d.Kind}, {d.StableId}, driver {d.DriverUuid}, supported {d.Supported})").ToList(),
        });
        var runtime = factory.Services.GetRequiredService<ChatModelRuntime>();
        var discrete = probe.Devices.FirstOrDefault(d => d.Kind == GpuDeviceKind.Discrete && d.Supported);
        if (discrete is not null)
        {
            var onGpu = await StepAsync(runtime, "pinned-discrete", Settings(ModelDevicePins.Gpu(discrete), discrete.Name));
            Assert.True(onGpu.Placement!.UsesGpu, onGpu.Placement.Reason);
            Assert.Equal((discrete.StableId, true), (onGpu.Placement.DeviceId, onGpu.Placement.Pinned));
        }
        var cpu = await StepAsync(runtime, "pinned-cpu", Settings(ModelDevicePins.Cpu, null));
        Assert.Equal((false, GpuFallbackReasons.PinnedCpu), (cpu.Placement!.UsesGpu, cpu.Placement.Reason));
        if (probe.Devices.FirstOrDefault(d => d.Kind == GpuDeviceKind.Integrated) is { } integrated)
        {
            var igpu = await StepAsync(runtime, "pinned-integrated", Settings(ModelDevicePins.Gpu(integrated), integrated.Name));
            // Either it runs there, or the reason is shown and the automatic placement is used.
            Assert.True(igpu.Placement!.DeviceId == integrated.StableId || igpu.PinNotice is not null || igpu.Placement.Notice is not null,
                "a pinned GPU that is not used must say why");
            if (igpu.Placement.DeviceId != integrated.StableId) Assert.False(igpu.Placement.Pinned);
        }
        await runtime.UnloadAllAsync();
    }

    /// <summary>The second model of the two-model check (<c>CONTEXTINDEX_TEST_SECOND_MODEL</c>, default <c>qwen3-4b-q4km</c>), when installed.</summary>
    private static ChatModelRef? Second =>
        (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_SECOND_MODEL") is { Length: > 0 } id ? id : "qwen3-4b-q4km") is var second
        && ModelsDirectory is not null && ChatModelCatalog.Find(second) is { } model && File.Exists(Path.Combine(ModelsDirectory, second, model.FileName))
            ? ChatModelRef.Parse("local:" + second) : null;

    /// <summary>
    /// Two real models loaded side by side, each pinned on its own card through <c>PUT /api/v1/admin/chat/models/{ref}/device</c>: model A
    /// on the discrete GPU and model B on the CPU, then B on the integrated GPU. Each step reports where each model runs (device, layers,
    /// tokens per second, the reason when it is not where it is pinned).
    /// </summary>
    [Fact]
    public async Task Two_real_models_pinned_on_their_cards_run_where_each_is_pinned()
    {
        Assert.SkipWhen(!Enabled || ModelsDirectory is null || Second is null,
            "Set CONTEXTINDEX_TEST_GPU_PLACEMENT=1 and CONTEXTINDEX_TEST_REASONING_MODELS_DIR with two installed models (CONTEXTINDEX_TEST_SECOND_MODEL).");
        var probe = await factory!.Services.GetRequiredService<IGpuProbe>().ProbeAsync();
        var discrete = probe.Devices.FirstOrDefault(d => d.Kind == GpuDeviceKind.Discrete && d.Supported);
        Assert.SkipWhen(discrete is null, "No discrete GPU.");
        var a = Model;
        var b = Second!.Value;
        var store = factory.Services.GetRequiredService<ContextIndex.Infrastructure.Chat.ChatSettingsStore>();
        await store.SaveAsync(Settings(null, null) with
        {
            ActiveModels = [b.ToString()], ContextBudgetTokens = 2048, MaxOutputTokens = 512,
            Runtime = new ChatRuntimeSettings { EnergySaving = false, MaxLoadedModels = 2, AutoLoad = false },
        }, "real-test", null);
        using var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);

        async Task PinAsync(ChatModelRef model, string device)
        {
            var response = await admin.PutAsJsonAsync(
                $"/api/v1/admin/chat/models/{Uri.EscapeDataString(model.ToString())}/device", new { device });
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }

        var runtime = factory.Services.GetRequiredService<ChatModelRuntime>();
        async Task<ModelRuntimeStatus> RunAsync(string step, ChatModelRef model)
        {
            store.Invalidate();
            var settings = await store.GetAsync();
            if (runtime.IsLoaded(model)) await runtime.ReloadAsync(model, settings, "real-test", null, CancellationToken.None);
            else await runtime.LoadAsync(model, settings, "real-test", null, CancellationToken.None);
            await AskAsync(runtime, settings, model);
            var (answer, stats, seconds) = await AskAsync(runtime, settings, model);
            var status = Assert.Single(runtime.GetStatus(settings).Models, m => m.Ref == model.ToString());
            await ReportAsync(new Dictionary<string, object?>
            {
                ["step"] = step, ["model"] = model.ToString(), ["pin"] = status.DevicePin, ["pinName"] = status.DevicePinName, ["backend"] = status.Placement?.Backend,
                ["device"] = status.Placement?.DeviceName, ["pinned"] = status.Placement?.Pinned, ["layers"] = $"{status.Placement?.LayersOffloaded}/{status.Placement?.TotalLayers}",
                ["reason"] = status.Placement?.Reason, ["notice"] = status.Placement?.Notice, ["noticeDetail"] = status.Placement?.NoticeDetail,
                ["pinNotice"] = status.PinNotice?.Reason, ["pinNoticeDetail"] = status.PinNotice?.Detail, ["tokensPerSecond"] = status.LastTokensPerSecond,
                ["completionTokens"] = stats.CompletionTokens, ["seconds"] = Math.Round(seconds, 2), ["loadedModels"] = runtime.GetStatus(settings).LoadedModels,
            });
            Assert.False(string.IsNullOrWhiteSpace(answer));
            return status;
        }

        await PinAsync(a, ModelDevicePins.Gpu(discrete!));
        await PinAsync(b, ModelDevicePins.Cpu);
        var onGpu = await RunAsync("A-pinned-discrete", a);
        var onCpu = await RunAsync("B-pinned-cpu", b);
        Assert.True(runtime.IsLoaded(a) && runtime.IsLoaded(b), "both models are loaded side by side");
        Assert.Equal((true, discrete!.StableId, true), (onGpu.Placement!.UsesGpu, onGpu.Placement.DeviceId, onGpu.Placement.Pinned));
        Assert.Equal((false, GpuFallbackReasons.PinnedCpu), (onCpu.Placement!.UsesGpu, onCpu.Placement.Reason));

        if (probe.Devices.FirstOrDefault(d => d.Kind == GpuDeviceKind.Integrated) is { } integrated)
        {
            await PinAsync(b, ModelDevicePins.Gpu(integrated));
            var igpu = await RunAsync("B-pinned-integrated", b);
            // Either it runs on the integrated GPU, or it says why it does not (never silently on the other card).
            Assert.True(igpu.Placement!.DeviceId == integrated.StableId || igpu.PinNotice is not null || igpu.Placement.Notice is not null,
                "a pinned GPU that is not used must say why");
            var again = Assert.Single(runtime.GetStatus(await store.GetAsync()).Models, m => m.Ref == a.ToString());
            Assert.Equal(discrete.StableId, again.Placement!.DeviceId);
        }
        await runtime.UnloadAllAsync();
    }
}
