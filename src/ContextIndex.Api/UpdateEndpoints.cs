// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Infrastructure.Updates.Install;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

public sealed record UpdateDownloadRequest(string Version);

/// <param name="Version">A newer release of the last update check.</param>
/// <param name="ConfirmBackup">PostgreSQL with AutomaticUpgrade=Safe: every PostgreSQL database was backed up (pg_dump -Fc).</param>
public sealed record UpdateInstallRequest(string Version, bool ConfirmBackup = false);

/// <summary>
/// Update administration under <c>/api/v1/admin/updates</c>: status (cached, no network), settings, "check now", and the verified
/// download of the release archive for this platform, and its in-app installation (prepare, restart, discard; docs-site/docs/administration/updates.mdx,
/// "Installing an update"). Interactive administrator sessions only (API keys and OAuth tokens never; the administrator role is re-checked per
/// request), CSRF header for state changes.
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
            .Audited("updates.settings-changed", "updates").WithSummary("Enable or disable the periodic check (on by default on new installations), choose the channel (stable/prerelease), interval and notifications (audited).")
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

        updates.MapGet("/install", async (HttpContext http, InAppUpdateService installer) => Results.Ok(await installer.GetStatusAsync(http.RequestAborted)))
            .WithSummary("Whether this instance can install a release itself (or why not, with the remedy), the progress, the last installation and the manual upgrade commands.")
            .Produces<InstallStatus>();

        updates.MapPost("/install", async (HttpContext http, InAppUpdateService installer, UpdateInstallRequest request) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return Results.Accepted("/api/v1/admin/updates/install",
                    await installer.PrepareAsync(new InstallRequest(request.Version, request.ConfirmBackup), scope.DisplayName, scope.UserId, http.RequestAborted));
            })
            .Audited("updates.install-started", "updates")
            .WithSummary("Prepare the installation of a newer release: download and verify it when needed, extract it next to the installation and test-start it. The running version is not changed until the restart.")
            .Produces<InstallProgress>(StatusCodes.Status202Accepted);

        updates.MapPost("/install/restart", async (HttpContext http, InAppUpdateService installer) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return Results.Accepted("/api/v1/admin/updates/install", await installer.RequestRestartAsync(scope.DisplayName, scope.UserId, http.RequestAborted));
            })
            .Audited("updates.restart-requested", "updates")
            .WithSummary("Restart into the prepared version: the server stops, switches the program folders and starts the new version, which rolls back by itself when it cannot start.")
            .Produces<InstallProgress>(StatusCodes.Status202Accepted);

        updates.MapDelete("/install", async (HttpContext http, InAppUpdateService installer) =>
            {
                var scope = await http.GetAccessScopeAsync();
                return await installer.DiscardAsync(scope.DisplayName, scope.UserId, http.RequestAborted)
                    ? Results.NoContent() : Results.Problem("No update is being prepared or waiting for the restart.", statusCode: 409);
            })
            .Audited("updates.install-cancelled", "updates").WithSummary("Cancel the preparation, or discard the prepared version before the restart.")
            .Produces(StatusCodes.Status204NoContent);
        return app;
    }
}
