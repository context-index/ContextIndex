// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.CompilerServices;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// Browser-test models that occupy memory (<c>mem:alpha</c>, <c>mem:beta</c>), loaded and unloaded by the shared runtime like local GGUF models.
/// A question containing "hold" streams its first words and then waits until <see cref="Release"/>, so tests can look at running answers.
/// </summary>
public sealed class FakeResidentChatBackend : IChatBackend, IResidentModelBackend
{
    public const string Alpha = "mem:alpha";
    public const string Beta = "mem:beta";
    private readonly Lock sync = new();
    private readonly HashSet<string> loaded = new(StringComparer.Ordinal);
    private readonly HashSet<string> cpuPinned = new(StringComparer.Ordinal);
    private TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public string Provider => "mem";

    public void Release()
    {
        TaskCompletionSource previous;
        lock (sync)
        {
            previous = hold;
            hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        previous.TrySetResult();
    }

    public Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<ChatModelOption>>(
        [
            new ChatModelOption { Ref = Alpha, DisplayName = "Alpha 4B", Provider = Provider, Available = true },
            new ChatModelOption { Ref = Beta, DisplayName = "Beta 3B", Provider = Provider, Available = true },
        ]);

    public Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult(model.Name is "alpha" or "beta" ? ModelAvailability.Yes : new ModelAvailability(false, "unknown"));

    public ModelMemoryEstimate? EstimateMemory(ChatModelRef model, ChatSettings settings, int slots) =>
        new((model.Name == "alpha" ? 2_600L : 1_900L) * 1024 * 1024 + slots * 750L * 1024 * 1024, 0, 750L * 1024 * 1024, slots);

    public Task<ModelPlacement> LoadModelAsync(ChatModelRef model, ChatSettings settings, int slots, CancellationToken cancellationToken) =>
        LoadInstanceAsync(new ModelInstanceLoad(model, ModelInstances.Default, settings, slots, InstanceTarget.Automatic), cancellationToken);

    /// <summary>The GPUs this fake offers the placement (none by default: then a pinned GPU is "missing" and the usual devices are used).</summary>
    public List<GpuDevice> Gpus { get; } = [];

    /// <summary>
    /// Model name → the GPU it runs on instead of its pinned GPU, with the backend's reason and detail (the pinned GPU refused it at load, as
    /// an integrated GPU does when the free system memory is too small).
    /// </summary>
    public Dictionary<string, (GpuDevice Device, string Reason, string Detail)> RunElsewhere { get; } = new(StringComparer.Ordinal);

    private readonly Dictionary<string, GpuDevice> onGpu = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<DeviceBudget>> DeviceBudgetsAsync(ChatSettings settings, CancellationToken cancellationToken)
    {
        lock (sync) return Task.FromResult<IReadOnlyList<DeviceBudget>>(Gpus.Select(g => new DeviceBudget(g, 0, g.FreeMemoryBytes ?? g.MemoryBytes, g.Supported)).ToList());
    }

    /// <summary>How long a load takes (150 ms by default).</summary>
    public TimeSpan LoadDuration { get; set; } = TimeSpan.FromMilliseconds(150);
    /// <summary>The load reports llama.cpp-like progress and placement: alpha offloads 24 of 28 layers to its "GPU", beta reads all on the "CPU" (ticks every 40 ms); false: none.</summary>
    public bool ReportProgress { get; set; }

    /// <summary>A model pinned to the CPU or a GPU runs there (the placement says it is the pin); other targets use the model's usual device.</summary>
    public async Task<ModelPlacement> LoadInstanceAsync(ModelInstanceLoad load, CancellationToken cancellationToken)
    {
        if (ReportProgress && load.Progress is { } progress)
        {
            // The placement as llama.cpp would plan it: alpha has 28 layers, 24 of them on the "GPU"; beta keeps all on the CPU.
            progress.Layers(28, load.Model.Name == "alpha" ? 24 : 0);
            progress.Phase(load.Model.Name == "alpha" ? ModelLoadPhases.Offloading : ModelLoadPhases.Reading);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.Elapsed < LoadDuration)
            {
                await Task.Delay(40, cancellationToken);
                if (!progress.Report(Math.Min(1, watch.Elapsed / LoadDuration))) throw new OperationCanceledException(cancellationToken);
            }
            progress.Phase(ModelLoadPhases.CreatingContext);
            await Task.Delay(100, cancellationToken);
        }
        else await Task.Delay(LoadDuration, cancellationToken);
        lock (sync)
        {
            loaded.Add(load.Model.Name);
            cpuPinned.Remove(load.Model.Name);
            onGpu.Remove(load.Model.Name);
            if (load.Target.Kind == ContextIndex.Core.Plugins.PlacementKinds.Cpu) cpuPinned.Add(load.Model.Name);
            if (load.Target is { Kind: ContextIndex.Core.Plugins.PlacementKinds.Device, Device: { } device }) onGpu[load.Model.Name] = device;
        }
        return Placement(load.Model)! with { Slots = load.Slots };
    }

    public Task UnloadModelAsync(ChatModelRef model)
    {
        lock (sync) loaded.Remove(model.Name);
        return Task.CompletedTask;
    }

    public ModelPlacement? Placement(ChatModelRef model)
    {
        lock (sync)
        {
            if (!loaded.Contains(model.Name)) return null;
            if (cpuPinned.Contains(model.Name))
                return new ModelPlacement { Backend = GpuBackends.Cpu, RamBytes = 2_650L << 20, Threads = 8, ContextLength = 8192, Reason = GpuFallbackReasons.PinnedCpu, Pinned = true };
            if (onGpu.TryGetValue(model.Name, out var gpu))
            {
                (GpuDevice Device, string Reason, string Detail)? elsewhere = RunElsewhere.TryGetValue(model.Name, out var other) ? other : null;
                var used = elsewhere?.Device ?? gpu;
                return new ModelPlacement
                {
                    Backend = GpuBackends.Vulkan, DeviceName = used.Name, DeviceId = used.StableId, DeviceKind = used.Kind, LayersOffloaded = 29, TotalLayers = 29,
                    VramBytes = 2_200L << 20, VramMeasured = true, Threads = 4, ContextLength = 8192, Pinned = elsewhere is null,
                    Notice = elsewhere?.Reason, NoticeDetail = elsewhere?.Detail,
                };
            }
            return model.Name == "alpha"
                ? new ModelPlacement { Backend = GpuBackends.Vulkan, DeviceName = "Test GPU 8 GB", LayersOffloaded = 37, TotalLayers = 37, VramBytes = 3_100L << 20, VramMeasured = true, Threads = 4, ContextLength = 8192 }
                : new ModelPlacement { Backend = GpuBackends.Cpu, RamBytes = 2_650L << 20, Threads = 8, ContextLength = 8192, Reason = GpuFallbackReasons.FewLayers };
        }
    }

    public SystemMemory Memory() => new(32L << 30, 20L << 30);

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Task wait;
        lock (sync) wait = hold.Task;
        var text = request.Messages[^1].Content;
        foreach (var word in new[] { "Working ", "on ", "it: " })
        {
            await Task.Delay(40, cancellationToken);
            stats.CompletionTokens++;
            yield return word;
        }
        if (text.Contains("hold", StringComparison.Ordinal)) await wait.WaitAsync(cancellationToken);
        foreach (var word in $"an answer from {request.Model.Name} in three short sentences. It is complete. Done.".Split(' '))
        {
            await Task.Delay(30, cancellationToken);
            stats.CompletionTokens++;
            yield return word + " ";
        }
    }
}
