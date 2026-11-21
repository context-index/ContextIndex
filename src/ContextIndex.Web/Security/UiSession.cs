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
    private AccessScope? scope;
    private DateTimeOffset resolvedAt;

    public UiSession(AuthenticationStateProvider authentication, IAccessScopeResolver resolver)
    {
        this.authentication = authentication;
        this.resolver = resolver;
        authentication.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    public async Task<AccessScope> GetScopeAsync(CancellationToken cancellationToken = default)
    {
        if (scope is not null && DateTimeOffset.UtcNow - resolvedAt < TimeSpan.FromSeconds(30)) return scope;
        var state = await authentication.GetAuthenticationStateAsync();
        scope = (await resolver.ResolveAsync(state.User, cancellationToken)) with { Channel = "ui" };
        resolvedAt = DateTimeOffset.UtcNow;
        return scope;
    }

    public void Invalidate() => scope = null;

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
