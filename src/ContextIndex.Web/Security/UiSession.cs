// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Mcp;
using Microsoft.AspNetCore.Components.Authorization;

namespace ContextIndex.Web.Security;

/// <summary>
/// The signed-in user's permissions for the current Blazor circuit. The resolved scope is cached briefly and dropped when the circuit's
/// authentication state changes (the revalidating provider signs a circuit out after a password reset, role change or disable).
/// </summary>
public sealed class UiSession : IDisposable
{
    private readonly AuthenticationStateProvider authentication;
    private readonly IAccessScopeResolver resolver;
    // Page sections and shell components share the resolver and its scoped DbContext.
    private readonly SemaphoreSlim resolutionGate = new(1, 1);
    private long generation;
    private CachedScope? cached;

    private sealed record CachedScope(AccessScope Scope, DateTimeOffset ResolvedAt, long Generation);

    public UiSession(AuthenticationStateProvider authentication, IAccessScopeResolver resolver)
    {
        this.authentication = authentication;
        this.resolver = resolver;
        authentication.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    public async Task<AccessScope> GetScopeAsync(CancellationToken cancellationToken = default)
    {
        await this.resolutionGate.WaitAsync(cancellationToken);
        try
        {
            // An invalidation during a query must also invalidate its eventual cache entry.
            var version = Volatile.Read(ref this.generation);
            if (this.cached is { } entry && entry.Generation == version && DateTimeOffset.UtcNow - entry.ResolvedAt < TimeSpan.FromSeconds(30))
                return entry.Scope;

            var state = await this.authentication.GetAuthenticationStateAsync();
            var resolved = (await this.resolver.ResolveAsync(state.User, cancellationToken)) with { Channel = "ui" };
            this.cached = new CachedScope(resolved, DateTimeOffset.UtcNow, version);
            return resolved;
        }
        finally
        {
            this.resolutionGate.Release();
        }
    }

    public void Invalidate() => Interlocked.Increment(ref this.generation);

    private void OnAuthenticationStateChanged(Task<AuthenticationState> state) => Invalidate();

    public void Dispose() => authentication.AuthenticationStateChanged -= OnAuthenticationStateChanged;
}

/// <summary>Remote MCP (Streamable HTTP): the caller is the authenticated principal of the HTTP request.</summary>
public sealed class HttpMcpAccessContext(IHttpContextAccessor http, IAccessScopeResolver resolver) : IMcpAccessContext
{
    public async Task<AccessScope> GetScopeAsync(CancellationToken cancellationToken)
    {
        var user = http.HttpContext?.User ?? new ClaimsPrincipal();
        return (await resolver.ResolveAsync(user, cancellationToken)) with { Channel = "mcp" };
    }
}
