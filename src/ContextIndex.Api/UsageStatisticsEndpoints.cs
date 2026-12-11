// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

public sealed record UsageStatisticsEnabledRequest(bool Enabled);

public sealed record UsageStatisticsFeatureUsageRequest(bool Enabled);

/// <summary>
/// Anonymous usage statistics under <c>/api/v1/admin/usage-statistics</c>: status, the preview of the next report (the real pending JSON),
/// the last sent reports (exact payload and the receiver's answer),
/// on/off, "Include feature usage" on/off, "Share this plugin's usage statistics" per plugin, "send now" and deleting the local statistics. Interactive administrator sessions only, CSRF header for state changes; changes
/// are audited.
/// </summary>
public static class UsageStatisticsEndpoints
{
    public static IEndpointRouteBuilder MapUsageStatisticsAdministration(this IEndpointRouteBuilder app)
    {
        var usage = app.MapGroup("/api/v1/admin/usage-statistics").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api")
            .WithTags("Administration").WithProblemResponses();

        usage.MapGet("", async (HttpContext http, UsageStatisticsService service) => Results.Ok(await service.GetStatusAsync(http.RequestAborted)))
            .WithSummary("Usage statistics: on or off, the receiver, the pending and sent hourly buckets, the chain check and the last send.")
            .Produces<UsageStatisticsStatus>();

        usage.MapGet("/preview", async (HttpContext http, UsageStatisticsService service) =>
                Results.Text(await service.PreviewJsonAsync(http.RequestAborted), "application/json; charset=utf-8"))
            .WithSummary("The next report exactly as it would be sent: counters, classes and catalog ids only (no names, paths, queries or prompts).")
            .Produces<UsageReport>(StatusCodes.Status200OK, "application/json");

        usage.MapGet("/sent", async (HttpContext http, UsageStatisticsService service) => Results.Ok(await service.ListSentReportsAsync(http.RequestAborted)))
            .WithSummary("The last reports actually sent to the receiver (at most 10, newest first): time, report id, hours, size and the receiver's answer. Kept on this server only.")
            .Produces<IReadOnlyList<UsageSentReportSummary>>();

        usage.MapGet("/sent/last", async (HttpContext http, UsageStatisticsService service) =>
                await service.GetSentReportAsync(null, http.RequestAborted) is { } last ? Results.Ok(last) : NoSentReport())
            .WithSummary("The last report actually sent: the exact payload as it was transmitted, the time and the receiver's answer (accepted or rejected, with the HTTP status). 404 usage-statistics-not-sent before the first send.")
            .Produces<UsageSentReportDetail>().ProducesProblem(StatusCodes.Status404NotFound);

        usage.MapGet("/sent/{id:long}", async (HttpContext http, UsageStatisticsService service, long id) =>
                await service.GetSentReportAsync(id, http.RequestAborted) is { } report ? Results.Ok(report) : NoSentReport())
            .WithSummary("One of the last sent reports with its exact payload and the receiver's answer. 404 usage-statistics-not-sent when it is not in the history.")
            .Produces<UsageSentReportDetail>().ProducesProblem(StatusCodes.Status404NotFound);

        usage.MapPut("/enabled", async (HttpContext http, UsageStatisticsService service, UsageStatisticsEnabledRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return Results.Ok(await service.SetEnabledAsync(request.Enabled, scope.DisplayName, scope.UserId, UsageAuditChannels.Api, http.RequestAborted));
            })
            .Audited("usage-statistics.enabled", "usage statistics").WithSummary("Turn usage statistics on or off (audited). Off stops collecting and sending at once.")
            .Produces<UsageStatisticsStatus>();

        usage.MapPut("/feature-usage", async (HttpContext http, UsageStatisticsService service, UsageStatisticsFeatureUsageRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return Results.Ok(await service.SetFeatureUsageAsync(request.Enabled, scope.DisplayName, scope.UserId, UsageAuditChannels.Api, http.RequestAborted));
            })
            .Audited("usage-statistics.feature-usage-enabled", "usage statistics").WithSummary("Include feature usage in the reports or not (audited; on by default). Off discards the feature usage counts at once; the basic statistics continue.")
            .Produces<UsageStatisticsStatus>();

        usage.MapGet("/plugins", async (HttpContext http, PluginUsageSharingService service) =>
                Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Whether the usage statistics are on and, per plugin, the switch \"Share this plugin's usage statistics\": on follows the global setting (the default), off excludes the plugin's meters from the report. Also whether the plugin would be part of the next report.")
            .Produces<PluginUsageSharingOverview>();

        usage.MapPut("/plugins/{pluginId}", async (HttpContext http, PluginUsageSharingService service, string pluginId, SetPluginUsageSharingRequest request) =>
                Results.Ok(await service.SetAsync(await http.GetAccessScopeAsync(), pluginId, request, UsageAuditChannels.Api, http.RequestAborted)))
            .Audited("usage-statistics.plugin-usage-enabled", "usage statistics").WithSummary("Share this plugin's usage statistics or not (audited with the plugin id and the old and new value). Off excludes the plugin from the report at once and discards the counts it already made; on follows the global setting again. 404 for a plugin that is not installed.")
            .Produces<PluginUsageSharingEntry>().ProducesProblem(StatusCodes.Status404NotFound);

        usage.MapPost("/send", async (HttpContext http, UsageStatisticsService service) =>
            {
                var scope = await http.GetAccessScopeAsync();
                try
                {
                    return Results.Ok(await service.SendAsync(manual: true, scope.DisplayName, scope.UserId, UsageAuditChannels.Api, http.RequestAborted));
                }
                catch (UsageStatisticsUnavailableException ex)
                {
                    return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict, title: "Usage statistics cannot be sent",
                        extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
                }
            })
            .Audited("usage-statistics.sent", "usage statistics").WithSummary("Send the pending buckets now (audited). 409 with the code usage-statistics-disabled or usage-statistics-no-endpoint.")
            .Produces<UsageStatisticsStatus>();

        usage.MapDelete("/data", async (HttpContext http, UsageStatisticsService service) =>
            {
                var scope = await http.GetAccessScopeAsync();
                await service.DeleteLocalDataAsync(scope.DisplayName, scope.UserId, UsageAuditChannels.Api, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("usage-statistics.deleted", "usage statistics").WithSummary("Delete the local usage statistics (sent and unsent buckets) and start a new chain (audited).")
            .Produces(StatusCodes.Status204NoContent);
        return app;
    }

    private static IResult NoSentReport() => Results.Problem("No such report was sent (the history keeps the last 10 sends).", statusCode: StatusCodes.Status404NotFound,
        title: "Report not found", extensions: new Dictionary<string, object?> { ["code"] = "usage-statistics-not-sent" });
}
