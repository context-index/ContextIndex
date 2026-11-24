using ContextIndex.Infrastructure.Updates;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

public sealed record UpdateDownloadRequest(string Version);

/// <summary>
/// Update administration under <c>/api/v1/admin/updates</c>: status (cached, no network), settings, "check now", and the verified
/// download of the release archive for this platform. Interactive administrator sessions only (API keys and OAuth tokens never; the
/// administrator role is re-checked per request), CSRF header for state changes. Nothing here installs software.
/// </summary>
public static class UpdateEndpoints
{
    public static IEndpointRouteBuilder MapUpdateAdministration(this IEndpointRouteBuilder app)
    {
        var updates = app.MapGroup("/api/v1/admin/updates").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api")
            .WithTags("Administration").WithProblemResponses();

        updates.MapGet("", async (HttpContext http, UpdateService service) => Results.Ok(await service.GetStatusAsync(http.RequestAborted)))
            .WithSummary("Installed version, update settings and the result of the last check (no outbound request).")
            .Produces<UpdateStatus>();

        updates.MapPut("/settings", async (HttpContext http, UpdateService service, UpdateSettings settings) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return Results.Ok(await service.SaveSettingsAsync(settings, scope.DisplayName, scope.UserId, http.RequestAborted));
            })
            .Audited("updates.settings-changed", "updates").WithSummary("Enable or disable the periodic check (off by default), choose the channel (stable/prerelease), interval and notifications (audited).")
            .Produces<UpdateStatus>();

        updates.MapPost("/check", async (HttpContext http, UpdateService service) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return Results.Ok(await service.CheckNowAsync(scope.DisplayName, scope.UserId, http.RequestAborted));
            })
            .Audited("updates.checked", "updates").WithSummary("Check the configured GitHub repository for releases now (one outbound HTTPS request, no installation data; audited).")
            .Produces<UpdateStatus>();

        updates.MapGet("/download", (UpdateDownloadService downloads) => Results.Ok(downloads.Progress))
            .WithSummary("State of the archive download.").Produces<DownloadProgress>();

        updates.MapPost("/download", async (HttpContext http, UpdateDownloadService downloads, UpdateDownloadRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return Results.Accepted("/api/v1/admin/updates/download",
                    await downloads.StartAsync(request.Version, scope.DisplayName, scope.UserId, http.RequestAborted));
            })
            .Audited("updates.download-started", "updates").WithSummary("Download and verify (SHA256SUMS, size, allowed HTTPS hosts) this platform's archive of a checked release. Never installs it.")
            .Produces<DownloadProgress>(StatusCodes.Status202Accepted);

        updates.MapDelete("/download", (UpdateDownloadService downloads) => downloads.Cancel() ? Results.NoContent() : Results.Problem("No download is running.", statusCode: 409))
            .Audited("updates.download-cancel-requested", "updates").WithSummary("Cancel the running download (the partial file is deleted).").Produces(StatusCodes.Status204NoContent);
        return app;
    }
}
