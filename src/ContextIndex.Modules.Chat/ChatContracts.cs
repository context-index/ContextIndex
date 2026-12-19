// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.Json.Serialization;

namespace ContextIndex.Modules.Chat;

/// <summary>Per-conversation overrides of the generation settings (null = the administrator's defaults).</summary>
public sealed record ChatGenerationOptions
{
    /// <summary>0 - 2.</summary>
    public double? Temperature { get; init; }
    /// <summary>Upper limit of the answer length in tokens.</summary>
    public int? MaxOutputTokens { get; init; }
    /// <summary>The evidence budget (UI: <i>Evidence budget</i>): tokens of retrieved evidence that may be put into the prompt.</summary>
    public int? ContextBudgetTokens { get; init; }
    /// <summary>Evidence passages retrieved per question.</summary>
    public int? MaxEvidence { get; init; }
    /// <summary>Earlier turns of the conversation given to the model.</summary>
    public int? HistoryTurns { get; init; }
}

/// <summary>A retrieved passage that was given to the model, identified as <c>P1</c>, <c>P2</c>, ... in the prompt and the answer (<c>S1</c>, ... in answers stored before web sources existed).</summary>
public sealed record ChatEvidence : ContextIndex.Modules.Knowledge.SourceCitation
{
    public long ChunkId { get; init; }
    public string? Title { get; init; }
    public string? HeadingPath { get; init; }
    /// <summary>The text given to the model (after secret redaction, possibly shortened to the evidence budget).</summary>
    public required string Text { get; init; }
    /// <summary>keyword | semantic | hybrid | relationship (expanded from a related entity).</summary>
    public required string MatchedBy { get; init; }
    public double Score { get; init; }
    public bool Uncommitted { get; init; }
    /// <summary>For relationship expansion: the entity and relation that led to the passage.</summary>
    public string? Reason { get; init; }
    public int EstimatedTokens { get; init; }
    public bool Truncated { get; init; }
    /// <summary>Secret-like values were replaced before the passage was given to the model.</summary>
    public bool Redacted { get; init; }
    /// <summary>The passage is part of an attachment (PDF, Office file, image): its format, page, slide or sheet, preview and download URLs.</summary>
    public ContextIndex.Modules.Knowledge.AttachmentInfo? Attachment { get; init; }
    /// <summary>Images and files the passage shows or links (Markdown, HTML): the chat lists them with the answer.</summary>
    public IReadOnlyList<ContextIndex.Modules.Knowledge.AttachmentReference> Attachments { get; init; } = [];
}

/// <summary>A citation in an answer that refers to an evidence item.</summary>
public sealed record ChatCitation(string Id, string ProjectId, long DocumentId, string Source, string Path, int StartLine, int EndLine, int Occurrences);

/// <summary>A message as shown to its owner.</summary>
public sealed record ChatMessageView
{
    public required long Id { get; init; }
    public required string Role { get; init; }
    public required string Content { get; init; }
    public required string Status { get; init; }
    public string? Error { get; init; }
    public string? Model { get; init; }
    public IReadOnlyList<ChatEvidence> Evidence { get; init; } = [];
    public IReadOnlyList<ChatCitation> Citations { get; init; } = [];
    public IReadOnlyList<string> InvalidCitations { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    public IReadOnlyList<string> ProjectIds { get; init; } = [];
    /// <summary>Web search results given to the model (<c>W1</c>, <c>W2</c>, ...).</summary>
    public IReadOnlyList<ChatWebSource> WebSources { get; init; } = [];
    /// <summary>Memory notes given to the model (<c>M1</c> conversation, <c>M2</c> all conversations).</summary>
    public IReadOnlyList<ChatMemorySource> Memory { get; init; } = [];
    /// <summary>Project data looked up by the read-only project tools (<c>D1</c>, <c>D2</c>, ...): projects in scope, statistics, entities, files, excerpts.</summary>
    public IReadOnlyList<ChatProjectData> ProjectData { get; init; } = [];
    /// <summary>The model's visible reasoning ("thinking"), when the conversation shows it; never a source and never given to the model again.</summary>
    public string? Reasoning { get; init; }
    /// <summary>How long the model reasoned before it wrote the answer (0 when it did not).</summary>
    public int ReasoningMs { get; init; }
    /// <summary>
    /// Set for an access request instead of an answer (<see cref="Conversations.ChatMessageStatus.Consent"/>): the assistant asks to read the
    /// user's projects; only projects the owner can read now are listed.
    /// </summary>
    public ChatConsent? Consent { get; init; }
    /// <summary>Where each paragraph of the answer comes from (projects, web, memory, model knowledge); null for questions and older answers.</summary>
    public ChatAttribution? Attribution { get; init; }
    /// <summary>A note the user asked to remember, waiting to be accepted into the conversation's memory or dismissed.</summary>
    public string? MemoryProposal { get; init; }
    /// <summary>The owner's rating of the answer: <c>up</c>, <c>down</c> or null.</summary>
    public string? Feedback { get; init; }
    public int PromptTokens { get; init; }
    public int CompletionTokens { get; init; }
    public int DurationMs { get; init; }
    public int FirstTokenMs { get; init; }
    /// <summary>Where a local model computed the answer (<see cref="Runtime.GpuNames.Accelerator"/>): <c>vulkan:&lt;GPU&gt;</c> or <c>cpu</c>; null otherwise.</summary>
    public string? Accelerator { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Some evidence of this message came from projects the user can no longer read; it is hidden.</summary>
    public bool EvidenceHidden { get; init; }

    /// <summary>
    /// Generated tokens per second (0 when unknown). Generation starts with the thinking when the model reasoned (the completion tokens include
    /// the thinking), otherwise with the first answer token.
    /// </summary>
    public double TokensPerSecond
    {
        get
        {
            var start = Math.Max(0, FirstTokenMs - Math.Max(0, ReasoningMs));
            return CompletionTokens > 0 && DurationMs - start > 0 ? CompletionTokens * 1000.0 / Math.Max(1, DurationMs - start) : 0;
        }
    }
}

/// <summary>
/// A conversation of the caller found by the global search: by its title or by one of the caller's questions (<see cref="Excerpt"/>,
/// the question text around the match). Answers are not searched: an answer based on projects the caller can no longer read is withheld.
/// </summary>
public sealed record ChatConversationMatch(Guid Id, string Title, DateTimeOffset UpdatedAt, string? Excerpt);

public sealed record ChatConversationSummary(Guid Id, string Title, string? Model, string ScopeMode, IReadOnlyList<string> ProjectIds,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int MessageCount)
{
    /// <summary>Answers retrieve evidence from the projects of the scope ("Search projects").</summary>
    public bool ProjectSearch { get; init; } = true;
    /// <summary>Answers also use web search results (only when an administrator enabled web search).</summary>
    public bool WebSearch { get; init; }
    /// <summary>Answers come from the ContextIndex documentation only (no project search, no web search).</summary>
    public bool DocumentationOnly { get; init; }
    /// <summary>The conversation's memory notes are given to the model.</summary>
    public bool MemoryEnabled { get; init; }
    /// <summary>Models that can reason show their thinking in a collapsible panel (otherwise thinking stays off for speed).</summary>
    public bool ShowReasoning { get; init; }
    /// <summary>An answer is being written in the conversation now (in the background or for an API request).</summary>
    public bool Generating { get; init; }
    /// <summary>The <see cref="Conversations.ChatMessageStatus"/> of the last stored answer (null: no answer yet).</summary>
    public string? LastAnswerStatus { get; init; }
    /// <summary>When the last answer was stored.</summary>
    public DateTimeOffset? LastAnswerAt { get; init; }
    /// <summary>The last answer was stored after the owner last opened the conversation (a "new answer" mark in the list).</summary>
    public bool Unseen { get; init; }
}

public sealed record ChatConversationDetails
{
    public required ChatConversationSummary Conversation { get; init; }
    public ChatGenerationOptions Options { get; init; } = new();
    public IReadOnlyList<ChatMessageView> Messages { get; init; } = [];
    /// <summary>The conversation's model is no longer activated: answers use <see cref="ChatStatus.DefaultModel"/> (shown as a notice).</summary>
    public bool ModelUnavailable { get; init; }
}

public sealed record CreateConversationRequest
{
    public string? Title { get; init; }
    public string? Model { get; init; }
    public string ScopeMode { get; init; } = Conversations.ChatScopeModes.All;
    public IReadOnlyList<string>? ProjectIds { get; init; }
    public ChatGenerationOptions? Options { get; init; }
    /// <summary>
    /// Search the projects of the scope ("My projects" mode). Null = on when the request names projects (scope <c>project</c> or
    /// <c>projects</c>), otherwise the administrator's default (off by default: a general chat).
    /// </summary>
    public bool? ProjectSearch { get; init; }
    /// <summary>Use web search (null = the administrator's default; refused while web search is not enabled).</summary>
    public bool? WebSearch { get; init; }
    /// <summary>
    /// Answer from the ContextIndex documentation only ("Help with ContextIndex" mode). True turns project search and web search off,
    /// whatever the request says about them. Null = off.
    /// </summary>
    public bool? DocumentationOnly { get; init; }
    /// <summary>Show the reasoning of models that can reason (null = the user's last choice, else the administrator's default).</summary>
    public bool? ShowReasoning { get; init; }
}

/// <summary>Rates an answer: <c>up</c> (helpful), <c>down</c> (not helpful) or null/empty to remove the rating.</summary>
public sealed record ChatFeedbackRequest
{
    public string? Feedback { get; init; }
}

/// <summary>Changes of a conversation (null = unchanged).</summary>
public sealed record UpdateConversationRequest
{
    public string? Title { get; init; }
    /// <summary>A model reference; an empty string selects the default model.</summary>
    public string? Model { get; init; }
    public string? ScopeMode { get; init; }
    public IReadOnlyList<string>? ProjectIds { get; init; }
    public ChatGenerationOptions? Options { get; init; }
    public bool? ProjectSearch { get; init; }
    public bool? WebSearch { get; init; }
    /// <summary>
    /// Answer from the ContextIndex documentation only. True turns project search and web search off; turning one of those on ends this mode.
    /// </summary>
    public bool? DocumentationOnly { get; init; }
    public bool? ShowReasoning { get; init; }
}

public sealed record AskRequest
{
    /// <summary>The question (ignored when <see cref="Regenerate"/> is set).</summary>
    public string Question { get; init; } = "";
    /// <summary>Replace the last answer of the conversation with a new answer to the same question.</summary>
    public bool Regenerate { get; init; }
    /// <summary>
    /// The user's current UI language (two-letter code). Short or ambiguous questions ("hi", "ok") are answered in it; null = the culture of the
    /// request.
    /// </summary>
    public string? UiLanguage { get; init; }
    /// <summary>
    /// Answer the question of this access request again after the user decided (allowed: with the projects now in scope; declined or no
    /// projects: from general knowledge). No new question is stored; the request must be the conversation's last message.
    /// </summary>
    public long? ConsentMessageId { get; init; }
}

/// <summary>States of an access request (<see cref="ChatConsent"/>).</summary>
public static class ChatConsentStates
{
    /// <summary>Waiting for the user's decision.</summary>
    public const string Pending = "pending";
    /// <summary>The user allowed access: the conversation searches the chosen projects.</summary>
    public const string Allowed = "allowed";
    /// <summary>
    /// The user allowed access for this one answer only: the question of the request is answered with the chosen projects, the conversation
    /// keeps its scope (nothing is remembered) and the next question about the projects asks again.
    /// </summary>
    public const string AllowedOnce = "allowed-once";
    /// <summary>The user declined: the question was answered from general knowledge.</summary>
    public const string Declined = "declined";
    /// <summary>The user cannot read any project: nothing to allow.</summary>
    public const string NoProjects = "no-projects";
    /// <summary>The user asked something else instead of deciding.</summary>
    public const string Skipped = "skipped";
}

/// <summary>Why the assistant asks for access.</summary>
public static class ChatConsentReasons
{
    /// <summary>The question asks about the user's own projects (recognized before the model runs; the model was not asked).</summary>
    public const string Question = "question";
    /// <summary>The model answered that it cannot see the user's projects (checked after the answer).</summary>
    public const string ModelNoAccess = "model-no-access";
}

/// <summary>What the assistant may read after the user allows it (always read-only; secret files are never read).</summary>
public static class ChatConsentAccess
{
    public const string ProjectList = "project-list";
    public const string Statistics = "statistics";
    public const string Search = "search";
    public const string Excerpts = "excerpts";

    public static IReadOnlyList<string> All { get; } = [ProjectList, Statistics, Search, Excerpts];
}

/// <summary>A project an access request is about (the owner can read it).</summary>
public sealed record ChatConsentProject(string Id, string Name);

/// <summary>
/// An access request of the assistant ("Allow access to your projects?"): shown as the assistant's turn instead of an answer when a question in a
/// conversation without project search asks about the user's own projects. Nothing about the projects is given to the model before the user
/// allows it.
/// </summary>
public sealed record ChatConsent
{
    /// <summary><see cref="ChatConsentStates"/>.</summary>
    public string State { get; init; } = ChatConsentStates.Pending;
    /// <summary><see cref="ChatConsentReasons"/>.</summary>
    public string Reason { get; init; } = ChatConsentReasons.Question;
    /// <summary>The projects that would be in scope: every project the user can read (names and ids).</summary>
    public IReadOnlyList<ChatConsentProject> Projects { get; init; } = [];
    /// <summary>What would be read (<see cref="ChatConsentAccess"/>): read-only, never writes, secret files excluded.</summary>
    public IReadOnlyList<string> Access { get; init; } = ChatConsentAccess.All;
    /// <summary>After <see cref="ChatConsentStates.Allowed"/> or <see cref="ChatConsentStates.AllowedOnce"/>: the projects the user chose.</summary>
    public IReadOnlyList<string> AllowedProjectIds { get; init; } = [];
    /// <summary>
    /// After <see cref="ChatConsentStates.Allowed"/> or <see cref="ChatConsentStates.AllowedOnce"/>: the user allowed all readable projects (the
    /// scope follows later permissions).
    /// </summary>
    public bool AllProjects { get; init; }
    public DateTimeOffset? DecidedAt { get; init; }
}

/// <summary>
/// The user's decision on an access request: allow (optionally only some projects; null or empty = all readable projects) for this conversation,
/// allow once (<see cref="Once"/>: only the answer to this question, not remembered) or decline.
/// </summary>
public sealed record ChatConsentRequest
{
    public bool Allow { get; init; }
    public IReadOnlyList<string>? ProjectIds { get; init; }
    /// <summary>
    /// With <see cref="Allow"/>: allow this single answer only (<see cref="ChatConsentStates.AllowedOnce"/>). The conversation keeps its scope;
    /// the next question about the projects asks again.
    /// </summary>
    public bool Once { get; init; }
}

/// <summary>A model that can be selected for a conversation.</summary>
public sealed record ChatModelOption
{
    /// <summary>Model reference, e.g. <c>local:qwen3-4b-q4km</c> or <c>ollama:llama3.2</c>.</summary>
    public required string Ref { get; init; }
    public required string DisplayName { get; init; }
    /// <summary>local | ollama | openai | (test providers).</summary>
    public required string Provider { get; init; }
    public bool Available { get; init; }
    public string? Message { get; init; }
    public int? ContextLength { get; init; }
    /// <summary>The endpoint is not on this machine: questions and evidence leave the server.</summary>
    public bool Remote { get; init; }
    /// <summary>Estimated memory need exceeds the available memory.</summary>
    public string? ResourceWarning { get; init; }
    /// <summary>The model can reason before answering (its thinking can be shown).</summary>
    public bool Reasoning { get; init; }
    /// <summary>The reasoning is switched per question (Qwen3 <c>/think</c>, <c>/no_think</c>); without it a reasoning model always thinks.</summary>
    public bool ReasoningSwitch { get; init; }
    /// <summary>The model can call the read-only project tools itself (function calling); other models get the project data looked up beforehand.</summary>
    public bool Tools { get; init; }
    /// <summary>
    /// The model accepts images: true, false (known not to) or null (unknown: nothing says so, never guessed). Local GGUF models: a multimodal
    /// projector file (<c>mmproj</c>) next to the model file; Ollama: the capabilities of <c>/api/show</c>; OpenAI-compatible endpoints: the model
    /// metadata where the server reports it.
    /// </summary>
    public bool? Vision { get; init; }
    /// <summary>Where <see cref="Vision"/> comes from (<see cref="Models.VisionSources"/>: projector, catalog, huggingface, ollama, endpoint); null when unknown.</summary>
    public string? VisionSource { get; init; }
    /// <summary>Loaded, loading or not, and its current load (null: the runtime has not seen the model yet, i.e. not loaded).</summary>
    public Runtime.ModelLoadState? Load { get; init; }
}

/// <summary>What the chat page needs to know before the first question.</summary>
public sealed record ChatStatus
{
    public bool Enabled { get; init; }
    /// <summary>Disabled by the server configuration (<c>ContextIndex:Chat:Allowed=false</c>).</summary>
    public bool AllowedByConfiguration { get; init; } = true;
    public string? DefaultModel { get; init; }
    public IReadOnlyList<ChatModelOption> Models { get; init; } = [];
    public ChatGenerationOptions Defaults { get; init; } = new();
    public int ContextLength { get; init; }
    public int RetentionDays { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
    /// <summary>Default of the "My projects" mode for new conversations (off: general chat).</summary>
    public bool DefaultProjectSearch { get; init; }
    /// <summary>Default of "Web search" for new conversations (only meaningful when <see cref="WebSearchAvailable"/>).</summary>
    public bool DefaultWebSearch { get; init; }
    /// <summary>An administrator enabled web search: conversations may switch it on.</summary>
    public bool WebSearchAvailable { get; init; }
    /// <summary>Name of the web search provider (shown in the privacy notice).</summary>
    public string? WebSearchProvider { get; init; }
    /// <summary>Host that receives the questions of web searches (shown in the privacy notice).</summary>
    public string? WebSearchHost { get; init; }
    /// <summary>The model to preselect for a new conversation: the user's last choice while it is active, else null (the default model).</summary>
    public string? PreferredModel { get; init; }
    /// <summary>"Think" for a new conversation: the user's last choice, else the administrator's default (<see cref="DefaultShowReasoning"/>).</summary>
    public bool PreferredShowReasoning { get; init; }
    /// <summary>Upper limits of the per-conversation options.</summary>
    public ChatUserLimits Limits { get; init; } = new();
    public bool ConversationMemoryAllowed { get; init; }
    public bool UserMemoryAllowed { get; init; }
    /// <summary>Default of "Think" (shown as reasoning) for new conversations.</summary>
    public bool DefaultShowReasoning { get; init; }
    /// <summary>
    /// Web search is not enabled but may be (the server configuration allows it): administrators see the disabled toggle with a link to the
    /// chat settings; other users see nothing.
    /// </summary>
    public bool WebSearchCanBeEnabled { get; init; }
    /// <summary>The read-only project tools (statistics, entities, files, excerpts) are available to answers with project search.</summary>
    public bool ProjectTools { get; init; }
    /// <summary>
    /// "Unload idle models to make room" is on (<see cref="ChatRuntimeSettings.UnloadIdleForRoom"/>): when it is off, a model that finds no room
    /// tells administrators that turning it on would let idle models make room.
    /// </summary>
    public bool UnloadIdleForRoom { get; init; }
}

/// <summary>Event types of the answer stream (also the SSE <c>event:</c> names).</summary>
public static class ChatStreamEventTypes
{
    public const string Started = "started";
    public const string Evidence = "evidence";
    /// <summary>Web search results (only when web search is on for the conversation).</summary>
    public const string Web = "web";
    /// <summary>A read-only project tool was called (<see cref="ChatStreamEvent.ProjectData"/>): before the answer or by the model itself.</summary>
    public const string Tool = "tool";
    /// <summary>The model is reasoning; <see cref="ChatStreamEvent.Text"/> carries the thinking text when the conversation shows it.</summary>
    public const string Reasoning = "reasoning";
    public const string Queued = "queued";
    /// <summary>The model is loaded for this question (it was not loaded and automatic loading is on).</summary>
    public const string Loading = "loading";
    /// <summary>
    /// The model's load moved (<see cref="ChatStreamEvent.LoadProgress"/>: phase, percent, estimated, elapsed and remaining time); sent a few
    /// times a second while it loads and once with the phase <c>ready</c>.
    /// </summary>
    public const string LoadProgress = "load-progress";
    public const string Generating = "generating";
    public const string Token = "token";
    /// <summary>
    /// The assistant asks for access to the user's projects (<see cref="ChatStreamEvent.Consent"/>, the stored request in
    /// <see cref="ChatStreamEvent.Message"/>): before the model runs (the model is not asked) or after an answer that says it cannot see them.
    /// </summary>
    public const string ConsentRequired = "consent-required";
    public const string Done = "done";
    public const string Error = "error";
}

/// <summary>Why a model is loaded for a question: energy saving unloaded it after <see cref="IdleMinutes"/> idle, or in a schedule's window.</summary>
/// <param name="Kind"><see cref="EnergyIdle"/> or <see cref="EnergySchedule"/>.</param>
public sealed record ChatLoadReason(string Kind, int? IdleMinutes = null, string? Schedule = null)
{
    public const string EnergyIdle = "energy-idle";
    public const string EnergySchedule = "energy-schedule";
}

/// <summary>
/// One event of an answer stream: started → (tool*) → evidence → (web) → (queued) → generating → (reasoning*) → (token | tool)* → (consent-required)
/// → done | error. An access request that replaces the answer: started → consent-required → done (its message is the request).
/// </summary>
public sealed record ChatStreamEvent
{
    public required string Type { get; init; }
    public Guid ConversationId { get; init; }
    /// <summary>Token text (<see cref="ChatStreamEventTypes.Token"/>).</summary>
    public string? Text { get; init; }
    public IReadOnlyList<ChatEvidence>? Evidence { get; init; }
    /// <summary>Web search results (<see cref="ChatStreamEventTypes.Web"/>).</summary>
    public IReadOnlyList<ChatWebSource>? WebSources { get; init; }
    /// <summary>The project data of a tool call (<see cref="ChatStreamEventTypes.Tool"/>).</summary>
    public ChatProjectData? ProjectData { get; init; }
    /// <summary>The question's place in the model's queue, 1 = next (<see cref="ChatStreamEventTypes.Queued"/>; sent again whenever it moves).</summary>
    public int? QueuePosition { get; init; }
    /// <summary>The model's parallel chats while the question waits (<see cref="ChatStreamEventTypes.Queued"/>; 1: one chat at a time).</summary>
    public int? ParallelChats { get; init; }
    /// <summary>The model has its own parallel-chats setting (else the default applies; <see cref="ChatStreamEventTypes.Queued"/>).</summary>
    public bool? OwnParallelChats { get; init; }
    /// <summary>The model has a free slot but the server's limit of generations is reached (<see cref="ChatStreamEventTypes.Queued"/>).</summary>
    public bool? ServerLimit { get; init; }
    /// <summary>Why the model is loaded for this question (<see cref="ChatStreamEventTypes.Loading"/>): energy saving had unloaded it.</summary>
    public ChatLoadReason? LoadReason { get; init; }
    /// <summary>How far the model's load is (<see cref="ChatStreamEventTypes.LoadProgress"/>).</summary>
    public Runtime.ModelLoadProgress? LoadProgress { get; init; }
    public string? Model { get; init; }
    public IReadOnlyList<string>? ProjectIds { get; init; }
    public IReadOnlyList<string>? Warnings { get; init; }
    /// <summary>The stored question (<see cref="ChatStreamEventTypes.Started"/>) or answer (<see cref="ChatStreamEventTypes.Done"/>).</summary>
    public ChatMessageView? Message { get; init; }
    public string? Error { get; init; }
    /// <summary>
    /// Machine-readable error code (busy, model-unavailable, model-not-loaded, model-no-room, model-load-failed, model-load-cancelled, model-ejected,
    /// disabled, timeout, failed).
    /// </summary>
    public string? Code { get; init; }
    /// <summary>Models the user can switch to when the chosen one cannot answer now (model-not-loaded, model-no-room, model-load-failed).</summary>
    public IReadOnlyList<Runtime.ChatModelAlternative>? Alternatives { get; init; }
    /// <summary>The access request (<see cref="ChatStreamEventTypes.ConsentRequired"/>): reason, projects that would be in scope and what would be read.</summary>
    public ChatConsent? Consent { get; init; }

    [JsonIgnore] public bool IsTerminal => Type is ChatStreamEventTypes.Done or ChatStreamEventTypes.Error;
}
