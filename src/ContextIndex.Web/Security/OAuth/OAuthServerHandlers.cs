// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using Microsoft.AspNetCore;
using ContextIndex.Infrastructure.Configuration;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ContextIndex.Web.Security.OAuth;

/// <summary>Writes an audit entry for every successful token revocation (RFC 7009).</summary>
public sealed class RevocationAuditHandler(IAuditLog audit) : IOpenIddictServerHandler<OpenIddictServerEvents.HandleRevocationRequestContext>
{
    public async ValueTask HandleAsync(OpenIddictServerEvents.HandleRevocationRequestContext context)
    {
        if (context.IsRejected) return;
        var principal = context.GenericTokenPrincipal;
        await audit.WriteAsync(new AuditEvent
        {
            Actor = principal?.GetClaim(Claims.Name) ?? principal?.GetClaim(Claims.Subject) ?? context.Request.ClientId ?? "?",
            ActorId = principal?.GetClaim(Claims.Subject),
            Action = "oauth.token-revoked",
            Target = context.Request.ClientId,
            Details = "token type: " + (principal?.GetTokenType() ?? "unknown"),
        });
    }
}

/// <summary>
/// Every client of the embedded server is public (PKCE, no client secret: administrators' clients and dynamically registered ones),
/// so the token and revocation endpoints authenticate clients with <c>none</c> (RFC 8414). OpenIddict lists only its secret-based
/// methods, which no ContextIndex client can use: MCP clients that pick a method from the metadata found no usable one.
/// </summary>
public sealed class PublicClientMetadataHandler : IOpenIddictServerHandler<OpenIddictServerEvents.ApplyConfigurationResponseContext>
{
    public const string None = "none";

    public ValueTask HandleAsync(OpenIddictServerEvents.ApplyConfigurationResponseContext context)
    {
        if (context.Response is not { } response) return ValueTask.CompletedTask;
        foreach (var name in new[] { Metadata.TokenEndpointAuthMethodsSupported, Metadata.RevocationEndpointAuthMethodsSupported })
            if (response.HasParameter(name)) response.SetParameter(name, new OpenIddictParameter(System.Collections.Immutable.ImmutableArray.Create<string?>(None)));
        return ValueTask.CompletedTask;
    }
}

/// <summary>Advertises the RFC 7591 registration endpoint in the discovery documents when dynamic registration is enabled.</summary>
public sealed class RegistrationEndpointMetadataHandler(ContextIndexOptions options) : IOpenIddictServerHandler<OpenIddictServerEvents.HandleConfigurationRequestContext>
{
    public ValueTask HandleAsync(OpenIddictServerEvents.HandleConfigurationRequestContext context)
    {
        if (options.RemoteMcp.AllowDynamicClientRegistration && context.Transaction.GetHttpRequest() is { } request)
            context.Metadata["registration_endpoint"] = OAuthUris.BaseUrl(request, options) + "/connect/register";
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// With <c>ContextIndex:PublicBaseUrl</c> every endpoint the discovery document publishes is under it, like the issuer: OpenIddict
/// builds them from the request's base address, whose host any client can choose.
/// </summary>
public sealed class PublicEndpointMetadataHandler(ContextIndexOptions options) : IOpenIddictServerHandler<OpenIddictServerEvents.ApplyConfigurationResponseContext>
{
    public ValueTask HandleAsync(OpenIddictServerEvents.ApplyConfigurationResponseContext context)
    {
        if (string.IsNullOrWhiteSpace(options.PublicBaseUrl) || context.BaseUri is not { } requestBase || context.Response is not { } response)
            return ValueTask.CompletedTask;
        var publicBase = new Uri(options.PublicBaseUrl.TrimEnd('/') + "/");
        foreach (var (name, value) in response.GetParameters().ToList())
        {
            if (name == OpenIddict.Abstractions.OpenIddictConstants.Metadata.Issuer) continue;
            if ((string?)value is { } text && Uri.TryCreate(text, UriKind.Absolute, out var uri) && requestBase.IsBaseOf(uri))
                response.SetParameter(name, new Uri(publicBase, requestBase.MakeRelativeUri(uri).ToString()).AbsoluteUri);
        }
        return ValueTask.CompletedTask;
    }
}
