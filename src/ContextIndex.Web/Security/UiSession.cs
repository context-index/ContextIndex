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
    // The cache is one immutable entry, read and written as a whole: Invalidate() runs on the circuit's dispatcher while a resolution runs
    // on the thread pool (AppComponentBase.GetScopeAsync), and a page with many sections invalidates and resolves at the same time. Reading
    // the field twice ("is it set?", then "return it") let a concurrent Invalidate() hand out null (a NullReferenceException in
    // RequireAdministratorAsync when the Plugins page loaded its sections).
    private volatile CachedScope? cached;

    private sealed record CachedScope(AccessScope Scope, DateTimeOffset ResolvedAt);

    public UiSession(AuthenticationStateProvider authentication, IAccessScopeResolver resolver)
    {
        this.authentication = authentication;
        this.resolver = resolver;
        authentication.AuthenticationStateChanged += OnAuthenticationStateChanged;
    }

    public async Task<AccessScope> GetScopeAsync(CancellationToken cancellationToken = default)
    {
        if (cached is { } entry && DateTimeOffset.UtcNow - entry.ResolvedAt < TimeSpan.FromSeconds(30)) return entry.Scope;
        var state = await authentication.GetAuthenticationStateAsync();
        var resolved = (await resolver.ResolveAsync(state.User, cancellationToken)) with { Channel = "ui" };
        cached = new CachedScope(resolved, DateTimeOffset.UtcNow);
        return resolved;
    }

    public void Invalidate() => cached = null;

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
