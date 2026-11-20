using System.Text.Json.Serialization;

namespace ContextIndex.Modules.Chat;

/// <summary>Per-conversation overrides of the generation settings (null = the administrator's defaults).</summary>
public sealed record ChatGenerationOptions
{
    /// <summary>0 - 2.</summary>
    public double? Temperature { get; init; }
    /// <summary>Upper limit of the answer length in tokens.</summary>
    public int? MaxOutputTokens { get; init; }
    /// <summary>Tokens of retrieved evidence that may be put into the prompt.</summary>
    public int? ContextBudgetTokens { get; init; }
    /// <summary>Evidence passages retrieved per question.</summary>
    public int? MaxEvidence { get; init; }
}

/// <summary>A retrieved passage that was given to the model, identified as <c>S1</c>, <c>S2</c>, ... in the prompt and the answer.</summary>
public sealed record ChatEvidence
{
    public required string Id { get; init; }
    public required string ProjectId { get; init; }
    public string? ProjectName { get; init; }
    public required long DocumentId { get; init; }
    public long ChunkId { get; init; }
    public required string Source { get; init; }
    public required string Path { get; init; }
    public string? Title { get; init; }
    public string? HeadingPath { get; init; }
    public int StartLine { get; init; }
    public int EndLine { get; init; }
    /// <summary>The text given to the model (after secret redaction, possibly shortened to the context budget).</summary>
    public required string Text { get; init; }
    /// <summary>keyword | semantic | hybrid | relationship (expanded from a related entity).</summary>
    public required string MatchedBy { get; init; }
    public double Score { get; init; }
    public string? Branch { get; init; }
    public string? Commit { get; init; }
    public bool Uncommitted { get; init; }
    /// <summary>For relationship expansion: the entity and relation that led to the passage.</summary>
    public string? Reason { get; init; }
    public int EstimatedTokens { get; init; }
    public bool Truncated { get; init; }
    /// <summary>Secret-like values were replaced before the passage was given to the model.</summary>
    public bool Redacted { get; init; }

    /// <summary><c>project/source/path:start-end</c>.</summary>
    public string Citation => $"{ProjectId}/{Source}/{Path}:{StartLine}-{EndLine}";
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
    public int PromptTokens { get; init; }
    public int CompletionTokens { get; init; }
    public int DurationMs { get; init; }
    public int FirstTokenMs { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    /// <summary>Some evidence of this message came from projects the user can no longer read; it is hidden.</summary>
    public bool EvidenceHidden { get; init; }

    /// <summary>Generated tokens per second (0 when unknown).</summary>
    public double TokensPerSecond => CompletionTokens > 0 && DurationMs - FirstTokenMs > 0 ? CompletionTokens * 1000.0 / Math.Max(1, DurationMs - FirstTokenMs) : 0;
}

public sealed record ChatConversationSummary(Guid Id, string Title, string? Model, string ScopeMode, IReadOnlyList<string> ProjectIds,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int MessageCount);

public sealed record ChatConversationDetails
{
    public required ChatConversationSummary Conversation { get; init; }
    public ChatGenerationOptions Options { get; init; } = new();
    public IReadOnlyList<ChatMessageView> Messages { get; init; } = [];
}

public sealed record CreateConversationRequest
{
    public string? Title { get; init; }
    public string? Model { get; init; }
    public string ScopeMode { get; init; } = Conversations.ChatScopeModes.All;
    public IReadOnlyList<string>? ProjectIds { get; init; }
    public ChatGenerationOptions? Options { get; init; }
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
}

public sealed record AskRequest
{
    public required string Question { get; init; }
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
}

/// <summary>Event types of the answer stream (also the SSE <c>event:</c> names).</summary>
public static class ChatStreamEventTypes
{
    public const string Started = "started";
    public const string Evidence = "evidence";
    public const string Queued = "queued";
    public const string Generating = "generating";
    public const string Token = "token";
    public const string Done = "done";
    public const string Error = "error";
}

/// <summary>One event of an answer stream: started → evidence → (queued) → generating → token* → done | error.</summary>
public sealed record ChatStreamEvent
{
    public required string Type { get; init; }
    public Guid ConversationId { get; init; }
    /// <summary>Token text (<see cref="ChatStreamEventTypes.Token"/>).</summary>
    public string? Text { get; init; }
    public IReadOnlyList<ChatEvidence>? Evidence { get; init; }
    /// <summary>Requests ahead in the queue (<see cref="ChatStreamEventTypes.Queued"/>).</summary>
    public int? QueuePosition { get; init; }
    public string? Model { get; init; }
    public IReadOnlyList<string>? ProjectIds { get; init; }
    public IReadOnlyList<string>? Warnings { get; init; }
    /// <summary>The stored question (<see cref="ChatStreamEventTypes.Started"/>) or answer (<see cref="ChatStreamEventTypes.Done"/>).</summary>
    public ChatMessageView? Message { get; init; }
    public string? Error { get; init; }
    /// <summary>Machine-readable error code (busy, model-unavailable, disabled, timeout, failed).</summary>
    public string? Code { get; init; }

    [JsonIgnore] public bool IsTerminal => Type is ChatStreamEventTypes.Done or ChatStreamEventTypes.Error;
}
