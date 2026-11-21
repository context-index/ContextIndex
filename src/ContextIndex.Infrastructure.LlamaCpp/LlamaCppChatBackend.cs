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
/// One model is held in memory for the whole process; it is loaded for the first generation, switched only when no generation uses it, and
/// unloaded after <see cref="ChatSettings.IdleUnloadMinutes"/> of inactivity or on request. Until the first generation neither the LLamaSharp
/// assembly nor the native library is loaded; the GPU is probed only for a load or an administrator's status view of an enabled chat.
/// </summary>
public sealed class LlamaCppChatBackend : IChatBackend, IAcceleratedBackend, IDisposable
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
    private readonly SemaphoreSlim loadLock = new(1, 1);
    private readonly Timer idleTimer;
    private ILlamaModel? session;
    private string? loadedModelId;
    private string? loadedKey;
    private DateTimeOffset? loadedAt;
    private DateTimeOffset lastUsed = DateTimeOffset.UtcNow;
    private int active;
    private int idleMinutes = 30;
    private string? lastError;
    private double? lastTokensPerSecond;
    private int? lastLoadMs;
    private int? contextLength;
    private int? threads;
    private GpuPlan? plan;
    private AccelerationStatus? acceleration;
    private GpuSelfTest? selfTest;
    private string? deviceName;
    private long? freeBeforeLoad;
    /// <summary>A GPU failure during an answer: the CPU is used until an administrator retries.</summary>
    private (string Reason, string Detail)? gpuFailure;

    public LlamaCppChatBackend(IChatModelStore store, ChatOptions options, ILogger<LlamaCppChatBackend> logger, ILlamaRuntime runtime, IGpuProbe probe)
    {
        this.store = store;
        this.options = options;
        this.logger = logger;
        this.runtime = runtime;
        this.probe = probe;
        guard = new GpuInitGuard(store.ModelsDirectory);
        selfTests = new GpuSelfTestStore(store.ModelsDirectory);
        idleTimer = new Timer(_ => _ = UnloadIfIdleAsync(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public string Provider => ProviderName;

    /// <summary>True once this instance initialized the native runtime (tests assert that startup and status calls never do).</summary>
    public bool NativeRuntimeTouched { get; private set; }

    /// <summary>Total memory available to the process (physical memory or the container limit).</summary>
    public static long AvailableMemoryBytes => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

    /// <summary>The system memory for the integrated-GPU cap (replaceable in tests).</summary>
    public Func<SystemMemory> SystemMemoryProvider { get; set; } = SystemMemory.Current;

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
        if (session is { } current && loadedModelId == model.Name)
        {
            try { return current.CountTokens(text); }
            catch (ObjectDisposedException) { }
        }
        return TokenEstimator.Estimate(text);
    }

    public async IAsyncEnumerable<string> GenerateAsync(GenerationRequest request, GenerationStats stats, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var model = store.Find(request.Model.Name)
                    ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelNotInstalled, request.Model));
        idleMinutes = request.Settings.IdleUnloadMinutes;
        var current = await AcquireAsync(model, request.Settings, stats, cancellationToken);
        var stopwatch = Stopwatch.StartNew();
        long firstToken = 0;
        try
        {
            var prompt = current.ApplyTemplate(request.Messages);
            for (var attempt = 0; ; attempt++)
            {
                var gpu = plan?.UsesGpu == true;
                var threadCount = request.Settings.Threads > 0 ? request.Settings.Threads : plan?.Threads ?? DefaultThreads();
                threads = threadCount;
                contextLength = request.Settings.ContextLength;
                stats.Accelerator = GpuNames.Accelerator(gpu ? GpuBackends.Vulkan : GpuBackends.Cpu, deviceName);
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
                            loadedKey = null;
                            lastError = detail;
                            throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
                                $"the GPU failed during this answer ({detail}); the next answer runs on the CPU"));
                        }
                        if (firstToken == 0)
                        {
                            firstToken = stopwatch.ElapsedMilliseconds;
                            MeasureVideoMemory();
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
                current = await FallBackToCpuAsync(model, request.Settings, GpuFallbackReasons.LoadFailed, "Generating on the GPU failed before the first token.", cancellationToken);
                prompt = current.ApplyTemplate(request.Messages);
            }
            var generationMs = stopwatch.ElapsedMilliseconds - firstToken;
            if (stats.CompletionTokens > 1 && generationMs > 0) lastTokensPerSecond = Math.Round((stats.CompletionTokens - 1) * 1000.0 / generationMs, 1);
            if (gpuFailure is null) lastError = null;
        }
        finally
        {
            lastUsed = DateTimeOffset.UtcNow;
            Interlocked.Decrement(ref active);
        }
    }

    /// <summary>The model's settings that need a new load when they change (backend, device, layers, context: what fits on the GPU).</summary>
    private static string LoadKey(ChatSettings settings) => $"{settings.GpuAcceleration}|{settings.GpuDevice}|{settings.GpuLayers}|{settings.ContextLength}";

    /// <summary>Loads (or switches to) the model, waiting until no generation uses another model; counts the caller as active.</summary>
    private async Task<ILlamaModel> AcquireAsync(InstalledChatModel model, ChatSettings settings, GenerationStats stats, CancellationToken cancellationToken)
    {
        await loadLock.WaitAsync(cancellationToken);
        try
        {
            if (session is { } current && loadedModelId == model.Id && current.Path == model.FilePath && loadedKey == LoadKey(settings))
            {
                Interlocked.Increment(ref active);
                return current;
            }
            // Never switch models under a running generation.
            while (Volatile.Read(ref active) > 0) await Task.Delay(50, cancellationToken);
            UnloadCore();
            var estimate = Estimate(model, settings.ContextLength);
            if (estimate > AvailableMemoryBytes)
                throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
                    $"about {Gb(estimate)} of memory needed, {Gb(AvailableMemoryBytes)} available"));
            var stopwatch = Stopwatch.StartNew();
            var loaded = await LoadCoreAsync(model, settings, cancellationToken);
            lastLoadMs = (int)stopwatch.ElapsedMilliseconds;
            stats.LoadMs = lastLoadMs.Value;
            logger.LogInformation("Chat model {Model} loaded in {Ms} ms ({Native}; {Backend}{Device}, {Layers} of {Total} layers on the GPU, {Threads} threads{Reason})",
                model.Id, lastLoadMs, runtime.Native?.Description ?? "native library", plan?.Backend, deviceName is null ? "" : " " + deviceName,
                acceleration?.LayersOffloaded, acceleration?.TotalLayers, plan?.Threads, plan?.Reason is { } reason ? $"; {reason}: {plan.Detail}" : "");
            Interlocked.Increment(ref active);
            return loaded;
        }
        finally
        {
            loadLock.Release();
        }
    }

    /// <summary>Plans, initializes the native runtime once, loads the model, runs the self-test once per device; any GPU failure loads on the CPU.</summary>
    private async Task<ILlamaModel> LoadCoreAsync(InstalledChatModel model, ChatSettings settings, CancellationToken cancellationToken)
    {
        var shape = Shape(model, settings.ContextLength);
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
        if (next.UsesGpu)
        {
            if (!native.Vulkan)
                next = Cpu(next, settings, GpuFallbackReasons.LibraryFailed, $"The Vulkan build could not be loaded; native runtime: {native.Description}.");
            else if ((target = MapDevice(native, next.Device!)) is null)
                next = Cpu(next, settings, GpuFallbackReasons.DeviceInitFailed,
                    $"llama.cpp's Vulkan backend lists {string.Join(", ", native.Devices.Where(d => d.IsVulkan).Select(d => $"{d.Name} ({d.Description})").DefaultIfEmpty("no GPU"))}.");
            else if (settings.GpuLayers == 0 && target.FreeBytes > 0)
            {
                // ggml's own budget of the device (after its initialization) is more accurate than the probe's.
                var refined = GpuPlanner.Plan(settings, probed, shape, PhysicalCores(), target.FreeBytes, SystemMemoryProvider());
                next = refined.UsesGpu ? refined with { Device = next.Device, Reason = next.Reason ?? refined.Reason, Detail = next.Detail ?? refined.Detail } : refined;
                if (!next.UsesGpu) target = null;
            }
        }

        selfTest = null;
        freeBeforeLoad = target?.FreeBytes;
        ILlamaModel loaded;
        if (next.UsesGpu && target is not null)
        {
            var key = GpuSelfTestStore.Key(next.Device!, next.AllLayers);
            var known = selfTests.Find(key);
            if (known is { Passed: false })
            {
                selfTest = known;
                next = Cpu(next, settings, known.Reason ?? GpuFallbackReasons.SelfTestFailed, known.Detail);
                target = null;
                loaded = await LoadOnCpuAsync(model, cancellationToken);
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
                loaded = onGpu ?? await LoadOnCpuAsync(model, cancellationToken);
            }
        }
        else loaded = await LoadOnCpuAsync(model, cancellationToken);

        session = loaded;
        loadedModelId = model.Id;
        loadedKey = LoadKey(settings);
        loadedAt = DateTimeOffset.UtcNow;
        Apply(next, settings, loaded, target, native);
        return loaded;
    }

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

    /// <summary>Generated tokens per second after the first token (the first one includes the prompt).</summary>
    private static async Task<double> MeasureAsync(ILlamaModel model, IReadOnlyList<ChatPromptMessage> messages, GenerationRequest request, LlamaGenerateOptions generate,
        CancellationToken cancellationToken)
    {
        var prompt = model.ApplyTemplate(messages);
        var stats = new GenerationStats();
        var watch = Stopwatch.StartNew();
        double first = -1;
        var count = 0;
        await foreach (var _ in model.GenerateAsync(prompt, generate, request, stats, cancellationToken))
        {
            count++;
            if (first < 0) first = watch.Elapsed.TotalSeconds;
        }
        var elapsed = watch.Elapsed.TotalSeconds;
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

    /// <summary>Records the effective state of the loaded model.</summary>
    private void Apply(GpuPlan next, ChatSettings settings, ILlamaModel loaded, LlamaDevice? target, LlamaNativeInfo native)
    {
        plan = next;
        var layers = loaded.LayerCount > 0 ? loaded.LayerCount : next.TotalLayers;
        var total = layers > 0 ? layers + 1 : 0;
        deviceName = next.UsesGpu ? next.Device?.Name ?? target?.Description : null;
        long? used = null;
        if (next.UsesGpu && freeBeforeLoad is { } before && runtime.Devices().FirstOrDefault(d => d.Name == target?.Name) is { FreeBytes: > 0 } now)
            used = Math.Max(0, before - now.FreeBytes);
        acceleration = new AccelerationStatus
        {
            Mode = settings.GpuAcceleration, Backend = next.UsesGpu ? GpuBackends.Vulkan : GpuBackends.Cpu, Effective = true, DeviceName = deviceName ?? next.Device?.Name,
            DeviceKind = next.Device?.Kind,
            LayersOffloaded = next.UsesGpu ? total > 0 ? Math.Min(next.GpuLayers, total) : next.GpuLayers : 0, TotalLayers = total,
            VramTotalBytes = target?.TotalBytes is > 0 ? target.TotalBytes : next.Device?.MemoryBytes,
            VramFreeBytes = target?.FreeBytes, EstimatedVramBytes = next.UsesGpu ? next.EstimatedGpuBytes : null, VramUsedBytes = used,
            Threads = settings.Threads > 0 ? settings.Threads : next.Threads, Reason = next.Reason, ReasonDetail = next.Detail, NativeLibrary = native.Description,
            Devices = probe.Last?.Devices ?? [], Probed = probe.Last is not null, SelfTest = selfTest, CanRetry = CanRetry(next.Reason),
        };
    }

    private static bool CanRetry(string? reason) => reason is GpuFallbackReasons.PreviousAttemptFailed or GpuFallbackReasons.SelfTestFailed
        or GpuFallbackReasons.SlowerThanCpu or GpuFallbackReasons.DeviceLost or GpuFallbackReasons.LoadFailed or GpuFallbackReasons.ProbeTimeout
        or GpuFallbackReasons.ProbeFailed or GpuFallbackReasons.NoDevice or GpuFallbackReasons.NoLoader;

    /// <summary>Video memory in use while generating (free before loading minus free now); never fails the generation.</summary>
    private void MeasureVideoMemory()
    {
        try
        {
            if (acceleration is not { UsesGpu: true } current || freeBeforeLoad is not { } before) return;
            var target = runtime.Devices().FirstOrDefault(d => d.IsVulkan && string.Equals(d.Description, deviceName, StringComparison.OrdinalIgnoreCase));
            if (target is not { FreeBytes: > 0 }) return;
            acceleration = current with { VramUsedBytes = Math.Max(current.VramUsedBytes ?? 0, before - target.FreeBytes), VramFreeBytes = target.FreeBytes };
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Measuring the video memory failed");
        }
    }

    /// <summary>Reloads the model on the CPU after a GPU failure before the first token (waits for other generations of the model).</summary>
    private async Task<ILlamaModel> FallBackToCpuAsync(InstalledChatModel model, ChatSettings settings, string reason, string detail, CancellationToken cancellationToken)
    {
        await loadLock.WaitAsync(cancellationToken);
        try
        {
            // This generation is counted as active itself.
            while (Volatile.Read(ref active) > 1) await Task.Delay(50, cancellationToken);
            UnloadCore();
            var native = runtime.Native!;
            var cpu = Cpu(plan ?? new GpuPlan { Backend = GpuBackends.Cpu }, settings, reason, detail);
            var loaded = await LoadOnCpuAsync(model, cancellationToken);
            session = loaded;
            loadedModelId = model.Id;
            loadedKey = LoadKey(settings);
            loadedAt = DateTimeOffset.UtcNow;
            Apply(cpu, settings, loaded, null, native);
            return loaded;
        }
        finally
        {
            loadLock.Release();
        }
    }

    public async Task LoadAsync(ChatModelRef model, ChatSettings settings, CancellationToken cancellationToken)
    {
        var installed = store.Find(model.Name)
                        ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelNotInstalled, model));
        idleMinutes = settings.IdleUnloadMinutes;
        await AcquireAsync(installed, settings, new GenerationStats(), cancellationToken);
        lastUsed = DateTimeOffset.UtcNow;
        Interlocked.Decrement(ref active);
    }

    public async Task UnloadAsync()
    {
        await loadLock.WaitAsync();
        try
        {
            for (var i = 0; i < 600 && Volatile.Read(ref active) > 0; i++) await Task.Delay(50);
            UnloadCore();
        }
        finally
        {
            loadLock.Release();
        }
    }

    private async Task UnloadIfIdleAsync()
    {
        if (session is null || idleMinutes <= 0 || Volatile.Read(ref active) > 0 || DateTimeOffset.UtcNow - lastUsed < TimeSpan.FromMinutes(idleMinutes)) return;
        if (!await loadLock.WaitAsync(0)) return;
        try
        {
            if (Volatile.Read(ref active) == 0 && DateTimeOffset.UtcNow - lastUsed >= TimeSpan.FromMinutes(idleMinutes))
            {
                logger.LogInformation("Unloading idle chat model {Model}", loadedModelId);
                UnloadCore();
            }
        }
        finally
        {
            loadLock.Release();
        }
    }

    private void UnloadCore()
    {
        session?.Dispose();
        session = null;
        loadedModelId = null;
        loadedKey = null;
        loadedAt = null;
        acceleration = null;
        deviceName = null;
        freeBeforeLoad = null;
    }

    public BackendStatus GetStatus() => new()
    {
        Provider = ProviderName, LoadedModel = loadedModelId, LoadedAt = loadedAt, LastUsedAt = session is null ? null : lastUsed, ContextLength = contextLength,
        Threads = threads, GpuLayers = acceleration?.LayersOffloaded, NativeLibrary = NativeRuntimeTouched ? runtime.Native?.Description : null,
        NativeRuntimeLoaded = NativeRuntimeTouched, LastError = lastError, LastTokensPerSecond = lastTokensPerSecond, LastLoadMs = lastLoadMs,
        Acceleration = acceleration,
    };

    public async Task<AccelerationStatus> DescribeAccelerationAsync(ChatSettings settings, ChatModelRef? model, bool probeGpu, CancellationToken cancellationToken)
    {
        if (acceleration is { } loaded)
        {
            MeasureVideoMemory();
            var current = acceleration ?? loaded;
            // A failure after loading (device lost) applies to the next load.
            return current with
            {
                Mode = settings.GpuAcceleration, Devices = probe.Last?.Devices ?? current.Devices, Probed = probe.Last is not null,
                Reason = gpuFailure?.Reason ?? current.Reason, ReasonDetail = gpuFailure?.Detail ?? current.ReasonDetail, CanRetry = current.CanRetry || gpuFailure is not null,
            };
        }
        var installed = model is { } m ? store.Find(m.Name) : settings.DefaultModel is { } d && ChatModelRef.TryParse(d, out var parsed) && parsed.Provider == ProviderName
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
        // The loaded model keeps running; the next load plans again.
        loadedKey = session is null ? null : "retry";
        if (settings.GpuAcceleration == GpuAccelerationModes.Auto && runtime.VulkanBuildAvailable) await ProbeGuardedAsync(true, cancellationToken);
        var status = acceleration;
        acceleration = null;
        try { return await DescribeAccelerationAsync(settings, null, false, cancellationToken); }
        finally { acceleration = status; }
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
        idleTimer.Dispose();
        UnloadCore();
        // A normal shutdown during a GPU step is not a driver failure.
        guard.Abandon();
        loadLock.Dispose();
    }
}
