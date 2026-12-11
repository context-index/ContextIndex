// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Security.Claims;
using System.Text.Json;
using ContextIndex.Api;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Security;

/// <summary>Why passkeys cannot be used on this request.</summary>
public enum PasskeyProblem
{
    /// <summary>Plain http to a host other than localhost: browsers offer WebAuthn only in secure contexts.</summary>
    InsecureConnection,
    /// <summary>The host is an IP address: a relying party id must be a domain name.</summary>
    IpAddress,
    /// <summary>The host is not the configured relying party id (<c>ContextIndex:Passkeys:ServerDomain</c>) or one of its subdomains.</summary>
    WrongHost,
}

/// <summary>
/// Where passkeys work (docs/SECURITY.md, "Passkeys"; docs/CONFIGURATION.md, <c>ContextIndex:Passkeys</c>): HTTPS with a host name, or
/// http://localhost. Behind a reverse proxy the relying party id (<c>ServerDomain</c>) and the allowed origins come from the configuration or
/// <c>ContextIndex:PublicBaseUrl</c>; otherwise from the request (forwarded headers in central mode).
/// </summary>
public static class PasskeyEnvironment
{
    /// <summary>The relying party id: the configured server domain, else the host of the public address, else null (the request's host).</summary>
    public static string? ServerDomain(ContextIndexOptions options) =>
        !string.IsNullOrWhiteSpace(options.Passkeys.ServerDomain) ? options.Passkeys.ServerDomain.Trim().TrimEnd('.').ToLowerInvariant()
        : Uri.TryCreate(options.PublicBaseUrl, UriKind.Absolute, out var configured) ? configured.Host.ToLowerInvariant() : null;

    /// <summary>The origins a passkey response may come from (empty: the request's own origin).</summary>
    public static IReadOnlyList<string> Origins(ContextIndexOptions options)
    {
        var origins = options.Passkeys.Origins.Where(o => !string.IsNullOrWhiteSpace(o)).Select(o => o.Trim().TrimEnd('/')).ToList();
        if (origins.Count == 0 && Uri.TryCreate(options.PublicBaseUrl, UriKind.Absolute, out var configured))
            origins.Add(configured.GetLeftPart(UriPartial.Authority));
        return origins;
    }

    public static PasskeyProblem? Problem(HttpContext http, ContextIndexOptions options) => Problem(http.Request.IsHttps, http.Request.Host.Host, options);

    /// <summary>The problem of a page at <paramref name="address"/> (interactive components know the address, not the request).</summary>
    public static PasskeyProblem? Problem(Uri address, ContextIndexOptions options) => Problem(address.Scheme == Uri.UriSchemeHttps, address.Host, options);

    public static PasskeyProblem? Problem(bool https, string requestHost, ContextIndexOptions options)
    {
        var host = requestHost.Trim('[', ']');
        if (IPAddress.TryParse(host, out _)) return PasskeyProblem.IpAddress;
        if (!https && !string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) return PasskeyProblem.InsecureConnection;
        if (ServerDomain(options) is { } domain && !string.Equals(host, domain, StringComparison.OrdinalIgnoreCase)
            && !host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase))
            return PasskeyProblem.WrongHost;
        return null;
    }

    /// <summary>The explanation shown instead of passkey buttons (with the address to use where it is known).</summary>
    public static string Describe(IStringLocalizer localizer, PasskeyProblem problem, HttpContext http, ContextIndexOptions? options = null) =>
        Describe(localizer, problem, new Uri($"{http.Request.Scheme}://{http.Request.Host}"), options);

    public static string Describe(IStringLocalizer localizer, PasskeyProblem problem, Uri address, ContextIndexOptions? options = null) => problem switch
    {
        PasskeyProblem.IpAddress when IPAddress.TryParse(address.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip) =>
            localizer["PasskeyUseLocalhost", $"{address.Scheme}://localhost{(address.IsDefaultPort ? "" : ":" + address.Port)}"],
        PasskeyProblem.IpAddress => localizer["PasskeyNeedsHostName"],
        PasskeyProblem.WrongHost when options is not null => localizer["PasskeyWrongHost", ServerDomain(options) ?? ""],
        _ => localizer["PasskeyNeedsHttps"],
    };

    /// <summary>The validation of <see cref="IdentityPasskeyOptions"/>: the configured server domain and origins (else the request's origin).</summary>
    public static void Configure(IdentityPasskeyOptions passkeys, ContextIndexOptions options)
    {
        passkeys.ServerDomain = ServerDomain(options);
        // Passkeys verify the user (screen lock, PIN or biometrics): a passkey alone is a complete, phishing-resistant sign-in.
        passkeys.UserVerificationRequirement = "required";
        // Discoverable credentials where the authenticator supports them (sign-in without a user name).
        passkeys.ResidentKeyRequirement = "preferred";
        var origins = Origins(options);
        if (origins.Count > 0)
            passkeys.ValidateOrigin = context => ValueTask.FromResult(!context.CrossOrigin
                && origins.Contains(context.Origin.TrimEnd('/'), StringComparer.OrdinalIgnoreCase));
    }
}

/// <summary>
/// State of a passkey ceremony between its options and its response (the challenge and what it is for), in memory for five minutes and used
/// once. The browser keeps only a random handle in an HttpOnly cookie.
/// </summary>
public sealed class PasskeyCeremonies(IMemoryCache cache)
{
    public const string CookieName = "ContextIndex.Passkey";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private sealed record Entry(string Purpose, string? UserId, string State);

    public void Start(HttpContext http, string purpose, string? userId, string? state)
    {
        var handle = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
        cache.Set(Key(handle), new Entry(purpose, userId, state ?? ""), Lifetime);
        http.Response.Cookies.Append(CookieName, handle, new CookieOptions
        {
            HttpOnly = true, IsEssential = true, SameSite = SameSiteMode.Strict, Secure = http.Request.IsHttps, Path = "/account", MaxAge = Lifetime,
        });
    }

    /// <summary>The state of the pending ceremony for <paramref name="purpose"/> (and <paramref name="userId"/>), removed so it works once.</summary>
    public string? Take(HttpContext http, string purpose, string? userId)
    {
        if (!http.Request.Cookies.TryGetValue(CookieName, out var handle) || handle is not { Length: 48 }) return null;
        http.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/account" });
        if (!cache.TryGetValue(Key(handle), out Entry? entry) || entry is null) return null;
        cache.Remove(Key(handle));
        return entry.Purpose == purpose && entry.UserId == userId ? entry.State : null;
    }

    private static string Key(string handle) => "passkey-ceremony:" + handle;
}

/// <summary>
/// The JSON endpoints of passkeys (docs/SECURITY.md, "Passkeys"), called by <c>js/passkeys.js</c>: sign-in without a password, the passkey as
/// second factor, adding a passkey, and confirming the identity with a passkey. ASP.NET Core Identity creates the options and verifies the
/// responses (challenge, origin, relying party, signature, user verification); the state lives in <see cref="PasskeyCeremonies"/>. Every
/// request needs <c>X-Requested-With: ContextIndex</c> and JSON (no cross-site form posts), the anonymous ones share the sign-in rate limit.
/// </summary>
public static class PasskeyEndpoints
{
    public const string SignInPurpose = "sign-in";
    public const string SecondFactorPurpose = "second-factor";
    public const string RegisterPurpose = "register";
    public const string ReauthenticatePurpose = "reauthenticate";

    public sealed record CredentialRequest(JsonElement Credential, string? ReturnUrl, bool Remember, string? Name, string? Token, string? Password);
    public sealed record ProofRequest(string? Token, string? Password);

    public static void MapPasskeyEndpoints(this RouteGroupBuilder account)
    {
        var passkeys = account.MapGroup("/passkeys").AddEndpointFilter<CsrfHeaderFilter>();

        // Sign-in without a user name or password (discoverable passkeys).
        passkeys.MapPost("/sign-in/options", async (HttpContext http, IPasskeyHandler<ApplicationUser> handler, PasskeyCeremonies ceremonies) =>
        {
            if (await UnavailableAsync(http) is { } unavailable) return unavailable;
            var options = await handler.MakeRequestOptionsAsync(null, http);
            ceremonies.Start(http, SignInPurpose, null, options.AssertionState);
            return Results.Content(options.RequestOptionsJson, "application/json");
        }).RequireRateLimiting(RateLimiting.AuthPolicy);

        passkeys.MapPost("/sign-in", async (HttpContext http, CredentialRequest request, IPasskeyHandler<ApplicationUser> handler, PasskeyCeremonies ceremonies,
            UserManager<ApplicationUser> users, IAuditLog audit) =>
        {
            if (await UnavailableAsync(http) is { } unavailable) return unavailable;
            var state = ceremonies.Take(http, SignInPurpose, null);
            var result = state is null ? null : await handler.PerformAssertionAsync(new PasskeyAssertionContext { HttpContext = http, CredentialJson = request.Credential.GetRawText(), AssertionState = state });
            if (result is not { Succeeded: true } || result.User is not { } user || !user.IsEnabled || user.ExternalProvider is not null || await users.IsLockedOutAsync(user))
            {
                await audit.WriteAsync(new AuditEvent { Actor = result?.User?.UserName ?? "?", ActorId = result?.User?.Id, Action = "login.failed", Success = false,
                    Details = "passkey: " + (state is null ? "no pending sign-in (expired or used)" : result is { Succeeded: true } ? "account disabled, external or locked out" : Reason(result?.Failure)) });
                return Failed();
            }
            await users.AddOrUpdatePasskeyAsync(user, result.Passkey);
            await SignInFlow.CompleteAsync(http, user, "passkey", null, remember: false);
            return Results.Json(new { redirect = AccountEndpoints.SafeReturnUrl(request.ReturnUrl) });
        }).Audited("login.failed").RequireRateLimiting(RateLimiting.AuthPolicy);

        // The passkey as second factor after the password (or a sign-in link).
        passkeys.MapPost("/two-factor/options", async (HttpContext http, IPasskeyHandler<ApplicationUser> handler, PasskeyCeremonies ceremonies) =>
        {
            if (await UnavailableAsync(http) is { } unavailable) return unavailable;
            if (await SignInFlow.ReadTicketAsync(http) is not { } ticket) return Results.Json(new { error = "expired" }, statusCode: StatusCodes.Status401Unauthorized);
            var options = await handler.MakeRequestOptionsAsync(ticket.User, http);
            ceremonies.Start(http, SecondFactorPurpose, ticket.User.Id, options.AssertionState);
            return Results.Content(options.RequestOptionsJson, "application/json");
        }).RequireRateLimiting(RateLimiting.AuthPolicy);

        passkeys.MapPost("/two-factor", async (HttpContext http, CredentialRequest request, IPasskeyHandler<ApplicationUser> handler, PasskeyCeremonies ceremonies,
            UserManager<ApplicationUser> users, SecondFactorService factors, AccountThrottles throttles) =>
        {
            if (await UnavailableAsync(http) is { } unavailable) return unavailable;
            if (await SignInFlow.ReadTicketAsync(http) is not { } ticket) return Results.Json(new { error = "expired" }, statusCode: StatusCodes.Status401Unauthorized);
            if (!throttles.SecondFactor.Allows(ticket.User.Id, DateTimeOffset.UtcNow))
            {
                await factors.PasskeyFailedAsync(ticket.User, "too many wrong codes (5 in 15 minutes)", http.RequestAborted);
                await SignInFlow.ClearTicketAsync(http);
                return Results.Json(new { redirect = "/account/login?error=throttled" });
            }
            var state = ceremonies.Take(http, SecondFactorPurpose, ticket.User.Id);
            var result = state is null ? null : await handler.PerformAssertionAsync(new PasskeyAssertionContext { HttpContext = http, CredentialJson = request.Credential.GetRawText(), AssertionState = state });
            if (result is not { Succeeded: true } || result.User?.Id != ticket.User.Id)
            {
                await factors.PasskeyFailedAsync(ticket.User, state is null ? "no pending passkey check (expired or used)" : Reason(result?.Failure), http.RequestAborted);
                return Failed();
            }
            await users.AddOrUpdatePasskeyAsync(ticket.User, result.Passkey);
            throttles.SecondFactor.Reset(ticket.User.Id);
            await SignInFlow.CompleteAsync(http, ticket.User, ticket.FirstFactor, SignInMethodKinds.Passkey, request.Remember);
            return Results.Json(new { redirect = ticket.ReturnUrl });
        }).Audited("login.second-factor-failed").RequireRateLimiting(RateLimiting.AuthPolicy);

        // Adding a passkey (profile or required setup): a confirmation of identity first.
        passkeys.MapPost("/register/options", async (HttpContext http, ProofRequest request, IPasskeyHandler<ApplicationUser> handler, PasskeyCeremonies ceremonies,
            SignInMethodService methods, UserManager<ApplicationUser> users, SignInPolicyStore policies) =>
        {
            if (await UnavailableAsync(http) is { } unavailable) return unavailable;
            var scope = (await http.GetAccessScopeAsync()) with { Channel = "ui" };
            var user = await users.GetUserAsync(http.User);
            if (user is null || user.ExternalProvider is not null) return Results.Json(new { error = "external" }, statusCode: StatusCodes.Status400BadRequest);
            if (await ProofAsync(http, methods, scope, request.Token, request.Password) is not { } proof) return Results.Json(new { error = "proof" }, statusCode: StatusCodes.Status400BadRequest);
            try
            {
                if (!(await policies.GetAsync(http.RequestAborted)).AllowPasskeys) throw ValidationException.For("kind", Core.Text.ServiceMessages.SignInMethodNotAllowed);
            }
            catch (ValidationException ex)
            {
                return Results.Json(new { error = "invalid", message = ex.Errors.Values.SelectMany(v => v).FirstOrDefault() }, statusCode: StatusCodes.Status400BadRequest);
            }
            var options = await handler.MakeCreationOptionsAsync(new PasskeyUserEntity { Id = user.Id, Name = user.UserName!, DisplayName = string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName! : user.DisplayName }, http);
            ceremonies.Start(http, RegisterPurpose, user.Id, options.AttestationState);
            return Results.Json(new { options = JsonDocument.Parse(options.CreationOptionsJson).RootElement, token = proof.Token });
        }).RequireAuthorization(Modules.Identity.Policies.Interactive);

        passkeys.MapPost("/register", async (HttpContext http, CredentialRequest request, IPasskeyHandler<ApplicationUser> handler, PasskeyCeremonies ceremonies,
            SignInMethodService methods, UserManager<ApplicationUser> users, IAuditLog audit, IStringLocalizer<SharedResource> localizer) =>
        {
            if (await UnavailableAsync(http) is { } unavailable) return unavailable;
            var scope = (await http.GetAccessScopeAsync()) with { Channel = "ui" };
            var user = await users.GetUserAsync(http.User);
            if (user is null) return Results.Unauthorized();
            var proof = SignInFlow.Proof(http.User, request.Token);
            if (methods.ProofValidUntil(scope, proof) is null) return Results.Json(new { error = "proof" }, statusCode: StatusCodes.Status400BadRequest);
            var state = ceremonies.Take(http, RegisterPurpose, user.Id);
            var result = state is null ? null : await handler.PerformAttestationAsync(new PasskeyAttestationContext { HttpContext = http, CredentialJson = request.Credential.GetRawText(), AttestationState = state });
            if (result is not { Succeeded: true } || result.UserEntity.Id != user.Id)
            {
                await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = user.Id, Action = "user.sign-in-method-add-failed", Target = user.UserName, Success = false,
                    Details = $"kind=passkey; {(state is null ? "no pending registration (expired or used)" : Reason(result?.Failure))}" });
                return Failed();
            }
            try
            {
                await methods.AddPasskeyAsync(scope, user, result.Passkey, request.Name, http.RequestAborted);
            }
            catch (ValidationException ex)
            {
                return Results.Json(new { error = "invalid", message = ex.Errors.Values.SelectMany(v => v).Select(m => localizer.Localize(m)).FirstOrDefault() },
                    statusCode: StatusCodes.Status400BadRequest);
            }
            return Results.Json(new { ok = true });
        }).Audited("user.sign-in-method-add-failed").RequireAuthorization(Modules.Identity.Policies.Interactive);

        // Confirming the identity with a passkey (the profile's changes of sign-in methods).
        passkeys.MapPost("/reauthenticate/options", async (HttpContext http, IPasskeyHandler<ApplicationUser> handler, PasskeyCeremonies ceremonies, UserManager<ApplicationUser> users) =>
        {
            if (await UnavailableAsync(http) is { } unavailable) return unavailable;
            var user = await users.GetUserAsync(http.User);
            if (user is null || user.ExternalProvider is not null) return Results.Json(new { error = "external" }, statusCode: StatusCodes.Status400BadRequest);
            var options = await handler.MakeRequestOptionsAsync(user, http);
            ceremonies.Start(http, ReauthenticatePurpose, user.Id, options.AssertionState);
            return Results.Content(options.RequestOptionsJson, "application/json");
        }).RequireAuthorization(Modules.Identity.Policies.Interactive);

        passkeys.MapPost("/reauthenticate", async (HttpContext http, CredentialRequest request, IPasskeyHandler<ApplicationUser> handler, PasskeyCeremonies ceremonies,
            SignInMethodService methods, UserManager<ApplicationUser> users, IAuditLog audit) =>
        {
            if (await UnavailableAsync(http) is { } unavailable) return unavailable;
            var user = await users.GetUserAsync(http.User);
            if (user is null) return Results.Unauthorized();
            var state = ceremonies.Take(http, ReauthenticatePurpose, user.Id);
            var result = state is null ? null : await handler.PerformAssertionAsync(new PasskeyAssertionContext { HttpContext = http, CredentialJson = request.Credential.GetRawText(), AssertionState = state });
            if (result is not { Succeeded: true } || result.User?.Id != user.Id)
            {
                await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.reauthentication-failed", Target = user.UserName, Success = false,
                    Details = $"passkey: {(state is null ? "no pending check (expired or used)" : Reason(result?.Failure))}" });
                return Failed();
            }
            await users.AddOrUpdatePasskeyAsync(user, result.Passkey);
            var (token, until) = await methods.ConfirmedWithPasskeyAsync(user, http.RequestAborted);
            return Results.Json(new { token, validUntil = until });
        }).Audited("user.reauthentication-failed").RequireAuthorization(Modules.Identity.Policies.Interactive);
    }

    private static IResult Failed() => Results.Json(new { error = "failed" }, statusCode: StatusCodes.Status400BadRequest);

    /// <summary>The verification failure for the audit (Identity's message names the check, never key material).</summary>
    private static string Reason(PasskeyException? failure) => "verification failed: " + (failure?.Message is { Length: > 0 } message ? (message.Length > 300 ? message[..300] : message) : "unknown");

    /// <summary>Passkeys switched off, or a request where browsers do not offer them: 404 with the reason.</summary>
    private static async Task<IResult?> UnavailableAsync(HttpContext http)
    {
        var options = http.RequestServices.GetRequiredService<ContextIndexOptions>();
        if (!(await http.RequestServices.GetRequiredService<SignInPolicyStore>().GetAsync(http.RequestAborted)).AllowPasskeys)
            return Results.Json(new { error = "disabled" }, statusCode: StatusCodes.Status404NotFound);
        return PasskeyEnvironment.Problem(http, options) is { } problem
            ? Results.Json(new { error = "environment", problem = problem.ToString() }, statusCode: StatusCodes.Status400BadRequest) : null;
    }

    /// <summary>A recent sign-in, a token, or the current password (checked and limited like a password change).</summary>
    private static async Task<SignInProof?> ProofAsync(HttpContext http, SignInMethodService methods, AccessScope scope, string? token, string? password)
    {
        var proof = SignInFlow.Proof(http.User, token);
        if (methods.ProofValidUntil(scope, proof) is not null) return proof;
        if (string.IsNullOrEmpty(password)) return null;
        try
        {
            var (confirmed, _) = await methods.ConfirmPasswordAsync(scope, password, http.RequestAborted);
            return SignInFlow.Proof(http.User, confirmed);
        }
        catch (ValidationException)
        {
            return null;
        }
    }
}
