using System.Net;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>First-run setup: loopback trust needs a loopback Host header, remote setup needs the token, setup is serialized.</summary>
public sealed class SetupSecurityTests
{
    [Theory]
    [InlineData("127.0.0.1", "localhost", null, true)]
    [InlineData("::1", "[::1]", null, true)]
    [InlineData("127.0.0.1", "127.0.0.1", null, true)]
    [InlineData("127.0.0.1", "rebind.attacker.example", null, false)]
    [InlineData("127.0.0.1", "localhost", "X-Forwarded-For", false)]
    [InlineData("127.0.0.1", "localhost", "Forwarded", false)]
    [InlineData("10.1.2.3", "localhost", null, false)]
    public void Local_request_requires_loopback_address_loopback_host_and_no_forwarding(string ip, string host, string? header, bool expected)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(ip);
        http.Request.Host = new HostString(host);
        if (header is not null) http.Request.Headers[header] = "203.0.113.7";
        Assert.Equal(expected, AccountEndpoints.IsLocalRequest(http));
    }

    [Fact]
    public async Task Local_mode_rejects_non_loopback_host_headers()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/account/login")).StatusCode);
        client.DefaultRequestHeaders.Host = "rebind.attacker.example";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/account/login")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/health")).StatusCode);
    }

    private static async Task<HttpResponseMessage> PostSetupAsync(WebTestFactory factory, string userName, string? setupToken)
    {
        var (client, token) = await PrepareSetupAsync(factory);
        return await PostSetupAsync(client, token, userName, setupToken);
    }

    /// <summary>A client with the antiforgery cookie and token of the setup form (fetched while setup is still open).</summary>
    private static async Task<(HttpClient Client, string Token)> PrepareSetupAsync(WebTestFactory factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        return (client, await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup"));
    }

    private static async Task<HttpResponseMessage> PostSetupAsync(HttpClient client, string token, string userName, string? setupToken)
    {
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["userName"] = userName, ["displayName"] = userName,
            ["password"] = WebTestFactory.AdminPassword, ["confirmPassword"] = WebTestFactory.AdminPassword,
        };
        if (setupToken is not null) form["setupToken"] = setupToken;
        return await client.PostAsync("/account/setup", new FormUrlEncodedContent(form));
    }

    [Fact]
    public async Task Remote_setup_requires_the_setup_token()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        // The test server's requests do not come from a loopback address: they are "remote".
        var withoutToken = await PostSetupAsync(factory, "intruder", null);
        Assert.Contains("error=token", withoutToken.Headers.Location?.ToString() ?? "", StringComparison.Ordinal);
        var wrongToken = await PostSetupAsync(factory, "intruder", "0123456789abcdef0123456789abcdef");
        Assert.Contains("error=token", wrongToken.Headers.Location?.ToString() ?? "", StringComparison.Ordinal);
        using (var scope = factory.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<SetupService>().IsSetupRequiredAsync());

        var ok = await PostSetupAsync(factory, "owner", factory.Services.GetRequiredService<SetupToken>().Value);
        Assert.Equal("/", ok.Headers.Location?.ToString());
    }

    [Fact]
    public async Task Concurrent_http_setups_create_exactly_one_administrator()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var token = factory.Services.GetRequiredService<SetupToken>().Value;
        // Fetch all forms first (the setup page redirects once setup is complete), then submit them concurrently.
        var prepared = new List<(HttpClient Client, string Token)>();
        for (var i = 0; i < 6; i++) prepared.Add(await PrepareSetupAsync(factory));
        var responses = await Task.WhenAll(prepared.Select((p, i) => PostSetupAsync(p.Client, p.Token, "admin" + i, token)));
        Assert.Equal(1, responses.Count(r => r.Headers.Location?.ToString() == "/"));
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.Single(users.Users.ToList());
        Assert.Single(await users.GetUsersInRoleAsync(Roles.Administrator));
    }

    [Fact]
    public async Task Concurrent_setup_service_calls_create_exactly_one_administrator()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var attempts = Enumerable.Range(0, 8).Select(async i =>
        {
            using var scope = factory.Services.CreateScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<SetupService>().CreateAdministratorAsync("first" + i, "First", WebTestFactory.AdminPassword, null);
                return true;
            }
            catch (SetupCompletedException)
            {
                return false;
            }
        });
        var results = await Task.WhenAll(attempts);
        Assert.Equal(1, results.Count(r => r));
        using var check = factory.Services.CreateScope();
        Assert.Single(check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().Users.ToList());
    }

    [Fact]
    public async Task The_last_administrator_cannot_be_demoted_by_concurrent_changes()
    {
        await using var factory = new WebTestFactory();
        var first = await factory.EnsureAdminAsync();
        var second = await factory.CreateUserAsync("second-admin", Roles.Administrator);
        AccessScope ScopeOf(string id) => new() { IsAuthenticated = true, IsAdministrator = true, CanManageAll = true, UserId = id, DisplayName = id, ReadableProjects = null, ManageableProjects = null };
        async Task<bool> DemoteAsync(string actor, string target)
        {
            using var scope = factory.Services.CreateScope();
            try
            {
                await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(ScopeOf(actor), target, target, null, true, Roles.Reader, CancellationToken.None);
                return true;
            }
            catch (ContextIndex.Modules.Projects.ValidationException)
            {
                return false;
            }
        }
        var results = await Task.WhenAll(DemoteAsync(first, second), DemoteAsync(second, first));
        Assert.Equal(1, results.Count(r => r));
        using var check = factory.Services.CreateScope();
        Assert.Single(await check.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().GetUsersInRoleAsync(Roles.Administrator));
    }
}
