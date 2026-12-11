// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Claims;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Web.Security.OAuth;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace ContextIndex.Web.Security;

/// <summary>
/// Sets the audit actor of every HTTP request (<see cref="AuditContext"/>): the signed-in user (display name and id, resolved only when
/// the request audits something), the channel (api for /api, mcp for /mcp, ui otherwise), the credential (API key or OAuth client)
/// and the client address. Runs after authentication.
/// </summary>
public sealed class AuditContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        using (AuditContext.Begin(() => AuditActors.FromRequestAsync(context))) await next(context);
    }
}

/// <summary>
/// Sets the audit actor of every inbound activity of a Blazor circuit (UI events, JavaScript calls): the signed-in user of the circuit on
/// the ui channel, with the client address of the connection.
/// </summary>
public sealed class AuditCircuitHandler(UiSession session, IHttpContextAccessor http) : CircuitHandler
{
    private string? ipAddress;

    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        ipAddress = http.HttpContext?.Connection.RemoteIpAddress?.ToString() ?? ipAddress;
        return Task.CompletedTask;
    }

    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(Func<CircuitInboundActivityContext, Task> next) =>
        async context =>
        {
            using (AuditContext.Begin(ResolveAsync)) await next(context);
        };

    private async Task<AuditActor> ResolveAsync()
    {
        var scope = await session.GetScopeAsync();
        return scope.IsAuthenticated
            ? new AuditActor(AuditChannels.Ui, scope.DisplayName, scope.UserId, null, ipAddress)
            : new AuditActor(AuditChannels.Ui, "anonymous", null, null, ipAddress);
    }
}

/// <summary>The audit actor of an HTTP request.</summary>
public static class AuditActors
{
    public static async Task<AuditActor> FromRequestAsync(HttpContext context)
    {
        var path = context.Request.Path;
        var channel = path.StartsWithSegments("/mcp") ? AuditChannels.Mcp
            : path.StartsWithSegments(Core.ClientAgents.ClientAgentProtocol.BasePath) ? AuditChannels.Agent
            : path.StartsWithSegments("/api") ? AuditChannels.Api : AuditChannels.Ui;
        var ip = context.Connection.RemoteIpAddress?.ToString();
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true) return new AuditActor(channel, "anonymous", null, null, ip);
        var credential = user.FindFirstValue(ContextIndexClaims.AuthMethod) switch
        {
            "api_key" => "apikey:" + user.FindFirstValue(ContextIndexClaims.ApiKeyId),
            "oauth" => "oauth:" + (user.FindFirstValue(OAuthTokenAuthenticationHandler.ClientIdClaim) ?? "unknown"),
            ContextIndex.Api.DeviceTokenAuthentication.AuthMethod => "device:" + user.FindFirstValue(ContextIndexClaims.DeviceId),
            _ => null,
        };
        var resolver = context.RequestServices.GetService<IAccessScopeResolver>();
        var scope = resolver is null ? null : await resolver.ResolveAsync(user, CancellationToken.None);
        var id = scope?.UserId ?? user.FindFirstValue(ClaimTypes.NameIdentifier);
        var name = scope is { IsAuthenticated: true } ? scope.DisplayName : user.Identity?.Name ?? id ?? "unknown";
        return new AuditActor(channel, name, id, credential, ip);
    }
}
