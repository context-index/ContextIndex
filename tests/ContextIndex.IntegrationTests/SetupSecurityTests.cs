// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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

        var ok = await PostSetupAsync(factory, "owner", factory.IssueSetupToken());
        Assert.Equal(WebTestFactory.AfterSetupLocation, ok.Headers.Location?.ToString());
    }

    /// <summary>The setup token is required for every setup, also for a direct loopback request on the same machine.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("X-Forwarded-For")]
    public async Task Loopback_setup_requires_the_token_too(string? forwardingHeader)
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("127.0.0.1", "localhost");
        if (forwardingHeader is not null) client.DefaultRequestHeaders.Add(forwardingHeader, "203.0.113.7");
        var page = await (await client.GetAsync("/account/setup")).Content.ReadAsStringAsync();
        Assert.Contains("name=\"setupToken\"", page, StringComparison.Ordinal);
        var token = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup");
        Assert.Equal("/account/setup?error=token", (await PostSetupAsync(client, token, "local-owner", null)).Headers.Location?.ToString());
        using (var scope = factory.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<SetupService>().IsSetupRequiredAsync());
        var response = await PostSetupAsync(client, token, "local-owner", factory.IssueSetupToken());
        Assert.Equal(WebTestFactory.AfterSetupLocation, response.Headers.Location?.ToString());
    }

    /// <summary>Central mode: a reverse proxy on the same machine may relay remote clients without forwarding headers.</summary>
    private sealed class CentralFactory : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:DeploymentMode"] = "Central", ["ContextIndex:PublicBaseUrl"] = "https://contextindex.example.org",
        };
    }

    [Fact]
    public async Task Central_mode_requires_the_setup_token_even_for_local_requests_without_forwarding_headers()
    {
        await using var factory = new CentralFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("127.0.0.1", "localhost");
        var page = await (await client.GetAsync("/account/setup")).Content.ReadAsStringAsync();
        // The token fields are shown (database step and administrator form).
        Assert.Contains("name=\"setupToken\"", page, StringComparison.Ordinal);
        var token = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup");

        var administrator = await PostSetupAsync(client, token, "local-owner", null);
        Assert.Equal("/account/setup?error=token", administrator.Headers.Location?.ToString());
        var database = await client.PostAsync("/account/setup/database", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["intent"] = "test", ["host"] = "127.0.0.1", ["port"] = "1", ["username"] = "x", ["databaseName"] = "x",
        }));
        Assert.Equal("/account/setup?error=token", database.Headers.Location?.ToString());
        using (var scope = factory.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<SetupService>().IsSetupRequiredAsync());

        var ok = await PostSetupAsync(client, token, "local-owner", factory.IssueSetupToken());
        Assert.Equal(WebTestFactory.AfterSetupLocation, ok.Headers.Location?.ToString());
    }

    [Fact]
    public async Task The_setup_page_never_echoes_a_free_form_error_value()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var client = factory.CreateClientFrom("127.0.0.1", "localhost");
        var page = await (await client.GetAsync("/account/setup?error=" + Uri.EscapeDataString("Call +1-555-0100 to verify your ACCOUNT-CANARY"))).Content.ReadAsStringAsync();
        // (The current URL appears only percent-encoded in links such as the language switch.)
        Assert.DoesNotContain("to verify your ACCOUNT-CANARY", System.Net.WebUtility.HtmlDecode(page), StringComparison.Ordinal);
        Assert.Contains("An unexpected error occurred.", page, StringComparison.Ordinal);

        // Validation messages of the administrator form are shown from the server, by reference.
        var token = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/setup");
        var weak = await client.PostAsync("/account/setup", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["userName"] = "owner", ["displayName"] = "owner", ["password"] = "short", ["confirmPassword"] = "short",
            ["setupToken"] = factory.IssueSetupToken(),
        }));
        var location = weak.Headers.Location?.ToString() ?? "";
        Assert.StartsWith("/account/setup?step=administrator&error=validation&result=", location, StringComparison.Ordinal);
        var shown = await (await client.GetAsync(location)).Content.ReadAsStringAsync();
        Assert.Contains("id=\"setup-error\"", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("An unexpected error occurred.", shown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Setup_is_closed_once_an_administrator_exists()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var client = factory.CreateClientFrom("127.0.0.1", "localhost");
        // The setup page redirects; a forged submission (with a valid antiforgery token from the login page) creates nothing.
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/account/setup")).StatusCode);
        var token = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/login");
        var response = await PostSetupAsync(client, token, "second-owner", factory.IssueSetupToken());
        Assert.Equal("/account/login", response.Headers.Location?.ToString());
        using var scope = factory.Services.CreateScope();
        Assert.Null(await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync("second-owner"));
    }

    [Fact]
    public async Task Concurrent_http_setups_create_exactly_one_administrator()
    {
        await using var factory = new WebTestFactory();
        await factory.InitializeDatabaseAsync();
        var token = factory.IssueSetupToken();
        // Fetch all forms first (the setup page redirects once setup is complete), then submit them concurrently.
        var prepared = new List<(HttpClient Client, string Token)>();
        for (var i = 0; i < 6; i++) prepared.Add(await PrepareSetupAsync(factory));
        var responses = await Task.WhenAll(prepared.Select((p, i) => PostSetupAsync(p.Client, p.Token, "admin" + i, token)));
        Assert.Equal(1, responses.Count(r => r.Headers.Location?.ToString() == WebTestFactory.AfterSetupLocation));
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
