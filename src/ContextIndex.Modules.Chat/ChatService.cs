using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Rag;
using ContextIndex.Modules.Chat.Runtime;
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
/// Sources are only read; no tools are offered to the model; a conversation model that is no longer active falls back to the default model
/// with a visible notice (never silently).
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
    WebSearchService? webSearch = null)
{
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
            if (settings.DefaultModel is null) warnings.Add(ServiceMessages.ChatNoModel);
            else if (models.FirstOrDefault(m => m.Ref == settings.DefaultModel) is not { Available: true })
                warnings.Add(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, settings.DefaultModel,
                    models.FirstOrDefault(m => m.Ref == settings.DefaultModel)?.Message ?? ServiceMessages.Format(ServiceMessages.ChatModelNotInstalled, settings.DefaultModel)));
            var user = await db.ChatUserSettings.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
            if (user?.LastModel is { } last && settings.IsActive(last) && models.Any(m => m.Ref == last && m.Available)) preferred = last;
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
        };
    }

    private bool WebSearchAvailable(ChatSettings settings) =>
        options.WebSearchAllowed && settings.WebSearch.Enabled && webSearch is not null && WebSearchProviders.IsKnown(settings.WebSearch.Provider);

    // ------------------------------------------------------------------ conversations

    public async Task<IReadOnlyList<ChatConversationSummary>> ListAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var rows = await db.ChatConversations.AsNoTracking().Where(c => c.UserId == userId)
            .Select(c => new { Conversation = c, Count = c.Messages.Count }).ToListAsync(cancellationToken);
        return rows.OrderByDescending(r => r.Conversation.UpdatedAt).Select(r => Summary(r.Conversation, r.Count)).ToList();
    }

    public async Task<ChatConversationDetails> CreateAsync(AccessScope scope, CreateConversationRequest request, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var settings = await settingsStore.GetAsync(cancellationToken);
        var (mode, projects) = await ValidateScopeAsync(scope, request.ScopeMode, request.ProjectIds, cancellationToken);
        ValidateModel(request.Model, settings);
        var web = request.WebSearch ?? (WebSearchAvailable(settings) && settings.DefaultWebSearch);
        if (web && !WebSearchAvailable(settings)) throw ValidationException.For("WebSearch", ServiceMessages.ChatWebSearchDisabled);
        var title = string.IsNullOrWhiteSpace(request.Title) ? "" : ValidateTitle(request.Title);
        var conversation = new ChatConversation
        {
            UserId = userId, Title = title, Model = NullIfEmpty(request.Model), ScopeMode = mode, ProjectIdsJson = JsonSerializer.Serialize(projects, Json),
            OptionsJson = request.Options is null ? null : JsonSerializer.Serialize(Clamp(request.Options, settings), Json),
            ProjectSearch = request.ProjectSearch ?? (mode != ChatScopeModes.All || settings.DefaultProjectSearch), WebSearch = web,
        };
        db.ChatConversations.Add(conversation);
        if (request.Model is not null) await RememberModelAsync(userId, conversation.Model, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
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
        if (request.Options is not null) conversation.OptionsJson = JsonSerializer.Serialize(Clamp(request.Options, settings), Json);
        conversation.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(scope, id, cancellationToken);
    }

    public async Task DeleteAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: true, cancellationToken);
        registry.Stop(id, conversation.UserId);
        await db.ChatMessages.Where(m => m.ConversationId == id).ExecuteDeleteAsync(cancellationToken);
        db.ChatConversations.Remove(conversation);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Deletes every conversation of the caller.</summary>
    public async Task<int> DeleteAllAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var ids = await db.ChatConversations.Where(c => c.UserId == userId).Select(c => c.Id).ToListAsync(cancellationToken);
        foreach (var id in ids) registry.Stop(id, userId);
        await db.ChatMessages.Where(m => ids.Contains(m.ConversationId)).ExecuteDeleteAsync(cancellationToken);
        return await db.ChatConversations.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>Stops the running answer of a conversation (the partial answer is stored as stopped).</summary>
    public async Task StopAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: false, cancellationToken);
        if (!registry.Stop(id, conversation.UserId)) throw new InvalidOperationException(ServiceMessages.ChatNoGenerationRunning);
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
        if (request.Memory is not null)
        {
            conversation.Memory = NullIfEmpty(ValidateMemory(request.Memory, out redacted));
            conversation.MemoryUpdatedAt = DateTimeOffset.UtcNow;
        }
        if (request.Enabled is { } enabled) conversation.MemoryEnabled = enabled;
        conversation.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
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
        return ConversationMemory(conversation, settings, redacted);
    }

    public async Task DismissMemoryProposalAsync(AccessScope scope, Guid id, long messageId, CancellationToken cancellationToken)
    {
        await LoadAsync(scope, id, tracking: false, cancellationToken);
        var message = await db.ChatMessages.FirstOrDefaultAsync(m => m.ConversationId == id && m.Id == messageId, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.ChatConversationNotFound);
        message.MemoryProposal = null;
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Rates an answer of the caller's conversation (helpful / not helpful) or removes the rating.</summary>
    public async Task<ChatMessageView> SetFeedbackAsync(AccessScope scope, Guid id, long messageId, ChatFeedbackRequest request, CancellationToken cancellationToken)
    {
        await LoadAsync(scope, id, tracking: false, cancellationToken);
        var value = string.IsNullOrWhiteSpace(request.Feedback) ? null : request.Feedback.Trim().ToLowerInvariant();
        if (!ChatFeedback.IsValid(value)) throw ValidationException.For("Feedback", ServiceMessages.ChatFeedbackInvalid);
        var message = await db.ChatMessages.FirstOrDefaultAsync(m => m.ConversationId == id && m.Id == messageId && m.Role == ChatRoles.Assistant, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.ChatConversationNotFound);
        message.Feedback = value;
        await db.SaveChangesAsync(cancellationToken);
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
        if (request.Memory is not null)
        {
            user.Memory = NullIfEmpty(ValidateMemory(request.Memory, out redacted));
            user.MemoryUpdatedAt = DateTimeOffset.UtcNow;
        }
        if (request.Enabled is { } enabled) user.MemoryEnabled = enabled;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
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

    private async Task<ChatUserSettings> UserSettingsAsync(string userId, CancellationToken cancellationToken)
    {
        var user = db.ChatUserSettings.Local.FirstOrDefault(u => u.UserId == userId)
                   ?? await db.ChatUserSettings.FirstOrDefaultAsync(u => u.UserId == userId, cancellationToken);
        if (user is null)
        {
            user = new ChatUserSettings { UserId = userId };
            db.ChatUserSettings.Add(user);
        }
        return user;
    }

    /// <summary>The model the user chose last is preselected for new conversations (null: the default model).</summary>
    private async Task RememberModelAsync(string userId, string? model, CancellationToken cancellationToken)
    {
        var user = await UserSettingsAsync(userId, cancellationToken);
        user.LastModel = model;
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
        var question = (request.Question ?? "").Trim();
        if (!request.Regenerate && question.Length is 0 or > MaxQuestionLength)
            throw ValidationException.For(nameof(AskRequest.Question), ServiceMessages.ChatQuestionLength);
        if (!options.Allowed) throw new InvalidOperationException(ServiceMessages.ChatDisabledByConfiguration);
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.Enabled) throw new InvalidOperationException(ServiceMessages.ChatDisabled);
        var conversation = await LoadAsync(scope, conversationId, tracking: true, cancellationToken);

        ChatMessage? regenerated = null;
        List<ChatMessage> replaced = [];
        if (request.Regenerate)
        {
            regenerated = await db.ChatMessages.Where(m => m.ConversationId == conversationId && m.Role == ChatRoles.User).OrderByDescending(m => m.Id)
                              .FirstOrDefaultAsync(cancellationToken)
                          ?? throw new InvalidOperationException(ServiceMessages.ChatNothingToRegenerate);
            var regeneratedId = regenerated.Id;
            replaced = await db.ChatMessages.Where(m => m.ConversationId == conversationId && m.Id > regeneratedId).ToListAsync(cancellationToken);
            question = regenerated.Content;
        }

        var warnings = new List<string>();
        var projectSearch = conversation.ProjectSearch;
        var web = WebSearchAvailable(settings) && conversation.WebSearch;
        if (conversation.WebSearch && !web) warnings.Add(ServiceMessages.ChatWebSearchSkipped);
        var requested = JsonSerializer.Deserialize<List<string>>(conversation.ProjectIdsJson, Json) ?? [];
        IReadOnlyList<string> projects = projectSearch
            ? await projectScope.ResolveAsync(scope, conversation.ScopeMode == ChatScopeModes.All ? null : requested, false, cancellationToken)
            : [];
        var modelText = settings.ResolveModel(conversation.Model, projects) ?? throw new ChatModelUnavailableException(ServiceMessages.ChatNoModel);
        if (conversation.Model is { } own && !string.Equals(own, modelText, StringComparison.Ordinal) && !settings.IsActive(own))
            warnings.Add(ServiceMessages.Format(ServiceMessages.ChatModelFallback, own, modelText));
        var model = ChatModelRef.Parse(modelText);
        var backend = runtime.FindBackend(model.Provider)
                      ?? throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatProviderUnknown, modelText));
        var availability = await backend.CheckAsync(model, settings, cancellationToken);
        if (!availability.Available)
            throw new ChatModelUnavailableException(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, modelText, availability.Message ?? ""));

        var generation = registry.Begin(conversationId, conversation.UserId, cancellationToken);
        try
        {
            var stopwatch = Stopwatch.StartNew();
            var effective = settings.Effective(Options(conversation));
            var history = await HistoryAsync(scope, conversationId, effective.HistoryTurns!.Value, regenerated?.Id, cancellationToken);
            var questionMessage = regenerated;
            if (questionMessage is null)
            {
                questionMessage = new ChatMessage { ConversationId = conversationId, Role = ChatRoles.User, Content = question, Status = ChatMessageStatus.Complete };
                db.ChatMessages.Add(questionMessage);
            }
            if (string.IsNullOrWhiteSpace(conversation.Title)) conversation.Title = TitleFrom(question);
            conversation.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            yield return new ChatStreamEvent
            {
                Type = ChatStreamEventTypes.Started, ConversationId = conversationId, Model = modelText, ProjectIds = projects, Message = View(questionMessage, scope),
            };

            var analysis = QuestionAnalyzer.Analyze(question);
            var catalogEntry = model.Provider == "local" && modelStore?.Find(model.Name) is { CatalogId: { } catalogId }
                ? ChatModelCatalog.Find(catalogId, options.AdditionalCatalog) : null;
            Func<string, int> count = text => backend.CountTokens(model, text);

            // Memory notes the user saved (conversation, and optionally all conversations).
            var memory = await MemoryForPromptAsync(conversation, settings, count, warnings, cancellationToken);

            // Project search: nothing found (or a failed search) is not a refusal - the model answers and the answer is labelled.
            var evidence = new List<ChatEvidence>();
            var noProjectEvidence = false;
            if (projectSearch)
            {
                try
                {
                    var retrieval = await retriever.RetrieveAsync(scope, question, analysis, projects,
                        new RetrievalLimits(effective.MaxEvidence!.Value, effective.ContextBudgetTokens!.Value, settings.RelationshipExpansion, count), generation.Token);
                    evidence.AddRange(retrieval.Evidence);
                    warnings.AddRange(retrieval.Warnings);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Retrieval for conversation {Conversation} failed", conversationId);
                    warnings.Add(ServiceMessages.Format(ServiceMessages.ChatRetrievalFailed, SafeErrors.MessageFor(ex)));
                }
                if (evidence.Count == 0)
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
            if (web)
            {
                var outcome = await webSearch!.SearchAsync(question, settings.WebSearch, count, generation.Token);
                webSources.AddRange(outcome.Sources);
                warnings.AddRange(outcome.Warnings);
                yield return new ChatStreamEvent
                {
                    Type = ChatStreamEventTypes.Web, ConversationId = conversationId, WebSources = webSources, Warnings = outcome.Warnings,
                };
            }

            var anySources = evidence.Count > 0 || webSources.Count > 0;
            var suffix = (anySources && catalogEntry?.CitationReminder == true ? PromptBuilder.CitationReminder(evidence.Count > 0, webSources.Count > 0) : "")
                         + (catalogEntry?.PromptSuffix ?? "");
            var messages = FitPrompt(question, analysis.Language, evidence, webSources, memory, projectSearch, web, history, suffix, settings, effective,
                count, warnings);
            // General chat (no sources) uses the model's recommended chat temperature unless the conversation sets its own; answers grounded
            // in sources keep the configured (lower) temperature. Sampling follows the model card of catalog models.
            var temperature = !anySources && Options(conversation).Temperature is null && catalogEntry?.ChatTemperature is { } chatTemperature
                ? chatTemperature : effective.Temperature!.Value;
            var stats = new GenerationStats();
            var channel = Channel.CreateUnbounded<ChatStreamEvent>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
            var answer = new StringBuilder();
            var firstTokenMs = 0;
            Exception? failure = null;
            var producer = Task.Run(async () =>
            {
                var filter = new ThinkFilter();
                try
                {
                    var generating = false;
                    await foreach (var token in runtime.GenerateAsync(new GenerationRequest
                                       {
                                           Model = model, Messages = messages, Temperature = temperature, MaxOutputTokens = effective.MaxOutputTokens!.Value,
                                           TopP = catalogEntry?.TopP, TopK = catalogEntry?.TopK, MinP = catalogEntry?.MinP, RepeatPenalty = catalogEntry?.RepeatPenalty,
                                           Settings = settings, CorrelationId = conversationId.ToString("N"),
                                       }, stats,
                                       position => channel.Writer.WriteAsync(new ChatStreamEvent
                                           { Type = ChatStreamEventTypes.Queued, ConversationId = conversationId, QueuePosition = position }, generation.Token).AsTask(),
                                       generation.Token))
                    {
                        if (!generating)
                        {
                            generating = true;
                            await channel.Writer.WriteAsync(new ChatStreamEvent { Type = ChatStreamEventTypes.Generating, ConversationId = conversationId, Model = modelText },
                                CancellationToken.None);
                        }
                        var visible = filter.Push(token);
                        if (visible.Length == 0) continue;
                        if (answer.Length == 0) firstTokenMs = (int)stopwatch.ElapsedMilliseconds;
                        answer.Append(visible);
                        await channel.Writer.WriteAsync(new ChatStreamEvent { Type = ChatStreamEventTypes.Token, ConversationId = conversationId, Text = visible },
                            CancellationToken.None);
                    }
                    var rest = filter.Flush();
                    if (rest.Length > 0)
                    {
                        answer.Append(rest);
                        await channel.Writer.WriteAsync(new ChatStreamEvent { Type = ChatStreamEventTypes.Token, ConversationId = conversationId, Text = rest },
                            CancellationToken.None);
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
                finally
                {
                    channel.Writer.TryComplete();
                }
            }, CancellationToken.None);

            await foreach (var item in channel.Reader.ReadAllAsync(CancellationToken.None))
            {
                if (cancellationToken.IsCancellationRequested) generation.Cancel();
                yield return item;
            }
            await producer;

            var stopped = failure is OperationCanceledException && generation.IsCancellationRequested;
            var content = answer.ToString().Trim();
            var check = CitationValidator.Validate(content, evidence, webSources, memory);
            if (check.Invalid.Count > 0) warnings.Add(ServiceMessages.Format(ServiceMessages.ChatInvalidCitationsWarning, string.Join(", ", check.Invalid)));
            if (failure is null && content.Length > 0 && anySources && check.Valid.Count == 0 && !check.WebCited.Any(id => id.StartsWith('W')))
                warnings.Add(ServiceMessages.ChatNoCitationsWarning);
            if (failure is null && stats.CompletionTokens >= effective.MaxOutputTokens!.Value) warnings.Add(ServiceMessages.ChatAnswerTruncated);
            if (check.UnknownFiles.Count > 0) warnings.Add(ServiceMessages.Format(ServiceMessages.ChatUnknownFilesWarning, string.Join(", ", check.UnknownFiles)));
            var attribution = AnswerAttribution.Analyze(content, evidence, webSources, projectSearch, web, noProjectEvidence, web && webSources.Count == 0, memory);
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
                    _ => (SafeErrors.MessageFor(failure), "failed"),
                };
                if (failure is not (ChatBusyException or ChatTimeoutException or ChatModelUnavailableException))
                    logger.LogError(failure, "Generation for conversation {Conversation} with {Model} failed", conversationId, modelText);
            }
            var finalWarnings = warnings.Distinct(StringComparer.Ordinal).ToList();
            var message = new ChatMessage
            {
                ConversationId = conversationId, Role = ChatRoles.Assistant, Model = modelText, Content = content, Status = status, Error = error,
                EvidenceJson = JsonSerializer.Serialize(evidence, Json), CitationsJson = JsonSerializer.Serialize(check.Valid, Json),
                InvalidCitationsJson = JsonSerializer.Serialize(check.Invalid, Json), WarningsJson = JsonSerializer.Serialize(finalWarnings, Json),
                ProjectIdsJson = JsonSerializer.Serialize(evidence.Select(e => e.ProjectId).Distinct(StringComparer.Ordinal).ToList(), Json),
                WebSourcesJson = JsonSerializer.Serialize(webSources, Json), MemoryJson = JsonSerializer.Serialize(memory, Json),
                AttributionJson = JsonSerializer.Serialize(attribution, Json),
                MemoryProposal = settings.ConversationMemoryAllowed && status != ChatMessageStatus.Error ? MemoryNotes.DetectProposal(question) : null,
                PromptTokens = stats.PromptTokens, CompletionTokens = stats.CompletionTokens > 0 ? stats.CompletionTokens : TokenEstimator.Estimate(content),
                DurationMs = (int)stopwatch.ElapsedMilliseconds, FirstTokenMs = firstTokenMs,
            };
            // A regenerated answer replaces the previous one unless the new attempt failed.
            await SaveAnswerAsync(conversation, message, status == ChatMessageStatus.Error ? [] : replaced);
            Record(scope, projects, stopwatch, evidence.Count + webSources.Count, success: status != ChatMessageStatus.Error);
            yield return status == ChatMessageStatus.Error
                ? new ChatStreamEvent { Type = ChatStreamEventTypes.Error, ConversationId = conversationId, Error = error, Code = code, Message = View(message, scope) }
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
        List<ChatMemorySource> memory, bool projectSearch, bool webSearch, List<HistoryTurn> history, string? suffix, ChatSettings settings,
        ChatGenerationOptions effective, Func<string, int> count, List<string> warnings)
    {
        var limit = settings.ContextLength - effective.MaxOutputTokens!.Value - 64;
        while (true)
        {
            var messages = PromptBuilder.Build(question, language, new PromptSources(evidence, web, projectSearch, webSearch) { Memory = memory }, history, suffix);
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

    private async Task SaveAnswerAsync(ChatConversation conversation, ChatMessage message, IReadOnlyList<ChatMessage> replaced)
    {
        // Saved even when the caller went away (stop, closed page): CancellationToken.None.
        db.ChatMessages.Add(message);
        if (replaced.Count > 0) db.ChatMessages.RemoveRange(replaced);
        conversation.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(CancellationToken.None);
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
        if (scope.ApiKeyId is not null) throw new AccessDeniedException("API keys are read-only and cannot use the chat.");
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
        ProjectSearch = c.ProjectSearch, WebSearch = c.WebSearch, MemoryEnabled = c.MemoryEnabled,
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
        var hidden = evidence.Any(e => !scope.CanRead(e.ProjectId)) || (m.Role == ChatRoles.Assistant && projects.Any(p => !scope.CanRead(p)));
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
            CompletionTokens = m.CompletionTokens, DurationMs = m.DurationMs, FirstTokenMs = m.FirstTokenMs, CreatedAt = m.CreatedAt, EvidenceHidden = hidden,
        };
    }

    private static IReadOnlyList<T> Deserialize<T>(string? json)
    {
        if (string.IsNullOrEmpty(json)) return [];
        try { return JsonSerializer.Deserialize<List<T>>(json, Json) ?? []; }
        catch (JsonException) { return []; }
    }
}
