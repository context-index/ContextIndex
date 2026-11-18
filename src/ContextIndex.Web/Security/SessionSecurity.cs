using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace ContextIndex.Web.Security;

/// <summary>
/// Keeps cookie sessions and Blazor circuits in sync with the user database: the security stamp (changed on
/// password reset, role change, disable) is re-validated every <c>ContextIndex:Security:SessionRevalidationInterval</c>
/// (default 1 minute) for cookies and for open interactive circuits.
/// </summary>
public static class SessionSecurity
{
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(1);

    public static TimeSpan RevalidationInterval(IConfiguration configuration)
    {
        var configured = configuration.GetValue<TimeSpan?>("ContextIndex:Security:SessionRevalidationInterval");
        return configured is { } value && value > TimeSpan.Zero ? value : DefaultInterval;
    }

    public static IServiceCollection AddSessionRevalidation(this IServiceCollection services, IConfiguration configuration)
    {
        var interval = RevalidationInterval(configuration);
        services.Configure<SecurityStampValidatorOptions>(o =>
        {
            o.ValidationInterval = interval;
            // The refreshed principal is rebuilt from the database; keep the authentication method and external group claims.
            o.OnRefreshingPrincipal = context =>
            {
                if (context.NewPrincipal?.Identity is ClaimsIdentity identity && context.CurrentPrincipal is { } current)
                {
                    foreach (var claim in current.Claims.Where(c => c.Type is ContextIndexClaims.AuthMethod or "groups"))
                        if (!identity.HasClaim(claim.Type, claim.Value)) identity.AddClaim(new Claim(claim.Type, claim.Value));
                }
                return Task.CompletedTask;
            };
        });
        services.AddScoped<AuthenticationStateProvider>(sp => new IdentityRevalidatingAuthenticationStateProvider(
            sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IOptions<IdentityOptions>>(), interval));
        return services;
    }

    /// <summary>
    /// Local mode: unless <c>AllowedHosts</c> is configured with explicit names (anything other than <c>*</c>), only loopback
    /// host names are accepted (DNS-rebinding protection; requests with other Host headers get 400).
    /// </summary>
    public static IServiceCollection RestrictLocalModeHosts(this IServiceCollection services) =>
        services.PostConfigure<Microsoft.AspNetCore.HostFiltering.HostFilteringOptions>(o =>
        {
            if (o.AllowedHosts is null || o.AllowedHosts.Count == 0 || o.AllowedHosts.Any(h => h == "*"))
                o.AllowedHosts = [.. AccountEndpoints.LoopbackHostNames];
        });

    /// <summary>True for browser sessions (cookie authentication). API keys and delegated tokens never pass interactive policies.</summary>
    public static bool IsCookieSession(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true && user.FindFirstValue(ContextIndexClaims.AuthMethod) == "cookie";
}

/// <summary>
/// Re-validates the circuit's user periodically: the account must still exist, be enabled and not locked out, its
/// security stamp must match and its roles must equal the roles in the principal. Otherwise the circuit is signed out.
/// </summary>
public sealed class IdentityRevalidatingAuthenticationStateProvider(
    ILoggerFactory loggerFactory,
    IServiceScopeFactory scopeFactory,
    IOptions<IdentityOptions> options,
    TimeSpan interval)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    protected override TimeSpan RevalidationInterval => interval;

    protected override Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken) =>
        IsValidAsync(authenticationState.User, cancellationToken);

    public async Task<bool> IsValidAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (principal.Identity?.IsAuthenticated != true) return true;
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.GetUserAsync(principal);
        if (user is null || !user.IsEnabled || user.LockoutEnd > DateTimeOffset.UtcNow) return false;
        if (users.SupportsUserSecurityStamp)
        {
            var principalStamp = principal.FindFirstValue(options.Value.ClaimsIdentity.SecurityStampClaimType);
            if (!string.Equals(principalStamp, await users.GetSecurityStampAsync(user), StringComparison.Ordinal)) return false;
        }
        var roles = (await users.GetRolesAsync(user)).ToHashSet(StringComparer.Ordinal);
        var claimed = principal.FindAll(options.Value.ClaimsIdentity.RoleClaimType).Select(c => c.Value).ToHashSet(StringComparer.Ordinal);
        return roles.SetEquals(claimed);
    }
}
