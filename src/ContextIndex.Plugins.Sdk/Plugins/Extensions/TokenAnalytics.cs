// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Core.Plugins;

/// <summary>
/// Read access to the token analytics the free core collects (plugin API 1.6, extension point <c>savings-report</c>): one record per
/// search, MCP tool call, chat answer and context-returning API call, and daily rollups that stay after the raw records' retention. Every
/// record holds counts only: no query, no passage, no file name. The host hands the reader to the selected <see cref="ISavingsReportProvider"/>
/// (<see cref="ISavingsReportProvider.AttachTokenAnalytics"/>); every call is bounded (at most <see cref="TokenAnalyticsFilter.MaxLimit"/> rows,
/// at most <see cref="TokenAnalyticsFilter.MaxDays"/> days) and reads the whole installation, so a plugin shows it to administrators only.
/// </summary>
public interface ITokenAnalyticsReader
{
    /// <summary>Whether the collection is on, the retention of the raw records and since when data exist.</summary>
    Task<TokenAnalyticsInfo> GetInfoAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The raw records of the filter's period, oldest first, at most <see cref="TokenAnalyticsFilter.Limit"/> after
    /// <see cref="TokenAnalyticsFilter.AfterId"/> (page with the last <see cref="TokenUsageRecordView.Id"/>). Days older than the raw retention
    /// return nothing; use <see cref="ReadDailyAsync"/> for them.
    /// </summary>
    Task<IReadOnlyList<TokenUsageRecordView>> ReadRecordsAsync(TokenAnalyticsFilter filter, CancellationToken cancellationToken);

    /// <summary>
    /// The daily totals of the filter's period per day, channel, operation, project, user, client and counting method, oldest day first and
    /// within a day in a fixed order (rollups for the completed days, today's totals computed from the raw records), at most
    /// <see cref="TokenAnalyticsFilter.Limit"/> rows after <see cref="TokenAnalyticsFilter.AfterCursor"/>: page with the last row's
    /// <see cref="TokenUsageDailyView.Cursor"/> (plugin API 1.6). <see cref="TokenAnalyticsFilter.AfterId"/> is for records only.
    /// </summary>
    Task<IReadOnlyList<TokenUsageDailyView>> ReadDailyAsync(TokenAnalyticsFilter filter, CancellationToken cancellationToken);

    /// <summary>
    /// The display names of project ids, user ids, API key ids and OAuth client ids of the records, limited to what
    /// <see cref="TokenNameQuery.ViewerUserId"/> may see (plugin API 1.6): projects the viewer can read; for administrators every user, API
    /// key and OAuth client, for everyone else the own user name, the own API keys and the OAuth clients the viewer authorized. Ids that are
    /// unknown (deleted) or not visible are missing from the answer. Only names: never a key, a key prefix, a secret, an e-mail address or a
    /// redirect address. Without a viewer (null or an unknown or disabled user) nothing is resolved.
    /// </summary>
    Task<TokenAnalyticsNames> ResolveNamesAsync(TokenNameQuery query, CancellationToken cancellationToken) => Task.FromResult(TokenAnalyticsNames.Empty);
}

/// <summary>The ids whose display names a plugin needs (<see cref="ITokenAnalyticsReader.ResolveNamesAsync"/>; at most <see cref="MaxIds"/> of each kind).</summary>
/// <param name="ViewerUserId">The user the names are shown to (<see cref="UiRequest.UserId"/>): names are limited to what this user may see.</param>
public sealed record TokenNameQuery(string? ViewerUserId)
{
    /// <summary>The most ids of one kind per call (more are ignored).</summary>
    public const int MaxIds = 1000;

    public IReadOnlyCollection<string> ProjectIds { get; init; } = [];
    public IReadOnlyCollection<string> UserIds { get; init; } = [];

    /// <summary>The ids of API keys (<see cref="TokenUsageRecordView.ClientId"/> of <see cref="TokenClientKinds.ApiKey"/> records).</summary>
    public IReadOnlyCollection<string> ApiKeyIds { get; init; } = [];

    /// <summary>The OAuth client ids (<see cref="TokenUsageRecordView.ClientId"/> of <see cref="TokenClientKinds.OAuth"/> records).</summary>
    public IReadOnlyCollection<string> OAuthClientIds { get; init; } = [];
}

/// <summary>Display names by id (plain text; only the ids the viewer may see are present).</summary>
public sealed record TokenAnalyticsNames(IReadOnlyDictionary<string, string> Projects, IReadOnlyDictionary<string, string> Users,
    IReadOnlyDictionary<string, string> ApiKeys, IReadOnlyDictionary<string, string> OAuthClients)
{
    public static TokenAnalyticsNames Empty { get; } = new(new Dictionary<string, string>(), new Dictionary<string, string>(), new Dictionary<string, string>(),
        new Dictionary<string, string>());
}

/// <summary>A period (UTC days, both inclusive) and optional filters of the token analytics.</summary>
/// <param name="ClientKind">One of <see cref="TokenClientKinds"/>.</param>
/// <param name="ClientId">The API key id, OAuth client id or MCP client name (with <paramref name="ClientKind"/>).</param>
/// <param name="Channel">ui, api, mcp or chat.</param>
/// <param name="AfterId">Records only: the last id of the previous page (0 for the first page).</param>
public sealed record TokenAnalyticsFilter(DateOnly From, DateOnly To, string? ProjectId = null, string? UserId = null, string? ClientKind = null,
    string? ClientId = null, string? Channel = null, long AfterId = 0, int Limit = 1000)
{
    /// <summary>
    /// Daily totals only (plugin API 1.6): the <see cref="TokenUsageDailyView.Cursor"/> of the last row of the previous page (null for the
    /// first page). An invalid cursor is refused with an <see cref="ArgumentException"/>.
    /// </summary>
    public string? AfterCursor { get; init; }

    /// <summary>The longest period of one call.</summary>
    public const int MaxDays = 3660;

    /// <summary>The most rows of one call.</summary>
    public const int MaxLimit = 5000;
}

/// <summary>What the core collects and keeps.</summary>
/// <param name="Enabled">The administrator's setting (on by default).</param>
/// <param name="RawRetentionDays">How long raw records are kept; rollups are kept until deleted.</param>
/// <param name="OldestRecord">The oldest raw record still kept, or null.</param>
/// <param name="OldestDay">The oldest day with data (rollups included), or null: the history reaches back to it.</param>
/// <param name="RolledUpThrough">The last day whose rollup is complete, or null.</param>
/// <param name="EstimationVersion">The version of <see cref="TokenEstimationMethods.WholeFiles"/> new records use.</param>
public sealed record TokenAnalyticsInfo(bool Enabled, int RawRetentionDays, DateTimeOffset? OldestRecord, DateOnly? OldestDay, DateOnly? RolledUpThrough,
    int EstimationVersion);

/// <summary>One measured request (counts only).</summary>
/// <param name="Channel">ui, api, mcp or chat.</param>
/// <param name="Operation">The search mode (<c>search-hybrid</c>), the MCP tool name, <c>answer</c> for chat answers or the API route template.</param>
/// <param name="ProjectId">The project, or null for several.</param>
/// <param name="UserId">The caller's local user id, or null (anonymous, local CLI).</param>
/// <param name="ClientKind">One of <see cref="TokenClientKinds"/>.</param>
/// <param name="ClientId">The API key id, OAuth client id or MCP client name; null for the UI and chat.</param>
/// <param name="ClientName">The MCP client's self-reported name (untrusted label, printable ASCII, at most 64 characters), or null.</param>
/// <param name="ReturnedTokens">Tokens of the context returned (retrieved passages, tool result text).</param>
/// <param name="NaiveTokens">Estimated tokens a client would have read without the index (see <paramref name="EstimationMethod"/>), or null.</param>
/// <param name="EstimationMethod">One of <see cref="TokenEstimationMethods"/>.</param>
/// <param name="EstimationVersion">The version of the estimation method (changes when the method changes).</param>
/// <param name="CountingMethod">One of <see cref="TokenCountingMethods"/>: how <paramref name="ReturnedTokens"/> were counted.</param>
public sealed record TokenUsageRecordView(long Id, DateTimeOffset Timestamp, string Channel, string Operation, string? ProjectId, string? UserId, string ClientKind,
    string? ClientId, string? ClientName, long ReturnedTokens, long? NaiveTokens, string EstimationMethod, int EstimationVersion, string CountingMethod, int ResultCount,
    int DurationMs)
{
    /// <summary>The part of <see cref="NaiveTokens"/> counted by a tokenizer while indexing (the rest is size in bytes / 4).</summary>
    public long NaiveCountedTokens { get; init; }

    /// <summary>
    /// How <see cref="NaiveTokens"/> were counted: <see cref="TokenCountingMethods.Tokenizer"/>, <see cref="TokenCountingMethods.Chars4"/> or
    /// <see cref="TokenCountingMethods.Mixed"/>; null without a naive number.
    /// </summary>
    public string? BaselineCountingMethod => NaiveTokens is { } naive ? TokenCountingMethods.Baseline(naive, NaiveCountedTokens) : null;
}

/// <summary>The totals of one day and combination (a rollup row, or today's totals from the raw records).</summary>
/// <param name="NaiveTokens">The sum of the naive estimates of the calls that have one (<paramref name="NaiveCalls"/>).</param>
/// <param name="NaiveReturnedTokens">The returned tokens of those same calls (to compare like with like).</param>
public sealed record TokenUsageDailyView(DateOnly Day, string Channel, string Operation, string? ProjectId, string? UserId, string ClientKind, string? ClientId,
    string? ClientName, string CountingMethod, long Calls, long ReturnedTokens, long NaiveTokens, long NaiveCalls, long NaiveReturnedTokens, long Results, long DurationMs)
{
    /// <summary>
    /// The row's position (plugin API 1.6): pass the last row's cursor as <see cref="TokenAnalyticsFilter.AfterCursor"/> for the next page.
    /// Opaque; it stays valid when the day is rolled up between two pages.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Cursor { get; init; }

    /// <summary>The part of <see cref="NaiveTokens"/> counted by a tokenizer while indexing (the rest is size in bytes / 4).</summary>
    public long NaiveCountedTokens { get; init; }
}

/// <summary>How the tokens of a record were counted.</summary>
public static class TokenCountingMethods
{
    /// <summary>An estimate: characters / 4 (no tokenizer of the client's model is available locally).</summary>
    public const string Chars4 = "chars4";

    /// <summary>Counted by the tokenizer of the model that received the context (chat answers: the prompt tokens the chat model reported).</summary>
    public const string Model = "model";

    /// <summary>
    /// Baseline only: counted while indexing by the tokenizer of the embedding model, on the chunk texts of the documents. Never the method of
    /// returned tokens, therefore not in <see cref="All"/>.
    /// </summary>
    public const string Tokenizer = "tokenizer";

    /// <summary>Baseline only: some documents were counted by the tokenizer, the others estimated from their size.</summary>
    public const string Mixed = "mixed";

    public static IReadOnlyList<string> All { get; } = [Chars4, Model];

    /// <summary>The method of a naive number of which <paramref name="counted"/> tokens were counted by the tokenizer.</summary>
    public static string Baseline(long naive, long counted) => counted <= 0 ? Chars4 : counted >= naive ? Tokenizer : Mixed;

    /// <summary>True when the count is an actual tokenizer count rather than an estimate.</summary>
    public static bool IsActual(string method) => method == Model;
}

/// <summary>How the tokens a client would have read without the index were estimated.</summary>
public static class TokenEstimationMethods
{
    /// <summary>
    /// Conservative: the whole documents the returned passages come from (each distinct document once, its size in bytes / 4). A client
    /// without the index would at least have opened those files; searching for them (directory listings, wrong files) is not counted.
    /// </summary>
    public const string WholeFiles = "whole-files";

    /// <summary>No estimate is possible for the call (MCP graph tools, chat answers, API reads).</summary>
    public const string None = "none";

    /// <summary>
    /// The version of <see cref="WholeFiles"/> (1: document size in bytes / 4; 2: the tokens the embedding model's tokenizer counted while
    /// indexing, size in bytes / 4 for documents without a count; each distinct document of the results once).
    /// </summary>
    public const int WholeFilesVersion = 2;

    public static IReadOnlyList<string> All { get; } = [WholeFiles, None];
}

/// <summary>Who made a measured call (<see cref="TokenUsageRecordView.ClientKind"/>).</summary>
public static class TokenClientKinds
{
    /// <summary>An API key (<see cref="TokenUsageRecordView.ClientId"/>: its id).</summary>
    public const string ApiKey = "api-key";
    /// <summary>An OAuth client with a delegated token (id: the OAuth client id).</summary>
    public const string OAuth = "oauth";
    /// <summary>An MCP client without its own credential, such as the local stdio server (id: its name).</summary>
    public const string McpClient = "mcp-client";
    /// <summary>The web UI (a sign-in session).</summary>
    public const string Ui = "ui";
    /// <summary>The AI chat (answers in the UI).</summary>
    public const string Chat = "chat";
    /// <summary>A browser session calling the HTTP API.</summary>
    public const string Session = "session";
    /// <summary>A local caller without a user (the CLI in local mode).</summary>
    public const string Local = "local";
    /// <summary>Not signed in.</summary>
    public const string Anonymous = "anonymous";

    public static IReadOnlyList<string> All { get; } = [ApiKey, OAuth, McpClient, Ui, Chat, Session, Local, Anonymous];
}
