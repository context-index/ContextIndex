// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Infrastructure.TokenAnalytics;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

/// <summary>
/// The token analytics of the free core under <c>/api/v1/admin/token-analytics</c> (administrators): the summary of a period, the CSV and JSON
/// export of the raw records or the daily totals, and the deletion of a period. The records hold counts only (no query, passage or file name);
/// exports and deletions are audited.
/// </summary>
public static class TokenAnalyticsEndpoints
{
    public static IEndpointRouteBuilder MapTokenAnalyticsApi(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin/token-analytics").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api")
            .WithTags("Administration").WithProblemResponses();

        admin.MapGet("/summary", async (HttpContext http, TokenAnalyticsService service, [FromQuery] string? range, [FromQuery] string? from, [FromQuery] string? to,
                    [FromQuery] string? projectId, [FromQuery] string? userId, [FromQuery] string? clientKind, [FromQuery] string? clientId, [FromQuery] string? channel) =>
                Results.Ok(await service.SummaryAsync(await http.GetAccessScopeAsync(), Query(range, from, to, projectId, userId, clientKind, clientId, channel), "api",
                    http.RequestAborted)))
            .WithSummary("The token analytics of a period: calls, tokens returned, the estimated tokens without the index and the tokens saved, per day and channel.")
            .WithDescription("range is 7d, 30d (default), 90d, 365d or all; or give from and to (yyyy-MM-dd, UTC days, both inclusive). Filters: projectId, userId, " +
                             "clientKind (api-key, oauth, mcp-client, ui, chat, session, local, anonymous), clientId (API key id, OAuth client id or MCP client name), " +
                             "channel (ui, api, mcp, chat). Counts only: no query, passage or file name is stored.")
            .Produces<TokenAnalyticsSummary>();

        admin.MapGet("/export", async (HttpContext http, TokenAnalyticsService service, [FromQuery] string? kind, [FromQuery] string? format, [FromQuery] string? range,
                    [FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? projectId, [FromQuery] string? userId, [FromQuery] string? clientKind,
                    [FromQuery] string? clientId, [FromQuery] string? channel) =>
                {
                    var export = await service.ExportAsync(await http.GetAccessScopeAsync(), Query(range, from, to, projectId, userId, clientKind, clientId, channel),
                        kind ?? TokenAnalyticsExports.Records, format ?? TokenAnalyticsExports.Csv, http.RequestAborted);
                    return Results.File(System.Text.Encoding.UTF8.GetBytes(export.Content), export.ContentType + "; charset=utf-8", export.FileName);
                })
            .Audited("token-analytics.exported")
            .WithSummary("Export the raw records (kind=records, default) or the daily totals (kind=daily) of a period as CSV (default) or JSON.")
            .WithDescription($"At most {TokenAnalyticsExports.MaxRows} rows. Same period and filters as the summary. Audited (token-analytics.exported).")
            .Produces<string>(StatusCodes.Status200OK, "text/csv", "application/json");

        admin.MapDelete("", async (HttpContext http, TokenAnalyticsService service, [FromQuery] string? from, [FromQuery] string? to) =>
                Results.Ok(await service.DeleteAsync(await http.GetAccessScopeAsync(), Day(from, "from"), Day(to, "to"), http.RequestAborted)))
            .Audited("token-analytics.deleted")
            .WithSummary("Delete the raw records and the daily totals of a period (from and to, yyyy-MM-dd, both inclusive), or everything without a period.")
            .WithDescription("Audited (token-analytics.deleted) with the number of records and daily rows removed.")
            .Produces<TokenAnalyticsDeletion>();

        // Every signed-in user: the own usage (the same summary, always limited to the caller).
        var mine = app.MapGroup("/api/v1/account/usage").RequireAuthorization().AddEndpointFilter<DomainExceptionFilter>().RequireRateLimiting("api")
            .WithTags("Account").WithProblemResponses();
        mine.MapGet("/tokens", async (HttpContext http, TokenAnalyticsService service, [FromQuery] string? range, [FromQuery] string? from,
                    [FromQuery] string? to, [FromQuery] string? projectId) =>
                Results.Ok(await service.SummaryAsync(await http.GetAccessScopeAsync(),
                    Query(range, from, to, projectId, null, null, null, null) with { OwnOnly = true }, "api", http.RequestAborted)))
            .WithSummary("Your own token usage of a period: calls, tokens returned, the estimated tokens without the index and the tokens saved, per day and channel.")
            .WithDescription("range is 7d, 30d (default), 90d, 365d or all; or give from and to (yyyy-MM-dd, UTC days, both inclusive); projectId limits it to one project. " +
                             "Only your own calls are counted. Counts only: no query, passage or file name is stored.")
            .Produces<TokenAnalyticsSummary>();
        return app;
    }

    private static TokenAnalyticsQuery Query(string? range, string? from, string? to, string? projectId, string? userId, string? clientKind, string? clientId,
        string? channel) => new()
    {
        Range = range, From = Day(from, "from"), To = Day(to, "to"), ProjectId = projectId, UserId = userId, ClientKind = clientKind, ClientId = clientId,
        Channel = channel,
    };

    private static DateOnly? Day(string? value, string name)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : throw new ArgumentException($"{name} must be a date (yyyy-MM-dd).", name);
    }
}
