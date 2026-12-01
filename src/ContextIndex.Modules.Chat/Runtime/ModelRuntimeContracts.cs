// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>
/// A backend whose models occupy memory of this server (the local llama.cpp runtime; test fakes). The shared runtime
/// (<see cref="ChatModelRuntime"/>) decides when a model is loaded and unloaded - per model, with parallel chats, a memory budget, automatic
/// loading and energy saving - and guarantees that no generation of a model runs while it is loaded or unloaded. Endpoint backends (Ollama,
/// OpenAI-compatible) hold no memory here and do not implement it.
/// </summary>
public interface IResidentModelBackend
{
    /// <summary>
    /// Estimated memory of the model with <paramref name="slots"/> parallel generations at the configured context length (null: unknown
    /// model). Each slot needs its own key/value cache and compute buffers.
    /// </summary>
    ModelMemoryEstimate? EstimateMemory(ChatModelRef model, ChatSettings settings, int slots);

    /// <summary>Loads the model (or keeps it when it is loaded with the same settings) for <paramref name="slots"/> parallel generations. Other models stay loaded.</summary>
    /// <exception cref="ChatModelUnavailableException">The model is not installed or could not be loaded (the reason is in the message).</exception>
    Task<ModelPlacement> LoadModelAsync(ChatModelRef model, ChatSettings settings, int slots, CancellationToken cancellationToken);

    /// <summary>Releases the model's memory (no generation of it runs).</summary>
    Task UnloadModelAsync(ChatModelRef model);

    /// <summary>Where the loaded model runs now (device, layers, video memory), null when it is not loaded.</summary>
    ModelPlacement? Placement(ChatModelRef model);

    /// <summary>The memory the models share: total (physical memory or the container limit) and free.</summary>
    SystemMemory Memory();

    // ---- Placement and instances (plugin API 1.1). The defaults serve backends that run one instance per model on their own choice of device.

    /// <summary>
    /// The devices a model may be placed on, with the video memory the loaded models reserve on each and what is left (probes the GPU when
    /// needed; empty when the backend has no GPUs or the GPU is off).
    /// </summary>
    Task<IReadOnlyList<DeviceBudget>> DeviceBudgetsAsync(ChatSettings settings, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DeviceBudget>>([]);

    /// <summary>The model's layers, weights and key/value cache of one parallel chat at the configured context (null: unknown).</summary>
    ModelShape? ShapeOf(ChatModelRef model, ChatSettings settings) => null;

    /// <summary>Estimated memory of one instance on its target (the default ignores the target).</summary>
    ModelMemoryEstimate? EstimateInstance(ChatModelRef model, ChatSettings settings, int slots, InstanceTarget target) => EstimateMemory(model, settings, slots);

    /// <summary>
    /// Loads one instance of the model on its target: automatic, the CPU, one GPU, or a layer split (main GPU, split mode layer, tensor split
    /// ratios, and the devices the load may see). The default loads the only instance with the backend's own device choice.
    /// </summary>
    /// <exception cref="ChatModelUnavailableException">The instance could not be loaded (a backend without replicas refuses a second instance).</exception>
    Task<ModelPlacement> LoadInstanceAsync(ModelInstanceLoad load, CancellationToken cancellationToken) =>
        load.InstanceId == ModelInstances.Default
            ? LoadModelAsync(load.Model, load.Settings, load.Slots, cancellationToken)
            : throw new ChatModelUnavailableException($"This backend runs one instance per model; instance {load.InstanceId} of {load.Model} cannot be loaded.");

    /// <summary>Releases one instance (none of its generations runs).</summary>
    Task UnloadInstanceAsync(ChatModelRef model, string instanceId) => instanceId == ModelInstances.Default ? UnloadModelAsync(model) : Task.CompletedTask;

    /// <summary>Where the instance runs now, null when it is not loaded.</summary>
    ModelPlacement? InstancePlacement(ChatModelRef model, string instanceId) => instanceId == ModelInstances.Default ? Placement(model) : null;
}

/// <summary>One instance to load: the model, its id, the settings, its parallel chats and its target.</summary>
public sealed record ModelInstanceLoad(ChatModelRef Model, string InstanceId, ChatSettings Settings, int Slots, InstanceTarget Target)
{
    /// <summary>Where the backend reports the load's phases and llama.cpp's progress (null: nobody listens).</summary>
    public IModelLoadProgress? Progress { get; init; }
}

/// <summary>Estimated memory of a model: system memory, video memory, and the share of one parallel chat (cache + buffers).</summary>
public sealed record ModelMemoryEstimate(long RamBytes, long VramBytes, long SlotBytes, int Slots)
{
    public long TotalBytes => RamBytes + VramBytes;
}

/// <summary>Where a loaded model runs.</summary>
public sealed record ModelPlacement
{
    /// <summary><see cref="GpuBackends"/>: <c>vulkan</c> or <c>cpu</c>.</summary>
    public string Backend { get; init; } = GpuBackends.Cpu;
    public string? DeviceName { get; init; }
    public GpuDeviceKind? DeviceKind { get; init; }
    public int LayersOffloaded { get; init; }
    public int TotalLayers { get; init; }
    /// <summary>System memory the model reserves (estimate: weights on the CPU, caches and buffers of its parallel chats).</summary>
    public long RamBytes { get; init; }
    /// <summary>Video memory: measured (free before loading minus free after) when <see cref="VramMeasured"/>, else the estimate.</summary>
    public long VramBytes { get; init; }
    public bool VramMeasured { get; init; }
    public int Threads { get; init; }
    public int ContextLength { get; init; }
    public int Slots { get; init; } = 1;
    /// <summary>Why the GPU is not used (<see cref="GpuFallbackReasons"/>), when it is not.</summary>
    public string? Reason { get; init; }
    /// <summary>The instance of the model (<see cref="ModelInstances.Default"/> in the core).</summary>
    public string InstanceId { get; init; } = ModelInstances.Default;
    /// <summary>The stable id of the GPU (<see cref="GpuDevice.StableId"/>; the main device of a split), null on the CPU.</summary>
    public string? DeviceId { get; init; }
    /// <summary>An administrator pinned the model to this device (or to the CPU).</summary>
    public bool Pinned { get; init; }
    /// <summary>
    /// Why the device differs from the one asked for although the model runs (on the GPU or the CPU): a pinned GPU that is missing or failed
    /// (<see cref="GpuFallbackReasons"/>), with <see cref="NoticeDetail"/>.
    /// </summary>
    public string? Notice { get; init; }
    public string? NoticeDetail { get; init; }
    /// <summary>A layer split: every device with its share of the layers (empty for one device).</summary>
    public IReadOnlyList<PlacementShare> Split { get; init; } = [];

    public bool UsesGpu => Backend == GpuBackends.Vulkan && LayersOffloaded > 0;
}

/// <summary>A device's part of a split instance.</summary>
public sealed record PlacementShare(string DeviceId, string DeviceName, double Ratio, long VramBytes);

/// <summary>States of a model in the shared runtime.</summary>
public static class ModelRuntimeStates
{
    public const string NotLoaded = "not-loaded";
    public const string Loading = "loading";
    public const string Ready = "ready";
    public const string Generating = "generating";
    public const string Unloading = "unloading";
    public const string Failed = "failed";
    /// <summary>An endpoint model (Ollama, OpenAI-compatible): it holds no memory on this server.</summary>
    public const string External = "external";

    public static readonly IReadOnlyList<string> All = [NotLoaded, Loading, Ready, Generating, Unloading, Failed, External];
}

/// <summary>Kinds of the per-model event log.</summary>
public static class ModelRuntimeEventKinds
{
    /// <summary>Loaded by an administrator.</summary>
    public const string Loaded = "loaded";
    /// <summary>Loaded automatically for a question.</summary>
    public const string AutoLoaded = "auto-loaded";
    /// <summary>Loaded again (an administrator's reload, or settings that need a new load).</summary>
    public const string Reloaded = "reloaded";
    public const string LoadFailed = "load-failed";
    /// <summary>An administrator cancelled the load in progress: it stopped, the memory it took is released and the model is not loaded.</summary>
    public const string LoadCancelled = "load-cancelled";
    /// <summary>An administrator asked to unload; it waits for the running answers.</summary>
    public const string EjectRequested = "eject-requested";
    public const string Ejected = "ejected";
    /// <summary>Unloaded at once: the running answers were stopped.</summary>
    public const string EjectedForced = "ejected-forced";
    public const string UnloadedIdle = "unloaded-idle";
    public const string UnloadedSchedule = "unloaded-schedule";
    /// <summary>Unloaded (idle, least recently used) to make room for another model.</summary>
    public const string UnloadedForRoom = "unloaded-room";
    /// <summary>A question could not be answered: automatic loading is off, or there is no room.</summary>
    public const string Refused = "refused";
    /// <summary>The model's placement strategy (a plugin's) could not be used: the automatic placement was loaded (<see cref="ModelRuntimeEvent.Detail"/>: why).</summary>
    public const string PlacementFallback = "placement-fallback";
    /// <summary>The model's pinned GPU is missing or unusable: the automatic placement was loaded.</summary>
    public const string DevicePinFallback = "device-pin-fallback";
    /// <summary>
    /// Before the model loaded, an idle local embedding model was released from its GPU to make room (<see cref="ModelRuntimeEvent.ForModel"/>:
    /// the embedding model; <see cref="ModelRuntimeEvent.Detail"/>: the memory).
    /// </summary>
    public const string GpuShared = "gpu-shared";

    public static readonly IReadOnlyList<string> All =
        [Loaded, AutoLoaded, Reloaded, LoadFailed, LoadCancelled, EjectRequested, Ejected, EjectedForced, UnloadedIdle, UnloadedSchedule, UnloadedForRoom, Refused, PlacementFallback, DevicePinFallback,
            GpuShared];

    /// <summary>The <see cref="ModelRuntimeEvent.Reason"/> of a refusal because the model does not fit (memory budget).</summary>
    public const string NoMemoryReason = "not enough memory";
    /// <summary>The <see cref="ModelRuntimeEvent.Reason"/> of a refusal because the most models are loaded.</summary>
    public const string TooManyReason = "too many loaded models";

    /// <summary>A refusal because there was no room for the model (not because automatic loading is off).</summary>
    public static bool IsNoRoom(ModelRuntimeEvent entry) => entry.Kind == Refused && entry.Reason is NoMemoryReason or TooManyReason;
}

/// <summary>The video memory the loaded chat models reserve on one GPU (<see cref="ChatModelRuntime.GpuReservations"/>).</summary>
/// <param name="DeviceId">The GPU's stable id.</param>
/// <param name="Models">The chat models on it (<c>provider:name</c>).</param>
public sealed record GpuReservation(string DeviceId, long Bytes, IReadOnlyList<string> Models);

/// <summary>One entry of a model's event log (kept in memory, the most recent first; also written to the application log and the audit log).</summary>
public sealed record ModelRuntimeEvent
{
    public required DateTimeOffset At { get; init; }
    /// <summary><see cref="ModelRuntimeEventKinds"/>.</summary>
    public required string Kind { get; init; }
    /// <summary>Who caused it (an administrator's name), null for the runtime itself.</summary>
    public string? Actor { get; init; }
    /// <summary>The reason as logged, in English ("idle 30 min", "schedule: Nightly (20:00–06:00)", "make room for local:qwen3-4b").</summary>
    public string? Reason { get; init; }
    /// <summary>Technical detail: placement and load time, or the error.</summary>
    public string? Detail { get; init; }
    /// <summary>The idle timeout of an idle unload.</summary>
    public int? Minutes { get; init; }
    /// <summary>The schedule of a scheduled unload ("Nightly (20:00–06:00)").</summary>
    public string? Schedule { get; init; }
    /// <summary>The model that needed the room (<see cref="ModelRuntimeEventKinds.UnloadedForRoom"/>), or the embedding model released for this one (<see cref="ModelRuntimeEventKinds.GpuShared"/>).</summary>
    public string? ForModel { get; init; }
    public int? LoadMs { get; init; }
    /// <summary>The instance the event is about (null: the whole model).</summary>
    public string? InstanceId { get; init; }
    /// <summary>A successful load of the whole model: its placement as classes (outcome, choice, needed memory, fit across GPUs).</summary>
    public ModelLoadSignal? Signal { get; init; }
}

/// <summary>The live state of one instance of a model (its own device, slots, memory and events).</summary>
public sealed record ModelInstanceStatus
{
    public required string Id { get; init; }
    /// <summary><see cref="ModelRuntimeStates"/>.</summary>
    public required string State { get; init; }
    public int Running { get; init; }
    /// <summary>Parallel chats of the instance.</summary>
    public int MaxParallel { get; init; }
    /// <summary>Its share of the model's questions (weight of the routing, 0..1).</summary>
    public double QueueShare { get; init; } = 1;
    /// <summary>The target of the plan ("automatic", "GPU … (pinned)", "split …").</summary>
    public string? Target { get; init; }
    public ModelPlacement? Placement { get; init; }
    public ModelMemoryEstimate? Memory { get; init; }
    public DateTimeOffset? LoadedAt { get; init; }
    public double? TokensPerSecondNow { get; init; }
    public double? LastTokensPerSecond { get; init; }
    public int? LastLoadMs { get; init; }
    public string? LastError { get; init; }
    /// <summary>The load in progress (phase, percent, estimated, elapsed and remaining time); null when the instance is not loading.</summary>
    public ModelLoadProgress? LoadProgress { get; init; }
    /// <summary>Rows a placement plugin adds for this instance.</summary>
    public IReadOnlyList<PlacementStatusItem> PluginRows { get; init; } = [];
    public IReadOnlyList<ModelRuntimeEvent> Events { get; init; } = [];
}

/// <summary>A status row a placement plugin contributes (plain text; the core renders it).</summary>
public sealed record PlacementStatusItem(string Label, string Value);

/// <summary>The live state of one model in the shared runtime (the "Loaded models" panel and <c>GET /api/v1/admin/chat/runtime</c>).</summary>
public sealed record ModelRuntimeStatus
{
    public required string Ref { get; init; }
    public string? DisplayName { get; init; }
    public required string Provider { get; init; }
    /// <summary>The model occupies memory of this server (local models); false for endpoint models.</summary>
    public bool Resident { get; init; }
    /// <summary><see cref="ModelRuntimeStates"/>.</summary>
    public required string State { get; init; }
    /// <summary>Generations streaming now.</summary>
    public int Running { get; init; }
    /// <summary>Questions waiting for a free slot of this model (or of the server).</summary>
    public int Queued { get; init; }
    /// <summary>Parallel chats of the model (its setting).</summary>
    public int MaxParallel { get; init; }
    public DateTimeOffset? LoadedAt { get; init; }
    public DateTimeOffset? LastUsedAt { get; init; }
    public double? UptimeSeconds { get; init; }
    public double? IdleSeconds { get; init; }
    /// <summary>Tokens per second of the answers streaming now (summed over the parallel answers).</summary>
    public double? TokensPerSecondNow { get; init; }
    /// <summary>Tokens per second of the last complete answer.</summary>
    public double? LastTokensPerSecond { get; init; }
    public int? LastLoadMs { get; init; }
    public ModelPlacement? Placement { get; init; }
    /// <summary>Estimated memory with the current parallel chats (also for a model that is not loaded).</summary>
    public ModelMemoryEstimate? Memory { get; init; }
    public bool AutoLoad { get; init; }
    public bool NeverUnload { get; init; }
    public bool IgnoresSchedules { get; init; }
    /// <summary>The idle timeout that applies (null: not unloaded by idle time).</summary>
    public int? IdleUnloadMinutes { get; init; }
    /// <summary>The model has its own parallel chats (else the default applies): the hints link to its own field.</summary>
    public bool OwnParallelChats { get; init; }
    /// <summary>The model has its own idle timeout (else it inherits the energy-saving timeout).</summary>
    public bool OwnIdleUnload { get; init; }
    /// <summary>When the idle timeout will unload the model if it stays idle (null: not applicable).</summary>
    public DateTimeOffset? UnloadAt { get; init; }
    /// <summary>An administrator asked to unload it: it unloads when its running answers are done.</summary>
    public bool EjectPending { get; init; }
    /// <summary>An administrator cancelled the load in progress: it stops now (the bar stays until the memory is released).</summary>
    public bool LoadCancelling { get; init; }
    /// <summary>It was loaded with other settings (context, GPU, parallel chats): it is loaded again when it is next idle and used.</summary>
    public bool ReloadPending { get; init; }
    public bool IsDefault { get; init; }
    public string? LastError { get; init; }
    /// <summary>The load in progress, all instances together (also while it waits for room: phase <c>queued</c>); null when it is not loading.</summary>
    public ModelLoadProgress? LoadProgress { get; init; }
    public IReadOnlyList<ModelRuntimeEvent> Events { get; init; } = [];
    /// <summary>The model's own device setting (<see cref="ModelRuntimeOverride.Device"/>): null (automatic), <c>cpu</c> or <c>gpu:&lt;id&gt;</c>.</summary>
    public string? DevicePin { get; init; }
    /// <summary>The pinned GPU's name.</summary>
    public string? DevicePinName { get; init; }
    /// <summary>
    /// The model is loaded with another device setting than <see cref="DevicePin"/> (it was changed since): Reload applies it now; otherwise
    /// the model is loaded again with it when it is next idle and used. Running answers are never interrupted for it.
    /// </summary>
    public bool DevicePending { get; init; }
    /// <summary>The device setting the loaded model was loaded with (null: automatic, or not loaded).</summary>
    public string? LoadedDevicePin { get; init; }
    /// <summary>The pinned GPU is missing or unusable: automatic placement is used (the reason and detail).</summary>
    public DevicePinNotice? PinNotice { get; init; }
    /// <summary>The placement strategy that made the current plan (<see cref="ResolvedPlacement.CoreStrategyId"/> for the built-in one).</summary>
    public string? PlacementStrategy { get; init; }
    public string? PlacementStrategyName { get; init; }
    /// <summary>The model's chosen strategy could not be used: why ("Plugin X unavailable: using automatic placement").</summary>
    public PlacementFallback? PlacementFallback { get; init; }
    /// <summary>The note of the plugin's plan.</summary>
    public string? PlacementNote { get; init; }
    /// <summary>The instances of the model (one in the core; several when a placement plugin creates replicas).</summary>
    public IReadOnlyList<ModelInstanceStatus> Instances { get; init; } = [];
    /// <summary>Rows a placement plugin adds to the model card.</summary>
    public IReadOnlyList<PlacementStatusItem> PluginRows { get; init; } = [];
}

/// <summary>CPU and GPU load of the machine (not attributable to one model: all models run in the ContextIndex process).</summary>
public sealed record RuntimeSystemLoad
{
    /// <summary>CPU used by the ContextIndex process (all models, indexing and requests together).</summary>
    public double? ProcessCpuPercent { get; init; }
    public double? SystemCpuPercent { get; init; }
    /// <summary>GPU utilization of the whole machine, when measurable.</summary>
    public double? GpuPercent { get; init; }
    public long? MemoryUsedBytes { get; init; }
    public long? MemoryTotalBytes { get; init; }
}

/// <summary>The live state of the shared runtime: totals, energy saving and every model it holds or served recently.</summary>
public sealed record ChatRuntimeStatus
{
    public required DateTimeOffset GeneratedAt { get; init; }
    /// <summary>The server's time zone (schedules use it).</summary>
    public required string TimeZoneId { get; init; }
    public required string TimeZoneName { get; init; }
    public int UtcOffsetMinutes { get; init; }
    public int Running { get; init; }
    public int Queued { get; init; }
    /// <summary>Generations at the same time, all models (<see cref="ChatSettings.MaxConcurrentGenerations"/>).</summary>
    public int MaxConcurrent { get; init; }
    /// <summary>Waiting questions per model.</summary>
    public int MaxQueue { get; init; }
    public int LoadedModels { get; init; }
    public int MaxLoadedModels { get; init; }
    public long MemoryTotalBytes { get; init; }
    public long MemoryBudgetBytes { get; init; }
    /// <summary>
    /// The context length of the settings (tokens of each parallel chat): what local models are loaded with, also known while a model is still
    /// loading (its <see cref="ModelPlacement.ContextLength"/> is reported once it is loaded).
    /// </summary>
    public int ContextLength { get; init; }
    /// <summary>Memory reserved by the loaded local models (their estimates).</summary>
    public long MemoryReservedBytes { get; init; }
    public bool AutoLoad { get; init; }
    public bool UnloadIdleForRoom { get; init; }
    public bool EnergySaving { get; init; }
    public int IdleUnloadMinutes { get; init; }
    /// <summary>The enabled energy-saving schedules ("Nightly (20:00–06:00)"); empty while energy saving is off.</summary>
    public IReadOnlyList<string> Schedules { get; init; } = [];
    /// <summary>The schedule whose window is open now, with its end.</summary>
    public string? ActiveSchedule { get; init; }
    public DateTimeOffset? ActiveScheduleEndsAt { get; init; }
    /// <summary>The next start of a schedule.</summary>
    public string? NextSchedule { get; init; }
    public DateTimeOffset? NextScheduleAt { get; init; }
    public RuntimeSystemLoad? System { get; init; }
    public IReadOnlyList<ModelRuntimeStatus> Models { get; init; } = [];
}

/// <summary>A model's state as the model lists show it (chat model picker, catalog, installed models).</summary>
public sealed record ModelLoadState(string State, int Running, int Queued, int MaxParallel)
{
    /// <summary>The GPU a loaded local model runs on (null: on the CPU, not loaded, or an endpoint model).</summary>
    public string? Device { get; init; }
    /// <summary>A loaded local model runs on the CPU (no GPU).</summary>
    public bool OnCpu { get; init; }
    /// <summary>Memory of a loaded local model (RAM + VRAM), or its estimate with its parallel chats when it is not loaded.</summary>
    public long? MemoryBytes { get; init; }
    /// <summary>A local model that is not loaded loads automatically for a question (null: not a local model).</summary>
    public bool? AutoLoad { get; init; }
    /// <summary>How long the model's last load took (the expected wait before a model that is not loaded answers).</summary>
    public int? LastLoadMs { get; init; }
    /// <summary>Why the last load failed (state <c>failed</c>; server paths removed for users who are not administrators).</summary>
    public string? Error { get; init; }
    /// <summary>Answers running on the whole server (all models and users; a count only).</summary>
    public int ServerRunning { get; init; }
    /// <summary>Answers at the same time on the whole server (<see cref="ChatSettings.MaxConcurrentGenerations"/>).</summary>
    public int ServerMaxConcurrent { get; init; }
    /// <summary>The load in progress (phase, percent, estimated, elapsed and remaining time; no names or questions); null when it is not loading.</summary>
    public ModelLoadProgress? LoadProgress { get; init; }
}

/// <summary>A model the user can switch to when the chosen one cannot answer now.</summary>
public sealed record ChatModelAlternative
{
    public required string Ref { get; init; }
    public required string DisplayName { get; init; }
    /// <summary><see cref="ModelRuntimeStates"/>.</summary>
    public required string State { get; init; }
    public int Running { get; init; }
}

/// <summary>What an eject did.</summary>
/// <param name="Unloaded">The model was unloaded now.</param>
/// <param name="Waiting">Running answers it waits for (0 when unloaded or stopped).</param>
public sealed record EjectResult(bool Unloaded, int Waiting);

/// <summary>What cancelling a load did (<c>POST /api/v1/admin/chat/runtime/cancel-load</c>).</summary>
/// <param name="Model">The model reference.</param>
/// <param name="Stopped">The load has stopped: the memory it took is released and the model is not loaded (false: it is still stopping).</param>
/// <param name="StopMilliseconds">From the cancel to the end of the load (null while it is still stopping).</param>
/// <param name="Phase">The load's phase when it was cancelled (<see cref="ModelLoadPhases"/>).</param>
/// <param name="Percent">The load's share done when it was cancelled.</param>
public sealed record CancelLoadResult(string Model, bool Stopped, int? StopMilliseconds, string? Phase, int? Percent);

/// <summary>Callbacks of a generation while it waits.</summary>
/// <param name="Queued">Called with the position in the model's queue when the question has to wait.</param>
/// <param name="Loading">Called when the model is loaded for this question.</param>
public sealed record GenerationProgress(Func<int, Task>? Queued = null, Func<Task>? Loading = null)
{
    /// <summary>Called when the question starts waiting and whenever its position or the model's parallel chats change (live queue updates).</summary>
    public Func<QueueStatus, Task>? QueueChanged { get; init; }
    /// <summary>Called when the model is loaded for this question, with the reason it was not loaded (unloaded by energy saving, ...).</summary>
    public Func<ModelLoadInfo, Task>? LoadingBecause { get; init; }
    /// <summary>
    /// Called while the model this question needs is loaded (by this question or another one): whenever the phase, the percent or the
    /// remaining time change (at most a few times a second), and once with <see cref="ModelLoadPhases.Ready"/> when this question's load is
    /// done. Never called concurrently.
    /// </summary>
    public Func<ModelLoadProgress, Task>? LoadProgressChanged { get; init; }
}

/// <summary>A question waiting for a free chat slot.</summary>
/// <param name="Position">Its place in the model's queue (1: next).</param>
/// <param name="ParallelChats">The model's parallel chats (1: it answers one chat at a time).</param>
/// <param name="OwnParallelChats">The model has its own parallel-chats setting (else the default applies).</param>
/// <param name="ServerLimit">The model has a free slot, but the server's limit of generations (all models) is reached.</param>
public sealed record QueueStatus(int Position, int ParallelChats, bool OwnParallelChats, bool ServerLimit = false);

/// <summary>Why a model is loaded for a question.</summary>
/// <param name="UnloadedBy">The <see cref="ModelRuntimeEventKinds"/> of its last unload (null: never loaded here), or <see cref="SettingsChanged"/>.</param>
/// <param name="IdleMinutes">The idle timeout of an energy-saving unload (<see cref="ModelRuntimeEventKinds.UnloadedIdle"/>).</param>
/// <param name="Schedule">The schedule of a scheduled unload ("Nightly (20:00–06:00)").</param>
public sealed record ModelLoadInfo(string? UnloadedBy, int? IdleMinutes = null, string? Schedule = null)
{
    /// <summary>The model is loaded again because it was loaded with other settings.</summary>
    public const string SettingsChanged = "settings-changed";

    /// <summary>Energy saving unloaded the model (idle timeout or schedule).</summary>
    public bool ByEnergySaving => UnloadedBy is ModelRuntimeEventKinds.UnloadedIdle or ModelRuntimeEventKinds.UnloadedSchedule;
}

/// <summary>The model is not loaded and may not be loaded automatically.</summary>
public sealed class ChatModelNotLoadedException(string message) : InvalidOperationException(message);

/// <summary>There is no room for another model (memory budget or the number of loaded models).</summary>
public sealed class ChatModelNoRoomException(string message) : InvalidOperationException(message);

/// <summary>Loading the model failed (the reason is in the message).</summary>
public sealed class ChatModelLoadFailedException(string message, Exception? inner = null) : InvalidOperationException(message, inner);

/// <summary>An administrator cancelled loading the model (the question that needed it is not answered).</summary>
public sealed class ChatModelLoadCancelledException(string message) : InvalidOperationException(message);

/// <summary>An administrator unloaded the model during the answer ("Eject now").</summary>
public sealed class ChatModelEjectedException(string message) : InvalidOperationException(message);
