namespace ContextIndex.Modules.Chat;

/// <summary>Where (a paragraph of) an answer comes from.</summary>
public static class ChatOrigins
{
    /// <summary>Supported by passages of indexed projects (<c>[P1]</c>).</summary>
    public const string Project = "project";
    /// <summary>Supported by web search results (<c>[W1]</c>).</summary>
    public const string Web = "web";
    /// <summary>Supported by the memory notes the user saved (<c>[M1]</c> conversation, <c>[M2]</c> all conversations).</summary>
    public const string Memory = "memory";
    /// <summary>No valid source: the model's own knowledge, not verified.</summary>
    public const string Model = "model";
    /// <summary>Supported by more than one kind of source (paragraph: e.g. project and web; answer: paragraphs of different origins).</summary>
    public const string Mixed = "mixed";
    /// <summary>Structure without content of its own (headings, rules): no origin is shown.</summary>
    public const string None = "none";
}

/// <summary>A web search result that was given to the model as <c>W1</c>, <c>W2</c>, ...</summary>
public sealed record ChatWebSource
{
    public required string Id { get; init; }
    public required string Url { get; init; }
    /// <summary>Host name without <c>www.</c> (shown as the origin of web paragraphs).</summary>
    public required string Domain { get; init; }
    public string? Title { get; init; }
    /// <summary>The search engine's snippet.</summary>
    public string? Snippet { get; init; }
    /// <summary>The text given to the model: extracted page text (or the snippet when the page was not fetched), redacted and shortened.</summary>
    public required string Text { get; init; }
    /// <summary>The page itself was fetched (false: only the search snippet was used).</summary>
    public bool Fetched { get; init; }
    /// <summary>Why the page was not fetched (blocked address, content type, size, timeout, ...).</summary>
    public string? FetchError { get; init; }
    /// <summary>The search provider that returned the result (searxng, brave, ...).</summary>
    public string? Provider { get; init; }
    public int EstimatedTokens { get; init; }
    public bool Truncated { get; init; }
    public bool Redacted { get; init; }
    public DateTimeOffset RetrievedAt { get; init; }
}

/// <summary>Scopes of memory notes.</summary>
public static class ChatMemoryScopes
{
    /// <summary>The memory of one conversation (<c>M1</c>).</summary>
    public const string Conversation = "conversation";
    /// <summary>The user's memory for all conversations (<c>M2</c>, off by default).</summary>
    public const string User = "user";
}

/// <summary>Memory notes that were given to the model as <c>M1</c> (conversation) or <c>M2</c> (all conversations of the user).</summary>
public sealed record ChatMemorySource
{
    public required string Id { get; init; }
    /// <summary><see cref="ChatMemoryScopes"/>.</summary>
    public required string Scope { get; init; }
    public required string Text { get; init; }
    public int EstimatedTokens { get; init; }
    public bool Truncated { get; init; }
}

/// <summary>A project that supports (part of) an answer.</summary>
public sealed record ChatOriginProject(string Id, string Name);

/// <summary>The origin of one paragraph (Markdown block) of an answer.</summary>
public sealed record ChatParagraphAttribution
{
    public int Index { get; init; }
    /// <summary>Character offset of the paragraph in the answer text.</summary>
    public int Start { get; init; }
    public int Length { get; init; }
    /// <summary>text | list | code | table | quote | heading.</summary>
    public required string Kind { get; init; }
    /// <summary><see cref="ChatOrigins"/>.</summary>
    public required string Origin { get; init; }
    /// <summary>Valid source ids cited in the paragraph (P1, W2, ...).</summary>
    public IReadOnlyList<string> Citations { get; init; } = [];
    /// <summary>Cited ids that were not among the retrieved sources (shown as unverified).</summary>
    public IReadOnlyList<string> InvalidCitations { get; init; } = [];
    /// <summary>Ids of the projects of the cited passages.</summary>
    public IReadOnlyList<string> Projects { get; init; } = [];
    /// <summary>Domains of the cited web results.</summary>
    public IReadOnlyList<string> Domains { get; init; } = [];
    /// <summary>The paragraph cites memory notes.</summary>
    public bool Memory { get; init; }
    /// <summary>The paragraph has no citation of its own and takes the origin of the paragraph it introduces or that introduces it.</summary>
    public bool Inherited { get; init; }
}

/// <summary>Source attribution of an answer: per paragraph and summarized.</summary>
public sealed record ChatAttribution
{
    /// <summary>Overall origin (<see cref="ChatOrigins"/>; mixed when paragraphs have different origins).</summary>
    public required string Origin { get; init; }
    public IReadOnlyList<ChatParagraphAttribution> Paragraphs { get; init; } = [];
    /// <summary>Projects whose passages are cited, in order of first citation.</summary>
    public IReadOnlyList<ChatOriginProject> Projects { get; init; } = [];
    /// <summary>Web domains that are cited, in order of first citation.</summary>
    public IReadOnlyList<string> Domains { get; init; } = [];
    /// <summary>Memory notes are cited.</summary>
    public bool Memory { get; init; }
    /// <summary>At least one paragraph is based on the model's own knowledge only.</summary>
    public bool ModelKnowledge { get; init; }
    /// <summary>Project search was on for this answer.</summary>
    public bool ProjectSearch { get; init; }
    /// <summary>Web search was on for this answer.</summary>
    public bool WebSearch { get; init; }
    /// <summary>Project search was on but found nothing relevant: the answer comes from the model (and the web, if on).</summary>
    public bool NoProjectEvidence { get; init; }
    /// <summary>Web search was on but returned nothing usable.</summary>
    public bool NoWebResults { get; init; }
}

/// <summary>A memory document (Markdown) of a conversation or of the user.</summary>
public sealed record ChatMemoryView
{
    /// <summary><see cref="ChatMemoryScopes"/>.</summary>
    public required string Scope { get; init; }
    /// <summary>The notes are given to the model.</summary>
    public bool Enabled { get; init; }
    public string Memory { get; init; } = "";
    public DateTimeOffset? UpdatedAt { get; init; }
    /// <summary>An administrator allows this kind of memory.</summary>
    public bool Allowed { get; init; }
    /// <summary>Secret-like values were replaced when the memory was saved (only in the response of a save).</summary>
    public bool Redacted { get; init; }
    public int MaxLength { get; init; } = ChatMemoryLimits.MaxLength;
}

/// <summary>Changes of a memory document (null = unchanged; an empty memory clears it).</summary>
public sealed record UpdateMemoryRequest
{
    public bool? Enabled { get; init; }
    public string? Memory { get; init; }
}

public static class ChatMemoryLimits
{
    /// <summary>Characters of a memory document.</summary>
    public const int MaxLength = 20_000;
}
