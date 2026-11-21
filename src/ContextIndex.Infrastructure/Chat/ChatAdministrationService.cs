using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Chat.Web;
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
}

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
        };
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
        await settings.SaveAsync(next, scope.DisplayName, scope.UserId, cancellationToken);
        // A model that was loaded with other settings is released when the chat is switched off.
        if (!next.Enabled && previous.Enabled) await runtime.UnloadAllAsync();
        return await settings.GetAsync(cancellationToken);
    }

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
        await backend.LoadAsync(model, current, cancellationToken);
        var status = backend.GetStatus();
        await AuditAsync(scope, "chat.model-loaded", modelRef, $"{status.NativeLibrary}; load {status.LastLoadMs} ms");
        return status;
    }

    public async Task UnloadAsync(AccessScope scope)
    {
        RequireAdministrator(scope);
        await runtime.UnloadAllAsync();
        await AuditAsync(scope, "chat.model-unloaded", "runtime", null);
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
            if (status is { LastTokensPerSecond: > 0, LoadedModel: { } loaded } && store.Find(loaded) is { SizeBytes: > 0 } model)
                return status.LastTokensPerSecond.Value * model.SizeBytes;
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
