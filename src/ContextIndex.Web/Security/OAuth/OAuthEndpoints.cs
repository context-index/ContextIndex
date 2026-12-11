// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Immutable;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Api;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ContextIndex.Web.Security.OAuth;

public sealed record DynamicClientRegistrationRequest(
    [property: JsonPropertyName("redirect_uris")] string[]? RedirectUris,
    [property: JsonPropertyName("client_name")] string? ClientName,
    [property: JsonPropertyName("token_endpoint_auth_method")] string? TokenEndpointAuthMethod,
    [property: JsonPropertyName("grant_types")] string[]? GrantTypes,
    [property: JsonPropertyName("response_types")] string[]? ResponseTypes,
    [property: JsonPropertyName("scope")] string? Scope);

/// <summary>Authorization (with consent), token, dynamic registration and client administration endpoints.</summary>
public static class OAuthEndpoints
{
    public const string ConsentPath = "/account/consent";
    public const string DecisionField = "ci_decision";

    public static void MapOAuthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapMethods("/connect/authorize", [HttpMethods.Get, HttpMethods.Post], AuthorizeAsync)
            .AllowAnonymous().RequireRateLimiting("oauth").ExcludeFromDescription();
        app.MapPost("/connect/token", TokenAsync).AllowAnonymous().RequireRateLimiting("oauth").ExcludeFromDescription();
        // Handled by OpenIddict before routing completes; mapped so the rate limiter applies.
        app.MapPost("/connect/revoke", () => Results.BadRequest()).AllowAnonymous().RequireRateLimiting("oauth").ExcludeFromDescription();
        app.MapPost("/connect/register", RegisterAsync).AllowAnonymous().RequireRateLimiting("auth").DisableAntiforgery().ExcludeFromDescription();

        var admin = app.MapGroup("/api/v1/admin/oauth-clients").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api").WithTags("Administration").WithProblemResponses();
        admin.MapGet("", async (HttpContext http, OAuthClientService clients) =>
            Results.Ok(await clients.ListAsync(await http.GetAccessScopeAsync(), http.RequestAborted))).WithSummary("Registered OAuth clients.").Produces<IReadOnlyList<OAuthClientSummary>>();
        admin.MapGet("/{clientId}", async (HttpContext http, OAuthClientService clients, string clientId) =>
            await clients.GetAsync(await http.GetAccessScopeAsync(), clientId, http.RequestAborted) is { } client ? Results.Ok(client) : Results.NotFound())
            .WithSummary("One registered OAuth client.").Produces<OAuthClientSummary>();
        admin.MapPost("", async (HttpContext http, OAuthClientService clients, OAuthClientRequest request) =>
            {
                var created = await clients.CreateAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted);
                return Results.Created($"/api/v1/admin/oauth-clients/{Uri.EscapeDataString(created.ClientId)}", created);
            }).Audited("oauth.client-created").WithSummary("Register a public OAuth client (PKCE, authorization code + refresh token; read scope, mcp:write only with the user's consent).").Produces<OAuthClientSummary>(StatusCodes.Status201Created);
        admin.MapPut("/{clientId}", async (HttpContext http, OAuthClientService clients, string clientId, OAuthClientRequest request) =>
            Results.Ok(await clients.UpdateAsync(await http.GetAccessScopeAsync(), clientId, request, http.RequestAborted)))
            .Audited("oauth.client-updated").WithSummary("Update a client's display name and redirect URIs.").Produces<OAuthClientSummary>();
        admin.MapDelete("/{clientId}", async (HttpContext http, OAuthClientService clients, string clientId) =>
            {
                await clients.DeleteAsync(await http.GetAccessScopeAsync(), clientId, http.RequestAborted);
                return Results.NoContent();
            }).Audited("oauth.client-deleted").WithSummary("Delete a client and revoke its consents and tokens.").Produces(StatusCodes.Status204NoContent);
    }

    // ------------------------------------------------------------------ authorization endpoint (passthrough)

    private static async Task<IResult> AuthorizeAsync(HttpContext http, ContextIndexOptions options, UserManager<ApplicationUser> users,
        IOpenIddictApplicationManager applications, IOpenIddictAuthorizationManager authorizations, IAntiforgery antiforgery, IAuditLog audit)
    {
        var request = http.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");

        // Only interactive (cookie) sessions can grant consent; API keys or tokens never reach this endpoint as a user.
        var session = await http.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!session.Succeeded || session.Principal is null || request.HasPromptValue(PromptValues.Login))
        {
            if (request.HasPromptValue(PromptValues.None)) return Reject(Errors.LoginRequired, "The user is not signed in.");
            var parameters = ParametersWithout(http, PromptValues.Login);
            return Results.Challenge(new AuthenticationProperties { RedirectUri = "/connect/authorize" + QueryString.Create(parameters) },
                [IdentityConstants.ApplicationScheme]);
        }

        var user = await users.GetUserAsync(session.Principal);
        if (user is null || !user.IsEnabled || user.LockoutEnd > DateTimeOffset.UtcNow)
            return Reject(Errors.AccessDenied, "The user account is not active.");
        var application = await applications.FindByClientIdAsync(request.ClientId!) ?? throw new InvalidOperationException("Unknown client.");
        var applicationId = await applications.GetIdAsync(application);
        var clientId = request.ClientId!;

        // RFC 8707: the only protected resource is this server's MCP endpoint (also used by the read API).
        var resource = OAuthUris.McpResource(http.Request, options);
        var requestedResources = request.GetResources();
        if (requestedResources.Any(r => !OAuthUris.SameResource(r, resource)))
            return Reject(Errors.InvalidTarget, "The requested resource is not served by this authorization server.");

        var scopes = EffectiveScopes(request.GetScopes());

        // A consent decision posted from the consent page (antiforgery protected).
        if (HttpMethods.IsPost(http.Request.Method) && http.Request.HasFormContentType && http.Request.Form.ContainsKey(DecisionField))
        {
            if (!await antiforgery.IsRequestValidAsync(http)) return Results.BadRequest("Invalid antiforgery token.");
            if (!string.Equals(http.Request.Form[DecisionField], "approve", StringComparison.Ordinal))
            {
                await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "oauth.consent-denied", Target = clientId });
                return Reject(Errors.AccessDenied, "The user denied the authorization request.");
            }
            var principal = CreatePrincipal(user, scopes, resource);
            var authorization = await authorizations.CreateAsync(principal, user.Id, applicationId!, AuthorizationTypes.Permanent, scopes);
            principal.SetAuthorizationId(await authorizations.GetIdAsync(authorization));
            await audit.WriteAsync(new AuditEvent
            {
                Actor = user.UserName!, ActorId = user.Id, Action = "oauth.consent-granted", Target = clientId, Details = "scopes: " + string.Join(" ", scopes),
            });
            // Feature usage: how often users let an OAuth client change data through plugin MCP tools (feature:oauth.consent.mcp-write).
            if (scopes.Contains(OAuthConstants.McpWriteScope))
                http.RequestServices.GetService<ContextIndex.Core.Usage.FeatureUsageCounters>()?.Count(ContextIndex.Core.Usage.FeatureUsageKeys.Feature, "oauth.consent.mcp-write");
            return await IssueCodeAsync(principal, user, clientId, audit);
        }

        // Remembered consent: a valid permanent authorization covering the requested scopes. Self-registered (dynamic) clients always ask:
        // anyone can register one, and the sign-in page never allows their redirect origin in form-action (see AuthorizationRedirectOriginAsync).
        var existing = new List<object>();
        await foreach (var item in authorizations.FindAsync(user.Id, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, scopes)) existing.Add(item);
        if (existing.Count > 0 && !request.HasPromptValue(PromptValues.Consent) && !await IsDynamicAsync(applications, application, http.RequestAborted))
        {
            var principal = CreatePrincipal(user, scopes, resource);
            principal.SetAuthorizationId(await authorizations.GetIdAsync(existing[^1]));
            return await IssueCodeAsync(principal, user, clientId, audit);
        }
        if (request.HasPromptValue(PromptValues.None)) return Reject(Errors.ConsentRequired, "Interactive consent is required.");

        return Results.Redirect(ConsentPath + QueryString.Create(ParametersWithout(http, PromptValues.Consent)));
    }

    private static async Task<IResult> IssueCodeAsync(ClaimsPrincipal principal, ApplicationUser user, string clientId, IAuditLog audit)
    {
        await audit.WriteAsync(new AuditEvent
        {
            Actor = user.UserName!, ActorId = user.Id, Action = "oauth.code-issued", Target = clientId, Details = "scopes: " + string.Join(" ", principal.GetScopes()),
        });
        return Results.SignIn(principal, properties: null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    // ------------------------------------------------------------------ token endpoint (passthrough)

    private static async Task<IResult> TokenAsync(HttpContext http, ContextIndexOptions options, UserManager<ApplicationUser> users, IAuditLog audit)
    {
        var request = http.GetOpenIddictServerRequest() ?? throw new InvalidOperationException("The OpenID Connect request cannot be retrieved.");
        if (!request.IsAuthorizationCodeGrantType() && !request.IsRefreshTokenGrantType())
            return Reject(Errors.UnsupportedGrantType, "The grant type is not supported.");

        // The principal stored in the authorization code or refresh token (already validated by OpenIddict).
        var result = await http.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        if (!result.Succeeded || result.Principal is null) return Reject(Errors.InvalidGrant, "The token is no longer valid.");
        var stored = result.Principal;
        var user = await users.FindByIdAsync(stored.GetClaim(Claims.Subject) ?? "");
        if (!OAuthTokenAuthenticationHandler.IsUsable(user, stored.GetClaim(OAuthConstants.SecurityStampClaim)))
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = user?.UserName ?? stored.GetClaim(Claims.Subject) ?? "?", ActorId = user?.Id, Action = "oauth.token-rejected", Success = false,
                Target = request.ClientId, Details = "user disabled, deleted, locked out or credentials changed",
            });
            return Reject(Errors.InvalidGrant, "The user is no longer allowed to use this grant.");
        }

        var resource = OAuthUris.McpResource(http.Request, options);
        if (request.GetResources().Any(r => !OAuthUris.SameResource(r, resource)) || !stored.GetResources().Any(r => OAuthUris.SameResource(r, resource)))
            return Reject(Errors.InvalidTarget, "The requested resource is not served by this authorization server.");

        var identity = new ClaimsIdentity(stored.Claims, TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Name, user!.UserName).SetClaim(Claims.PreferredUsername, user.UserName);
        identity.SetDestinations(GetDestinations);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = user.UserName!, ActorId = user.Id, Action = "oauth.token-issued", Target = request.ClientId,
            Details = "grant: " + request.GrantType,
        });
        return Results.SignIn(new ClaimsPrincipal(identity), properties: null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    // ------------------------------------------------------------------ RFC 7591 dynamic client registration

    private static async Task<IResult> RegisterAsync(HttpContext http, ContextIndexOptions options, OAuthClientService clients)
    {
        if (!options.OAuth.Enabled || !options.RemoteMcp.AllowDynamicClientRegistration) return Results.NotFound();
        DynamicClientRegistrationRequest? body;
        try
        {
            body = await http.Request.ReadFromJsonAsync<DynamicClientRegistrationRequest>(http.RequestAborted);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or BadHttpRequestException)
        {
            return RegistrationError("invalid_client_metadata", "The request body must be a JSON client metadata document.");
        }
        if (body is null) return RegistrationError("invalid_client_metadata", "Client metadata is required.");
        if (body.TokenEndpointAuthMethod is not (null or "none"))
            return RegistrationError("invalid_client_metadata", "Only public clients (token_endpoint_auth_method=none) can be registered.");
        if (body.GrantTypes is { Length: > 0 } grants && grants.Any(g => g is not (GrantTypes.AuthorizationCode or GrantTypes.RefreshToken)))
            return RegistrationError("invalid_client_metadata", "Only the authorization_code and refresh_token grant types are supported.");
        if (body.ResponseTypes is { Length: > 0 } responses && responses.Any(r => r != ResponseTypes.Code))
            return RegistrationError("invalid_client_metadata", "Only the code response type is supported.");
        var name = string.IsNullOrWhiteSpace(body.ClientName) ? "MCP client" : body.ClientName.Trim();
        if (name.Length > 100) name = name[..100];
        try
        {
            var client = await clients.RegisterDynamicAsync(new OAuthClientRequest(null, name, body.RedirectUris ?? []), http.RequestAborted);
            return Results.Json(new Dictionary<string, object?>
            {
                ["client_id"] = client.ClientId,
                ["client_id_issued_at"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                ["client_name"] = client.DisplayName,
                ["redirect_uris"] = client.RedirectUris,
                ["grant_types"] = new[] { GrantTypes.AuthorizationCode, GrantTypes.RefreshToken },
                ["response_types"] = new[] { ResponseTypes.Code },
                ["token_endpoint_auth_method"] = "none",
                ["scope"] = string.Join(' ', OAuthConstants.SupportedScopes),
            }, statusCode: StatusCodes.Status201Created);
        }
        catch (ValidationException ex)
        {
            return RegistrationError("invalid_redirect_uri", string.Join(" ", ex.Errors.SelectMany(e => e.Value)));
        }
    }

    private static IResult RegistrationError(string error, string description) =>
        Results.Json(new Dictionary<string, string> { ["error"] = error, ["error_description"] = description }, statusCode: StatusCodes.Status400BadRequest);

    // ------------------------------------------------------------------ helpers

    /// <summary>Supported scopes among the requested ones; the read scope is implied when none is requested.</summary>
    internal static ImmutableArray<string> EffectiveScopes(ImmutableArray<string> requested)
    {
        var scopes = requested.Where(OAuthConstants.SupportedScopes.Contains).Distinct(StringComparer.Ordinal).ToList();
        if (!scopes.Contains(OAuthConstants.ReadScope)) scopes.Add(OAuthConstants.ReadScope);
        return [.. scopes];
    }

    private static ClaimsPrincipal CreatePrincipal(ApplicationUser user, ImmutableArray<string> scopes, string resource)
    {
        var identity = new ClaimsIdentity(TokenValidationParameters.DefaultAuthenticationType, Claims.Name, Claims.Role);
        identity.SetClaim(Claims.Subject, user.Id)
            .SetClaim(Claims.Name, user.UserName)
            .SetClaim(Claims.PreferredUsername, user.UserName)
            .SetClaim(OAuthConstants.SecurityStampClaim, OAuthTokenAuthenticationHandler.StampHash(user.SecurityStamp));
        identity.SetScopes(scopes);
        identity.SetResources(resource);
        identity.SetDestinations(GetDestinations);
        return new ClaimsPrincipal(identity);
    }

    /// <summary>No roles or groups are ever placed in tokens; the name only reaches the ID token with the profile scope.</summary>
    private static IEnumerable<string> GetDestinations(Claim claim) => claim.Type switch
    {
        Claims.Name or Claims.PreferredUsername when claim.Subject?.HasScope(Scopes.Profile) == true => [Destinations.AccessToken, Destinations.IdentityToken],
        Claims.Name or Claims.PreferredUsername => [Destinations.AccessToken],
        OAuthConstants.SecurityStampClaim => [Destinations.AccessToken],
        _ => [Destinations.AccessToken],
    };

    private static IResult Reject(string error, string description) => Results.Forbid(
        new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
            [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = description,
        }),
        [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);

    /// <summary>The OAuth parameters of the current request (query or form), without antiforgery/decision fields and one prompt value.</summary>
    private static Dictionary<string, StringValues> ParametersWithout(HttpContext http, string promptToRemove)
    {
        var source = http.Request.HasFormContentType ? (IEnumerable<KeyValuePair<string, StringValues>>)http.Request.Form : http.Request.Query;
        var result = new Dictionary<string, StringValues>(StringComparer.Ordinal);
        foreach (var (key, value) in source)
        {
            if (key is "__RequestVerificationToken" or DecisionField) continue;
            if (key == Parameters.Prompt)
            {
                var remaining = string.Join(' ', value.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => p != promptToRemove));
                if (remaining.Length > 0) result[key] = remaining;
                continue;
            }
            result[key] = value;
        }
        return result;
    }

    /// <summary>A client created through dynamic client registration (anyone can create one when registration is enabled).</summary>
    private static async Task<bool> IsDynamicAsync(IOpenIddictApplicationManager applications, object application, CancellationToken cancellationToken)
    {
        var properties = await applications.GetPropertiesAsync(application, cancellationToken);
        return properties.TryGetValue(OAuthConstants.DynamicProperty, out var value) && value.ValueKind == JsonValueKind.True;
    }

    /// <summary>
    /// For the sign-in and consent pages of an authorization request: the origin of the client's redirect URI when it is
    /// registered for that client, so the CSP form-action directive permits the final redirect back to the client. The sign-in page
    /// does this only for clients an administrator registered: self-registered (dynamic) clients always pass the consent page,
    /// which is the only page whose form-action includes their origin.
    /// </summary>
    public static async Task<string?> AuthorizationRedirectOriginAsync(HttpContext http)
    {
        IQueryCollection? query = null;
        if (http.Request.Path.StartsWithSegments(ConsentPath)) query = http.Request.Query;
        else if (http.Request.Query["returnUrl"].ToString() is { Length: > 0 } returnUrl && returnUrl.StartsWith("/connect/authorize?", StringComparison.Ordinal))
            query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(returnUrl["/connect/authorize".Length..]) is var parsed ? new QueryCollection(parsed) : null;
        if (query is null) return null;
        var clientId = query[Parameters.ClientId].ToString();
        var redirectUri = query[Parameters.RedirectUri].ToString();
        if (clientId.Length is 0 or > 100 || redirectUri.Length is 0 or > 2000 || !Uri.TryCreate(redirectUri, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return null;
        var applications = http.RequestServices.GetService<IOpenIddictApplicationManager>();
        if (applications is null) return null;
        var application = await applications.FindByClientIdAsync(clientId, http.RequestAborted);
        if (application is null || !await applications.ValidateRedirectUriAsync(application, redirectUri, http.RequestAborted)) return null;
        if (!http.Request.Path.StartsWithSegments(ConsentPath) && await IsDynamicAsync(applications, application, http.RequestAborted)) return null;
        return uri.GetLeftPart(UriPartial.Authority);
    }
}
