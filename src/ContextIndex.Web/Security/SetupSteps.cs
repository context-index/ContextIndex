// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Api;
using ContextIndex.Core.Auditing;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ContextIndex.Web.Security;

/// <summary>
/// The steps of the first-run setup page (<c>/account/setup?step=…</c>), one at a time: the setup token, the database, the usage statistics,
/// the models (<see cref="SetupModels"/>) and the administrator account. The token step's form checks the token once and leaves the encrypted proof in the browser
/// (<see cref="SetupTokenProof"/>); the later steps need that proof. Values entered in a step stay in the browser's draft
/// (<see cref="SetupDrafts"/>).
/// </summary>
public static class SetupSteps
{
    public const string Token = "token";
    public const string Database = "database";
    public const string Usage = "usage";
    public const string Models = "models";
    public const string Administrator = "administrator";

    /// <summary>The steps in their order.</summary>
    public static readonly IReadOnlyList<string> All = [Token, Database, Usage, Models, Administrator];

    /// <summary>The step's index (0 for an unknown value).</summary>
    public static int IndexOf(string? step) => Math.Max(0, All.ToList().IndexOf(step ?? ""));

    public static void MapSetupStepEndpoints(this RouteGroupBuilder account)
    {
        // Step 1: the setup token. Wrong or expired: refused and audited (setup.token-rejected); right: the proof cookie, then the database step.
        account.MapPost("/setup/token/verify", async (HttpContext http, SetupService setup, ISetupTokenStore tokens, IAuditLog audit, [FromForm] string? setupToken) =>
        {
            if (!await setup.IsSetupRequiredAsync()) return Results.LocalRedirect("/account/login");
            var candidate = SetupTokenProof.Candidate(http, setupToken);
            if (await AccountEndpoints.RejectSetupTokenAsync(tokens.Verify(candidate), audit, "token step") is { } tokenError)
                return Results.LocalRedirect("/account/setup?error=" + tokenError);
            SetupTokenProof.Remember(http, candidate!);
            await audit.WriteAsync(new AuditEvent
            {
                Actor = "?", Action = "setup.token-accepted", Target = "token step",
                Details = "the browser keeps an encrypted proof until setup completes; channel=ui",
            });
            return Results.LocalRedirect("/account/setup?step=" + Database);
        }).Audited("setup.token-accepted", "setup token").RequireRateLimiting(RateLimiting.AuthPolicy);

        // Step 3: the usage statistics choice, kept in the draft until the administrator is created (which applies and audits it).
        account.MapPost("/setup/usage", async (HttpContext http, SetupService setup, ISetupTokenStore tokens, SetupDrafts drafts, IAuditLog audit,
            [FromForm] string? usageStatistics, [FromForm] string? usageFeatureUsage) =>
        {
            if (!await setup.IsSetupRequiredAsync()) return Results.LocalRedirect("/account/login");
            if (await AccountEndpoints.RejectSetupTokenAsync(tokens.Verify(SetupTokenProof.Candidate(http, null)), audit, "usage statistics step") is { } tokenError)
                return Results.LocalRedirect("/account/setup?error=" + tokenError);
            drafts.Update(http, d => d with { UsageStatistics = IsChecked(usageStatistics), FeatureUsage = IsChecked(usageFeatureUsage) });
            return Results.LocalRedirect("/account/setup?step=" + Models);
        });
    }

    /// <summary>A posted check box (an unchecked box is not posted).</summary>
    public static bool IsChecked(string? value) => string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
}
