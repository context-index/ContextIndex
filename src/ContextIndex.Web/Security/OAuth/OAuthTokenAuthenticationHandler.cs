// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ContextIndex.Web.Security.OAuth;

/// <summary>
/// Authenticates OAuth access tokens issued by the embedded authorization server. OpenIddict validates signature,
/// encryption, lifetime, issuer and the token/authorization entries (revocation); this handler additionally requires the
/// MCP resource as audience and the <c>contextindex.read</c> scope, and re-validates the user (exists, enabled, not
/// locked out, unchanged security stamp). The resulting principal carries no roles: tokens read knowledge only, except that a token with the
/// <c>mcp:write</c> scope may run plugin MCP tools that change data, within the user's own manage rights (MCP only).
/// </summary>
public sealed class OAuthTokenAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IIdentityDb db,
    ContextIndexOptions settings)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string AuthMethod = "oauth";
    public const string ClientIdClaim = "contextindex:oauth_client";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var result = await Context.AuthenticateAsync(OAuthServerRegistration.ValidationScheme);
        if (result.None) return AuthenticateResult.NoResult();
        if (!result.Succeeded || result.Principal is null) return AuthenticateResult.Fail(result.Failure?.Message ?? "Invalid access token.");
        var token = result.Principal;

        var resource = OAuthUris.McpResource(Request, settings);
        if (!token.GetAudiences().Any(a => OAuthUris.SameResource(a, resource)))
            return AuthenticateResult.Fail("The access token was not issued for this resource.");
        if (!token.HasScope(OAuthConstants.ReadScope))
            return AuthenticateResult.Fail("The access token lacks the contextindex.read scope.");

        var subject = token.GetClaim(Claims.Subject);
        if (string.IsNullOrEmpty(subject)) return AuthenticateResult.Fail("The access token has no subject.");
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == subject, Context.RequestAborted);
        if (!IsUsable(user, token.GetClaim(OAuthConstants.SecurityStampClaim)))
            return AuthenticateResult.Fail("The user of this access token is disabled, deleted or changed credentials.");

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user!.Id),
            new(ClaimTypes.Name, user.UserName ?? user.Id),
            new(ContextIndexClaims.AuthMethod, AuthMethod),
            new(ContextIndexClaims.Channel, Request.Path.StartsWithSegments(OAuthConstants.McpPath) ? "mcp" : "api"),
        };
        if (token.GetClaim(Claims.ClientId) is { Length: > 0 } clientId) claims.Add(new Claim(ClientIdClaim, clientId));
        if (token.HasScope(OAuthConstants.McpWriteScope)) claims.Add(new Claim(ContextIndexClaims.OAuthScope, OAuthConstants.McpWriteScope));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Scheme.Name, ClaimTypes.Name, ClaimTypes.Role));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        var metadata = OAuthUris.BaseUrl(Request, settings) + "/.well-known/oauth-protected-resource" + OAuthConstants.McpPath;
        Response.Headers.Append("WWW-Authenticate",
            $"Bearer error=\"invalid_token\", error_description=\"The access token is invalid, expired or revoked.\", resource_metadata=\"{metadata}\"");
        return Task.CompletedTask;
    }

    /// <summary>True when the user may (still) use delegated tokens issued with the given security stamp hash.</summary>
    public static bool IsUsable(ApplicationUser? user, string? stampHash) =>
        user is not null && user.IsEnabled && !(user.LockoutEnd > DateTimeOffset.UtcNow)
        && !string.IsNullOrEmpty(stampHash) && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(stampHash), Encoding.ASCII.GetBytes(StampHash(user.SecurityStamp)));

    /// <summary>Non-reversible fingerprint of the security stamp (the stamp itself is used by Identity token providers).</summary>
    public static string StampHash(string? stamp) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("contextindex-oauth:" + (stamp ?? ""))))[..32];
}
