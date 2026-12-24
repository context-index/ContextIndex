// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Resources;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>
/// The built-in local provider (<c>local:&lt;model id&gt;</c>): GGUF models from the models folder, run by llama.cpp on a Vulkan GPU when one is
/// usable (<see cref="ChatSettings.GpuAcceleration"/>: the layers that fit into its free memory, the rest on the CPU) and on the CPU otherwise.
/// Auto never makes things worse than the CPU path: every GPU problem — no driver, no device, the Vulkan build not loadable, a failing load or
/// self-test, a GPU slower than the CPU, a device lost during an answer — falls back to the CPU with the reason in the status and the log.
/// <para>
/// Several models can be held at once (<see cref="IResidentModelBackend"/>; the shared runtime decides which, and when they are unloaded). The
/// weights of a model are loaded once; every generation creates its own short-lived context (its own key/value cache), so a model serves
/// several chats in parallel. Loads are serialized (each GPU plan sees the video memory the previous loads took, and keeps the cache of the
/// other models' parallel chats free); generations of different models never wait for each other. Until the first generation neither the
/// LLamaSharp assembly nor the native library is loaded; the GPU is probed only for a load or an administrator's status view of an enabled chat.
/// </para>
/// </summary>
public sealed class LlamaCppChatBackend : IChatBackend, IAcceleratedBackend, IResidentModelBackend, IDisposable
{
    public const string ProviderName = "local";
    /// <summary>The self-test: a fixed prompt, a short greedy answer, measured on the GPU and on the CPU.</summary>
    private const string SelfTestQuestion = "List the planets of the solar system in order, separated by commas.";
    private const int SelfTestTokens = 32;
    /// <summary>
    /// The unmeasured warm-up answer on the GPU before the measurement: the first generation on a device includes one-time work (CUDA compiles
    /// its kernels from PTX on first use when the build has no native code for the GPU, Vulkan compiles its pipelines), never the GPU's speed.
    /// </summary>
    private const int WarmUpTokens = 8;
    private readonly IChatModelStore store;
    private readonly ChatOptions options;
    private readonly ILogger<LlamaCppChatBackend> logger;
    private readonly ILlamaRuntime runtime;
    private readonly IGpuProbe probe;
    private readonly GpuInitGuard guard;
    private readonly GpuSelfTestStore selfTests;
    /// <summary>Serializes loads, reloads and unloads (never held while generating).</summary>
    private readonly SemaphoreSlim loadLock = new(1, 1);
    /// <summary>Guards <see cref="loaded"/>, <see cref="Entry.Active"/> and <see cref="primary"/>.</summary>
    private readonly Lock entries = new();
    private readonly Dictionary<string, Entry> loaded = new(StringComparer.Ordinal);
    /// <summary>The model loaded last (<see cref="GetStatus"/> and the status of the GPU).</summary>
    private Entry? primary;
    private long loadSequence;
    private string? lastError;
    private double? lastTokensPerSecond;
    private int? lastLoadMs;
    private int? contextLength;
    private int? threads;
    /// <summary>A GPU failure during an answer: the CPU is used until an administrator retries.</summary>
    private (string Reason, string Detail)? gpuFailure;
    /// <summary>The native runtime was initialized asking for the Vulkan build (a CPU build then means the Vulkan build failed to load).</summary>
    private bool vulkanRequested;

    /// <summary>The clock of the GPU self-test's speed measurement (the system clock; tests pass one that the fake native layer advances per token).</summary>
    private readonly TimeProvider time;

    public LlamaCppChatBackend(IChatModelStore store, ChatOptions options, ILogger<LlamaCppChatBackend> logger, ILlamaRuntime runtime, IGpuProbe probe,
        TimeProvider? time = null)
    {
        this.store = store;
        this.options = options;
        this.logger = logger;
        this.runtime = runtime;
        this.probe = probe;
        this.time = time ?? TimeProvider.System;
        guard = new GpuInitGuard(store.ModelsDirectory);
        selfTests = new GpuSelfTestStore(store.ModelsDirectory);
    }

    public string Provider => ProviderName;

    /// <summary>True once this instance initialized the native runtime (tests assert that startup and status calls never do).</summary>
    public bool NativeRuntimeTouched { get; private set; }

    /// <summary>The system memory for the integrated-GPU cap, the memory budget and the memory check before a load (replaceable in tests).</summary>
    public Func<SystemMemory> SystemMemoryProvider { get; set; } = SystemMemory.Current;

    /// <summary>
    /// Total memory available to the process (physical memory or the container limit), read from <see cref="SystemMemoryProvider"/> so that
    /// the check before a load and the placement planner see the same machine.
    /// </summary>
    public long AvailableMemoryBytes => SystemMemoryProvider().TotalBytes;

    public SystemMemory Memory() => SystemMemoryProvider();

    public Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken)
    {
        IReadOnlyList<ChatModelOption> models = store.List().Select(m => new ChatModelOption
        {
            Ref = m.Ref, DisplayName = m.DisplayName, Provider = ProviderName, Available = true,
            ContextLength = Catalog(m)?.ContextLength, ResourceWarning = ResourceWarning(m, settings),
            Reasoning = CapabilitiesOf(m).Reasoning, ReasoningSwitch = CapabilitiesOf(m).ReasoningSwitch, Tools = CapabilitiesOf(m).Tools,
            // Images reach a local model only through its multimodal projector file (mmproj) next to the model file.
            Vision = m.Vision, VisionSource = m.VisionSource,
            Message = m.Source == ChatModelSources.Manual && !m.Verified ? "Installed manually and not verified." : null,
        }).ToList();
        return Task.FromResult(models);
    }

    public Task<ModelAvailability> CheckAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken)
    {
        var installed = store.Find(model.Name);
        if (installed is null) return Task.FromResult(new ModelAvailability(false, ServiceMessages.Format(ServiceMessages.ChatModelNotInstalled, model)));
        var estimate = Estimate(installed, settings.ContextLength);
        if (estimate > AvailableMemoryBytes)
            return Task.FromResult(new ModelAvailability(false,
                $"It needs about {Gb(estimate)} of memory with a context of {settings.ContextLength} tokens, but only {Gb(AvailableMemoryBytes)} are available. " +
                "Choose a smaller model or a shorter context length."));
        return Task.FromResult(ModelAvailability.Yes);
    }

    public ChatModelCapabilities Capabilities(ChatModelRef model) =>
        store.Find(model.Name) is { } installed ? CapabilitiesOf(installed) : ChatModelCapabilities.FromName(model.Name);

    /// <summary>Catalog models declare their capabilities; downloaded and manual models are recognized by repository and file name.</summary>
    private ChatModelCapabilities CapabilitiesOf(InstalledChatModel model) =>
        Catalog(model)?.Capabilities ?? ChatModelCapabilities.FromName($"{model.Repository} {model.FileName} {model.DisplayName}");

    public bool AcceptsImages => true;

    /// <summary>llama.cpp's default media marker (<c>mtmd_default_marker</c>): one per image, where the projector puts the image's tokens.</summary>
    internal const string ImageMarker = "<__media__>";

    /// <summary>The messages with a marker before the text of each message that carries images. With images, a marker typed or quoted in a text
    /// (untrusted) is removed: it would stand for an image that does not exist.</summary>
    internal static IReadOnlyList<ChatPromptMessage> WithImageMarkers(IReadOnlyList<ChatPromptMessage> messages) =>
        messages.All(m => m.Images is not { Count: > 0 }) ? messages
            : [.. messages.Select(m => m with
            {
                Content = string.Concat(Enumerable.Repeat(ImageMarker, m.Images?.Count ?? 0)) + m.Content.Replace(ImageMarker, "", StringComparison.Ordinal),
            })];

    public int CountTokens(ChatModelRef model, string text)
    {
        Entry? entry;
        lock (entries) loaded.TryGetValue(model.Name, out entry);
        if (entry is not null)
        {
            try { return entry.Session.CountTokens(text); }
            catch (ObjectDisposedException) { }
        }
        return TokenEstimator.Estimate(text);
    }

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var model = store.Find(request.Model.Name)
                    ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelNotInstalled, request.Model));
        var entry = await AcquireAsync(model, request.Settings, null, stats, cancellationToken, request.InstanceId);
        var stopwatch = Stopwatch.StartNew();
        long firstToken = 0;
        try
        {
            var current = entry.Session;
            var messages = WithImageMarkers(request.Messages);
            var projector = model.ProjectorFileName is { } file ? Path.Join(Path.GetDirectoryName(model.FilePath), file) : null;
            var prompt = current.ApplyTemplate(messages);
            for (var attempt = 0; ; attempt++)
            {
                var gpu = entry.Plan?.UsesGpu == true;
                // The Chat CPU limit caps the generation threads (also an explicitly configured count).
                var threadCount = ResourceLimits.CpuThreads(ResourceFeature.Chat, request.Settings.Threads > 0 ? request.Settings.Threads : SharedThreads(entry), model.Ref);
                threads = threadCount;
                contextLength = request.Settings.ContextLength;
                stats.Accelerator = GpuNames.Accelerator(gpu ? entry.Acceleration!.Backend : GpuBackends.Cpu, entry.DeviceName);
                var tokens = current.GenerateAsync(prompt, new LlamaGenerateOptions(request.Settings.ContextLength, threadCount, gpu, projector), request, stats, cancellationToken)
                    .GetAsyncEnumerator(cancellationToken);
                var retryOnCpu = false;
                // The Chat GPU limit: every token (the first one includes the prompt) is recorded as GPU work of the device, and the next one waits
                // until the device's busy share is within the limit (GpuBudget).
                var device = gpu && entry.Plan?.Device is { } planned ? new GpuDeviceRef(planned.Luid, planned.PciAddress, planned.Uuid, planned.Name) : null;
                var gpuLimit = device is null ? ResourceLimits.MaxPercent : ResourceLimits.GpuPercent(ResourceFeature.Chat, device, model.Ref);
                // A driver that takes the process down while generating leaves the marker: the next start uses the CPU.
                if (gpu) guard.Begin("generate");
                try
                {
                    while (true)
                    {
                        try
                        {
                            if (device is not null) await GpuBudget.Shared.WaitAsync(device, gpuLimit, ResourceFeature.Chat, cancellationToken);
                            using var busy = device is null ? default : GpuBudget.Shared.Busy(device, ResourceFeature.Chat);
                            if (!await tokens.MoveNextAsync()) break;
                        }
                        // Not a ChatModelUnavailableException: an image the model cannot read is not a GPU failure.
                        catch (Exception ex) when (gpu && ex is not (OperationCanceledException or ChatModelUnavailableException))
                        {
                            var detail = ex.GetBaseException().Message;
                            if (firstToken == 0 && attempt == 0)
                            {
                                // Nothing was shown yet (e.g. no video memory for the cache): answer on the CPU right away.
                                logger.LogWarning(ex, "Generating on the GPU failed before the first token; continuing on the CPU");
                                retryOnCpu = true;
                                break;
                            }
                            // Part of the answer is shown: end it with a clear message; the next answer runs on the CPU.
                            logger.LogError(ex, "The GPU failed during an answer; the next answers run on the CPU until the GPU is retried");
                            gpuFailure = (GpuFallbackReasons.DeviceLost, detail);
                            entry.SettingsKey = null;
                            lastError = detail;
                            throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
                                $"the GPU failed during this answer ({detail}); the next answer runs on the CPU"));
                        }
                        if (firstToken == 0)
                        {
                            firstToken = stopwatch.ElapsedMilliseconds;
                            MeasureVideoMemory(entry);
                        }
                        yield return tokens.Current;
                    }
                }
                finally
                {
                    if (gpu) guard.Complete();
                    await tokens.DisposeAsync();
                }
                if (!retryOnCpu) break;
                stats.PromptTokens = 0;
                stats.CompletionTokens = 0;
                current = await FallBackToCpuAsync(entry, model, request.Settings, GpuFallbackReasons.LoadFailed, "Generating on the GPU failed before the first token.", cancellationToken);
                prompt = current.ApplyTemplate(messages);
            }
            var generationMs = stopwatch.ElapsedMilliseconds - firstToken;
            if (stats.CompletionTokens > 1 && generationMs > 0)
                entry.LastTokensPerSecond = lastTokensPerSecond = Math.Round((stats.CompletionTokens - 1) * 1000.0 / generationMs, 1);
            if (gpuFailure is null) lastError = null;
        }
        finally
        {
            Release(entry);
        }
    }

    /// <summary>
    /// Automatic threads shared by the generations that compute on the CPU now (parallel chats and other models): every generation started
    /// gets the physical cores divided by the CPU generations running, so parallel answers do not oversubscribe the cores. With the whole model
    /// on the GPU the CPU only feeds it (<see cref="GpuPlanner.GpuThreads"/>).
    /// </summary>
    private int SharedThreads(Entry entry)
    {
        var planned = entry.Plan?.Threads ?? DefaultThreads();
        if (entry.Plan is { UsesGpu: true, AllLayers: true }) return planned;
        int busy;
        lock (entries) busy = loaded.Values.Where(e => e.Plan is not { UsesGpu: true, AllLayers: true }).Sum(e => e.Active);
        return Math.Max(1, planned / Math.Max(1, busy));
    }

    /// <summary>The model's settings that need a new load when they change (backend, device, layers, context: what fits on the GPU).</summary>
    private static string LoadKey(ChatSettings settings) => $"{settings.GpuAcceleration}|{settings.GpuDevice}|{settings.GpuLayers}|{settings.ContextLength}";

    private void Release(Entry entry)
    {
        lock (entries)
        {
            entry.Active--;
            entry.LastUsed = DateTimeOffset.UtcNow;
        }
    }

    /// <summary>
    /// The loaded model for a generation (counted as active), loading it when needed: a model loaded with other settings or parallel chats
    /// (<paramref name="slots"/>; null keeps the loaded value) is loaded again only when none of its generations runs.
    /// </summary>
    /// <remarks>
    /// <paramref name="instanceId"/>: the instance (replica) of the model; <paramref name="target"/>: where to load it (null keeps the loaded
    /// target, else automatic).
    /// </remarks>
    private async Task<Entry> AcquireAsync(InstalledChatModel model, ChatSettings settings, int? slots, GenerationStats stats, CancellationToken cancellationToken,
        string instanceId = ModelInstances.Default, InstanceTarget? target = null, IModelLoadProgress? progress = null)
    {
        var key = LoadKey(settings);
        var id = EntryKey(model.Id, instanceId);
        bool Usable(Entry e) => e.Session.Path == model.FilePath
                                && (e.Active > 0 || (e.SettingsKey == key && (model.ProjectorFileName is null || e.Session.ReadsImages) && (slots is null || slots == e.Slots) && (target is null || target.Key == e.TargetKey)));
        lock (entries)
        {
            if (loaded.TryGetValue(id, out var fast) && Usable(fast))
            {
                fast.Active++;
                return fast;
            }
        }
        // Loads run one at a time: a load that waits for another model's says so.
        if (progress is not null && loadLock.CurrentCount == 0) progress.Phase(ModelLoadPhases.Queued);
        await loadLock.WaitAsync(cancellationToken);
        try
        {
            Entry? existing;
            lock (entries)
            {
                if (loaded.TryGetValue(id, out existing) && Usable(existing))
                {
                    existing.Active++;
                    return existing;
                }
                if (existing is not null) RemoveLocked(existing);
            }
            progress?.Phase(ModelLoadPhases.Reading);
            existing?.Session.Dispose();
            var count = Math.Max(1, slots ?? existing?.Slots ?? 1);
            var estimate = EstimateBytes(model, settings.ContextLength, count);
            if (estimate > AvailableMemoryBytes)
                throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
                    $"about {Gb(estimate)} of memory needed, {Gb(AvailableMemoryBytes)} available"));
            var stopwatch = Stopwatch.StartNew();
            var entry = await LoadCoreAsync(model, settings, count, target ?? existing?.Target ?? InstanceTarget.Automatic, instanceId, progress, cancellationToken);
            entry.LastLoadMs = lastLoadMs = (int)stopwatch.ElapsedMilliseconds;
            stats.LoadMs = entry.LastLoadMs.Value;
            logger.LogInformation("Chat model {Model} (instance {Instance}, {Target}) loaded in {Ms} ms ({Native}; {Backend}{Device}, {Layers} of {Total} layers on the GPU, {Threads} threads, {Slots} parallel{Reason}{Notice})",
                model.Id, instanceId, entry.Target.Describe(), entry.LastLoadMs, runtime.Native?.Description ?? "native library", entry.Plan?.Backend,
                entry.DeviceName is null ? "" : " " + entry.DeviceName, entry.Acceleration?.LayersOffloaded, entry.Acceleration?.TotalLayers, entry.Plan?.Threads, count,
                entry.Plan?.Reason is { } reason ? $"; {reason}: {entry.Plan.Detail}" : "", entry.Notice is { } notice ? $"; {notice.Detail}" : "");
            lock (entries)
            {
                entry.Active++;
                loaded[id] = entry;
                primary = entry;
            }
            return entry;
        }
        finally
        {
            loadLock.Release();
        }
    }

    /// <summary>The key of an instance in <see cref="loaded"/>: the model id for the default instance, <c>id#instance</c> for replicas.</summary>
    private static string EntryKey(string modelId, string instanceId) => instanceId == ModelInstances.Default ? modelId : modelId + "#" + instanceId;

    private void RemoveLocked(Entry entry)
    {
        loaded.Remove(entry.Key);
        if (ReferenceEquals(primary, entry)) primary = loaded.Values.OrderByDescending(e => e.LoadSequence).FirstOrDefault();
    }

    /// <summary>
    /// Plans, initializes the native runtime once, loads the model on its target, runs the self-test once per device; any GPU failure loads on
    /// the CPU. A pinned GPU (or a plugin's device) that cannot be used - missing, left out after a failure, not initialized by llama.cpp,
    /// without memory, failing its load or self-test - falls back to the automatic placement with the reason (<see cref="Entry.Notice"/>).
    /// A layer split loads on all its GPUs or fails (the shared runtime then loads the automatic placement).
    /// </summary>
    private async Task<Entry> LoadCoreAsync(InstalledChatModel model, ChatSettings settings, int slots, InstanceTarget target, string instanceId, IModelLoadProgress? progress,
        CancellationToken cancellationToken)
    {
        // Every parallel chat has its own key/value cache: the GPU must hold the cache of all of them.
        var shape = WithSlots(Shape(model, settings.ContextLength), slots);
        if (target.IsSplit) return await LoadSplitAsync(model, settings, slots, target, instanceId, shape, progress, cancellationToken);
        var choice = target.Choice;
        var wanted = choice?.Device;
        (string Reason, string Detail)? notice = null;
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        var (next, probed) = await PlanAsync(settings, shape, choice, excluded, model.Id, cancellationToken);
        if (wanted is not null && !(next.UsesGpu && next.Device?.StableId == wanted.StableId))
        {
            notice = (next.Reason ?? GpuFallbackReasons.DeviceMissing, PinDetail(wanted, next));
            excluded.Add(wanted.StableId);
            (next, probed) = await PlanAsync(settings, shape, null, excluded, model.Id, cancellationToken);
        }
        var native = EnsureNative(model, next, probed);
        var attempt = await TryGpuAsync(model, settings, shape, next, probed, native, progress, cancellationToken);
        if (wanted is not null && notice is null && attempt.Session is null)
        {
            // The pinned GPU failed after planning (llama.cpp did not initialize it, its load or self-test failed): automatic placement instead.
            notice = (attempt.Plan.Reason ?? GpuFallbackReasons.LoadFailed, PinDetail(wanted, attempt.Plan));
            excluded.Add(wanted.StableId);
            (next, probed) = await PlanAsync(settings, shape, null, excluded, model.Id, cancellationToken);
            attempt = await TryGpuAsync(model, settings, shape, next, probed, native, progress, cancellationToken);
        }
        // Where the layers go, for the warm-up meter: all on the CPU when no GPU session was made.
        if (attempt.Session is null) progress?.Layers(shape.Layers, 0);
        var session = attempt.Session ?? await LoadOnCpuAsync(model, settings, progress, cancellationToken);
        // The weights are in: the placement is completed (video memory measured) before the first answer creates its context.
        progress?.Phase(ModelLoadPhases.CreatingContext);
        var entry = new Entry
        {
            Model = model, InstanceId = instanceId, Target = target, Session = session, SettingsKey = LoadKey(settings), Slots = slots, LoadedAt = DateTimeOffset.UtcNow,
            LastUsed = DateTimeOffset.UtcNow, SelfTest = attempt.SelfTest, FreeBeforeLoad = attempt.Target is null ? null : attempt.FreeBeforeLoad,
            LoadSequence = Interlocked.Increment(ref loadSequence), ContextLength = settings.ContextLength, Notice = notice,
        };
        Apply(entry, attempt.Plan, settings, session, attempt.Target, native, attempt.Free);
        return entry;
    }

    private static string PinDetail(GpuDevice wanted, GpuPlan plan) =>
        $"The pinned GPU '{wanted.Name}' could not be used ({plan.Reason ?? "unknown"}{(plan.Detail is { Length: > 0 } detail ? ": " + detail : "")}); automatic placement is used.";

    /// <summary>The native runtime of the process (initialized once: the Vulkan build whenever a usable GPU exists).</summary>
    private LlamaNativeInfo EnsureNative(InstalledChatModel model, GpuPlan next, GpuProbeResult? probed)
    {
        NativeRuntimeTouched = true;
        try
        {
            if (runtime.Native is { } existing) return existing;
            // The Vulkan build is chosen whenever a usable GPU exists (even if this model does not fit), so that later models can use it
            // without a restart; every usable GPU is made visible, the device is chosen per load.
            var usable = next.Reason is GpuFallbackReasons.Off or GpuFallbackReasons.NoBackend or GpuFallbackReasons.PreviousAttemptFailed or GpuFallbackReasons.DeviceLost
                ? [] : probed?.Devices.Where(d => d.Supported && selfTests.Blocked(d) is null).ToList() ?? [];
            // An acceleration pack's CUDA devices (a machine without a Vulkan GPU) are served by the pack's build, which the native setup asks
            // the pack for: they never make the Vulkan build preferred, and their CUDA indices are no Vulkan loader indices.
            var vulkanUsable = usable.Where(d => d.Backend != GpuBackends.Cuda).Select(d => d.Index).ToList();
            var gpu = usable.Count > 0;
            vulkanRequested = gpu;
            LlamaNativeInfo native;
            if (gpu) guard.Begin("native");
            try { native = runtime.Initialize(vulkanUsable.Count > 0, vulkanUsable, logger); }
            finally { if (gpu) guard.Complete(); }
            if (gpu && !native.HasGpuBackend)
                logger.LogWarning("The GPU backend of llama.cpp could not be loaded; the CPU build is used ({Native}{Failure})", native.Description,
                    native.PackFailure is { } packFailure ? "; " + packFailure : "");
            return native;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            lastError = ex.Message;
            logger.LogError(ex, "Loading the native llama.cpp runtime failed");
            throw Unavailable(model, ex);
        }
    }

    /// <summary>The GPU part of a load: the ggml device, the refined plan, the load and the self-test; a failure returns no session and the CPU plan with the reason.</summary>
    private async Task<GpuAttempt> TryGpuAsync(InstalledChatModel model, ChatSettings settings, ModelShape shape, GpuPlan next, GpuProbeResult? probed, LlamaNativeInfo native,
        IModelLoadProgress? progress, CancellationToken cancellationToken)
    {
        LlamaDevice? target = null;
        long? free = null;
        if (next.UsesGpu)
        {
            if (!native.HasGpuBackend)
                next = Cpu(next, settings, GpuFallbackReasons.LibraryFailed, $"The GPU backend could not be loaded; native runtime: {native.Description}" +
                    (native.PackFailure is { } packFailure ? $" ({packFailure})." : "."));
            else if ((target = MapDevice(native, next.Device!)) is null)
                next = Cpu(next, settings, GpuFallbackReasons.DeviceInitFailed,
                    $"llama.cpp lists {string.Join(", ", native.Devices.Where(d => GpuBackends.IsGpu(d.Backend)).Select(d => $"{d.Name} ({d.Description})").DefaultIfEmpty("no GPU"))}.");
            else
            {
                // The device's free memory now (other models took some), minus the cache the other models' parallel chats still need there.
                free = Math.Max(0, LiveFree(target) - PendingGpuBytes(target.Description));
                if (settings.GpuLayers == 0 && free > 0)
                {
                    // ggml's own budget of the device (after its initialization) is more accurate than the probe's.
                    var refined = GpuPlanner.Plan(settings, probed, shape, PhysicalCores(), free, SystemMemoryProvider(), new DeviceChoice(next.Device, Pinned: false));
                    next = refined.UsesGpu ? refined with { Device = next.Device, Reason = next.Reason ?? refined.Reason, Detail = next.Detail ?? refined.Detail } : refined;
                    if (!next.UsesGpu) target = null;
                }
            }
        }

        GpuSelfTest? selfTest = null;
        var freeBeforeLoad = target is null ? null : (long?)LiveFree(target);
        ILlamaModel? session = null;
        if (next.UsesGpu && target is not null)
        {
            var key = GpuSelfTestStore.Key(next.Device!, next.AllLayers);
            var known = selfTests.Find(key);
            if (known is { Passed: false })
            {
                selfTest = known;
                next = Cpu(next, settings, known.Reason ?? GpuFallbackReasons.SelfTestFailed, known.Detail);
                target = null;
            }
            else
            {
                ILlamaModel? onGpu = null;
                // The first load on this device runs the self-test after the weights: the bar leaves room for it.
                if (known is null) progress?.ExpectSelfTest();
                progress?.Layers(shape.Layers, next.AllLayers ? shape.Layers : Math.Min(next.GpuLayers, shape.Layers));
                progress?.Phase(ModelLoadPhases.Offloading);
                guard.Begin("load");
                try
                {
                    onGpu = await NativeLoadAsync(LoadOptions(model, settings, next.GpuLayers, target.Name), progress, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Loading {Model} onto {Device} failed; loading it on the CPU (remembered for this device until Retry GPU)", model.Id,
                        next.Device?.Name);
                    // Remembered like a failed self-test: llama.cpp keeps a device it could not create half-initialized, so it is not touched again.
                    selfTest = new GpuSelfTest
                    {
                        Device = next.Device!.Name, Model = model.Id, AllLayers = next.AllLayers, Reason = GpuFallbackReasons.LoadFailed,
                        Detail = $"{next.Device.Name}: {ex.GetBaseException().Message}",
                    };
                    selfTests.Save(key, selfTest);
                    next = Cpu(next, settings, GpuFallbackReasons.LoadFailed, ex.GetBaseException().Message);
                    target = null;
                }
                finally
                {
                    guard.Complete();
                }
                if (onGpu is not null)
                {
                    try
                    {
                        selfTest = known ?? await SelfTestAsync(onGpu, model, next, settings, progress, cancellationToken);
                    }
                    catch (OperationCanceledException)
                    {
                        // The load was cancelled during the self-test: the weights on the GPU are released at once (never left behind).
                        onGpu.Dispose();
                        throw;
                    }
                    if (known is null) selfTests.Save(key, selfTest);
                    if (!selfTest.Passed)
                    {
                        logger.LogWarning("GPU self-test on {Device}: {Reason} ({Detail}); using the CPU", next.Device?.Name, selfTest.Reason, selfTest.Detail);
                        onGpu.Dispose();
                        onGpu = null;
                        next = Cpu(next, settings, selfTest.Reason ?? GpuFallbackReasons.SelfTestFailed, selfTest.Detail);
                        target = null;
                    }
                }
                session = onGpu;
            }
        }
        return new GpuAttempt(session, next, target, selfTest, free, freeBeforeLoad);
    }

    private sealed record GpuAttempt(ILlamaModel? Session, GpuPlan Plan, LlamaDevice? Target, GpuSelfTest? SelfTest, long? Free, long? FreeBeforeLoad);

    /// <summary>
    /// A layer split across GPUs (placement plugins only): every share's GPU must be offered by llama.cpp's Vulkan backend; the model is loaded
    /// with split mode "layer", the main GPU and the tensor split ratios, seeing only these devices. There is no self-test and no partial
    /// fallback: a failure throws, and the shared runtime loads the automatic placement instead. Vulkan has no peer-to-peer transfers - data
    /// between the GPUs goes through host memory - so a split only pays off when the model does not fit one GPU.
    /// </summary>
    private async Task<Entry> LoadSplitAsync(InstalledChatModel model, ChatSettings settings, int slots, InstanceTarget target, string instanceId, ModelShape shape,
        IModelLoadProgress? progress, CancellationToken cancellationToken)
    {
        if (ShortCircuit(settings) is { } reason)
            throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
                $"a split across GPUs needs the GPU ({reason.Reason}{(reason.Detail is null ? "" : ": " + reason.Detail)})"));
        var probed = WithoutBlocked(await ProbeGuardedAsync(false, cancellationToken), settings);
        var plan = new GpuPlan
        {
            Backend = target.Main?.Backend ?? GpuBackends.Vulkan, Device = target.Main, GpuLayers = shape.Layers > 0 ? shape.Layers + 1 : int.MaxValue, TotalLayers = shape.Layers, AllLayers = true,
            EstimatedGpuBytes = shape.AllBytes + GpuPlanner.ComputeBytes * target.Shares.Count, Threads = GpuPlanner.Threads(settings.Threads, PhysicalCores(), true),
        };
        var native = EnsureNative(model, plan, probed);
        if (!native.HasGpuBackend)
            throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
                $"a split across GPUs needs the Vulkan build ({native.Description})"));
        var parts = new List<SplitPart>();
        foreach (var share in target.Shares)
        {
            if (selfTests.Blocked(share.Device) is { } blocked)
                throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref, $"{share.Device.Name}: {blocked.Detail ?? blocked.Reason}"));
            var device = MapDevice(native, share.Device)
                         ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
                             $"llama.cpp did not initialize {share.Device.Name}"));
            parts.Add(new SplitPart(share.Device, share.Ratio, device));
        }
        var main = Math.Max(0, parts.FindIndex(p => p.Device.StableId == target.Main?.StableId));
        ILlamaModel session;
        progress?.Layers(shape.Layers, shape.Layers);
        progress?.Phase(ModelLoadPhases.Offloading);
        guard.Begin("load");
        try
        {
            session = await NativeLoadAsync(new LlamaLoadOptions(model.FilePath, plan.GpuLayers, parts[main].Ggml.Name, parts.Select(p => p.Ggml.Name).ToList(), main,
                parts.Select(p => (float)p.Ratio).ToList()), progress, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Loading {Model} split across {Devices} failed", model.Id, string.Join(", ", parts.Select(p => p.Device.Name)));
            throw Unavailable(model, ex);
        }
        finally
        {
            guard.Complete();
        }
        progress?.Phase(ModelLoadPhases.CreatingContext);
        var entry = new Entry
        {
            Model = model, InstanceId = instanceId, Target = target, Session = session, SettingsKey = LoadKey(settings), Slots = slots, LoadedAt = DateTimeOffset.UtcNow,
            LastUsed = DateTimeOffset.UtcNow, LoadSequence = Interlocked.Increment(ref loadSequence), ContextLength = settings.ContextLength, Split = parts,
        };
        Apply(entry, plan, settings, session, parts[main].Ggml, native, null);
        return entry;
    }

    /// <summary>The device's free memory now (ggml's live budget), else the value from the native initialization.</summary>
    private long LiveFree(LlamaDevice device)
    {
        try { return runtime.Devices().FirstOrDefault(d => d.Name == device.Name) is { FreeBytes: > 0 } now ? now.FreeBytes : device.FreeBytes; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Reading the free video memory failed"); return device.FreeBytes; }
    }

    /// <summary>
    /// Video memory the models already on this device still need for their parallel chats (planned minus what their load took): the caches
    /// and buffers of a generation are allocated only while it runs, so the free memory does not show them yet.
    /// </summary>
    private long PendingGpuBytes(string device)
    {
        lock (entries)
            return loaded.Values.Where(e => e.Plan is { UsesGpu: true } && e.Split.Count == 0 && string.Equals(e.DeviceName, device, StringComparison.OrdinalIgnoreCase))
                       .Sum(e => Math.Max(0, e.Plan!.EstimatedGpuBytes - (e.VramAtLoad ?? 0)))
                   + loaded.Values.Where(e => e.Plan is { UsesGpu: true }).SelectMany(e => e.Split.Select(p => (Entry: e, Part: p)))
                       .Where(x => string.Equals(x.Part.Ggml.Description, device, StringComparison.OrdinalIgnoreCase))
                       .Sum(x => (long)(x.Entry.Plan!.EstimatedGpuBytes * x.Part.Ratio));
    }

    /// <summary>
    /// Video memory the loaded models reserve per device (stable id): their planned bytes (weights, caches of all parallel chats, buffers),
    /// split by ratio for splits. Only loads after <paramref name="since"/> count (the probe's free memory already contains older ones);
    /// <paramref name="exceptModel"/>'s own instances are left out (a reload replaces them).
    /// </summary>
    private Dictionary<string, long> Reserved(string? exceptModel, DateTimeOffset since)
    {
        var reserved = new Dictionary<string, long>(StringComparer.Ordinal);
        lock (entries)
        {
            foreach (var e in loaded.Values.Where(e => e.Plan is { UsesGpu: true } && e.Model.Id != exceptModel && e.LoadedAt >= since))
            {
                var bytes = Math.Max(e.VramAtLoad ?? 0, e.Plan!.EstimatedGpuBytes);
                if (e.Split.Count > 0)
                    foreach (var part in e.Split) reserved[part.Device.StableId] = reserved.GetValueOrDefault(part.Device.StableId) + (long)(bytes * part.Ratio);
                else if (e.Plan.Device is { } device) reserved[device.StableId] = reserved.GetValueOrDefault(device.StableId) + bytes;
            }
        }
        return reserved;
    }

    /// <summary>The probe with each device's free memory reduced by what the loaded models reserve there: several models share a GPU's budget.</summary>
    private GpuProbeResult Adjusted(GpuProbeResult result, string? exceptModel, IReadOnlySet<string>? excluded = null)
    {
        var reserved = Reserved(exceptModel, result.At);
        if (reserved.Count == 0 && (excluded is null || excluded.Count == 0)) return result;
        var devices = result.Devices.Where(d => excluded is null || !excluded.Contains(d.StableId))
            .Select(d => reserved.TryGetValue(d.StableId, out var bytes) && bytes > 0 ? d with { FreeMemoryBytes = Math.Max(0, GpuPlanner.Free(d) - bytes) } : d).ToList();
        return result with { Devices = devices };
    }

    /// <summary>
    /// The devices for the placement: each probed GPU with what the loaded models reserve on it and what is left; unusable when llama.cpp
    /// cannot run it, it failed before (until Retry GPU) or the Vulkan backend did not initialize it.
    /// </summary>
    public async Task<IReadOnlyList<DeviceBudget>> DeviceBudgetsAsync(ChatSettings settings, CancellationToken cancellationToken)
    {
        if (settings.GpuAcceleration == GpuAccelerationModes.Off || !runtime.GpuBuildAvailable) return [];
        if (ShortCircuit(settings) is { } blocked)
            return probe.Last is { } last
                ? last.Devices.Select(d => new DeviceBudget(d, 0, GpuPlanner.Free(d), false, blocked.Detail ?? blocked.Reason, blocked.Reason)).ToList()
                : [];
        var result = await ProbeGuardedAsync(false, cancellationToken);
        var reserved = Reserved(null, result.At);
        var native = runtime.Native;
        return result.Devices.Select(d =>
        {
            var bytes = reserved.GetValueOrDefault(d.StableId);
            var failed = selfTests.Blocked(d);
            var reason = !d.Supported ? GpuFallbackReasons.NoDevice
                : failed is not null ? failed.Reason ?? GpuFallbackReasons.LoadFailed
                : native is { HasGpuBackend: true } && MapDevice(native, d) is null ? GpuFallbackReasons.DeviceInitFailed : null;
            var note = !d.Supported ? $"{d.Name} cannot run llama.cpp's Vulkan backend (it needs Vulkan 1.2 or later and a real GPU)."
                : failed is not null ? failed.Detail
                : reason == GpuFallbackReasons.DeviceInitFailed ? $"llama.cpp did not initialize {d.Name}." : null;
            return new DeviceBudget(d, bytes, Math.Max(0, GpuPlanner.Free(d) - bytes), reason is null, note, reason, result.At);
        }).ToList();
    }

    public ModelShape? ShapeOf(ChatModelRef model, ChatSettings settings) => store.Find(model.Name) is { } installed ? Shape(installed, settings.ContextLength) : null;

    private static ModelShape WithSlots(ModelShape shape, int slots) => slots <= 1 ? shape : shape with { KeyValueCacheBytes = shape.KeyValueCacheBytes * slots };

    /// <summary>
    /// A short greedy generation on the GPU and then on the CPU (the same weights loaded a second time, memory-mapped): the GPU is kept unless
    /// it failed or generated clearly slower (<see cref="GpuSelfTest.Tolerance"/>). The GPU first answers once unmeasured (warm-up: one-time
    /// kernel compilation), each speed is the median time between tokens (a single stall does not count), and a GPU that looks slower is
    /// measured once more (the faster of both counts): "slower than the CPU" is never decided from one-time work. A measurement with too few
    /// tokens (<see cref="GpuSelfTest.MinimumMeasuredTokens"/>) or a CPU measurement that fails keeps the working GPU.
    /// </summary>
    private async Task<GpuSelfTest> SelfTestAsync(ILlamaModel onGpu, InstalledChatModel model, GpuPlan next, ChatSettings settings, IModelLoadProgress? progress,
        CancellationToken cancellationToken)
    {
        // Its own phase of the load: the GPU warm-up and answer (0-45 %), the CPU copy of the weights (45-70 %) and the CPU answer (70-100 %).
        progress?.ExpectSelfTest();
        progress?.Phase(ModelLoadPhases.SelfTest);
        var device = next.Device?.Name ?? "GPU";
        var messages = new List<ChatPromptMessage> { new(ChatPromptMessage.User, SelfTestQuestion) };
        var request = new GenerationRequest
        {
            Model = new ChatModelRef(ProviderName, model.Id), Messages = messages, Temperature = 0, MaxOutputTokens = SelfTestTokens, Settings = settings, Seed = 1,
            TopK = 1, RepeatPenalty = 1,
        };
        var onGpuOptions = new LlamaGenerateOptions(1024, next.Threads, true);
        SpeedMeasurement gpu;
        var started = time.GetTimestamp();
        guard.Begin("self-test");
        try
        {
            await MeasureAsync(onGpu, messages, request with { MaxOutputTokens = WarmUpTokens }, onGpuOptions, cancellationToken,
                count => progress?.Report(0.1 * Math.Min(1, count / (double)WarmUpTokens)));
            var warmUp = time.GetElapsedTime(started);
            gpu = await MeasureAsync(onGpu, messages, request, onGpuOptions, cancellationToken,
                count => progress?.Report(0.1 + 0.35 * Math.Min(1, count / (double)SelfTestTokens)));
            logger.LogDebug("GPU self-test on {Device}: warm-up {WarmUp:0} ms", device, warmUp.TotalMilliseconds);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The GPU self-test on {Device} failed", device);
            return new GpuSelfTest
            {
                Device = device, Model = model.Id, AllLayers = next.AllLayers, Reason = GpuFallbackReasons.SelfTestFailed, Detail = $"{device}: {ex.GetBaseException().Message}",
            };
        }
        finally
        {
            guard.Complete();
        }
        var cpu = SpeedMeasurement.None;
        try
        {
            using var onCpu = await NativeLoadAsync(LoadOptions(model, settings, 0, null), progress is null ? null : new ScaledLoadProgress(progress, 0.45, 0.25),
                cancellationToken);
            cpu = await MeasureAsync(onCpu, messages, request, new LlamaGenerateOptions(1024, GpuPlanner.Threads(settings.Threads, PhysicalCores(), false), false), cancellationToken,
                count => progress?.Report(0.7 + 0.3 * Math.Min(1, count / (double)SelfTestTokens)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The CPU part of the GPU self-test failed; keeping the GPU");
        }
        if (cpu.Conclusive && gpu.TokensPerSecond < cpu.TokensPerSecond * GpuSelfTest.Tolerance)
        {
            // Looks slower: measured once more (one-time work the warm-up did not reach, a busy moment), the faster measurement counts.
            guard.Begin("self-test");
            try
            {
                var again = await MeasureAsync(onGpu, messages, request, onGpuOptions, cancellationToken);
                if (again.TokensPerSecond > gpu.TokensPerSecond || !gpu.Conclusive) gpu = again;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "The GPU self-test on {Device} failed", device);
                return new GpuSelfTest
                {
                    Device = device, Model = model.Id, AllLayers = next.AllLayers, Reason = GpuFallbackReasons.SelfTestFailed, Detail = $"{device}: {ex.GetBaseException().Message}",
                };
            }
            finally
            {
                guard.Complete();
            }
        }
        var result = GpuSelfTest.Compare(device, next.AllLayers, Math.Round(gpu.TokensPerSecond, 1), Math.Round(cpu.TokensPerSecond, 1),
            gpu.Conclusive && cpu.Conclusive) with { Model = model.Id };
        logger.LogInformation("GPU self-test on {Device}: {Gpu:0.0} tokens/s on the GPU ({GpuTokens} tokens), {Cpu:0.0} tokens/s on the CPU ({CpuTokens} tokens): {Verdict}",
            device, gpu.TokensPerSecond, gpu.Tokens, cpu.TokensPerSecond, cpu.Tokens, result.Passed ? "GPU" : "CPU");
        return result;
    }

    /// <summary>A measured generation speed: tokens per second and the number of tokens it is based on.</summary>
    internal readonly record struct SpeedMeasurement(double TokensPerSecond, int Tokens)
    {
        public static SpeedMeasurement None => new(0, 0);
        /// <summary>Enough tokens after the first one to judge the speed (<see cref="GpuSelfTest.MinimumMeasuredTokens"/>).</summary>
        public bool Conclusive => Tokens >= GpuSelfTest.MinimumMeasuredTokens && TokensPerSecond > 0;
    }

    /// <summary>
    /// Generated tokens per second after the first token (the first one includes the prompt), measured with <see cref="time"/>: one token per
    /// median time between tokens, so a one-time stall (a kernel compiled on first use) does not count.
    /// </summary>
    private async Task<SpeedMeasurement> MeasureAsync(ILlamaModel model, IReadOnlyList<ChatPromptMessage> messages, GenerationRequest request, LlamaGenerateOptions generate,
        CancellationToken cancellationToken, Action<int>? onToken = null)
    {
        var prompt = model.ApplyTemplate(messages);
        var stats = new GenerationStats();
        var started = time.GetTimestamp();
        var last = started;
        var gaps = new List<double>();
        var count = 0;
        await foreach (var _ in model.GenerateAsync(prompt, generate, request, stats, cancellationToken))
        {
            count++;
            onToken?.Invoke(count);
            var now = time.GetTimestamp();
            if (count > 1) gaps.Add(time.GetElapsedTime(last, now).TotalSeconds);
            last = now;
        }
        return new SpeedMeasurement(GpuSelfTest.TokensPerSecond(gaps), gaps.Count);
    }

    /// <summary>
    /// A native load with llama.cpp's progress. A load the progress callback stopped (it returns false once the load is cancelled) fails in
    /// LLamaSharp with a load error: it is reported as the cancellation it is, never as a failing GPU or a damaged file.
    /// </summary>
    private async Task<ILlamaModel> NativeLoadAsync(LlamaLoadOptions options, IModelLoadProgress? progress, CancellationToken cancellationToken)
    {
        try
        {
            return await runtime.LoadAsync(options, progress, logger, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && (cancellationToken.IsCancellationRequested || progress?.CancellationToken.IsCancellationRequested == true))
        {
            throw new OperationCanceledException("Loading the model was cancelled.", ex, cancellationToken);
        }
    }

    private static LlamaLoadOptions LoadOptions(InstalledChatModel model, ChatSettings settings, int gpuLayers, string? device) =>
        new(model.FilePath, gpuLayers, device, ContextLength: settings.ContextLength, ReadsImages: model.ProjectorFileName is not null);

    private async Task<ILlamaModel> LoadOnCpuAsync(InstalledChatModel model, ChatSettings settings, IModelLoadProgress? progress, CancellationToken cancellationToken)
    {
        progress?.Phase(ModelLoadPhases.Reading);
        try
        {
            return await NativeLoadAsync(LoadOptions(model, settings, 0, null), progress, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            lastError = ex.Message;
            logger.LogError(ex, "Loading the chat model {Model} failed", model.Id);
            throw Unavailable(model, ex);
        }
    }

    private static ChatModelUnavailableException Unavailable(InstalledChatModel model, Exception ex) =>
        new(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
            ex is DllNotFoundException or TypeInitializationException or EntryPointNotFoundException
                ? "the native llama.cpp runtime could not be loaded on this platform (" + ex.GetBaseException().Message + ")"
                : ex.GetBaseException().Message));

    private static GpuPlan Cpu(GpuPlan source, ChatSettings settings, string reason, string? detail) => source with
    {
        Backend = GpuBackends.Cpu, GpuLayers = 0, AllLayers = false, EstimatedGpuBytes = 0,
        Threads = GpuPlanner.Threads(settings.Threads, PhysicalCores(), false), Reason = reason, Detail = detail,
    };

    /// <summary>The reasons that keep the CPU without probing (off, no GPU build here, a remembered failure, a CPU-only runtime).</summary>
    private (string Reason, string? Detail)? ShortCircuit(ChatSettings settings)
    {
        if (settings.GpuAcceleration == GpuAccelerationModes.Off) return (GpuFallbackReasons.Off, null);
        if (!runtime.GpuBuildAvailable) return (GpuFallbackReasons.NoBackend, $"This build contains no GPU backend for {LlamaNativeRuntime.NativeRid}.");
        if (gpuFailure is { } failure) return (failure.Reason, failure.Detail);
        if (guard.PreviousAttemptFailed) return (GpuFallbackReasons.PreviousAttemptFailed, $"An earlier GPU step ({guard.PreviousStage ?? "unknown"}) did not complete: the process ended during it.");
        if (runtime.Native is { HasGpuBackend: false } cpuOnly)
        {
            // The Vulkan build was asked for and could not be loaded: a restart does not help. Otherwise the process started without a usable
            // GPU (acceleration off, no GPU found, every GPU failed before): a restart loads the Vulkan build.
            return vulkanRequested
                ? (GpuFallbackReasons.LibraryFailed, $"The GPU backend of llama.cpp could not be loaded{(cpuOnly.PackFailure is { } packFailure ? $" ({packFailure})" : cpuOnly.PackBackend is { } pack ? $" (the {pack} build of the acceleration pack)" : "")}; this process runs the CPU build ({cpuOnly.Description}).")
                : (GpuFallbackReasons.RestartRequired, $"This process started without a usable GPU and runs the CPU build ({cpuOnly.Description}).");
        }
        return null;
    }

    /// <summary>The plan before loading: the short-circuit reasons, otherwise the GPU is probed (guarded) and <see cref="GpuPlanner"/> decides.</summary>
    /// <remarks>
    /// <paramref name="choice"/>: the model's own device (pinned or planned); <paramref name="excluded"/>: devices left out of this plan (a pinned
    /// GPU that failed); <paramref name="model"/>: its own loaded instances do not count against the devices' free memory. The returned probe
    /// keeps every usable device (the native runtime makes them visible once per process).
    /// </remarks>
    private async Task<(GpuPlan Plan, GpuProbeResult? Probe)> PlanAsync(ChatSettings settings, ModelShape shape, DeviceChoice? choice, IReadOnlySet<string> excluded,
        string? model, CancellationToken cancellationToken)
    {
        GpuPlan Cpu(string reason, string? detail) => new()
        {
            Backend = GpuBackends.Cpu, TotalLayers = shape.Layers, Threads = GpuPlanner.Threads(settings.Threads, PhysicalCores(), false), Reason = reason, Detail = detail,
        };
        if (choice is { CpuOnly: true })
        {
            // The model stays on the CPU, but the first load of the process chooses the native runtime for every model: it still probes
            // (guarded), so that the Vulkan build is loaded whenever a usable GPU exists and a GPU model loaded later needs no restart.
            var pinned = Cpu(GpuFallbackReasons.PinnedCpu, "Pinned to the CPU.");
            if (runtime.Native is not null || ShortCircuit(settings) is not null) return (pinned, null);
            return (pinned, WithoutBlocked(await ProbeGuardedAsync(false, cancellationToken), settings));
        }
        if (ShortCircuit(settings) is { } reason) return (Cpu(reason.Reason, reason.Detail), null);
        var result = WithoutBlocked(await ProbeGuardedAsync(false, cancellationToken), settings, choice?.Device);
        return (Remembered(GpuPlanner.Plan(settings, Adjusted(result, model, excluded), shape, PhysicalCores(), system: SystemMemoryProvider(), choice: choice), settings), result);
    }

    /// <summary>A plan for a device that failed before (explicitly chosen) keeps the CPU with the remembered reason.</summary>
    private GpuPlan Remembered(GpuPlan next, ChatSettings settings) =>
        next.Device is { } device && selfTests.Blocked(device) is { } blocked
            ? Cpu(next, settings, blocked.Reason ?? GpuFallbackReasons.LoadFailed, blocked.Detail)
            : next;

    /// <summary>
    /// Devices that failed to load a model or the self-test (<see cref="GpuSelfTestStore.Blocked"/>) are left out of the automatic choice and of
    /// the devices llama.cpp may see (a driver that cannot create the device must not be touched again); an explicitly chosen one stays, so
    /// that its remembered reason is shown.
    /// </summary>
    private GpuProbeResult WithoutBlocked(GpuProbeResult result, ChatSettings settings, GpuDevice? pinned = null)
    {
        var blocked = result.Devices.Select(d => (Device: d, Test: selfTests.Blocked(d))).Where(b => b.Test is not null).ToList();
        if (blocked.Count == 0) return result;
        var kept = result.Devices.Where(d => blocked.All(b => b.Device.Index != d.Index)
                                             || string.Equals(d.Name, settings.GpuDevice, StringComparison.OrdinalIgnoreCase)
                                             || (pinned is not null && d.StableId == pinned.StableId)).ToList();
        return kept.Any(d => d.Supported) ? result with { Devices = kept }
            : result with { Devices = [], Reason = blocked[0].Test!.Reason, Detail = blocked[0].Test!.Detail };
    }

    private async Task<GpuProbeResult> ProbeGuardedAsync(bool refresh, CancellationToken cancellationToken)
    {
        if (!refresh && probe.Last is { } cached) return cached;
        guard.Begin("probe");
        try { return await probe.ProbeAsync(refresh, cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogInformation(ex, "Probing the GPU failed; using the CPU");
            return GpuProbeResult.Unavailable(GpuFallbackReasons.ProbeFailed, ex.GetBaseException().Message);
        }
        finally { guard.Complete(); }
    }

    /// <summary>The ggml device of a probed GPU: by its position among the visible devices, confirmed by name; else by name alone.</summary>
    internal static LlamaDevice? MapDevice(LlamaNativeInfo native, GpuDevice device)
    {
        var candidates = native.Devices.Where(d => GpuBackends.IsGpu(d.Backend)).ToList();
        bool SameName(LlamaDevice d) => string.Equals(d.Description.Trim(), device.Name.Trim(), StringComparison.OrdinalIgnoreCase);
        // A CUDA device of an acceleration pack's build: llama.cpp numbers them CUDA0, CUDA1, ... in the CUDA runtime's order (PCI bus order, which the
        // native setup asks for), so identical cards (two T4s) are told apart by their position, confirmed by name unless no name was known.
        if (device.Backend == GpuBackends.Cuda
            && candidates.FirstOrDefault(d => d.Backend == GpuBackends.Cuda && d.Name.Equals("CUDA" + device.Index.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)) is { } byCuda
            && (SameName(byCuda) || device.MatchByIndex))
            return byCuda;
        var position = native.VisibleVulkanDevices.ToList().IndexOf(device.Index);
        if (position >= 0 && candidates.FirstOrDefault(d => d.Name.Equals("Vulkan" + position, StringComparison.OrdinalIgnoreCase)) is { } byPosition && SameName(byPosition))
            return byPosition;
        var matches = candidates.Where(SameName).Take(2).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>Records the effective state of a loaded model.</summary>
    private void Apply(Entry entry, GpuPlan next, ChatSettings settings, ILlamaModel session, LlamaDevice? target, LlamaNativeInfo native, long? free)
    {
        entry.Plan = next;
        var layers = session.LayerCount > 0 ? session.LayerCount : next.TotalLayers;
        var total = layers > 0 ? layers + 1 : 0;
        entry.DeviceName = next.UsesGpu ? next.Device?.Name ?? target?.Description : null;
        entry.DeviceId = next.UsesGpu ? next.Device?.StableId : null;
        long? used = null;
        if (next.UsesGpu && entry.FreeBeforeLoad is { } before && target is not null && runtime.Devices().FirstOrDefault(d => d.Name == target.Name) is { FreeBytes: > 0 } now)
            used = Math.Max(0, before - now.FreeBytes);
        entry.VramAtLoad = used;
        entry.Acceleration = new AccelerationStatus
        {
            Mode = settings.GpuAcceleration, Backend = next.UsesGpu ? target?.Backend ?? next.Backend : GpuBackends.Cpu, Effective = true, DeviceName = entry.DeviceName ?? next.Device?.Name,
            DeviceKind = next.Device?.Kind,
            LayersOffloaded = next.UsesGpu ? total > 0 ? Math.Min(next.GpuLayers, total) : next.GpuLayers : 0, TotalLayers = total,
            VramTotalBytes = target?.TotalBytes is > 0 ? target.TotalBytes : next.Device?.MemoryBytes,
            VramFreeBytes = target is null ? null : free ?? target.FreeBytes, EstimatedVramBytes = next.UsesGpu ? next.EstimatedGpuBytes : null, VramUsedBytes = used,
            Threads = settings.Threads > 0 ? settings.Threads : next.Threads, Reason = next.Reason, ReasonDetail = next.Detail, NativeLibrary = native.Description,
            Devices = probe.Last?.Devices ?? [], Probed = probe.Last is not null, NvidiaVulkanReason = VulkanReason(native), SelfTest = entry.SelfTest, CanRetry = CanRetry(next.Reason),
        };
        entry.Estimate = EstimateOf(entry.Model, settings, entry.Slots, next);
    }

    /// <summary>
    /// Why NVIDIA GPUs have no Vulkan (the probe's diagnosis), only while Vulkan is the way to the GPU: when an acceleration pack's build
    /// (CUDA) runs the chat models or offers the GPUs, the Vulkan diagnosis is not the reason for anything and is not reported.
    /// </summary>
    private string? VulkanReason(LlamaNativeInfo? native) =>
        native?.PackBackend is not null || native?.Devices.Any(d => d.Backend == GpuBackends.Cuda) == true || probe.Last?.Devices.Any(d => d.Backend == GpuBackends.Cuda) == true
            ? null : probe.Last?.NvidiaVulkanReason;

    private static bool CanRetry(string? reason) => reason is GpuFallbackReasons.PreviousAttemptFailed or GpuFallbackReasons.SelfTestFailed
        or GpuFallbackReasons.SlowerThanCpu or GpuFallbackReasons.DeviceLost or GpuFallbackReasons.LoadFailed or GpuFallbackReasons.ProbeTimeout
        or GpuFallbackReasons.ProbeFailed or GpuFallbackReasons.NoDevice or GpuFallbackReasons.NoLoader;

    /// <summary>
    /// Video memory in use while generating (free before loading minus free now); only while no other model was loaded onto the device since
    /// (its memory would be counted too). Never fails the generation.
    /// </summary>
    private void MeasureVideoMemory(Entry entry)
    {
        try
        {
            if (entry.Acceleration is not { UsesGpu: true } current || entry.FreeBeforeLoad is not { } before) return;
            if (Interlocked.Read(ref loadSequence) != entry.LoadSequence) return;
            var target = runtime.Devices().FirstOrDefault(d => GpuBackends.IsGpu(d.Backend) && string.Equals(d.Description, entry.DeviceName, StringComparison.OrdinalIgnoreCase));
            if (target is not { FreeBytes: > 0 }) return;
            entry.Acceleration = current with { VramUsedBytes = Math.Max(current.VramUsedBytes ?? 0, before - target.FreeBytes), VramFreeBytes = target.FreeBytes };
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Measuring the video memory failed");
        }
    }

    /// <summary>Reloads the model on the CPU after a GPU failure before the first token (waits for the model's other generations).</summary>
    private async Task<ILlamaModel> FallBackToCpuAsync(Entry entry, InstalledChatModel model, ChatSettings settings, string reason, string detail, CancellationToken cancellationToken)
    {
        await loadLock.WaitAsync(cancellationToken);
        try
        {
            // This generation is counted as active itself.
            while (true)
            {
                lock (entries)
                {
                    if (entry.Active <= 1) break;
                }
                await Task.Delay(50, cancellationToken);
            }
            entry.Session.Dispose();
            var native = runtime.Native!;
            var cpu = Cpu(entry.Plan ?? new GpuPlan { Backend = GpuBackends.Cpu }, settings, reason, detail);
            var session = await LoadOnCpuAsync(model, settings, null, cancellationToken);
            entry.Session = session;
            entry.SettingsKey = LoadKey(settings);
            entry.LoadedAt = DateTimeOffset.UtcNow;
            entry.FreeBeforeLoad = null;
            entry.LoadSequence = Interlocked.Increment(ref loadSequence);
            Apply(entry, cpu, settings, session, null, native, null);
            return session;
        }
        finally
        {
            loadLock.Release();
        }
    }

    public async Task LoadAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken) =>
        await LoadModelAsync(model, settings, settings.Runtime.ParallelChats(model.ToString()), cancellationToken);

    public Task<ModelPlacement> LoadModelAsync(ChatModelRef model, ChatSettings settings, int slots, CancellationToken cancellationToken) =>
        LoadInstanceAsync(new ModelInstanceLoad(model, ModelInstances.Default, settings, slots, InstanceTarget.Automatic), cancellationToken);

    /// <summary>Loads one instance on its target (automatic, CPU, one GPU or a layer split); replicas are separate loads of the same weights.</summary>
    public async Task<ModelPlacement> LoadInstanceAsync(ModelInstanceLoad load, CancellationToken cancellationToken)
    {
        var installed = store.Find(load.Model.Name)
                        ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelNotInstalled, load.Model));
        var entry = await AcquireAsync(installed, load.Settings, Math.Max(1, load.Slots), new GenerationStats(), cancellationToken, load.InstanceId, load.Target, load.Progress);
        Release(entry);
        return PlacementOf(entry);
    }

    /// <summary>Unloads every instance of the model.</summary>
    public Task UnloadModelAsync(ChatModelRef model) => UnloadWhereAsync(e => e.Model.Id == model.Name);

    public Task UnloadInstanceAsync(ChatModelRef model, string instanceId) =>
        UnloadWhereAsync(e => e.Model.Id == model.Name && e.InstanceId == instanceId);

    private async Task UnloadWhereAsync(Func<Entry, bool> match)
    {
        await loadLock.WaitAsync();
        try
        {
            List<Entry> matching;
            lock (entries) matching = loaded.Values.Where(match).ToList();
            foreach (var entry in matching)
            {
                await DrainAsync(entry);
                lock (entries) RemoveLocked(entry);
                entry.Session.Dispose();
            }
        }
        finally
        {
            loadLock.Release();
        }
    }

    /// <summary>Waits (at most 30 s) until no generation of the model runs; the shared runtime never unloads a generating model.</summary>
    private async Task DrainAsync(Entry entry)
    {
        for (var i = 0; i < 600; i++)
        {
            lock (entries)
            {
                if (entry.Active == 0) return;
            }
            await Task.Delay(50);
        }
        logger.LogWarning("Unloading {Model} although {Count} generation(s) still run", entry.Model.Id, entry.Active);
    }

    public async Task UnloadAsync()
    {
        await loadLock.WaitAsync();
        try
        {
            List<Entry> all;
            lock (entries) all = loaded.Values.ToList();
            foreach (var entry in all)
            {
                await DrainAsync(entry);
                lock (entries) RemoveLocked(entry);
                entry.Session.Dispose();
            }
        }
        finally
        {
            loadLock.Release();
        }
    }

    public ModelPlacement? Placement(ChatModelRef model) => InstancePlacement(model, ModelInstances.Default);

    public ModelPlacement? InstancePlacement(ChatModelRef model, string instanceId)
    {
        Entry? entry;
        lock (entries) loaded.TryGetValue(EntryKey(model.Name, instanceId), out entry);
        if (entry is null) return null;
        MeasureVideoMemory(entry);
        return PlacementOf(entry);
    }

    private ModelPlacement PlacementOf(Entry entry)
    {
        var a = entry.Acceleration;
        return new ModelPlacement
        {
            Backend = a?.Backend ?? GpuBackends.Cpu, DeviceName = a?.UsesGpu == true ? a.DeviceName : null, DeviceKind = a?.UsesGpu == true ? a.DeviceKind : null,
            LayersOffloaded = a?.LayersOffloaded ?? 0, TotalLayers = a?.TotalLayers ?? 0, RamBytes = entry.Estimate?.RamBytes ?? 0,
            VramBytes = a?.VramUsedBytes ?? a?.EstimatedVramBytes ?? 0, VramMeasured = a?.VramUsedBytes is not null, Threads = a?.Threads ?? DefaultThreads(),
            ContextLength = entry.ContextLength, Slots = entry.Slots, Reason = a?.UsesGpu == true ? null : a?.Reason,
            // "Pinned" only when the model runs where it was pinned: after a fallback the device is the automatic choice.
            InstanceId = entry.InstanceId, DeviceId = a?.UsesGpu == true ? entry.DeviceId : null, Pinned = entry.Target.Pinned && entry.Notice is null,
            Notice = entry.Notice?.Reason, NoticeDetail = entry.Notice?.Detail,
            Split = entry.Split.Select(p => new PlacementShare(p.Device.StableId, p.Device.Name, p.Ratio, (long)((a?.EstimatedVramBytes ?? 0) * p.Ratio))).ToList(),
        };
    }

    /// <summary>
    /// Estimated memory with <paramref name="slots"/> parallel chats: weights once, a key/value cache and compute buffers per chat; with a GPU
    /// (when it has been probed) the offloaded share is video memory.
    /// </summary>
    public ModelMemoryEstimate? EstimateMemory(ChatModelRef model, ChatSettings settings, int slots)
    {
        var installed = store.Find(model.Name);
        if (installed is null) return null;
        Entry? entry;
        lock (entries) loaded.TryGetValue(installed.Id, out entry);
        // A loaded model with the same parallel chats: its effective placement.
        if (entry is { Estimate: { } known } && entry.Slots == Math.Max(1, slots) && entry.SettingsKey == LoadKey(settings) && entry.Target.Kind == PlacementKinds.Automatic)
            return known;
        var shape = WithSlots(Shape(installed, settings.ContextLength), Math.Max(1, slots));
        return EstimateOf(installed, settings, Math.Max(1, slots), PlanFor(settings, shape, null, installed.Id));
    }

    /// <summary>The estimate of an instance on its target: the CPU, one GPU (sharing its free memory with the models on it) or a split.</summary>
    public ModelMemoryEstimate? EstimateInstance(ChatModelRef model, ChatSettings settings, int slots, InstanceTarget target)
    {
        if (target.Kind == PlacementKinds.Automatic) return EstimateMemory(model, settings, slots);
        var installed = store.Find(model.Name);
        if (installed is null) return null;
        var count = Math.Max(1, slots);
        var shape = WithSlots(Shape(installed, settings.ContextLength), count);
        var plan = target.IsSplit
            ? new GpuPlan
            {
                Backend = target.Main?.Backend ?? GpuBackends.Vulkan, Device = target.Main, GpuLayers = shape.Layers > 0 ? shape.Layers + 1 : int.MaxValue, TotalLayers = shape.Layers, AllLayers = true,
                EstimatedGpuBytes = shape.AllBytes + GpuPlanner.ComputeBytes * target.Shares.Count,
            }
            : PlanFor(settings, shape, target.Choice, installed.Id);
        return EstimateOf(installed, settings, count, plan);
    }

    private ModelMemoryEstimate EstimateOf(InstalledChatModel model, ChatSettings settings, int slots, GpuPlan? plan)
    {
        var cache = Shape(model, settings.ContextLength).KeyValueCacheBytes;
        var slotBytes = ChatModelResources.SlotBytes(cache);
        var total = ChatModelResources.EstimateBytes(model.SizeBytes, cache, slots);
        if (plan is not { UsesGpu: true }) return new ModelMemoryEstimate(total, 0, slotBytes, slots);
        // The GPU holds the offloaded layers with their caches; the CPU keeps the rest of the weights, the embeddings and the buffers.
        var share = plan.AllLayers || plan.TotalLayers <= 0 ? 1.0 : Math.Clamp(plan.GpuLayers / (double)(plan.TotalLayers + 1), 0, 1);
        var vram = plan.EstimatedGpuBytes;
        var ram = (long)(model.SizeBytes * (1 - share)) + (long)(slots * (double)cache * (1 - share)) + ChatModelResources.BaseOverheadBytes
                  + slots * ChatModelResources.PerContextBufferBytes;
        return new ModelMemoryEstimate(Math.Min(total, ram), vram, slotBytes, slots);
    }

    public BackendStatus GetStatus()
    {
        Entry? current;
        List<string> models;
        lock (entries)
        {
            current = primary;
            models = loaded.Values.Select(e => e.Model.Id).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        }
        return new BackendStatus
        {
            Provider = ProviderName, LoadedModel = current?.Model.Id, LoadedModels = models, LoadedAt = current?.LoadedAt, LastUsedAt = current?.LastUsed,
            ContextLength = contextLength, Threads = threads, GpuLayers = current?.Acceleration?.LayersOffloaded,
            NativeLibrary = NativeRuntimeTouched ? runtime.Native?.Description : null, NativeRuntimeLoaded = NativeRuntimeTouched, LastError = lastError,
            LastTokensPerSecond = lastTokensPerSecond, LastLoadMs = current?.LastLoadMs ?? lastLoadMs, Acceleration = current?.Acceleration,
        };
    }

    public Task<AccelerationStatus> DescribeAccelerationAsync(ChatSettings settings, ChatModelRef? model, bool probeGpu, CancellationToken cancellationToken) =>
        DescribeAsync(settings, model, probeGpu, includeLoaded: true, cancellationToken);

    private async Task<AccelerationStatus> DescribeAsync(ChatSettings settings, ChatModelRef? model, bool probeGpu, bool includeLoaded, CancellationToken cancellationToken)
    {
        Entry? entry = null;
        if (includeLoaded)
            lock (entries) entry = model is { } m && loaded.TryGetValue(m.Name, out var own) ? own : model is null ? primary : null;
        if (entry?.Acceleration is { } loadedStatus)
        {
            MeasureVideoMemory(entry);
            var current = entry.Acceleration ?? loadedStatus;
            // A failure after loading (device lost) applies to the next load.
            return current with
            {
                Mode = settings.GpuAcceleration, Devices = probe.Last?.Devices ?? current.Devices, Probed = probe.Last is not null, NvidiaVulkanReason = VulkanReason(runtime.Native),
                Reason = gpuFailure?.Reason ?? current.Reason, ReasonDetail = gpuFailure?.Detail ?? current.ReasonDetail, CanRetry = current.CanRetry || gpuFailure is not null,
            };
        }
        var installed = model is { } requested ? store.Find(requested.Name) : settings.DefaultModel is { } d && ChatModelRef.TryParse(d, out var parsed) && parsed.Provider == ProviderName
            ? store.Find(parsed.Name) : null;
        var shape = installed is null ? new ModelShape(0, 0, 0) : Shape(installed, settings.ContextLength);
        GpuPlan next;
        if (ShortCircuit(settings) is { } reason)
            next = new GpuPlan { Backend = GpuBackends.Cpu, TotalLayers = shape.Layers, Threads = GpuPlanner.Threads(settings.Threads, PhysicalCores(), false), Reason = reason.Reason, Detail = reason.Detail };
        else
        {
            var probed = probeGpu ? await ProbeGuardedAsync(false, cancellationToken) : probe.Last;
            var result = probed is null ? null : WithoutBlocked(probed, settings);
            next = result is null
                ? new GpuPlan { Backend = GpuBackends.Cpu, TotalLayers = shape.Layers, Threads = GpuPlanner.Threads(settings.Threads, PhysicalCores(), false) }
                : Remembered(GpuPlanner.Plan(settings, result, shape, PhysicalCores(), system: SystemMemoryProvider()), settings);
        }
        GpuSelfTest? known = null;
        if (next is { UsesGpu: true, Device: { } device })
        {
            known = selfTests.Find(GpuSelfTestStore.Key(device, next.AllLayers));
            if (known is { Passed: false }) next = Cpu(next, settings, known.Reason ?? GpuFallbackReasons.SelfTestFailed, known.Detail);
        }
        return new AccelerationStatus
        {
            Mode = settings.GpuAcceleration, Backend = next.Backend, Effective = false,
            DeviceName = next.Device?.Name, DeviceKind = next.Device?.Kind,
            LayersOffloaded = next.UsesGpu ? shape.Layers > 0 ? Math.Min(next.GpuLayers, shape.Layers + 1) : next.GpuLayers : 0, TotalLayers = shape.Layers > 0 ? shape.Layers + 1 : 0,
            VramTotalBytes = next.Device?.MemoryBytes, VramFreeBytes = next.Device?.FreeMemoryBytes,
            EstimatedVramBytes = next.UsesGpu && shape.WeightBytes > 0 ? next.EstimatedGpuBytes : null,
            Threads = settings.Threads > 0 ? settings.Threads : next.Threads, Reason = next.Reason, ReasonDetail = next.Detail,
            NativeLibrary = NativeRuntimeTouched ? runtime.Native?.Description : null, Devices = probe.Last?.Devices ?? [], Probed = probe.Last is not null, NvidiaVulkanReason = VulkanReason(NativeRuntimeTouched ? runtime.Native : null),
            SelfTest = known, CanRetry = CanRetry(next.Reason),
        };
    }

    public async Task<AccelerationStatus> RetryGpuAsync(ChatSettings settings, CancellationToken cancellationToken)
    {
        guard.Reset();
        selfTests.Clear();
        gpuFailure = null;
        // The loaded models keep running; each plans again at its next load.
        lock (entries)
        {
            foreach (var entry in loaded.Values) entry.SettingsKey = "retry";
        }
        if (settings.GpuAcceleration == GpuAccelerationModes.Auto && runtime.GpuBuildAvailable) await ProbeGuardedAsync(true, cancellationToken);
        return await DescribeAsync(settings, null, false, includeLoaded: false, cancellationToken);
    }

    public GpuPlan? PlanFor(ChatSettings settings, ModelShape shape) => PlanFor(settings, shape, null, null);

    /// <summary>The plan for a device choice, with each GPU's free memory shared with the loaded models (except <paramref name="model"/>'s own).</summary>
    private GpuPlan? PlanFor(ChatSettings settings, ModelShape shape, DeviceChoice? choice, string? model)
    {
        if (choice is { CpuOnly: true })
            return new GpuPlan { Backend = GpuBackends.Cpu, TotalLayers = shape.Layers, Threads = GpuPlanner.Threads(settings.Threads, PhysicalCores(), false), Reason = GpuFallbackReasons.PinnedCpu };
        if (ShortCircuit(settings) is not null || probe.Last is not { } last) return null;
        var next = GpuPlanner.Plan(settings, Adjusted(WithoutBlocked(last, settings, choice?.Device), model), shape, PhysicalCores(), system: SystemMemoryProvider(), choice: choice);
        return next is { UsesGpu: true, Device: { } device } && selfTests.Find(GpuSelfTestStore.Key(device, next.AllLayers)) is { Passed: false } failed
            ? Cpu(next, settings, failed.Reason ?? GpuFallbackReasons.SelfTestFailed, failed.Detail) : next;
    }

    /// <summary>
    /// The automatic threads: about the physical cores (llama.cpp is slower with hyper-threads), estimated as half of the logical processors
    /// (all of them with 4 or fewer), at least 1, at most 32. The Threads hint of the AI models page shows this number.
    /// </summary>
    public static int DefaultThreads() => Math.Clamp(Environment.ProcessorCount > 4 ? Environment.ProcessorCount / 2 : Environment.ProcessorCount, 1, 32);

    private static int PhysicalCores() => DefaultThreads();

    private ChatCatalogModel? Catalog(InstalledChatModel model) => model.CatalogId is { } id ? ChatModelCatalog.Find(id, options.AdditionalCatalog) : null;

    /// <summary>The model's layers and cache: catalog figures, else the GGUF header, else unknown layers (offloaded only as a whole).</summary>
    public ModelShape Shape(InstalledChatModel model, int context)
    {
        if (Catalog(model) is { Layers: > 0 } catalog) return ModelShape.Of(catalog, model.SizeBytes, context);
        var header = File.Exists(model.FilePath) ? GgufHeader.TryRead(model.FilePath) : null;
        return ModelShape.Of(model.SizeBytes, header is { ContextLength: > 0 } ? Math.Min(context, header.ContextLength) : context, header?.Layers ?? 0,
            header?.KeyValueHeads ?? 0, header?.HeadDimension ?? 0);
    }

    private long Estimate(InstalledChatModel model, int context) =>
        Catalog(model) is { } catalog ? ChatModelResources.EstimateBytes(catalog with { SizeBytes = model.SizeBytes }, context)
            : ChatModelResources.EstimateBytes(model.SizeBytes, context);

    /// <summary>The estimate with <paramref name="slots"/> parallel chats (one slot: <see cref="Estimate"/>).</summary>
    private long EstimateBytes(InstalledChatModel model, int context, int slots) =>
        slots <= 1 ? Estimate(model, context) : ChatModelResources.EstimateBytes(model.SizeBytes + (Catalog(model)?.Projector?.SizeBytes ?? 0), Shape(model, context).KeyValueCacheBytes, slots);

    private string? ResourceWarning(InstalledChatModel model, ChatSettings settings)
    {
        var estimate = Estimate(model, settings.ContextLength);
        var available = AvailableMemoryBytes;
        if (estimate > available) return $"Needs about {Gb(estimate)} of memory; only {Gb(available)} are available.";
        if (estimate > available * 0.75) return $"Needs about {Gb(estimate)} of {Gb(available)} memory; other workloads may slow it down.";
        return null;
    }

    private static string Gb(long bytes) => (bytes / 1024.0 / 1024 / 1024).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";

    public void Dispose()
    {
        lock (entries)
        {
            foreach (var entry in loaded.Values) entry.Session.Dispose();
            loaded.Clear();
            primary = null;
        }
        // A normal shutdown during a GPU step is not a driver failure.
        guard.Abandon();
        loadLock.Dispose();
    }

    /// <summary>A loaded model: its weights, where they run, and its generations (guarded by <see cref="entries"/>).</summary>
    private sealed class Entry
    {
        public required InstalledChatModel Model { get; init; }
        /// <summary>The instance of the model (<see cref="ModelInstances.Default"/> unless a placement plugin created replicas).</summary>
        public string InstanceId { get; init; } = ModelInstances.Default;
        /// <summary>Where the instance was asked to run.</summary>
        public InstanceTarget Target { get; init; } = InstanceTarget.Automatic;
        public string TargetKey => Target.Key;
        public string Key => EntryKey(Model.Id, InstanceId);
        /// <summary>The asked-for GPU could not be used (reason, detail): the automatic placement was loaded.</summary>
        public (string Reason, string Detail)? Notice { get; init; }
        /// <summary>The devices of a layer split (empty for one device).</summary>
        public IReadOnlyList<SplitPart> Split { get; init; } = [];
        /// <summary>The stable id of the GPU in use.</summary>
        public string? DeviceId { get; set; }
        public required ILlamaModel Session { get; set; }
        /// <summary><see cref="LoadKey"/> of the load; null or another value: loaded again when idle.</summary>
        public string? SettingsKey { get; set; }
        public int Slots { get; init; } = 1;
        public int ContextLength { get; init; }
        public DateTimeOffset LoadedAt { get; set; }
        public DateTimeOffset LastUsed { get; set; }
        public GpuPlan? Plan { get; set; }
        public AccelerationStatus? Acceleration { get; set; }
        public GpuSelfTest? SelfTest { get; init; }
        public string? DeviceName { get; set; }
        public long? FreeBeforeLoad { get; set; }
        /// <summary>Video memory the load took (measured).</summary>
        public long? VramAtLoad { get; set; }
        public long LoadSequence { get; set; }
        public int Active { get; set; }
        public double? LastTokensPerSecond { get; set; }
        public int? LastLoadMs { get; set; }
        public ModelMemoryEstimate? Estimate { get; set; }
    }

    /// <summary>A device of a split: the probed GPU, its share and the ggml device.</summary>
    private sealed record SplitPart(GpuDevice Device, double Ratio, LlamaDevice Ggml);
}
