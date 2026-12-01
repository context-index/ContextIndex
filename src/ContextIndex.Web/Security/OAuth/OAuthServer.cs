// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;
using OpenIddict.Server;
using OpenIddict.Validation.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ContextIndex.Web.Security.OAuth;

/// <summary>Constants of the embedded OAuth 2.1 authorization server.</summary>
public static class OAuthConstants
{
    /// <summary>Read-only knowledge access (search, documents, graph) through MCP and the read API.</summary>
    public const string ReadScope = "contextindex.read";
    /// <summary>
    /// The MCP tools of plugins that change data (extension point <c>mcp-tools</c>; the API key scope <c>mcp:write</c>): requested in addition to
    /// <see cref="ReadScope"/>, granted only with the user's explicit consent, and acting within the user's own manage rights on MCP only.
    /// </summary>
    public const string McpWriteScope = ContextIndex.Core.Security.ApiKeyScopes.McpWrite;
    /// <summary>Authentication scheme for OAuth bearer access tokens (wraps OpenIddict validation with ContextIndex checks).</summary>
    public const string TokenScheme = "ContextIndex.OAuth";
    /// <summary>MCP authentication scheme: serves RFC 9728 metadata and issues the <c>resource_metadata</c> challenge.</summary>
    public const string McpScheme = McpAuthenticationDefaults.AuthenticationScheme;
    /// <summary>Private claim: hash of the user's security stamp at issuance (password change, disable, role change invalidate tokens).</summary>
    public const string SecurityStampClaim = "ci_ss";
    /// <summary>Application property marking clients created through dynamic client registration.</summary>
    public const string DynamicProperty = "ci_dynamic";
    public const string CreatedAtProperty = "ci_created_at";
    public const string CreatedByProperty = "ci_created_by";
    public const string McpPath = "/mcp";

    public static readonly IReadOnlyList<string> SupportedScopes = [ReadScope, McpWriteScope, Scopes.OpenId, Scopes.Profile, Scopes.OfflineAccess];

    /// <summary>The scope permissions every client gets (all clients are public PKCE clients with the same rights).</summary>
    public static readonly IReadOnlyList<string> ClientScopePermissions =
        [Permissions.Prefixes.Scope + ReadScope, Permissions.Prefixes.Scope + McpWriteScope, Permissions.Scopes.Profile];
}

/// <summary>Resolves issuer and resource identifiers for the current request.</summary>
public static class OAuthUris
{
    /// <summary>Base URL (scheme://host[:port][/pathbase]) without trailing slash: the configured public URL or the request's.</summary>
    public static string BaseUrl(HttpRequest request, ContextIndexOptions options) =>
        !string.IsNullOrWhiteSpace(options.PublicBaseUrl)
            ? options.PublicBaseUrl.TrimEnd('/')
            : $"{request.Scheme}://{request.Host.ToUriComponent()}{request.PathBase}".TrimEnd('/');

    /// <summary>The issuer as published in the discovery document (OpenIddict always appends a trailing slash).</summary>
    public static string Issuer(HttpRequest request, ContextIndexOptions options) => BaseUrl(request, options) + "/";

    /// <summary>The protected resource (RFC 8707 resource indicator / token audience): the MCP endpoint URL.</summary>
    public static string McpResource(HttpRequest request, ContextIndexOptions options) => BaseUrl(request, options) + OAuthConstants.McpPath;

    /// <summary>Compares resource indicators (scheme and host case-insensitive, trailing slash ignored).</summary>
    public static bool SameResource(string? left, string right)
    {
        if (string.IsNullOrWhiteSpace(left)) return false;
        if (!Uri.TryCreate(left, UriKind.Absolute, out var a) || !Uri.TryCreate(right, UriKind.Absolute, out var b)) return false;
        if (!string.IsNullOrEmpty(a.Fragment) || !string.IsNullOrEmpty(a.Query)) return false;
        return string.Equals(a.Scheme, b.Scheme, StringComparison.OrdinalIgnoreCase)
               && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase)
               && a.Port == b.Port
               && string.Equals(a.AbsolutePath.TrimEnd('/'), b.AbsolutePath.TrimEnd('/'), StringComparison.Ordinal);
    }

    public const string PublicBaseUrlRequired =
        "The OAuth authorization server is unavailable: in central mode its issuer and resource must not be taken from the request's Host header. " +
        "Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and restart the server.";

    /// <summary>
    /// Central mode with the OAuth server on, but neither <c>ContextIndex:PublicBaseUrl</c> nor explicit <c>AllowedHosts</c> (anything but
    /// <c>*</c>): the issuer and the resource would come from the Host header of each request, which any client can choose. The OAuth
    /// endpoints are then refused (<see cref="OAuthTransportSecurityMiddleware"/>) and the server logs a warning at startup.
    /// </summary>
    public static bool IssuerWouldComeFromHostHeader(ContextIndexOptions options, IEnumerable<string>? allowedHosts) =>
        options.DeploymentMode == Core.Settings.DeploymentMode.Central && options.OAuth.Enabled && string.IsNullOrWhiteSpace(options.PublicBaseUrl)
        && (allowedHosts is null || !allowedHosts.Any(h => !string.IsNullOrWhiteSpace(h)) || allowedHosts.Any(h => h.Trim() == "*"));

    /// <summary>
    /// OAuth endpoints require HTTPS, except over loopback connections (local mode, developer machines) or when
    /// <c>ContextIndex:AllowInsecureHttp</c> is set (TLS terminated by a reverse proxy).
    /// </summary>
    public static bool IsTransportAllowed(HttpContext context, ContextIndexOptions options) =>
        context.Request.IsHttps || options.AllowInsecureHttp
        || context.Connection.RemoteIpAddress is { } remote && IPAddress.IsLoopback(remote);
}

public static class OAuthServerRegistration
{
    /// <summary>Registers OpenIddict (EF Core stores on the shared context, server, local validation) and the MCP metadata handler.</summary>
    public static void AddContextIndexOAuth(this IServiceCollection services, AuthenticationBuilder authentication, ContextIndexOptions options)
    {
        var oauth = options.OAuth;
        services.RestrictOpenIddictLogging();
        services.AddOpenIddict()
            .AddCore(o => o.UseEntityFrameworkCore().UseDbContext<ContextIndexDbContext>())
            .AddServer(o =>
            {
                o.SetAuthorizationEndpointUris("connect/authorize")
                    .SetTokenEndpointUris("connect/token")
                    .SetRevocationEndpointUris("connect/revoke");
                o.AllowAuthorizationCodeFlow().AllowRefreshTokenFlow();
                o.RequireProofKeyForCodeExchange();
                o.RegisterScopes([.. OAuthConstants.SupportedScopes]);
                o.SetAccessTokenLifetime(TimeSpan.FromMinutes(Math.Clamp(oauth.AccessTokenLifetimeMinutes, 5, 24 * 60)));
                o.SetRefreshTokenLifetime(TimeSpan.FromDays(Math.Clamp(oauth.RefreshTokenLifetimeDays, 1, 365)));
                o.SetAuthorizationCodeLifetime(TimeSpan.FromMinutes(2));
                if (!string.IsNullOrWhiteSpace(options.PublicBaseUrl)) o.SetIssuer(new Uri(options.PublicBaseUrl.TrimEnd('/') + "/"));
                // The protected resource (the MCP endpoint URL) depends on the host name unless PublicBaseUrl is set, so resource
                // indicators are validated by the authorization and token endpoints (OAuthEndpoints) instead of a static list.
                o.DisableResourceValidation().IgnoreResourcePermissions();
                o.Configure(server =>
                {
                    // OAuth 2.1 / MCP: only S256 code challenges.
                    server.CodeChallengeMethods.Clear();
                    server.CodeChallengeMethods.Add(CodeChallengeMethods.Sha256);
                });
                o.AddEventHandler<OpenIddictServerEvents.HandleRevocationRequestContext>(b =>
                    b.UseScopedHandler<RevocationAuditHandler>().SetOrder(int.MaxValue - 100_000));
                o.AddEventHandler<OpenIddictServerEvents.HandleConfigurationRequestContext>(b =>
                    b.UseSingletonHandler<RegistrationEndpointMetadataHandler>().SetOrder(int.MaxValue - 100_000));
                o.AddEventHandler<OpenIddictServerEvents.ApplyConfigurationResponseContext>(b =>
                    b.UseSingletonHandler<PublicClientMetadataHandler>().SetOrder(int.MinValue + 100_000));
                o.AddEventHandler<OpenIddictServerEvents.ApplyConfigurationResponseContext>(b =>
                    b.UseSingletonHandler<PublicEndpointMetadataHandler>().SetOrder(int.MinValue + 100_000));
                o.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough()
                    // Transport security is enforced by OAuthTransportSecurityMiddleware: HTTPS, loopback or AllowInsecureHttp.
                    .DisableTransportSecurityRequirement();
            })
            .AddValidation(o =>
            {
                o.UseLocalServer();
                o.UseAspNetCore();
                // Revoked tokens and revoked authorizations (consent withdrawn, client deleted) are rejected immediately.
                o.EnableTokenEntryValidation();
                o.EnableAuthorizationEntryValidation();
            });
        services.AddSingleton<IConfigureOptions<OpenIddictServerOptions>, OAuthKeyConfiguration>();
        services.AddScoped<OAuthClientService>();

        authentication.AddScheme<AuthenticationSchemeOptions, OAuthTokenAuthenticationHandler>(OAuthConstants.TokenScheme, null);
        authentication.AddMcp(OAuthConstants.McpScheme, "MCP", o =>
        {
            // The SDK forwards authentication to a "Bearer" (JWT) scheme by default; bearer tokens are routed to
            // TokenScheme by the policy scheme, so this scheme only serves metadata and challenges.
            o.ForwardAuthenticate = null;
            o.Events.OnResourceMetadataRequest = context =>
            {
                var request = context.HttpContext.Request;
                context.ResourceMetadata = new ProtectedResourceMetadata
                {
                    Resource = OAuthUris.McpResource(request, options),
                    AuthorizationServers = [OAuthUris.Issuer(request, options)],
                    ScopesSupported = [OAuthConstants.ReadScope, OAuthConstants.McpWriteScope],
                    BearerMethodsSupported = ["header"],
                    ResourceName = "ContextIndex",
                    ResourceDocumentation = OAuthUris.BaseUrl(request, options) + "/developers",
                };
                return Task.CompletedTask;
            };
        });
    }

    /// <summary>Validation scheme name used by <see cref="OAuthTokenAuthenticationHandler"/>.</summary>
    internal const string ValidationScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;
}

/// <summary>Rejects plain-HTTP OAuth requests from non-loopback clients unless AllowInsecureHttp is set.</summary>
public sealed class OAuthTransportSecurityMiddleware(RequestDelegate next, ContextIndexOptions options,
    IOptions<Microsoft.AspNetCore.HostFiltering.HostFilteringOptions> hosts)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var path = context.Request.Path;
        if ((path.StartsWithSegments("/connect") || path.StartsWithSegments("/.well-known"))
            && OAuthUris.IssuerWouldComeFromHostHeader(options, hosts.Value.AllowedHosts))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new { error = "temporarily_unavailable", error_description = OAuthUris.PublicBaseUrlRequired });
            return;
        }
        if ((path.StartsWithSegments("/connect") || path.StartsWithSegments("/.well-known")) && !OAuthUris.IsTransportAllowed(context, options))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { error = "invalid_request", error_description = "HTTPS is required." });
            return;
        }
        await next(context);
    }
}
