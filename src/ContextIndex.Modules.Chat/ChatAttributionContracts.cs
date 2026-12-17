// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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
    /// <summary>Supported by project data that a read-only tool looked up in the index (<c>[D1]</c>: statistics, entity counts, file lists, excerpts).</summary>
    public const string Data = "data";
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

/// <summary>The read-only project tools (names as offered to models that call them themselves).</summary>
public static class ChatTools
{
    public const string ListProjects = "list_projects";
    public const string ProjectStatistics = "get_project_statistics";
    public const string FindEntities = "find_entities";
    public const string FindFiles = "find_files";
    public const string ReadFile = "read_file";
    /// <summary>Sub-projects, solutions/workspaces, their dependencies, entry points, tests and the folder tree of a project.</summary>
    public const string ProjectStructure = "get_project_structure";
    /// <summary>The release notes of the installed ContextIndex build (no project is read; attributed as "Release notes").</summary>
    public const string ReleaseNotes = "get_release_notes";
    /// <summary>ContextIndex's own documentation, for questions about ContextIndex and its dashboard (attributed as "Documentation").</summary>
    public const string Documentation = "search_documentation";

    public static readonly IReadOnlyList<string> All = [ListProjects, ProjectStatistics, FindEntities, FindFiles, ReadFile, ProjectStructure];
}

/// <summary>Why a tool was called.</summary>
public static class ChatToolTriggers
{
    /// <summary>Always given with project search: the projects in scope (not shown as a tool call).</summary>
    public const string Context = "context";
    /// <summary>The question asked for project data ("how many classes ..."): looked up before the model answered.</summary>
    public const string Question = "question";
    /// <summary>The model called the tool itself (function calling).</summary>
    public const string Model = "model";
}

/// <summary>
/// Project data that a read-only tool looked up in the index of an authorized project and gave to the model as <c>D1</c>, <c>D2</c>, ...
/// (untrusted data like every other source). Shown as a tool call ("Looked up statistics for Shop") and attributed as "Project data".
/// </summary>
public sealed record ChatProjectData
{
    public required string Id { get; init; }
    /// <summary><see cref="ChatTools"/>.</summary>
    public required string Tool { get; init; }
    /// <summary><see cref="ChatToolTriggers"/>.</summary>
    public string Trigger { get; init; } = ChatToolTriggers.Question;
    /// <summary>The project the data is about (null: several projects, e.g. the projects in scope).</summary>
    public string? ProjectId { get; init; }
    public string? ProjectName { get; init; }
    /// <summary>Every project the data mentions (the data is hidden once the owner can no longer read one of them).</summary>
    public IReadOnlyList<string> ProjectIds { get; init; } = [];
    /// <summary>The tool's arguments as JSON (for the tooltip; validated, never trusted).</summary>
    public string? Arguments { get; init; }
    /// <summary>Short subject of the call: an entity kind, a file pattern or a path.</summary>
    public string? Subject { get; init; }
    /// <summary>The text given to the model (secrets redacted, shortened to the tool budget).</summary>
    public required string Text { get; init; }
    /// <summary>Items found (projects, entities, files; 0 for statistics).</summary>
    public int ResultCount { get; init; }
    /// <summary>The call failed or was refused (unknown project, path outside the source folders, ...): the reason, also given to the model.</summary>
    public string? Error { get; init; }
    public int DurationMs { get; init; }
    public int EstimatedTokens { get; init; }
    public bool Truncated { get; init; }
    public bool Redacted { get; init; }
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
    /// <summary>The paragraph is based on project data of the read-only tools (cited, or numbers taken from it).</summary>
    public bool ProjectData { get; init; }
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
    /// <summary>Project data of the read-only tools supports at least one paragraph.</summary>
    public bool ProjectData { get; init; }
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
