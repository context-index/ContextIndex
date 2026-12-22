// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Chat.Conversations;

/// <summary>Which projects a conversation retrieves evidence from.</summary>
public static class ChatScopeModes
{
    /// <summary>Exactly one project.</summary>
    public const string Project = "project";
    /// <summary>An explicit list of projects.</summary>
    public const string Projects = "projects";
    /// <summary>Every project the user can read at the time of each question.</summary>
    public const string All = "all";

    public static bool IsValid(string? mode) => mode is Project or Projects or All;
}

/// <summary>The owner's rating of an answer ("helpful" / "not helpful").</summary>
public static class ChatFeedback
{
    public const string Up = "up";
    public const string Down = "down";

    public static bool IsValid(string? value) => value is null or Up or Down;
}

public static class ChatRoles
{
    public const string User = "user";
    public const string Assistant = "assistant";
}

/// <summary>Outcome of an assistant message.</summary>
public static class ChatMessageStatus
{
    public const string Complete = "complete";
    /// <summary>The user stopped the generation; the partial answer is kept.</summary>
    public const string Stopped = "stopped";
    public const string Error = "error";
    /// <summary>Retrieval found no evidence: the model was not asked (nothing to ground an answer in).</summary>
    public const string NoEvidence = "no-evidence";
    /// <summary>
    /// Not an answer: the assistant asks for access to the user's projects (<see cref="ChatMessage.ConsentJson"/>). Never given to the model as a
    /// turn of the history.
    /// </summary>
    public const string Consent = "consent";
    /// <summary>
    /// The server stopped (restart, crash) while the answer was being written: the part written until the last checkpoint is kept and the
    /// answer says so (<see cref="ChatMessage.Error"/>). Never given to the model as a turn of the history.
    /// </summary>
    public const string Interrupted = "interrupted";
}

/// <summary>
/// A chat conversation. Conversations belong to exactly one user and are never visible to others (administrators included):
/// every query filters by <see cref="UserId"/>.
/// </summary>
public sealed class ChatConversation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string UserId { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>Model reference (<c>local:&lt;id&gt;</c>, <c>ollama:&lt;name&gt;</c>, <c>openai:&lt;name&gt;</c>); null = the default model at question time.</summary>
    public string? Model { get; set; }
    public string ScopeMode { get; set; } = ChatScopeModes.All;
    /// <summary>JSON array of project ids (scope modes project/projects).</summary>
    public string ProjectIdsJson { get; set; } = "[]";
    /// <summary>JSON of <see cref="ChatGenerationOptions"/> overrides (null values = server defaults).</summary>
    public string? OptionsJson { get; set; }
    /// <summary>Answers retrieve evidence from the projects of the scope.</summary>
    public bool ProjectSearch { get; set; } = true;
    /// <summary>Answers also use web search results (only while an administrator allows web search).</summary>
    public bool WebSearch { get; set; }
    /// <summary>Answers come from the ContextIndex documentation only: no project search and no web search while it is on.</summary>
    public bool DocumentationOnly { get; set; }
    /// <summary>The conversation's memory notes are given to the model.</summary>
    public bool MemoryEnabled { get; set; }
    /// <summary>Models that can reason think visibly (shown in a collapsible panel); off: thinking stays off for speed.</summary>
    public bool ShowReasoning { get; set; }
    /// <summary>Markdown memory of the conversation (written or accepted by the user; secrets are redacted on save).</summary>
    public string? Memory { get; set; }
    public DateTimeOffset? MemoryUpdatedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    /// <summary>When the owner last opened the conversation (or watched its answer finish): answers stored later are unseen.</summary>
    public DateTimeOffset? LastViewedAt { get; set; }
    /// <summary>When the conversation's last answer (or access request) was stored.</summary>
    public DateTimeOffset? LastAnswerAt { get; set; }
    /// <summary>The <see cref="ChatMessageStatus"/> of the last stored answer.</summary>
    public string? LastAnswerStatus { get; set; }
    /// <summary>
    /// An answer is being written since then: set together with the question, cleared together with the stored answer. A process that ends
    /// during an answer leaves it set; the next start stores the answer as <see cref="ChatMessageStatus.Interrupted"/>.
    /// </summary>
    public DateTimeOffset? AnswerStartedAt { get; set; }
    /// <summary>The text of the running answer at its last checkpoint (written every few seconds by the background answers; restart recovery).</summary>
    public string? PartialAnswer { get; set; }
    /// <summary>
    /// JSON array of the projects the running answer may use (its scope when it started): an interrupted answer is hidden like any other once
    /// the owner can no longer read one of them.
    /// </summary>
    public string? PartialProjectIdsJson { get; set; }
    public List<ChatMessage> Messages { get; set; } = [];
}

/// <summary>A question or an answer. Evidence and citations are stored with the answer so the history can be reviewed later.</summary>
public sealed class ChatMessage
{
    public long Id { get; set; }
    public Guid ConversationId { get; set; }
    public string Role { get; set; } = ChatRoles.User;
    public string Content { get; set; } = "";
    public string Status { get; set; } = ChatMessageStatus.Complete;
    public string? Error { get; set; }
    /// <summary>Model reference that produced an assistant message.</summary>
    public string? Model { get; set; }
    /// <summary>JSON array of the evidence items given to the model (<see cref="ChatEvidence"/>).</summary>
    public string? EvidenceJson { get; set; }
    /// <summary>JSON array of the validated citations (<see cref="ChatCitation"/>).</summary>
    public string? CitationsJson { get; set; }
    /// <summary>JSON array of citation markers in the answer that did not match any evidence item.</summary>
    public string? InvalidCitationsJson { get; set; }
    /// <summary>JSON array of warnings (partial search, unavailable semantic search, truncated context, ...).</summary>
    public string? WarningsJson { get; set; }
    /// <summary>JSON array of the project ids the evidence was retrieved from.</summary>
    public string? ProjectIdsJson { get; set; }
    /// <summary>JSON array of the web search results given to the model (<see cref="ChatWebSource"/>).</summary>
    public string? WebSourcesJson { get; set; }
    /// <summary>JSON array of the memory notes given to the model (<see cref="ChatMemorySource"/>).</summary>
    public string? MemoryJson { get; set; }
    /// <summary>JSON of the source attribution of the answer (<see cref="ChatAttribution"/>).</summary>
    public string? AttributionJson { get; set; }
    /// <summary>JSON array of the project data of the read-only tools given to the model (<see cref="ChatProjectData"/>).</summary>
    public string? ProjectDataJson { get; set; }
    /// <summary>JSON of the access request of a <see cref="ChatMessageStatus.Consent"/> message (<see cref="ChatConsent"/>); null for answers.</summary>
    public string? ConsentJson { get; set; }
    /// <summary>The model's reasoning when the conversation showed it (never a source; never given to the model again).</summary>
    public string? Reasoning { get; set; }
    public int ReasoningMs { get; set; }
    /// <summary>A note the user asked to remember ("remember that ..."): offered for the memory until the user accepts or dismisses it.</summary>
    public string? MemoryProposal { get; set; }
    /// <summary>The owner's rating of an answer (<see cref="ChatFeedback"/>); null = not rated.</summary>
    public string? Feedback { get; set; }
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public int DurationMs { get; set; }
    /// <summary>Time to the first generated token.</summary>
    public int FirstTokenMs { get; set; }
    /// <summary>Where a local model computed the answer: <c>vulkan:&lt;GPU name&gt;</c> or <c>cpu</c>; null for endpoints and older answers.</summary>
    public string? Accelerator { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// Chat preferences of a user: the model and the "Think" choice of the last conversation the user changed (preselected for new conversations)
/// and the optional memory for all conversations.
/// </summary>
public sealed class ChatUserSettings
{
    public string UserId { get; set; } = "";
    /// <summary>Model reference the user selected last; null = the default model.</summary>
    public string? LastModel { get; set; }
    /// <summary>The user's last "Think" (show reasoning) choice; null = never changed (the administrator's default applies).</summary>
    public bool? LastShowReasoning { get; set; }
    /// <summary>The user's memory is given to the model in all conversations (only while an administrator allows user memory).</summary>
    public bool MemoryEnabled { get; set; }
    public string? Memory { get; set; }
    public DateTimeOffset? MemoryUpdatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>
/// One answer for the chat analytics (per user, model and day). Contains no question or answer text and survives the deletion of its
/// conversation; deleted after the usage retention (<c>UsageRetentionDays</c>, like the other usage events).
/// </summary>
public sealed class ChatUsageRecord
{
    public long Id { get; set; }
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
    public string UserId { get; set; } = "";
    public Guid ConversationId { get; set; }
    /// <summary>The stored answer (for its later rating); null when the conversation was deleted.</summary>
    public long? MessageId { get; set; }
    public string Model { get; set; } = "";
    /// <summary>ui or api.</summary>
    public string Channel { get; set; } = "ui";
    /// <summary><see cref="ChatMessageStatus"/>.</summary>
    public string Status { get; set; } = ChatMessageStatus.Complete;
    /// <summary>The first answer of its conversation (counts the conversation).</summary>
    public bool NewConversation { get; set; }
    public bool Regenerated { get; set; }
    public bool ProjectSearch { get; set; }
    public bool DocumentationOnly { get; set; }
    public bool Reasoning { get; set; }
    public int PromptTokens { get; set; }
    public int CompletionTokens { get; set; }
    public int DurationMs { get; set; }
    public int FirstTokenMs { get; set; }
    public int ToolCalls { get; set; }
    public int WebSearches { get; set; }
    /// <summary>The owner's rating of the answer (<see cref="ChatFeedback"/>).</summary>
    public string? Feedback { get; set; }
}

public static class ChatConversationQueries
{
    /// <summary>The user's conversations whose last answer was stored after the user last opened them.</summary>
    public static IQueryable<ChatConversation> UnseenBy(this IQueryable<ChatConversation> conversations, string userId) =>
        conversations.Where(c => c.UserId == userId && c.LastAnswerAt != null && (c.LastViewedAt == null || c.LastViewedAt < c.LastAnswerAt));
}

/// <summary>Persistence port of the chat module (implemented by the management database context).</summary>
public interface IChatDb
{
    DbSet<ChatConversation> ChatConversations { get; }
    DbSet<ChatMessage> ChatMessages { get; }
    DbSet<ChatUserSettings> ChatUserSettings { get; }
    DbSet<ChatUsageRecord> ChatUsage { get; }
    /// <summary>The model runtime's events (load, unload, failure, fallback, ...), kept for the audit (<see cref="Runtime.ModelEventService"/>).</summary>
    DbSet<Runtime.ChatModelEventRecord> ChatModelEvents { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Inserts <paramref name="row"/> unless a row with its key exists, in one atomic statement (no race between requests that create the
    /// same row at the same time); true when this call inserted it. Runs at once and does not use the change tracker.
    /// </summary>
    Task<bool> InsertIfMissingAsync<TEntity>(TEntity row, CancellationToken cancellationToken = default) where TEntity : class;
}
