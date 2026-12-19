// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>Load of the shared runtime: generations holding a slot (all models), waiting questions, the server-wide limit and the queue per model.</summary>
public sealed record RuntimeLoad(int Active, int Waiting, int MaxConcurrent, int MaxQueue);

/// <summary>
/// The one shared model runtime of the process. Every generation of every user goes through it, and it keeps the state of each model
/// separately:
/// <list type="bullet">
/// <item><b>Slots.</b> A model runs at most <see cref="ChatRuntimeSettings.ParallelChats"/> generations at the same time per instance, the
/// server at most <see cref="ChatSettings.MaxConcurrentGenerations"/> (all models). Further questions wait in the model's queue (at most
/// <see cref="ChatSettings.MaxQueueLength"/>, in arrival order across models); beyond it they are rejected as busy.</item>
/// <item><b>Residency</b> (<see cref="IResidentModelBackend"/>). Local models are loaded per model - several at once, within
/// <see cref="ChatRuntimeSettings.MaxLoadedModels"/> and the memory budget - automatically for the question that needs them when
/// <see cref="ChatRuntimeSettings.AutoLoadAllowed"/>. Without room the least recently used idle model is unloaded when
/// <see cref="ChatRuntimeSettings.UnloadIdleForRoom"/> allows it; a model that generates or has waiting questions never is.</item>
/// <item><b>Placement and instances.</b> Before every load the model's placement is resolved (<see cref="ModelPlacementResolver"/>): its
/// pinned GPU or the CPU, else the automatic choice; a <c>model-placement</c> plugin may plan a layer split or several replicas. Each model
/// has a list of instances with their own target, slots, memory and event log - the core always creates exactly one. A question is routed
/// to an instance with a free slot (the plugin's <see cref="IInstanceRouter"/>, else the least loaded one). Loading, eject, energy saving and
/// automatic loading work per model across all its instances. A pinned GPU must fit next to the models on the same GPU: idle models there are
/// unloaded to make room when that helps.</item>
/// <item><b>Lifecycle per model.</b> Loading, reloading and unloading a model hold that model's own lock; a model is never unloaded while
/// one of its generations streams. An administrator's eject waits for the running answers (new questions wait) or, forced, stops them
/// with a clear message.</item>
/// <item><b>Energy saving</b> (<see cref="RunMaintenanceAsync"/>): idle models are unloaded after their idle timeout or inside a schedule's
/// window (server time zone), never while they generate.</item>
/// <item><b>GPUs shared with other parts of the process</b> (<see cref="IGpuMemoryNeighbor"/>: the local embedding models): before a model
/// loads on a GPU whose free memory is too small for it, idle neighbor models on that GPU are released first (recorded as
/// <see cref="ModelRuntimeEventKinds.GpuShared"/>; the neighbor audits it). <see cref="GpuReservations"/> tells the neighbors what the loaded
/// models reserve, so that they do not push a chat model off its GPU.</item>
/// </list>
/// Every load, unload, failure and placement fallback is recorded in the model's event log (in memory, last <see cref="MaxEventsPerModel"/>;
/// every event is also stored in the database through <see cref="IModelEventSink"/>, written in batches off the runtime's path),
/// the application log and the audit log, and notified per instance (<see cref="IAiModelNotifications"/>: loaded, unloaded, load failed, out
/// of memory / no room, energy-saving unload) in the background - a notification never delays or fails the runtime, and neither does a
/// placement plugin (time-bound, exception-guarded calls). Every generation has a timeout and stops promptly when its caller cancels.
/// </summary>
public sealed partial class ChatModelRuntime
{
    public const int MaxEventsPerModel = 40;
    /// <summary>Models without activity drop out of the status after this time.</summary>
    public static readonly TimeSpan EventRetention = TimeSpan.FromHours(24);

    private readonly IReadOnlyList<IChatBackend> backends;
    private readonly ILogger<ChatModelRuntime> logger;
    private readonly TimeProvider time;
    private readonly IServiceScopeFactory? scopes;
    private readonly IAiModelNotifications? notifications;
    private readonly ModelPlacementResolver placements;
    private readonly IModelEventSink? events;
    private readonly IReadOnlyList<IGpuMemoryNeighbor> neighbors;
    private readonly Lock sync = new();
    private readonly Dictionary<string, ModelState> models = new(StringComparer.Ordinal);
    private ChatSettings settings = new();
    private long sequence;
    private int admitted;
    private int maxConcurrent = new ChatSettings().MaxConcurrentGenerations;
    private int maxQueue = new ChatSettings().MaxQueueLength;

    public ChatModelRuntime(IEnumerable<IChatBackend> backends, ILogger<ChatModelRuntime> logger, TimeProvider? time = null, IServiceScopeFactory? scopes = null,
        IAiModelNotifications? notifications = null, IModelPlacementStrategySource? strategies = null, IModelEventSink? events = null,
        IEnumerable<IGpuMemoryNeighbor>? neighbors = null)
    {
        this.events = events;
        this.neighbors = neighbors?.ToList() ?? [];
        this.backends = backends.ToList();
        this.logger = logger;
        this.time = time ?? TimeProvider.System;
        this.scopes = scopes;
        this.notifications = notifications;
        placements = new ModelPlacementResolver(strategies, logger, this.time);
    }

    /// <summary>Raised (outside of any lock) when a model's state, slots or queue change.</summary>
    public event Action? Changed;

    public IReadOnlyList<IChatBackend> Backends => backends;

    public TimeProvider Time => time;

    /// <summary>The placement strategies of the active <c>model-placement</c> plugins (for the per-model settings).</summary>
    public IReadOnlyList<PlacementStrategyRegistration> PlacementStrategies => placements.Available;

    public IChatBackend? FindBackend(string provider) =>
        backends.FirstOrDefault(b => string.Equals(b.Provider, provider, StringComparison.Ordinal));

    public RuntimeLoad Load
    {
        get
        {
            lock (sync) return new RuntimeLoad(admitted, models.Values.Sum(m => m.Queue.Count), maxConcurrent, maxQueue);
        }
    }

    /// <summary>Takes over changed settings (limits apply at once: waiting questions may start).</summary>
    public void Apply(ChatSettings next)
    {
        lock (sync) ApplyLocked(next);
        Notify();
    }

    private void ApplyLocked(ChatSettings next)
    {
        settings = next;
        maxConcurrent = Math.Max(1, next.MaxConcurrentGenerations);
        maxQueue = Math.Max(0, next.MaxQueueLength);
        foreach (var model in models.Values)
        {
            var parallel = next.Runtime.ParallelChats(model.Key);
            if (parallel == model.MaxParallel) continue;
            model.MaxParallel = parallel;
            // The waiting questions show the model's parallel chats: tell them.
            MovedLocked(model);
        }
        DispatchLocked();
    }

    // ------------------------------------------------------------------ generations

    /// <summary>
    /// Waits for a free slot (reporting the queue position through <paramref name="onQueued"/>), loads the model when needed, then streams the
    /// backend's tokens.
    /// </summary>
    public IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, Func<int, Task>? onQueued, CancellationToken cancellationToken) =>
        GenerateAsync(request, stats, new GenerationProgress(onQueued), cancellationToken);

    /// <summary>Waits for a slot of the model and of the server, loads the model when needed (and allowed), then streams the backend's tokens.</summary>
    /// <exception cref="ChatBusyException">The model's queue is full.</exception>
    /// <exception cref="ChatTimeoutException">The generation took longer than the configured timeout.</exception>
    /// <exception cref="ChatModelUnavailableException">No backend handles the model.</exception>
    /// <exception cref="ChatModelNotLoadedException">The model is not loaded and automatic loading is off.</exception>
    /// <exception cref="ChatModelNoRoomException">The model does not fit next to the loaded ones.</exception>
    /// <exception cref="ChatModelLoadFailedException">Loading the model failed.</exception>
    /// <exception cref="ChatModelLoadCancelledException">An administrator cancelled the load the question waited for.</exception>
    /// <exception cref="ChatModelEjectedException">An administrator unloaded the model during the answer.</exception>
    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, GenerationProgress progress,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var backend = FindBackend(request.Model.Provider)
                      ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderUnknown, request.Model));
        var state = Admit(request, backend, out var waiter, out var position, out var epoch);
        if (waiter is not null) await WaitForSlotAsync(state, waiter, position, progress, cancellationToken);
        var streaming = false;
        var completed = false;
        ActiveGeneration? generation = null;
        InstanceState? instance = null;
        try
        {
            if (state.Resident is { } resident) await EnsureLoadedAsync(state, resident, request.Settings, progress, epoch, cancellationToken);
            else
            {
                lock (sync) state.Streaming++;
            }
            streaming = true;
            var routed = await RouteAsync(state);
            CancellationToken ejected;
            lock (sync)
            {
                ejected = state.Eject.Token;
                instance = AssignLocked(state, routed);
                instance.Active++;
                generation = new ActiveGeneration(time.GetTimestamp());
                instance.Generations.Add(generation);
            }
            Notify();
            var routedRequest = instance.Id == request.InstanceId ? request : request with { InstanceId = instance.Id };
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, ejected);
            timeout.CancelAfter(TimeSpan.FromSeconds(request.Settings.GenerationTimeoutSeconds));
            await using var tokens = backend.GenerateAsync(routedRequest, stats, timeout.Token).GetAsyncEnumerator(timeout.Token);
            while (true)
            {
                bool next;
                try
                {
                    next = await tokens.MoveNextAsync();
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && ejected.IsCancellationRequested)
                {
                    throw new ChatModelEjectedException(ServiceMessages.Format(ServiceMessages.ChatModelEjected, request.Model));
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && timeout.IsCancellationRequested)
                {
                    logger.LogWarning("Generation {Correlation} with {Model} timed out after {Seconds} s", request.CorrelationId, request.Model,
                        request.Settings.GenerationTimeoutSeconds);
                    throw new ChatTimeoutException(ServiceMessages.Format(ServiceMessages.ChatTimeout, request.Settings.GenerationTimeoutSeconds));
                }
                if (!next) break;
                generation.Token(time.GetTimestamp());
                yield return tokens.Current;
            }
            // Some backends end their stream quietly when cancelled: report a stop, an eject or a timeout as such, never as a complete answer.
            if (ejected.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                throw new ChatModelEjectedException(ServiceMessages.Format(ServiceMessages.ChatModelEjected, request.Model));
            if (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
                throw new ChatTimeoutException(ServiceMessages.Format(ServiceMessages.ChatTimeout, request.Settings.GenerationTimeoutSeconds));
            cancellationToken.ThrowIfCancellationRequested();
            completed = true;
        }
        finally
        {
            Finish(state, streaming, generation, instance, completed);
        }
    }

    /// <summary>Takes a slot or a place in the model's queue (refuses at once when the model may not be loaded or the queue is full).</summary>
    private ModelState Admit(GenerationRequest request, IChatBackend backend, out Waiter? waiter, out int position, out int epoch)
    {
        lock (sync)
        {
            if (!ReferenceEquals(settings, request.Settings)) ApplyLocked(request.Settings);
            var state = StateLocked(request.Model, backend);
            epoch = state.CancelEpoch;
            if (state.Resident is not null && !state.Loaded && !state.Loading && !state.Unloading && !settings.Runtime.AutoLoadAllowed(state.Key))
            {
                RecordLocked(state, new ModelRuntimeEvent { At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.Refused, Reason = "not loaded, automatic loading is off" });
                logger.LogInformation("A question for {Model} was refused: the model is not loaded and automatic loading is off", state.Key);
                throw new ChatModelNotLoadedException(ServiceMessages.Format(ServiceMessages.ChatModelNotLoaded, state.Key));
            }
            if (state.Queue.Count == 0 && CanRunLocked(state))
            {
                GrantLocked(state);
                waiter = null;
                position = 0;
                return state;
            }
            if (state.Queue.Count >= maxQueue) throw new ChatBusyException(ServiceMessages.Format(ServiceMessages.ChatBusy, state.Queue.Count));
            waiter = new Waiter(++sequence, state);
            waiter.Node = state.Queue.AddLast(waiter);
            position = state.Queue.Count;
            return state;
        }
    }

    /// <summary>
    /// Waits in the model's queue. The caller hears its position when it starts waiting and again whenever it moves (a question ahead started or
    /// gave up) or the model's parallel chats change (<see cref="GenerationProgress.QueueChanged"/>).
    /// </summary>
    private async Task WaitForSlotAsync(ModelState state, Waiter waiter, int position, GenerationProgress progress, CancellationToken cancellationToken)
    {
        Notify();
        try
        {
            if (progress.Queued is { } queued) await queued(Math.Max(1, position));
            QueueStatus? reported = null;
            while (true)
            {
                QueueStatus now;
                Task moved;
                lock (sync)
                {
                    if (waiter.Node!.List is null) break;
                    if (waiter.Moved.Task.IsCompleted) waiter.Moved = NewSignal();
                    moved = waiter.Moved.Task;
                    now = QueueStatusLocked(state, waiter);
                }
                if (now != reported && progress.QueueChanged is { } changed) await changed(now);
                reported = now;
                await Task.WhenAny(waiter.Completion.Task, moved).WaitAsync(cancellationToken);
                if (waiter.Completion.Task.IsCompleted) break;
            }
        }
        catch
        {
            bool granted;
            lock (sync)
            {
                granted = waiter.Node!.List is null;
                if (!granted)
                {
                    state.Queue.Remove(waiter.Node);
                    MovedLocked(state);
                }
            }
            // The slot was granted while the caller gave up: release it.
            if (granted) Finish(state, false, null, null, false);
            else Notify();
            throw;
        }
    }

    /// <summary>Releases the slot; completes a pending eject when the model's last answer ended.</summary>
    private void Finish(ModelState state, bool streaming, ActiveGeneration? generation, InstanceState? instance, bool completed)
    {
        bool completeEject;
        lock (sync)
        {
            if (streaming) state.Streaming--;
            if (instance is not null) instance.Active--;
            if (generation is not null)
            {
                instance?.Generations.Remove(generation);
                if (completed && generation.TokensPerSecond(time.GetTimestamp(), time.TimestampFrequency) is { } speed)
                {
                    state.LastTokensPerSecond = speed;
                    if (instance is not null) instance.LastTokensPerSecond = speed;
                    if (instance is not null && state.Placement?.Observer is not null)
                        Observe(state.Placement, state, instance.Id, InstanceLifecycleKinds.Answered, null, null, speed);
                }
            }
            state.Admitted--;
            admitted--;
            state.LastUsedAt = time.GetUtcNow();
            completeEject = state.Unloading && state.Streaming == 0 && state.Resident is not null;
            DispatchLocked();
        }
        if (completeEject) _ = CompleteEjectSafeAsync(state);
        Notify();
    }

    /// <summary>Slots of the model: its parallel chats on every instance.</summary>
    private static int CapacityLocked(ModelState state) => state.MaxParallel * Math.Max(1, state.Instances.Count);

    private bool CanRunLocked(ModelState state) => !state.Unloading && state.Admitted < CapacityLocked(state) && admitted < maxConcurrent;

    private void GrantLocked(ModelState state)
    {
        state.Admitted++;
        admitted++;
    }

    /// <summary>Starts waiting questions while slots are free: the oldest first, across models (a model at its own limit is skipped).</summary>
    private void DispatchLocked()
    {
        while (admitted < maxConcurrent)
        {
            Waiter? next = null;
            foreach (var model in models.Values)
                if (model.Queue.First is { } first && CanRunLocked(model) && (next is null || first.Value.Sequence < next.Sequence)) next = first.Value;
            if (next is null) return;
            next.State.Queue.Remove(next.Node!);
            GrantLocked(next.State);
            next.Completion.TrySetResult();
            MovedLocked(next.State);
        }
    }

    /// <summary>The questions still waiting for the model moved up (or its parallel chats changed): each reports its new position.</summary>
    private static void MovedLocked(ModelState state)
    {
        foreach (var waiter in state.Queue) waiter.Moved.TrySetResult();
    }

    /// <summary>The position of a waiting question in its model's queue (1 = next) and why it waits.</summary>
    private QueueStatus QueueStatusLocked(ModelState state, Waiter waiter)
    {
        var position = 1;
        for (var node = state.Queue.First; node is not null && !ReferenceEquals(node.Value, waiter); node = node.Next) position++;
        return new QueueStatus(position, state.MaxParallel, settings.Runtime.For(state.Key).MaxParallelChats is not null,
            ServerLimit: state.Admitted < CapacityLocked(state) && admitted >= maxConcurrent);
    }

    private ModelState StateLocked(ChatModelRef model, IChatBackend backend)
    {
        var key = model.ToString();
        if (!models.TryGetValue(key, out var state))
        {
            state = new ModelState(key, model, backend) { MaxParallel = settings.Runtime.ParallelChats(key), LastUsedAt = time.GetUtcNow() };
            models[key] = state;
        }
        return state;
    }

    // ------------------------------------------------------------------ routing

    /// <summary>
    /// The plugin's choice of instance (only with several instances and an <see cref="IInstanceRouter"/>), time-bound and exception-guarded;
    /// null leaves the choice to <see cref="AssignLocked"/>.
    /// </summary>
    private async Task<string?> RouteAsync(ModelState state)
    {
        IInstanceRouter? router;
        InstanceRoutingRequest request;
        lock (sync)
        {
            router = state.Placement?.Router;
            var ready = ReadyLocked(state).Where(i => i.Active < state.MaxParallel).ToList();
            if (router is null || ready.Count < 2) return null;
            request = new InstanceRoutingRequest(state.Key, ready.Select(i => LoadOfLocked(state, i)).ToList(), state.Queue.Count);
        }
        try
        {
            var (answered, routed) = await PlacementPluginCall<string?>.TryRunAsync(() => router.Route(request));
            if (!answered) logger.LogDebug("The instance router of {Model} did not answer in time; the least loaded instance answers", state.Key);
            return answered ? routed : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The instance router of {Model} failed; the least loaded instance answers", state.Key);
            return null;
        }
    }

    /// <summary>The instance that answers: the routed one when it has a free slot, else the least loaded (by weight), else the first.</summary>
    private static InstanceState AssignLocked(ModelState state, string? routed)
    {
        var ready = ReadyLocked(state);
        if (routed is not null && ready.FirstOrDefault(i => i.Id == routed && i.Active < state.MaxParallel) is { } chosen) return chosen;
        return ready.Where(i => i.Active < state.MaxParallel).OrderBy(i => i.Active / Math.Max(0.001, i.Weight)).FirstOrDefault()
               ?? ready.OrderBy(i => i.Active).First();
    }

    /// <summary>The instances that can answer (endpoint models: the one instance).</summary>
    private static List<InstanceState> ReadyLocked(ModelState state)
    {
        var ready = state.Instances.Where(i => state.Resident is null || i.Loaded).ToList();
        return ready.Count > 0 ? ready : [state.Instances[0]];
    }

    private static InstanceLoad LoadOfLocked(ModelState state, InstanceState instance) =>
        new(instance.Id, instance.Target.ToSdk(), instance.Active, state.MaxParallel, instance.Weight, instance.LastTokensPerSecond);

    // ------------------------------------------------------------------ loading

    /// <summary>The settings a load depends on (context, GPU, parallel chats, the model's device and placement): another value needs a new load.</summary>
    internal static string LoadKey(ChatSettings settings, string model, int slots)
    {
        var own = settings.Runtime.For(model);
        var placement = own.PlacementSettings is { Count: > 0 } values
            ? string.Join(',', values.OrderBy(v => v.Key, StringComparer.Ordinal).Select(v => v.Key + "=" + v.Value))
            : "";
        return string.Join('|', settings.ContextLength, settings.GpuAcceleration, settings.GpuDevice, settings.GpuLayers, slots, own.Device, own.PlacementStrategy, placement);
    }

    private static bool TryBeginStreamingLocked(ModelState state, string key)
    {
        // A model loaded with other settings keeps serving while it is in use; it is loaded again when it is next idle.
        if (!state.Loaded || state.Loading || state.Unloading || (state.LoadKey != key && state.Streaming == 0)) return false;
        state.Streaming++;
        return true;
    }

    /// <summary>
    /// Makes sure the model is loaded for a question that holds a slot, then counts it as streaming. A question that arrived before an
    /// administrator cancelled a load of the model (<paramref name="epoch"/>: the model's cancel count at its arrival) does not load it
    /// again: it ends with <see cref="ChatModelLoadCancelledException"/>, so a cancelled load stays cancelled.
    /// </summary>
    private async Task EnsureLoadedAsync(ModelState state, IResidentModelBackend resident, ChatSettings current, GenerationProgress progress, int epoch,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            Task? unloaded = null;
            string key;
            lock (sync)
            {
                key = LoadKey(current, state.Key, state.MaxParallel);
                if (TryBeginStreamingLocked(state, key)) return;
                if (state.Unloading) unloaded = (state.UnloadDone ??= NewSignal()).Task;
            }
            if (unloaded is not null)
            {
                // An eject is pending: the question waits until the model is unloaded, then loads it again (if allowed).
                await unloaded.WaitAsync(cancellationToken);
                continue;
            }
            var entered = state.Lifecycle.WaitAsync(cancellationToken);
            // Another question loads the model now: this one sees the same progress while it waits for the load.
            ModelLoadProgress? watched = null;
            if (!entered.IsCompleted && progress.LoadProgressChanged is { } watch) watched = await WatchLoadAsync(state, entered, watch, done: false);
            await entered;
            try
            {
                bool reload, began, cancelled;
                lock (sync)
                {
                    began = TryBeginStreamingLocked(state, key);
                    if (!began && state.Unloading) unloaded = (state.UnloadDone ??= NewSignal()).Task;
                    reload = state.Loaded;
                    cancelled = !began && state.CancelEpoch != epoch;
                }
                if (began)
                {
                    if (watched is not null && progress.LoadProgressChanged is { } finished)
                        await TryReportAsync(finished, ModelLoadProgress.Done(watched, watched.ElapsedSeconds));
                    return;
                }
                if (unloaded is not null) continue;
                if (cancelled) throw new ChatModelLoadCancelledException(ServiceMessages.Format(ServiceMessages.ChatModelLoadCancelled, state.Key));
                if (!reload && !current.Runtime.AutoLoadAllowed(state.Key))
                {
                    lock (sync)
                        RecordLocked(state, new ModelRuntimeEvent { At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.Refused, Reason = "not loaded, automatic loading is off" });
                    throw new ChatModelNotLoadedException(ServiceMessages.Format(ServiceMessages.ChatModelNotLoaded, state.Key));
                }
                if (progress.Loading is { } loading) await loading();
                if (progress.LoadingBecause is { } because)
                {
                    ModelRuntimeEvent? last;
                    lock (sync) last = state.LastUnload;
                    await because(reload ? new ModelLoadInfo(ModelLoadInfo.SettingsChanged)
                        : new ModelLoadInfo(last?.Kind, last?.Kind == ModelRuntimeEventKinds.UnloadedIdle ? last.Minutes : null, last?.Schedule));
                }
                var load = LoadCoreAsync(state, resident, current, reload ? ModelRuntimeEventKinds.Reloaded : ModelRuntimeEventKinds.AutoLoaded, null, null,
                    reload ? "settings changed" : "a question needs it", cancellationToken);
                if (progress.LoadProgressChanged is { } changed) await WatchLoadAsync(state, load, changed, done: true);
                await load;
                lock (sync) state.Streaming++;
                return;
            }
            finally
            {
                state.Lifecycle.Release();
            }
        }
    }

    /// <summary>
    /// Loads (or reloads) the model with all its instances; the caller holds the model's lifecycle lock. Resolves the placement, makes room
    /// first, loads instance after instance; when a plugin's plan cannot be loaded, the automatic placement is loaded instead.
    /// </summary>
    /// <remarks>
    /// The load has its own cancellation (<see cref="CancelLoadAsync"/>, linked to the caller's): every step observes it - waiting for room,
    /// the backend's queue, llama.cpp's progress callback (which stops the native load), the GPU self-test - and a load cancelled after its
    /// weights were in unloads them again, so a cancelled model is always left not loaded with its memory released.
    /// </remarks>
    private async Task LoadCoreAsync(ModelState state, IResidentModelBackend resident, ChatSettings current, string kind, string? actor, string? actorId, string reason,
        CancellationToken cancellationToken)
    {
        // The load's progress exists from the start (phase "queued" while room is made), per instance; it ends with the load.
        var weights = SafeShape(resident, state.Model, current)?.WeightBytes;
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ended = NewSignal();
        lock (sync)
        {
            state.LoadCancel = cancel;
            state.LoadEnded = ended;
            state.LoadCancelling = false;
            TrackLocked(state, ModelInstances.Default, weights, cancel.Token);
        }
        ProgressMoved(state);
        try
        {
            await LoadPlannedAsync(state, resident, current, kind, actor, actorId, reason, weights, cancel.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && cancel.IsCancellationRequested)
        {
            // An administrator cancelled the load (not its caller): recorded with how long the stop took; the caller hears why.
            string? by;
            long requested;
            ModelLoadProgress? at;
            lock (sync)
            {
                by = state.CancelActor;
                requested = state.CancelRequestedAt;
                at = state.CancelAt;
            }
            var stopMs = requested == 0 ? 0 : (int)time.GetElapsedTime(requested).TotalMilliseconds;
            var where = at is null ? "" : $"in phase {at.Phase} at {at.Percent} % after {at.ElapsedSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s; ";
            lock (sync)
            {
                state.Failed = false;
                state.LastError = null;
                RecordLocked(state, new ModelRuntimeEvent
                {
                    At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.LoadCancelled, Actor = by, Reason = "cancelled by an administrator",
                    Detail = $"{where}stopped {stopMs} ms after the cancel; not loaded",
                });
            }
            logger.LogInformation("Loading the chat model {Model} was cancelled by {Actor} ({Where}stopped {Ms} ms after the cancel)", LogText.OneLine(state.Key), by ?? "an administrator", where,
                stopMs);
            throw new ChatModelLoadCancelledException(ServiceMessages.Format(ServiceMessages.ChatModelLoadCancelled, state.Key));
        }
        finally
        {
            lock (sync)
            {
                state.Progress.Clear();
                if (ReferenceEquals(state.LoadCancel, cancel))
                {
                    state.LoadCancel = null;
                    state.LoadEnded = null;
                    state.LoadCancelling = false;
                }
            }
            ended.TrySetResult();
            cancel.Dispose();
            ProgressMoved(state);
        }
    }

    /// <summary>
    /// Cancels the model's load in progress (also while it waits for room or for another model's load): llama.cpp's progress callback stops
    /// the native load within a moment, a GPU self-test stops, and weights already in memory are unloaded, so the model is left not loaded
    /// with its memory released. Questions that waited for this load end with <see cref="ChatModelLoadCancelledException"/> instead of
    /// loading the model again. Waits up to <paramref name="wait"/> (default 15 s) for the load to stop; audited
    /// (<c>chat.model-load-cancelled</c>: who, the phase and share reached, the time the stop took) and recorded in the model's events.
    /// </summary>
    /// <exception cref="InvalidOperationException">The model is not loading.</exception>
    public async Task<CancelLoadResult> CancelLoadAsync(ChatModelRef model, string? actor, string? actorId, TimeSpan? wait = null)
    {
        ModelState? state;
        CancellationTokenSource cancel;
        Task ended;
        bool first;
        ModelLoadProgress? at;
        long requested;
        lock (sync)
        {
            if (!models.TryGetValue(model.ToString(), out state) || state.Resident is null || state.LoadCancel is not { } running || state.LoadEnded is not { } signal)
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelNotLoading, model));
            cancel = running;
            ended = signal.Task;
            first = !state.LoadCancelling;
            if (first)
            {
                state.LoadCancelling = true;
                state.CancelActor = actor;
                state.CancelActorId = actorId;
                state.CancelRequestedAt = time.GetTimestamp();
                state.CancelAt = ProgressOfLocked(state);
                // Questions that arrived until now do not load the model again after the cancel.
                state.CancelEpoch++;
            }
            at = state.CancelAt;
            requested = state.CancelRequestedAt;
        }
        Notify();
        if (first)
        {
            try { await cancel.CancelAsync(); }
            catch (ObjectDisposedException) { /* The load ended at this moment. */ }
            catch (AggregateException ex) { logger.LogWarning(ex, "A callback of the cancelled load of {Model} failed", state.Key); }
        }
        var limit = wait ?? TimeSpan.FromSeconds(15);
        var stopped = ended.IsCompleted;
        if (!stopped)
        {
            try
            {
                await ended.WaitAsync(limit);
                stopped = true;
            }
            catch (TimeoutException)
            {
                logger.LogWarning("The cancelled load of {Model} did not stop within {Seconds} s; it is released when it ends", state.Key, limit.TotalSeconds);
            }
        }
        int? stopMs = stopped ? (int)time.GetElapsedTime(requested).TotalMilliseconds : null;
        if (first)
        {
            var phase = at is null ? "" : $" ({at.Phase}, {at.Percent} %, {at.ElapsedSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s)";
            await AuditAsync(actor, actorId, "chat.model-load-cancelled", state.Key,
                $"loading{phase} → " + (stopped ? $"not loaded; stopped in {stopMs} ms, its memory released" : "still stopping (released when the native load returns)"));
            CountUsage("chat.model-load-cancelled");
        }
        return new CancelLoadResult(state.Key, stopped, stopMs, at?.Phase, at?.Percent);
    }

    private async Task LoadPlannedAsync(ModelState state, IResidentModelBackend resident, ChatSettings current, string kind, string? actor, string? actorId, string reason,
        long? weights, CancellationToken cancellationToken)
    {
        int slots;
        lock (sync) slots = state.MaxParallel;
        var resolved = await ResolvePlacementAsync(state, resident, current, slots, forceAutomatic: false, cancellationToken);
        lock (sync) TrackPlanLocked(state, resolved, weights, cancellationToken);
        await ReportPlacementAsync(state, resolved, actor, actorId);
        for (var attempt = 0; ; attempt++)
        {
            var estimates = resolved.Instances.Select(i => Estimate(resident, state.Model, current, slots, i.Target) ?? new ModelMemoryEstimate(0, 0, 0, slots)).ToList();
            var estimate = Sum(estimates, slots);
            await MakeRoomAsync(state, resident, estimate, current, resolved, cancellationToken);
            bool wasLoaded;
            lock (sync)
            {
                wasLoaded = state.Loaded;
                if (wasLoaded && state.Streaming > 0) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelInUse, state.Key));
                state.Loaded = false;
                state.Loading = true;
                state.LastError = null;
            }
            Notify();
            var watch = Stopwatch.StartNew();
            var loadedPlacements = new List<ModelPlacement>();
            try
            {
                if (wasLoaded) await UnloadInstancesAsync(state, resident);
                try
                {
                    foreach (var instance in resolved.Instances)
                    {
                        ModelLoadTracker tracker;
                        lock (sync) tracker = TrackLocked(state, instance.Id, weights, cancellationToken);
                        tracker.Begin();
                        loadedPlacements.Add(await resident.LoadInstanceAsync(new ModelInstanceLoad(state.Model, instance.Id, current, slots, instance.Target) { Progress = tracker },
                                                 cancellationToken) with { InstanceId = instance.Id });
                        tracker.Complete();
                    }
                    // Cancelled while the last steps ran (no more native progress to stop): the weights are unloaded again below.
                    cancellationToken.ThrowIfCancellationRequested();
                }
                catch (Exception ex) when (ex is not OperationCanceledException && resolved.FromPlugin && attempt == 0)
                {
                    // A plugin's plan that cannot be loaded never leaves the model unusable: the automatic placement is loaded instead.
                    await UnloadPartialAsync(state, resident, loadedPlacements);
                    var text = ex is ChatModelUnavailableException ? ex.Message : SafeErrors.MessageFor(ex);
                    logger.LogWarning(ex, "Loading {Model} with the placement of {Plugin} failed; loading the automatic placement", LogText.OneLine(state.Key), resolved.PluginId);
                    resolved = (await ResolvePlacementAsync(state, resident, current, slots, forceAutomatic: true, cancellationToken)) with
                    {
                        Fallback = new PlacementFallback(PlacementFallbackReasons.LoadFailed, resolved.StrategyId, resolved.PluginName, UserSafe(text)),
                    };
                    lock (sync) TrackPlanLocked(state, resolved, weights, cancellationToken);
                    await ReportPlacementAsync(state, resolved, actor, actorId);
                    lock (sync)
                    {
                        state.Loading = false;
                        ResetInstancesLocked(state);
                    }
                    continue;
                }
                var ms = (int)watch.ElapsedMilliseconds;
                var signal = ModelLoadSignals.Classify(loadedPlacements,
                    resolved.FromPlugin ? ModelPlacementChoices.Plugin : ModelPlacementChoices.Of(current.Runtime.For(state.Key) with { PlacementStrategy = null }),
                    current.GpuLayers, resolved.Shape, slots, resolved.Budgets);
                var detail = (loadedPlacements.Count == 1 ? Describe(loadedPlacements[0])
                                 : string.Join("; ", loadedPlacements.Select(p => $"instance {p.InstanceId}: {Describe(p)}")))
                             + (resolved.FromPlugin ? $"; placement {resolved.StrategyName ?? resolved.StrategyId}" : "") + $"; load {ms} ms";
                lock (sync)
                {
                    var now = time.GetUtcNow();
                    state.Loaded = true;
                    state.Loading = false;
                    state.Failed = false;
                    state.LoadKey = LoadKey(current, state.Key, slots);
                    state.LoadedDevice = current.Runtime.For(state.Key).Device;
                    state.Slots = slots;
                    state.LoadedAt = now;
                    state.LastUsedAt = now;
                    state.Placement = resolved;
                    var instances = new List<InstanceState>();
                    for (var i = 0; i < resolved.Instances.Count; i++)
                    {
                        var plan = resolved.Instances[i];
                        var instance = state.Instances.FirstOrDefault(x => x.Id == plan.Id) ?? new InstanceState(plan.Id);
                        var placement = loadedPlacements[i];
                        instance.Target = plan.Target;
                        instance.Weight = plan.Weight;
                        instance.Loaded = true;
                        instance.LoadedAt = now;
                        instance.LastLoadMs = ms;
                        instance.LastError = null;
                        instance.AtLoad = placement;
                        instance.Memory = estimates[i] with { RamBytes = placement.RamBytes > 0 ? placement.RamBytes : estimates[i].RamBytes };
                        instances.Add(instance);
                    }
                    state.Instances.Clear();
                    state.Instances.AddRange(instances);
                    state.Memory = Sum(state.Instances.Select(i => i.Memory!).ToList(), slots) with { SlotBytes = estimate.SlotBytes };
                    state.LastLoadMs = ms;
                    RecordLocked(state, new ModelRuntimeEvent { At = now, Kind = kind, Actor = actor, Reason = reason, Detail = detail, LoadMs = ms, Signal = signal });
                    if (state.Instances.Count > 1)
                        foreach (var instance in state.Instances)
                            RecordInstanceLocked(instance, new ModelRuntimeEvent
                            {
                                At = now, Kind = kind, Actor = actor, Reason = reason, Detail = Describe(instance.AtLoad!), LoadMs = ms, InstanceId = instance.Id,
                            });
                    DispatchLocked();
                }
                logger.LogInformation("Chat model {Model} {Kind} ({Reason}): {Detail}", LogText.OneLine(state.Key), kind, reason, detail);
                foreach (var placement in loadedPlacements)
                {
                    var id = placement.InstanceId;
                    var device = DeviceOf(placement);
                    Publish(state, n => n.InstanceLoadedAsync(state.Model.Name, id, device));
                    Observe(resolved, state, id, InstanceLifecycleKinds.Loaded, device, null, null);
                }
                await ReportBackendNoticesAsync(state, loadedPlacements, actor, actorId);
                await AuditAsync(actor, actorId, kind switch
                {
                    ModelRuntimeEventKinds.AutoLoaded => "chat.model-auto-loaded",
                    ModelRuntimeEventKinds.Reloaded => "chat.model-reloaded",
                    _ => "chat.model-loaded",
                }, state.Key, $"{reason}; {detail}");
                return;
            }
            catch (OperationCanceledException)
            {
                await UnloadPartialAsync(state, resident, loadedPlacements);
                lock (sync)
                {
                    state.Loading = false;
                    ResetInstancesLocked(state);
                }
                Notify();
                throw;
            }
            catch (Exception ex)
            {
                await UnloadPartialAsync(state, resident, loadedPlacements);
                var text = ex is ChatModelUnavailableException ? ex.Message : SafeErrors.MessageFor(ex);
                lock (sync)
                {
                    state.Loading = false;
                    state.Failed = true;
                    state.LastError = text;
                    ResetInstancesLocked(state);
                    state.Instances[0].LastError = text;
                    RecordLocked(state, new ModelRuntimeEvent { At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.LoadFailed, Actor = actor, Reason = reason, Detail = text });
                }
                logger.LogError(ex, "Loading the chat model {Model} failed ({Reason})", LogText.OneLine(state.Key), reason);
                Publish(state, n => n.InstanceLoadFailedAsync(state.Model.Name, ModelInstances.Default, UserSafe(text)));
                Observe(state.PendingPlacement ?? state.Placement, state, ModelInstances.Default, InstanceLifecycleKinds.LoadFailed, null, UserSafe(text), null);
                await AuditAsync(actor, actorId, "chat.model-load-failed", state.Key, text);
                Notify();
                throw new ChatModelLoadFailedException(ex is ChatModelUnavailableException ? ex.Message : ServiceMessages.Format(ServiceMessages.ChatModelLoadFailed, state.Key, text), ex);
            }
        }
    }

    // ------------------------------------------------------------------ load progress

    /// <summary>How often a waiting question hears an estimated progress move although nothing was reported (the estimate moves with time).</summary>
    private static readonly TimeSpan ProgressTick = TimeSpan.FromMilliseconds(500);

    /// <summary>Assumed reading speed for the first load of a model (no load time known yet): conservative for SSDs and network drives.</summary>
    private const double AssumedBytesPerSecond = 400.0 * 1024 * 1024;

    /// <summary>The instance's progress of this load (created in phase "queued"), with the expected duration: its last load, the model's, else the file size.</summary>
    private ModelLoadTracker TrackLocked(ModelState state, string instanceId, long? weights, CancellationToken cancellationToken)
    {
        var known = state.Instances.FirstOrDefault(i => i.Id == instanceId)?.LastLoadMs ?? state.LastLoadMs;
        TimeSpan? expected = known is > 0 ? TimeSpan.FromMilliseconds(known.Value)
            : weights is > 0 ? TimeSpan.FromSeconds(Math.Clamp(1 + weights.Value / AssumedBytesPerSecond, 1, 600)) : null;
        if (state.Progress.TryGetValue(instanceId, out var tracker))
        {
            tracker.Expected ??= expected;
            return tracker;
        }
        tracker = new ModelLoadTracker(instanceId, time, expected, cancellationToken, () => ProgressMoved(state));
        state.Progress[instanceId] = tracker;
        return tracker;
    }

    /// <summary>One progress per planned instance (each waits until its turn); instances of an earlier plan are dropped.</summary>
    private void TrackPlanLocked(ModelState state, ResolvedPlacement resolved, long? weights, CancellationToken cancellationToken)
    {
        var ids = resolved.Instances.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var stale in state.Progress.Keys.Where(k => !ids.Contains(k)).ToList()) state.Progress.Remove(stale);
        foreach (var id in ids)
        {
            var tracker = TrackLocked(state, id, weights, cancellationToken);
            // A plan loaded again (a plugin's plan failed): its instances wait for their turn again.
            if (tracker.CurrentPhase == ModelLoadPhases.Ready) tracker.Phase(ModelLoadPhases.Queued);
        }
    }

    /// <summary>The progress of the model's load (all instances), null when it is not loading.</summary>
    private static ModelLoadProgress? ProgressOfLocked(ModelState state) =>
        state.Progress.Count == 0 ? null : ModelLoadProgress.Combine(state.Progress.Values.Select(t => t.Snapshot()).ToList());

    /// <summary>The load's progress moved (published by a tracker on the thread pool, or a phase/end of the load): wake the watchers, refresh the views.</summary>
    private void ProgressMoved(ModelState state)
    {
        TaskCompletionSource signal;
        lock (sync)
        {
            signal = state.ProgressSignal;
            state.ProgressSignal = NewSignal();
        }
        signal.TrySetResult();
        Notify();
    }

    /// <summary>
    /// Tells a waiting question how the model's load moves until <paramref name="until"/> completes (the load, or the lock another question's
    /// load holds): on every published change of phase, percent, estimate or remaining second, and every <see cref="ProgressTick"/> for an
    /// estimate; never backwards. With <paramref name="done"/> a successful load ends with "ready". A failing listener is not called again;
    /// it never fails or delays the load. Returns the last progress told.
    /// </summary>
    private async Task<ModelLoadProgress?> WatchLoadAsync(ModelState state, Task until, Func<ModelLoadProgress, Task> report, bool done)
    {
        ModelLoadProgress? last = null;
        var started = time.GetTimestamp();
        var listening = true;
        while (!until.IsCompleted && listening)
        {
            Task signal;
            ModelLoadProgress? now;
            lock (sync)
            {
                signal = state.ProgressSignal.Task;
                now = ProgressOfLocked(state);
            }
            if (now is not null && now.Phase != ModelLoadPhases.Ready)
            {
                now = now.AtLeast(last);
                if (Moved(last, now))
                {
                    listening = await TryReportAsync(report, now);
                    last = now;
                }
            }
            await Task.WhenAny(until, signal, Task.Delay(ProgressTick));
        }
        if (done && listening && until.IsCompletedSuccessfully)
            await TryReportAsync(report, ModelLoadProgress.Done(last, time.GetElapsedTime(started).TotalSeconds));
        return last;
    }

    private static bool Moved(ModelLoadProgress? last, ModelLoadProgress now) =>
        last is null || last.Phase != now.Phase || last.Percent != now.Percent || last.Estimated != now.Estimated
        || Math.Ceiling(last.RemainingSeconds ?? -1) != Math.Ceiling(now.RemainingSeconds ?? -1);

    private async Task<bool> TryReportAsync(Func<ModelLoadProgress, Task> report, ModelLoadProgress progress)
    {
        try
        {
            await report(progress);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "A load progress listener failed");
            return false;
        }
    }

    private ModelShape? SafeShape(IResidentModelBackend backend, ChatModelRef model, ChatSettings current)
    {
        try { return backend.ShapeOf(model, current); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Reading the shape of {Model} failed", model); return null; }
    }

    /// <summary>The model's placement for this load: the devices with their budgets, the shape, the other models' instances; never throws (but for cancellation).</summary>
    private async Task<ResolvedPlacement> ResolvePlacementAsync(ModelState state, IResidentModelBackend resident, ChatSettings current, int slots, bool forceAutomatic,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<DeviceBudget> devices;
        try { devices = await resident.DeviceBudgetsAsync(current, cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Listing the devices for {Model} failed", LogText.OneLine(state.Key));
            devices = [];
        }
        ModelShape? shape = null;
        try { shape = resident.ShapeOf(state.Model, current); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Reading the shape of {Model} failed", LogText.OneLine(state.Key)); }
        List<PlacementCurrentInstance> others;
        lock (sync)
            others = models.Values.Where(m => !ReferenceEquals(m, state) && m.Resident is not null && m.Loaded)
                .SelectMany(m => m.Instances.Where(i => i.Loaded).Select(i => new PlacementCurrentInstance(m.Key, i.Id, i.Target.ToSdk(), i.Memory?.RamBytes ?? 0, VramOf(i))))
                .ToList();
        return (await placements.ResolveAsync(new PlacementInput
        {
            Model = state.Model, Settings = current, Shape = shape, Slots = slots, Devices = devices, Current = others, ForceAutomatic = forceAutomatic,
        }, cancellationToken)) with { Budgets = devices, Shape = shape };
    }

    /// <summary>A plugin fallback or an unusable pinned GPU: in the model's events, the log and the audit log (the card shows the reason).</summary>
    private async Task ReportPlacementAsync(ModelState state, ResolvedPlacement resolved, string? actor, string? actorId)
    {
        lock (sync) state.PendingPlacement = resolved;
        if (resolved.Fallback is { } fallback)
        {
            var text = fallback.Describe();
            lock (sync) RecordLocked(state, new ModelRuntimeEvent { At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.PlacementFallback, Reason = fallback.Reason, Detail = text });
            logger.LogWarning("Placement of {Model}: {Fallback}", LogText.OneLine(state.Key), text);
            await AuditAsync(actor, actorId, "chat.model-placement-fell-back", state.Key, text);
        }
        if (resolved.PinNotice is { } pin)
        {
            lock (sync)
                RecordLocked(state, new ModelRuntimeEvent { At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.DevicePinFallback, Reason = pin.Reason, Detail = pin.Detail });
            logger.LogWarning("Placement of {Model}: {Detail} Using automatic placement.", LogText.OneLine(state.Key), pin.Detail);
            await AuditAsync(actor, actorId, "chat.model-device-pin-fell-back", state.Key, pin.Detail);
        }
    }

    /// <summary>The backend could not use a pinned GPU (initialization failed, no memory, a remembered failure): recorded like a missing pin.</summary>
    private async Task ReportBackendNoticesAsync(ModelState state, IReadOnlyList<ModelPlacement> loaded, string? actor, string? actorId)
    {
        foreach (var placement in loaded.Where(p => p.Notice is not null && p.NoticeDetail is not null))
        {
            lock (sync)
                RecordLocked(state, new ModelRuntimeEvent
                {
                    At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.DevicePinFallback, Reason = placement.Notice, Detail = placement.NoticeDetail, InstanceId = placement.InstanceId,
                });
            logger.LogWarning("Placement of {Model} (instance {Instance}): {Detail}", LogText.OneLine(state.Key), placement.InstanceId, placement.NoticeDetail);
            await AuditAsync(actor, actorId, "chat.model-device-pin-fell-back", state.Key, placement.NoticeDetail);
        }
    }

    private static ModelMemoryEstimate? Estimate(IResidentModelBackend resident, ChatModelRef model, ChatSettings current, int slots, InstanceTarget target) =>
        target.Kind == PlacementKinds.Automatic ? resident.EstimateMemory(model, current, slots) : resident.EstimateInstance(model, current, slots, target);

    private static ModelMemoryEstimate Sum(IReadOnlyList<ModelMemoryEstimate> estimates, int slots) =>
        estimates.Count == 1 ? estimates[0]
            : new ModelMemoryEstimate(estimates.Sum(e => e.RamBytes), estimates.Sum(e => e.VramBytes), estimates.FirstOrDefault()?.SlotBytes ?? 0, slots * estimates.Count);

    /// <summary>Video memory an instance reserves per device (from its placement at load).</summary>
    private static IReadOnlyList<DeviceBytes> VramOf(InstanceState instance)
    {
        if (instance.AtLoad is not { UsesGpu: true } placement) return [];
        if (placement.Split.Count > 0) return placement.Split.Select(s => new DeviceBytes(s.DeviceId, s.VramBytes)).ToList();
        return placement.DeviceId is { } id ? [new DeviceBytes(id, placement.VramBytes)] : [];
    }

    /// <summary>Unloads the instances an interrupted load had loaded already (none for a single instance).</summary>
    private async Task UnloadPartialAsync(ModelState state, IResidentModelBackend resident, IReadOnlyList<ModelPlacement> loaded)
    {
        foreach (var placement in loaded)
        {
            try { await resident.UnloadInstanceAsync(state.Model, placement.InstanceId); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "Unloading instance {Instance} of {Model} failed", placement.InstanceId, LogText.OneLine(state.Key)); }
        }
    }

    /// <summary>Unloads every instance of the model (nothing streams on it).</summary>
    private async Task UnloadInstancesAsync(ModelState state, IResidentModelBackend resident)
    {
        List<string> ids;
        lock (sync) ids = state.Instances.Select(i => i.Id).ToList();
        foreach (var id in ids) await resident.UnloadInstanceAsync(state.Model, id);
    }

    /// <summary>Back to the one default instance (not loaded): until the next plan the model has the slots of one instance.</summary>
    private static void ResetInstancesLocked(ModelState state)
    {
        state.Instances.RemoveAll(i => i.Id != ModelInstances.Default);
        if (state.Instances.Count == 0) state.Instances.Add(new InstanceState(ModelInstances.Default));
        foreach (var instance in state.Instances)
        {
            instance.Loaded = false;
            instance.Memory = null;
            instance.LoadedAt = null;
            instance.AtLoad = null;
            instance.Target = InstanceTarget.Automatic;
            instance.Weight = 1;
        }
    }

    /// <summary>
    /// Room for <paramref name="estimate"/> next to the other loaded models: within <see cref="ChatRuntimeSettings.MaxLoadedModels"/> and the
    /// memory budget. Without room, idle models are unloaded (least recently used first) when allowed; otherwise, or when that cannot help,
    /// <see cref="ChatModelNoRoomException"/>. A pinned GPU (or a plugin's device) also needs room on that GPU: idle models on it are unloaded
    /// when that lets the whole model fit there (otherwise the backend offloads what fits).
    /// </summary>
    private async Task MakeRoomAsync(ModelState state, IResidentModelBackend resident, ModelMemoryEstimate estimate, ChatSettings current, ResolvedPlacement resolved,
        CancellationToken cancellationToken)
    {
        var room = false;
        for (var attempt = 0; attempt < 64 && !room; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var memory = resident.Memory();
            var budget = Budget(memory, current);
            ModelState? victim = null;
            string? refusal = null;
            Func<IAiModelNotifications, Task>? notice = null;
            lock (sync)
            {
                var others = models.Values.Where(m => !ReferenceEquals(m, state) && m.Resident is not null && (m.Loaded || m.Loading)).ToList();
                var reserved = others.Sum(m => m.Memory?.RamBytes ?? 0);
                var tooMany = others.Count >= current.Runtime.MaxLoadedModels;
                var noMemory = reserved + estimate.RamBytes > budget;
                if (!tooMany && !noMemory) room = true;
                else
                {
                    var idle = current.Runtime.UnloadIdleForRoom
                        ? others.Where(m => IsIdleLocked(m) && !current.Runtime.For(m.Key).NeverUnload).OrderBy(m => m.LastUsedAt).ToList()
                        : [];
                    // Unload only when it helps: enough idle models to free the memory (or one slot when only the number is the limit).
                    var helps = idle.Count > 0 && estimate.RamBytes <= budget && (!noMemory || reserved - idle.Sum(m => m.Memory?.RamBytes ?? 0) + estimate.RamBytes <= budget);
                    if (helps) victim = idle[0];
                    else
                    {
                        refusal = tooMany && !noMemory
                            ? ServiceMessages.Format(ServiceMessages.ChatModelTooManyLoaded, state.Key, others.Count)
                            : ServiceMessages.Format(ServiceMessages.ChatModelNoRoom, state.Key, Gb(estimate.RamBytes), Gb(Math.Max(0, budget - reserved)));
                        RecordLocked(state, new ModelRuntimeEvent
                        {
                            At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.Refused,
                            Reason = tooMany && !noMemory ? ModelRuntimeEventKinds.TooManyReason : ModelRuntimeEventKinds.NoMemoryReason, Detail = refusal,
                        });
                        var name = state.Model.Name;
                        var loadedCount = others.Count;
                        var free = Math.Max(0, budget - reserved);
                        notice = tooMany && !noMemory
                            ? n => n.ModelLoadFailedAsync(name, string.Create(CultureInfo.InvariantCulture,
                                $"No room: {loadedCount} models are loaded (at most {current.Runtime.MaxLoadedModels}) and none of them can be unloaded now."))
                            : n => n.OutOfMemoryAsync(name, "Memory budget for AI models", estimate.RamBytes, free);
                    }
                }
            }
            if (room) break;
            if (refusal is not null)
            {
                logger.LogWarning("No room for the chat model {Model}: {Reason}", LogText.OneLine(state.Key), LogText.OneLine(refusal));
                Publish(state, notice!);
                Notify();
                throw new ChatModelNoRoomException(refusal);
            }
            await TryUnloadIdleAsync(victim!, new ModelRuntimeEvent
            {
                At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.UnloadedForRoom, Reason = "make room for " + state.Key, ForModel = state.Key,
            });
        }
        if (!room) throw new ChatModelNoRoomException(ServiceMessages.Format(ServiceMessages.ChatModelNoRoom, state.Key, Gb(estimate.RamBytes), Gb(0)));
        await ReleaseNeighborsAsync(state, resident, current, resolved, cancellationToken);
        await MakeDeviceRoomAsync(state, resident, current, resolved, cancellationToken);
    }

    /// <summary>
    /// The video memory the model needs per GPU: the whole model with its cache for every parallel chat and the compute buffers, on its pinned
    /// or planned GPU (a split: each GPU's share), and with <paramref name="automatic"/> on the GPU an automatic placement will use.
    /// </summary>
    private static Dictionary<string, long> NeededPerDevice(ModelShape shape, int slots, ResolvedPlacement resolved, GpuDevice? automatic)
    {
        var full = (slots <= 1 ? shape : shape with { KeyValueCacheBytes = shape.KeyValueCacheBytes * slots }).AllBytes + GpuPlanner.ComputeBytes;
        var needed = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var target in resolved.Instances.Select(i => i.Target))
        {
            if (target.IsSplit)
                foreach (var share in target.Shares) needed[share.Device.StableId] = needed.GetValueOrDefault(share.Device.StableId) + (long)(full * share.Ratio);
            else if (target.Kind == PlacementKinds.Device && target.Device is { } device) needed[device.StableId] = needed.GetValueOrDefault(device.StableId) + full;
            else if (target.Kind == PlacementKinds.Automatic && automatic is not null) needed[automatic.StableId] = needed.GetValueOrDefault(automatic.StableId) + full;
        }
        return needed;
    }

    /// <summary>
    /// Releases the idle models of the GPU's other users (<see cref="IGpuMemoryNeighbor"/>: the local embedding models) on every GPU the model
    /// will use (pinned, planned by a plugin or the automatic choice) whose free memory is too small for it - before idle chat models are
    /// considered, and whatever <see cref="ChatRuntimeSettings.UnloadIdleForRoom"/> says (an embedding model loads again in seconds, on the CPU
    /// when the chat models leave it no room). A neighbor never releases a model in use. Each release is in the model's events; never throws
    /// (but for cancellation).
    /// </summary>
    private async Task ReleaseNeighborsAsync(ModelState state, IResidentModelBackend resident, ChatSettings current, ResolvedPlacement resolved,
        CancellationToken cancellationToken)
    {
        if (neighbors.Count == 0 || current.GpuAcceleration == GpuAccelerationModes.Off) return;
        // The neighbors' snapshots are taken outside of the runtime's lock (they take their own locks).
        var residents = new List<(IGpuMemoryNeighbor Neighbor, GpuNeighborModel Model)>();
        foreach (var neighbor in neighbors)
        {
            try { residents.AddRange(neighbor.Resident().Select(m => (neighbor, m))); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Listing the GPU models of {Neighbor} failed", neighbor.GetType().Name); }
        }
        if (!residents.Any(r => r.Model.Idle)) return;
        ModelShape? shape;
        try { shape = resident.ShapeOf(state.Model, current); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return; }
        if (shape is null || shape.WeightBytes <= 0) return;
        IReadOnlyList<DeviceBudget> budgets;
        try { budgets = await resident.DeviceBudgetsAsync(current, cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { return; }
        if (budgets.Count == 0) return;
        int slots;
        lock (sync) slots = state.MaxParallel;
        var automatic = resolved.Instances.Any(i => i.Target.Kind == PlacementKinds.Automatic) ? GpuNeighborArbitration.AutomaticDevice(budgets, current.GpuDevice) : null;
        var all = residents.Select(r => r.Model).ToList();
        var released = false;
        foreach (var (id, bytes) in NeededPerDevice(shape, slots, resolved, automatic))
        {
            if (budgets.FirstOrDefault(b => b.Device.StableId == id) is not { } budget) continue;
            long own;
            lock (sync) own = state.Loaded ? state.Instances.SelectMany(VramOf).Where(v => v.DeviceId == id).Sum(v => v.Bytes) : 0;
            if (!GpuNeighborArbitration.ShouldRelease(bytes, budget, own, all)) continue;
            foreach (var neighbor in residents.Where(r => r.Model.DeviceId == id && r.Model.Idle).Select(r => r.Neighbor).Distinct())
            {
                IReadOnlyList<GpuNeighborRelease> freed;
                try { freed = await neighbor.ReleaseIdleAsync(id, state.Key, cancellationToken); }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "Releasing the idle GPU models of {Neighbor} for {Model} failed", neighbor.GetType().Name, LogText.OneLine(state.Key));
                    continue;
                }
                foreach (var release in freed)
                {
                    released = true;
                    var text = $"released the idle embedding model {release.Name} on {budget.Device.Name}";
                    var detail = $"{release.Name}: {release.Was ?? "loaded"} → not loaded; about {Gb(release.Bytes)} of video memory freed for {state.Key} " +
                                 $"(it needs about {Gb(bytes)}, {Gb(budget.FreeBytes)} was free)";
                    lock (sync)
                        RecordLocked(state, new ModelRuntimeEvent
                        {
                            At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.GpuShared, Reason = text, Detail = detail, ForModel = release.Name,
                        });
                    logger.LogInformation("Chat model {Model}: {Reason} ({Detail})", LogText.OneLine(state.Key), text, LogText.OneLine(detail));
                }
            }
        }
        if (released) Notify();
    }

    /// <summary>
    /// The video memory the loaded local models reserve per GPU, with the models on it: the GPU's other users (<see cref="IGpuMemoryNeighbor"/>)
    /// leave it to them. A snapshot under the runtime's lock; never calls out.
    /// </summary>
    public IReadOnlyList<GpuReservation> GpuReservations()
    {
        lock (sync)
        {
            return models.Values.Where(m => m.Resident is not null && m.Loaded)
                .SelectMany(m => m.Instances.SelectMany(VramOf).Select(v => (m.Key, v.DeviceId, v.Bytes)))
                .GroupBy(x => x.DeviceId, StringComparer.Ordinal)
                .Select(g => new GpuReservation(g.Key, g.Sum(x => x.Bytes), g.Select(x => x.Key).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList()))
                .ToList();
        }
    }

    /// <summary>
    /// The model's GPUs (pinned or planned by a plugin) share their video memory with the models already on them: when the whole model does
    /// not fit next to them but would after unloading idle ones there (least recently used first, when allowed), those are unloaded. Never
    /// refuses - without room the backend offloads the layers that fit or uses the CPU, with the reason in the status.
    /// </summary>
    private async Task MakeDeviceRoomAsync(ModelState state, IResidentModelBackend resident, ChatSettings current, ResolvedPlacement resolved, CancellationToken cancellationToken)
    {
        var targets = resolved.Instances.Where(i => i.Target.Kind is PlacementKinds.Device or PlacementKinds.Split).ToList();
        if (targets.Count == 0 || !current.Runtime.UnloadIdleForRoom) return;
        ModelShape? shape;
        try { shape = resident.ShapeOf(state.Model, current); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return; }
        if (shape is null || shape.WeightBytes <= 0) return;
        int slots;
        lock (sync) slots = state.MaxParallel;
        var needed = NeededPerDevice(shape, slots, resolved, automatic: null);
        for (var attempt = 0; attempt < 16; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<DeviceBudget> budgets;
            try { budgets = await resident.DeviceBudgetsAsync(current, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { return; }
            ModelState? victim = null;
            lock (sync)
            {
                foreach (var (id, bytes) in needed)
                {
                    if (budgets.FirstOrDefault(b => b.Device.StableId == id) is not { } budget) continue;
                    // This model's own (old) instances on the device are released by the load itself.
                    var own = state.Loaded ? state.Instances.SelectMany(VramOf).Where(v => v.DeviceId == id).Sum(v => v.Bytes) : 0;
                    if (bytes <= GpuPlanner.Usable(budget.Device, budget.FreeBytes + own)) continue;
                    var idle = models.Values
                        .Where(m => !ReferenceEquals(m, state) && m.Resident is not null && IsIdleLocked(m) && !current.Runtime.For(m.Key).NeverUnload
                                    && m.Instances.SelectMany(VramOf).Any(v => v.DeviceId == id))
                        .OrderBy(m => m.LastUsedAt).ToList();
                    var freeable = idle.Sum(m => m.Instances.SelectMany(VramOf).Where(v => v.DeviceId == id).Sum(v => v.Bytes));
                    if (idle.Count > 0 && bytes <= GpuPlanner.Usable(budget.Device, budget.FreeBytes + own + freeable))
                    {
                        victim = idle[0];
                        break;
                    }
                }
            }
            if (victim is null) return;
            await TryUnloadIdleAsync(victim, new ModelRuntimeEvent
            {
                At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.UnloadedForRoom, Reason = "make room on the GPU for " + state.Key, ForModel = state.Key,
            });
        }
    }

    /// <summary>The memory the loaded local models may reserve together.</summary>
    public static long Budget(SystemMemory memory, ChatSettings current) => (long)(memory.TotalBytes * (current.Runtime.MemoryBudgetPercent / 100.0));

    private static bool IsIdleLocked(ModelState model) =>
        model.Loaded && !model.Loading && !model.Unloading && model.Admitted == 0 && model.Streaming == 0 && model.Queue.Count == 0;

    /// <summary>An administrator loads a model ahead of the first question (no automatic-loading check; the room is checked).</summary>
    public async Task LoadAsync(ChatModelRef model, ChatSettings current, string? actor, string? actorId, CancellationToken cancellationToken)
    {
        var backend = FindBackend(model.Provider) ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderUnknown, model));
        ModelState state;
        lock (sync)
        {
            ApplyLocked(current);
            state = StateLocked(model, backend);
        }
        if (state.Resident is not { } resident)
        {
            await backend.LoadAsync(model, current, cancellationToken);
            return;
        }
        await state.Lifecycle.WaitAsync(cancellationToken);
        try
        {
            lock (sync)
            {
                if (state.Unloading) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelInUse, state.Key));
                if (state.Loaded && state.LoadKey == LoadKey(current, state.Key, state.MaxParallel)) return;
            }
            await LoadCoreAsync(state, resident, current, state.Loaded ? ModelRuntimeEventKinds.Reloaded : ModelRuntimeEventKinds.Loaded, actor, actorId,
                "loaded by an administrator", cancellationToken);
        }
        finally
        {
            state.Lifecycle.Release();
        }
    }

    /// <summary>Loads the model again (new settings, a fresh GPU plan). Refused while it generates.</summary>
    public async Task ReloadAsync(ChatModelRef model, ChatSettings current, string? actor, string? actorId, CancellationToken cancellationToken)
    {
        var backend = FindBackend(model.Provider) ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderUnknown, model));
        ModelState state;
        lock (sync)
        {
            ApplyLocked(current);
            state = StateLocked(model, backend);
        }
        if (state.Resident is not { } resident) return;
        await state.Lifecycle.WaitAsync(cancellationToken);
        try
        {
            lock (sync)
            {
                if (state.Unloading || state.Streaming > 0) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelInUse, state.Key));
            }
            await LoadCoreAsync(state, resident, current, ModelRuntimeEventKinds.Reloaded, actor, actorId, "reloaded by an administrator", cancellationToken);
        }
        finally
        {
            state.Lifecycle.Release();
        }
    }

    // ------------------------------------------------------------------ unloading

    /// <summary>
    /// Ejects a loaded model with all its instances. Without <paramref name="force"/> it waits for the model's running answers (new questions
    /// for it wait and load it again afterwards when automatic loading allows it) and unloads when the last one ends; with <paramref name="force"/>
    /// the running answers stop at once with "An administrator unloaded the model ...".
    /// </summary>
    public async Task<EjectResult> EjectAsync(ChatModelRef model, bool force, string? actor, string? actorId)
    {
        ModelState? state;
        int running;
        bool first;
        bool loadOnly;
        lock (sync)
            loadOnly = models.TryGetValue(model.ToString(), out state) && state.Resident is not null && state.LoadCancel is not null && state.Streaming == 0
                       && state.Admitted == 0 && !state.Unloading;
        if (loadOnly)
        {
            // Ejecting a model that loads for no question (an administrator's or the API's load) cancels the load instead of waiting until it
            // is done to unload it then. A load questions wait for keeps the eject's rule (they load it again afterwards); Cancel loading stops it.
            CancelLoadResult? cancelled = null;
            try { cancelled = await CancelLoadAsync(model, actor, actorId); }
            catch (InvalidOperationException) { /* The load ended meanwhile: ejected below like a loaded model. */ }
            lock (sync)
            {
                if (cancelled is not null && !state!.Loaded) return new EjectResult(cancelled.Stopped, 0);
            }
        }
        lock (sync)
        {
            if (!models.TryGetValue(model.ToString(), out state) || state.Resident is null || (!state.Loaded && !state.Loading))
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatModelNotLoadedNow, model));
            first = !state.Unloading;
            state.Unloading = true;
            state.UnloadDone ??= NewSignal();
            state.EjectActor = actor;
            state.EjectActorId = actorId;
            state.EjectForced |= force;
            running = state.Streaming;
            if (first && running > 0)
                RecordLocked(state, new ModelRuntimeEvent
                {
                    At = time.GetUtcNow(), Kind = ModelRuntimeEventKinds.EjectRequested, Actor = actor,
                    Reason = force ? $"stopping {running} running answer(s)" : $"waiting for {running} running answer(s)",
                });
        }
        Notify();
        if (running > 0 && first) await AuditAsync(actor, actorId, "chat.model-eject-requested", state.Key, force ? $"forced; {running} running answer(s) stopped" : $"waits for {running} running answer(s)");
        if (running > 0 && force)
        {
            await state.Eject.CancelAsync();
            var done = state.UnloadDone;
            if (done is not null)
            {
                try { await done.Task.WaitAsync(TimeSpan.FromSeconds(30)); }
                catch (TimeoutException) { logger.LogWarning("The answers of {Model} did not stop within 30 s after a forced eject", state.Key); }
            }
            lock (sync) return new EjectResult(!state.Loaded, state.Streaming);
        }
        if (running > 0) return new EjectResult(false, running);
        var unloaded = await CompleteEjectAsync(state);
        lock (sync) return new EjectResult(unloaded, state.Streaming);
    }

    private async Task CompleteEjectSafeAsync(ModelState state)
    {
        try { await CompleteEjectAsync(state); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "Completing the eject of {Model} failed", state.Key); }
    }

    /// <summary>Unloads an ejected model once nothing streams on it.</summary>
    private async Task<bool> CompleteEjectAsync(ModelState state)
    {
        await state.Lifecycle.WaitAsync();
        try
        {
            ModelRuntimeEvent ejected;
            string? actorId;
            TaskCompletionSource? done = null;
            lock (sync)
            {
                if (!state.Unloading) return !state.Loaded;
                if (state.Streaming > 0) return false;
                if (!state.Loaded)
                {
                    // Nothing is loaded (a load failed meanwhile): the eject is done.
                    state.Unloading = false;
                    state.EjectForced = false;
                    done = state.UnloadDone;
                    state.UnloadDone = null;
                    DispatchLocked();
                }
                ejected = new ModelRuntimeEvent
                {
                    At = time.GetUtcNow(), Kind = state.EjectForced ? ModelRuntimeEventKinds.EjectedForced : ModelRuntimeEventKinds.Ejected, Actor = state.EjectActor,
                    Reason = state.EjectForced ? "ejected by an administrator (running answers stopped)" : "ejected by an administrator",
                };
                actorId = state.EjectActorId;
            }
            if (done is not null)
            {
                done.TrySetResult();
                Notify();
                return true;
            }
            await UnloadCoreAsync(state, ejected, actorId);
            return true;
        }
        finally
        {
            state.Lifecycle.Release();
        }
    }

    /// <summary>Unloads an idle model (energy saving, making room) when its lock is free and it is still idle; false otherwise.</summary>
    private async Task<bool> TryUnloadIdleAsync(ModelState state, ModelRuntimeEvent reason)
    {
        if (!state.Lifecycle.Wait(0)) return false;
        try
        {
            lock (sync)
            {
                if (!IsIdleLocked(state)) return false;
                state.Unloading = true;
                state.UnloadDone ??= NewSignal();
            }
            await UnloadCoreAsync(state, reason, null);
            return true;
        }
        finally
        {
            state.Lifecycle.Release();
        }
    }

    /// <summary>Releases the memory of all the model's instances; the caller holds its lifecycle lock and nothing streams on it.</summary>
    private async Task UnloadCoreAsync(ModelState state, ModelRuntimeEvent reason, string? actorId)
    {
        Notify();
        List<string> ids;
        lock (sync) ids = state.Instances.Select(i => i.Id).ToList();
        foreach (var id in ids)
        {
            try
            {
                await state.Resident!.UnloadInstanceAsync(state.Model, id);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogWarning(ex, "Unloading the chat model {Model} failed", LogText.OneLine(state.Key));
            }
        }
        TaskCompletionSource? done;
        TimeSpan idle;
        lock (sync)
        {
            idle = time.GetUtcNow() - state.LastUsedAt;
            state.LastUnload = reason;
            state.Loaded = false;
            state.Loading = false;
            state.Unloading = false;
            state.EjectForced = false;
            state.EjectActor = state.EjectActorId = null;
            state.LoadKey = null;
            state.LoadedDevice = null;
            state.Memory = null;
            state.LoadedAt = null;
            if (ids.Count > 1)
                foreach (var instance in state.Instances)
                    RecordInstanceLocked(instance, reason with { At = time.GetUtcNow(), InstanceId = instance.Id });
            ResetInstancesLocked(state);
            if (state.Eject.IsCancellationRequested) state.Eject = new CancellationTokenSource();
            done = state.UnloadDone;
            state.UnloadDone = null;
            RecordLocked(state, reason with { At = time.GetUtcNow() });
            DispatchLocked();
        }
        done?.TrySetResult();
        logger.LogInformation("Chat model {Model} unloaded: {Reason}", LogText.OneLine(state.Key), LogText.OneLine(reason.Reason));
        var name = state.Model.Name;
        foreach (var id in ids)
        {
            if (reason.Kind is ModelRuntimeEventKinds.UnloadedIdle or ModelRuntimeEventKinds.UnloadedSchedule)
                Publish(state, n => n.InstanceEnergySaveUnloadAsync(name, id, idle < TimeSpan.Zero ? TimeSpan.Zero : idle));
            else
            {
                var text = reason.Kind switch
                {
                    ModelRuntimeEventKinds.Ejected => "Ejected by an administrator.",
                    ModelRuntimeEventKinds.EjectedForced => "Ejected by an administrator; the running answers were stopped.",
                    ModelRuntimeEventKinds.UnloadedForRoom => "Unloaded to make room for " + (ChatModelRef.TryParse(reason.ForModel, out var other) ? other.Name : "another model") + ".",
                    _ => null,
                };
                Publish(state, n => n.InstanceUnloadedAsync(name, id, text));
                Observe(state.Placement, state, id, InstanceLifecycleKinds.Unloaded, null, text, null);
            }
        }
        await AuditAsync(reason.Actor, actorId, "chat.model-unloaded", state.Key, reason.Reason + (ids.Count > 1 ? $" ({ids.Count} instances)" : ""));
        Notify();
    }

    /// <summary>Ejects every loaded model (the chat was switched off): each waits for its running answers.</summary>
    public async Task UnloadAllAsync(string? actor = null, string? actorId = null)
    {
        List<ChatModelRef> loaded;
        lock (sync) loaded = models.Values.Where(m => m.Resident is not null && (m.Loaded || m.Loading)).Select(m => m.Model).ToList();
        foreach (var model in loaded)
        {
            try { await EjectAsync(model, force: false, actor, actorId); }
            catch (InvalidOperationException) { }
        }
        foreach (var backend in backends.Where(b => b is not IResidentModelBackend))
        {
            try { await backend.UnloadAsync(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "Unloading {Provider} failed", backend.Provider); }
        }
    }

    /// <summary>The model has a running or waiting question.</summary>
    public bool IsBusy(ChatModelRef model)
    {
        lock (sync) return models.TryGetValue(model.ToString(), out var state) && (state.Admitted > 0 || state.Streaming > 0 || state.Queue.Count > 0);
    }

    /// <summary>The model is loaded (or loading) in this process.</summary>
    public bool IsLoaded(ChatModelRef model)
    {
        lock (sync) return models.TryGetValue(model.ToString(), out var state) && (state.Loaded || state.Loading);
    }

    // ------------------------------------------------------------------ energy saving

    /// <summary>
    /// Energy saving, run periodically: unloads idle models (all their instances) after their idle timeout (per model, else the global one),
    /// and inside an open schedule window after the schedule's minimum idle time. Models that generate or have waiting questions are skipped
    /// (they are unloaded on a later run when idle); "never unload" models never. Returns the number of unloaded models.
    /// </summary>
    public async Task<int> RunMaintenanceAsync(ChatSettings current, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var local = TimeZoneInfo.ConvertTime(now, time.LocalTimeZone).DateTime;
        var due = new List<(ModelState State, ModelRuntimeEvent Reason)>();
        lock (sync)
        {
            ApplyLocked(current);
            foreach (var state in models.Values)
            {
                if (state.Resident is null || !IsIdleLocked(state)) continue;
                var idle = now - state.LastUsedAt;
                if (current.Runtime.IdleMinutes(state.Key) is { } minutes && idle >= TimeSpan.FromMinutes(minutes))
                    due.Add((state, new ModelRuntimeEvent { At = now, Kind = ModelRuntimeEventKinds.UnloadedIdle, Minutes = minutes, Reason = $"idle {minutes} min" }));
                else if (current.Runtime.SchedulesApply(state.Key) && current.Runtime.ActiveSchedule(local) is { } schedule && idle >= TimeSpan.FromMinutes(schedule.MinIdleMinutes))
                    due.Add((state, new ModelRuntimeEvent { At = now, Kind = ModelRuntimeEventKinds.UnloadedSchedule, Schedule = schedule.Label, Reason = "schedule: " + schedule.Label }));
            }
            PruneLocked(now);
        }
        var unloaded = 0;
        foreach (var (state, reason) in due)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (await TryUnloadIdleAsync(state, reason)) unloaded++;
        }
        return unloaded;
    }

    /// <summary>Forgets models that are not loaded and had no activity for <see cref="EventRetention"/>.</summary>
    private void PruneLocked(DateTimeOffset now)
    {
        foreach (var key in models.Where(m => !m.Value.Loaded && !m.Value.Loading && !m.Value.Unloading && m.Value.Admitted == 0 && m.Value.Queue.Count == 0
                                              && now - (m.Value.Events.Count > 0 ? m.Value.Events.First!.Value.At : m.Value.LastUsedAt) > EventRetention)
                     .Select(m => m.Key).ToList())
            models.Remove(key);
    }

    // ------------------------------------------------------------------ status

    /// <summary>
    /// The state of every model the model lists show (chat picker, catalog): loaded, loading or not, and its load. The parallel chats are the
    /// model's slots on all its instances (the parallel chats of one instance in the core).
    /// </summary>
    public IReadOnlyDictionary<string, ModelLoadState> ModelStates()
    {
        lock (sync)
            return models.Values.ToDictionary(m => m.Key, m => new ModelLoadState(StateOfLocked(m), m.Streaming, m.Queue.Count, CapacityLocked(m))
            {
                LoadProgress = ProgressOfLocked(m),
            }, StringComparer.Ordinal);
    }

    /// <summary>The live status: totals, energy saving, and every model that is loaded, busy or had events in the last 24 hours, with its instances.</summary>
    public ChatRuntimeStatus GetStatus(ChatSettings current)
    {
        var now = time.GetUtcNow();
        var zone = time.LocalTimeZone;
        var local = TimeZoneInfo.ConvertTime(now, zone).DateTime;
        var resident = backends.OfType<IResidentModelBackend>().FirstOrDefault();
        var memory = resident?.Memory() ?? SystemMemory.Current();
        List<Snapshot> snapshots;
        int running, queued, loaded;
        long reserved;
        lock (sync)
        {
            if (!ReferenceEquals(settings, current)) ApplyLocked(current);
            var stamp = time.GetTimestamp();
            snapshots = models.Values
                .Where(m => m.Resident is not null
                    ? m.Loaded || m.Loading || m.Unloading || m.Failed || m.Admitted > 0 || m.Queue.Count > 0 || m.Events.Count > 0 || m.Progress.Count > 0
                    : m.Admitted > 0 || m.Queue.Count > 0)
                .Select(m =>
                {
                    var progress = m.Progress.Values.Select(t => t.Snapshot()).ToList();
                    var instances = m.Instances.Select(i => new InstanceSnapshot(i.Id, InstanceStateOfLocked(m, i), i.Active, i.Weight, i.Target, i.Memory, i.LoadedAt,
                        i.Generations.Select(g => g.TokensPerSecond(stamp, time.TimestampFrequency)).OfType<double>().ToList(), i.LastTokensPerSecond, i.LastLoadMs, i.LastError,
                        i.Events.ToList(), LoadOfLocked(m, i), progress.FirstOrDefault(p => p.InstanceId == i.Id))).ToList();
                    return new Snapshot(m, StateOfLocked(m), m.Streaming, m.Queue.Count, m.MaxParallel, m.LoadedAt, m.LastUsedAt, m.Memory, m.LastTokensPerSecond,
                        m.LastLoadMs, instances.SelectMany(i => i.Speeds).ToList(), m.Unloading && m.Streaming > 0,
                        m.Loaded && m.LoadKey != LoadKey(current, m.Key, m.MaxParallel), m.LastError, m.Events.ToList(), instances, m.Loaded ? m.Placement : m.PendingPlacement,
                        ModelLoadProgress.Combine(progress), m.Loaded, m.LoadedDevice, m.LoadCancelling);
                })
                .ToList();
            running = models.Values.Sum(m => m.Streaming);
            queued = models.Values.Sum(m => m.Queue.Count);
            loaded = models.Values.Count(m => m.Resident is not null && (m.Loaded || m.Loading));
            reserved = models.Values.Where(m => m.Resident is not null && (m.Loaded || m.Loading)).Sum(m => m.Memory?.RamBytes ?? 0);
        }
        var rt = current.Runtime;
        var statuses = snapshots.Select(s =>
        {
            var key = s.Model.Key;
            var placement = s.Model.Resident is { } r && s.State is ModelRuntimeStates.Ready or ModelRuntimeStates.Generating or ModelRuntimeStates.Unloading ? SafePlacement(r, s.Model.Model) : null;
            var estimate = s.Memory ?? (s.Model.Resident is { } e ? SafeEstimate(e, s.Model.Model, current, s.MaxParallel) : null);
            var idleMinutes = s.Model.Resident is null ? null : rt.IdleMinutes(key);
            var idle = s.State == ModelRuntimeStates.Ready && s.Queued == 0;
            var own = rt.For(key);
            var totalWeight = Math.Max(0.001, s.Instances.Sum(i => i.Weight));
            var rows = PluginRows(s);
            var instances = s.Instances.Select(i => new ModelInstanceStatus
            {
                Id = i.Id, State = i.State, Running = i.Running, MaxParallel = s.MaxParallel, QueueShare = Math.Round(i.Weight / totalWeight, 3), Target = i.Target.Describe(),
                Placement = s.Model.Resident is { } ir && i.State is ModelRuntimeStates.Ready or ModelRuntimeStates.Generating or ModelRuntimeStates.Unloading
                    ? i.Id == ModelInstances.Default && placement is not null ? placement : SafeInstancePlacement(ir, s.Model.Model, i.Id)
                    : null,
                Memory = i.Memory, LoadedAt = i.LoadedAt, TokensPerSecondNow = i.Speeds.Count > 0 ? Math.Round(i.Speeds.Sum(), 1) : null,
                LastTokensPerSecond = i.LastTokensPerSecond, LastLoadMs = i.LastLoadMs, LastError = i.LastError, Events = i.Events, LoadProgress = i.Progress,
                PluginRows = rows.Where(row => row.InstanceId == i.Id).Select(row => new PlacementStatusItem(row.Label, row.Value)).ToList(),
            }).ToList();
            return new ModelRuntimeStatus
            {
                Ref = key, Provider = s.Model.Model.Provider, Resident = s.Model.Resident is not null, State = s.State, Running = s.Running, Queued = s.Queued,
                MaxParallel = s.MaxParallel, LoadedAt = s.LoadedAt, LastUsedAt = s.LastUsedAt,
                UptimeSeconds = s.LoadedAt is { } at ? Math.Max(0, (now - at).TotalSeconds) : null,
                IdleSeconds = idle ? Math.Max(0, (now - s.LastUsedAt).TotalSeconds) : null,
                TokensPerSecondNow = s.Speeds.Count > 0 ? Math.Round(s.Speeds.Sum(), 1) : null, LastTokensPerSecond = s.LastTokensPerSecond, LastLoadMs = s.LastLoadMs,
                Placement = placement, Memory = estimate, AutoLoad = rt.AutoLoadAllowed(key), NeverUnload = own.NeverUnload,
                IgnoresSchedules = !rt.SchedulesApply(key), IdleUnloadMinutes = idleMinutes,
                OwnParallelChats = own.MaxParallelChats is not null, OwnIdleUnload = own.IdleUnloadMinutes is not null,
                UnloadAt = idle && idleMinutes is { } m ? s.LastUsedAt + TimeSpan.FromMinutes(m) : null,
                EjectPending = s.EjectPending, LoadCancelling = s.LoadCancelling, ReloadPending = s.ReloadPending, IsDefault = string.Equals(current.DefaultModel, key, StringComparison.Ordinal),
                LastError = s.State == ModelRuntimeStates.Failed ? s.LastError : null,
                LoadProgress = s.Progress,
                Events = s.Events,
                DevicePin = own.Device, DevicePinName = own.DeviceName, PinNotice = s.Placement?.PinNotice,
                DevicePending = s.Loaded && !string.Equals(s.LoadedDevice, own.Device, StringComparison.Ordinal), LoadedDevicePin = s.Loaded ? s.LoadedDevice : null,
                PlacementStrategy = s.Placement?.StrategyId ?? own.PlacementStrategy, PlacementStrategyName = s.Placement?.StrategyName,
                PlacementFallback = s.Placement?.Fallback, PlacementNote = s.Placement?.Note, Instances = instances,
                PluginRows = rows.Where(row => row.InstanceId is null).Select(row => new PlacementStatusItem(row.Label, row.Value)).ToList(),
            };
        })
            .OrderBy(s => s.State switch
            {
                ModelRuntimeStates.Generating => 0, ModelRuntimeStates.Ready => 1, ModelRuntimeStates.Loading => 2, ModelRuntimeStates.Unloading => 3,
                ModelRuntimeStates.Failed => 4, ModelRuntimeStates.External => 5, _ => 6,
            })
            .ThenBy(s => s.Ref, StringComparer.Ordinal)
            .ToList();
        var active = rt.ActiveSchedule(local);
        var next = rt.NextSchedule(local);
        return new ChatRuntimeStatus
        {
            GeneratedAt = now, TimeZoneId = zone.Id, TimeZoneName = zone.IsDaylightSavingTime(local) ? zone.DaylightName : zone.StandardName,
            UtcOffsetMinutes = (int)zone.GetUtcOffset(now).TotalMinutes, Running = running, Queued = queued, MaxConcurrent = Math.Max(1, current.MaxConcurrentGenerations),
            MaxQueue = current.MaxQueueLength, LoadedModels = loaded, MaxLoadedModels = rt.MaxLoadedModels, MemoryTotalBytes = memory.TotalBytes,
            MemoryBudgetBytes = Budget(memory, current), MemoryReservedBytes = reserved, ContextLength = current.ContextLength, AutoLoad = rt.AutoLoad,
            UnloadIdleForRoom = rt.UnloadIdleForRoom,
            EnergySaving = rt.EnergySaving, IdleUnloadMinutes = rt.IdleUnloadMinutes,
            Schedules = rt.EnergySaving ? rt.Schedules.Where(s => s.Enabled && s.IsValid).Select(s => s.Label).ToList() : [],
            ActiveSchedule = active?.Label, ActiveScheduleEndsAt = active?.EndOf(local) is { } end ? ToOffset(end, zone) : null,
            NextSchedule = next?.Schedule.Label, NextScheduleAt = next is { } n ? ToOffset(n.Start, zone) : null,
            Models = statuses,
        };
    }

    /// <summary>The status rows of the model's placement plugin (time-bound and exception-guarded; at most <see cref="ModelPlacementApi.MaxStatusRows"/>).</summary>
    private IReadOnlyList<PlacementStatusRow> PluginRows(Snapshot snapshot)
    {
        if (snapshot.Placement?.StatusProvider is not { } provider || snapshot.State is not (ModelRuntimeStates.Ready or ModelRuntimeStates.Generating)) return [];
        var request = new PlacementStatusRequest(snapshot.Model.Key, snapshot.Instances.Select(i => i.Load).ToList(), snapshot.Placement.Settings);
        try
        {
            if (!PlacementPluginCall<IReadOnlyList<PlacementStatusRow>>.TryRun(() => provider.DescribeStatus(request), out var rows)) return [];
            return (rows ?? []).Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Label)).Take(ModelPlacementApi.MaxStatusRows)
                .Select(r => r with { Label = Clip(r.Label, 60), Value = Clip(r.Value, 200) }).ToList();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The status rows of the placement plugin of {Model} failed", snapshot.Model.Key);
            return [];
        }
    }

    private static string Clip(string? text, int max)
    {
        var line = (text ?? "").ReplaceLineEndings(" ").Trim();
        return line.Length <= max ? line : line[..(max - 1)] + "…";
    }

    /// <summary>The estimated memory of a model with its parallel chats under the settings (null: unknown or not a local model).</summary>
    public ModelMemoryEstimate? EstimateMemory(ChatModelRef model, ChatSettings current, int? slots = null) =>
        FindBackend(model.Provider) is IResidentModelBackend resident ? SafeEstimate(resident, model, current, slots ?? current.Runtime.ParallelChats(model.ToString())) : null;

    private ModelMemoryEstimate? SafeEstimate(IResidentModelBackend backend, ChatModelRef model, ChatSettings current, int slots)
    {
        try { return backend.EstimateMemory(model, current, slots); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Estimating the memory of {Model} failed", model); return null; }
    }

    private ModelPlacement? SafePlacement(IResidentModelBackend backend, ChatModelRef model)
    {
        try { return backend.Placement(model); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Reading the placement of {Model} failed", model); return null; }
    }

    private ModelPlacement? SafeInstancePlacement(IResidentModelBackend backend, ChatModelRef model, string instance)
    {
        try { return backend.InstancePlacement(model, instance) is { } placement ? placement with { InstanceId = instance } : null; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Reading the placement of {Model} instance {Instance} failed", model, instance); return null; }
    }

    private static DateTimeOffset ToOffset(DateTime local, TimeZoneInfo zone) => new(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone.GetUtcOffset(local));

    private static string StateOfLocked(ModelState model)
    {
        if (model.Resident is null) return model.Streaming > 0 ? ModelRuntimeStates.Generating : ModelRuntimeStates.External;
        if (model.Unloading) return ModelRuntimeStates.Unloading;
        if (model.Loading) return ModelRuntimeStates.Loading;
        if (model.Loaded) return model.Streaming > 0 ? ModelRuntimeStates.Generating : ModelRuntimeStates.Ready;
        return model.Failed ? ModelRuntimeStates.Failed : ModelRuntimeStates.NotLoaded;
    }

    private static string InstanceStateOfLocked(ModelState model, InstanceState instance)
    {
        if (model.Resident is null) return instance.Active > 0 ? ModelRuntimeStates.Generating : ModelRuntimeStates.External;
        if (model.Unloading) return ModelRuntimeStates.Unloading;
        if (instance.Loaded) return instance.Active > 0 ? ModelRuntimeStates.Generating : ModelRuntimeStates.Ready;
        if (model.Loading) return ModelRuntimeStates.Loading;
        return instance.LastError is not null || model.Failed ? ModelRuntimeStates.Failed : ModelRuntimeStates.NotLoaded;
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>The model's event: the latest in memory (the cards), and every one queued for the database (the full history; never blocks).</summary>
    private void RecordLocked(ModelState state, ModelRuntimeEvent entry)
    {
        state.Events.AddFirst(entry);
        while (state.Events.Count > MaxEventsPerModel) state.Events.RemoveLast();
        try { events?.Record(state.Key, entry); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Queueing the event of {Model} for the database failed", LogText.OneLine(state.Key)); }
    }

    private static void RecordInstanceLocked(InstanceState instance, ModelRuntimeEvent entry)
    {
        instance.Events.AddFirst(entry);
        while (instance.Events.Count > MaxEventsPerModel) instance.Events.RemoveLast();
    }

    private void Notify()
    {
        try { Changed?.Invoke(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "A runtime change handler failed"); }
    }

    private async Task AuditAsync(string? actor, string? actorId, string action, string model, string? details)
    {
        if (scopes is null) return;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
                await audit.WriteAsync(new AuditEvent
                {
                    Actor = actor ?? "system", ActorId = actorId, Action = action, Target = "chat-model:" + model,
                    Details = details is { Length: > 1900 } ? details[..1900] + "..." : details,
                }, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Writing the audit entry {Action} for {Model} failed", action, LogText.OneLine(model));
        }
    }

    /// <summary>Counts a feature use for the usage statistics (never fails the runtime).</summary>
    private void CountUsage(string key)
    {
        if (scopes is null) return;
        try
        {
            using var scope = scopes.CreateScope();
            scope.ServiceProvider.GetService<ContextIndex.Core.Usage.FeatureUsageCounters>()?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, key);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Counting {Key} failed", key); }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// Hands an AI model notification to <see cref="IAiModelNotifications"/> in the background: a slow or failing notification never delays
    /// or fails a load, an unload or an answer (failures are logged). Only resident models (memory of this server) notify.
    /// </summary>
    /// <summary>
    /// Reports an instance event to the placement strategy's <see cref="IInstanceLifecycleObserver"/> (plugin API 1.3) in the background, under
    /// the plugin call time limit; failures are logged and ignored.
    /// </summary>
    private void Observe(ResolvedPlacement? placement, ModelState state, string instanceId, string kind, string? device, string? detail, double? tokensPerSecond)
    {
        if (placement?.Observer is not { } observer) return;
        var lifecycleEvent = new InstanceLifecycleEvent(state.Key, instanceId, kind, device, detail, tokensPerSecond, time.GetUtcNow());
        _ = Task.Run(async () =>
        {
            try { await PlacementPluginCall<bool>.TryRunAsync(() => { observer.OnInstanceEvent(lifecycleEvent); return true; }); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogWarning(ex, "The placement plugin's instance observer failed for {Model}", LogText.OneLine(state.Key));
            }
        });
    }

    private void Publish(ModelState state, Func<IAiModelNotifications, Task> send)
    {
        if (notifications is null || state.Resident is null) return;
        var target = notifications;
        _ = Task.Run(async () =>
        {
            try { await send(target); }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                logger.LogWarning(ex, "The AI model notification for {Model} failed", LogText.OneLine(state.Key));
            }
        });
    }

    /// <summary>"GPU NVIDIA RTX 4060" (with the layers when partly offloaded), "GPU split A + B" or "CPU": the device in a notification.</summary>
    internal static string DeviceOf(ModelPlacement placement) =>
        !placement.UsesGpu ? "CPU"
        : placement.Split.Count > 1 ? "GPU split " + string.Join(" + ", placement.Split.Select(s => s.DeviceName))
        : "GPU " + (placement.DeviceName ?? "") + (placement.TotalLayers > 0 && placement.LayersOffloaded < placement.TotalLayers
            ? string.Create(CultureInfo.InvariantCulture, $" ({placement.LayersOffloaded}/{placement.TotalLayers} layers)") : "");

    /// <summary>A reason for a notification: one line, without file system paths (they may name the user's folders).</summary>
    public static string UserSafe(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "Unknown reason.";
        var line = text.ReplaceLineEndings(" ").Trim();
        try { line = FileSystemPath().Replace(line, "[path]"); }
        catch (RegexMatchTimeoutException) { return "See the server log."; }
        return line.Length <= 300 ? line : line[..299] + "…";
    }

    /// <summary>Absolute Windows, UNC and Unix paths with at least one folder (<c>C:\models\x.gguf</c>, <c>/home/a/m.gguf</c>).</summary>
    [GeneratedRegex(@"(?:\b[A-Za-z]:[\\/]|\\\\|(?<![\w.:/])/)(?:[^\s\\/:*?""<>|']+[\\/])+[^\s\\/:*?""<>|']*", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex FileSystemPath();

    /// <summary>"GPU NVIDIA RTX 5080, 37/37 layers, 2 parallel", "GPU split A 60 % + B 40 %, 37/37 layers, 1 parallel" or "CPU (no-device), 1 parallel".</summary>
    public static string Describe(ModelPlacement placement) =>
        (placement.UsesGpu
            ? placement.Split.Count > 1
                ? "GPU split " + string.Join(" + ", placement.Split.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.DeviceName} {s.Ratio * 100:0} %"))) +
                  $", {placement.LayersOffloaded}/{placement.TotalLayers} layers"
                : $"GPU {placement.DeviceName}, {placement.LayersOffloaded}/{placement.TotalLayers} layers"
            : "CPU" + (placement.Reason is { } reason ? $" ({reason})" : "")) + $", {placement.Slots} parallel";

    private static string Gb(long bytes) => (bytes / 1024.0 / 1024 / 1024).ToString("0.0", CultureInfo.InvariantCulture) + " GB";

    private sealed record Snapshot(ModelState Model, string State, int Running, int Queued, int MaxParallel, DateTimeOffset? LoadedAt, DateTimeOffset LastUsedAt,
        ModelMemoryEstimate? Memory, double? LastTokensPerSecond, int? LastLoadMs, List<double> Speeds, bool EjectPending, bool ReloadPending, string? LastError,
        List<ModelRuntimeEvent> Events, List<InstanceSnapshot> Instances, ResolvedPlacement? Placement, ModelLoadProgress? Progress, bool Loaded, string? LoadedDevice,
        bool LoadCancelling);

    private sealed record InstanceSnapshot(string Id, string State, int Running, double Weight, InstanceTarget Target, ModelMemoryEstimate? Memory, DateTimeOffset? LoadedAt,
        List<double> Speeds, double? LastTokensPerSecond, int? LastLoadMs, string? LastError, List<ModelRuntimeEvent> Events, InstanceLoad Load, ModelLoadProgress? Progress);

    /// <summary>A question waiting for a slot.</summary>
    private sealed class Waiter(long sequence, ModelState state)
    {
        public long Sequence { get; } = sequence;
        public ModelState State { get; } = state;
        public LinkedListNode<Waiter>? Node { get; set; }
        public TaskCompletionSource Completion { get; } = NewSignal();
        /// <summary>Completed when the question moved up in the queue (replaced under the runtime's lock once observed).</summary>
        public TaskCompletionSource Moved { get; set; } = NewSignal();
    }

    /// <summary>A streaming generation (for the tokens per second now).</summary>
    private sealed class ActiveGeneration(long started)
    {
        private long firstToken;
        private int tokens;
        public long Started { get; } = started;

        public void Token(long timestamp)
        {
            if (Interlocked.Increment(ref tokens) == 1) Interlocked.Exchange(ref firstToken, timestamp);
        }

        /// <summary>Tokens per second after the first token (the first one includes the prompt); null before the second token.</summary>
        public double? TokensPerSecond(long now, long frequency)
        {
            var count = Volatile.Read(ref tokens);
            var first = Interlocked.Read(ref firstToken);
            if (count < 2 || first == 0 || now <= first) return null;
            return Math.Round((count - 1) / ((now - first) / (double)frequency), 1);
        }
    }

    /// <summary>One instance of a model: its target, generations, memory and events (guarded by the runtime's lock).</summary>
    private sealed class InstanceState(string id)
    {
        public string Id { get; } = id;
        public InstanceTarget Target { get; set; } = InstanceTarget.Automatic;
        public double Weight { get; set; } = 1;
        /// <summary>Generations streaming on this instance.</summary>
        public int Active { get; set; }
        public List<ActiveGeneration> Generations { get; } = [];
        public bool Loaded { get; set; }
        public ModelMemoryEstimate? Memory { get; set; }
        public DateTimeOffset? LoadedAt { get; set; }
        public int? LastLoadMs { get; set; }
        public double? LastTokensPerSecond { get; set; }
        public string? LastError { get; set; }
        /// <summary>Where the instance runs, as the backend reported it at load.</summary>
        public ModelPlacement? AtLoad { get; set; }
        public LinkedList<ModelRuntimeEvent> Events { get; } = new();
    }

    /// <summary>One model's state. Counters and flags are guarded by the runtime's lock; <see cref="Lifecycle"/> serializes its loads and unloads.</summary>
    private sealed class ModelState(string key, ChatModelRef model, IChatBackend backend)
    {
        public string Key { get; } = key;
        public ChatModelRef Model { get; } = model;
        public IChatBackend Backend { get; } = backend;
        public IResidentModelBackend? Resident { get; } = backend as IResidentModelBackend;
        public SemaphoreSlim Lifecycle { get; } = new(1, 1);
        public LinkedList<Waiter> Queue { get; } = new();
        public LinkedList<ModelRuntimeEvent> Events { get; } = new();
        /// <summary>The instances (always at least the default one; several when a placement plugin planned replicas and they are loaded).</summary>
        public List<InstanceState> Instances { get; } = [new InstanceState(ModelInstances.Default)];
        /// <summary>The placement of the loaded instances (null before the first load).</summary>
        public ResolvedPlacement? Placement { get; set; }
        /// <summary>The placement of the load in progress or the last attempt (shows fallbacks before a load succeeds).</summary>
        public ResolvedPlacement? PendingPlacement { get; set; }
        /// <summary>Questions holding a slot (loading the model or streaming).</summary>
        public int Admitted { get; set; }
        /// <summary>Questions streaming (inside the backend, all instances): the model is never unloaded while this is above zero.</summary>
        public int Streaming { get; set; }
        /// <summary>Parallel chats per instance.</summary>
        public int MaxParallel { get; set; } = 1;
        public bool Loaded { get; set; }
        public bool Loading { get; set; }
        /// <summary>An eject or an idle unload is pending or running: no new question starts on the model.</summary>
        public bool Unloading { get; set; }
        public bool Failed { get; set; }
        public bool EjectForced { get; set; }
        public string? EjectActor { get; set; }
        public string? EjectActorId { get; set; }
        public TaskCompletionSource? UnloadDone { get; set; }
        public CancellationTokenSource Eject { get; set; } = new();
        /// <summary>The cancellation of the load in progress (null when it is not loading; <see cref="CancelLoadAsync"/>).</summary>
        public CancellationTokenSource? LoadCancel { get; set; }
        /// <summary>Completed when the load in progress has ended (with <see cref="LoadCancel"/>).</summary>
        public TaskCompletionSource? LoadEnded { get; set; }
        /// <summary>An administrator cancelled the load in progress; it is stopping.</summary>
        public bool LoadCancelling { get; set; }
        public string? CancelActor { get; set; }
        public string? CancelActorId { get; set; }
        /// <summary>When the cancel was asked for (a <see cref="TimeProvider"/> timestamp) and the progress at that moment.</summary>
        public long CancelRequestedAt { get; set; }
        public ModelLoadProgress? CancelAt { get; set; }
        /// <summary>Counts the cancelled loads: a question that arrived before a cancel does not load the model again.</summary>
        public int CancelEpoch { get; set; }
        public string? LoadKey { get; set; }
        /// <summary>The model's device setting (<see cref="ModelRuntimeOverride.Device"/>) when it was loaded.</summary>
        public string? LoadedDevice { get; set; }
        public int Slots { get; set; }
        public DateTimeOffset? LoadedAt { get; set; }
        public DateTimeOffset LastUsedAt { get; set; }
        /// <summary>The memory of all instances together.</summary>
        public ModelMemoryEstimate? Memory { get; set; }
        public int? LastLoadMs { get; set; }
        public double? LastTokensPerSecond { get; set; }
        public string? LastError { get; set; }
        /// <summary>Why the model was unloaded last (energy saving, an eject, making room); null before the first unload.</summary>
        public ModelRuntimeEvent? LastUnload { get; set; }
        /// <summary>The progress of the load in progress per instance id (empty when it is not loading).</summary>
        public Dictionary<string, ModelLoadTracker> Progress { get; } = new(StringComparer.Ordinal);
        /// <summary>Completed (and replaced) whenever the load's progress moved.</summary>
        public TaskCompletionSource ProgressSignal { get; set; } = NewSignal();
    }
}
