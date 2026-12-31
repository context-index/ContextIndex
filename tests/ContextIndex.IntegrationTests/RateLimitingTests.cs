// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.IntegrationTests;

/// <summary>API/MCP rate limits apply per API key / user (the limiter runs after authentication).</summary>
public sealed class RateLimitingTests : IClassFixture<RateLimitingTests.Fixture>
{
    private readonly Fixture fixture;

    public RateLimitingTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:RateLimiting:ApiRequestsPerMinute"] = "3",
            ["ContextIndex:RateLimiting:ApiBurst"] = "3",
            ["ContextIndex:RateLimiting:ApiQueueLimit"] = "0",
        };

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    [Fact]
    public async Task Each_api_key_has_its_own_budget()
    {
        var first = fixture.CreateKeyClient(await fixture.CreateKeyAsync(await fixture.CreateUserAsync("limited-1", Roles.Reader)));
        var second = fixture.CreateKeyClient(await fixture.CreateKeyAsync(await fixture.CreateUserAsync("limited-2", Roles.Reader)));
        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await first.GetAsync("/api/v1/projects")).StatusCode);
        // Another caller is not affected by the first caller's exhausted budget.
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Rejected_api_and_mcp_requests_get_a_problem_response_with_retry_after()
    {
        var client = fixture.CreateKeyClient(await fixture.CreateKeyAsync(await fixture.CreateUserAsync("limited-3", Roles.Reader)));
        for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects")).StatusCode);
        foreach (var path in new[] { "/api/v1/projects", "/mcp" })
        {
            var rejected = path == "/mcp" ? await client.PostAsJsonAsync(path, new { jsonrpc = "2.0", id = 1, method = "tools/list" }) : await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
            Assert.Equal("application/problem+json", rejected.Content.Headers.ContentType?.MediaType);
            var problem = await rejected.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.Equal(429, problem.GetProperty("status").GetInt32());
            Assert.Equal(ContextIndex.Api.ApiProblems.TooManyRequestsType, problem.GetProperty("type").GetString());
            Assert.Equal("Too many requests. Wait before retrying.", problem.GetProperty("detail").GetString());
            Assert.True(rejected.Headers.RetryAfter?.Delta > TimeSpan.Zero, "Retry-After is missing.");
        }
    }

    [Fact]
    public void The_default_burst_is_the_documented_requests_per_minute()
    {
        // 240 requests per minute (RemoteMcp:RequestsPerMinute): the bucket holds all of them; the burst used to default to half,
        // so a client was rejected after 120 requests.
        var defaults = RateLimiting.Read(new ConfigurationBuilder().Build(), new Infrastructure.Configuration.ContextIndexOptions());
        Assert.Equal(240, defaults.ApiRequestsPerMinute);
        Assert.Equal(240, defaults.ApiBurst);
        Assert.Equal(20, defaults.ApiQueueLimit);
        var configured = RateLimiting.Read(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContextIndex:RateLimiting:ApiRequestsPerMinute"] = "1000",
        }).Build(), new Infrastructure.Configuration.ContextIndexOptions());
        Assert.Equal(1000, configured.ApiBurst);
        var explicitBurst = RateLimiting.Read(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContextIndex:RateLimiting:ApiRequestsPerMinute"] = "1000", ["ContextIndex:RateLimiting:ApiBurst"] = "50",
        }).Build(), new Infrastructure.Configuration.ContextIndexOptions());
        Assert.Equal(50, explicitBurst.ApiBurst);
    }

    [Fact]
    public void Partition_keys_prefer_api_key_then_user_then_address()
    {
        static HttpContext Context(params Claim[] claims)
        {
            var http = new DefaultHttpContext();
            http.Connection.RemoteIpAddress = IPAddress.Parse("192.0.2.10");
            if (claims.Length > 0) http.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
            return http;
        }
        Assert.Equal("key:k1", RateLimiting.PartitionKey(Context(new Claim(ClaimTypes.NameIdentifier, "u1"), new Claim(ContextIndexClaims.ApiKeyId, "k1"))));
        Assert.Equal("user:u1", RateLimiting.PartitionKey(Context(new Claim(ClaimTypes.NameIdentifier, "u1"))));
        Assert.Equal("ip:192.0.2.10", RateLimiting.PartitionKey(Context()));
    }

    [Fact]
    public void Trusted_networks_accept_cidr_and_reject_invalid_entries()
    {
        var options = new ForwardedHeadersOptions();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContextIndex:TrustedProxies:0"] = "10.0.0.5",
            ["ContextIndex:TrustedNetworks:0"] = "172.16.0.0/12",
        }).Build();
        RateLimiting.ConfigureTrustedProxies(options, configuration);
        Assert.Contains(IPAddress.Parse("10.0.0.5"), options.KnownProxies);
        Assert.Contains(options.KnownIPNetworks, n => n.Contains(IPAddress.Parse("172.20.1.1")));

        var invalid = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ContextIndex:TrustedNetworks:0"] = "not-a-network" }).Build();
        Assert.Throws<InvalidOperationException>(() => RateLimiting.ConfigureTrustedProxies(new ForwardedHeadersOptions(), invalid));
    }

    [Fact]
    public async Task Interactive_operations_are_limited_per_user()
    {
        using var limiter = new InteractiveOperationLimiter(new RateLimiting.Settings(10, TimeSpan.FromMinutes(5), 60, 30, 0, InteractiveConcurrency: 1));
        using var first = await limiter.AcquireAsync("u1", CancellationToken.None);
        // Another user is independent.
        using (await limiter.AcquireAsync("u2", CancellationToken.None)) { }
        // The same user queues (up to 4x the limit) and is rejected beyond that.
        var queued = Enumerable.Range(0, 4).Select(_ => limiter.AcquireAsync("u1", CancellationToken.None).AsTask()).ToList();
        await Assert.ThrowsAsync<TooManyOperationsException>(() => limiter.AcquireAsync("u1", CancellationToken.None).AsTask());
        first.Dispose();
        foreach (var lease in queued) (await lease).Dispose();
    }
}

/// <summary>A caller gets the whole per-minute limit at once (no ApiBurst configured); the limiter used to stop it at half.</summary>
public sealed class DefaultBurstRateLimitingTests(DefaultBurstRateLimitingTests.Fixture fixture) : IClassFixture<DefaultBurstRateLimitingTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:RateLimiting:ApiRequestsPerMinute"] = "80",
            ["ContextIndex:RateLimiting:ApiQueueLimit"] = "0",
        };

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    [Fact]
    public async Task The_first_requests_per_minute_all_succeed()
    {
        var client = fixture.CreateKeyClient(await fixture.CreateKeyAsync(await fixture.CreateUserAsync("burst-1", Roles.Reader)));
        for (var i = 0; i < 80; i++)
        {
            var response = await client.GetAsync("/api/v1/projects", TestContext.Current.CancellationToken);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"request {i + 1} of 80: {(int)response.StatusCode}");
        }
        // Afterwards the bucket refills at 80 per minute; a quick run of further requests is rejected.
        var rejected = false;
        for (var i = 0; i < 20 && !rejected; i++)
            rejected = (await client.GetAsync("/api/v1/projects", TestContext.Current.CancellationToken)).StatusCode == HttpStatusCode.TooManyRequests;
        Assert.True(rejected, "The limit was never reached.");
    }
}

/// <summary>
/// Anonymous endpoints are limited per client address: sign-in (and setup), and the OAuth endpoints — including requests the
/// OAuth server rejects itself (invalid codes or refresh tokens must not be guessable at full speed).
/// </summary>
public sealed class AnonymousRateLimitingTests : IClassFixture<AnonymousRateLimitingTests.Fixture>
{
    private readonly Fixture fixture;

    public AnonymousRateLimitingTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:RateLimiting:AuthPermitLimit"] = "3",
        };

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    [Fact]
    public async Task Sign_in_attempts_are_limited_per_client_address()
    {
        var first = fixture.CreateClientFrom("192.0.2.50");
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.Redirect, (await WebTestFactory.PostLoginAsync(first, "admin", "wrong-password-" + i)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await WebTestFactory.PostLoginAsync(first, "admin", WebTestFactory.AdminPassword)).StatusCode);
        // Another client address has its own budget.
        var second = fixture.CreateClientFrom("192.0.2.51");
        Assert.Equal("/", (await WebTestFactory.PostLoginAsync(second, "admin", WebTestFactory.AdminPassword)).Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Oauth_token_requests_are_limited_per_client_address_even_when_the_oauth_server_rejects_them()
    {
        var client = fixture.CreateClientFrom("192.0.2.60", baseAddress: "https://localhost");
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 61; i++)
        {
            statuses.Add((await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token", ["refresh_token"] = "guess-" + i, ["client_id"] = "unknown-client",
            }))).StatusCode);
        }
        // Unknown client: invalid_client (401) — answered by the OAuth server itself, still counted.
        Assert.All(statuses.Take(60), s => Assert.True(s is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized, s.ToString()));
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[60]);
        var other = fixture.CreateClientFrom("192.0.2.61", baseAddress: "https://localhost");
        Assert.NotEqual(HttpStatusCode.TooManyRequests, (await other.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token", ["refresh_token"] = "guess", ["client_id"] = "unknown-client",
        }))).StatusCode);
    }
}

/// <summary>Rotating an API key is limited per owner, not per key id: rotating cannot reset the caller's own budget.</summary>
public sealed class ApiKeyRotateRateLimitingTests : IClassFixture<ApiKeyRotateRateLimitingTests.Fixture>
{
    private readonly Fixture fixture;

    public ApiKeyRotateRateLimitingTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:RateLimiting:ApiKeyRotateRequestsPerMinute"] = "1",
        };

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    [Fact]
    public async Task Rotating_repeatedly_does_not_reset_the_callers_own_budget()
    {
        var name = "rotate-limited-" + Guid.NewGuid().ToString("N")[..8];
        var ownerId = await fixture.CreateUserAsync(name, ContextIndex.Core.Security.Roles.Reader);
        var secret = await fixture.CreateKeyAsync(ownerId);
        var owner = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        Guid keyId;
        var prefix = secret[..12];
        using (var scope = fixture.Services.CreateScope())
            keyId = (await scope.ServiceProvider.GetRequiredService<ContextIndex.Modules.Identity.IIdentityDb>().ApiKeys.AsNoTracking()
                .SingleAsync(k => k.Prefix == prefix)).Id;

        var first = await owner.PostAsync($"/api/v1/account/api-keys/{keyId}/rotate", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var newKeyId = (await first.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();

        // Rotating a *different* key of the same owner (the replacement just issued) is still throttled: the budget belongs to the owner.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await owner.PostAsync($"/api/v1/account/api-keys/{newKeyId}/rotate", null)).StatusCode);
    }
}
