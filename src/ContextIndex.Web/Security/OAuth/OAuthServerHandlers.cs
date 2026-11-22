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
