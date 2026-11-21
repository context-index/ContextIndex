using System.Diagnostics;
using System.Runtime.CompilerServices;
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

    /// <summary>Total memory available to the process (physical memory or the container limit).</summary>
    public static long AvailableMemoryBytes => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

    /// <summary>The system memory for the integrated-GPU cap and the memory budget (replaceable in tests).</summary>
    public Func<SystemMemory> SystemMemoryProvider { get; set; } = SystemMemory.Current;

    public SystemMemory Memory() => SystemMemoryProvider();

    public Task<IReadOnlyList<ChatModelOption>> ListModelsAsync(ChatSettings settings, CancellationToken cancellationToken)
    {
        IReadOnlyList<ChatModelOption> models = store.List().Select(m => new ChatModelOption
        {
            Ref = m.Ref, DisplayName = m.DisplayName, Provider = ProviderName, Available = true,
            ContextLength = Catalog(m)?.ContextLength, ResourceWarning = ResourceWarning(m, settings),
            Reasoning = CapabilitiesOf(m).Reasoning, ReasoningSwitch = CapabilitiesOf(m).ReasoningSwitch, Tools = CapabilitiesOf(m).Tools,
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
        var entry = await AcquireAsync(model, request.Settings, null, stats, cancellationToken);
        var stopwatch = Stopwatch.StartNew();
        long firstToken = 0;
        try
        {
            var current = entry.Session;
            var prompt = current.ApplyTemplate(request.Messages);
            for (var attempt = 0; ; attempt++)
            {
                var gpu = entry.Plan?.UsesGpu == true;
                var threadCount = request.Settings.Threads > 0 ? request.Settings.Threads : SharedThreads(entry);
                threads = threadCount;
                contextLength = request.Settings.ContextLength;
                stats.Accelerator = GpuNames.Accelerator(gpu ? GpuBackends.Vulkan : GpuBackends.Cpu, entry.DeviceName);
                var tokens = current.GenerateAsync(prompt, new LlamaGenerateOptions(request.Settings.ContextLength, threadCount, gpu), request, stats, cancellationToken)
                    .GetAsyncEnumerator(cancellationToken);
                var retryOnCpu = false;
                // A driver that takes the process down while generating leaves the marker: the next start uses the CPU.
                if (gpu) guard.Begin("generate");
                try
                {
                    while (true)
                    {
                        try
                        {
                            if (!await tokens.MoveNextAsync()) break;
                        }
                        catch (Exception ex) when (gpu && ex is not OperationCanceledException)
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
                prompt = current.ApplyTemplate(request.Messages);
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
    private async Task<Entry> AcquireAsync(InstalledChatModel model, ChatSettings settings, int? slots, GenerationStats stats, CancellationToken cancellationToken)
    {
        var key = LoadKey(settings);
        bool Usable(Entry e) => e.Session.Path == model.FilePath && (e.Active > 0 || (e.SettingsKey == key && (slots is null || slots == e.Slots)));
        lock (entries)
        {
            if (loaded.TryGetValue(model.Id, out var fast) && Usable(fast))
            {
                fast.Active++;
                return fast;
            }
        }
        await loadLock.WaitAsync(cancellationToken);
        try
        {
            Entry? existing;
            lock (entries)
            {
                if (loaded.TryGetValue(model.Id, out existing) && Usable(existing))
                {
                    existing.Active++;
                    return existing;
                }
                if (existing is not null) RemoveLocked(existing);
            }
            existing?.Session.Dispose();
            var count = Math.Max(1, slots ?? existing?.Slots ?? 1);
            var estimate = EstimateBytes(model, settings.ContextLength, count);
            if (estimate > AvailableMemoryBytes)
                throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
                    $"about {Gb(estimate)} of memory needed, {Gb(AvailableMemoryBytes)} available"));
            var stopwatch = Stopwatch.StartNew();
            var entry = await LoadCoreAsync(model, settings, count, cancellationToken);
            entry.LastLoadMs = lastLoadMs = (int)stopwatch.ElapsedMilliseconds;
            stats.LoadMs = entry.LastLoadMs.Value;
            logger.LogInformation("Chat model {Model} loaded in {Ms} ms ({Native}; {Backend}{Device}, {Layers} of {Total} layers on the GPU, {Threads} threads, {Slots} parallel{Reason})",
                model.Id, entry.LastLoadMs, runtime.Native?.Description ?? "native library", entry.Plan?.Backend, entry.DeviceName is null ? "" : " " + entry.DeviceName,
                entry.Acceleration?.LayersOffloaded, entry.Acceleration?.TotalLayers, entry.Plan?.Threads, count,
                entry.Plan?.Reason is { } reason ? $"; {reason}: {entry.Plan.Detail}" : "");
            lock (entries)
            {
                entry.Active++;
                loaded[model.Id] = entry;
                primary = entry;
            }
            return entry;
        }
        finally
        {
            loadLock.Release();
        }
    }

    private void RemoveLocked(Entry entry)
    {
        loaded.Remove(entry.Model.Id);
        if (ReferenceEquals(primary, entry)) primary = loaded.Values.OrderByDescending(e => e.LoadSequence).FirstOrDefault();
    }

    /// <summary>Plans, initializes the native runtime once, loads the model, runs the self-test once per device; any GPU failure loads on the CPU.</summary>
    private async Task<Entry> LoadCoreAsync(InstalledChatModel model, ChatSettings settings, int slots, CancellationToken cancellationToken)
    {
        // Every parallel chat has its own key/value cache: the GPU must hold the cache of all of them.
        var shape = WithSlots(Shape(model, settings.ContextLength), slots);
        var (next, probed) = await PlanAsync(settings, shape, cancellationToken);
        NativeRuntimeTouched = true;
        LlamaNativeInfo native;
        try
        {
            if (runtime.Native is { } existing) native = existing;
            else
            {
                // The Vulkan build is chosen whenever a usable GPU exists (even if this model does not fit), so that later models can use it
                // without a restart; every usable GPU is made visible, the device is chosen per load.
                var usable = next.Reason is GpuFallbackReasons.Off or GpuFallbackReasons.NoBackend or GpuFallbackReasons.PreviousAttemptFailed or GpuFallbackReasons.DeviceLost
                    ? [] : probed?.Devices.Where(d => d.Supported && selfTests.Blocked(d) is null).Select(d => d.Index).ToList() ?? [];
                var preferVulkan = usable.Count > 0;
                if (preferVulkan) guard.Begin("native");
                try { native = runtime.Initialize(preferVulkan, usable, logger); }
                finally { if (preferVulkan) guard.Complete(); }
                if (preferVulkan && !native.Vulkan) logger.LogWarning("The Vulkan build of llama.cpp could not be loaded; the CPU build is used ({Native})", native.Description);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            lastError = ex.Message;
            logger.LogError(ex, "Loading the native llama.cpp runtime failed");
            throw Unavailable(model, ex);
        }

        LlamaDevice? target = null;
        long? free = null;
        if (next.UsesGpu)
        {
            if (!native.Vulkan)
                next = Cpu(next, settings, GpuFallbackReasons.LibraryFailed, $"The Vulkan build could not be loaded; native runtime: {native.Description}.");
            else if ((target = MapDevice(native, next.Device!)) is null)
                next = Cpu(next, settings, GpuFallbackReasons.DeviceInitFailed,
                    $"llama.cpp's Vulkan backend lists {string.Join(", ", native.Devices.Where(d => d.IsVulkan).Select(d => $"{d.Name} ({d.Description})").DefaultIfEmpty("no GPU"))}.");
            else
            {
                // The device's free memory now (other models took some), minus the cache the other models' parallel chats still need there.
                free = Math.Max(0, LiveFree(target) - PendingGpuBytes(target.Description));
                if (settings.GpuLayers == 0 && free > 0)
                {
                    // ggml's own budget of the device (after its initialization) is more accurate than the probe's.
                    var refined = GpuPlanner.Plan(settings, probed, shape, PhysicalCores(), free, SystemMemoryProvider());
                    next = refined.UsesGpu ? refined with { Device = next.Device, Reason = next.Reason ?? refined.Reason, Detail = next.Detail ?? refined.Detail } : refined;
                    if (!next.UsesGpu) target = null;
                }
            }
        }

        GpuSelfTest? selfTest = null;
        var freeBeforeLoad = target is null ? null : (long?)LiveFree(target);
        ILlamaModel session;
        if (next.UsesGpu && target is not null)
        {
            var key = GpuSelfTestStore.Key(next.Device!, next.AllLayers);
            var known = selfTests.Find(key);
            if (known is { Passed: false })
            {
                selfTest = known;
                next = Cpu(next, settings, known.Reason ?? GpuFallbackReasons.SelfTestFailed, known.Detail);
                target = null;
                session = await LoadOnCpuAsync(model, cancellationToken);
            }
            else
            {
                ILlamaModel? onGpu = null;
                guard.Begin("load");
                try
                {
                    onGpu = await runtime.LoadAsync(new LlamaLoadOptions(model.FilePath, next.GpuLayers, target.Name), logger, cancellationToken);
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
                    selfTest = known ?? await SelfTestAsync(onGpu, model, next, settings, cancellationToken);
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
                session = onGpu ?? await LoadOnCpuAsync(model, cancellationToken);
            }
        }
        else session = await LoadOnCpuAsync(model, cancellationToken);

        var entry = new Entry
        {
            Model = model, Session = session, SettingsKey = LoadKey(settings), Slots = slots, LoadedAt = DateTimeOffset.UtcNow, LastUsed = DateTimeOffset.UtcNow,
            SelfTest = selfTest, FreeBeforeLoad = target is null ? null : freeBeforeLoad, LoadSequence = Interlocked.Increment(ref loadSequence),
            ContextLength = settings.ContextLength,
        };
        Apply(entry, next, settings, session, target, native, free);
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
            return loaded.Values.Where(e => e.Plan is { UsesGpu: true } && string.Equals(e.DeviceName, device, StringComparison.OrdinalIgnoreCase))
                .Sum(e => Math.Max(0, e.Plan!.EstimatedGpuBytes - (e.VramAtLoad ?? 0)));
    }

    private static ModelShape WithSlots(ModelShape shape, int slots) => slots <= 1 ? shape : shape with { KeyValueCacheBytes = shape.KeyValueCacheBytes * slots };

    /// <summary>
    /// A short greedy generation on the GPU and then on the CPU (the same weights loaded a second time, memory-mapped): the GPU is kept unless
    /// it failed or generated clearly slower (<see cref="GpuSelfTest.Tolerance"/>). A CPU measurement that fails keeps the working GPU.
    /// </summary>
    private async Task<GpuSelfTest> SelfTestAsync(ILlamaModel onGpu, InstalledChatModel model, GpuPlan next, ChatSettings settings, CancellationToken cancellationToken)
    {
        var device = next.Device?.Name ?? "GPU";
        var messages = new List<ChatPromptMessage> { new(ChatPromptMessage.User, SelfTestQuestion) };
        var request = new GenerationRequest
        {
            Model = new ChatModelRef(ProviderName, model.Id), Messages = messages, Temperature = 0, MaxOutputTokens = SelfTestTokens, Settings = settings, Seed = 1,
            TopK = 1, RepeatPenalty = 1,
        };
        double gpuSpeed;
        guard.Begin("self-test");
        try
        {
            gpuSpeed = await MeasureAsync(onGpu, messages, request, new LlamaGenerateOptions(1024, next.Threads, true), cancellationToken);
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
        double cpuSpeed = 0;
        try
        {
            using var onCpu = await runtime.LoadAsync(new LlamaLoadOptions(model.FilePath, 0, null), logger, cancellationToken);
            cpuSpeed = await MeasureAsync(onCpu, messages, request, new LlamaGenerateOptions(1024, GpuPlanner.Threads(settings.Threads, PhysicalCores(), false), false), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The CPU part of the GPU self-test failed; keeping the GPU");
        }
        var result = GpuSelfTest.Compare(device, next.AllLayers, Math.Round(gpuSpeed, 1), Math.Round(cpuSpeed, 1)) with { Model = model.Id };
        logger.LogInformation("GPU self-test on {Device}: {Gpu:0.0} tokens/s on the GPU, {Cpu:0.0} tokens/s on the CPU: {Verdict}", device, gpuSpeed, cpuSpeed,
            result.Passed ? "GPU" : "CPU");
        return result;
    }

    /// <summary>Generated tokens per second after the first token (the first one includes the prompt), measured with <see cref="time"/>.</summary>
    private async Task<double> MeasureAsync(ILlamaModel model, IReadOnlyList<ChatPromptMessage> messages, GenerationRequest request, LlamaGenerateOptions generate,
        CancellationToken cancellationToken)
    {
        var prompt = model.ApplyTemplate(messages);
        var stats = new GenerationStats();
        var started = time.GetTimestamp();
        double first = -1;
        var count = 0;
        await foreach (var _ in model.GenerateAsync(prompt, generate, request, stats, cancellationToken))
        {
            count++;
            if (first < 0) first = time.GetElapsedTime(started).TotalSeconds;
        }
        var elapsed = time.GetElapsedTime(started).TotalSeconds;
        if (count >= 3 && elapsed - first > 0) return (count - 1) / (elapsed - first);
        return elapsed > 0 ? count / elapsed : 0;
    }

    private async Task<ILlamaModel> LoadOnCpuAsync(InstalledChatModel model, CancellationToken cancellationToken)
    {
        try
        {
            return await runtime.LoadAsync(new LlamaLoadOptions(model.FilePath, 0, null), logger, cancellationToken);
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
        if (!runtime.VulkanBuildAvailable) return (GpuFallbackReasons.NoBackend, $"This build contains no Vulkan backend for {LlamaNativeRuntime.NativeRid}.");
        if (gpuFailure is { } failure) return (failure.Reason, failure.Detail);
        if (guard.PreviousAttemptFailed) return (GpuFallbackReasons.PreviousAttemptFailed, $"An earlier GPU step ({guard.PreviousStage ?? "unknown"}) did not complete: the process ended during it.");
        if (runtime.Native is { Vulkan: false } cpuOnly) return (GpuFallbackReasons.RestartRequired, $"This process runs the CPU build ({cpuOnly.Description}).");
        return null;
    }

    /// <summary>The plan before loading: the short-circuit reasons, otherwise the GPU is probed (guarded) and <see cref="GpuPlanner"/> decides.</summary>
    private async Task<(GpuPlan Plan, GpuProbeResult? Probe)> PlanAsync(ChatSettings settings, ModelShape shape, CancellationToken cancellationToken)
    {
        if (ShortCircuit(settings) is { } reason)
            return (new GpuPlan
            {
                Backend = GpuBackends.Cpu, TotalLayers = shape.Layers, Threads = GpuPlanner.Threads(settings.Threads, PhysicalCores(), false), Reason = reason.Reason,
                Detail = reason.Detail,
            }, null);
        var result = WithoutBlocked(await ProbeGuardedAsync(false, cancellationToken), settings);
        return (Remembered(GpuPlanner.Plan(settings, result, shape, PhysicalCores(), system: SystemMemoryProvider()), settings), result);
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
    private GpuProbeResult WithoutBlocked(GpuProbeResult result, ChatSettings settings)
    {
        var blocked = result.Devices.Select(d => (Device: d, Test: selfTests.Blocked(d))).Where(b => b.Test is not null).ToList();
        if (blocked.Count == 0) return result;
        var kept = result.Devices.Where(d => blocked.All(b => b.Device.Index != d.Index)
                                             || string.Equals(d.Name, settings.GpuDevice, StringComparison.OrdinalIgnoreCase)).ToList();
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
        var vulkan = native.Devices.Where(d => d.IsVulkan).ToList();
        bool SameName(LlamaDevice d) => string.Equals(d.Description.Trim(), device.Name.Trim(), StringComparison.OrdinalIgnoreCase);
        var position = native.VisibleVulkanDevices.ToList().IndexOf(device.Index);
        if (position >= 0 && vulkan.FirstOrDefault(d => d.Name.Equals("Vulkan" + position, StringComparison.OrdinalIgnoreCase)) is { } byPosition && SameName(byPosition))
            return byPosition;
        return vulkan.FirstOrDefault(SameName);
    }

    /// <summary>Records the effective state of a loaded model.</summary>
    private void Apply(Entry entry, GpuPlan next, ChatSettings settings, ILlamaModel session, LlamaDevice? target, LlamaNativeInfo native, long? free)
    {
        entry.Plan = next;
        var layers = session.LayerCount > 0 ? session.LayerCount : next.TotalLayers;
        var total = layers > 0 ? layers + 1 : 0;
        entry.DeviceName = next.UsesGpu ? next.Device?.Name ?? target?.Description : null;
        long? used = null;
        if (next.UsesGpu && entry.FreeBeforeLoad is { } before && target is not null && runtime.Devices().FirstOrDefault(d => d.Name == target.Name) is { FreeBytes: > 0 } now)
            used = Math.Max(0, before - now.FreeBytes);
        entry.VramAtLoad = used;
        entry.Acceleration = new AccelerationStatus
        {
            Mode = settings.GpuAcceleration, Backend = next.UsesGpu ? GpuBackends.Vulkan : GpuBackends.Cpu, Effective = true, DeviceName = entry.DeviceName ?? next.Device?.Name,
            DeviceKind = next.Device?.Kind,
            LayersOffloaded = next.UsesGpu ? total > 0 ? Math.Min(next.GpuLayers, total) : next.GpuLayers : 0, TotalLayers = total,
            VramTotalBytes = target?.TotalBytes is > 0 ? target.TotalBytes : next.Device?.MemoryBytes,
            VramFreeBytes = target is null ? null : free ?? target.FreeBytes, EstimatedVramBytes = next.UsesGpu ? next.EstimatedGpuBytes : null, VramUsedBytes = used,
            Threads = settings.Threads > 0 ? settings.Threads : next.Threads, Reason = next.Reason, ReasonDetail = next.Detail, NativeLibrary = native.Description,
            Devices = probe.Last?.Devices ?? [], Probed = probe.Last is not null, SelfTest = entry.SelfTest, CanRetry = CanRetry(next.Reason),
        };
        entry.Estimate = EstimateOf(entry.Model, settings, entry.Slots, next);
    }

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
            var target = runtime.Devices().FirstOrDefault(d => d.IsVulkan && string.Equals(d.Description, entry.DeviceName, StringComparison.OrdinalIgnoreCase));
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
            var session = await LoadOnCpuAsync(model, cancellationToken);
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

    public async Task<ModelPlacement> LoadModelAsync(ChatModelRef model, ChatSettings settings, int slots, CancellationToken cancellationToken)
    {
        var installed = store.Find(model.Name)
                        ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelNotInstalled, model));
        var entry = await AcquireAsync(installed, settings, Math.Max(1, slots), new GenerationStats(), cancellationToken);
        Release(entry);
        return PlacementOf(entry);
    }

    public async Task UnloadModelAsync(ChatModelRef model)
    {
        await loadLock.WaitAsync();
        try
        {
            Entry? entry;
            lock (entries) loaded.TryGetValue(model.Name, out entry);
            if (entry is null) return;
            await DrainAsync(entry);
            lock (entries) RemoveLocked(entry);
            entry.Session.Dispose();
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

    public ModelPlacement? Placement(ChatModelRef model)
    {
        Entry? entry;
        lock (entries) loaded.TryGetValue(model.Name, out entry);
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
        if (entry is { Estimate: { } known } && entry.Slots == Math.Max(1, slots) && entry.SettingsKey == LoadKey(settings)) return known;
        var shape = WithSlots(Shape(installed, settings.ContextLength), Math.Max(1, slots));
        return EstimateOf(installed, settings, Math.Max(1, slots), PlanFor(settings, shape));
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
        var ram = (long)(model.SizeBytes * (1 - share)) + (long)(slots * cache * (1 - share)) + ChatModelResources.BaseOverheadBytes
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
            models = loaded.Keys.Order(StringComparer.Ordinal).ToList();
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
                Mode = settings.GpuAcceleration, Devices = probe.Last?.Devices ?? current.Devices, Probed = probe.Last is not null,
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
            Mode = settings.GpuAcceleration, Backend = next.UsesGpu ? GpuBackends.Vulkan : GpuBackends.Cpu, Effective = false,
            DeviceName = next.Device?.Name, DeviceKind = next.Device?.Kind,
            LayersOffloaded = next.UsesGpu ? shape.Layers > 0 ? Math.Min(next.GpuLayers, shape.Layers + 1) : next.GpuLayers : 0, TotalLayers = shape.Layers > 0 ? shape.Layers + 1 : 0,
            VramTotalBytes = next.Device?.MemoryBytes, VramFreeBytes = next.Device?.FreeMemoryBytes,
            EstimatedVramBytes = next.UsesGpu && shape.WeightBytes > 0 ? next.EstimatedGpuBytes : null,
            Threads = settings.Threads > 0 ? settings.Threads : next.Threads, Reason = next.Reason, ReasonDetail = next.Detail,
            NativeLibrary = NativeRuntimeTouched ? runtime.Native?.Description : null, Devices = probe.Last?.Devices ?? [], Probed = probe.Last is not null,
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
        if (settings.GpuAcceleration == GpuAccelerationModes.Auto && runtime.VulkanBuildAvailable) await ProbeGuardedAsync(true, cancellationToken);
        return await DescribeAsync(settings, null, false, includeLoaded: false, cancellationToken);
    }

    public GpuPlan? PlanFor(ChatSettings settings, ModelShape shape)
    {
        if (ShortCircuit(settings) is not null || probe.Last is not { } last) return null;
        var next = GpuPlanner.Plan(settings, WithoutBlocked(last, settings), shape, PhysicalCores(), system: SystemMemoryProvider());
        return next is { UsesGpu: true, Device: { } device } && selfTests.Find(GpuSelfTestStore.Key(device, next.AllLayers)) is { Passed: false } failed
            ? Cpu(next, settings, failed.Reason ?? GpuFallbackReasons.SelfTestFailed, failed.Detail) : next;
    }

    /// <summary>Physical cores (llama.cpp is slower with hyper-threads), at least 1, at most 32.</summary>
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
        slots <= 1 ? Estimate(model, context) : ChatModelResources.EstimateBytes(model.SizeBytes, Shape(model, context).KeyValueCacheBytes, slots);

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
}
