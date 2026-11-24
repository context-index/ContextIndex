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
/// on/off, "Include feature usage" on/off, "send now" and deleting the local statistics. Interactive administrator sessions only, CSRF header for state changes; changes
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
}
