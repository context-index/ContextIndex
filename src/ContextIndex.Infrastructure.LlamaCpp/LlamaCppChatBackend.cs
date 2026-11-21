using System.Diagnostics;
using System.Runtime.CompilerServices;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.LlamaCpp;

/// <summary>
/// The built-in local provider (<c>local:&lt;model id&gt;</c>): GGUF models from the models folder, run on the CPU by llama.cpp (GPU offload
/// when the native build supports it and <see cref="ChatSettings.GpuLayers"/> &gt; 0). One model is held in memory for the whole process; it
/// is loaded for the first generation, switched only when no generation uses it, and unloaded after <see cref="ChatSettings.IdleUnloadMinutes"/>
/// of inactivity or on request. Until the first generation neither the LLamaSharp assembly nor the native library is loaded.
/// </summary>
public sealed class LlamaCppChatBackend : IChatBackend, IDisposable
{
    public const string ProviderName = "local";
    private readonly IChatModelStore store;
    private readonly ChatOptions options;
    private readonly ILogger<LlamaCppChatBackend> logger;
    private readonly SemaphoreSlim loadLock = new(1, 1);
    private readonly Timer idleTimer;
    // Typed as object so that loading this class never loads LLamaSharp (see LlamaSession).
    private object? session;
    private string? loadedModelId;
    private DateTimeOffset? loadedAt;
    private DateTimeOffset lastUsed = DateTimeOffset.UtcNow;
    private int active;
    private int idleMinutes = 30;
    private string? lastError;
    private double? lastTokensPerSecond;
    private int? lastLoadMs;
    private int? contextLength;
    private int? threads;
    private int? gpuLayers;

    public LlamaCppChatBackend(IChatModelStore store, ChatOptions options, ILogger<LlamaCppChatBackend> logger)
    {
        this.store = store;
        this.options = options;
        this.logger = logger;
        idleTimer = new Timer(_ => _ = UnloadIfIdleAsync(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public string Provider => ProviderName;

    /// <summary>True once this instance initialized the native runtime (tests assert that startup and status calls never do).</summary>
    public bool NativeRuntimeTouched { get; private set; }

    /// <summary>Total memory available to the process (physical memory or the container limit).</summary>
    public static long AvailableMemoryBytes => GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;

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
        if (session is not null && loadedModelId == model.Name)
        {
            try { return CountWithSession(session, text); }
            catch (ObjectDisposedException) { }
        }
        return TokenEstimator.Estimate(text);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int CountWithSession(object session, string text) => ((LlamaSession)session).CountTokens(text);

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
            var threadCount = request.Settings.Threads > 0 ? request.Settings.Threads : DefaultThreads();
            threads = threadCount;
            contextLength = request.Settings.ContextLength;
            await foreach (var piece in current.GenerateAsync(prompt, request.Settings.ContextLength, threadCount, request, stats, cancellationToken))
            {
                if (firstToken == 0) firstToken = stopwatch.ElapsedMilliseconds;
                yield return piece;
            }
            var generationMs = stopwatch.ElapsedMilliseconds - firstToken;
            if (stats.CompletionTokens > 1 && generationMs > 0) lastTokensPerSecond = Math.Round((stats.CompletionTokens - 1) * 1000.0 / generationMs, 1);
            lastError = null;
        }
        finally
        {
            lastUsed = DateTimeOffset.UtcNow;
            Interlocked.Decrement(ref active);
        }
    }

    /// <summary>Loads (or switches to) the model, waiting until no generation uses another model; counts the caller as active.</summary>
    private async Task<LlamaSession> AcquireAsync(InstalledChatModel model, ChatSettings settings, GenerationStats stats, CancellationToken cancellationToken)
    {
        await loadLock.WaitAsync(cancellationToken);
        try
        {
            if (session is LlamaSession current && loadedModelId == model.Id && current.Path == model.FilePath && current.GpuLayers == settings.GpuLayers)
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
            NativeRuntimeTouched = true;
            LlamaSession loaded;
            try
            {
                loaded = await LlamaSession.LoadAsync(model.FilePath, settings.GpuLayers, logger, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lastError = ex.Message;
                logger.LogError(ex, "Loading the chat model {Model} failed", model.Id);
                throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, model.Ref,
                    ex is DllNotFoundException or TypeInitializationException or EntryPointNotFoundException
                        ? "the native llama.cpp runtime could not be loaded on this platform (" + ex.GetBaseException().Message + ")"
                        : ex.GetBaseException().Message));
            }
            session = loaded;
            loadedModelId = model.Id;
            loadedAt = DateTimeOffset.UtcNow;
            gpuLayers = settings.GpuLayers;
            lastLoadMs = (int)stopwatch.ElapsedMilliseconds;
            stats.LoadMs = lastLoadMs.Value;
            logger.LogInformation("Chat model {Model} loaded in {Ms} ms ({Native})", model.Id, lastLoadMs, LlamaSession.NativeDescription ?? "native library");
            Interlocked.Increment(ref active);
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
        if (session is IDisposable disposable) disposable.Dispose();
        session = null;
        loadedModelId = null;
        loadedAt = null;
    }

    public BackendStatus GetStatus() => new()
    {
        Provider = ProviderName, LoadedModel = loadedModelId, LoadedAt = loadedAt, LastUsedAt = session is null ? null : lastUsed, ContextLength = contextLength,
        Threads = threads, GpuLayers = gpuLayers, NativeLibrary = NativeRuntimeTouched ? NativeDescription() : null, NativeRuntimeLoaded = NativeRuntimeTouched,
        LastError = lastError, LastTokensPerSecond = lastTokensPerSecond, LastLoadMs = lastLoadMs,
    };

    // Separate method: LlamaSession (and LLamaSharp) is only touched after the native runtime was initialized.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string? NativeDescription() => LlamaSession.NativeDescription;

    /// <summary>Physical cores (llama.cpp is slower with hyper-threads), at least 1, at most 32.</summary>
    public static int DefaultThreads() => Math.Clamp(Environment.ProcessorCount > 4 ? Environment.ProcessorCount / 2 : Environment.ProcessorCount, 1, 32);

    private ChatCatalogModel? Catalog(InstalledChatModel model) => model.CatalogId is { } id ? ChatModelCatalog.Find(id, options.AdditionalCatalog) : null;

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
        loadLock.Dispose();
    }
}
