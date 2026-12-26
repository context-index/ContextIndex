// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Api;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Cloud;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Mvc;

namespace ContextIndex.Web.Security;

/// <summary>
/// The optional last step of the first-run setup: linking this server to a ContextIndex Cloud account. It is an earlier shortcut to
/// "Link to an account" of the plugin store and uses the same device-flow link (<see cref="CloudService.StartLinkAsync"/>,
/// <see cref="CloudService.PollLinkAsync"/>), so linking is audited and counted there. Only with the release switch
/// <c>ContextIndex:Commerce:Enabled</c>: without it the setup has no such step.
/// </summary>
public static class SetupCloudStep
{
    public const string PagePath = "/account/setup/cloud";

    /// <summary>Where the e-mail step leads: this step, or the dashboard when commerce is off.</summary>
    public static string AfterEmailStep(ContextIndexOptions options) => options.Commerce.Enabled ? PagePath : "/";

    public static void MapSetupCloudEndpoints(this RouteGroupBuilder account)
    {
        account.MapPost("/setup/cloud", async (HttpContext http, CloudService cloud, SetupDatabaseResults results, IAuditLog audit,
            FeatureUsageCounters usage, [FromForm] string? intent) =>
        {
            if (!cloud.Enabled) return Results.LocalRedirect("/");
            var scope = await http.GetAccessScopeAsync();
            var overview = await cloud.GetAsync(scope, false, http.RequestAborted);
            try
            {
                switch (intent)
                {
                    case "link" when !overview.Linked && overview.PendingLink is null:
                        await cloud.StartLinkAsync(scope, http.RequestAborted);
                        break;
                    case "check" when overview.PendingLink is not null:
                        await cloud.PollLinkAsync(scope, http.RequestAborted);
                        break;
                    case "skip" when !overview.Linked:
                        // A link still waiting for its approval is cancelled; an existing link is never removed here.
                        if (overview.PendingLink is not null) await cloud.UnlinkAsync(scope, http.RequestAborted);
                        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "setup.cloud-link-skipped",
                            Details = "the optional ContextIndex Cloud step of the first-run setup was skipped; channel=ui" });
                        usage.Count(FeatureUsageKeys.Feature, "setup.cloud-link-skipped");
                        return Results.LocalRedirect(PagePath + "?skipped=1");
                }
            }
            catch (Exception ex) when (SafeErrors.IsUserFacing(ex))
            {
                var errors = ex is ValidationException invalid ? invalid.Errors.SelectMany(e => e.Value).Distinct().ToList() : [ex.Message];
                return Results.LocalRedirect(PagePath + "?result=" + results.Add(new SetupDatabaseEntry { Errors = errors }));
            }
            return Results.LocalRedirect(PagePath);
        }).Audited("cloud.link-started", "setup ContextIndex Cloud").RequireAuthorization(Modules.Identity.Policies.Administrator);
    }
}
