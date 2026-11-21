using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Chat.Web;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>A catalog model with its local state, as shown on the administration page.</summary>
public sealed record ChatCatalogEntryView
{
    public required ChatCatalogModel Model { get; init; }
    /// <summary>Estimated memory with the configured context length.</summary>
    public long EstimatedMemoryBytes { get; init; }
    /// <summary>Estimated memory with the model's full trained context length (for comparison).</summary>
    public long EstimatedMemoryFullContextBytes { get; init; }
    /// <summary>fits | tight | too-large (compared with the memory available to the process).</summary>
    public required string Compatibility { get; init; }
    public InstalledChatModel? Installed { get; init; }
    public ChatDownloadProgress? Download { get; init; }
    /// <summary>Where the model would run with the current settings and GPU (null: the GPU has not been probed or is off).</summary>
    public GpuPlan? Gpu { get; init; }
}

/// <summary>Everything the Local AI models page shows.</summary>
public sealed record ChatModelsOverview
{
    public required ChatSettings Settings { get; init; }
    public bool AllowedByConfiguration { get; init; } = true;
    /// <summary>Web search may be enabled (<c>ContextIndex:Chat:WebSearchAllowed</c>).</summary>
    public bool WebSearchAllowedByConfiguration { get; init; } = true;
    public bool MirrorConfigured { get; init; }
    public IReadOnlyList<string> AllowedDownloadHosts { get; init; } = [];
    public IReadOnlyList<ChatCatalogEntryView> Catalog { get; init; } = [];
    /// <summary>Installed models that are not catalog models (Hugging Face files, manual copies).</summary>
    public IReadOnlyList<InstalledChatModel> OtherInstalled { get; init; } = [];
    public IReadOnlyList<ChatDownloadProgress> Downloads { get; init; } = [];
    public required ChatRuntimeHealth Health { get; init; }
    public bool HasHuggingFaceToken { get; init; }
    public bool HasOpenAiApiKey { get; init; }
    /// <summary>Folder of the models (administrators only).</summary>
    public required string ModelsDirectory { get; init; }
    public long AvailableMemoryBytes { get; init; }
    public int ProcessorCount { get; init; }
    /// <summary>GPU acceleration of the local runtime: effective (a model is loaded) or planned for the default model.</summary>
    public AccelerationStatus? Acceleration { get; init; }
    /// <summary>The live state of every model the runtime knows (the model lists show it; others are not loaded).</summary>
    public IReadOnlyDictionary<string, ModelLoadState> ModelStates { get; init; } = new Dictionary<string, ModelLoadState>();
}

/// <summary>An administrator's eject (<c>POST /api/v1/admin/chat/runtime/eject</c>).</summary>
/// <param name="Model">The model reference.</param>
/// <param name="Force">Stop its running answers at once (otherwise it unloads when they are done).</param>
public sealed record EjectModelRequest(string Model, bool Force = false);

/// <summary>Health of the shared runtime and its backends.</summary>
public sealed record ChatRuntimeHealth
{
    public bool Enabled { get; init; }
    public required RuntimeLoad Load { get; init; }
    public IReadOnlyList<BackendStatus> Backends { get; init; } = [];
    public int RunningConversations { get; init; }
}

/// <summary>Saving the settings; enabling remote endpoints needs <see cref="RemoteEndpointsConsent"/>.</summary>
public sealed record SaveChatSettingsRequest
{
    public required ChatSettings Settings { get; init; }
    /// <summary>The administrator confirms that questions and retrieved source excerpts will be sent to endpoints on other machines.</summary>
    public bool RemoteEndpointsConsent { get; init; }
    /// <summary>The administrator confirms that the questions of users who switch on web search are sent to the search provider.</summary>
    public bool WebSearchConsent { get; init; }
}

/// <summary>Administration of the chat models and settings (administrators only; callers check the permission, this service re-checks it).</summary>
public sealed class ChatAdministrationService(
    IChatSettingsStore settings,
    IChatSecretStore secrets,
    ChatModelStore store,
    ChatModelDownloadService downloads,
    ChatModelRuntime runtime,
    ChatGenerationRegistry registry,
    HuggingFaceClient huggingFace,
    ContextIndexOptions options,
    IServiceScopeFactory scopes)
{
    public async Task<ChatModelsOverview> GetOverviewAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var current = await settings.GetAsync(cancellationToken);
        var installed = store.List();
        var progress = downloads.List();
        var available = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        // The GPU is probed only for an enabled chat (nothing native is touched while it is off).
        var accelerated = runtime.Backends.OfType<IAcceleratedBackend>().FirstOrDefault();
        AccelerationStatus? acceleration = null;
        if (accelerated is not null)
        {
            try { acceleration = await accelerated.DescribeAccelerationAsync(current, null, options.Chat.Allowed && current.Enabled, cancellationToken); }
            catch (Exception ex) when (ex is not OperationCanceledException) { acceleration = null; }
        }
        var catalog = ChatModelCatalog.Models.Concat(options.Chat.AdditionalCatalog).Select(model =>
        {
            var estimate = ChatModelResources.EstimateBytes(model, Math.Min(current.ContextLength, model.ContextLength));
            return new ChatCatalogEntryView
            {
                Model = model, EstimatedMemoryBytes = estimate, EstimatedMemoryFullContextBytes = ChatModelResources.EstimateBytes(model, model.ContextLength),
                Compatibility = estimate > available ? "too-large" : estimate > available * 0.75 ? "tight" : "fits",
                Installed = installed.FirstOrDefault(i => string.Equals(i.CatalogId, model.Id, StringComparison.OrdinalIgnoreCase))
                            ?? installed.FirstOrDefault(i => i.Id == ChatModelCatalog.SafeId(model.Id)),
                Download = progress.FirstOrDefault(p => p.ModelId == ChatModelCatalog.SafeId(model.Id)),
                Gpu = model.Layers > 0 ? accelerated?.PlanFor(current, ModelShape.Of(model, model.SizeBytes, current.ContextLength)) : null,
            };
        }).ToList();
        var catalogInstalled = catalog.Select(c => c.Installed?.Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return new ChatModelsOverview
        {
            Settings = current, AllowedByConfiguration = options.Chat.Allowed, WebSearchAllowedByConfiguration = options.Chat.WebSearchAllowed, MirrorConfigured = !string.IsNullOrWhiteSpace(options.Chat.DownloadBaseUrl),
            AllowedDownloadHosts = options.Chat.EffectiveDownloadHosts, Catalog = catalog,
            OtherInstalled = installed.Where(i => !catalogInstalled.Contains(i.Id)).ToList(), Downloads = progress, Health = Health(current),
            HasHuggingFaceToken = await secrets.HasAsync(ChatSecrets.HuggingFaceToken, cancellationToken),
            HasOpenAiApiKey = await secrets.HasAsync(ChatSecrets.OpenAiApiKey, cancellationToken),
            ModelsDirectory = store.ModelsDirectory, AvailableMemoryBytes = available, ProcessorCount = Environment.ProcessorCount,
            Acceleration = acceleration, ModelStates = runtime.ModelStates(),
        };
    }

    /// <summary>
    /// The live state of the shared runtime (the "Loaded models" panel and <c>GET /api/v1/admin/chat/runtime</c>): totals, memory budget,
    /// energy saving with the next schedule, the machine's CPU and GPU load (not attributable to one model), and every loaded or recently used
    /// model with its state, device, memory, slots, queue, speed, idle time and event log.
    /// </summary>
    public async Task<ChatRuntimeStatus> GetRuntimeStatusAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var current = await settings.GetAsync(cancellationToken);
        var status = runtime.GetStatus(current);
        RuntimeSystemLoad? system = null;
        try
        {
            await using var services = scopes.CreateAsyncScope();
            if (services.ServiceProvider.GetService<ContextIndex.Modules.Monitoring.OperationsService>() is { } operations)
            {
                var indicator = await operations.GetIndicatorAsync(cancellationToken);
                system = new RuntimeSystemLoad
                {
                    ProcessCpuPercent = indicator.ProcessCpuPercent, SystemCpuPercent = indicator.CpuPercent, GpuPercent = indicator.GpuAvailable ? indicator.GpuPercent : null,
                    MemoryUsedBytes = indicator.MemoryUsedBytes, MemoryTotalBytes = indicator.MemoryTotalBytes,
                };
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            system = null;
        }
        return status with { System = system, Models = status.Models.Select(m => m with { DisplayName = DisplayName(m.Ref) }).ToList() };
    }

    /// <summary>The model's display name (installed local models), else the reference's name.</summary>
    private string DisplayName(string modelRef) =>
        ChatModelRef.TryParse(modelRef, out var model) && model.Provider == "local" && store.Find(model.Name) is { } installed ? installed.DisplayName
            : ChatModelRef.TryParse(modelRef, out var other) ? other.Name : modelRef;

    /// <summary>Ejects a loaded model: waits for its running answers (or stops them with <see cref="EjectModelRequest.Force"/>). Audited by the runtime.</summary>
    public async Task<EjectResult> EjectAsync(AccessScope scope, EjectModelRequest request)
    {
        RequireAdministrator(scope);
        return await runtime.EjectAsync(ChatModelRef.Parse(request.Model), request.Force, scope.DisplayName, scope.UserId);
    }

    /// <summary>Loads a model again (fresh GPU plan, new settings); refused while it generates. Audited by the runtime.</summary>
    public async Task ReloadAsync(AccessScope scope, string modelRef, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        var current = await settings.GetAsync(cancellationToken);
        await runtime.ReloadAsync(ChatModelRef.Parse(modelRef), current, scope.DisplayName, scope.UserId, cancellationToken);
    }

    /// <summary>
    /// "Retry GPU": forgets a remembered GPU failure (an initialization that ended the process, a failed or slower self-test, a device lost
    /// during an answer) and probes the GPU again; the next model load plans again. Audited.
    /// </summary>
    public async Task<AccelerationStatus?> RetryGpuAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        var current = await settings.GetAsync(cancellationToken);
        if (runtime.Backends.OfType<IAcceleratedBackend>().FirstOrDefault() is not { } accelerated) return null;
        var status = await accelerated.RetryGpuAsync(current, cancellationToken);
        await AuditAsync(scope, "chat.gpu-retry", "runtime", $"{status.Backend}{(status.DeviceName is { } device ? " " + device : "")}{(status.Reason is { } reason ? "; " + reason : "")}");
        return status;
    }

    public async Task<ChatRuntimeHealth> GetHealthAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        return Health(await settings.GetAsync(cancellationToken));
    }

    private ChatRuntimeHealth Health(ChatSettings current) => new()
    {
        Enabled = options.Chat.Allowed && current.Enabled, Load = runtime.Load, Backends = runtime.Backends.Select(b => b.GetStatus()).ToList(),
        RunningConversations = registry.Count,
    };

    public async Task<ChatSettings> SaveSettingsAsync(AccessScope scope, SaveChatSettingsRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (!options.Chat.Allowed && request.Settings.Enabled) throw new InvalidOperationException(ServiceMessages.ChatDisabledByConfiguration);
        var previous = await settings.GetAsync(cancellationToken);
        if (request.Settings.AllowRemoteEndpoints && !previous.AllowRemoteEndpoints && !request.RemoteEndpointsConsent)
            throw new InvalidOperationException(ServiceMessages.ChatRemoteConsentRequired);
        if (request.Settings.WebSearch.Enabled && !options.Chat.WebSearchAllowed) throw new InvalidOperationException(ServiceMessages.ChatWebSearchDisabled);
        if (request.Settings.WebSearch.Enabled && !previous.WebSearch.Enabled && !request.WebSearchConsent)
            throw new InvalidOperationException(ServiceMessages.ChatWebConsentRequired);
        var next = request.Settings with
        {
            Ollama = request.Settings.Ollama with { HasApiKey = false },
            OpenAiCompatible = request.Settings.OpenAiCompatible with { HasApiKey = false },
        };
        next.Validate();
        ValidateMemory(next);
        await settings.SaveAsync(next, scope.DisplayName, scope.UserId, cancellationToken);
        var saved = await settings.GetAsync(cancellationToken);
        // New limits apply at once (waiting questions may start); models loaded with other settings are loaded again when next idle.
        runtime.Apply(saved);
        // The models are released when the chat is switched off.
        if (!next.Enabled && previous.Enabled) await runtime.UnloadAllAsync(scope.DisplayName, scope.UserId);
        return saved;
    }

    /// <summary>
    /// The parallel chats of every local model the chat may use (the default, activated, per-project and models with their own setting) must fit
    /// into the memory budget for models at the configured context length: each parallel chat needs its own key/value cache.
    /// </summary>
    private void ValidateMemory(ChatSettings next)
    {
        if (runtime.FindBackend("local") is not IResidentModelBackend local) return;
        var budget = ChatModelRuntime.Budget(local.Memory(), next);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var models = new[] { next.DefaultModel }.Concat(next.ActiveModels).Concat(next.ProjectModels.Values).Concat(next.Runtime.Models.Keys)
            .OfType<string>().Distinct(StringComparer.Ordinal);
        foreach (var reference in models)
        {
            if (!ChatModelRef.TryParse(reference, out var model) || model.Provider != "local") continue;
            var slots = next.Runtime.ParallelChats(reference);
            if (local.EstimateMemory(model, next, slots) is not { } estimate || estimate.RamBytes <= budget) continue;
            var key = next.Runtime.Models.TryGetValue(reference, out var own) && own.MaxParallelChats is not null
                ? $"Runtime.Models[{reference}].MaxParallelChats" : "Runtime.DefaultParallelChats";
            errors[key] = [ServiceMessages.Format(ServiceMessages.ChatParallelTooMuchMemory, reference, Gb(estimate.RamBytes), slots,
                next.ContextLength.ToString(System.Globalization.CultureInfo.InvariantCulture), Gb(budget))];
        }
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    private static string Gb(long bytes) => (bytes / 1024.0 / 1024 / 1024).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " GB";

    public async Task<ResolvedChatDownload> ResolveAsync(AccessScope scope, ChatModelDownloadRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await downloads.ResolveAsync(request, cancellationToken);
    }

    public async Task<ChatDownloadProgress> StartDownloadAsync(AccessScope scope, ChatModelDownloadRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await downloads.StartAsync(request, scope.DisplayName, scope.UserId, cancellationToken);
    }

    public async Task CancelDownloadAsync(AccessScope scope, string modelId, bool discard)
    {
        RequireAdministrator(scope);
        if (!await downloads.CancelAsync(modelId, discard, scope.DisplayName, scope.UserId))
            throw new NotFoundException(ServiceMessages.ChatDownloadNotFound);
    }

    public async Task DeleteModelAsync(AccessScope scope, string modelId)
    {
        RequireAdministrator(scope);
        if (!await downloads.DeleteModelAsync(modelId, scope.DisplayName, scope.UserId))
            throw new NotFoundException(ServiceMessages.Format(ServiceMessages.ChatModelUnknown, modelId));
    }

    public async Task<(bool Valid, string Message)> VerifyModelAsync(AccessScope scope, string modelId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        return await downloads.VerifyAsync(modelId, scope.DisplayName, scope.UserId, cancellationToken);
    }

    /// <summary>Loads a model into memory ahead of the first question (or reports why it cannot be used).</summary>
    public async Task<BackendStatus> LoadAsync(AccessScope scope, string modelRef, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        var model = ChatModelRef.Parse(modelRef);
        var backend = runtime.FindBackend(model.Provider)
                      ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderUnknown, modelRef));
        var current = await settings.GetAsync(cancellationToken);
        var availability = await backend.CheckAsync(model, current, cancellationToken);
        if (!availability.Available) throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, modelRef, availability.Message ?? ""));
        // The runtime loads it next to the other models (room permitting) and audits the load with its placement.
        await runtime.LoadAsync(model, current, scope.DisplayName, scope.UserId, cancellationToken);
        return backend.GetStatus();
    }

    /// <summary>Ejects every loaded model (each waits for its running answers). Audited per model by the runtime.</summary>
    public async Task UnloadAsync(AccessScope scope)
    {
        RequireAdministrator(scope);
        await runtime.UnloadAllAsync(scope.DisplayName, scope.UserId);
    }

    private async Task AuditAsync(AccessScope scope, string action, string target, string? details)
    {
        await using var services = scopes.CreateAsyncScope();
        if (services.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = "chat-model:" + target, Details = details },
                CancellationToken.None);
    }

    public async Task<IReadOnlyList<HfRepositoryHit>> SearchAsync(AccessScope scope, string query, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await huggingFace.SearchAsync(query, cancellationToken);
    }

    /// <summary>The Hugging Face search with filters (parameters, quantization, size, memory of this machine, license, language, task, sort).</summary>
    public async Task<HfSearchResult> SearchAsync(AccessScope scope, HfSearchRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await huggingFace.SearchAsync(request, cancellationToken);
    }

    /// <summary>
    /// Bytes of model weights this machine streams per second while generating (measured: the last tokens per second of the loaded local model
    /// times its file size; null before the first measured answer). Tokens per second of another model ≈ this value / its file size.
    /// </summary>
    public double? MeasuredBytesPerSecond()
    {
        foreach (var backend in runtime.Backends)
        {
            var status = backend.GetStatus();
            if (status is { LoadedModel: { } loaded } && store.Find(loaded) is { SizeBytes: > 0 } model)
            {
                // The loaded model's last answer, else its GPU self-test (both on the backend actually in use: GPU or CPU).
                if (status.LastTokensPerSecond is > 0) return status.LastTokensPerSecond.Value * model.SizeBytes;
                if (status.Acceleration is { UsesGpu: true, SelfTest: { Passed: true, GpuTokensPerSecond: > 0 } test }) return test.GpuTokensPerSecond * model.SizeBytes;
            }
        }
        return null;
    }

    /// <summary>Tests the web search provider with a fixed query (the endpoint may be unsaved); audited without results.</summary>
    public async Task<WebSearchTestResult> TestWebSearchAsync(AccessScope scope, WebSearchSettings settings, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        await using var services = scopes.CreateAsyncScope();
        var web = services.ServiceProvider.GetService<WebSearchService>() ?? throw new InvalidOperationException(ServiceMessages.ChatWebSearchDisabled);
        var result = await web.TestAsync(settings, cancellationToken);
        await AuditAsync(scope, "chat.web-search-test", "web-search", result.Status);
        return result;
    }

    public async Task<HfRepository> GetRepositoryAsync(AccessScope scope, string repository, string? revision, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        RequireAllowed();
        return await huggingFace.GetRepositoryAsync(repository, revision, cancellationToken);
    }

    public async Task SetSecretAsync(AccessScope scope, string name, string? value, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        await secrets.SetAsync(name, value, scope.DisplayName, scope.UserId, cancellationToken);
    }

    private void RequireAllowed()
    {
        if (!options.Chat.Allowed) throw new InvalidOperationException(ServiceMessages.ChatDisabledByConfiguration);
    }

    /// <summary>Model administration is for interactive administrators only (never API keys or delegated OAuth tokens).</summary>
    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator || scope.ApiKeyId is not null)
            throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
    }
}
