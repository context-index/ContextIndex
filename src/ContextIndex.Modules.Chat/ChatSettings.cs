// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Modules.Projects;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Chat;

/// <summary>
/// Administrator settings of the AI chat (persisted in the management database). The chat is enabled by default (a stored value is kept);
/// being enabled loads nothing: without an installed model, and while disabled, no model and no native inference runtime is loaded.
/// </summary>
public sealed record ChatSettings
{
    public bool Enabled { get; init; } = true;
    /// <summary>Model used by conversations without their own model (a model reference).</summary>
    public string? DefaultModel { get; init; }
    /// <summary>Project id → model reference used for conversations about only that project (when the conversation has no model of its own).</summary>
    public IReadOnlyDictionary<string, string> ProjectModels { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
    /// <summary>
    /// Models users may choose in the chat (activated by an administrator). The default model and the per-project models are always active;
    /// other installed models are offered only when they are listed here.
    /// </summary>
    public IReadOnlyList<string> ActiveModels { get; init; } = [];

    /// <summary>"My projects" mode for new conversations (off: new conversations start as a general chat).</summary>
    public bool DefaultProjectSearch { get; init; }
    /// <summary>"Web search" for new conversations (only while web search is enabled).</summary>
    public bool DefaultWebSearch { get; init; }
    /// <summary>"Think" for new conversations: models that can reason think visibly (slower); off: thinking stays off.</summary>
    public bool DefaultShowReasoning { get; init; }
    /// <summary>
    /// Answers with project search may use the read-only project tools (projects in scope, statistics, entity counts, file lists, file
    /// excerpts). On by default; every call is authorized per project.
    /// </summary>
    public bool ProjectTools { get; init; } = true;
    /// <summary>
    /// The project tools may also read the registered source folders on disk (file counts of all types, excerpts of files that are not
    /// indexed) - read-only, inside the folders, path policy enforced, size-limited, secrets redacted.
    /// </summary>
    public bool ProjectToolsReadDisk { get; init; } = true;
    /// <summary>Tokens the model may additionally spend on reasoning when a conversation shows it.</summary>
    public int ReasoningBudgetTokens { get; init; } = 2048;
    /// <summary>Optional web search (off by default; enabling it requires a consent, see <see cref="WebSearchSettings"/>).</summary>
    public WebSearchSettings WebSearch { get; init; } = new();
    /// <summary>Upper limits for the per-conversation overrides of the generation settings.</summary>
    public ChatUserLimits Limits { get; init; } = new();
    /// <summary>Users may keep memory notes per conversation.</summary>
    public bool ConversationMemoryAllowed { get; init; } = true;
    /// <summary>Users may keep memory notes for all their conversations (off by default).</summary>
    public bool UserMemoryAllowed { get; init; }
    /// <summary>Tokens of memory notes per question (conversation and user memory together).</summary>
    public int MemoryBudgetTokens { get; init; } = 600;

    public double Temperature { get; init; } = 0.2;
    public int MaxOutputTokens { get; init; } = 1024;
    /// <summary>Tokens of retrieved evidence per question.</summary>
    public int ContextBudgetTokens { get; init; } = 3000;
    /// <summary>Evidence passages retrieved per question.</summary>
    public int MaxEvidence { get; init; } = 8;
    /// <summary>Add passages that define entities named in the question (bounded relationship expansion).</summary>
    public bool RelationshipExpansion { get; init; } = true;
    /// <summary>Earlier turns of the conversation included in the prompt (as far as they fit into the context window).</summary>
    public int HistoryTurns { get; init; } = 6;

    /// <summary>Context window allocated for the local model (prompt + answer), in tokens.</summary>
    public int ContextLength { get; init; } = 8192;
    /// <summary>CPU threads for local inference; 0 = automatic (half of the logical processors, about the physical cores; at most 4 when the whole model runs on the GPU).</summary>
    public int Threads { get; init; }
    /// <summary>
    /// <see cref="ContextIndex.Modules.Chat.Runtime.GpuAccelerationModes"/>: <c>auto</c> (default) runs local models on a GPU through llama.cpp's Vulkan backend when a
    /// Vulkan device is available and falls back to the CPU otherwise; <c>off</c> never loads the GPU backend.
    /// </summary>
    public string GpuAcceleration { get; init; } = ContextIndex.Modules.Chat.Runtime.GpuAccelerationModes.Auto;
    /// <summary>Layers offloaded to the GPU: 0 = automatic (all layers that fit into its free memory, the rest stays on the CPU), else at most this many.</summary>
    public int GpuLayers { get; init; }
    /// <summary>The GPU to use (its name as detected); null = automatic (a discrete GPU before an integrated one, then the most memory).</summary>
    public string? GpuDevice { get; init; }
    /// <summary>
    /// Generations running at the same time on the shared runtime, all models together (each model additionally at most
    /// <see cref="ChatRuntimeSettings.ParallelChats"/>).
    /// </summary>
    public int MaxConcurrentGenerations { get; init; } = 4;
    /// <summary>Questions per model that may wait for a free slot; further questions are rejected as busy.</summary>
    public int MaxQueueLength { get; init; } = 8;
    /// <summary>
    /// Answers one user may have running at the same time in the chat page (they continue in the background while the user opens another
    /// conversation, starts a new one or leaves the page). Each one still waits for a free slot of its model like every other question.
    /// </summary>
    public int MaxBackgroundAnswersPerUser { get; init; } = 3;
    public int GenerationTimeoutSeconds { get; init; } = 300;
    /// <summary>Parallel chats per model, loaded models, memory budget, automatic loading and energy saving.</summary>
    public ChatRuntimeSettings Runtime { get; init; } = new();

    /// <summary>
    /// 0 (the default, owner decision 2026-12-12): a conversation is kept until its user deletes it. Above 0, an explicit choice of an
    /// administrator, confirmed a second time: the daily maintenance permanently deletes conversations not updated for this many days, with
    /// their messages and memory notes. A stored 90 from before defaults revision 1 becomes 0 (<see cref="UpgradeDefaults"/>).
    /// </summary>
    public int RetentionDays { get; init; }

    /// <summary>The choices of <see cref="RetentionDays"/> in the settings (0: never, the default).</summary>
    public static readonly IReadOnlyList<int> RetentionChoices = [0, 30, 90, 180, 365, 730];

    /// <summary>
    /// True when <paramref name="after"/> turns the automatic deletion of conversations on or shortens it compared with the stored
    /// <paramref name="before"/>: such a change needs a second confirmation (the dialog, <c>confirmConversationCleanup</c> in the API and CLI).
    /// </summary>
    public static bool NeedsCleanupConfirmation(ChatSettings before, ChatSettings after) =>
        after.RetentionDays > 0 && (before.RetentionDays <= 0 || after.RetentionDays < before.RetentionDays);

    /// <summary>
    /// Revision of the built-in defaults the stored settings were last upgraded to (<see cref="UpgradeDefaults"/>); 0 for settings saved by
    /// 0.9.0-beta.5 or earlier. Every save stores <see cref="CurrentDefaultsRevision"/>, so a value chosen after the upgrade is kept.
    /// </summary>
    public int DefaultsRevision { get; init; }

    /// <summary>Current revision of the built-in defaults.</summary>
    public const int CurrentDefaultsRevision = 1;

    /// <summary>The conversation retention every save wrote before defaults revision 1: the old default, not an administrator's choice.</summary>
    public const int LegacyRetentionDays = 90;

    /// <summary>
    /// Settings stored by an earlier version get the defaults changed since. Revision 1 (owner decision 2026-12-12): a stored conversation
    /// retention of 90 days, the old default written with every save, becomes 0 (kept until the user deletes them); any other value stays.
    /// Idempotent.
    /// </summary>
    public ChatSettings UpgradeDefaults() => DefaultsRevision >= CurrentDefaultsRevision ? this : this with
    {
        RetentionDays = RetentionDays == LegacyRetentionDays ? 0 : RetentionDays,
        DefaultsRevision = CurrentDefaultsRevision,
    };

    /// <summary>
    /// The model runtime's events (load, unload, failure, fallback, energy saving) older than this many days are deleted by the daily
    /// maintenance; 0 = never (the default: the full audit is kept). The settings offer 30, 90, 180, 365 and 730 days.
    /// </summary>
    public int ModelEventRetentionDays { get; init; }

    /// <summary>The choices of <see cref="ModelEventRetentionDays"/> in the settings (0: never).</summary>
    public static readonly IReadOnlyList<int> ModelEventRetentionChoices = [30, 90, 180, 365, 730, 0];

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
    /// <summary>
    /// Remote endpoints may also use plain HTTP, but only to addresses in the private network (RFC 1918, IPv6 unique local; every address
    /// the name resolves to, checked when connecting and pinned for the connection, see <see cref="EndpointPolicy"/>). Off by default:
    /// questions, source excerpts and the API key travel unencrypted. Needs <see cref="AllowRemoteEndpoints"/> and its own explicit,
    /// audited consent (owner decision 2026-12-17).
    /// </summary>
    public bool AllowPrivateNetworkHttp { get; init; }
    public string? PrivateNetworkHttpConsentBy { get; init; }
    public DateTimeOffset? PrivateNetworkHttpConsentAt { get; init; }

    public const int MaxBackgroundAnswersLimit = 20;
    public const int MinContextLength = 1024;
    public const int MaxContextLength = 131072;

    /// <summary>A model users may choose: activated, the default or a per-project model.</summary>
    public bool IsActive(string? model) =>
        !string.IsNullOrWhiteSpace(model) && (string.Equals(model, DefaultModel, StringComparison.Ordinal) || ActiveModels.Contains(model, StringComparer.Ordinal)
                                              || ProjectModels.Values.Contains(model, StringComparer.Ordinal));

    /// <summary>
    /// The effective model for a conversation: its own model (while it is active), else the project preference (single-project scope),
    /// else the default. A conversation model that is no longer active is never used (the caller reports the fallback).
    /// </summary>
    public string? ResolveModel(string? conversationModel, IReadOnlyList<string> projectIds)
    {
        if (!string.IsNullOrWhiteSpace(conversationModel) && IsActive(conversationModel)) return conversationModel;
        if (projectIds.Count == 1 && ProjectModels.TryGetValue(projectIds[0], out var preferred) && !string.IsNullOrWhiteSpace(preferred)) return preferred;
        return string.IsNullOrWhiteSpace(DefaultModel) ? null : DefaultModel;
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public ChatGenerationOptions Defaults => new()
    {
        Temperature = Temperature, MaxOutputTokens = MaxOutputTokens, ContextBudgetTokens = ContextBudgetTokens, MaxEvidence = MaxEvidence,
        HistoryTurns = HistoryTurns,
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
        Check(ContextIndex.Modules.Chat.Runtime.GpuAccelerationModes.IsKnown(GpuAcceleration), nameof(GpuAcceleration), ServiceMessages.ChatGpuAccelerationInvalid);
        Check(GpuDevice is null || (GpuDevice.Length is > 0 and <= 200 && !GpuDevice.Any(char.IsControl) && GpuDevice == GpuDevice.Trim()), nameof(GpuDevice),
            ServiceMessages.ChatGpuDeviceInvalid);
        Check(MaxConcurrentGenerations is >= 1 and <= 64, nameof(MaxConcurrentGenerations), ServiceMessages.Format(ServiceMessages.ChatRange, 1, 64));
        Check(MaxQueueLength is >= 0 and <= 256, nameof(MaxQueueLength), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 256));
        Check(MaxBackgroundAnswersPerUser is >= 1 and <= MaxBackgroundAnswersLimit, nameof(MaxBackgroundAnswersPerUser),
            ServiceMessages.Format(ServiceMessages.ChatRange, 1, MaxBackgroundAnswersLimit));
        Check(GenerationTimeoutSeconds is >= 10 and <= 3600, nameof(GenerationTimeoutSeconds), ServiceMessages.Format(ServiceMessages.ChatRange, 10, 3600));
        Runtime.Validate(Check);
        Check(RetentionDays is >= 0 and <= 3650, nameof(RetentionDays), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 3650));
        Check(ModelEventRetentionDays is >= 0 and <= 3650, nameof(ModelEventRetentionDays), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 3650));
        Check(ContextBudgetTokens + MaxOutputTokens + 512 <= ContextLength, nameof(ContextBudgetTokens), ServiceMessages.ChatBudgetExceedsContext);
        Check(DefaultModel is null || ChatModelRef.TryParse(DefaultModel, out _), nameof(DefaultModel), ServiceMessages.ChatModelRefInvalid);
        foreach (var (project, model) in ProjectModels)
            Check(ChatModelRef.TryParse(model, out _), $"ProjectModels[{project}]", ServiceMessages.ChatModelRefInvalid);
        foreach (var model in ActiveModels)
            Check(ChatModelRef.TryParse(model, out _), "ActiveModels", ServiceMessages.ChatModelRefInvalid);
        Check(MemoryBudgetTokens is >= 64 and <= 8192, nameof(MemoryBudgetTokens), ServiceMessages.Format(ServiceMessages.ChatRange, 64, 8192));
        Check(ReasoningBudgetTokens is >= 0 and <= 16384, nameof(ReasoningBudgetTokens), ServiceMessages.Format(ServiceMessages.ChatRange, 0, 16384));
        Check(Limits.MaxOutputTokens is >= 16 and <= 8192, "Limits.MaxOutputTokens", ServiceMessages.Format(ServiceMessages.ChatRange, 16, 8192));
        Check(Limits.MaxContextBudgetTokens is >= 256 and <= 65536, "Limits.MaxContextBudgetTokens", ServiceMessages.Format(ServiceMessages.ChatRange, 256, 65536));
        Check(Limits.MaxEvidence is >= 1 and <= 30, "Limits.MaxEvidence", ServiceMessages.Format(ServiceMessages.ChatRange, 1, 30));
        Check(Limits.MaxHistoryTurns is >= 0 and <= 20, "Limits.MaxHistoryTurns", ServiceMessages.Format(ServiceMessages.ChatRange, 0, 20));
        Check(Limits.MaxOutputTokens >= MaxOutputTokens && Limits.MaxContextBudgetTokens >= ContextBudgetTokens && Limits.MaxEvidence >= MaxEvidence
              && Limits.MaxHistoryTurns >= HistoryTurns, "Limits", ServiceMessages.ChatLimitsBelowDefaults);
        if (WebSearch.Enabled)
        {
            Check(WebSearchProviders.IsKnown(WebSearch.Provider), "WebSearch.Provider", ServiceMessages.ChatWebProviderUnknown);
            var endpointProblem = WebSearchSettings.CheckEndpoint(WebSearch.Endpoint);
            Check(endpointProblem is null, "WebSearch.Endpoint", endpointProblem ?? "");
        }
        if (WebSearch.LocalManaged)
            Check(Uri.TryCreate(WebSearch.Endpoint, UriKind.Absolute, out var localUri) && EndpointPolicy.IsLoopback(localUri), "WebSearch.LocalManaged",
                ServiceMessages.ChatWebLocalManagedNotLoopback);
        Check(WebSearch.MaxResults is >= 1 and <= 10, "WebSearch.MaxResults", ServiceMessages.Format(ServiceMessages.ChatRange, 1, 10));
        Check(WebSearch.FetchPages is >= 0 and <= 5, "WebSearch.FetchPages", ServiceMessages.Format(ServiceMessages.ChatRange, 0, 5));
        Check(WebSearch.PageTimeoutSeconds is >= 2 and <= 30, "WebSearch.PageTimeoutSeconds", ServiceMessages.Format(ServiceMessages.ChatRange, 2, 30));
        Check(WebSearch.MaxPageKilobytes is >= 16 and <= 5120, "WebSearch.MaxPageKilobytes", ServiceMessages.Format(ServiceMessages.ChatRange, 16, 5120));
        Check(WebSearch.BudgetTokens is >= 128 and <= 16384, "WebSearch.BudgetTokens", ServiceMessages.Format(ServiceMessages.ChatRange, 128, 16384));
        Check(!AllowPrivateNetworkHttp || AllowRemoteEndpoints, nameof(AllowPrivateNetworkHttp), ServiceMessages.ChatPrivateHttpNeedsRemote);
        foreach (var (name, endpoint) in new[] { ("Ollama", Ollama), ("OpenAiCompatible", OpenAiCompatible) })
        {
            if (!endpoint.Enabled) continue;
            var problem = EndpointPolicy.Check(endpoint.Endpoint, this);
            Check(problem is null, name + ".Endpoint", problem ?? "");
        }
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    /// <summary>
    /// Generation options of a conversation merged with these defaults and clamped to the administrator's limits; the evidence budget is
    /// reduced when budget + answer + instructions would not fit into the context window.
    /// </summary>
    public ChatGenerationOptions Effective(ChatGenerationOptions? overrides)
    {
        var output = Math.Clamp(overrides?.MaxOutputTokens ?? MaxOutputTokens, 16, Math.Max(16, Limits.MaxOutputTokens));
        output = Math.Max(16, Math.Min(output, ContextLength - 512 - 256));
        var budget = Math.Clamp(overrides?.ContextBudgetTokens ?? ContextBudgetTokens, 256, Math.Max(256, Limits.MaxContextBudgetTokens));
        budget = Math.Max(256, Math.Min(budget, ContextLength - output - 512));
        return new ChatGenerationOptions
        {
            Temperature = Math.Clamp(overrides?.Temperature ?? Temperature, 0, 2),
            MaxOutputTokens = output,
            ContextBudgetTokens = budget,
            MaxEvidence = Math.Clamp(overrides?.MaxEvidence ?? MaxEvidence, 1, Math.Max(1, Limits.MaxEvidence)),
            HistoryTurns = Math.Clamp(overrides?.HistoryTurns ?? HistoryTurns, 0, Math.Max(0, Limits.MaxHistoryTurns)),
        };
    }
}

/// <summary>Upper limits of the per-conversation overrides (users cannot go beyond them).</summary>
public sealed record ChatUserLimits
{
    public int MaxOutputTokens { get; init; } = 4096;
    public int MaxContextBudgetTokens { get; init; } = 16384;
    public int MaxEvidence { get; init; } = 20;
    public int MaxHistoryTurns { get; init; } = 20;
}

/// <summary>Known web search providers. Further providers (e.g. Tavily, Bing) implement <c>IWebSearchProvider</c> and are added here.</summary>
public static class WebSearchProviders
{
    /// <summary>A self-hosted SearXNG instance (JSON API: <c>/search?format=json</c>).</summary>
    public const string Searxng = "searxng";

    public static readonly IReadOnlyList<string> All = [Searxng];

    public static bool IsKnown(string? provider) => provider is not null && All.Contains(provider, StringComparer.Ordinal);

    public static string DisplayName(string? provider) => provider switch
    {
        Searxng => "SearXNG",
        _ => provider ?? "",
    };
}

/// <summary>
/// Optional web search. Off by default; enabling it requires the administrator's consent that the questions of users who switch web search
/// on are sent to the search provider (project content never is). Result pages are fetched from the public internet only.
/// </summary>
public sealed record WebSearchSettings
{
    public bool Enabled { get; init; }
    /// <summary><see cref="WebSearchProviders"/>.</summary>
    public string Provider { get; init; } = WebSearchProviders.Searxng;
    /// <summary>Base URL of the provider (SearXNG: the instance, e.g. <c>http://127.0.0.1:8888</c>; its JSON format must be enabled).</summary>
    public string Endpoint { get; init; } = "";
    /// <summary>
    /// The SearXNG instance at <see cref="Endpoint"/> is installed and supervised by ContextIndex itself (<c>contextindex searxng
    /// install</c>; see <see cref="ContextIndex.Infrastructure.Chat.Web.Searxng.SearxngProcessSupervisor"/>), which starts and restarts it
    /// as a child process of the web host while this and <see cref="Enabled"/> are both true. Off by default: the administrator's own
    /// instance (for example in Docker) is left running independently, as before this existed.
    /// </summary>
    public bool LocalManaged { get; init; }
    /// <summary>Search results given to the model.</summary>
    public int MaxResults { get; init; } = 5;
    /// <summary>Top results whose pages are fetched and read (the others contribute their snippet); 0 = snippets only.</summary>
    public int FetchPages { get; init; } = 3;
    public int PageTimeoutSeconds { get; init; } = 8;
    public int MaxPageKilobytes { get; init; } = 1024;
    /// <summary>Tokens of web text per question.</summary>
    public int BudgetTokens { get; init; } = 1500;
    /// <summary>Also fetch result pages over plain HTTP (off: HTTPS pages only; HTTP results contribute their snippet).</summary>
    public bool AllowHttpPages { get; init; }
    public bool SafeSearch { get; init; } = true;
    /// <summary>
    /// Search and read pages with ContextIndex Engine (default); off: with the previous code. Kept for one release, then the previous code and this
    /// setting are removed.
    /// </summary>
    public bool UseEngine { get; init; } = true;
    public string? ConsentBy { get; init; }
    public DateTimeOffset? ConsentAt { get; init; }

    /// <summary>Null when the provider URL is acceptable (absolute http(s), no credentials, query or fragment), otherwise the reason.</summary>
    public static string? CheckEndpoint(string? url) =>
        !Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment)
            ? ServiceMessages.ChatWebEndpointInvalid
            : null;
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

/// <summary>
/// Where model endpoints may live: on this machine (loopback); on other machines only after the consent to remote endpoints, over HTTPS;
/// over plain HTTP only after a second consent and only to addresses in the private network. This static check sees the URL only: a host
/// name sent over plain HTTP is checked on every address it resolves to when connecting (<see cref="IsPrivateNetworkHttp"/> requests go
/// through <c>NetworkAddresses.CreatePrivateNetworkHandler</c>, which pins the connection to the checked address).
/// </summary>
public static class EndpointPolicy
{
    /// <summary>Null when the URL is acceptable under <paramref name="settings"/>, otherwise the (service message) reason.</summary>
    public static string? Check(string? url, ChatSettings settings) =>
        Check(url, settings.AllowRemoteEndpoints, settings.AllowRemoteEndpoints && settings.AllowPrivateNetworkHttp);

    /// <summary>Null when the URL is acceptable, otherwise the (service message) reason.</summary>
    public static string? Check(string? url, bool allowRemote, bool allowPrivateNetworkHttp = false)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return ServiceMessages.ChatEndpointInvalid;
        if (IsLoopback(uri)) return null;
        if (!allowRemote) return ServiceMessages.ChatEndpointNotLocal;
        if (uri.Scheme == Uri.UriSchemeHttps) return null;
        if (!allowPrivateNetworkHttp) return ServiceMessages.ChatEndpointRemoteHttps;
        // An address literal is decided here; a name when it is resolved (every address, at connect time).
        return System.Net.IPAddress.TryParse(uri.Host.Trim('[', ']'), out var address) && !ContextIndex.Core.Security.NetworkAddresses.IsPrivateNetwork(address)
            ? ServiceMessages.Format(ServiceMessages.ChatEndpointHttpNotPrivate, uri.Host)
            : null;
    }

    /// <summary>
    /// A plain-HTTP URL of a host that is not loopback: it may only be connected to through the private-network handler (every resolved
    /// address private, the connection pinned to it, no proxy, no redirects).
    /// </summary>
    public static bool IsPrivateNetworkHttp(Uri uri) => uri.Scheme == Uri.UriSchemeHttp && !IsLoopback(uri);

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
        if (name.Any(char.IsControl) || name != name.Trim()) return false;
        model = new ChatModelRef(provider, name);
        return true;
    }

    public static ChatModelRef Parse(string value) =>
        TryParse(value, out var model) ? model : throw new ArgumentException(ServiceMessages.ChatModelRefInvalid);
}
