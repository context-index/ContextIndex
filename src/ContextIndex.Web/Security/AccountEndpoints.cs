// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Security.Claims;
using ContextIndex.Api;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Web.Security;

/// <summary>Cookie sign-in/out, first-run setup, external (OIDC) sign-in and UI culture selection.</summary>
public static class AccountEndpoints
{
    private static readonly Lazy<string> DummyHash = new(() =>
        new PasswordHasher<ApplicationUser>().HashPassword(new ApplicationUser(), Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16))));

    /// <summary>Verifies the password against a random hash (the same work as a real sign-in attempt; the result is ignored).</summary>
    internal static void DummyPasswordCheck(UserManager<ApplicationUser> users, string? password) =>
        users.PasswordHasher.VerifyHashedPassword(new ApplicationUser(), DummyHash.Value, password ?? "");

    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var account = app.MapGroup("/account");

        account.MapPost("/login", async (HttpContext http, SignInManager<ApplicationUser> signIn, UserManager<ApplicationUser> users, IAuditLog audit,
            ContextIndexOptions options, [FromForm] string userName, [FromForm] string password, [FromForm] string? returnUrl) =>
        {
            var target = SafeReturnUrl(returnUrl);
            var user = await users.FindByNameAsync(userName ?? "");
            if (user is null || !user.IsEnabled)
            {
                // Spend the time of a password check, so the response time does not tell which user names exist.
                DummyPasswordCheck(users, password);
                await audit.WriteAsync(new AuditEvent { Actor = userName ?? "?", Action = "login.failed", Success = false, Details = "unknown or disabled user" });
                return Results.Redirect("/account/login?error=invalid&returnUrl=" + Uri.EscapeDataString(target));
            }
            // Failed attempts lock the account, except for direct loopback requests in local mode (the single local
            // administrator cannot be locked out of their own machine; the sign-in rate limit still applies).
            var lockout = !(options.DeploymentMode == DeploymentMode.Local && IsLocalRequest(http));
            // The password is the first factor: the second step follows when the account has a second factor (SignInFlow).
            var result = await signIn.CheckPasswordSignInAsync(user, password ?? "", lockoutOnFailure: lockout);
            if (!result.Succeeded)
            {
                await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = result.IsLockedOut ? "login.locked-out" : "login.failed", Success = false });
                return Results.Redirect($"/account/login?error={(result.IsLockedOut ? "locked" : "invalid")}&returnUrl={Uri.EscapeDataString(target)}");
            }
            return Results.LocalRedirect(await SignInFlow.AfterFirstFactorAsync(http, user, "password", target));
        }).Audited("login.failed").RequireRateLimiting(RateLimiting.AuthPolicy);

        account.MapPost("/logout", async (HttpContext http, SignInManager<ApplicationUser> signIn, IAuditLog audit, IAntiforgery antiforgery) =>
        {
            // Logout is state-changing: require the antiforgery token the UI's sign-out form posts (no cross-site logout).
            if (!await antiforgery.IsRequestValidAsync(http)) return Results.BadRequest();
            var name = http.User.Identity?.Name;
            await signIn.SignOutAsync();
            if (name is not null) await audit.WriteAsync(new AuditEvent { Actor = name, ActorId = http.User.FindFirstValue(ClaimTypes.NameIdentifier), Action = "login.signed-out" });
            return Results.LocalRedirect("/account/login");
        }).Audited("login.signed-out");

        account.MapPost("/setup", async (HttpContext http, SetupService setup, ISetupTokenStore tokens, SignInManager<ApplicationUser> signIn, SetupState state,
            PasswordRecoveryService recovery, SetupDrafts drafts, IAuditLog audit, Infrastructure.UsageStatistics.UsageStatisticsService usage, ILoggerFactory loggers,
            SetupModels models, ContextIndexOptions options,
            [FromForm] string userName, [FromForm] string? displayName, [FromForm] string password, [FromForm] string confirmPassword, [FromForm] string? setupToken,
            [FromForm] string? usageStatistics, [FromForm] string? usageFeatureUsage,
            [FromForm] string? embeddingModel, [FromForm] string? chatModel, [FromForm] string? acceptModelLicenses) =>
        {
            if (!await setup.IsSetupRequiredAsync()) return Results.LocalRedirect("/account/login");
            // Every first-run setup needs the token (console banner, log or `contextindex setup-token --new`), also on this machine.
            var candidate = SetupTokenProof.Candidate(http, setupToken);
            if (await RejectSetupTokenAsync(tokens.Verify(candidate), audit, "administrator form") is { } tokenError)
                return Results.Redirect("/account/setup?error=" + tokenError);
            SetupTokenProof.Remember(http, candidate!);
            // The models of their step, posted along by the form. A post without them (a script) chooses nothing and downloads nothing.
            var chosen = embeddingModel is not null || chatModel is not null;
            if (chosen && SetupModels.Validate(options, embeddingModel, chatModel, SetupSteps.IsChecked(acceptModelLicenses)) is { Count: > 0 } modelIssues)
            {
                var draft = drafts.Update(http, d => d with
                {
                    Models = new SetupModelsDraft { Embedding = embeddingModel, Chat = chatModel, Issues = modelIssues },
                    Result = d.Result + 1,
                });
                return Results.LocalRedirect($"/account/setup?step={SetupSteps.Models}&error=models&result={draft.Result.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }
            // A refused form keeps the user name and the display name (never the passwords) in the browser's draft; the page shows the
            // problems of this post (result=n) next to the fields. Only known error codes travel in the address.
            IResult Refuse(string code, IReadOnlyList<SetupIssue> issues)
            {
                var draft = drafts.Update(http, d => d with
                {
                    Administrator = new SetupAdministratorDraft { UserName = userName?.Trim() ?? "", DisplayName = displayName?.Trim() ?? "", Issues = issues },
                    // The form posts the models along: they stay chosen even when the earlier draft has expired.
                    Models = chosen ? new SetupModelsDraft { Embedding = embeddingModel, Chat = chatModel, LicensesAccepted = true } : d.Models,
                    Result = d.Result + 1,
                });
                return Results.Redirect($"/account/setup?step={SetupSteps.Administrator}&error={code}&result={draft.Result.ToString(System.Globalization.CultureInfo.InvariantCulture)}");
            }
            if (string.IsNullOrWhiteSpace(userName) || userName.Length > 64) return Refuse("username", [new SetupIssue("userName", "UserNameInvalid", true)]);
            if (password != confirmPassword) return Refuse("mismatch", [new SetupIssue("confirmPassword", "PasswordMismatch", true)]);
            try
            {
                var user = await setup.CreateAdministratorAsync(userName, displayName ?? userName, password, null);
                state.MarkCompleted();
                // The usage statistics choices of the setup form (both pre-selected; an unchecked box is not posted). A failure must not fail the setup.
                try
                {
                    await usage.SetEnabledAsync(string.Equals(usageStatistics, "true", StringComparison.OrdinalIgnoreCase), user.UserName!, user.Id,
                        Infrastructure.UsageStatistics.UsageAuditChannels.Setup, CancellationToken.None);
                    await usage.SetFeatureUsageAsync(string.Equals(usageFeatureUsage, "true", StringComparison.OrdinalIgnoreCase), user.UserName!, user.Id,
                        Infrastructure.UsageStatistics.UsageAuditChannels.Setup, CancellationToken.None);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    loggers.CreateLogger("ContextIndex.Setup").LogWarning(ex, "Storing the usage statistics choice failed");
                }
                // The chosen models become the defaults; their downloads run in the background.
                if (chosen) await models.ApplyAsync(user.UserName!, user.Id, embeddingModel!, chatModel);
                // Next steps of the wizard: save the recovery codes (required), then optionally set up e-mail.
                await recovery.RequireNewCodesAsync(user, CancellationToken.None, "first-run setup: the administrator saves the codes in the next step; channel=ui");
                SetupTokenProof.Forget(http);
                drafts.Remove(http);
                await signIn.SignInWithClaimsAsync(user, isPersistent: false,
                    [new Claim(ContextIndexClaims.AuthenticatedAt, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture))]);
                return Results.LocalRedirect(RecoveryCodeGateMiddleware.PagePath + "?setup=1");
            }
            catch (ValidationException ex)
            {
                // The page shows known error codes only; the messages themselves stay on the server (no text from the URL is echoed).
                return Refuse("validation", ex.Errors.SelectMany(e => e.Value.Select(message => new SetupIssue(e.Key, message))).Distinct().ToList());
            }
            catch (SetupCompletedException)
            {
                state.MarkCompleted();
                return Results.LocalRedirect("/account/login");
            }
        }).Audited("setup.administrator-created").RequireRateLimiting(RateLimiting.AuthPolicy);
        account.MapSetupDatabaseEndpoints();
        account.MapSetupStepEndpoints();
        account.MapSetupCloudEndpoints();
        SetupModels.Map(account);
        account.MapPost("/setup/token", async (HttpContext http, SetupService setup, SetupTokenAnnouncer announcer, IAntiforgery antiforgery) =>
        {
            if (!await antiforgery.IsRequestValidAsync(http)) return Results.BadRequest();
            if (!await setup.IsSetupRequiredAsync()) return Results.LocalRedirect("/account/login");
            return Results.LocalRedirect("/account/setup?token=" + (await announcer.IssueOnRequestAsync(http) ? "issued" : "wait"));
        }).Audited("setup.token-issued", "setup token").RequireRateLimiting(RateLimiting.AuthPolicy);
        account.MapRecoveryEndpoints();
        account.MapSignInMethodEndpoints();
        account.MapPasskeyEndpoints();

        account.MapGet("/external", (HttpContext http, ContextIndexOptions options, string? returnUrl) =>
        {
            if (!options.Oidc.Enabled) return Results.NotFound();
            var properties = new AuthenticationProperties { RedirectUri = "/account/external-callback?returnUrl=" + Uri.EscapeDataString(SafeReturnUrl(returnUrl)) };
            return Results.Challenge(properties, [ExternalLogin.Scheme]);
        });
        account.MapGet("/external-callback", async (HttpContext http, ExternalLogin external, string? returnUrl) =>
        {
            var ok = await external.CompleteAsync(http);
            return ok ? Results.LocalRedirect(SafeReturnUrl(returnUrl)) : Results.Redirect("/account/login?error=external");
        });

        app.MapGet("/culture/set", async (HttpContext http, string culture, string? returnUrl) =>
        {
            if (UiLanguages.Find(culture) is { } language)
            {
                http.Response.Cookies.Append(CookieRequestCultureProvider.DefaultCookieName,
                    CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(language.Code)),
                    new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true, HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = http.Request.IsHttps });
                // Notifications (e-mail, Telegram, webhooks) are written in the language the user last chose.
                if (http.User.Identity?.IsAuthenticated == true && http.User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier) is { } userId)
                {
                    try
                    {
                        await http.RequestServices.GetRequiredService<ContextIndex.Modules.Notifications.MyNotificationsService>()
                            .SetLanguageAsync(userId, language.Code, http.RequestAborted);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("ContextIndex.Culture").LogDebug(ex, "Storing the notification language failed");
                    }
                }
            }
            return Results.LocalRedirect(SafeReturnUrl(returnUrl));
        });
    }

    /// <summary>The setup page's error code of a setup token check (null: valid); a refused token is audited (<c>setup.token-rejected</c>).</summary>
    public static async Task<string?> RejectSetupTokenAsync(SetupTokenCheck check, IAuditLog audit, string form)
    {
        if (SetupTokenError(check) is not { } error) return null;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = "?", Action = "setup.token-rejected", Success = false, Target = form,
            Details = check switch
            {
                SetupTokenCheck.Expired => "expired setup token",
                SetupTokenCheck.Missing => "no setup token is active",
                _ => "wrong or missing setup token",
            } + "; channel=ui",
        });
        return error;
    }

    /// <summary>The setup page's error code of a setup token check (null: valid).</summary>
    public static string? SetupTokenError(SetupTokenCheck check) => check switch
    {
        SetupTokenCheck.Valid => null,
        SetupTokenCheck.Expired => "token-expired",
        _ => "token",
    };

    /// <summary>
    /// True only for a direct request from this machine to a loopback host name: loopback client address, a loopback
    /// Host header (defeats DNS rebinding) and no forwarding headers (a local reverse proxy relays remote clients).
    /// </summary>
    public static bool IsLocalRequest(HttpContext http) =>
        http.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip)
        && IsLoopbackHost(http.Request.Host.Host)
        && !http.Request.Headers.ContainsKey("X-Forwarded-For") && !http.Request.Headers.ContainsKey("Forwarded")
        && !http.Request.Headers.ContainsKey("X-Forwarded-Host");

    public static readonly string[] LoopbackHostNames = ["localhost", "127.0.0.1", "[::1]"];

    public static bool IsLoopbackHost(string? host) =>
        host is not null && (LoopbackHostNames.Contains(host, StringComparer.OrdinalIgnoreCase) || host == "::1");

    public static string SafeReturnUrl(string? returnUrl) =>
        !string.IsNullOrWhiteSpace(returnUrl) && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//", StringComparison.Ordinal) && !returnUrl.StartsWith("/\\", StringComparison.Ordinal)
            ? returnUrl : "/";
}

/// <summary>Caches whether first-run setup is complete to avoid a database query per request.</summary>
public sealed class SetupState(IServiceScopeFactory scopes)
{
    private volatile bool completed;

    public async Task<bool> IsCompletedAsync()
    {
        if (completed) return true;
        using var scope = scopes.CreateScope();
        completed = !await scope.ServiceProvider.GetRequiredService<SetupService>().IsSetupRequiredAsync();
        return completed;
    }

    public void MarkCompleted() => completed = true;
}

/// <summary>Redirects UI requests to /account/setup until an administrator exists.</summary>
public sealed class SetupRedirectMiddleware(RequestDelegate next, SetupState state)
{
    private static readonly string[] Passthrough = ["/account/setup", "/connect", "/.well-known", "/_framework", "/_content", "/_blazor", "/api", "/mcp", "/health", "/openapi", "/css", "/js", "/favicon", "/culture", "/lib"];

    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path.Value ?? "/";
        if (HttpMethods.IsGet(context.Request.Method) && !Passthrough.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase))
            && !Path.HasExtension(path) && !await state.IsCompletedAsync())
        {
            context.Response.Redirect("/account/setup");
            return;
        }
        await next(context);
    }
}

/// <summary>External OpenID Connect sign-in: maps the external identity to a local user (auto-provisioned as Reader unless a group maps to a role).</summary>
public sealed class ExternalLogin(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, ContextIndexOptions options,
    IAuditLog audit, ILogger<ExternalLogin> logger)
{
    public const string Scheme = "oidc";

    /// <summary>Invalid/missing state, nonce or correlation, token errors, unreachable provider: back to the sign-in page.</summary>
    public static async Task HandleRemoteFailureAsync(Microsoft.AspNetCore.Authentication.RemoteFailureContext context)
    {
        var logger = context.HttpContext.RequestServices.GetRequiredService<ILogger<ExternalLogin>>();
        logger.LogWarning(context.Failure, "External sign-in failed");
        await context.HttpContext.RequestServices.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Actor = "?", Action = "login.external-failed", Success = false, Details = Truncate(context.Failure?.Message),
        });
        context.Response.Redirect("/account/login?error=external");
        context.HandleResponse();
    }

    /// <summary>The provider returned error=access_denied (user cancelled or was not allowed).</summary>
    public static async Task HandleAccessDeniedAsync(Microsoft.AspNetCore.Authentication.AccessDeniedContext context)
    {
        await context.HttpContext.RequestServices.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent
        {
            Actor = "?", Action = "login.external-denied", Success = false, Details = "the identity provider returned access_denied",
        });
        context.Response.Redirect("/account/login?error=external");
        context.HandleResponse();
    }

    private static string? Truncate(string? value) => value is { Length: > 500 } ? value[..500] : value;

    /// <summary>The stored provider of an external account: the scheme and the issuer (<c>oidc|https://login.example.com</c>).</summary>
    public static string ProviderKey(string issuer) => Scheme + "|" + issuer.Trim().TrimEnd('/');

    /// <summary>The issuer of the validated ID token (the issuer of its subject claim, or its <c>iss</c> claim), else the configured authority.</summary>
    private string IssuerOf(ClaimsPrincipal principal)
    {
        var subjectClaim = principal.FindFirst("sub") ?? principal.FindFirst(ClaimTypes.NameIdentifier);
        if (subjectClaim is { Issuer: { Length: > 0 } issuer } && issuer != ClaimsIdentity.DefaultIssuer) return issuer;
        return principal.FindFirstValue("iss") ?? options.Oidc.Authority ?? "";
    }

    public async Task<bool> CompleteAsync(HttpContext http)
    {
        var result = await http.AuthenticateAsync(IdentityConstants.ExternalScheme);
        if (!result.Succeeded || result.Principal is null) return false;
        var principal = result.Principal;
        var subject = principal.FindFirstValue("sub") ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(subject)) return false;
        var groups = principal.FindAll(options.Oidc.GroupsClaim).Select(c => c.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var role = groups.Overlaps(options.Oidc.AdministratorGroups) ? Roles.Administrator
            : groups.Overlaps(options.Oidc.MaintainerGroups) ? Roles.Maintainer : Roles.Reader;

        // Accounts are keyed by issuer and subject: a subject is only unique per identity provider.
        var issuer = IssuerOf(principal);
        var provider = ProviderKey(issuer);
        var user = await users.Users.FirstOrDefaultAsync(u => u.ExternalProvider == provider && u.ExternalSubject == subject);
        if (user is null)
        {
            // Accounts linked before issuers were recorded ("oidc" + subject) are bound to the configured issuer on their first sign-in.
            user = await users.Users.FirstOrDefaultAsync(u => u.ExternalProvider == Scheme && u.ExternalSubject == subject);
            if (user is not null)
            {
                user.ExternalProvider = provider;
                await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.external-issuer-bound", Details = Truncate(issuer) });
            }
        }
        if (user is null)
        {
            if (!options.Oidc.AutoProvisionUsers)
            {
                await audit.WriteAsync(new AuditEvent { Actor = subject, Action = "login.external-rejected", Success = false, Details = "auto-provisioning disabled" });
                return false;
            }
            var name = principal.FindFirstValue("preferred_username") ?? principal.FindFirstValue("email") ?? subject;
            user = new ApplicationUser
            {
                UserName = "ext-" + Guid.NewGuid().ToString("N")[..8] + "-" + new string(name.Where(char.IsLetterOrDigit).Take(32).ToArray()),
                DisplayName = principal.FindFirstValue("name") ?? name, Email = principal.FindFirstValue("email"),
                ExternalProvider = provider, ExternalSubject = subject,
            };
            var created = await users.CreateAsync(user);
            if (!created.Succeeded)
            {
                logger.LogWarning("External user provisioning failed: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
                return false;
            }
            await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.provisioned-external", Details = "role: " + role });
        }
        if (!user.IsEnabled)
        {
            await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.external-rejected", Success = false, Details = "user disabled" });
            await http.SignOutAsync(IdentityConstants.ExternalScheme);
            return false;
        }
        var current = await users.GetRolesAsync(user);
        if (!current.Contains(role))
        {
            await users.RemoveFromRolesAsync(user, current);
            await users.AddToRoleAsync(user, role);
        }
        user.LastLoginAt = DateTimeOffset.UtcNow;
        await users.UpdateAsync(user);
        var claims = groups.Select(g => new Claim("groups", g)).ToList();
        claims.Add(new Claim(ContextIndexClaims.AuthMethod, "cookie"));
        claims.Add(new Claim(ContextIndexClaims.ExternalAuthenticatedAt,
            DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture)));
        await signIn.SignInWithClaimsAsync(user, isPersistent: false, claims);
        await http.SignOutAsync(IdentityConstants.ExternalScheme);
        await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "login.external-succeeded" });
        // Modules record what the sign-in tells (the client agent refreshes the groups its policy is evaluated against for the user's devices).
        foreach (var participant in http.RequestServices.GetServices<IUserSignInParticipant>())
        {
            try
            {
                await participant.UserSignedInAsync(user.Id, groups, http.RequestAborted);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "A sign-in participant failed for an external sign-in");
            }
        }
        return true;
    }
}
