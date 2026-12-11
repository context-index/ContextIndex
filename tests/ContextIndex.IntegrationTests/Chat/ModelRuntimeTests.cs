// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>A clock the tests move (energy saving, schedules); the time zone is configurable.</summary>
public sealed class ManualTimeProvider(DateTimeOffset start, TimeZoneInfo? zone = null) : TimeProvider
{
    private DateTimeOffset now = start;
    public override DateTimeOffset GetUtcNow() => now;
    public override TimeZoneInfo LocalTimeZone { get; } = zone ?? TimeZoneInfo.Utc;
    public void Advance(TimeSpan by) => now += by;
    public void Set(DateTimeOffset value) => now = value;
}

/// <summary>
/// A provider whose models occupy memory (<c>mem:&lt;name&gt;</c>), like the local llama.cpp runtime: models are loaded and unloaded by the shared
/// runtime, each needs <see cref="WeightBytes"/> plus <see cref="SlotBytes"/> per parallel chat. A question containing "hold" streams until
/// <see cref="Release"/>; the backend records how many generations of each model ran at the same time and fails if one ever runs on a model that
/// is not loaded. Instances (replicas of a placement plugin) are loaded under <c>name#id</c>; with <see cref="Gpus"/> an instance placed on a
/// GPU reserves <see cref="VramBytes"/> there (<see cref="IResidentModelBackend.DeviceBudgetsAsync"/>).
/// </summary>
public sealed class FakeResidentBackend : IChatBackend, IResidentModelBackend
{
    public const string ProviderName = "mem";
    private readonly Lock sync = new();
    private readonly HashSet<string> loaded = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> running = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> instanceRunning = new(StringComparer.Ordinal);
    private readonly Dictionary<string, InstanceTarget> targets = new(StringComparer.Ordinal);
    private TaskCompletionSource hold = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>GPUs the placement may use (none by default: the fake runs on the "CPU").</summary>
    public List<GpuDevice> Gpus { get; } = [];
    /// <summary>Video memory an instance on a GPU reserves there.</summary>
    public long VramBytes { get; set; } = 6L << 30;
    /// <summary>The model's shape (for the GPU room check; null: unknown).</summary>
    public ModelShape? Shape { get; set; }
    /// <summary>Where an automatic load ends up (null: the "CPU"), e.g. partly on a GPU.</summary>
    public ModelPlacement? AutomaticPlacement { get; set; }
    /// <summary>Instance key (<c>name</c> or <c>name#id</c>) → the most generations it ran at the same time.</summary>
    public ConcurrentDictionary<string, int> MaxRunningInstance { get; } = new(StringComparer.Ordinal);
    /// <summary>Instance key → generations it answered.</summary>
    public ConcurrentDictionary<string, int> Answered { get; } = new(StringComparer.Ordinal);

    private static string Key(string model, string instance) => instance == ModelInstances.Default ? model : model + "#" + instance;

    public InstanceTarget? TargetOf(string model, string instance = ModelInstances.Default)
    {
        lock (sync) return targets.TryGetValue(Key(model, instance), out var target) ? target : null;
    }

    public string Provider => ProviderName;
    public long WeightBytes { get; set; } = 2L << 30;
    public long SlotBytes { get; set; } = 512L << 20;
    public SystemMemory Machine { get; set; } = new(16L << 30, 12L << 30);
    public TimeSpan LoadDelay { get; set; } = TimeSpan.FromMilliseconds(20);
    /// <summary>Model name → the reason its load fails.</summary>
    public ConcurrentDictionary<string, string> Failures { get; } = new(StringComparer.Ordinal);
    public ConcurrentQueue<(string Model, int Slots)> Loads { get; } = new();
    public ConcurrentQueue<string> Unloads { get; } = new();
    public ConcurrentDictionary<string, int> MaxRunning { get; } = new(StringComparer.Ordinal);
    public int Violations;

    public IReadOnlyList<string> Loaded
    {
        get
        {
            lock (sync) return loaded.Order(StringComparer.Ordinal).ToList();
        }
    }

    public int Running(string model)
    {
        lock (sync) return running.GetValueOrDefault(model);
    }

    /// <summary>Lets every "hold" generation finish (later ones hold again).</summary>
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
        Task.FromResult<IReadOnlyList<ChatModelOption>>(new[] { "alpha", "beta", "gamma" }.Select(n => new ChatModelOption
        {
            Ref = $"{ProviderName}:{n}", DisplayName = "Mem " + n, Provider = ProviderName, Available = true,
        }).ToList());

    public Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult(model.Name is "alpha" or "beta" or "gamma" ? ModelAvailability.Yes : new ModelAvailability(false, "unknown"));

    public ModelMemoryEstimate? EstimateMemory(ChatModelRef model, ChatSettings settings, int slots) =>
        new(WeightBytes + Math.Max(1, slots) * SlotBytes, 0, SlotBytes, Math.Max(1, slots));

    public Task<ModelPlacement> LoadModelAsync(ChatModelRef model, ChatSettings settings, int slots, CancellationToken cancellationToken) =>
        LoadInstanceAsync(new ModelInstanceLoad(model, ModelInstances.Default, settings, slots, InstanceTarget.Automatic), cancellationToken);

    /// <summary>Replaces the load's delay: reports phases and native progress ticks like the llama.cpp backend (null: just <see cref="LoadDelay"/>).</summary>
    public Func<ModelInstanceLoad, CancellationToken, Task>? LoadScript { get; set; }

    public async Task<ModelPlacement> LoadInstanceAsync(ModelInstanceLoad load, CancellationToken cancellationToken)
    {
        if (LoadScript is { } script) await script(load, cancellationToken);
        else await Task.Delay(LoadDelay, cancellationToken);
        var model = load.Model;
        if (Failures.TryGetValue(model.Name, out var reason) || Failures.TryGetValue(load.Target.Key, out reason))
            throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model, reason));
        var key = Key(model.Name, load.InstanceId);
        lock (sync)
        {
            if (instanceRunning.GetValueOrDefault(key) > 0) Interlocked.Increment(ref Violations);
            loaded.Add(key);
            targets[key] = load.Target;
        }
        Loads.Enqueue((key, load.Slots));
        return InstancePlacement(model, load.InstanceId)! with { Slots = load.Slots, RamBytes = WeightBytes + load.Slots * SlotBytes };
    }

    public Task UnloadModelAsync(ChatModelRef model)
    {
        List<string> keys;
        lock (sync) keys = loaded.Where(k => k == model.Name || k.StartsWith(model.Name + "#", StringComparison.Ordinal)).ToList();
        foreach (var key in keys) UnloadKey(key);
        if (keys.Count == 0) Unloads.Enqueue(model.Name);
        return Task.CompletedTask;
    }

    public Task UnloadInstanceAsync(ChatModelRef model, string instanceId)
    {
        UnloadKey(Key(model.Name, instanceId));
        return Task.CompletedTask;
    }

    private void UnloadKey(string key)
    {
        lock (sync)
        {
            if (instanceRunning.GetValueOrDefault(key) > 0) Interlocked.Increment(ref Violations);
            loaded.Remove(key);
            targets.Remove(key);
        }
        Unloads.Enqueue(key);
    }

    public ModelPlacement? Placement(ChatModelRef model) => InstancePlacement(model, ModelInstances.Default);

    public ModelPlacement? InstancePlacement(ChatModelRef model, string instanceId)
    {
        lock (sync)
        {
            var key = Key(model.Name, instanceId);
            if (!loaded.Contains(key)) return null;
            var target = targets.GetValueOrDefault(key) ?? InstanceTarget.Automatic;
            if (target.Device is { } gpu)
                return new ModelPlacement
                {
                    Backend = GpuBackends.Vulkan, DeviceName = gpu.Name, DeviceKind = gpu.Kind, DeviceId = gpu.StableId, LayersOffloaded = 37, TotalLayers = 37, VramBytes = VramBytes,
                    RamBytes = WeightBytes / 10, ContextLength = 4096, Threads = 4, InstanceId = instanceId, Pinned = target.Pinned,
                };
            if (target.IsSplit)
                return new ModelPlacement
                {
                    Backend = GpuBackends.Vulkan, DeviceName = target.Main?.Name, DeviceId = target.Main?.StableId, LayersOffloaded = 37, TotalLayers = 37, VramBytes = VramBytes,
                    RamBytes = WeightBytes / 10, ContextLength = 4096, Threads = 4, InstanceId = instanceId,
                    Split = target.Shares.Select(s => new PlacementShare(s.Device.StableId, s.Device.Name, s.Ratio, (long)(VramBytes * s.Ratio))).ToList(),
                };
            if (target.Kind == ContextIndex.Core.Plugins.PlacementKinds.Automatic && AutomaticPlacement is { } automatic) return automatic with { InstanceId = instanceId };
            return new ModelPlacement
            {
                Backend = GpuBackends.Cpu, RamBytes = WeightBytes + SlotBytes, ContextLength = 4096, Threads = 4, InstanceId = instanceId, Pinned = target.Pinned,
                Reason = target.Kind == ContextIndex.Core.Plugins.PlacementKinds.Cpu && target.Pinned ? GpuFallbackReasons.PinnedCpu : null,
            };
        }
    }

    public ModelShape? ShapeOf(ChatModelRef model, ChatSettings settings) => Shape;

    public Task<IReadOnlyList<DeviceBudget>> DeviceBudgetsAsync(ChatSettings settings, CancellationToken cancellationToken)
    {
        lock (sync)
        {
            IReadOnlyList<DeviceBudget> budgets = Gpus.Select(gpu =>
            {
                var reserved = targets.Values.Sum(t => t.Device?.StableId == gpu.StableId ? VramBytes
                    : t.Shares.Where(s => s.Device.StableId == gpu.StableId).Sum(s => (long)(VramBytes * s.Ratio)));
                return new DeviceBudget(gpu, reserved, Math.Max(0, GpuPlanner.Free(gpu) - reserved), gpu.Supported);
            }).ToList();
            return Task.FromResult(budgets);
        }
    }

    public SystemMemory Memory() => Machine;

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var name = request.Model.Name;
        var key = Key(name, request.InstanceId);
        Task wait;
        lock (sync)
        {
            if (!loaded.Contains(key)) Interlocked.Increment(ref Violations);
            var now = running[name] = running.GetValueOrDefault(name) + 1;
            MaxRunning.AddOrUpdate(name, now, (_, max) => Math.Max(max, now));
            var own = instanceRunning[key] = instanceRunning.GetValueOrDefault(key) + 1;
            MaxRunningInstance.AddOrUpdate(key, own, (_, max) => Math.Max(max, own));
            Answered.AddOrUpdate(key, 1, (_, count) => count + 1);
            wait = hold.Task;
        }
        try
        {
            var text = request.Messages.Count > 0 ? request.Messages[^1].Content : "";
            yield return "first ";
            if (text.Contains("hold", StringComparison.Ordinal)) await wait.WaitAsync(cancellationToken);
            for (var i = 0; i < 3; i++)
            {
                await Task.Delay(5, cancellationToken);
                stats.CompletionTokens++;
                yield return $"t{i} ";
            }
        }
        finally
        {
            lock (sync)
            {
                running[name]--;
                instanceRunning[key]--;
            }
        }
    }
}

/// <summary>
/// The shared runtime per model with a fake resident backend and a manual clock: parallel chats per model and server-wide limits, several
/// loaded models at once, automatic loading allowed and denied, load failures, no room (with and without unloading idle models), ejects while
/// idle and while generating (waiting and forced), energy saving by idle time, per-model overrides and exclusions, schedules, and the live status.
/// </summary>
public sealed class ModelRuntimeTests
{
    private static readonly ChatModelRef Alpha = new(FakeResidentBackend.ProviderName, "alpha");
    private static readonly ChatModelRef Beta = new(FakeResidentBackend.ProviderName, "beta");
    private static readonly ChatModelRef Gamma = new(FakeResidentBackend.ProviderName, "gamma");
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

    private readonly FakeResidentBackend backend = new();
    private readonly ManualTimeProvider clock = new(new DateTimeOffset(2026, 11, 18, 10, 0, 0, TimeSpan.Zero));
    private readonly ChatModelRuntime runtime;

    public ModelRuntimeTests() => runtime = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance, clock);

    /// <summary>These tests were written for idle models making room (off by default since the setting is opt-in): they switch it on.</summary>
    private static ChatRuntimeSettings MakeRoomOn => new() { UnloadIdleForRoom = true };

    private static ChatSettings Settings(Func<ChatRuntimeSettings, ChatRuntimeSettings>? runtime = null, int total = 8, int queue = 8) => new()
    {
        Enabled = true, DefaultModel = Alpha.ToString(), ActiveModels = [Beta.ToString(), Gamma.ToString()], MaxConcurrentGenerations = total, MaxQueueLength = queue,
        Runtime = runtime is null ? MakeRoomOn : runtime(MakeRoomOn),
    };

    private static GenerationRequest Request(ChatModelRef model, ChatSettings settings, string text = "hello") => new()
    {
        Model = model, Settings = settings, Messages = [new ChatPromptMessage(ChatPromptMessage.User, text)],
    };

    /// <summary>Runs a generation to its end; returns the text (or throws).</summary>
    private async Task<string> RunAsync(ChatModelRef model, ChatSettings settings, string text = "hello", GenerationProgress? progress = null,
        CancellationToken cancellationToken = default)
    {
        var parts = new List<string>();
        await foreach (var token in runtime.GenerateAsync(Request(model, settings, text), new GenerationStats(), progress ?? new GenerationProgress(), cancellationToken))
            parts.Add(token);
        return string.Concat(parts);
    }

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out waiting for: " + what);
            await Task.Delay(10);
        }
    }

    /// <summary>Releases "hold" generations until all tasks ended (a queued one may start holding after a release).</summary>
    private async Task<string[]> DrainAsync(params Task<string>[] tasks)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!tasks.All(t => t.IsCompleted))
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out draining the generations");
            backend.Release();
            await Task.Delay(20);
        }
        return await Task.WhenAll(tasks);
    }

    private ModelRuntimeStatus StatusOf(ChatModelRef model, ChatSettings settings) =>
        Assert.Single(runtime.GetStatus(settings).Models, m => m.Ref == model.ToString());

    [Fact]
    public async Task A_model_runs_its_parallel_chats_at_once_and_queues_the_next_one()
    {
        var settings = Settings(r => r with { DefaultParallelChats = 2 });
        var queued = new ConcurrentQueue<int>();
        var tasks = Enumerable.Range(0, 3).Select(_ => RunAsync(Alpha, settings, "hold", new GenerationProgress(p => { queued.Enqueue(p); return Task.CompletedTask; }))).ToList();
        await UntilAsync(() => backend.Running("alpha") == 2 && runtime.Load.Waiting == 1, "two running, one waiting");
        var status = StatusOf(Alpha, settings);
        Assert.Equal((ModelRuntimeStates.Generating, 2, 1, 2), (status.State, status.Running, status.Queued, status.MaxParallel));
        Assert.Equal([1], queued.ToArray());
        var answers = await DrainAsync([.. tasks]);
        Assert.All(answers, a => Assert.StartsWith("first t0", a, StringComparison.Ordinal));
        Assert.Equal(2, backend.MaxRunning["alpha"]);
        // One load for all three answers, with two slots (one cache per parallel chat).
        Assert.Equal([("alpha", 2)], backend.Loads.ToArray());
        Assert.Equal(0, backend.Violations);
        Assert.Equal(0, runtime.Load.Active);
    }

    [Fact]
    public async Task Two_models_answer_at_the_same_time_and_the_status_shows_both_with_their_own_counts()
    {
        var settings = Settings();
        var alpha = RunAsync(Alpha, settings, "hold");
        var beta = RunAsync(Beta, settings, "hold");
        await UntilAsync(() => backend.Running("alpha") == 1 && backend.Running("beta") == 1, "both models generate");
        var status = runtime.GetStatus(settings);
        Assert.Equal(2, status.LoadedModels);
        Assert.Equal(2, status.Running);
        Assert.Equal(0, status.Queued);
        Assert.Equal(2 * (backend.WeightBytes + backend.SlotBytes), status.MemoryReservedBytes);
        Assert.All(status.Models, m => Assert.Equal((ModelRuntimeStates.Generating, 1, 0), (m.State, m.Running, m.Queued)));
        Assert.True(Assert.Single(status.Models, m => m.Ref == Alpha.ToString()).IsDefault);
        backend.Release();
        await Task.WhenAll(alpha, beta).WaitAsync(Wait);
        Assert.Equal(["alpha", "beta"], backend.Loaded);
        Assert.All(runtime.GetStatus(settings).Models, m => Assert.Equal(ModelRuntimeStates.Ready, m.State));
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task Per_model_limits_and_the_server_wide_limit_both_apply()
    {
        // Beta has its own limit of one chat; alpha uses the default of three; the server runs at most four.
        var settings = Settings(r => r with
        {
            DefaultParallelChats = 3,
            Models = new Dictionary<string, ModelRuntimeOverride> { [Beta.ToString()] = new() { MaxParallelChats = 1 } },
        }, total: 4);
        var betas = Enumerable.Range(0, 2).Select(_ => RunAsync(Beta, settings, "hold")).ToList();
        await UntilAsync(() => backend.Running("beta") == 1 && StatusOf(Beta, settings).Queued == 1, "beta at its own limit");
        var alphas = Enumerable.Range(0, 4).Select(_ => RunAsync(Alpha, settings, "hold")).ToList();
        await UntilAsync(() => backend.Running("alpha") == 3, "alpha at its limit");
        // 1 beta + 3 alpha = the server's 4; the fourth alpha waits for alpha's limit, the second beta for beta's.
        Assert.Equal((4, 2), (runtime.Load.Active, runtime.Load.Waiting));
        Assert.Equal((3, 1), (StatusOf(Alpha, settings).Running, StatusOf(Alpha, settings).Queued));
        await DrainAsync([.. betas, .. alphas]);
        Assert.Equal(1, backend.MaxRunning["beta"]);
        Assert.Equal(3, backend.MaxRunning["alpha"]);

        // The server-wide limit across models: two in total, each model may run two.
        var tight = Settings(r => r with { DefaultParallelChats = 2 }, total: 2);
        var mixed = new[] { RunAsync(Alpha, tight, "hold"), RunAsync(Beta, tight, "hold"), RunAsync(Alpha, tight, "hold") };
        await UntilAsync(() => runtime.Load.Active == 2 && runtime.Load.Waiting == 1, "two running across models, one waiting");
        await DrainAsync(mixed);
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task A_full_model_queue_rejects_as_busy()
    {
        var settings = Settings(queue: 1);
        var first = RunAsync(Alpha, settings, "hold");
        await UntilAsync(() => backend.Running("alpha") == 1, "first running");
        var second = RunAsync(Alpha, settings, "hold");
        await UntilAsync(() => runtime.Load.Waiting == 1, "second waiting");
        await Assert.ThrowsAsync<ChatBusyException>(() => RunAsync(Alpha, settings));
        // Another model has its own queue.
        var beta = RunAsync(Beta, settings, "hold");
        await UntilAsync(() => backend.Running("beta") == 1, "beta runs");
        await DrainAsync(first, second, beta);
    }

    [Fact]
    public async Task A_model_loads_automatically_for_the_question_that_needs_it_and_reports_the_load()
    {
        var settings = Settings();
        var loading = 0;
        var text = await RunAsync(Gamma, settings, progress: new GenerationProgress(Loading: () => { loading++; return Task.CompletedTask; }));
        Assert.StartsWith("first", text, StringComparison.Ordinal);
        Assert.Equal(1, loading);
        var status = StatusOf(Gamma, settings);
        Assert.Equal(ModelRuntimeStates.Ready, status.State);
        Assert.Equal(ModelRuntimeEventKinds.AutoLoaded, status.Events[0].Kind);
        Assert.NotNull(status.LoadedAt);
        // Loaded models do not load again.
        await RunAsync(Gamma, settings, progress: new GenerationProgress(Loading: () => { loading++; return Task.CompletedTask; }));
        Assert.Equal(1, loading);
        Assert.Single(backend.Loads);
    }

    [Fact]
    public async Task Without_automatic_loading_a_question_is_refused_with_a_clear_message_until_an_administrator_loads_the_model()
    {
        var settings = Settings(r => r with { AutoLoad = false });
        var refused = await Assert.ThrowsAsync<ChatModelNotLoadedException>(() => RunAsync(Alpha, settings));
        Assert.Equal(ServiceMessages.Format(ServiceMessages.ChatModelNotLoaded, Alpha), refused.Message);
        Assert.Contains("contact your administrator", refused.Message, StringComparison.Ordinal);
        Assert.Empty(backend.Loads);
        Assert.Equal(ModelRuntimeEventKinds.Refused, StatusOf(Alpha, settings).Events[0].Kind);
        // A per-model override allows it for one model only.
        var perModel = settings with
        {
            Runtime = settings.Runtime with { Models = new Dictionary<string, ModelRuntimeOverride> { [Beta.ToString()] = new() { AutoLoad = true } } },
        };
        Assert.StartsWith("first", await RunAsync(Beta, perModel), StringComparison.Ordinal);
        await Assert.ThrowsAsync<ChatModelNotLoadedException>(() => RunAsync(Alpha, perModel));
        // Loaded by an administrator, it answers.
        await runtime.LoadAsync(Alpha, settings, "Admin", "admin-id", CancellationToken.None);
        Assert.StartsWith("first", await RunAsync(Alpha, settings), StringComparison.Ordinal);
        var loaded = StatusOf(Alpha, settings).Events[0];
        Assert.Equal((ModelRuntimeEventKinds.Loaded, "Admin"), (loaded.Kind, loaded.Actor));
        // The inverse: automatic loading on, off for one model.
        var off = Settings(r => r with { Models = new Dictionary<string, ModelRuntimeOverride> { [Gamma.ToString()] = new() { AutoLoad = false } } });
        await Assert.ThrowsAsync<ChatModelNotLoadedException>(() => RunAsync(Gamma, off));
    }

    [Fact]
    public async Task A_failing_load_tells_why_marks_the_model_failed_and_the_next_question_tries_again()
    {
        var settings = Settings();
        backend.Failures["beta"] = "the file is damaged";
        var failure = await Assert.ThrowsAsync<ChatModelLoadFailedException>(() => RunAsync(Beta, settings));
        Assert.Contains("the file is damaged", failure.Message, StringComparison.Ordinal);
        Assert.Contains("mem:beta", failure.Message, StringComparison.Ordinal);
        var status = StatusOf(Beta, settings);
        Assert.Equal(ModelRuntimeStates.Failed, status.State);
        Assert.Contains("the file is damaged", status.LastError, StringComparison.Ordinal);
        var logged = status.Events[0];
        Assert.Equal(ModelRuntimeEventKinds.LoadFailed, logged.Kind);
        Assert.Contains("the file is damaged", logged.Detail, StringComparison.Ordinal);
        Assert.Equal(0, runtime.Load.Active);
        backend.Failures.Clear();
        Assert.StartsWith("first", await RunAsync(Beta, settings), StringComparison.Ordinal);
        Assert.Equal(ModelRuntimeStates.Ready, StatusOf(Beta, settings).State);
        Assert.Null(StatusOf(Beta, settings).LastError);
    }

    [Fact]
    public async Task Without_room_the_question_is_refused_unless_an_idle_model_may_be_unloaded()
    {
        // 16 GB machine, 50 % budget = 8 GB; each model needs 4 GB + 0.5 GB per chat.
        backend.WeightBytes = 4L << 30;
        var noEviction = Settings(r => r with { MemoryBudgetPercent = 50, UnloadIdleForRoom = false, MaxLoadedModels = 4 });
        await RunAsync(Alpha, noEviction);
        var refused = await Assert.ThrowsAsync<ChatModelNoRoomException>(() => RunAsync(Beta, noEviction));
        Assert.Contains("not enough memory", refused.Message, StringComparison.Ordinal);
        Assert.Contains("mem:beta", refused.Message, StringComparison.Ordinal);
        Assert.Equal(["alpha"], backend.Loaded);
        Assert.Equal(ModelRuntimeEventKinds.Refused, StatusOf(Beta, noEviction).Events[0].Kind);

        // Allowed: the idle model is unloaded (logged with the reason), the new one loads.
        var eviction = noEviction with { Runtime = noEviction.Runtime with { UnloadIdleForRoom = true } };
        await RunAsync(Beta, eviction);
        Assert.Equal(["beta"], backend.Loaded);
        var unloaded = StatusOf(Alpha, eviction).Events[0];
        Assert.Equal((ModelRuntimeEventKinds.UnloadedForRoom, "mem:beta"), (unloaded.Kind, unloaded.ForModel));

        // A model that is answering is never unloaded to make room.
        var busy = RunAsync(Beta, eviction, "hold");
        await UntilAsync(() => backend.Running("beta") == 1, "beta answers");
        await Assert.ThrowsAsync<ChatModelNoRoomException>(() => RunAsync(Alpha, eviction));
        Assert.Equal(["beta"], backend.Loaded);
        backend.Release();
        await busy.WaitAsync(Wait);

        // "Never unload" models are not unloaded either.
        var pinned = eviction with
        {
            Runtime = eviction.Runtime with { Models = new Dictionary<string, ModelRuntimeOverride> { [Beta.ToString()] = new() { NeverUnload = true } } },
        };
        await Assert.ThrowsAsync<ChatModelNoRoomException>(() => RunAsync(Alpha, pinned));

        // The number of loaded models is a limit of its own.
        var oneModel = Settings(r => r with { MaxLoadedModels = 1, UnloadIdleForRoom = false });
        var many = await Assert.ThrowsAsync<ChatModelNoRoomException>(() => RunAsync(Gamma, oneModel));
        Assert.Contains("1 models are loaded", many.Message, StringComparison.Ordinal);
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task A_model_that_does_not_fit_at_all_is_refused_without_unloading_the_others()
    {
        var settings = Settings(r => r with { MemoryBudgetPercent = 50 });
        await RunAsync(Alpha, settings);
        backend.WeightBytes = 12L << 30;
        await Assert.ThrowsAsync<ChatModelNoRoomException>(() => RunAsync(Beta, settings));
        Assert.Equal(["alpha"], backend.Loaded);
        Assert.Empty(backend.Unloads);
    }

    [Fact]
    public async Task Eject_while_idle_unloads_at_once_and_is_logged_with_the_administrator()
    {
        var settings = Settings();
        await RunAsync(Alpha, settings);
        var result = await runtime.EjectAsync(Alpha, force: false, "Admin", "admin-id");
        Assert.Equal(new EjectResult(true, 0), result);
        Assert.Empty(backend.Loaded);
        var status = StatusOf(Alpha, settings);
        Assert.Equal(ModelRuntimeStates.NotLoaded, status.State);
        Assert.Equal((ModelRuntimeEventKinds.Ejected, "Admin"), (status.Events[0].Kind, status.Events[0].Actor));
        // Ejecting a model that is not loaded says so.
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.EjectAsync(Alpha, false, "Admin", null));
    }

    [Fact]
    public async Task Eject_while_generating_waits_for_the_running_answer_then_queued_questions_load_the_model_again()
    {
        var settings = Settings();
        var running = RunAsync(Alpha, settings, "hold");
        await UntilAsync(() => backend.Running("alpha") == 1, "alpha answers");
        var result = await runtime.EjectAsync(Alpha, force: false, "Admin", null);
        Assert.Equal(new EjectResult(false, 1), result);
        var status = StatusOf(Alpha, settings);
        Assert.Equal(ModelRuntimeStates.Unloading, status.State);
        Assert.True(status.EjectPending);
        Assert.Equal(ModelRuntimeEventKinds.EjectRequested, status.Events[0].Kind);
        // A new question waits; it does not start on the model that is being unloaded.
        var next = RunAsync(Alpha, settings);
        await Task.Delay(150);
        Assert.False(next.IsCompleted);
        Assert.Equal(1, backend.Running("alpha"));
        backend.Release();
        Assert.StartsWith("first t0", await running.WaitAsync(Wait), StringComparison.Ordinal);
        // Unloaded after the answer, then loaded again for the waiting question (automatic loading is on).
        Assert.StartsWith("first", await next.WaitAsync(Wait), StringComparison.Ordinal);
        Assert.Equal(["alpha"], backend.Unloads.ToArray());
        Assert.Equal(2, backend.Loads.Count);
        var events = StatusOf(Alpha, settings).Events.Select(e => e.Kind).ToList();
        Assert.Equal([ModelRuntimeEventKinds.AutoLoaded, ModelRuntimeEventKinds.Ejected, ModelRuntimeEventKinds.EjectRequested, ModelRuntimeEventKinds.AutoLoaded], events);
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task A_forced_eject_stops_the_running_answers_with_a_clear_message()
    {
        var settings = Settings(r => r with { DefaultParallelChats = 2 });
        var answers = new[] { RunAsync(Alpha, settings, "hold"), RunAsync(Alpha, settings, "hold") };
        await UntilAsync(() => backend.Running("alpha") == 2, "two answers");
        var result = await runtime.EjectAsync(Alpha, force: true, "Admin", null);
        Assert.True(result.Unloaded);
        foreach (var answer in answers)
        {
            var stopped = await Assert.ThrowsAsync<ChatModelEjectedException>(() => answer.WaitAsync(Wait));
            Assert.Equal(ServiceMessages.Format(ServiceMessages.ChatModelEjected, Alpha), stopped.Message);
        }
        Assert.Empty(backend.Loaded);
        Assert.Equal(ModelRuntimeEventKinds.EjectedForced, StatusOf(Alpha, settings).Events[0].Kind);
        Assert.Equal(0, runtime.Load.Active);
        Assert.Equal(0, backend.Violations);
        // The model loads again for the next question.
        Assert.StartsWith("first", await RunAsync(Alpha, settings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Energy_saving_unloads_a_model_after_its_idle_time_but_never_while_it_generates()
    {
        var settings = Settings(r => r with { IdleUnloadMinutes = 30 });
        await RunAsync(Alpha, settings);
        Assert.Equal(clock.GetUtcNow().AddMinutes(30), StatusOf(Alpha, settings).UnloadAt);
        clock.Advance(TimeSpan.FromMinutes(29));
        Assert.Equal(0, await runtime.RunMaintenanceAsync(settings, CancellationToken.None));
        Assert.Equal(["alpha"], backend.Loaded);
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal(1, await runtime.RunMaintenanceAsync(settings, CancellationToken.None));
        Assert.Empty(backend.Loaded);
        var unloaded = StatusOf(Alpha, settings).Events[0];
        Assert.Equal((ModelRuntimeEventKinds.UnloadedIdle, 30, "idle 30 min"), (unloaded.Kind, unloaded.Minutes, unloaded.Reason));

        // A generating model is not unloaded, however long it has been loaded; it is unloaded once idle for the timeout.
        var answer = RunAsync(Beta, settings, "hold");
        await UntilAsync(() => backend.Running("beta") == 1, "beta answers");
        clock.Advance(TimeSpan.FromHours(3));
        Assert.Equal(0, await runtime.RunMaintenanceAsync(settings, CancellationToken.None));
        Assert.Contains("beta", backend.Loaded);
        backend.Release();
        await answer.WaitAsync(Wait);
        Assert.Equal(0, await runtime.RunMaintenanceAsync(settings, CancellationToken.None));
        clock.Advance(TimeSpan.FromMinutes(31));
        Assert.Equal(1, await runtime.RunMaintenanceAsync(settings, CancellationToken.None));
        Assert.Empty(backend.Loaded);
        Assert.Equal(0, backend.Violations);
    }

    [Fact]
    public async Task Per_model_idle_times_and_never_unload_override_the_global_energy_saving()
    {
        var settings = Settings(r => r with
        {
            EnergySaving = false, IdleUnloadMinutes = 30, MaxLoadedModels = 3,
            Models = new Dictionary<string, ModelRuntimeOverride>
            {
                [Alpha.ToString()] = new() { IdleUnloadMinutes = 5 },
                [Beta.ToString()] = new() { NeverUnload = true },
            },
        });
        await RunAsync(Alpha, settings);
        await RunAsync(Beta, settings);
        await RunAsync(Gamma, settings);
        clock.Advance(TimeSpan.FromMinutes(6));
        // Energy saving is off: only alpha's own timeout applies.
        Assert.Equal(1, await runtime.RunMaintenanceAsync(settings, CancellationToken.None));
        Assert.Equal(["beta", "gamma"], backend.Loaded);
        Assert.Null(StatusOf(Gamma, settings).IdleUnloadMinutes);
        // With energy saving on, gamma follows the global 30 minutes; beta never unloads.
        var on = settings with { Runtime = settings.Runtime with { EnergySaving = true } };
        clock.Advance(TimeSpan.FromHours(5));
        Assert.Equal(1, await runtime.RunMaintenanceAsync(on, CancellationToken.None));
        Assert.Equal(["beta"], backend.Loaded);
        Assert.True(StatusOf(Beta, on).NeverUnload);
        Assert.Null(StatusOf(Beta, on).UnloadAt);
    }

    [Fact]
    public async Task Schedules_unload_idle_models_in_their_window_in_the_server_time_zone()
    {
        // The server is in UTC+01:00; the nightly schedule runs from 20:00 to 06:00 local time, after 5 idle minutes.
        var zone = TimeZoneInfo.CreateCustomTimeZone("Test/Plus1", TimeSpan.FromHours(1), "Test Plus One", "Test Plus One");
        var local = new ManualTimeProvider(new DateTimeOffset(2026, 11, 18, 18, 30, 0, TimeSpan.Zero), zone); // 19:30 local, Wednesday
        var scheduled = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance, local);
        var nightly = new EnergySchedule
        {
            Name = "Nightly", Days = Enum.GetValues<DayOfWeek>(), From = "20:00", To = "06:00", MinIdleMinutes = 5,
        };
        var settings = Settings(r => r with
        {
            IdleUnloadMinutes = 600, Schedules = [nightly],
            Models = new Dictionary<string, ModelRuntimeOverride> { [Beta.ToString()] = new() { IgnoreSchedules = true } },
        });
        foreach (var model in new[] { Alpha, Beta })
            await foreach (var _ in scheduled.GenerateAsync(Request(model, settings), new GenerationStats(), new GenerationProgress(), CancellationToken.None)) { }
        var before = scheduled.GetStatus(settings);
        Assert.Equal("Test/Plus1", before.TimeZoneId);
        Assert.Equal(60, before.UtcOffsetMinutes);
        Assert.Null(before.ActiveSchedule);
        Assert.Equal("Nightly (20:00–06:00)", before.NextSchedule);
        Assert.Equal(new DateTimeOffset(2026, 11, 18, 20, 0, 0, TimeSpan.FromHours(1)), before.NextScheduleAt);
        local.Advance(TimeSpan.FromMinutes(20)); // 19:50: idle 20 min, outside the window
        Assert.Equal(0, await scheduled.RunMaintenanceAsync(settings, CancellationToken.None));
        local.Advance(TimeSpan.FromMinutes(15)); // 20:05: inside the window
        Assert.Equal(1, await scheduled.RunMaintenanceAsync(settings, CancellationToken.None));
        Assert.Equal(["beta"], backend.Loaded);
        var alpha = Assert.Single(scheduled.GetStatus(settings).Models, m => m.Ref == Alpha.ToString());
        Assert.Equal((ModelRuntimeEventKinds.UnloadedSchedule, "Nightly (20:00–06:00)"), (alpha.Events[0].Kind, alpha.Events[0].Schedule));
        Assert.Equal("schedule: Nightly (20:00–06:00)", alpha.Events[0].Reason);
        var during = scheduled.GetStatus(settings);
        Assert.Equal("Nightly (20:00–06:00)", during.ActiveSchedule);
        Assert.Equal(new DateTimeOffset(2026, 11, 19, 6, 0, 0, TimeSpan.FromHours(1)), during.ActiveScheduleEndsAt);
        // A model used inside the window stays until it is idle for the schedule's minimum.
        await foreach (var _ in scheduled.GenerateAsync(Request(Alpha, settings), new GenerationStats(), new GenerationProgress(), CancellationToken.None)) { }
        local.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(0, await scheduled.RunMaintenanceAsync(settings, CancellationToken.None));
        local.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(1, await scheduled.RunMaintenanceAsync(settings, CancellationToken.None));
        // Energy saving off: no schedules.
        var off = settings with { Runtime = settings.Runtime with { EnergySaving = false } };
        Assert.Null(scheduled.GetStatus(off).NextSchedule);
    }

    [Fact]
    public void Schedule_windows_cross_midnight_cover_whole_days_and_find_their_next_start()
    {
        var nightly = new EnergySchedule { Name = "Nightly", Days = [DayOfWeek.Monday], From = "20:00", To = "06:00" };
        var monday = new DateTime(2026, 11, 16);
        Assert.False(nightly.Contains(monday.AddHours(19.9)));
        Assert.True(nightly.Contains(monday.AddHours(20)));
        Assert.True(nightly.Contains(monday.AddDays(1).AddHours(5.9)));
        Assert.False(nightly.Contains(monday.AddDays(1).AddHours(6)));
        Assert.False(nightly.Contains(monday.AddHours(3)));
        Assert.Equal(monday.AddHours(20), nightly.NextStart(monday.AddHours(12)));
        Assert.Equal(monday.AddDays(7).AddHours(20), nightly.NextStart(monday.AddHours(21)));
        var weekend = new EnergySchedule { Name = "Weekend", Days = [DayOfWeek.Saturday, DayOfWeek.Sunday], From = "00:00", To = "00:00" };
        Assert.True(weekend.Contains(new DateTime(2026, 11, 21, 12, 0, 0)));
        Assert.True(weekend.Contains(new DateTime(2026, 11, 22, 23, 59, 0)));
        Assert.False(weekend.Contains(new DateTime(2026, 11, 20, 23, 59, 0)));
        Assert.Equal(new DateTime(2026, 11, 23, 0, 0, 0), weekend.EndOf(new DateTime(2026, 11, 22, 8, 0, 0)));
        Assert.False(new EnergySchedule { Name = "", Days = [DayOfWeek.Monday] }.IsValid);
        Assert.False(new EnergySchedule { Name = "x", Days = [] }.IsValid);
        Assert.False(new EnergySchedule { Name = "x", Days = [DayOfWeek.Monday], From = "25:00" }.IsValid);
        Assert.False(new EnergySchedule { Name = "x", Days = [DayOfWeek.Monday, DayOfWeek.Monday] }.IsValid);
    }

    [Fact]
    public void Runtime_settings_are_validated()
    {
        var bad = new ChatSettings
        {
            Runtime = new ChatRuntimeSettings
            {
                DefaultParallelChats = 0, MaxLoadedModels = 17, MemoryBudgetPercent = 99, IdleUnloadMinutes = 0,
                Schedules = [new EnergySchedule { Name = "Bad", Days = [DayOfWeek.Monday], From = "7pm" }],
                Models = new Dictionary<string, ModelRuntimeOverride> { ["no reference"] = new(), ["local:x"] = new() { MaxParallelChats = 99, IdleUnloadMinutes = 0 } },
            },
        };
        var errors = Assert.Throws<ContextIndex.Modules.Projects.ValidationException>(bad.Validate).Errors;
        foreach (var key in new[]
                 {
                     "Runtime.DefaultParallelChats", "Runtime.MaxLoadedModels", "Runtime.MemoryBudgetPercent", "Runtime.IdleUnloadMinutes", "Runtime.Schedules[0]",
                     "Runtime.Models[no reference]", "Runtime.Models[local:x].MaxParallelChats", "Runtime.Models[local:x].IdleUnloadMinutes",
                 })
            Assert.True(errors.ContainsKey(key), "missing " + key);
        Assert.Equal(ServiceMessages.ChatScheduleInvalid, errors["Runtime.Schedules[0]"][0]);
        new ChatSettings().Validate();
    }

    [Fact]
    public void Settings_saved_before_the_per_model_runtime_are_upgraded()
    {
        var legacy = ChatSettingsStore.Read("""{"enabled":true,"maxConcurrentGenerations":1,"idleUnloadMinutes":0}""");
        Assert.Equal(4, legacy.MaxConcurrentGenerations);
        Assert.False(legacy.Runtime.EnergySaving);
        var timed = ChatSettingsStore.Read("""{"enabled":true,"maxConcurrentGenerations":3,"idleUnloadMinutes":45}""");
        Assert.Equal((3, true, 45), (timed.MaxConcurrentGenerations, timed.Runtime.EnergySaving, timed.Runtime.IdleUnloadMinutes));
        // Settings with the runtime section are read as saved.
        var current = ChatSettingsStore.Read("""{"maxConcurrentGenerations":1,"runtime":{"defaultParallelChats":3,"energySaving":false}}""");
        Assert.Equal((1, 3, false), (current.MaxConcurrentGenerations, current.Runtime.DefaultParallelChats, current.Runtime.EnergySaving));
    }

    [Fact]
    public void Unloading_idle_models_to_make_room_is_off_by_default_and_a_saved_value_is_kept()
    {
        // A new install (nothing saved) and settings saved without the field: off.
        Assert.False(new ChatRuntimeSettings().UnloadIdleForRoom);
        Assert.False(ChatSettingsStore.Read(null).Runtime.UnloadIdleForRoom);
        Assert.False(ChatSettingsStore.Read("""{"enabled":true,"runtime":{"maxLoadedModels":3}}""").Runtime.UnloadIdleForRoom);
        // A saved value is read as saved (installs that saved their settings keep what they had).
        Assert.True(ChatSettingsStore.Read("""{"enabled":true,"runtime":{"unloadIdleForRoom":true}}""").Runtime.UnloadIdleForRoom);
        Assert.False(ChatSettingsStore.Read("""{"enabled":true,"runtime":{"unloadIdleForRoom":false}}""").Runtime.UnloadIdleForRoom);
    }

    [Fact]
    public async Task The_live_status_shows_memory_speed_uptime_and_idle_time_per_model()
    {
        var settings = Settings(r => r with { IdleUnloadMinutes = 30, DefaultParallelChats = 2 });
        await RunAsync(Alpha, settings);
        clock.Advance(TimeSpan.FromMinutes(4));
        var status = runtime.GetStatus(settings);
        var alpha = Assert.Single(status.Models);
        Assert.True(alpha.Resident);
        Assert.Equal(ModelRuntimeStates.Ready, alpha.State);
        Assert.Equal(240, alpha.UptimeSeconds!.Value, 3);
        Assert.Equal(240, alpha.IdleSeconds!.Value, 3);
        Assert.Equal(backend.WeightBytes + 2 * backend.SlotBytes, alpha.Memory!.RamBytes);
        Assert.Equal(backend.SlotBytes, alpha.Memory.SlotBytes);
        Assert.Equal(clock.GetUtcNow().AddMinutes(26), alpha.UnloadAt);
        Assert.NotNull(alpha.Placement);
        Assert.NotNull(alpha.LastTokensPerSecond);
        Assert.Equal((1, 2, 8), (status.LoadedModels, status.MaxLoadedModels, status.MaxConcurrent));
        Assert.Equal((long)(backend.Machine.TotalBytes * 0.75), status.MemoryBudgetBytes);
        Assert.Equal(alpha.Memory.RamBytes, status.MemoryReservedBytes);
        // The model lists see the same state.
        Assert.Equal(new ModelLoadState(ModelRuntimeStates.Ready, 0, 0, 2), runtime.ModelStates()[Alpha.ToString()]);
        // A changed parallel-chat setting needs a new load: it is shown, and done when the model is next used while idle.
        var three = settings with { Runtime = settings.Runtime with { DefaultParallelChats = 3 } };
        Assert.True(Assert.Single(runtime.GetStatus(three).Models).ReloadPending);
        await RunAsync(Alpha, three);
        Assert.Equal(("alpha", 3), backend.Loads.Last());
        Assert.False(Assert.Single(runtime.GetStatus(three).Models).ReloadPending);
        Assert.Equal(ModelRuntimeEventKinds.Reloaded, Assert.Single(runtime.GetStatus(three).Models).Events[0].Kind);
    }

    [Fact]
    public async Task Endpoint_models_use_the_same_slots_without_loading()
    {
        var endpoint = new FakeChatBackend();
        var mixed = new ChatModelRuntime([backend, endpoint], NullLogger<ChatModelRuntime>.Instance, clock);
        var settings = Settings();
        await foreach (var _ in mixed.GenerateAsync(Request(new ChatModelRef("fake", "echo"), settings), new GenerationStats(), new GenerationProgress(), CancellationToken.None)) { }
        Assert.Empty(backend.Loads);
        Assert.Equal(ModelRuntimeStates.External, mixed.ModelStates()["fake:echo"].State);
        // Idle endpoint models are not part of the loaded models.
        Assert.Empty(mixed.GetStatus(settings).Models);
    }

    [Fact]
    public async Task Several_users_and_models_at_once_never_run_a_model_that_is_being_loaded_or_unloaded()
    {
        backend.WeightBytes = 3L << 30;
        var settings = Settings(r => r with { DefaultParallelChats = 2, MaxLoadedModels = 2, MemoryBudgetPercent = 60, IdleUnloadMinutes = 1 });
        var random = new Random(42);
        var models = new[] { Alpha, Beta, Gamma };
        var work = Enumerable.Range(0, 60).Select(async i =>
        {
            await Task.Delay(random.Next(0, 40));
            try { await RunAsync(models[i % 3], settings); }
            catch (ChatModelNoRoomException) { }
            catch (ChatBusyException) { }
            catch (ChatModelEjectedException) { }
        }).ToList();
        var chaos = Task.Run(async () =>
        {
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(15);
                try { await runtime.EjectAsync(models[i % 3], force: i % 4 == 0, "Admin", null); }
                catch (InvalidOperationException) { }
                clock.Advance(TimeSpan.FromMinutes(2));
                await runtime.RunMaintenanceAsync(settings, CancellationToken.None);
            }
        });
        await Task.WhenAll(work.Append(chaos)).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(0, backend.Violations);
        Assert.Equal(0, runtime.Load.Active);
        Assert.Equal(0, runtime.Load.Waiting);
        Assert.True(backend.Loaded.Count <= 2);
    }
}
