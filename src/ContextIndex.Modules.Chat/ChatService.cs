// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat.Attachments;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Chat.Tools;
using ContextIndex.Modules.Chat.Web;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat;

/// <summary>
/// Conversations and answers. Every operation is scoped to the calling user: conversations of other users are invisible (not found),
/// administrators included. An answer combines what the conversation has switched on:
/// general chat (the model's own knowledge, with the earlier turns of the conversation) - always;
/// "Search projects": authorized project scope → question analysis → hybrid retrieval with relationship expansion → dedupe, rank and budget;
/// "Web search" (only while an administrator enables it): the question alone goes to the search provider, result pages are fetched from the
/// public internet only;
/// memory notes the user saved.
/// All sources are delimited untrusted data in the prompt; the shared model runtime (queue, timeout, stop) streams the answer; citations are
/// validated and every paragraph is attributed to its origin (project, web, memory, model knowledge); the message is stored with its sources,
/// attribution and metrics. Nothing relevant in the projects is not a refusal: the answer comes from the model and is labelled as such.
/// read-only project tools (projects in scope, statistics, entities, files, excerpts): looked up before the answer when the question asks for
/// project data, and offered to models that call tools themselves; every call is authorized per project and its result is untrusted data;
/// reasoning models think visibly only when the conversation shows it (never mixed into the answer, never a source).
/// The answer language follows <see cref="ReplyLanguage"/>. Sources are only read; a conversation model that is no longer active falls back to
/// the default model with a visible notice (never silently).
/// </summary>
public sealed class ChatService(
    IChatDb db,
    IChatSettingsStore settingsStore,
    ChatOptions options,
    ProjectScopeService projectScope,
    EvidenceRetriever retriever,
    ChatModelRuntime runtime,
    ChatGenerationRegistry registry,
    IUsageRecorder usage,
    ILogger<ChatService> logger,
    IChatModelStore? modelStore = null,
    WebSearchService? webSearch = null,
    ProjectKnowledgeTools? tools = null,
    IReleaseNotesSource? releaseNotes = null,
    IDocumentationSearch? documentation = null,
    IDashboardNames? dashboardNames = null,
    ChatAnswerManager? answers = null,
    ContextIndex.Core.Usage.FeatureUsageCounters? featureUsage = null,
    IAuditLog? audit = null,
    ContextIndex.Core.Extensions.ISavingsMeter? savings = null,
    ChatAttachmentService? attachments = null)
{
    /// <summary>
    /// Audits a change of the caller's chat data: which conversation and which settings (old → new), never the text of questions,
    /// answers, titles or memories.
    /// </summary>
    private async Task AuditAsync(AccessScope scope, string action, string? target, string? details, CancellationToken cancellationToken)
    {
        if (audit is null) return;
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = target, Details = details },
            cancellationToken);
    }

    /// <summary>The audited settings of a conversation (no title, no text).</summary>
    private static (string Name, object? Value)[] AuditState(ChatConversation c) =>
    [
        ("Model", c.Model ?? "(default)"), ("ScopeMode", c.ScopeMode), ("Projects", c.ProjectIdsJson), ("ProjectSearch", c.ProjectSearch),
        ("WebSearch", c.WebSearch), ("DocumentationOnly", c.DocumentationOnly), ("ShowReasoning", c.ShowReasoning), ("Options", c.OptionsJson),
    ];

    private static string? DescribeChange((string Name, object? Value)[] before, (string Name, object? Value)[] after) =>
        AuditChanges.Describe(before.Zip(after, (b, a) => (b.Name, b.Value, a.Value)).ToArray());

    public const int MaxQuestionLength = 4000;
    public const int MaxTitleLength = 200;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ------------------------------------------------------------------ status

    public async Task<ChatStatus> GetStatusAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var settings = await settingsStore.GetAsync(cancellationToken);
        var warnings = new List<string>();
        var models = new List<ChatModelOption>();
        string? preferred = null;
        bool? lastShowReasoning = null;
        if (options.Allowed && settings.Enabled)
        {
            foreach (var backend in runtime.Backends)
            {
                try { models.AddRange((await backend.ListModelsAsync(settings, cancellationToken)).Where(m => settings.IsActive(m.Ref))); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Listing the models of {Provider} failed", backend.Provider);
                }
            }
            var states = runtime.ModelStates();
            var details = PickerDetails(settings);
            models = models.Select(m => m with { Load = LoadStateOf(m.Ref, states, settings, details, scope) }).ToList();
            if (settings.DefaultModel is null) warnings.Add(ServiceMessages.ChatNoModel);
            else if (models.FirstOrDefault(m => m.Ref == settings.DefaultModel) is not { Available: true })
                warnings.Add(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, settings.DefaultModel,
                    models.FirstOrDefault(m => m.Ref == settings.DefaultModel)?.Message ?? ServiceMessages.Format(ServiceMessages.ChatModelNotInstalled, settings.DefaultModel)));
            var user = await db.ChatUserSettings.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
            if (user?.LastModel is { } last && settings.IsActive(last) && models.Any(m => m.Ref == last && m.Available)) preferred = last;
            lastShowReasoning = user?.LastShowReasoning;
        }
        else warnings.Add(options.Allowed ? ServiceMessages.ChatDisabled : ServiceMessages.ChatDisabledByConfiguration);
        var web = WebSearchAvailable(settings);
        return new ChatStatus
        {
            Enabled = options.Allowed && settings.Enabled, AllowedByConfiguration = options.Allowed, DefaultModel = settings.DefaultModel, Models = models,
            Defaults = settings.Defaults, ContextLength = settings.ContextLength, RetentionDays = settings.RetentionDays, Warnings = warnings,
            DefaultProjectSearch = settings.DefaultProjectSearch, DefaultWebSearch = web && settings.DefaultWebSearch, WebSearchAvailable = web,
            WebSearchProvider = web ? WebSearchProviders.DisplayName(settings.WebSearch.Provider) : null,
            WebSearchHost = web && Uri.TryCreate(settings.WebSearch.Endpoint, UriKind.Absolute, out var endpoint) ? endpoint.Authority : null,
            PreferredModel = preferred, Limits = settings.Limits,
            ConversationMemoryAllowed = settings.ConversationMemoryAllowed, UserMemoryAllowed = settings.UserMemoryAllowed,
            DefaultShowReasoning = settings.DefaultShowReasoning, PreferredShowReasoning = lastShowReasoning ?? settings.DefaultShowReasoning,
            WebSearchCanBeEnabled = !web && options.WebSearchAllowed && webSearch is not null,
            ProjectTools = settings.ProjectTools && tools is not null,
            UnloadIdleForRoom = settings.Runtime.UnloadIdleForRoom,
        };
    }

    /// <summary>
    /// The live state of the models a user may choose (loaded, loading or not, running and waiting answers) for the model picker; models that
    /// are not activated are never listed. Cheap: no backend is contacted.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, ModelLoadState>> GetModelStatesAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireUser(scope);
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!options.Allowed || !settings.Enabled) return new Dictionary<string, ModelLoadState>();
        var states = runtime.ModelStates();
        var active = new[] { settings.DefaultModel }.Concat(settings.ActiveModels).Concat(settings.ProjectModels.Values).OfType<string>().Distinct(StringComparer.Ordinal);
        var details = PickerDetails(settings);
        return active.ToDictionary(m => m, m => LoadStateOf(m, states, settings, details, scope), StringComparer.Ordinal);
    }

    /// <summary>What the model picker says beyond the state: the runtime's per-model details and the server-wide load (counts only).</summary>
    private sealed record ModelPickerDetails(IReadOnlyDictionary<string, ModelRuntimeStatus> Models, RuntimeLoad Load);

    private ModelPickerDetails PickerDetails(ChatSettings settings)
    {
        var status = runtime.GetStatus(settings);
        return new ModelPickerDetails(status.Models.DistinctBy(m => m.Ref).ToDictionary(m => m.Ref, StringComparer.Ordinal), runtime.Load);
    }

    /// <summary>
    /// The runtime's state of a model; a model it has not seen is not loaded (local models, with the parallel chats it will have) or an external
    /// endpoint. With what the picker explains: the device and memory, automatic loading, the last load time, why a load failed (without server
    /// paths for users who are not administrators) and the server-wide answers - counts only, never other users' questions.
    /// </summary>
    private ModelLoadState LoadStateOf(string model, IReadOnlyDictionary<string, ModelLoadState> states, ChatSettings settings, ModelPickerDetails details, AccessScope scope)
    {
        var known = ChatModelRef.TryParse(model, out var reference);
        var resident = known && runtime.FindBackend(reference.Provider) is IResidentModelBackend;
        var basic = states.GetValueOrDefault(model) ?? new ModelLoadState(
            known && !resident ? ModelRuntimeStates.External : ModelRuntimeStates.NotLoaded, 0, 0, settings.Runtime.ParallelChats(model));
        var detail = details.Models.GetValueOrDefault(model);
        var placement = detail?.Placement;
        long? memory = placement is { } p ? p.RamBytes + p.VramBytes
            : resident ? (detail?.Memory ?? runtime.EstimateMemory(reference, settings, basic.MaxParallel))?.TotalBytes : null;
        var error = basic.State == ModelRuntimeStates.Failed ? detail?.LastError : null;
        return basic with
        {
            Device = placement is { UsesGpu: true } ? placement.DeviceName : null,
            OnCpu = placement is { UsesGpu: false },
            MemoryBytes = memory is > 0 ? memory : null,
            AutoLoad = resident ? settings.Runtime.AutoLoadAllowed(model) : null,
            LastLoadMs = detail?.LastLoadMs,
            Error = error is null ? null : scope.IsAdministrator ? error : ChatModelRuntime.UserSafe(error),
            ServerRunning = details.Load.Active,
            ServerMaxConcurrent = details.Load.MaxConcurrent,
        };
    }

    /// <summary>
    /// Models a user can switch to when <paramref name="failed"/> cannot answer now: activated models that are loaded (idle ones first), then those
    /// that load automatically and fit next to the loaded ones.
    /// </summary>
    private async Task<IReadOnlyList<ChatModelAlternative>> AlternativesAsync(ChatSettings settings, string failed, CancellationToken cancellationToken)
    {
        var states = runtime.ModelStates();
        var candidates = new List<ChatModelOption>();
        foreach (var backend in runtime.Backends)
        {
            try { candidates.AddRange((await backend.ListModelsAsync(settings, cancellationToken)).Where(m => m.Available && settings.IsActive(m.Ref) && m.Ref != failed)); }
            catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogDebug(ex, "Listing the models of {Provider} failed", backend.Provider); }
        }
        var status = runtime.GetStatus(settings);
        var free = status.MemoryBudgetBytes - status.MemoryReservedBytes;
        var list = new List<(ChatModelAlternative Model, int Rank)>();
        foreach (var option in candidates.DistinctBy(o => o.Ref))
        {
            var state = states.GetValueOrDefault(option.Ref);
            var name = state?.State ?? ModelRuntimeStates.NotLoaded;
            var loaded = name is ModelRuntimeStates.Ready or ModelRuntimeStates.Generating or ModelRuntimeStates.External
                         || (state is null && runtime.FindBackend(ChatModelRef.Parse(option.Ref).Provider) is not IResidentModelBackend);
            if (!loaded)
            {
                if (!settings.Runtime.AutoLoadAllowed(option.Ref) || name is ModelRuntimeStates.Unloading or ModelRuntimeStates.Failed) continue;
                var estimate = runtime.EstimateMemory(ChatModelRef.Parse(option.Ref), settings);
                var roomForOne = status.LoadedModels < settings.Runtime.MaxLoadedModels || settings.Runtime.UnloadIdleForRoom;
                if (!roomForOne || (estimate is not null && estimate.RamBytes > free && !settings.Runtime.UnloadIdleForRoom)) continue;
            }
            var shown = state is null && loaded ? ModelRuntimeStates.External : name;
            var slotFree = (state?.Running ?? 0) < (state?.MaxParallel ?? 1);
            // Loaded local models with a free slot first, then endpoint models, busy loaded models, and models that would load.
            var rank = !loaded ? 3 : shown == ModelRuntimeStates.External ? 1 : slotFree ? 0 : 2;
            list.Add((new ChatModelAlternative { Ref = option.Ref, DisplayName = option.DisplayName, State = shown, Running = state?.Running ?? 0 }, rank));
        }
        return list.OrderBy(a => a.Rank).ThenBy(a => a.Model.DisplayName, StringComparer.CurrentCulture).Select(a => a.Model).Take(5).ToList();
    }

    private bool WebSearchAvailable(ChatSettings settings) =>
        options.WebSearchAllowed && settings.WebSearch.Enabled && webSearch is not null && WebSearchProviders.IsKnown(settings.WebSearch.Provider);

    // ------------------------------------------------------------------ conversations

    public async Task<IReadOnlyList<ChatConversationSummary>> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var rows = await db.ChatConversations.AsNoTracking().Where(c => c.UserId == userId)
            .Select(c => new { Conversation = c, Count = c.Messages.Count }).ToListAsync(cancellationToken);
        return rows.OrderByDescending(r => r.Conversation.UpdatedAt).Select(r => Summary(r.Conversation, r.Count) with { Generating = registry.IsRunning(r.Conversation.Id) })
            .ToList();
    }

    /// <summary>
    /// The owner opened the conversation (or watched its answer arrive): its last answer is seen - the "new answer" mark disappears, also on
    /// the owner's other pages.
    /// </summary>
    public async Task MarkViewedAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var now = DateTimeOffset.UtcNow;
        var updated = await db.ChatConversations.Where(c => c.Id == id && c.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.LastViewedAt, now), cancellationToken);
        if (updated == 0) throw new NotFoundException(ServiceMessages.ChatConversationNotFound);
        answers?.NotifySeen(userId, id);
    }

    /// <summary>Conversations of the caller whose last answer arrived after the caller last opened them (the badge of the navigation).</summary>
    public async Task<int> CountUnseenAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        return await db.ChatConversations.UnseenBy(userId).CountAsync(cancellationToken);
    }

    /// <summary>
    /// The caller's own conversations whose title or one of whose questions contains <paramref name="text"/> (case-insensitive), title
    /// matches first, then the most recently updated, at most <paramref name="limit"/> (global search). Only the caller's questions are
    /// searched, never answers.
    /// </summary>
    public async Task<IReadOnlyList<ChatConversationMatch>> SearchAsync(AccessScope scope, string text, int limit, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var needle = text.Trim().ToLowerInvariant();
        if (needle.Length == 0) return [];
        if (needle.Length > 200) needle = needle[..200];
        limit = Math.Clamp(limit, 1, 50);
        var mine = db.ChatConversations.AsNoTracking().Where(c => c.UserId == userId);
        var byTitle = await mine.Where(c => c.Title.ToLower().Contains(needle))
            .OrderByDescending(c => c.UpdatedAt).Take(limit).Select(c => new { c.Id, c.Title, c.UpdatedAt }).ToListAsync(cancellationToken);
        var byQuestion = await mine
            .SelectMany(c => c.Messages.Where(m => m.Role == ChatRoles.User && m.Content.ToLower().Contains(needle)),
                (c, m) => new { c.Id, c.Title, c.UpdatedAt, MessageId = m.Id, m.Content })
            .OrderByDescending(m => m.MessageId).Take(limit * 4).ToListAsync(cancellationToken);
        var matches = new Dictionary<Guid, ChatConversationMatch>();
        foreach (var row in byTitle) matches[row.Id] = new ChatConversationMatch(row.Id, row.Title, row.UpdatedAt, null);
        foreach (var row in byQuestion)
            matches.TryAdd(row.Id, new ChatConversationMatch(row.Id, row.Title, row.UpdatedAt, Around(row.Content, needle)));
        return matches.Values.OrderBy(m => m.Excerpt is null ? 0 : 1).ThenByDescending(m => m.UpdatedAt).Take(limit).ToList();
    }

    /// <summary>About 120 characters of <paramref name="content"/> around the first occurrence of <paramref name="needle"/>, on one line.</summary>
    private static string Around(string content, string needle)
    {
        var flat = Regex.Replace(content, @"\s+", " ", RegexOptions.None, TimeSpan.FromMilliseconds(200)).Trim();
        if (flat.Length <= 120) return flat;
        var index = Math.Max(0, flat.IndexOf(needle, StringComparison.OrdinalIgnoreCase));
        var start = Math.Max(0, Math.Min(index - 40, flat.Length - 120));
        var end = Math.Min(flat.Length, start + 120);
        return (start > 0 ? "…" : "") + flat[start..end] + (end < flat.Length ? "…" : "");
    }

    public async Task<ChatConversationDetails> CreateAsync(AccessScope scope, CreateConversationRequest request, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var settings = await settingsStore.GetAsync(cancellationToken);
        var (mode, projects) = await ValidateScopeAsync(scope, request.ScopeMode, request.ProjectIds, cancellationToken);
        ValidateModel(request.Model, settings);
        var documentationOnly = request.DocumentationOnly == true;
        var web = !documentationOnly && (request.WebSearch ?? (WebSearchAvailable(settings) && settings.DefaultWebSearch));
        if (web && !WebSearchAvailable(settings)) throw ValidationException.For("WebSearch", ServiceMessages.ChatWebSearchDisabled);
        var title = string.IsNullOrWhiteSpace(request.Title) ? "" : ValidateTitle(request.Title);
        // "Think": the user's last choice, else the administrator's default.
        var user = await UserSettingsAsync(userId, cancellationToken);
        var preferredReasoning = user.LastShowReasoning ?? settings.DefaultShowReasoning;
        var conversation = new ChatConversation
        {
            UserId = userId, Title = title, Model = NullIfEmpty(request.Model), ScopeMode = mode, ProjectIdsJson = JsonSerializer.Serialize(projects, Json),
            OptionsJson = request.Options is null ? null : JsonSerializer.Serialize(Clamp(request.Options, settings), Json),
            ProjectSearch = !documentationOnly && (request.ProjectSearch ?? (mode != ChatScopeModes.All || settings.DefaultProjectSearch)), WebSearch = web,
            DocumentationOnly = documentationOnly,
            ShowReasoning = request.ShowReasoning ?? preferredReasoning,
        };
        db.ChatConversations.Add(conversation);
        if (request.Model is not null) await RememberModelAsync(userId, conversation.Model, cancellationToken);
        // A choice that differs from the preselection was made by the user (Think switched before the first question): remember it.
        if (request.ShowReasoning is { } chosen && chosen != preferredReasoning) RememberShowReasoning(user, chosen);
        await db.SaveChangesAsync(cancellationToken);
        ContextIndex.Core.Diagnostics.ProductMetrics.ConversationCreated(scope.Channel is { Length: > 0 and <= 16 } channel ? channel : "ui");
        await AuditAsync(scope, "chat.conversation-created", conversation.Id.ToString(), AuditChanges.Values(AuditState(conversation)), cancellationToken);
        return await GetAsync(scope, conversation.Id, cancellationToken);
    }

    public async Task<ChatConversationDetails> GetAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: false, cancellationToken);
        var settings = await settingsStore.GetAsync(cancellationToken);
        var messages = await db.ChatMessages.AsNoTracking().Where(m => m.ConversationId == id).OrderBy(m => m.Id).ToListAsync(cancellationToken);
        return new ChatConversationDetails
        {
            Conversation = Summary(conversation, messages.Count),
            Options = Options(conversation),
            Messages = messages.Select(m => View(m, scope)).ToList(),
            ModelUnavailable = conversation.Model is { } model && !settings.IsActive(model),
        };
    }

    public async Task<ChatConversationDetails> UpdateAsync(AccessScope scope, Guid id, UpdateConversationRequest request, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: true, cancellationToken);
        var settings = await settingsStore.GetAsync(cancellationToken);
        var before = AuditState(conversation);
        var previousTitle = conversation.Title;
        if (request.Title is not null) conversation.Title = ValidateTitle(request.Title);
        if (request.Model is not null)
        {
            ValidateModel(request.Model, settings);
            conversation.Model = NullIfEmpty(request.Model);
            await RememberModelAsync(conversation.UserId, conversation.Model, cancellationToken);
        }
        if (request.ScopeMode is not null || request.ProjectIds is not null)
        {
            var (mode, projects) = await ValidateScopeAsync(scope, request.ScopeMode ?? conversation.ScopeMode,
                request.ProjectIds ?? JsonSerializer.Deserialize<List<string>>(conversation.ProjectIdsJson, Json) ?? [], cancellationToken);
            conversation.ScopeMode = mode;
            conversation.ProjectIdsJson = JsonSerializer.Serialize(projects, Json);
        }
        if (request.ProjectSearch is { } projectSearch) conversation.ProjectSearch = projectSearch;
        if (request.WebSearch is { } web)
        {
            if (web && !WebSearchAvailable(settings)) throw ValidationException.For("WebSearch", ServiceMessages.ChatWebSearchDisabled);
            conversation.WebSearch = web;
        }
        // Documentation only is exclusive: turning a search on ends it, turning it on turns the searches off.
        if (request.ProjectSearch == true || request.WebSearch == true) conversation.DocumentationOnly = false;
        if (request.DocumentationOnly is { } only) conversation.DocumentationOnly = only;
        if (conversation.DocumentationOnly) (conversation.ProjectSearch, conversation.WebSearch) = (false, false);
        if (request.Options is not null) conversation.OptionsJson = JsonSerializer.Serialize(Clamp(request.Options, settings), Json);
        if (request.ShowReasoning is { } showReasoning && showReasoning != conversation.ShowReasoning)
        {
            conversation.ShowReasoning = showReasoning;
            // New conversations start with the user's last "Think" choice.
            RememberShowReasoning(await UserSettingsAsync(conversation.UserId, cancellationToken), showReasoning);
        }
        conversation.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        // The title is the user's text: only that it changed.
        var changes = string.Join("; ", new[]
        {
            DescribeChange(before, AuditState(conversation)), previousTitle != conversation.Title ? "Title: changed" : null,
        }.OfType<string>());
        if (changes.Length > 0) await AuditAsync(scope, "chat.conversation-updated", id.ToString(), changes, cancellationToken);
        return await GetAsync(scope, id, cancellationToken);
    }

    public async Task DeleteAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: true, cancellationToken);
        registry.Stop(id, conversation.UserId);
        await db.ChatMessages.Where(m => m.ConversationId == id).ExecuteDeleteAsync(cancellationToken);
        db.ChatConversations.Remove(conversation);
        await db.SaveChangesAsync(cancellationToken);
        attachments?.Store.DeleteConversation(id);
        await AuditAsync(scope, "chat.conversation-deleted", id.ToString(), null, cancellationToken);
    }

    /// <summary>Deletes every conversation of the caller.</summary>
    public async Task<int> DeleteAllAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var ids = await db.ChatConversations.Where(c => c.UserId == userId).Select(c => c.Id).ToListAsync(cancellationToken);
        foreach (var id in ids) registry.Stop(id, userId);
        await db.ChatMessages.Where(m => ids.Contains(m.ConversationId)).ExecuteDeleteAsync(cancellationToken);
        var deleted = await db.ChatConversations.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        foreach (var id in ids) attachments?.Store.DeleteConversation(id);
        await AuditAsync(scope, "chat.conversations-deleted", userId, $"conversations: {deleted}", cancellationToken);
        return deleted;
    }

    /// <summary>
    /// Stops the running answer of a conversation (the partial answer is stored as stopped) and audits it once. The one stop of the API and
    /// of the chat page: a background answer of the page (<see cref="ChatAnswerManager"/>, also while it is still being prepared) and an
    /// answer streamed over the API (the generation registry).
    /// </summary>
    public async Task StopAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: false, cancellationToken);
        var stopped = answers?.Stop(conversation.UserId, id) == true;
        stopped |= registry.Stop(id, conversation.UserId);
        if (!stopped) throw new InvalidOperationException(ServiceMessages.ChatNoGenerationRunning);
        await AuditAsync(scope, "chat.answer-stopped", id.ToString(), null, cancellationToken);
    }

    public bool IsGenerating(Guid id) => registry.IsRunning(id);

    // ------------------------------------------------------------------ memory

    public async Task<ChatMemoryView> GetMemoryAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: false, cancellationToken);
        var settings = await settingsStore.GetAsync(cancellationToken);
        return ConversationMemory(conversation, settings, redacted: false);
    }

    /// <summary>Switches the conversation's memory on or off and/or replaces its text (redacted; an empty text clears it).</summary>
    public async Task<ChatMemoryView> UpdateMemoryAsync(AccessScope scope, Guid id, UpdateMemoryRequest request, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: true, cancellationToken);
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.ConversationMemoryAllowed && (request.Enabled == true || !string.IsNullOrWhiteSpace(request.Memory)))
            throw new InvalidOperationException(ServiceMessages.ChatMemoryNotAllowed);
        var redacted = false;
        var wasEnabled = conversation.MemoryEnabled;
        var previousMemory = conversation.Memory;
        if (request.Memory is not null)
        {
            conversation.Memory = NullIfEmpty(ValidateMemory(request.Memory, out redacted));
            conversation.MemoryUpdatedAt = DateTimeOffset.UtcNow;
        }
        if (request.Enabled is { } enabled) conversation.MemoryEnabled = enabled;
        conversation.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, "chat.memory-updated", id.ToString(), MemoryChange(wasEnabled, conversation.MemoryEnabled, previousMemory, conversation.Memory),
            cancellationToken);
        return ConversationMemory(conversation, settings, redacted);
    }

    /// <summary>Adds the note an answer proposes ("remember that ...") to the conversation's memory and switches the memory on.</summary>
    public async Task<ChatMemoryView> AcceptMemoryProposalAsync(AccessScope scope, Guid id, long messageId, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: true, cancellationToken);
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.ConversationMemoryAllowed) throw new InvalidOperationException(ServiceMessages.ChatMemoryNotAllowed);
        var message = await db.ChatMessages.FirstOrDefaultAsync(m => m.ConversationId == id && m.Id == messageId && m.MemoryProposal != null, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.ChatConversationNotFound);
        conversation.Memory = ValidateMemory(MemoryNotes.Append(conversation.Memory, message.MemoryProposal!), out var redacted);
        conversation.MemoryEnabled = true;
        conversation.MemoryUpdatedAt = conversation.UpdatedAt = DateTimeOffset.UtcNow;
        message.MemoryProposal = null;
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, "chat.memory-proposal-accepted", id.ToString(), $"message: {messageId}", cancellationToken);
        return ConversationMemory(conversation, settings, redacted);
    }

    public async Task DismissMemoryProposalAsync(AccessScope scope, Guid id, long messageId, CancellationToken cancellationToken)
    {
        await LoadAsync(scope, id, tracking: false, cancellationToken);
        var message = await db.ChatMessages.FirstOrDefaultAsync(m => m.ConversationId == id && m.Id == messageId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.ChatConversationNotFound);
        message.MemoryProposal = null;
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, "chat.memory-proposal-dismissed", id.ToString(), $"message: {messageId}", cancellationToken);
    }

    /// <summary>A memory change for the audit log: switched on/off and whether the text changed or was cleared, never the text.</summary>
    private static string? MemoryChange(bool wasEnabled, bool enabled, string? before, string? after)
    {
        var text = before == after ? null : after is null ? "Text: cleared" : "Text: changed";
        return string.Join("; ", new[] { AuditChanges.Change("Enabled", wasEnabled, enabled), text }.OfType<string>()) is { Length: > 0 } changes ? changes : "no changes";
    }

    /// <summary>Rates an answer of the caller's conversation (helpful / not helpful) or removes the rating.</summary>
    public async Task<ChatMessageView> SetFeedbackAsync(AccessScope scope, Guid id, long messageId, ChatFeedbackRequest request, CancellationToken cancellationToken)
    {
        await LoadAsync(scope, id, tracking: false, cancellationToken);
        var value = string.IsNullOrWhiteSpace(request.Feedback) ? null : request.Feedback.Trim().ToLowerInvariant();
        if (!ChatFeedback.IsValid(value)) throw ValidationException.For("Feedback", ServiceMessages.ChatFeedbackInvalid);
        var message = await db.ChatMessages.FirstOrDefaultAsync(m => m.ConversationId == id && m.Id == messageId && m.Role == ChatRoles.Assistant, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.ChatConversationNotFound);
        var previousFeedback = message.Feedback;
        message.Feedback = value;
        // The analytics keep the rating (without any text).
        foreach (var record in await db.ChatUsage.Where(u => u.MessageId == messageId).ToListAsync(cancellationToken)) record.Feedback = value;
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, "chat.feedback-saved", id.ToString(),
            $"message: {messageId}; " + (AuditChanges.Change("Rating", previousFeedback, value) ?? "Rating: unchanged"), cancellationToken);
        return View(message, scope);
    }

    public async Task<ChatMemoryView> GetUserMemoryAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var settings = await settingsStore.GetAsync(cancellationToken);
        var user = await db.ChatUserSettings.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
        return UserMemory(user, settings, redacted: false);
    }

    /// <summary>The user's memory for all conversations (only while an administrator allows it).</summary>
    public async Task<ChatMemoryView> UpdateUserMemoryAsync(AccessScope scope, UpdateMemoryRequest request, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.UserMemoryAllowed && (request.Enabled == true || !string.IsNullOrWhiteSpace(request.Memory)))
            throw new InvalidOperationException(ServiceMessages.ChatMemoryNotAllowed);
        var user = await UserSettingsAsync(userId, cancellationToken);
        var redacted = false;
        var wasEnabled = user.MemoryEnabled;
        var previousMemory = user.Memory;
        if (request.Memory is not null)
        {
            user.Memory = NullIfEmpty(ValidateMemory(request.Memory, out redacted));
            user.MemoryUpdatedAt = DateTimeOffset.UtcNow;
        }
        if (request.Enabled is { } enabled) user.MemoryEnabled = enabled;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, "chat.memory-updated", "user memory", MemoryChange(wasEnabled, user.MemoryEnabled, previousMemory, user.Memory), cancellationToken);
        return UserMemory(user, settings, redacted);
    }

    private static string ValidateMemory(string memory, out bool redacted)
    {
        var text = MemoryNotes.Sanitize(memory, out redacted);
        if (text.Length > ChatMemoryLimits.MaxLength)
            throw ValidationException.For("Memory", ServiceMessages.Format(ServiceMessages.ChatMemoryTooLong, ChatMemoryLimits.MaxLength));
        return text;
    }

    private static ChatMemoryView ConversationMemory(ChatConversation c, ChatSettings settings, bool redacted) => new()
    {
        Scope = ChatMemoryScopes.Conversation, Enabled = c.MemoryEnabled, Memory = c.Memory ?? "", UpdatedAt = c.MemoryUpdatedAt,
        Allowed = settings.ConversationMemoryAllowed, Redacted = redacted,
    };

    private static ChatMemoryView UserMemory(ChatUserSettings? u, ChatSettings settings, bool redacted) => new()
    {
        Scope = ChatMemoryScopes.User, Enabled = u?.MemoryEnabled ?? false, Memory = u?.Memory ?? "", UpdatedAt = u?.MemoryUpdatedAt,
        Allowed = settings.UserMemoryAllowed, Redacted = redacted,
    };

    /// <summary>
    /// The user's chat preferences (tracked), created on first use. Several first requests of a new user can run at once (conversations
    /// started together): the row is inserted only when missing, atomically, and then read - whichever request inserted it.
    /// </summary>
    private async Task<ChatUserSettings> UserSettingsAsync(string userId, CancellationToken cancellationToken)
    {
        if (db.ChatUserSettings.Local.FirstOrDefault(u => u.UserId == userId) is { } tracked) return tracked;
        if (await db.ChatUserSettings.FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken) is { } stored) return stored;
        await db.InsertIfMissingAsync(new ChatUserSettings { UserId = userId }, cancellationToken);
        return await db.ChatUserSettings.FirstAsync(u => u.UserId == userId, cancellationToken);
    }

    /// <summary>The model the user chose last is preselected for new conversations (null: the default model).</summary>
    private async Task RememberModelAsync(string userId, string? model, CancellationToken cancellationToken)
    {
        var user = await UserSettingsAsync(userId, cancellationToken);
        user.LastModel = model;
        user.UpdatedAt = DateTimeOffset.UtcNow;
    }

    private static void RememberShowReasoning(ChatUserSettings user, bool showReasoning)
    {
        user.LastShowReasoning = showReasoning;
        user.UpdatedAt = DateTimeOffset.UtcNow;
    }

    // ------------------------------------------------------------------ answers

    /// <summary>
    /// Asks a question in a conversation (or regenerates its last answer) and streams the answer. The question is stored first; the answer is
    /// stored when the stream ends (complete, stopped by the user or the caller's cancellation, or failed). Errors that occur before the
    /// question is stored are thrown; later errors end the stream with an <see cref="ChatStreamEventTypes.Error"/> event.
    /// </summary>
    public async IAsyncEnumerable<ChatStreamEvent> AskAsync(AccessScope scope, Guid conversationId, AskRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The caller's UI culture (Blazor circuit or HTTP request): short or ambiguous questions are answered in it.
        var uiLanguage = ReplyLanguage.Normalize(request.UiLanguage) ?? ReplyLanguage.Normalize(CultureInfo.CurrentUICulture.Name);
        var question = (request.Question ?? "").Trim();
        if (!request.Regenerate && request.ConsentMessageId is null && question.Length is 0 or > MaxQuestionLength)
            throw ValidationException.For(nameof(AskRequest.Question), ServiceMessages.ChatQuestionLength);
        if (!options.Allowed) throw new InvalidOperationException(ServiceMessages.ChatDisabledByConfiguration);
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.Enabled) throw new InvalidOperationException(ServiceMessages.ChatDisabled);
        var conversation = await LoadAsync(scope, conversationId, tracking: true, cancellationToken);
        // Who asked and how (never the question): regenerations and answers to an access request included.
        await AuditAsync(scope, "chat.question-asked", conversationId.ToString(),
            request.Regenerate ? "regenerate" : request.ConsentMessageId is { } answered ? $"answer to access request {answered}" : null, cancellationToken);

        ChatMessage? regenerated = null;
        List<ChatMessage> replaced = [];
        // The access request this answer follows (the user allowed or declined it, or cannot read any project).
        ChatConsent? answeredConsent = null;
        if (request.ConsentMessageId is { } consentId)
        {
            var card = await db.ChatMessages.AsNoTracking()
                .FirstOrDefaultAsync(m => m.ConversationId == conversationId && m.Id == consentId && m.Status == ChatMessageStatus.Consent, cancellationToken);
            answeredConsent = ReadConsent(card?.ConsentJson);
            if (answeredConsent?.State is not (ChatConsentStates.Allowed or ChatConsentStates.AllowedOnce or ChatConsentStates.Declined or ChatConsentStates.NoProjects)
                || await db.ChatMessages.AnyAsync(m => m.ConversationId == conversationId && m.Id > consentId, cancellationToken))
                throw new InvalidOperationException(ServiceMessages.ChatConsentNotFound);
            // The question of the request is answered again (it is not asked again).
            regenerated = await db.ChatMessages.Where(m => m.ConversationId == conversationId && m.Role == ChatRoles.User && m.Id < consentId)
                              .OrderByDescending(m => m.Id).FirstOrDefaultAsync(cancellationToken)
                          ?? throw new InvalidOperationException(ServiceMessages.ChatConsentNotFound);
            question = regenerated.Content;
        }
        else if (request.Regenerate)
        {
            regenerated = await db.ChatMessages.Where(m => m.ConversationId == conversationId && m.Role == ChatRoles.User).OrderByDescending(m => m.Id)
                              .FirstOrDefaultAsync(cancellationToken)
                          ?? throw new InvalidOperationException(ServiceMessages.ChatNothingToRegenerate);
            var regeneratedId = regenerated.Id;
            // Decided access requests stay in the history; an open one is asked again (or not) with the new answer.
            replaced = (await db.ChatMessages.Where(m => m.ConversationId == conversationId && m.Id > regeneratedId).ToListAsync(cancellationToken))
                .Where(m => m.Status != ChatMessageStatus.Consent || ReadConsent(m.ConsentJson) is null or { State: ChatConsentStates.Pending }).ToList();
            question = regenerated.Content;
        }

        var warnings = new List<string>();
        // A message that is only a request for a reply language ("can you answer in Arabic?") is not a question: nothing is searched or
        // looked up for it, and the answer confirms the switch. Later answers follow it (ReplyLanguage.Resolve).
        var languageSwitch = ReplyLanguage.FindRequest(question) is { IsWholeMessage: true };
        // "Help with ContextIndex": every question is answered from the product documentation only; no project, web page or note is read.
        var documentationOnly = conversation.DocumentationOnly;
        var projectSearch = conversation.ProjectSearch;
        var web = WebSearchAvailable(settings) && conversation.WebSearch;
        if (conversation.WebSearch && !web && !languageSwitch) warnings.Add(ServiceMessages.ChatWebSearchSkipped);
        var requested = JsonSerializer.Deserialize<List<string>>(conversation.ProjectIdsJson, Json) ?? [];
        IReadOnlyList<string> projects = projectSearch
            ? await projectScope.ResolveAsync(scope, conversation.ScopeMode == ChatScopeModes.All ? null : requested, false, cancellationToken)
            : [];
        if (!documentationOnly && answeredConsent is { State: ChatConsentStates.AllowedOnce } once)
        {
            // Allowed once: this answer reads the chosen projects (the permissions are checked again now); the conversation keeps its scope.
            projects = once.AllProjects ? await projectScope.ResolveAsync(scope, null, false, cancellationToken)
                : once.AllowedProjectIds.Count > 0 ? await projectScope.ResolveAsync(scope, once.AllowedProjectIds, false, cancellationToken) : [];
            projectSearch = projects.Count > 0;
        }
        var modelText = settings.ResolveModel(conversation.Model, projects) ?? throw new ChatModelUnavailableException(ServiceMessages.ChatNoModel);
        if (conversation.Model is { } own && !string.Equals(own, modelText, StringComparison.Ordinal) && !settings.IsActive(own))
            warnings.Add(ServiceMessages.Format(ServiceMessages.ChatModelFallback, own, modelText));
        var model = ChatModelRef.Parse(modelText);
        var backend = runtime.FindBackend(model.Provider)
                      ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderUnknown, modelText));
        var availability = await backend.CheckAsync(model, settings, cancellationToken);
        if (!availability.Available)
            throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, modelText, availability.Message ?? ""));
        if (attachments is not null) await attachments.EnsureSendableAsync(conversationId, regenerated?.Id, backend, modelText, settings, cancellationToken);

        var generation = registry.Begin(conversationId, conversation.UserId, cancellationToken);
        try
        {
            var stopwatch = Stopwatch.StartNew();
            if (languageSwitch)
            {
                // The conversation keeps its search choices; only this answer reads no project and no web page.
                (projectSearch, web, projects) = (false, false, []);
            }
            var effective = settings.Effective(Options(conversation));
            var history = await HistoryAsync(scope, conversationId, effective.HistoryTurns!.Value, regenerated?.Id, cancellationToken);
            var questionMessage = regenerated;
            var firstAnswer = !await db.ChatMessages.AnyAsync(m => m.ConversationId == conversationId && m.Role == ChatRoles.Assistant
                                                                   && m.Status != ChatMessageStatus.Consent, cancellationToken);
            if (questionMessage is null)
            {
                questionMessage = new ChatMessage { ConversationId = conversationId, Role = ChatRoles.User, Content = question, Status = ChatMessageStatus.Complete };
                db.ChatMessages.Add(questionMessage);
                // The user asked something else instead of deciding: open access requests are no longer answered.
                await SkipOpenConsentsAsync(conversationId, cancellationToken);
            }
            if (string.IsNullOrWhiteSpace(conversation.Title)) conversation.Title = TitleFrom(question);
            conversation.UpdatedAt = DateTimeOffset.UtcNow;
            // "Being written" from now on, with the question: a process that ends before the answer is stored leaves the mark, and the next
            // start stores the answer as interrupted (ChatAnswerRecovery). The checkpoint of an earlier answer is discarded.
            conversation.AnswerStartedAt = DateTimeOffset.UtcNow;
            conversation.PartialProjectIdsJson = JsonSerializer.Serialize(projects, Json);
            await db.SaveChangesAsync(cancellationToken);
            await ClearCheckpointAsync(conversationId);
            // The waiting attachments go with a new question (not with a regeneration).
            if (regenerated is null) attachments?.Send(conversationId, questionMessage.Id);
            yield return new ChatStreamEvent
            {
                Type = ChatStreamEventTypes.Started, ConversationId = conversationId, Model = modelText, ProjectIds = projects, Message = View(questionMessage, scope),
            };

            // A question about the user's own projects in a conversation without project search: ask for access first. The model is not
            // asked, and nothing about the projects reaches it before the user allows it (the request lists the readable projects only).
            if (!projectSearch && !documentationOnly && !languageSwitch && answeredConsent is null && ProjectQuestionRouter.AsksAboutOwnProjects(question))
            {
                var card = await ConsentRequestAsync(scope, conversationId, ChatConsentReasons.Question, generation.Token);
                await SaveConsentRequestAsync(conversation, card, replaced);
                var consentView = View(card, scope);
                yield return new ChatStreamEvent { Type = ChatStreamEventTypes.ConsentRequired, ConversationId = conversationId, Consent = consentView.Consent, Message = consentView };
                yield return new ChatStreamEvent { Type = ChatStreamEventTypes.Done, ConversationId = conversationId, Message = consentView, Warnings = [] };
                yield break;
            }

            // Stopped while the answer is prepared (history, memory, project tools, search, web search): the remaining steps end at once (their
            // token is cancelled), the model is not asked, and the answer is stored as stopped like one stopped while the model writes - not as
            // a failure of the background answer.
            bool StoppedEarly(Exception ex) => ex is OperationCanceledException && generation.IsCancellationRequested;

            var analysis = QuestionAnalyzer.Analyze(question);
            // Language rule: an explicit request of this or an earlier question, else the question's clear language, else the UI language.
            var questionId = questionMessage.Id;
            List<string> earlier = [];
            try
            {
                earlier = await db.ChatMessages.AsNoTracking()
                    .Where(m => m.ConversationId == conversationId && m.Role == ChatRoles.User && m.Id < questionId)
                    .OrderByDescending(m => m.Id).Select(m => m.Content).Take(50).ToListAsync(cancellationToken);
            }
            catch (Exception ex) when (StoppedEarly(ex)) { }
            string language;
            try { language = ReplyLanguage.Resolve(question, earlier, uiLanguage).Language; }
            catch (RegexMatchTimeoutException) { language = uiLanguage ?? "en"; }
            var catalogEntry = model.Provider == "local" && modelStore?.Find(model.Name) is { CatalogId: { } catalogId }
                ? ChatModelCatalog.Find(catalogId, options.AdditionalCatalog) : null;
            var capabilities = backend.Capabilities(model);
            var showReasoning = capabilities.Reasoning && conversation.ShowReasoning;
            Func<string, int> count = text => backend.CountTokens(model, text);

            // Memory notes the user saved (conversation, and optionally all conversations).
            List<ChatMemorySource> memory = [];
            if (!documentationOnly)
            {
                try { memory = await MemoryForPromptAsync(conversation, settings, count, warnings, cancellationToken); }
                catch (Exception ex) when (StoppedEarly(ex)) { }
            }

            // Read-only project tools: the projects in scope (always with project search), and the project data the question asks for.
            var projectData = new List<ChatProjectData>();
            IReadOnlyList<ProjectInScope> inScope = [];
            var plan = ToolPlan.None;
            var toolsEnabled = projectSearch && settings.ProjectTools && tools is not null && projects.Count > 0;

            // Documentation: a question about ContextIndex or its dashboard gets the product documentation as its first source, in every
            // mode (public: no project is read); in the documentation mode every question does. Never for other questions otherwise;
            // "what's new" is the release notes' question (below).
            var notesQuery = releaseNotes is null || languageSwitch ? null : ReleaseNotesTool.Plan(question, releaseNotes);
            var documented = false;
            var covered = notesQuery is not null;
            if (documentation is not null && !languageSwitch && notesQuery is null
                && (documentationOnly || DocumentationTool.Asks(question, language, dashboardNames)))
            {
                var stopwatchDocumentation = Stopwatch.StartNew();
                ToolResult? found = null;
                try { found = DocumentationTool.Execute(documentation, question, language); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "The documentation search for conversation {Conversation} failed", conversationId);
                }
                if (found is not null)
                {
                    documented = true;
                    covered = found.ResultCount > 0;
                    var documentationData = ToData(found with { DurationMs = (int)stopwatchDocumentation.ElapsedMilliseconds }, projectData.Count + 1,
                        ChatToolTriggers.Question, count);
                    projectData.Add(documentationData);
                    yield return new ChatStreamEvent { Type = ChatStreamEventTypes.Tool, ConversationId = conversationId, ProjectData = documentationData };
                }
            }

            // Said by the application as well: a model may not say it, however clearly it is told to.
            if (documentationOnly && !covered && !languageSwitch) warnings.Add(ServiceMessages.ChatDocumentationNotCovered);

            if (toolsEnabled)
            {
                try
                {
                    inScope = await tools!.DescribeScopeAsync(scope, projects, generation.Token);
                    plan = ProjectQuestionRouter.Plan(question, inScope);
                }
                catch (Exception ex) when (StoppedEarly(ex)) { }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "The project tools for conversation {Conversation} are unavailable", conversationId);
                    inScope = [];
                }
            }
            if (inScope.Count > 0)
            {
                var listed = new ToolResult(ChatTools.ListProjects, ProjectKnowledgeTools.ScopeText(inScope))
                {
                    ResultCount = inScope.Count, ProjectIds = inScope.Select(p => p.Id).ToList(), Arguments = "{}",
                };
                var scopeData = ToData(listed, projectData.Count + 1, plan.AsksForProjects ? ChatToolTriggers.Question : ChatToolTriggers.Context, count);
                projectData.Add(scopeData);
                if (plan.AsksForProjects)
                    yield return new ChatStreamEvent { Type = ChatStreamEventTypes.Tool, ConversationId = conversationId, ProjectData = scopeData };
                foreach (var call in plan.Calls)
                {
                    ToolResult result;
                    try { result = await tools!.ExecuteAsync(scope, inScope, call.Tool, call.Arguments, settings.ProjectToolsReadDisk, generation.Token); }
                    catch (Exception ex) when (StoppedEarly(ex)) { break; }
                    var data = ToData(result, projectData.Count + 1, ChatToolTriggers.Question, count);
                    projectData.Add(data);
                    yield return new ChatStreamEvent { Type = ChatStreamEventTypes.Tool, ConversationId = conversationId, ProjectData = data };
                }
            }

            // Release notes: "what's new in this version?" is answered from the installed build's changelog in every mode (public to every
            // signed-in user: no project is read, no permission needed). Highlights of the installed version first.
            if (notesQuery is not null)
            {
                var stopwatchNotes = Stopwatch.StartNew();
                var notes = ReleaseNotesTool.Execute(releaseNotes!, notesQuery) with
                {
                    Arguments = JsonSerializer.Serialize(new { version = notesQuery.Version, topics = notesQuery.Topics }, Json),
                    DurationMs = (int)stopwatchNotes.ElapsedMilliseconds,
                };
                var notesData = ToData(notes, projectData.Count + 1, ChatToolTriggers.Question, count);
                projectData.Add(notesData);
                yield return new ChatStreamEvent { Type = ChatStreamEventTypes.Tool, ConversationId = conversationId, ProjectData = notesData };
            }

            // Project search: nothing found (or a failed search) is not a refusal - the model answers and the answer is labelled.
            var evidence = new List<ChatEvidence>();
            var noProjectEvidence = false;
            if (projectSearch)
            {
                try
                {
                    var retrieval = await retriever.RetrieveAsync(scope, question, analysis, projects,
                        new RetrievalLimits(effective.MaxEvidence!.Value, effective.ContextBudgetTokens!.Value, settings.RelationshipExpansion, count)
                        {
                            Broad = plan.AsksForProjects,
                        }, generation.Token);
                    evidence.AddRange(retrieval.Evidence);
                    warnings.AddRange(retrieval.Warnings);
                }
                catch (Exception ex) when (StoppedEarly(ex)) { }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Retrieval for conversation {Conversation} failed", conversationId);
                    warnings.Add(ServiceMessages.Format(ServiceMessages.ChatRetrievalFailed, SafeErrors.MessageFor(ex)));
                }
                if (evidence.Count == 0 && projectData.Count(d => d.Trigger != ChatToolTriggers.Context) == 0 && !generation.IsCancellationRequested)
                {
                    noProjectEvidence = true;
                    warnings.Add(ServiceMessages.ChatNoProjectEvidence);
                }
            }
            yield return new ChatStreamEvent
            {
                Type = ChatStreamEventTypes.Evidence, ConversationId = conversationId, Evidence = evidence, Warnings = warnings.ToList(), ProjectIds = projects,
            };

            // Web search: only the question leaves the server; result pages come from the public internet only.
            var webSources = new List<ChatWebSource>();
            WebSearchOutcome? outcome = null;
            if (web)
            {
                try { outcome = await webSearch!.SearchAsync(question, settings.WebSearch, count, generation.Token); }
                catch (Exception ex) when (StoppedEarly(ex)) { }
            }
            if (outcome is not null)
            {
                webSources.AddRange(outcome.Sources);
                warnings.AddRange(outcome.Warnings);
                yield return new ChatStreamEvent
                {
                    Type = ChatStreamEventTypes.Web, ConversationId = conversationId, WebSources = webSources, Warnings = outcome.Warnings,
                };
            }

            var anySources = evidence.Count > 0 || webSources.Count > 0;
            var offerTools = toolsEnabled && inScope.Count > 0 && capabilities.Tools;
            var suffix = (anySources && catalogEntry?.CitationReminder == true ? PromptBuilder.CitationReminder(evidence.Count > 0, webSources.Count > 0) : "")
                         // The model's own answer rules; {language} is the reply language by name (an English rule after the question otherwise pulls the answer into English).
                         + (catalogEntry?.PromptSuffix?.Replace("{language}", PromptBuilder.LanguageName(language)) ?? "")
                         // Hybrid reasoning models (Qwen3): thinking only when the conversation shows it; otherwise off for speed.
                         + (capabilities.ReasoningSwitch ? showReasoning ? " /think" : " /no_think" : "");
            var reasoningTokens = showReasoning ? settings.ReasoningBudgetTokens : 0;
            var accessDeclined = !projectSearch && !documentationOnly && !languageSwitch && answeredConsent?.State is ChatConsentStates.Declined or ChatConsentStates.NoProjects;
            IReadOnlyList<ChatToolDefinition>? offered = offerTools
                ? [.. ProjectKnowledgeTools.Definitions, .. releaseNotes is null ? [] : new[] { ReleaseNotesTool.Definition },
                    .. documentation is null ? [] : new[] { DocumentationTool.Definition }]
                : null;
            ChatAttachmentPrompt? attached = null;
            if (attachments is not null)
            {
                try
                {
                    var readsImages = await ChatAttachmentService.ReadsImagesAsync(backend, modelText, settings, generation.Token);
                    attached = await attachments.PrepareAsync(conversationId, questionMessage.Id, readsImages, settings.ContextLength / 2, count, warnings, generation.Token);
                }
                catch (Exception ex) when (StoppedEarly(ex)) { }
            }
            // The attachments take their room first: the history and the sources are fitted into what is left.
            var messages = FitPrompt(question, language, evidence, webSources, memory, projectData, offered, projectSearch,
                web, history, suffix, settings, effective.MaxOutputTokens!.Value + reasoningTokens + (attached?.Tokens ?? 0), count, warnings, accessDeclined, languageSwitch,
                documentationOnly);
            if (attached is not null) messages = attached.ApplyTo(messages);
            // General chat (no sources) uses the model's recommended chat temperature unless the conversation sets its own; answers grounded
            // in sources keep the configured (lower) temperature. Sampling follows the model card of catalog models (thinking mode: its own).
            var ownTemperature = Options(conversation).Temperature is not null;
            var temperature = !ownTemperature && showReasoning && catalogEntry?.ReasoningTemperature is { } reasoningTemperature ? reasoningTemperature
                : !anySources && !documented && !documentationOnly && !ownTemperature && catalogEntry?.ChatTemperature is { } chatTemperature ? chatTemperature : effective.Temperature!.Value;
            var topP = showReasoning ? catalogEntry?.ReasoningTopP ?? catalogEntry?.TopP : catalogEntry?.TopP;
            var stats = new GenerationStats();
            var channel = Channel.CreateUnbounded<ChatStreamEvent>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
            var answer = new StringBuilder();
            var reasoning = new StringBuilder();
            var firstTokenMs = 0;
            long reasoningStartMs = -1, reasoningEndMs = -1;
            var reasoningAnnounced = false;
            var toolRoundsExhausted = false;
            Exception? failure = null;
            var producer = Task.Run(async () =>
            {
                try
                {
                    // Stopped while the answer was prepared: the model is not asked (no queue, no model load).
                    generation.Token.ThrowIfCancellationRequested();
                    var generating = false;
                    var turn = messages.ToList();
                    for (var round = 0; ; round++)
                    {
                        var splitter = new ModelOutputSplitter();
                        var roundStats = new GenerationStats();
                        await foreach (var token in runtime.GenerateAsync(new GenerationRequest
                                           {
                                               Model = model, Messages = turn, Temperature = temperature, MaxOutputTokens = effective.MaxOutputTokens!.Value + reasoningTokens,
                                               TopP = topP, TopK = catalogEntry?.TopK, MinP = catalogEntry?.MinP, RepeatPenalty = catalogEntry?.RepeatPenalty,
                                               Settings = settings, CorrelationId = conversationId.ToString("N"), Thinking = capabilities.Reasoning ? showReasoning : null,
                                           }, roundStats, new GenerationProgress
                                           {
                                               // Live: the position again whenever the queue moves, with the model's parallel chats.
                                               QueueChanged = queue => channel.Writer.WriteAsync(new ChatStreamEvent
                                               {
                                                   Type = ChatStreamEventTypes.Queued, ConversationId = conversationId, Model = modelText, QueuePosition = queue.Position,
                                                   ParallelChats = queue.ParallelChats, OwnParallelChats = queue.OwnParallelChats, ServerLimit = queue.ServerLimit,
                                               }, generation.Token).AsTask(),
                                               LoadingBecause = info => channel.Writer.WriteAsync(new ChatStreamEvent
                                               {
                                                   Type = ChatStreamEventTypes.Loading, ConversationId = conversationId, Model = modelText,
                                                   LoadReason = info.UnloadedBy switch
                                                   {
                                                       ModelRuntimeEventKinds.UnloadedIdle => new ChatLoadReason(ChatLoadReason.EnergyIdle, info.IdleMinutes),
                                                       ModelRuntimeEventKinds.UnloadedSchedule => new ChatLoadReason(ChatLoadReason.EnergySchedule, Schedule: info.Schedule),
                                                       _ => null,
                                                   },
                                               }, generation.Token).AsTask(),
                                               LoadProgressChanged = load => channel.Writer.WriteAsync(new ChatStreamEvent
                                               {
                                                   Type = ChatStreamEventTypes.LoadProgress, ConversationId = conversationId, Model = modelText, LoadProgress = load,
                                               }, generation.Token).AsTask(),
                                           },
                                           generation.Token))
                        {
                            if (!generating)
                            {
                                generating = true;
                                await channel.Writer.WriteAsync(new ChatStreamEvent { Type = ChatStreamEventTypes.Generating, ConversationId = conversationId, Model = modelText },
                                    CancellationToken.None);
                            }
                            await EmitAsync(splitter.Push(token), splitter.Reasoning);
                        }
                        await EmitAsync(splitter.Flush(), false);
                        stats.PromptTokens += roundStats.PromptTokens;
                        stats.CompletionTokens += roundStats.CompletionTokens;
                        stats.LoadMs += roundStats.LoadMs;
                        stats.Accelerator = roundStats.Accelerator ?? stats.Accelerator;
                        if (splitter.ToolCalls.Count == 0 || !offerTools) break;
                        if (round >= MaxToolRounds)
                        {
                            toolRoundsExhausted = true;
                            break;
                        }
                        // The model called tools: run them (read-only, authorized), give the results back and let it continue.
                        var results = new List<ChatProjectData>();
                        var calls = new StringBuilder();
                        foreach (var raw in splitter.ToolCalls.Take(MaxToolCallsPerRound))
                        {
                            var (name, arguments) = ParseToolCall(raw);
                            var result = name is null
                                ? new ToolResult("invalid", "Error: the tool call is not valid JSON of the form {\"name\": ..., \"arguments\": {...}}.") { Error = "invalid tool call" }
                                : name == ChatTools.ReleaseNotes && releaseNotes is not null ? ReleaseNotesTool.Execute(releaseNotes, arguments)
                                : name == ChatTools.Documentation && documentation is not null ? DocumentationTool.Execute(documentation, arguments, language)
                                : await tools!.ExecuteAsync(scope, inScope, name, arguments, settings.ProjectToolsReadDisk, generation.Token);
                            var data = ToData(result, projectData.Count + 1, ChatToolTriggers.Model, count);
                            projectData.Add(data);
                            results.Add(data);
                            calls.Append("<tool_call>\n").Append(raw.Length > 2000 ? raw[..2000] : raw).Append("\n</tool_call>\n");
                            await channel.Writer.WriteAsync(new ChatStreamEvent { Type = ChatStreamEventTypes.Tool, ConversationId = conversationId, ProjectData = data },
                                CancellationToken.None);
                        }
                        turn.Add(new ChatPromptMessage(ChatPromptMessage.Assistant, (answer.Length > 0 ? answer + "\n" : "") + calls.ToString().TrimEnd()));
                        turn.Add(new ChatPromptMessage(ChatPromptMessage.User, PromptBuilder.ToolResponse(results, Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(8)))));
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    if (reasoningStartMs >= 0 && reasoningEndMs < 0) reasoningEndMs = stopwatch.ElapsedMilliseconds;
                    channel.Writer.TryComplete();
                }
            }, CancellationToken.None);

            async Task EmitAsync(OutputPiece piece, bool insideReasoning)
            {
                if (piece.Reasoning.Length > 0)
                {
                    if (reasoningStartMs < 0 && !string.IsNullOrWhiteSpace(piece.Reasoning)) reasoningStartMs = stopwatch.ElapsedMilliseconds;
                    if (reasoningStartMs >= 0)
                    {
                        if (showReasoning)
                        {
                            if (reasoning.Length < MaxReasoningLength) reasoning.Append(piece.Reasoning);
                            await channel.Writer.WriteAsync(new ChatStreamEvent { Type = ChatStreamEventTypes.Reasoning, ConversationId = conversationId, Text = piece.Reasoning },
                                CancellationToken.None);
                        }
                        else if (!reasoningAnnounced)
                        {
                            // The model thinks although it was not asked to show it: the phase is still visible ("Thinking ..."), the text is not.
                            reasoningAnnounced = true;
                            await channel.Writer.WriteAsync(new ChatStreamEvent { Type = ChatStreamEventTypes.Reasoning, ConversationId = conversationId }, CancellationToken.None);
                        }
                    }
                }
                if (!insideReasoning && reasoningStartMs >= 0 && reasoningEndMs < 0 && piece.Visible.Length > 0) reasoningEndMs = stopwatch.ElapsedMilliseconds;
                if (piece.Visible.Length == 0) return;
                if (answer.Length == 0) firstTokenMs = (int)stopwatch.ElapsedMilliseconds;
                answer.Append(piece.Visible);
                await channel.Writer.WriteAsync(new ChatStreamEvent { Type = ChatStreamEventTypes.Token, ConversationId = conversationId, Text = piece.Visible },
                    CancellationToken.None);
            }

            await foreach (var item in channel.Reader.ReadAllAsync(CancellationToken.None))
            {
                if (cancellationToken.IsCancellationRequested) generation.Cancel();
                yield return item;
            }
            await producer;

            var stopped = failure is OperationCanceledException && generation.IsCancellationRequested;
            var content = answer.ToString().Trim();
            if (toolRoundsExhausted) warnings.Add(ServiceMessages.ChatToolRoundsExhausted);
            var check = CitationValidator.Validate(content, evidence, webSources, memory, projectData);
            if (check.Invalid.Count > 0) warnings.Add(ServiceMessages.Format(ServiceMessages.ChatInvalidCitationsWarning, string.Join(", ", check.Invalid)));
            var attribution = AnswerAttribution.Analyze(content, evidence, webSources, projectSearch, web, noProjectEvidence, web && webSources.Count == 0, memory, projectData);
            // An answer based on project data (cited or by its numbers) is not "without sources".
            if (failure is null && content.Length > 0 && anySources && check.Valid.Count == 0 && !check.WebCited.Any(id => id[0] is 'W' or 'D') && !attribution.ProjectData)
                warnings.Add(ServiceMessages.ChatNoCitationsWarning);
            if (failure is null && stats.CompletionTokens >= effective.MaxOutputTokens!.Value + reasoningTokens) warnings.Add(ServiceMessages.ChatAnswerTruncated);
            if (check.UnknownFiles.Count > 0) warnings.Add(ServiceMessages.Format(ServiceMessages.ChatUnknownFilesWarning, string.Join(", ", check.UnknownFiles)));
            string status;
            string? error = null;
            string? code = null;
            if (failure is null) status = ChatMessageStatus.Complete;
            else if (stopped) status = ChatMessageStatus.Stopped;
            else
            {
                status = ChatMessageStatus.Error;
                (error, code) = failure switch
                {
                    ChatBusyException busy => (busy.Message, "busy"),
                    ChatTimeoutException timeout => (timeout.Message, "timeout"),
                    ChatModelUnavailableException unavailable => (unavailable.Message, "model-unavailable"),
                    ChatModelNotLoadedException notLoaded => (notLoaded.Message, "model-not-loaded"),
                    ChatModelNoRoomException noRoom => (noRoom.Message, "model-no-room"),
                    ChatModelLoadFailedException loadFailed => (loadFailed.Message, "model-load-failed"),
                    ChatModelEjectedException ejected => (ejected.Message, "model-ejected"),
                    ChatModelLoadCancelledException cancelled => (cancelled.Message, "model-load-cancelled"),
                    _ => (SafeErrors.MessageFor(failure), "failed"),
                };
                // The runtime logged load failures, refusals and ejects already (application log, audit, the model's event log).
                if (failure is not (ChatBusyException or ChatTimeoutException or ChatModelUnavailableException or ChatModelNotLoadedException or ChatModelNoRoomException
                    or ChatModelLoadFailedException or ChatModelEjectedException or ChatModelLoadCancelledException))
                    logger.LogError(failure, "Generation for conversation {Conversation} with {Model} failed", conversationId, modelText);
            }
            // A model that cannot answer now: offer the models the user can switch to.
            IReadOnlyList<ChatModelAlternative>? alternatives = null;
            if (code is "model-not-loaded" or "model-no-room" or "model-load-failed")
            {
                try { alternatives = await AlternativesAsync(settings, modelText, CancellationToken.None); }
                catch (Exception ex) when (ex is not OperationCanceledException) { logger.LogWarning(ex, "Listing alternative models failed"); }
            }
            var finalWarnings = warnings.Distinct(StringComparer.Ordinal).ToList();
            var reasoningText = showReasoning && reasoning.Length > 0 ? reasoning.ToString().Trim() : null;
            var message = new ChatMessage
            {
                ConversationId = conversationId, Role = ChatRoles.Assistant, Model = modelText, Content = content, Status = status, Error = error,
                EvidenceJson = JsonSerializer.Serialize(evidence, Json), CitationsJson = JsonSerializer.Serialize(check.Valid, Json),
                InvalidCitationsJson = JsonSerializer.Serialize(check.Invalid, Json), WarningsJson = JsonSerializer.Serialize(finalWarnings, Json),
                ProjectIdsJson = JsonSerializer.Serialize(evidence.Select(e => e.ProjectId).Concat(projectData.SelectMany(d => d.ProjectIds))
                    .Distinct(StringComparer.Ordinal).ToList(), Json),
                WebSourcesJson = JsonSerializer.Serialize(webSources, Json), MemoryJson = JsonSerializer.Serialize(memory, Json),
                AttributionJson = JsonSerializer.Serialize(attribution, Json), ProjectDataJson = projectData.Count == 0 ? null : JsonSerializer.Serialize(projectData, Json),
                Reasoning = reasoningText is { Length: > MaxReasoningLength } longText ? longText[..MaxReasoningLength] : reasoningText,
                ReasoningMs = reasoningStartMs >= 0 && reasoningEndMs >= reasoningStartMs ? (int)(reasoningEndMs - reasoningStartMs) : 0,
                MemoryProposal = settings.ConversationMemoryAllowed && status != ChatMessageStatus.Error ? MemoryNotes.DetectProposal(question) : null,
                PromptTokens = stats.PromptTokens, CompletionTokens = stats.CompletionTokens > 0 ? stats.CompletionTokens : TokenEstimator.Estimate(content),
                DurationMs = (int)stopwatch.ElapsedMilliseconds, FirstTokenMs = firstTokenMs,
                Accelerator = stats.Accelerator is { Length: > 0 } accelerator ? accelerator[..Math.Min(accelerator.Length, 200)] : null,
            };
            // A regenerated answer replaces the previous one unless the new attempt failed.
            await SaveAnswerAsync(conversation, message, status == ChatMessageStatus.Error ? [] : replaced, new ChatUsageRecord
            {
                UserId = conversation.UserId, ConversationId = conversationId, Model = modelText, Channel = scope.Channel is { Length: > 0 and <= 16 } channelName ? channelName : "ui",
                Status = status, NewConversation = firstAnswer, Regenerated = request.Regenerate, ProjectSearch = projectSearch, Reasoning = showReasoning,
                DocumentationOnly = documentationOnly,
                PromptTokens = message.PromptTokens, CompletionTokens = message.CompletionTokens, DurationMs = message.DurationMs, FirstTokenMs = firstTokenMs,
                ToolCalls = projectData.Count(d => d.Trigger != ChatToolTriggers.Context), WebSearches = web ? 1 : 0,
            });
            Record(scope, projects, stopwatch, evidence.Count + webSources.Count, success: status != ChatMessageStatus.Error);
            if (status != ChatMessageStatus.Error)
                // The context given to the model: its prompt tokens as the chat model counted them ("model"; 0 and "chars4" when the backend reported none).
                savings?.Record(new ContextIndex.Core.Extensions.SavingsObservation("chat", "answer", projects.Count == 1 ? projects[0] : null, conversation.UserId,
                    message.PromptTokens, null, message.DurationMs, evidence.Count + webSources.Count,
                    stats.PromptTokens > 0 ? ContextIndex.Core.Plugins.TokenCountingMethods.Model : ContextIndex.Core.Plugins.TokenCountingMethods.Chars4));
            ContextIndex.Core.Diagnostics.ProductMetrics.ChatAnswer(modelText, scope.Channel is { Length: > 0 and <= 16 } metricChannel ? metricChannel : "ui", status, message.PromptTokens,
                message.CompletionTokens, message.DurationMs, firstTokenMs, evidence.Count + webSources.Count, projectData.Count(d => d.Trigger != ChatToolTriggers.Context), web ? 1 : 0);
            // The model answered that it cannot see the user's projects although the question was about them: offer access after the answer.
            // Both signals are required (the question mentions projects, the answer's first sentences say "no access") to keep this rare.
            ChatMessageView? followUp = null;
            if (status == ChatMessageStatus.Complete && !projectSearch && !documentationOnly && !languageSwitch && answeredConsent is null && ProjectQuestionRouter.MentionsProjects(question)
                && ProjectQuestionRouter.SaysNoProjectAccess(content))
            {
                try
                {
                    var card = await ConsentRequestAsync(scope, conversationId, ChatConsentReasons.ModelNoAccess, CancellationToken.None);
                    if (ReadConsent(card.ConsentJson) is { State: ChatConsentStates.Pending })
                    {
                        await SaveConsentRequestAsync(conversation, card, []);
                        followUp = View(card, scope);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "The access request after the answer of conversation {Conversation} could not be stored", conversationId);
                }
            }
            if (followUp is not null)
                yield return new ChatStreamEvent { Type = ChatStreamEventTypes.ConsentRequired, ConversationId = conversationId, Consent = followUp.Consent, Message = followUp };
            yield return status == ChatMessageStatus.Error
                ? new ChatStreamEvent { Type = ChatStreamEventTypes.Error, ConversationId = conversationId, Error = error, Code = code, Message = View(message, scope), Alternatives = alternatives }
                : new ChatStreamEvent { Type = ChatStreamEventTypes.Done, ConversationId = conversationId, Message = View(message, scope), Warnings = finalWarnings };
        }
        finally
        {
            // An abandoned stream (the consumer stopped reading) stops its generation as well.
            try { generation.Cancel(); }
            catch (ObjectDisposedException) { }
            registry.End(conversationId, generation);
        }
    }

    /// <summary>Rounds of tool calls a model may make for one answer (each round runs the model again).</summary>
    public const int MaxToolRounds = 3;
    public const int MaxToolCallsPerRound = 3;
    /// <summary>Characters of reasoning that are stored with an answer.</summary>
    public const int MaxReasoningLength = 32_000;
    /// <summary>Tokens of one tool result in the prompt (file excerpts may use twice as much).</summary>
    public const int MaxToolResultTokens = 1500;

    /// <summary>A tool result as a delimited project data source (redacted, shortened to the tool budget).</summary>
    private static ChatProjectData ToData(ToolResult result, int number, string trigger, Func<string, int> count)
    {
        var text = SecretRedactor.Redact(result.Text, out var redacted);
        var budget = result.Tool == ChatTools.ReadFile ? MaxToolResultTokens * 2 : MaxToolResultTokens;
        var truncated = false;
        if (count(text) > budget)
        {
            var lines = text.Split('\n');
            var keep = lines.Length;
            // The most lines that fit (a binary search; cutting a quarter at a time could drop far more than needed).
            int low = 1, high = lines.Length;
            while (low < high)
            {
                var mid = (low + high + 1) / 2;
                if (count(string.Join('\n', lines[..mid])) <= budget) low = mid; else high = mid - 1;
            }
            keep = low;
            text = string.Join('\n', lines[..keep]) + "\n(shortened)";
            truncated = true;
        }
        return new ChatProjectData
        {
            Id = "D" + number, Tool = result.Tool, Trigger = trigger, ProjectId = result.ProjectId, ProjectName = result.ProjectName,
            ProjectIds = result.ProjectIds.Count > 0 ? result.ProjectIds : result.ProjectId is { } id ? [id] : [],
            Arguments = result.Arguments, Subject = result.Subject, Text = text, ResultCount = result.ResultCount, Error = result.Error, DurationMs = result.DurationMs,
            EstimatedTokens = count(text), Truncated = truncated, Redacted = redacted,
        };
    }

    /// <summary>The name and arguments of a <c>&lt;tool_call&gt;</c> (<c>{"name": ..., "arguments": {...}}</c>); null name when it is not valid.</summary>
    internal static (string? Name, System.Text.Json.Nodes.JsonObject? Arguments) ParseToolCall(string raw)
    {
        try
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(raw.Trim().Trim('`'), documentOptions: new JsonDocumentOptions { MaxDepth = 8 });
            if (node is not System.Text.Json.Nodes.JsonObject call || call["name"] is not System.Text.Json.Nodes.JsonValue nameValue
                || !nameValue.TryGetValue<string>(out var name)) return (null, null);
            var arguments = call["arguments"] switch
            {
                System.Text.Json.Nodes.JsonObject value => (System.Text.Json.Nodes.JsonObject)value.DeepClone(),
                // Some models send the arguments as a JSON string.
                System.Text.Json.Nodes.JsonValue text when text.TryGetValue<string>(out var json) => System.Text.Json.Nodes.JsonNode.Parse(json) as System.Text.Json.Nodes.JsonObject,
                _ => null,
            };
            return (name.Trim(), arguments ?? new System.Text.Json.Nodes.JsonObject());
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private async Task<List<ChatMemorySource>> MemoryForPromptAsync(ChatConversation conversation, ChatSettings settings, Func<string, int> count,
        List<string> warnings, CancellationToken cancellationToken)
    {
        var conversationMemory = settings.ConversationMemoryAllowed && conversation.MemoryEnabled ? conversation.Memory : null;
        string? userMemory = null;
        if (settings.UserMemoryAllowed)
        {
            var user = await db.ChatUserSettings.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == conversation.UserId, cancellationToken);
            if (user is { MemoryEnabled: true }) userMemory = user.Memory;
        }
        var notes = MemoryNotes.ForPrompt(conversationMemory, userMemory, settings.MemoryBudgetTokens, count);
        if (notes.Any(n => n.Truncated)) warnings.Add(ServiceMessages.ChatMemoryShortened);
        return notes;
    }

    /// <summary>
    /// The prompt for the model. When prompt + answer would not fit into the context window, the oldest turns of the history are dropped first,
    /// then web results and project passages from the end, until it fits.
    /// </summary>
    private static IReadOnlyList<ChatPromptMessage> FitPrompt(string question, string language, List<ChatEvidence> evidence, List<ChatWebSource> web,
        List<ChatMemorySource> memory, IReadOnlyList<ChatProjectData> projectData, IReadOnlyList<ChatToolDefinition>? tools, bool projectSearch, bool webSearch,
        List<HistoryTurn> history, string? suffix, ChatSettings settings, int outputTokens, Func<string, int> count, List<string> warnings, bool accessDeclined, bool languageSwitch,
        bool documentationOnly)
    {
        var limit = settings.ContextLength - outputTokens - 64;
        while (true)
        {
            var messages = PromptBuilder.Build(question, language,
                new PromptSources(evidence, web, projectSearch, webSearch)
                {
                    Memory = memory, Data = projectData.Where(d => d.Tool is not (ChatTools.ReleaseNotes or ChatTools.Documentation)).ToList(), Tools = tools,
                    AccessDeclined = accessDeclined,
                    LanguageSwitch = languageSwitch,
                    DocumentationOnly = documentationOnly,
                    ReleaseNotes = projectData.Where(d => d.Tool == ChatTools.ReleaseNotes).ToList(),
                    Documentation = projectData.Where(d => d.Tool == ChatTools.Documentation).ToList(),
                },
                history, suffix);
            var tokens = messages.Sum(m => count(m.Content) + 8);
            if (tokens <= limit || (evidence.Count + web.Count <= 1 && history.Count == 0)) return messages;
            if (history.Count > 0) history.RemoveAt(0);
            else
            {
                if (web.Count >= evidence.Count && web.Count > 0) web.RemoveAt(web.Count - 1);
                else evidence.RemoveAt(evidence.Count - 1);
                if (!warnings.Contains(ServiceMessages.ChatContextTooSmall)) warnings.Add(ServiceMessages.ChatContextTooSmall);
            }
        }
    }

    private async Task<List<HistoryTurn>> HistoryAsync(AccessScope scope, Guid conversationId, int turns, long? beforeId, CancellationToken cancellationToken)
    {
        if (turns <= 0) return [];
        var query = db.ChatMessages.AsNoTracking().Where(m => m.ConversationId == conversationId);
        if (beforeId is { } before) query = query.Where(m => m.Id < before);
        // Access requests are not turns: the answer that follows one belongs to the question before it.
        query = query.Where(m => m.Status != ChatMessageStatus.Consent);
        var recent = await query.OrderByDescending(m => m.Id).Take(turns * 2 + 2).ToListAsync(cancellationToken);
        recent.Reverse();
        var result = new List<HistoryTurn>();
        for (var i = 0; i + 1 < recent.Count; i++)
        {
            if (recent[i].Role != ChatRoles.User || recent[i + 1].Role != ChatRoles.Assistant) continue;
            var answer = recent[i + 1];
            // Answers based on projects the user can no longer read never reach the model again.
            if (answer.Status is not (ChatMessageStatus.Complete or ChatMessageStatus.NoEvidence) || View(answer, scope).EvidenceHidden) continue;
            result.Add(new HistoryTurn(recent[i].Content, Shorten(PromptBuilder.StripCitations(answer.Content), 1500)));
        }
        return result.TakeLast(turns).ToList();
    }

    private async Task SaveAnswerAsync(ChatConversation conversation, ChatMessage message, IReadOnlyList<ChatMessage> replaced, ChatUsageRecord usageRecord)
    {
        // Saved even when the caller went away (stop, closed page): CancellationToken.None.
        db.ChatMessages.Add(message);
        if (replaced.Count > 0) db.ChatMessages.RemoveRange(replaced);
        AnswerStored(conversation, message.Status);
        await db.SaveChangesAsync(CancellationToken.None);
        await ClearCheckpointAsync(conversation.Id);
        try
        {
            usageRecord.MessageId = message.Id;
            usageRecord.Timestamp = DateTimeOffset.UtcNow;
            db.ChatUsage.Add(usageRecord);
            // Anonymous usage statistics: one answer of a local or a remote model (the kind only, never the model's name).
            featureUsage?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Chat(usageRecord.Model));
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateException ex)
        {
            // Analytics must never cost an answer.
            logger.LogWarning(ex, "Recording the chat usage failed");
            db.ChatUsage.Remove(usageRecord);
        }
    }

    // ------------------------------------------------------------------ access requests

    /// <summary>
    /// Allows or declines an open access request of the caller's conversation. Allowing re-checks the permissions: the chosen projects (null or
    /// empty = every readable project) must be readable now (otherwise not found); the conversation then searches them ("My projects" with that
    /// scope). Allowing once (<see cref="ChatConsentRequest.Once"/>) records the same choice for the answer to this question only: the
    /// conversation's scope is not changed. Every decision is stored with the request (state, projects, time) and logged. The question is
    /// answered afterwards with <see cref="AskRequest.ConsentMessageId"/>.
    /// </summary>
    public async Task<ChatConversationDetails> ResolveConsentAsync(AccessScope scope, Guid id, long messageId, ChatConsentRequest request,
        CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: true, cancellationToken);
        var card = await db.ChatMessages.FirstOrDefaultAsync(m => m.ConversationId == id && m.Id == messageId && m.Status == ChatMessageStatus.Consent, cancellationToken);
        if (ReadConsent(card?.ConsentJson) is not { State: ChatConsentStates.Pending } consent) throw new NotFoundException(ServiceMessages.ChatConsentNotFound);
        var now = DateTimeOffset.UtcNow;
        if (request.Allow)
        {
            var readable = await projectScope.ResolveAsync(scope, null, false, cancellationToken);
            if (readable.Count == 0)
            {
                // The permissions were revoked meanwhile: there is nothing left to allow (the request says so).
                card!.ConsentJson = JsonSerializer.Serialize(consent with { State = ChatConsentStates.NoProjects, Projects = [], DecidedAt = now }, Json);
                await db.SaveChangesAsync(cancellationToken);
                return await GetAsync(scope, id, cancellationToken);
            }
            var chosen = (request.ProjectIds ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim().ToLowerInvariant())
                .Distinct(StringComparer.Ordinal).ToList();
            // Unknown and unreadable projects are not found (no information about their existence).
            var allowed = chosen.Count == 0 ? readable : await projectScope.ResolveAsync(scope, chosen, false, cancellationToken);
            var all = readable.All(allowed.Contains);
            if (!request.Once)
            {
                conversation.ScopeMode = all ? ChatScopeModes.All : allowed.Count == 1 ? ChatScopeModes.Project : ChatScopeModes.Projects;
                conversation.ProjectIdsJson = JsonSerializer.Serialize(all ? [] : allowed.ToList(), Json);
                conversation.ProjectSearch = true;
                conversation.DocumentationOnly = false;
            }
            consent = consent with
            {
                State = request.Once ? ChatConsentStates.AllowedOnce : ChatConsentStates.Allowed, AllowedProjectIds = allowed.ToList(), AllProjects = all,
                DecidedAt = now,
            };
        }
        else consent = consent with { State = ChatConsentStates.Declined, DecidedAt = now };
        card!.ConsentJson = JsonSerializer.Serialize(consent, Json);
        conversation.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Access request {Message} of conversation {Conversation}: {State}", messageId, id, consent.State);
        ContextIndex.Core.Diagnostics.ProductMetrics.ConsentDecided(consent.State);
        await AuditAsync(scope, consent.State == ChatConsentStates.Declined ? "chat.consent-declined" : "chat.consent-granted", id.ToString(),
            $"message: {messageId}; decision: {consent.State}" + (consent.State == ChatConsentStates.Declined ? "" : consent.AllProjects ? "; projects: all" : $"; projects: {string.Join(", ", consent.AllowedProjectIds ?? [])}"),
            cancellationToken);
        return await GetAsync(scope, id, cancellationToken);
    }

    /// <summary>An access request for the projects the caller can read now (names and ids only; none: the "no projects yet" request).</summary>
    private async Task<ChatMessage> ConsentRequestAsync(AccessScope scope, Guid conversationId, string reason, CancellationToken cancellationToken)
    {
        var readable = await projectScope.ResolveAsync(scope, null, false, cancellationToken);
        var names = readable.Count == 0 ? new Dictionary<string, string>() : await projectScope.GetNamesAsync(readable, cancellationToken);
        var projects = readable.Select(p => new ChatConsentProject(p, names.GetValueOrDefault(p) ?? p))
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var consent = new ChatConsent
        {
            State = projects.Count == 0 ? ChatConsentStates.NoProjects : ChatConsentStates.Pending, Reason = reason, Projects = projects,
        };
        return new ChatMessage
        {
            ConversationId = conversationId, Role = ChatRoles.Assistant, Status = ChatMessageStatus.Consent, Content = "",
            ConsentJson = JsonSerializer.Serialize(consent, Json), ProjectIdsJson = "[]",
        };
    }

    private async Task SaveConsentRequestAsync(ChatConversation conversation, ChatMessage card, IReadOnlyList<ChatMessage> replaced)
    {
        db.ChatMessages.Add(card);
        if (replaced.Count > 0) db.ChatMessages.RemoveRange(replaced);
        AnswerStored(conversation, card.Status);
        await db.SaveChangesAsync(CancellationToken.None);
        await ClearCheckpointAsync(conversation.Id);
    }

    /// <summary>The answer (or access request) is stored: no longer "being written"; it is the conversation's last answer (unseen until opened).</summary>
    private static void AnswerStored(ChatConversation conversation, string status)
    {
        var now = DateTimeOffset.UtcNow;
        conversation.UpdatedAt = now;
        conversation.AnswerStartedAt = null;
        conversation.PartialProjectIdsJson = null;
        conversation.LastAnswerAt = now;
        conversation.LastAnswerStatus = status;
    }

    /// <summary>
    /// Removes the checkpoint of a running answer. Written by the background answers outside this context, so it is cleared with an update
    /// of its own (best effort: without the "being written" mark a leftover checkpoint is never read).
    /// </summary>
    private async Task ClearCheckpointAsync(Guid conversationId)
    {
        try
        {
            await db.ChatConversations.Where(c => c.Id == conversationId && c.PartialAnswer != null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.PartialAnswer, (string?)null), CancellationToken.None);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            logger.LogDebug(ex, "The answer checkpoint of conversation {Conversation} could not be cleared", conversationId);
        }
    }

    /// <summary>Open access requests of the conversation become "not answered" (the user asked something else).</summary>
    private async Task SkipOpenConsentsAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var card in await db.ChatMessages.Where(m => m.ConversationId == conversationId && m.Status == ChatMessageStatus.Consent).ToListAsync(cancellationToken))
            if (ReadConsent(card.ConsentJson) is { State: ChatConsentStates.Pending } open)
                card.ConsentJson = JsonSerializer.Serialize(open with { State = ChatConsentStates.Skipped, DecidedAt = now }, Json);
    }

    internal static ChatConsent? ReadConsent(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize<ChatConsent>(json, Json); }
        catch (JsonException) { return null; }
    }

    private void Record(AccessScope scope, IReadOnlyList<string> projects, Stopwatch stopwatch, int evidence, bool success) =>
        usage.Record(new UsageEvent
        {
            Channel = scope.Channel, Operation = "chat", ProjectId = projects.Count == 1 ? projects[0] : null, UserId = scope.UserId,
            DurationMs = (int)stopwatch.ElapsedMilliseconds, ResultCount = evidence, Success = success,
        });

    // ------------------------------------------------------------------ helpers

    private static string RequireUser(AccessScope scope)
    {
        if (!scope.IsAuthenticated || string.IsNullOrEmpty(scope.UserId)) throw new AccessDeniedException("Authentication is required.");
        if (scope.IsReadOnlyApiKey) throw new AccessDeniedException("Read-only API keys cannot use the chat (a key with the write scope can).");
        return scope.UserId;
    }

    private async Task<ChatConversation> LoadAsync(AccessScope scope, Guid id, bool tracking, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var query = tracking ? db.ChatConversations : db.ChatConversations.AsNoTracking();
        return await query.FirstOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken)
               ?? throw new NotFoundException(ServiceMessages.ChatConversationNotFound);
    }

    private async Task<(string Mode, List<string> Projects)> ValidateScopeAsync(AccessScope scope, string? mode, IReadOnlyList<string>? projectIds,
        CancellationToken cancellationToken)
    {
        mode = (mode ?? ChatScopeModes.All).Trim().ToLowerInvariant();
        if (!ChatScopeModes.IsValid(mode)) throw ValidationException.For("ScopeMode", ServiceMessages.ChatScopeInvalid);
        var ids = (projectIds ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim().ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();
        if (mode == ChatScopeModes.All) return (mode, []);
        if (mode == ChatScopeModes.Project && ids.Count != 1) throw ValidationException.For("ProjectIds", ServiceMessages.ChatScopeProjectRequired);
        if (mode == ChatScopeModes.Projects && ids.Count == 0) throw ValidationException.For("ProjectIds", ServiceMessages.ChatScopeProjectsRequired);
        // Unknown and unreadable projects are not found (no information about their existence).
        await projectScope.ResolveAsync(scope, ids, false, cancellationToken);
        return (mode, ids);
    }

    /// <summary>A conversation may only choose an activated model (an empty value selects the default).</summary>
    private static void ValidateModel(string? model, ChatSettings settings)
    {
        if (string.IsNullOrEmpty(model)) return;
        if (!ChatModelRef.TryParse(model, out _)) throw ValidationException.For("Model", ServiceMessages.ChatModelRefInvalid);
        if (!settings.IsActive(model.Trim())) throw ValidationException.For("Model", ServiceMessages.Format(ServiceMessages.ChatModelNotActive, model.Trim()));
    }

    private static string ValidateTitle(string title)
    {
        var value = title.Trim();
        if (value.Length is 0 or > MaxTitleLength || value.Any(char.IsControl)) throw ValidationException.For("Title", ServiceMessages.ChatTitleLength);
        return value;
    }

    /// <summary>Per-conversation overrides within the administrator's limits (null values keep the defaults).</summary>
    internal static ChatGenerationOptions Clamp(ChatGenerationOptions options, ChatSettings settings) => new()
    {
        Temperature = options.Temperature is { } t ? Math.Clamp(t, 0, 2) : null,
        MaxOutputTokens = options.MaxOutputTokens is { } m ? Math.Clamp(m, 16, Math.Max(16, settings.Limits.MaxOutputTokens)) : null,
        ContextBudgetTokens = options.ContextBudgetTokens is { } b ? Math.Clamp(b, 256, Math.Max(256, settings.Limits.MaxContextBudgetTokens)) : null,
        MaxEvidence = options.MaxEvidence is { } e ? Math.Clamp(e, 1, Math.Max(1, settings.Limits.MaxEvidence)) : null,
        HistoryTurns = options.HistoryTurns is { } h ? Math.Clamp(h, 0, Math.Max(0, settings.Limits.MaxHistoryTurns)) : null,
    };

    private static ChatGenerationOptions Options(ChatConversation conversation) =>
        string.IsNullOrEmpty(conversation.OptionsJson) ? new ChatGenerationOptions()
            : JsonSerializer.Deserialize<ChatGenerationOptions>(conversation.OptionsJson, Json) ?? new ChatGenerationOptions();

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    internal static string TitleFrom(string question)
    {
        var line = question.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? question;
        line = new string(line.Where(c => !char.IsControl(c)).ToArray());
        return line.Length <= 80 ? line : line[..77].TrimEnd() + "...";
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..max] + " ...";

    private static ChatConversationSummary Summary(ChatConversation c, int count) => new(c.Id, c.Title, c.Model, c.ScopeMode,
        JsonSerializer.Deserialize<List<string>>(c.ProjectIdsJson, Json) ?? [], c.CreatedAt, c.UpdatedAt, count)
    {
        ProjectSearch = c.ProjectSearch, WebSearch = c.WebSearch, DocumentationOnly = c.DocumentationOnly, MemoryEnabled = c.MemoryEnabled, ShowReasoning = c.ShowReasoning,
        LastAnswerStatus = c.LastAnswerStatus, LastAnswerAt = c.LastAnswerAt,
        Unseen = c.LastAnswerAt is { } answered && (c.LastViewedAt is null || c.LastViewedAt < answered),
    };

    /// <summary>
    /// A stored message as its owner may see it now: evidence and citations from projects the owner can no longer read are removed, and so
    /// is the text (and the attribution) of an answer that was based on them.
    /// </summary>
    internal static ChatMessageView View(ChatMessage m, AccessScope scope)
    {
        var evidence = Deserialize<ChatEvidence>(m.EvidenceJson);
        var citations = Deserialize<ChatCitation>(m.CitationsJson);
        var projects = Deserialize<string>(m.ProjectIdsJson);
        var projectData = Deserialize<ChatProjectData>(m.ProjectDataJson);
        var hidden = evidence.Any(e => !scope.CanRead(e.ProjectId)) || (m.Role == ChatRoles.Assistant && projects.Any(p => !scope.CanRead(p)))
                     || projectData.Any(d => d.ProjectIds.Any(p => !scope.CanRead(p)) || (d.ProjectId is { } p2 && !scope.CanRead(p2)));
        ChatAttribution? attribution = null;
        if (!hidden && !string.IsNullOrEmpty(m.AttributionJson))
        {
            try { attribution = JsonSerializer.Deserialize<ChatAttribution>(m.AttributionJson, Json); }
            catch (JsonException) { attribution = null; }
        }
        return new ChatMessageView
        {
            Id = m.Id, Role = m.Role, Content = hidden ? "" : m.Content, Status = m.Status, Error = m.Error, Model = m.Model,
            Evidence = hidden ? [] : evidence, Citations = hidden ? [] : citations, InvalidCitations = Deserialize<string>(m.InvalidCitationsJson),
            Warnings = Deserialize<string>(m.WarningsJson), ProjectIds = projects.Where(scope.CanRead).ToList(),
            WebSources = hidden ? [] : Deserialize<ChatWebSource>(m.WebSourcesJson), Memory = hidden ? [] : Deserialize<ChatMemorySource>(m.MemoryJson),
            Attribution = attribution, MemoryProposal = hidden ? null : m.MemoryProposal, Feedback = m.Feedback, PromptTokens = m.PromptTokens,
            CompletionTokens = m.CompletionTokens, DurationMs = m.DurationMs, FirstTokenMs = m.FirstTokenMs, Accelerator = m.Accelerator, CreatedAt = m.CreatedAt, EvidenceHidden = hidden,
            ProjectData = hidden ? [] : projectData, Reasoning = hidden ? null : m.Reasoning, ReasoningMs = m.ReasoningMs,
            // An access request lists only the projects the owner can read now.
            Consent = ReadConsent(m.ConsentJson) is { } consent
                ? consent with { Projects = consent.Projects.Where(p => scope.CanRead(p.Id)).ToList(), AllowedProjectIds = consent.AllowedProjectIds.Where(scope.CanRead).ToList() }
                : null,
        };
    }

    private static IReadOnlyList<T> Deserialize<T>(string? json)
    {
        if (string.IsNullOrEmpty(json)) return [];
        try { return JsonSerializer.Deserialize<List<T>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }
}
