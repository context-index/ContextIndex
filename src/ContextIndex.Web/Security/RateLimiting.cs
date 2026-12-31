// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;

namespace ContextIndex.Web.Security;

/// <summary>
/// Rate limits. The middleware runs after authentication, so API/MCP requests are partitioned per API key, then per
/// user, falling back to the client address for anonymous requests. Configurable under <c>ContextIndex:RateLimiting</c>.
/// </summary>
public static class RateLimiting
{
    public const string AuthPolicy = "auth";
    public const string ApiPolicy = "api";
    public const string OAuthPolicy = "oauth";
    /// <summary>Plugin administration API (approve, revoke and re-scan hash and load files): per user, small fixed window.</summary>
    public const string PluginAdminPolicy = ContextIndex.Api.PluginEndpoints.RateLimitPolicy;
    /// <summary>Client agent enrollment: per client address, sized for many employees behind one corporate address (plus a limit per code prefix).</summary>
    public const string AgentEnrollPolicy = ContextIndex.Api.ClientAgentEndpoints.EnrollRateLimitPolicy;
    /// <summary>Client agent device requests: a token bucket per device.</summary>
    public const string AgentPolicy = ContextIndex.Api.ClientAgentEndpoints.RateLimitPolicy;
    /// <summary>
    /// Rotating an API key: per owner (not per key id, like the general API policy would partition it), so repeatedly rotating a key
    /// cannot reset a caller's own rate-limit bucket by changing its identity.
    /// </summary>
    public const string ApiKeyRotatePolicy = ContextIndex.Api.ApiEndpoints.ApiKeyRotateRateLimitPolicy;

    public sealed record Settings(int AuthPermitLimit, TimeSpan AuthWindow, int ApiRequestsPerMinute, int ApiBurst, int ApiQueueLimit,
        int InteractiveConcurrency, int PluginAdminRequestsPerMinute = 30, int AgentEnrollPermitLimit = 60, TimeSpan? AgentEnrollWindow = null,
        int AgentEnrollPerCodePrefix = 20, int AgentRequestsPerMinute = 600, int ApiKeyRotateRequestsPerMinute = 20);

    public static Settings Read(IConfiguration configuration, ContextIndexOptions options)
    {
        var section = configuration.GetSection("ContextIndex:RateLimiting");
        var perMinute = Math.Max(1, section.GetValue<int?>("ApiRequestsPerMinute") ?? options.RemoteMcp.RequestsPerMinute);
        return new Settings(
            AuthPermitLimit: Math.Max(1, section.GetValue<int?>("AuthPermitLimit") ?? 10),
            AuthWindow: section.GetValue<TimeSpan?>("AuthWindow") ?? TimeSpan.FromMinutes(5),
            ApiRequestsPerMinute: perMinute,
            // The bucket holds a whole minute: a caller can use the documented requests per minute at once (the burst used to
            // default to half of it, so a fresh client was rejected after 120 instead of 240 requests), refilled continuously.
            ApiBurst: Math.Max(1, section.GetValue<int?>("ApiBurst") ?? perMinute),
            ApiQueueLimit: Math.Max(0, section.GetValue<int?>("ApiQueueLimit") ?? 20),
            InteractiveConcurrency: Math.Max(1, section.GetValue<int?>("InteractiveConcurrency") ?? 4),
            PluginAdminRequestsPerMinute: Math.Max(1, section.GetValue<int?>("PluginAdminRequestsPerMinute") ?? 30),
            AgentEnrollPermitLimit: Math.Max(1, section.GetValue<int?>("AgentEnrollPermitLimit") ?? 60),
            AgentEnrollWindow: section.GetValue<TimeSpan?>("AgentEnrollWindow") ?? TimeSpan.FromMinutes(5),
            AgentEnrollPerCodePrefix: Math.Max(1, section.GetValue<int?>("AgentEnrollPerCodePrefix") ?? 20),
            AgentRequestsPerMinute: Math.Max(1, section.GetValue<int?>("AgentRequestsPerMinute") ?? 600),
            ApiKeyRotateRequestsPerMinute: Math.Max(1, section.GetValue<int?>("ApiKeyRotateRequestsPerMinute") ?? 20));
    }

    /// <summary>Partition key: API key id, then user id, then client address.</summary>
    public static string PartitionKey(HttpContext context)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated == true)
        {
            if (user.FindFirstValue(ContextIndexClaims.ApiKeyId) is { Length: > 0 } keyId) return "key:" + keyId;
            if (user.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId) return "user:" + userId;
        }
        return "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");
    }

    /// <summary>
    /// Partition key by the authenticated owner alone, ignoring which API key authenticated the request: unlike <see cref="PartitionKey"/>,
    /// rotating (or otherwise changing) a key's identity never resets this bucket.
    /// </summary>
    private static string OwnerPartitionKey(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            ? "owner:" + userId
            : "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown");

    public static IServiceCollection AddContextIndexRateLimiting(this IServiceCollection services, IConfiguration configuration, ContextIndexOptions options)
    {
        var settings = Read(configuration, options);
        services.AddSingleton(settings);
        services.AddSingleton<InteractiveOperationLimiter>();
        // Enrollment attempts per code prefix (the window of the per-address limit).
        services.AddSingleton(_ => new ContextIndex.Api.AgentEnrollThrottle(settings.AgentEnrollPerCodePrefix, settings.AgentEnrollWindow ?? TimeSpan.FromMinutes(5)));
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.OnRejected = OnRejectedAsync;
            o.AddPolicy(AuthPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.AuthPermitLimit, Window = settings.AuthWindow, QueueLimit = 0 }));
            // OAuth authorization/token/revocation endpoints: per client address (MCP clients refresh tokens regularly).
            o.AddPolicy(OAuthPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            o.AddPolicy(PluginAdminPolicy, context => RateLimitPartition.GetFixedWindowLimiter(PartitionKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.PluginAdminRequestsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            o.AddPolicy(AgentEnrollPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                "ip:" + (context.Connection.RemoteIpAddress?.ToString() ?? "unknown"),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.AgentEnrollPermitLimit, Window = settings.AgentEnrollWindow ?? TimeSpan.FromMinutes(5), QueueLimit = 0 }));
            o.AddPolicy(AgentPolicy, context => RateLimitPartition.GetTokenBucketLimiter(
                context.User.FindFirstValue(ContextIndexClaims.DeviceId) is { Length: > 0 } device ? "device:" + device : PartitionKey(context),
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = settings.AgentRequestsPerMinute, TokensPerPeriod = settings.AgentRequestsPerMinute, ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                    QueueLimit = 0, AutoReplenishment = true,
                }));
            o.AddPolicy(ApiPolicy, context => RateLimitPartition.GetTokenBucketLimiter(PartitionKey(context),
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = settings.ApiBurst, TokensPerPeriod = settings.ApiRequestsPerMinute, ReplenishmentPeriod = TimeSpan.FromMinutes(1),
                    QueueLimit = settings.ApiQueueLimit, QueueProcessingOrder = QueueProcessingOrder.OldestFirst, AutoReplenishment = true,
                }));
            o.AddPolicy(ApiKeyRotatePolicy, context => RateLimitPartition.GetFixedWindowLimiter(OwnerPartitionKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.ApiKeyRotateRequestsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });
        return services;
    }

    /// <summary>
    /// True for endpoints limited per client address (sign-in/setup, OAuth). Their limiter runs before authentication: the OAuth
    /// server answers invalid token and authorization requests during authentication, and those must not bypass the limit.
    /// </summary>
    public static bool IsAnonymousPolicyEndpoint(HttpContext context) =>
        context.GetEndpoint()?.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName is AuthPolicy or OAuthPolicy or AgentEnrollPolicy;

    /// <summary>
    /// <see cref="RateLimiterApplicationBuilderExtensions.UseRateLimiter(IApplicationBuilder)"/> whose limiters are disposed when the
    /// application has stopped. The ASP.NET Core middleware creates a partitioned limiter for the endpoint policies and never disposes it:
    /// its replenishment timer keeps running and holds the middleware, the rest of the request pipeline behind it and so the whole stopped
    /// host (each test host of the integration tests stayed in memory). The limiters of the middleware (its fields of the partitioned
    /// limiter type; the global limiter is not configured) are disposed after the server stopped, when no request runs any more.
    /// </summary>
    public static IApplicationBuilder UseContextIndexRateLimiter(this IApplicationBuilder app)
    {
        var lifetime = app.ApplicationServices.GetService<IHostApplicationLifetime>();
        return app.Use(next =>
        {
            var branch = app.New();
            branch.UseRateLimiter();
            branch.Run(next);
            var pipeline = branch.Build();
            if (lifetime is not null && pipeline.Target is { } middleware)
                lifetime.ApplicationStopped.Register(static state => DisposeLimiters(state!), middleware);
            return pipeline;
        });
    }

    private static void DisposeLimiters(object middleware)
    {
        foreach (var field in middleware.GetType().GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public))
        {
            if (!typeof(PartitionedRateLimiter<HttpContext>).IsAssignableFrom(field.FieldType)) continue;
            try { (field.GetValue(middleware) as IDisposable)?.Dispose(); }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException) { }
        }
    }

    /// <summary>429 with <c>Retry-After</c>; API, MCP and OAuth callers get an RFC 7807 problem response (UI pages render the error page).</summary>
    private static async ValueTask OnRejectedAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        var channel = Observability.RequestChannel.Of(http.Request.Path);
        // API and MCP HTTP requests already report their final status through RequestTelemetry.
        if (channel is not (Observability.RequestChannel.Api or Observability.RequestChannel.Mcp))
            Core.Diagnostics.ProductMetrics.RateLimitRejected(channel);
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            http.Response.Headers.RetryAfter = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var path = http.Request.Path;
        if (path.StartsWithSegments("/api") || path.StartsWithSegments("/mcp") || path.StartsWithSegments("/connect") || path.StartsWithSegments("/openapi"))
        {
            await Results.Problem("Too many requests. Wait before retrying.", statusCode: StatusCodes.Status429TooManyRequests, title: "Too many requests",
                type: ContextIndex.Api.ApiProblems.TooManyRequestsType).ExecuteAsync(http);
        }
    }

    /// <summary>
    /// Central mode forwarded headers: trusted proxies by address (<c>ContextIndex:TrustedProxies</c>) and by network in CIDR
    /// notation (<c>ContextIndex:TrustedNetworks</c>, e.g. 10.0.0.0/8). Invalid entries fail startup.
    /// </summary>
    public static void ConfigureTrustedProxies(ForwardedHeadersOptions o, IConfiguration configuration)
    {
        foreach (var proxy in configuration.GetSection("ContextIndex:TrustedProxies").Get<string[]>() ?? [])
        {
            if (!IPAddress.TryParse(proxy, out var address)) throw new InvalidOperationException($"ContextIndex:TrustedProxies: '{proxy}' is not an IP address.");
            o.KnownProxies.Add(address);
        }
        foreach (var network in configuration.GetSection("ContextIndex:TrustedNetworks").Get<string[]>() ?? [])
        {
            if (!System.Net.IPNetwork.TryParse(network, out var parsed))
                throw new InvalidOperationException($"ContextIndex:TrustedNetworks: '{network}' is not a CIDR network (e.g. 10.0.0.0/8).");
            o.KnownIPNetworks.Add(parsed);
        }
    }
}

/// <summary>
/// Per-user concurrency limit for interactive (Blazor) operations such as search, impact analysis and reports, which
/// are not covered by the HTTP rate limiter because they run inside the SignalR circuit.
/// </summary>
public sealed class InteractiveOperationLimiter(RateLimiting.Settings settings) : IDisposable
{
    private readonly PartitionedRateLimiter<string> limiter = PartitionedRateLimiter.Create<string, string>(user =>
        RateLimitPartition.GetConcurrencyLimiter(user, _ => new ConcurrencyLimiterOptions
        {
            PermitLimit = settings.InteractiveConcurrency, QueueLimit = settings.InteractiveConcurrency * 4,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
        }));

    /// <summary>Acquires a slot for the user or throws <see cref="InvalidOperationException"/> when too many operations are pending.</summary>
    public async ValueTask<RateLimitLease> AcquireAsync(string user, CancellationToken cancellationToken)
    {
        var lease = await limiter.AcquireAsync(user, 1, cancellationToken);
        if (lease.IsAcquired) return lease;
        lease.Dispose();
        throw new TooManyOperationsException();
    }

    public void Dispose() => limiter.Dispose();
}

public sealed class TooManyOperationsException() : InvalidOperationException("Too many operations are running for your account. Please wait and try again.");
