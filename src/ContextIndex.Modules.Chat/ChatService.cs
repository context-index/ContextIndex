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
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat;

/// <summary>
/// Conversations and answers. Every operation is scoped to the calling user: conversations of other users are invisible (not found),
/// administrators included. Answers are produced by the retrieval-augmented pipeline:
/// authenticated caller → authorized project scope → question analysis → hybrid retrieval with relationship expansion → dedupe, rank and
/// budget → prompt with delimited, untrusted sources → shared model runtime (queue, timeout, stop) → streamed tokens → citation validation →
/// stored message with evidence, citations and metrics. Sources are only read; no tools are offered to the model; the model is never
/// switched silently (an unavailable model is an error).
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
    IChatModelStore? modelStore = null)
{
    public const int MaxQuestionLength = 4000;
    public const int MaxTitleLength = 200;
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ------------------------------------------------------------------ status

    public async Task<ChatStatus> GetStatusAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireUser(scope);
        var settings = await settingsStore.GetAsync(cancellationToken);
        var warnings = new List<string>();
        var models = new List<ChatModelOption>();
        if (options.Allowed && settings.Enabled)
        {
            foreach (var backend in runtime.Backends)
            {
                try { models.AddRange(await backend.ListModelsAsync(settings, cancellationToken)); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "Listing the models of {Provider} failed", backend.Provider);
                }
            }
            if (settings.DefaultModel is null) warnings.Add(ServiceMessages.ChatNoModel);
            else if (models.FirstOrDefault(m => m.Ref == settings.DefaultModel) is not { Available: true })
                warnings.Add(ServiceMessages.Format(ServiceMessages.ChatModelUnavailable, settings.DefaultModel,
                    models.FirstOrDefault(m => m.Ref == settings.DefaultModel)?.Message ?? ServiceMessages.Format(ServiceMessages.ChatModelNotInstalled, settings.DefaultModel)));
        }
        else warnings.Add(options.Allowed ? ServiceMessages.ChatDisabled : ServiceMessages.ChatDisabledByConfiguration);
        return new ChatStatus
        {
            Enabled = options.Allowed && settings.Enabled, AllowedByConfiguration = options.Allowed, DefaultModel = settings.DefaultModel, Models = models,
            Defaults = settings.Defaults, ContextLength = settings.ContextLength, RetentionDays = settings.RetentionDays, Warnings = warnings,
        };
    }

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
        var (mode, projects) = await ValidateScopeAsync(scope, request.ScopeMode, request.ProjectIds, cancellationToken);
        ValidateModel(request.Model);
        var title = string.IsNullOrWhiteSpace(request.Title) ? "" : ValidateTitle(request.Title);
        var conversation = new ChatConversation
        {
            UserId = userId, Title = title, Model = NullIfEmpty(request.Model), ScopeMode = mode, ProjectIdsJson = JsonSerializer.Serialize(projects, Json),
            OptionsJson = request.Options is null ? null : JsonSerializer.Serialize(Clamp(request.Options), Json),
        };
        db.ChatConversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);
        return await GetAsync(scope, conversation.Id, cancellationToken);
    }

    public async Task<ChatConversationDetails> GetAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: false, cancellationToken);
        var messages = await db.ChatMessages.AsNoTracking().Where(m => m.ConversationId == id).OrderBy(m => m.Id).ToListAsync(cancellationToken);
        return new ChatConversationDetails
        {
            Conversation = Summary(conversation, messages.Count),
            Options = Options(conversation),
            Messages = messages.Select(m => View(m, scope)).ToList(),
        };
    }

    public async Task<ChatConversationDetails> UpdateAsync(AccessScope scope, Guid id, UpdateConversationRequest request, CancellationToken cancellationToken)
    {
        var conversation = await LoadAsync(scope, id, tracking: true, cancellationToken);
        if (request.Title is not null) conversation.Title = ValidateTitle(request.Title);
        if (request.Model is not null)
        {
            ValidateModel(request.Model);
            conversation.Model = NullIfEmpty(request.Model);
        }
        if (request.ScopeMode is not null || request.ProjectIds is not null)
        {
            var (mode, projects) = await ValidateScopeAsync(scope, request.ScopeMode ?? conversation.ScopeMode,
                request.ProjectIds ?? JsonSerializer.Deserialize<List<string>>(conversation.ProjectIdsJson, Json) ?? [], cancellationToken);
            conversation.ScopeMode = mode;
            conversation.ProjectIdsJson = JsonSerializer.Serialize(projects, Json);
        }
        if (request.Options is not null) conversation.OptionsJson = JsonSerializer.Serialize(Clamp(request.Options), Json);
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

    // ------------------------------------------------------------------ answers

    /// <summary>
    /// Asks a question in a conversation and streams the answer. The question is stored first; the answer is stored when the stream ends
    /// (complete, stopped by the user or the caller's cancellation, or failed). Errors that occur before the question is stored are thrown;
    /// later errors end the stream with an <see cref="ChatStreamEventTypes.Error"/> event.
    /// </summary>
    public async IAsyncEnumerable<ChatStreamEvent> AskAsync(AccessScope scope, Guid conversationId, AskRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var question = (request.Question ?? "").Trim();
        if (question.Length is 0 or > MaxQuestionLength) throw ValidationException.For(nameof(AskRequest.Question), ServiceMessages.ChatQuestionLength);
        if (!options.Allowed) throw new InvalidOperationException(ServiceMessages.ChatDisabledByConfiguration);
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.Enabled) throw new InvalidOperationException(ServiceMessages.ChatDisabled);
        var conversation = await LoadAsync(scope, conversationId, tracking: true, cancellationToken);
        var requested = JsonSerializer.Deserialize<List<string>>(conversation.ProjectIdsJson, Json) ?? [];
        var projects = await projectScope.ResolveAsync(scope, conversation.ScopeMode == ChatScopeModes.All ? null : requested, false, cancellationToken);
        var modelText = settings.ResolveModel(conversation.Model, projects) ?? throw new ChatModelUnavailableException(ServiceMessages.ChatNoModel);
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
            var history = await HistoryAsync(scope, conversationId, settings.HistoryTurns, cancellationToken);
            var questionMessage = new ChatMessage { ConversationId = conversationId, Role = ChatRoles.User, Content = question, Status = ChatMessageStatus.Complete };
            db.ChatMessages.Add(questionMessage);
            if (string.IsNullOrWhiteSpace(conversation.Title)) conversation.Title = TitleFrom(question);
            conversation.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            yield return new ChatStreamEvent
            {
                Type = ChatStreamEventTypes.Started, ConversationId = conversationId, Model = modelText, ProjectIds = projects, Message = View(questionMessage, scope),
            };

            var effective = settings.Effective(Options(conversation));
            var analysis = QuestionAnalyzer.Analyze(question);
            var catalogEntry = model.Provider == "local" && modelStore?.Find(model.Name) is { CatalogId: { } catalogId }
                ? ChatModelCatalog.Find(catalogId, options.AdditionalCatalog) : null;
            RetrievalResult retrieval;
            string? retrievalError = null;
            try
            {
                retrieval = await retriever.RetrieveAsync(scope, question, analysis, projects,
                    new RetrievalLimits(effective.MaxEvidence!.Value, effective.ContextBudgetTokens!.Value, settings.RelationshipExpansion,
                        text => backend.CountTokens(model, text)), generation.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Retrieval for conversation {Conversation} failed", conversationId);
                retrieval = new RetrievalResult([], [], projects, 0, 0);
                retrievalError = SafeErrors.MessageFor(ex);
            }
            var warnings = retrieval.Warnings.ToList();
            yield return new ChatStreamEvent
            {
                Type = ChatStreamEventTypes.Evidence, ConversationId = conversationId, Evidence = retrieval.Evidence, Warnings = warnings, ProjectIds = projects,
            };

            if (retrievalError is not null || retrieval.Evidence.Count == 0)
            {
                var noEvidence = new ChatMessage
                {
                    ConversationId = conversationId, Role = ChatRoles.Assistant, Model = modelText,
                    Status = retrievalError is null ? ChatMessageStatus.NoEvidence : ChatMessageStatus.Error, Error = retrievalError,
                    Content = retrievalError is null ? NoEvidenceAnswer(analysis.Language) : "",
                    WarningsJson = JsonSerializer.Serialize(warnings, Json), ProjectIdsJson = JsonSerializer.Serialize(projects, Json),
                    DurationMs = (int)stopwatch.ElapsedMilliseconds, EvidenceJson = "[]", CitationsJson = "[]", InvalidCitationsJson = "[]",
                };
                await SaveAnswerAsync(conversation, noEvidence);
                Record(scope, projects, stopwatch, 0, success: retrievalError is null);
                yield return retrievalError is null
                    ? new ChatStreamEvent { Type = ChatStreamEventTypes.Done, ConversationId = conversationId, Message = View(noEvidence, scope) }
                    : new ChatStreamEvent { Type = ChatStreamEventTypes.Error, ConversationId = conversationId, Error = retrievalError, Code = "retrieval-failed", Message = View(noEvidence, scope) };
                yield break;
            }

            var evidence = retrieval.Evidence.ToList();
            var suffix = (catalogEntry?.CitationReminder == true ? PromptBuilder.CitationReminder : "") + (catalogEntry?.PromptSuffix ?? "");
            var messages = FitPrompt(question, analysis.Language, evidence, history, suffix, settings, effective, backend, model, warnings);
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
                                           Model = model, Messages = messages, Temperature = effective.Temperature!.Value, MaxOutputTokens = effective.MaxOutputTokens!.Value,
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
            var check = CitationValidator.Validate(content, evidence);
            if (check.Invalid.Count > 0) warnings.Add($"The answer cites sources that were not retrieved: {string.Join(", ", check.Invalid)}. They are marked as unverified.");
            if (failure is null && content.Length > 0 && check.Valid.Count == 0)
                warnings.Add("The answer cites none of the retrieved sources; verify it against the evidence before relying on it.");
            if (check.UnknownFiles.Count > 0) warnings.Add($"The answer mentions files that are not part of the retrieved evidence: {string.Join(", ", check.UnknownFiles)}.");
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
            var message = new ChatMessage
            {
                ConversationId = conversationId, Role = ChatRoles.Assistant, Model = modelText, Content = content, Status = status, Error = error,
                EvidenceJson = JsonSerializer.Serialize(evidence, Json), CitationsJson = JsonSerializer.Serialize(check.Valid, Json),
                InvalidCitationsJson = JsonSerializer.Serialize(check.Invalid, Json), WarningsJson = JsonSerializer.Serialize(warnings, Json),
                ProjectIdsJson = JsonSerializer.Serialize(evidence.Select(e => e.ProjectId).Distinct(StringComparer.Ordinal).ToList(), Json),
                PromptTokens = stats.PromptTokens, CompletionTokens = stats.CompletionTokens > 0 ? stats.CompletionTokens : TokenEstimator.Estimate(content),
                DurationMs = (int)stopwatch.ElapsedMilliseconds, FirstTokenMs = firstTokenMs,
            };
            await SaveAnswerAsync(conversation, message);
            Record(scope, projects, stopwatch, evidence.Count, success: status != ChatMessageStatus.Error);
            yield return status == ChatMessageStatus.Error
                ? new ChatStreamEvent { Type = ChatStreamEventTypes.Error, ConversationId = conversationId, Error = error, Code = code, Message = View(message, scope) }
                : new ChatStreamEvent { Type = ChatStreamEventTypes.Done, ConversationId = conversationId, Message = View(message, scope), Warnings = warnings };
        }
        finally
        {
            // An abandoned stream (the consumer stopped reading) stops its generation as well.
            try { generation.Cancel(); }
            catch (ObjectDisposedException) { }
            registry.End(conversationId, generation);
        }
    }

    /// <summary>
    /// The prompt for the model. When prompt + answer would not fit into the context window, evidence is dropped from the end (and the
    /// history shortened) until it fits.
    /// </summary>
    private static IReadOnlyList<ChatPromptMessage> FitPrompt(string question, string language, List<ChatEvidence> evidence, List<HistoryTurn> history,
        string? suffix, ChatSettings settings, ChatGenerationOptions effective, IChatBackend backend, ChatModelRef model, List<string> warnings)
    {
        var limit = settings.ContextLength - effective.MaxOutputTokens!.Value - 64;
        while (true)
        {
            var messages = PromptBuilder.Build(question, language, evidence, history, suffix);
            var tokens = messages.Sum(m => backend.CountTokens(model, m.Content) + 8);
            if (tokens <= limit || (evidence.Count <= 1 && history.Count == 0)) return messages;
            if (history.Count > 0) history.RemoveAt(0);
            else
            {
                evidence.RemoveAt(evidence.Count - 1);
                if (!warnings.Contains(ContextWarning)) warnings.Add(ContextWarning);
            }
        }
    }

    private const string ContextWarning = "The context window of the model is too small for all retrieved passages; the lowest-ranked ones were left out.";

    private async Task<List<HistoryTurn>> HistoryAsync(AccessScope scope, Guid conversationId, int turns, CancellationToken cancellationToken)
    {
        if (turns <= 0) return [];
        var recent = await db.ChatMessages.AsNoTracking().Where(m => m.ConversationId == conversationId)
            .OrderByDescending(m => m.Id).Take(turns * 2 + 2).ToListAsync(cancellationToken);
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

    private async Task SaveAnswerAsync(ChatConversation conversation, ChatMessage message)
    {
        // Saved even when the caller went away (stop, closed page): CancellationToken.None.
        db.ChatMessages.Add(message);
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

    internal static string NoEvidenceAnswer(string language) => language == "de"
        ? "In den indexierten Quellen der ausgewählten Projekte wurden keine Informationen zu dieser Frage gefunden. Formulieren Sie die Frage anders oder erweitern Sie den Projektumfang."
        : "The indexed sources of the selected projects contain no information about this question. Try rephrasing it or widening the project scope.";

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

    private static void ValidateModel(string? model)
    {
        if (!string.IsNullOrEmpty(model) && !ChatModelRef.TryParse(model, out _)) throw ValidationException.For("Model", ServiceMessages.ChatModelRefInvalid);
    }

    private static string ValidateTitle(string title)
    {
        var value = title.Trim();
        if (value.Length is 0 or > MaxTitleLength || value.Any(char.IsControl)) throw ValidationException.For("Title", ServiceMessages.ChatTitleLength);
        return value;
    }

    private static ChatGenerationOptions Clamp(ChatGenerationOptions options) => new()
    {
        Temperature = options.Temperature is { } t ? Math.Clamp(t, 0, 2) : null,
        MaxOutputTokens = options.MaxOutputTokens is { } m ? Math.Clamp(m, 16, 8192) : null,
        ContextBudgetTokens = options.ContextBudgetTokens is { } b ? Math.Clamp(b, 256, 65536) : null,
        MaxEvidence = options.MaxEvidence is { } e ? Math.Clamp(e, 1, 30) : null,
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
        JsonSerializer.Deserialize<List<string>>(c.ProjectIdsJson, Json) ?? [], c.CreatedAt, c.UpdatedAt, count);

    /// <summary>
    /// A stored message as its owner may see it now: evidence and citations from projects the owner can no longer read are removed, and so
    /// is the text of an answer that was based on them.
    /// </summary>
    internal static ChatMessageView View(ChatMessage m, AccessScope scope)
    {
        var evidence = Deserialize<ChatEvidence>(m.EvidenceJson);
        var citations = Deserialize<ChatCitation>(m.CitationsJson);
        var projects = Deserialize<string>(m.ProjectIdsJson);
        var hidden = evidence.Any(e => !scope.CanRead(e.ProjectId)) || (m.Role == ChatRoles.Assistant && projects.Any(p => !scope.CanRead(p)));
        return new ChatMessageView
        {
            Id = m.Id, Role = m.Role, Content = hidden ? "" : m.Content, Status = m.Status, Error = m.Error, Model = m.Model,
            Evidence = hidden ? [] : evidence, Citations = hidden ? [] : citations, InvalidCitations = Deserialize<string>(m.InvalidCitationsJson),
            Warnings = Deserialize<string>(m.WarningsJson), ProjectIds = projects.Where(scope.CanRead).ToList(), PromptTokens = m.PromptTokens,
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
