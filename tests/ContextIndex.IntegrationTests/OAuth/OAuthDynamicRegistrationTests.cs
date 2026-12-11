// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.OAuth.OAuthClient;

namespace ContextIndex.IntegrationTests.OAuth;

public sealed class DynamicRegistrationFactory : OAuthWebFactory
{
    protected override void ConfigureSettings(IWebHostBuilder builder) =>
        builder.UseSetting("ContextIndex:RemoteMcp:AllowDynamicClientRegistration", "true");
}

/// <summary>RFC 7591 dynamic client registration (opt-in).</summary>
public sealed class OAuthDynamicRegistrationTests(DynamicRegistrationFactory factory) : IClassFixture<DynamicRegistrationFactory>
{
    [Fact]
    public async Task Enabled_registration_creates_public_loopback_clients_that_can_complete_the_flow()
    {
        using var browser = factory.NewBrowser();
        var metadata = await browser.Http.GetFromJsonAsync<JsonElement>("/.well-known/oauth-authorization-server");
        Assert.Equal("http://localhost/connect/register", metadata.GetProperty("registration_endpoint").GetString());

        var response = await browser.Http.PostAsJsonAsync("/connect/register", new
        {
            client_name = "Agent", redirect_uris = new[] { "http://127.0.0.1/callback" }, token_endpoint_auth_method = "none",
            grant_types = new[] { "authorization_code", "refresh_token" }, response_types = new[] { "code" },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var client = await response.Content.ReadFromJsonAsync<JsonElement>();
        var clientId = client.GetProperty("client_id").GetString()!;
        Assert.StartsWith("mcp-", clientId, StringComparison.Ordinal);
        Assert.Equal("none", client.GetProperty("token_endpoint_auth_method").GetString());
        Assert.False(client.TryGetProperty("client_secret", out _));

        // The new client works with any loopback port; the consent page warns that it is self-registered.
        await browser.SignInAsync("reader", OAuthWebFactory.UserPassword);
        var (verifier, challenge) = NewPkce();
        var start = await browser.GetAsync(AuthorizeUrl(challenge, clientId: clientId, redirectUri: "http://127.0.0.1:61000/callback"));
        var consent = await browser.GetStringAsync(start.Headers.Location!.OriginalString);
        Assert.Contains("registered itself", consent, StringComparison.Ordinal);
        var redirect = await AuthorizeAsync(browser, AuthorizeUrl(challenge, clientId: clientId, redirectUri: "http://127.0.0.1:61000/callback"));
        var (status, _) = await RedeemAsync(browser, Query(redirect)["code"], verifier, "http://127.0.0.1:61000/callback", clientId);
        Assert.Equal(HttpStatusCode.OK, status);

        using var scope = factory.Services.CreateScope();
        Assert.Contains(scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents, a => a.Action == "oauth.client-registered" && a.Target == clientId);
    }

    [Fact]
    public async Task Dynamic_clients_never_widen_the_sign_in_page_form_action_and_always_ask_for_consent()
    {
        using var browser = factory.NewBrowser();
        var response = await browser.Http.PostAsJsonAsync("/connect/register", new
        {
            client_name = "Agent", redirect_uris = new[] { "http://127.0.0.1/callback" }, token_endpoint_auth_method = "none",
            grant_types = new[] { "authorization_code", "refresh_token" }, response_types = new[] { "code" },
        });
        var clientId = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("client_id").GetString()!;
        var (_, challenge) = NewPkce();
        var url = AuthorizeUrl(challenge, clientId: clientId, redirectUri: "http://127.0.0.1:61001/callback");

        var start = await browser.GetAsync(url);
        Assert.StartsWith("/account/login", start.Headers.Location!.PathAndQuery, StringComparison.Ordinal);
        var loginPage = await browser.GetAsync(start.Headers.Location!.PathAndQuery);
        Assert.DoesNotContain("127.0.0.1:61001", string.Join(";", loginPage.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);

        await browser.SignInAsync("reader", OAuthWebFactory.UserPassword);
        Assert.True(Query(await AuthorizeAsync(browser, url)).ContainsKey("code"));
        // Approved once, asked again: no silent authorization for self-registered clients.
        var again = await browser.GetAsync(url);
        Assert.StartsWith("/account/consent", again.Headers.Location!.OriginalString, StringComparison.Ordinal);
        var consentPage = await browser.GetAsync(again.Headers.Location!.OriginalString);
        Assert.Contains("http://127.0.0.1:61001", string.Join(";", consentPage.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{\"redirect_uris\":[\"http://attacker.example/cb\"]}", "invalid_redirect_uri")]
    [InlineData("{\"redirect_uris\":[\"com.example.app:/cb\"]}", "invalid_redirect_uri")]
    [InlineData("{\"redirect_uris\":[]}", "invalid_redirect_uri")]
    [InlineData("{\"redirect_uris\":[\"http://127.0.0.1/cb\"],\"token_endpoint_auth_method\":\"client_secret_basic\"}", "invalid_client_metadata")]
    [InlineData("{\"redirect_uris\":[\"http://127.0.0.1/cb\"],\"grant_types\":[\"client_credentials\"]}", "invalid_client_metadata")]
    [InlineData("not json", "invalid_client_metadata")]
    public async Task Registration_rejects_unsafe_metadata(string body, string error)
    {
        using var browser = factory.NewBrowser();
        var response = await browser.Http.PostAsync("/connect/register", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(error, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Https_redirect_uris_are_accepted()
    {
        using var browser = factory.NewBrowser();
        var response = await browser.Http.PostAsJsonAsync("/connect/register", new { redirect_uris = new[] { "https://app.example.org/oauth/callback" } });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}
