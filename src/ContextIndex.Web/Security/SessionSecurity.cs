// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Authentication;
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
                    foreach (var claim in current.Claims.Where(c => c.Type is ContextIndexClaims.AuthMethod or ContextIndexClaims.ExternalAuthenticatedAt or ContextIndexClaims.AuthenticatedAt or "groups"))
                        if (!identity.HasClaim(claim.Type, claim.Value)) identity.AddClaim(new Claim(claim.Type, claim.Value));
                }
                return Task.CompletedTask;
            };
        });
        services.AddScoped<AuthenticationStateProvider>(sp => new IdentityRevalidatingAuthenticationStateProvider(
            sp.GetRequiredService<ILoggerFactory>(), sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IOptions<IdentityOptions>>(), interval, sp.GetService<IHostApplicationLifetime>()));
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

    /// <summary>
    /// True when the session started with an external sign-in longer ago than <paramref name="lifetime"/> (an unreadable sign-in time counts as
    /// expired). Sessions of local accounts carry no external sign-in time and never expire here.
    /// </summary>
    public static bool IsExpiredExternalSession(ClaimsPrincipal principal, TimeSpan lifetime, DateTimeOffset now)
    {
        var value = principal.FindFirstValue(ContextIndexClaims.ExternalAuthenticatedAt);
        if (value is null) return false;
        if (!long.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var seconds)) return true;
        return now - DateTimeOffset.FromUnixTimeSeconds(seconds) >= lifetime;
    }

    /// <summary>
    /// Cookie validation: an external session past its absolute lifetime is rejected (and its cookie removed) before the usual
    /// security-stamp validation runs.
    /// </summary>
    public static async Task ValidateCookieAsync(Microsoft.AspNetCore.Authentication.Cookies.CookieValidatePrincipalContext context)
    {
        var options = context.HttpContext.RequestServices.GetRequiredService<ContextIndex.Infrastructure.Configuration.ContextIndexOptions>();
        if (context.Principal is { } principal && IsExpiredExternalSession(principal, options.Oidc.EffectiveMaxSessionLifetime, DateTimeOffset.UtcNow))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
            return;
        }
        await SecurityStampValidator.ValidatePrincipalAsync(context);
    }

    /// <summary>True for browser sessions (cookie authentication). API keys and delegated tokens never pass interactive policies.</summary>
    public static bool IsCookieSession(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true && user.FindFirstValue(ContextIndexClaims.AuthMethod) == "cookie";

    /// <summary>
    /// True for an API key with this scope on the HTTP API (channel api; never MCP). The key's scopes are claims of the API key handler;
    /// admin implies write.
    /// </summary>
    public static bool HasApiKeyScope(ClaimsPrincipal user, string scope) =>
        user.Identity?.IsAuthenticated == true && user.FindFirstValue(ContextIndexClaims.AuthMethod) == "api_key"
        && user.FindFirstValue(ContextIndexClaims.Channel) == "api"
        && user.FindAll(ContextIndexClaims.ApiKeyScope).Any(c => c.Value == scope || (scope == ApiKeyScopes.Write && c.Value == ApiKeyScopes.Admin));
}

/// <summary>
/// Re-validates the circuit's user periodically: the account must still exist, be enabled and not locked out, its
/// security stamp must match, its roles must equal the roles in the principal and an external session must be within its absolute
/// lifetime. Otherwise the circuit is signed out.
/// </summary>
/// <remarks>
/// A circuit can outlive its host: disconnected circuits are kept for a while (also across the in-process restart after the first-run
/// database choice, and in test processes that start many hosts), and their revalidation keeps running. Once the host has stopped and
/// disposed its services nothing can be checked any more and the circuit ends with the host, so the check is skipped instead of failing
/// every interval: the failure was logged as an error through the stopped host's disposed loggers (on Windows the event log provider then
/// threw "Cannot access a disposed object", "EventLogInternal") and the circuit was signed out and re-rendered against disposed services.
/// </remarks>
public sealed class IdentityRevalidatingAuthenticationStateProvider(
    ILoggerFactory loggerFactory,
    IServiceScopeFactory scopeFactory,
    IOptions<IdentityOptions> options,
    TimeSpan interval,
    IHostApplicationLifetime? lifetime = null)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    private readonly CancellationToken stopping = lifetime?.ApplicationStopping ?? CancellationToken.None;

    protected override TimeSpan RevalidationInterval => interval;

    protected override Task<bool> ValidateAuthenticationStateAsync(AuthenticationState authenticationState, CancellationToken cancellationToken) =>
        RevalidateAsync(authenticationState.User, cancellationToken);

    /// <summary>The periodic check: <see cref="IsValidAsync"/>, skipped (valid) once the host has stopped and disposed its services.</summary>
    internal async Task<bool> RevalidateAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        try
        {
            return await IsValidAsync(principal, cancellationToken);
        }
        catch (ObjectDisposedException) when (stopping.IsCancellationRequested)
        {
            return true;
        }
    }

    public async Task<bool> IsValidAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (principal.Identity?.IsAuthenticated != true) return true;
        await using var scope = scopeFactory.CreateAsyncScope();
        var lifetime = scope.ServiceProvider.GetRequiredService<ContextIndex.Infrastructure.Configuration.ContextIndexOptions>().Oidc.EffectiveMaxSessionLifetime;
        if (SessionSecurity.IsExpiredExternalSession(principal, lifetime, DateTimeOffset.UtcNow)) return false;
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
