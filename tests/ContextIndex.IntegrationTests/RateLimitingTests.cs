using System.Net;
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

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
