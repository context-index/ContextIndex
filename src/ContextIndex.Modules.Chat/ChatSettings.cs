using ContextIndex.Modules.Projects;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Chat;

/// <summary>
/// Administrator settings of the AI chat (persisted in the management database). The chat is disabled until an administrator
/// enables it; while disabled nothing loads a model or the native inference runtime.
/// </summary>
public sealed record ChatSettings
{
    public bool Enabled { get; init; }
    /// <summary>Model used by conversations without their own model (a model reference).</summary>
    public string? DefaultModel { get; init; }
    /// <summary>Project id → model reference used for conversations about only that project (when the conversation has no model of its own).</summary>
    public IReadOnlyDictionary<string, string> ProjectModels { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    public double Temperature { get; init; } = 0.2;
    public int MaxOutputTokens { get; init; } = 768;
    /// <summary>Tokens of retrieved evidence per question.</summary>
    public int ContextBudgetTokens { get; init; } = 3000;
    /// <summary>Evidence passages retrieved per question.</summary>
    public int MaxEvidence { get; init; } = 8;
    /// <summary>Add passages that define entities named in the question (bounded relationship expansion).</summary>
    public bool RelationshipExpansion { get; init; } = true;
    /// <summary>Earlier turns of the conversation included in the prompt.</summary>
    public int HistoryTurns { get; init; } = 3;

    /// <summary>Context window allocated for the local model (prompt + answer), in tokens.</summary>
    public int ContextLength { get; init; } = 8192;
    /// <summary>CPU threads for local inference; 0 = automatic (physical cores).</summary>
    public int Threads { get; init; }
    /// <summary>Layers offloaded to a GPU when the native runtime supports one; 0 = CPU only.</summary>
    public int GpuLayers { get; init; }
    /// <summary>Generations running at the same time on the shared runtime.</summary>
    public int MaxConcurrentGenerations { get; init; } = 1;
    /// <summary>Questions that may wait for a free slot; further questions are rejected as busy.</summary>
    public int MaxQueueLength { get; init; } = 8;
    public int GenerationTimeoutSeconds { get; init; } = 300;
    /// <summary>A loaded local model is unloaded after this idle time; 0 = keep loaded.</summary>
    public int IdleUnloadMinutes { get; init; } = 30;

    /// <summary>Conversations not updated for this many days are deleted; 0 = keep until deleted by the user.</summary>
    public int RetentionDays { get; init; } = 90;

    /// <summary>Optional Ollama endpoint (local by default).</summary>
    public EndpointSettings Ollama { get; init; } = new() { Endpoint = "http://127.0.0.1:11434" };
    /// <summary>Optional OpenAI-compatible endpoint (llama.cpp server, LM Studio, vLLM, LocalAI, ...).</summary>
    public EndpointSettings OpenAiCompatible { get; init; } = new() { Endpoint = "http://127.0.0.1:8080" };
    /// <summary>
    /// Endpoints on other machines may be used. Off by default: questions and retrieved source excerpts would leave this server.
    /// Enabling requires an explicit consent (audited).
    /// </summary>
    public bool AllowRemoteEndpoints { get; init; }
    public string? RemoteEndpointsConsentBy { get; init; }
    public DateTimeOffset? RemoteEndpointsConsentAt { get; init; }

    public const int MinContextLength = 1024;
    public const int MaxContextLength = 131072;

    /// <summary>The effective model for a conversation: its own model, else the project preference (single-project scope), else the default.</summary>
    public string? ResolveModel(string? conversationModel, IReadOnlyList<string> projectIds)
    {
        if (!string.IsNullOrWhiteSpace(conversationModel)) return conversationModel;
        if (projectIds.Count == 1 && ProjectModels.TryGetValue(projectIds[0], out var preferred) && !string.IsNullOrWhiteSpace(preferred)) return preferred;
        return string.IsNullOrWhiteSpace(DefaultModel) ? null : DefaultModel;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public ChatGenerationOptions Defaults => new()
    {
        Temperature = Temperature, MaxOutputTokens = MaxOutputTokens, ContextBudgetTokens = ContextBudgetTokens, MaxEvidence = MaxEvidence,
    };

    /// <summary>Validates the settings; throws <see cref="ValidationException"/>.</summary>
    public void Validate()
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Check(bool ok, string key, string message)
        {
            if (!ok) errors[key] = [message];
        }
        Check(Temperature is >= 0 and <= 2, nameof(Temperature), ServiceMessages.ChatTemperatureRange);
        Check(MaxOutputTokens is >= 16 and <= 8192, nameof(MaxOutputTokens), ServiceMessages.Format(ServiceMessages.ChatRange, 16, 8192));
        Check(ContextBudgetTokens is >= 256 and <= 65536, nameof(ContextBudgetTokens), ServiceMessages.Format(ServiceMessages.ChatRange, 256, 65536));
        Check(MaxEvidence is >= 1 and <= 30, nameof(MaxEvidence), ServiceMessages.Format(ServiceMessages.ChatRange, 1, 30));
        Check(HistoryTurns is >= 0 and <= 20, nameof(HistoryTurns), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 20));
        Check(ContextLength is >= MinContextLength and <= MaxContextLength, nameof(ContextLength), ServiceMessages.Format(ServiceMessages.ChatRange, MinContextLength, MaxContextLength));
        Check(Threads is >= 0 and <= 256, nameof(Threads), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 256));
        Check(GpuLayers is >= 0 and <= 1000, nameof(GpuLayers), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 1000));
        Check(MaxConcurrentGenerations is >= 1 and <= 16, nameof(MaxConcurrentGenerations), ServiceMessages.Format(ServiceMessages.ChatRange, 1, 16));
        Check(MaxQueueLength is >= 0 and <= 256, nameof(MaxQueueLength), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 256));
        Check(GenerationTimeoutSeconds is >= 10 and <= 3600, nameof(GenerationTimeoutSeconds), ServiceMessages.Format(ServiceMessages.ChatRange, 10, 3600));
        Check(IdleUnloadMinutes is >= 0 and <= 10080, nameof(IdleUnloadMinutes), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 10080));
        Check(RetentionDays is >= 0 and <= 3650, nameof(RetentionDays), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 3650));
        Check(ContextBudgetTokens + MaxOutputTokens + 512 <= ContextLength, nameof(ContextBudgetTokens), ServiceMessages.ChatBudgetExceedsContext);
        Check(DefaultModel is null || ChatModelRef.TryParse(DefaultModel, out _), nameof(DefaultModel), ServiceMessages.ChatModelRefInvalid);
        foreach (var (project, model) in ProjectModels)
            Check(ChatModelRef.TryParse(model, out _), $"ProjectModels[{project}]", ServiceMessages.ChatModelRefInvalid);
        foreach (var (name, endpoint) in new[] { ("Ollama", Ollama), ("OpenAiCompatible", OpenAiCompatible) })
        {
            if (!endpoint.Enabled) continue;
            var problem = EndpointPolicy.Check(endpoint.Endpoint, AllowRemoteEndpoints);
            Check(problem is null, name + ".Endpoint", problem ?? "");
        }
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    /// <summary>Generation options of a conversation merged with these defaults and clamped to the allowed ranges.</summary>
    public ChatGenerationOptions Effective(ChatGenerationOptions? overrides) => new()
    {
        Temperature = Math.Clamp(overrides?.Temperature ?? Temperature, 0, 2),
        MaxOutputTokens = Math.Clamp(overrides?.MaxOutputTokens ?? MaxOutputTokens, 16, 8192),
        ContextBudgetTokens = Math.Clamp(overrides?.ContextBudgetTokens ?? ContextBudgetTokens, 256, 65536),
        MaxEvidence = Math.Clamp(overrides?.MaxEvidence ?? MaxEvidence, 1, 30),
    };
}

/// <summary>An optional HTTP model endpoint.</summary>
public sealed record EndpointSettings
{
    public bool Enabled { get; init; }
    public string Endpoint { get; init; } = "";
    /// <summary>Models offered from this endpoint (empty: the models the endpoint lists).</summary>
    public IReadOnlyList<string> Models { get; init; } = [];
    /// <summary>An API key is stored (encrypted, never returned).</summary>
    public bool HasApiKey { get; init; }
}

/// <summary>Where model endpoints may live.</summary>
public static class EndpointPolicy
{
    /// <summary>Null when the URL is acceptable, otherwise the (service message) reason.</summary>
    public static string? Check(string? url, bool allowRemote)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return ServiceMessages.ChatEndpointInvalid;
        if (IsLoopback(uri)) return null;
        if (!allowRemote) return ServiceMessages.ChatEndpointNotLocal;
        return uri.Scheme == Uri.UriSchemeHttps ? null : ServiceMessages.ChatEndpointRemoteHttps;
    }

    public static bool IsLoopback(Uri uri) =>
        uri.IsLoopback || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase)
                       || (System.Net.IPAddress.TryParse(uri.Host.Trim('[', ']'), out var address) && System.Net.IPAddress.IsLoopback(address));
}

/// <summary>A parsed model reference <c>&lt;provider&gt;:&lt;name&gt;</c>.</summary>
public readonly record struct ChatModelRef(string Provider, string Name)
{
    public override string ToString() => Provider + ":" + Name;

    public static bool TryParse(string? value, out ChatModelRef model)
    {
        model = default;
        if (string.IsNullOrWhiteSpace(value) || value.Length > 300) return false;
        var colon = value.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || colon == value.Length - 1) return false;
        var provider = value[..colon];
        var name = value[(colon + 1)..];
        if (!provider.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-')) return false;
        if (name.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))) return false;
        model = new ChatModelRef(provider, name);
        return true;
    }

    public static ChatModelRef Parse(string value) =>
        TryParse(value, out var model) ? model : throw new ArgumentException(ServiceMessages.ChatModelRefInvalid);
}
