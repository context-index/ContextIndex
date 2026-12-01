// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Cli.Framework;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// The token analytics of the free core over the HTTP API (<c>token-analytics ...</c>, administrators; <c>account token-usage</c>, every user's
/// own usage): the summary of a period, the CSV or JSON export of the raw records or the daily totals, and the deletion of a period. The records
/// hold counts only (no query, passage or file name); exports and deletions are audited by the server.
/// </summary>
public static class TokenAnalyticsCommands
{
    private static readonly CliOption[] Period =
    [
        CliOption.Text("range", "range", "7d, 30d (default), 90d, 365d or all (since the oldest day with data)."),
        CliOption.Text("from", "day", "First UTC day (yyyy-MM-dd, inclusive), together with --to."),
        CliOption.Text("to", "day", "Last UTC day (yyyy-MM-dd, inclusive), together with --from."),
        CliOption.Text("project", "id", "Only the calls about this project."),
    ];

    private static readonly CliOption[] Filters =
    [
        .. Period,
        CliOption.Text("user", "id", "Only the calls of this user."),
        CliOption.Text("client-kind", "kind", "Only this kind of client: api-key, oauth, mcp-client, ui, chat, session, local or anonymous."),
        CliOption.Text("client", "id", "Only this client: the API key id, the OAuth client id or the MCP client name."),
        CliOption.Text("channel", "channel", "Only this channel: ui, api, mcp or chat."),
    ];

    public static IEnumerable<CliCommand> All()
    {
        yield return Api.Get("token-analytics summary", "",
            "The token analytics of a period: calls, tokens returned, the estimated tokens without the index and the tokens saved, per day and channel.",
            "GET /api/v1/admin/token-analytics/summary", c => FilterQuery(c, "api/v1/admin/token-analytics/summary"), null, Filters);
        yield return new("token-analytics export", "", "Export the raw records or the daily totals of a period as CSV or JSON (audited).", CliModes.Remote,
            [
                CliOption.Text("kind", "kind", "records (default: one row per call) or daily (the daily totals)."),
                CliOption.Text("format", "format", "csv (default) or json."),
                .. Filters, Api.Output,
            ],
            "GET /api/v1/admin/token-analytics/export", ["token-analytics.exported"],
            c => Api.DownloadAsync(c, FilterQuery(c, "api/v1/admin/token-analytics/export", ("kind", c.Value("kind")), ("format", c.Value("format"))),
                $"contextindex-token-{c.Value("kind") ?? "records"}.{c.Value("format") ?? "csv"}"));
        yield return Api.Send("token-analytics delete", "", "Delete the raw records and the daily totals of a period (--from and --to), or everything (--all).",
            "DELETE /api/v1/admin/token-analytics", ["token-analytics.deleted"], DeletePath, null,
            [
                CliOption.Text("from", "day", "First UTC day to delete (yyyy-MM-dd, inclusive)."),
                CliOption.Text("to", "day", "Last UTC day to delete (yyyy-MM-dd, inclusive)."),
                CliOption.Flag("all", "Delete everything that was collected."),
            ],
            c => c.Has("all") ? "Delete all token analytics (raw records and daily totals)?" : $"Delete the token analytics from {c.Value("from")} to {c.Value("to")}?");
        yield return Api.Get("account token-usage", "",
            "Your own token usage of a period: calls, tokens returned, the estimated tokens without the index and the tokens saved (the My usage page).",
            "GET /api/v1/account/usage/tokens", c => FilterQuery(c, "api/v1/account/usage/tokens"), null, Period);
    }

    private static string FilterQuery(CliContext c, string path, params (string Name, object? Value)[] extra) =>
        RemoteApi.Query(path, [.. extra, ("range", c.Value("range")), ("from", c.Value("from")), ("to", c.Value("to")), ("projectId", c.Value("project")),
            ("userId", c.Value("user")), ("clientKind", c.Value("client-kind")), ("clientId", c.Value("client")), ("channel", c.Value("channel"))]);

    private static string DeletePath(CliContext c)
    {
        var from = c.Value("from");
        var to = c.Value("to");
        if (c.Has("all"))
        {
            if (from is not null || to is not null) throw new CliException("Give either --all or --from and --to, not both.");
            return "api/v1/admin/token-analytics";
        }
        if (from is null || to is null) throw new CliException("Give --from and --to (yyyy-MM-dd), or --all to delete everything.");
        return RemoteApi.Query("api/v1/admin/token-analytics", ("from", from), ("to", to));
    }
}
