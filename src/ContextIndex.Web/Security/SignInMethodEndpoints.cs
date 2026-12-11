// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Claims;
using ContextIndex.Api;
using ContextIndex.Core.Auditing;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using ContextIndex.Modules.Projects;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace ContextIndex.Web.Security;

/// <summary>
/// Form endpoints of the second sign-in step and of the forced setup of a second factor (docs/SECURITY.md, "Sign-in methods"). The anonymous
/// forms share the sign-in rate limit per client address; <see cref="SecondFactorService"/> limits wrong codes per account. Answers name no
/// secret and never tell more than the page needs.
/// </summary>
public static class SignInMethodEndpoints
{
    public static void MapSignInMethodEndpoints(this RouteGroupBuilder account)
    {
        // The second step: a code of an authenticator app, an e-mail or SMS, or a recovery code.
        account.MapPost("/two-factor", async (HttpContext http, SecondFactorService factors, [FromForm] string? method, [FromForm] string? methodId,
            [FromForm] string? code, [FromForm] string? remember) =>
        {
            if (await SignInFlow.ReadTicketAsync(http) is not { } ticket) return await ExpiredAsync(http, "login.second-factor-failed");
            var outcome = await factors.VerifyAsync(ticket.User, method, methodId, code, http.RequestAborted);
            switch (outcome)
            {
                case SecondFactorOutcome.Succeeded:
                    await SignInFlow.CompleteAsync(http, ticket.User, ticket.FirstFactor, method!, remember == "true" && method != SignInMethodKinds.RecoveryCode);
                    return Results.LocalRedirect(ticket.ReturnUrl);
                case SecondFactorOutcome.Throttled:
                    // Too many wrong codes: the sign-in starts again (with the password) after the waiting time.
                    await SignInFlow.ClearTicketAsync(http);
                    return Results.LocalRedirect("/account/login?error=throttled");
                default:
                    return Results.LocalRedirect(TwoFactorUrl(method, methodId, outcome == SecondFactorOutcome.NotAvailable ? "unavailable" : "invalid"));
            }
        }).Audited("login.second-factor-failed").RequireRateLimiting(RateLimiting.AuthPolicy);

        // Sends a code by e-mail or SMS for the second step.
        account.MapPost("/two-factor/send", async (HttpContext http, SecondFactorService factors, [FromForm] string? method, [FromForm] string? methodId) =>
        {
            if (await SignInFlow.ReadTicketAsync(http) is not { } ticket) return await ExpiredAsync(http, "login.code-sent");
            var result = await factors.SendCodeAsync(ticket.User, methodId, CultureInfo.CurrentUICulture.Name, http.RequestAborted);
            var url = TwoFactorUrl(method, methodId, result.Outcome switch
            {
                CodeSendOutcome.Sent => null,
                CodeSendOutcome.TooSoon => "too-soon",
                CodeSendOutcome.TooMany => "too-many",
                CodeSendOutcome.Failed => "send-failed",
                _ => "unavailable",
            });
            if (result.Outcome == CodeSendOutcome.Sent) url += "&sent=1";
            if (result.RetryAfterSeconds > 0) url += "&retry=" + result.RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            return Results.LocalRedirect(url);
        }).Audited("login.code-sent").RequireRateLimiting(RateLimiting.AuthPolicy);

        // "Sign in as someone else": ends the pending second step.
        account.MapPost("/two-factor/cancel", async (HttpContext http, IAuditLog audit) =>
        {
            if (await SignInFlow.ReadTicketAsync(http) is { } ticket)
                await audit.WriteAsync(new AuditEvent { Actor = ticket.User.UserName!, ActorId = ticket.User.Id, Action = "login.second-factor-cancelled",
                    Target = ticket.User.UserName, Success = false, Details = "the second step was cancelled" });
            await SignInFlow.ClearTicketAsync(http);
            return Results.LocalRedirect("/account/login");
        }).Audited("login.second-factor-cancelled").RequireRateLimiting(RateLimiting.AuthPolicy);

        // Forced setup (the policy requires a second factor): an authenticator app confirmed with its first code.
        account.MapPost("/two-factor/setup/authenticator", async (HttpContext http, SignInMethodService methods, SetupDatabaseResults results,
            [FromForm] string? name, [FromForm] string? code, [FromForm] string? currentPassword, [FromForm] string? returnUrl) =>
        {
            var back = SignInFlow.TwoFactorSetupPath + "?method=totp&returnUrl=" + Uri.EscapeDataString(AccountEndpoints.SafeReturnUrl(returnUrl));
            try
            {
                var scope = await http.GetAccessScopeAsync();
                var proof = await ProofAsync(http, methods, scope, currentPassword);
                await methods.AddAuthenticatorAsync(scope, proof, name, code, http.RequestAborted);
                return Results.LocalRedirect(SignInFlow.TwoFactorSetupPath + "?done=totp&returnUrl=" + Uri.EscapeDataString(AccountEndpoints.SafeReturnUrl(returnUrl)));
            }
            catch (ValidationException ex)
            {
                return Results.LocalRedirect(back + "&details=" + results.Add(new SetupDatabaseEntry { Errors = ex.Errors.SelectMany(e => e.Value).Distinct().ToList() }));
            }
        }).Audited("user.sign-in-method-add-failed").RequireAuthorization(Modules.Identity.Policies.Interactive).RequireRateLimiting(RateLimiting.AuthPolicy);

        // Forced setup: e-mail codes, confirmed with a code sent to the account's address.
        account.MapPost("/two-factor/setup/email", async (HttpContext http, SignInMethodService methods, SetupDatabaseResults results,
            [FromForm] string? currentPassword, [FromForm] string? returnUrl) =>
        {
            var back = SignInFlow.TwoFactorSetupPath + "?returnUrl=" + Uri.EscapeDataString(AccountEndpoints.SafeReturnUrl(returnUrl));
            try
            {
                var scope = await http.GetAccessScopeAsync();
                var proof = await ProofAsync(http, methods, scope, currentPassword);
                var target = await methods.StartEmailAsync(scope with { Channel = "ui" }, proof, CultureInfo.CurrentUICulture.Name, http.RequestAborted);
                return Results.LocalRedirect(back + "&step=email-sent&target=" + Uri.EscapeDataString(target));
            }
            catch (ValidationException ex)
            {
                return Results.LocalRedirect(back + "&details=" + results.Add(new SetupDatabaseEntry { Errors = ex.Errors.SelectMany(e => e.Value).Distinct().ToList() }));
            }
        }).Audited("user.sign-in-method-add-failed").RequireAuthorization(Modules.Identity.Policies.Interactive).RequireRateLimiting(RateLimiting.AuthPolicy);

        account.MapPost("/two-factor/setup/email/confirm", async (HttpContext http, SignInMethodService methods, SetupDatabaseResults results,
            [FromForm] string? code, [FromForm] string? returnUrl) =>
        {
            var back = SignInFlow.TwoFactorSetupPath + "?returnUrl=" + Uri.EscapeDataString(AccountEndpoints.SafeReturnUrl(returnUrl));
            try
            {
                var scope = (await http.GetAccessScopeAsync()) with { Channel = "ui" };
                await methods.AddCodeMethodAsync(scope, SignInMethodKinds.Email, null, code, http.RequestAborted);
                return Results.LocalRedirect(SignInFlow.TwoFactorSetupPath + "?done=email&returnUrl=" + Uri.EscapeDataString(AccountEndpoints.SafeReturnUrl(returnUrl)));
            }
            catch (ValidationException ex)
            {
                return Results.LocalRedirect(back + "&step=email-sent&details=" + results.Add(new SetupDatabaseEntry { Errors = ex.Errors.SelectMany(e => e.Value).Distinct().ToList() }));
            }
        }).Audited("user.sign-in-method-add-failed").RequireAuthorization(Modules.Identity.Policies.Interactive).RequireRateLimiting(RateLimiting.AuthPolicy);

        // Sign-in links: the same answer whether an account exists or not; the browser gets the nonce the link is bound to.
        account.MapPost("/sign-in-link", async (HttpContext http, SignInLinks links, ContextIndexOptions options, IAuditLog audit, [FromForm] string? nameOrEmail) =>
        {
            var nonce = http.Request.Cookies.TryGetValue(SignInLinkCookie, out var existing) && existing is { Length: 43 } ? existing : SignInLinks.NewNonce();
            var queued = await links.RequestAsync(nameOrEmail, nonce, CultureInfo.CurrentUICulture.Name, RecoveryEndpoints.FallbackBaseUrl(http, options),
                http.Connection.RemoteIpAddress?.ToString(), http.RequestAborted);
            if (!queued)
            {
                await audit.WriteAsync(new AuditEvent { Actor = Short(nameOrEmail), Action = "login.link-requested", Success = false,
                    Details = "sign-in links are not available (switched off, or e-mail not working); nothing sent" });
                return Results.LocalRedirect(SignInLinkPath + "?error=unavailable");
            }
            http.Response.Cookies.Append(SignInLinkCookie, nonce, new CookieOptions
            {
                HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Lax, Secure = http.Request.IsHttps, Path = "/account/sign-in-link", MaxAge = SignInLinks.Lifetime,
            });
            // The sending itself is audited in the background (sent, not sent, limited); this entry records the request and its client address.
            await audit.WriteAsync(new AuditEvent { Actor = Short(nameOrEmail), Action = "login.link-requested", Details = "request accepted; handled in the background" });
            return Results.LocalRedirect(SignInLinkPath + "?sent=1");
        }).Audited("login.link-requested").RequireRateLimiting(RateLimiting.AuthPolicy);

        account.MapPost("/sign-in-link/confirm", async (HttpContext http, SignInLinks links, UserManager<ApplicationUser> users, SignInPolicyStore policies, IAuditLog audit,
            [FromForm] string? token) =>
        {
            var (outcome, userId) = (await policies.GetAsync(http.RequestAborted)).AllowSignInLinks
                ? links.Redeem(token, http.Request.Cookies.TryGetValue(SignInLinkCookie, out var nonce) ? nonce : null)
                : (SignInLinkOutcome.Invalid, null);
            var user = userId is null ? null : await users.FindByIdAsync(userId);
            if (outcome != SignInLinkOutcome.Accepted || user is null || !user.IsEnabled || user.ExternalProvider is not null || await users.IsLockedOutAsync(user))
            {
                await audit.WriteAsync(new AuditEvent { Actor = user?.UserName ?? "?", ActorId = user?.Id, Action = "login.link-failed", Success = false,
                    Details = (outcome switch
                    {
                        SignInLinkOutcome.OtherBrowser => "the link was opened in another browser than the one that asked for it (forwarded?); it stays valid there",
                        SignInLinkOutcome.Accepted => "account disabled, external or locked out",
                        _ => "unknown, used or expired link, or sign-in links are switched off",
                    }) });
                return Results.LocalRedirect(SignInLinks.ConfirmPath + "?error=" + (outcome == SignInLinkOutcome.OtherBrowser ? "browser" : "invalid"));
            }
            http.Response.Cookies.Delete(SignInLinkCookie, new CookieOptions { Path = "/account/sign-in-link" });
            // The link is the first factor: a second factor that is set up is still asked.
            return Results.LocalRedirect(await SignInFlow.AfterFirstFactorAsync(http, user, "sign-in link", "/"));
        }).Audited("login.link-failed").RequireRateLimiting(RateLimiting.AuthPolicy);
    }

    /// <summary>The ticket of the second step expired or is missing: audited as a failure of <paramref name="action"/>, back to the sign-in.</summary>
    private static async Task<IResult> ExpiredAsync(HttpContext http, string action)
    {
        await http.RequestServices.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Actor = "?", Action = action, Success = false, Details = "no pending sign-in (the second step expired after 10 minutes or was not started)",
        });
        return Results.LocalRedirect("/account/login?error=expired");
    }

    public const string SignInLinkPath = "/account/sign-in-link";
    /// <summary>The browser's nonce of sign-in links (HttpOnly, SameSite=Lax, only sent to the sign-in link endpoints).</summary>
    public const string SignInLinkCookie = "ContextIndex.SignInLink";

    private static string Short(string? value) => string.IsNullOrWhiteSpace(value) ? "?" : value.Length <= 100 ? value.Trim() : value.Trim()[..100];

    /// <summary>
    /// The confirmation of identity of a form: a sign-in within the last minutes, or the current password typed into the form (which is then
    /// checked and limited like a password change).
    /// </summary>
    internal static async Task<SignInProof> ProofAsync(HttpContext http, SignInMethodService methods, Core.Security.AccessScope scope, string? currentPassword)
    {
        var proof = SignInFlow.Proof(http.User, null);
        if (methods.ProofValidUntil(scope, proof) is not null || string.IsNullOrEmpty(currentPassword)) return proof;
        var (token, _) = await methods.ConfirmPasswordAsync(scope with { Channel = "ui" }, currentPassword, http.RequestAborted);
        return SignInFlow.Proof(http.User, token);
    }

    private static string TwoFactorUrl(string? method, string? methodId, string? error)
    {
        var url = SignInFlow.TwoFactorPath + "?method=" + Uri.EscapeDataString(SignInMethodKinds.IsSecondFactor(method) || method == SignInMethodKinds.RecoveryCode ? method! : "");
        if (Guid.TryParseExact(methodId, "N", out _)) url += "&methodId=" + methodId;
        if (error is not null) url += "&error=" + error;
        return url;
    }

    /// <summary>The user id of a cookie session.</summary>
    internal static string? UserId(HttpContext http) => http.User.FindFirstValue(ClaimTypes.NameIdentifier);
}

/// <summary>
/// Browser sessions of local accounts that must set up a second factor (docs/SECURITY.md, "Sign-in methods") reach only the setup page, the
/// recovery codes page and sign-out: other pages redirect to <see cref="SignInFlow.TwoFactorSetupPath"/>, the HTTP API, MCP and the interactive
/// circuit answer 403 for the session. API keys and OAuth tokens are not affected. Runs after <see cref="RecoveryCodeGateMiddleware"/>.
/// </summary>
public sealed class TwoFactorSetupGateMiddleware(RequestDelegate next, TwoFactorEnrollmentGate gate)
{
    private static readonly string[] Allowed =
    [
        SignInFlow.TwoFactorSetupPath, "/account/passkeys", RecoveryCodeGateMiddleware.PagePath, "/account/recovery-codes/confirm", "/account/logout",
        "/account/login", "/account/denied", "/culture", "/error", "/health", "/_framework", "/_content", "/css", "/js", "/lib", "/fonts", "/img", "/favicon",
    ];

    public async Task InvokeAsync(HttpContext context)
    {
        var user = context.User;
        if (!SessionSecurity.IsCookieSession(user) || user.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId
            || IsAllowed(context.Request) || !await gate.IsRequiredAsync(userId, context.RequestAborted))
        {
            await next(context);
            return;
        }
        var path = context.Request.Path;
        if (path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp") || path.StartsWithSegments("/_blazor") || path.StartsWithSegments("/connect")
            || !(HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            if (path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp"))
                await Results.Problem("Set up a second factor first: sign in to the web interface and follow the instructions.",
                    statusCode: StatusCodes.Status403Forbidden, title: "Second factor required").ExecuteAsync(context);
            return;
        }
        var target = path.Value + context.Request.QueryString.Value;
        context.Response.Redirect(SignInFlow.TwoFactorSetupPath + "?returnUrl=" + Uri.EscapeDataString(AccountEndpoints.SafeReturnUrl(target)));
    }

    private static bool IsAllowed(HttpRequest request)
    {
        var path = request.Path.Value ?? "/";
        if (Allowed.Any(a => path.Equals(a, StringComparison.OrdinalIgnoreCase) || path.StartsWith(a + "/", StringComparison.OrdinalIgnoreCase))) return true;
        return HttpMethods.IsGet(request.Method) && Path.HasExtension(path) && !path.StartsWith("/api", StringComparison.OrdinalIgnoreCase);
    }
}
