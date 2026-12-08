// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.OAuth.OAuthClient;

namespace ContextIndex.IntegrationTests.OAuth;

/// <summary>The embedded OAuth 2.1 authorization server used by remote MCP clients.</summary>
public sealed class OAuthAuthorizationServerTests(OAuthWebFactory factory) : IClassFixture<OAuthWebFactory>
{
    [Fact]
    public async Task Authorization_code_flow_with_pkce_issues_read_only_tokens_for_mcp_and_search()
    {
        using var browser = factory.NewBrowser();
        var (verifier, challenge) = NewPkce();

        // Not signed in: the authorization endpoint sends the browser to the sign-in page and back.
        var start = await browser.GetAsync(AuthorizeUrl(challenge, state: "s1"));
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        var login = start.Headers.Location!.PathAndQuery;
        Assert.StartsWith("/account/login", login, StringComparison.Ordinal);
        var returnUrl = Query(start.Headers.Location!)["ReturnUrl"];
        Assert.StartsWith("/connect/authorize?", returnUrl, StringComparison.Ordinal);

        // The sign-in page of an authorization request allows the redirect back to the registered client in form-action.
        var loginPage = await browser.GetAsync(login);
        var loginCsp = string.Join(";", loginPage.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("form-action 'self'", loginCsp, StringComparison.Ordinal);
        Assert.Contains("http://127.0.0.1:53682", loginCsp, StringComparison.Ordinal);
        Assert.DoesNotContain("http://127.0.0.1:53682", string.Join(";", (await browser.GetAsync("/account/login")).Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);

        // "flow" can read project alpha only and has not consented to any client yet.
        await browser.SignInAsync("flow", OAuthWebFactory.UserPassword, returnUrl);
        var consent = await browser.GetAsync(returnUrl);
        Assert.Equal(HttpStatusCode.Redirect, consent.StatusCode);
        Assert.StartsWith("/account/consent", consent.Headers.Location!.OriginalString, StringComparison.Ordinal);
        var consentPage = await browser.GetAsync(consent.Headers.Location!.OriginalString);
        var html = await consentPage.Content.ReadAsStringAsync();
        Assert.Contains("Test CLI", html, StringComparison.Ordinal);
        Assert.Contains("contextindex.read", html, StringComparison.Ordinal);
        Assert.Contains("http://127.0.0.1:53682", string.Join(";", consentPage.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);

        var form = Browser.HiddenInputs(html);
        form.Add(new("ci_decision", "approve"));
        var approved = await browser.PostFormAsync("/connect/authorize", form);
        Assert.Equal(HttpStatusCode.Redirect, approved.StatusCode);
        var callback = approved.Headers.Location!;
        Assert.StartsWith(OAuthWebFactory.RedirectUri, callback.GetLeftPart(UriPartial.Path), StringComparison.Ordinal);
        var parameters = Query(callback);
        Assert.Equal("s1", parameters["state"]);

        var (status, tokens) = await RedeemAsync(browser, parameters["code"], verifier);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("Bearer", tokens.GetProperty("token_type").GetString());
        Assert.True(tokens.TryGetProperty("refresh_token", out _));
        var accessToken = tokens.GetProperty("access_token").GetString()!;

        using var api = Bearer(factory, accessToken);
        // The user can read project alpha only (beta exists but is not granted).
        var search = await api.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=keyword&pageSize=50");
        var projects = search.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("projectId").GetString()).Distinct().ToList();
        Assert.Equal(["alpha"], projects);
        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync("/api/v1/projects/beta")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/v1/projects/alpha")).StatusCode);

        var (mcpStatus, mcp) = await CallToolAsync(api, "search_knowledge", new { query = "Orders", mode = "keyword", pageSize = 50 });
        Assert.Equal(HttpStatusCode.OK, mcpStatus);
        var text = ToolText(mcp!.Value);
        Assert.Contains("\"projectId\":\"alpha\"", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"projectId\":\"beta\"", text, StringComparison.Ordinal);
        var (_, betaOnly) = await CallToolAsync(api, "search_knowledge", new { query = "Orders", mode = "keyword", projectIds = new[] { "beta" } });
        Assert.DoesNotContain("\"projectId\":\"beta\"", betaOnly!.Value.ToString(), StringComparison.Ordinal);

        // Consent is remembered: the next authorization goes straight back to the client.
        var (verifier2, challenge2) = NewPkce();
        var again = await browser.GetAsync(AuthorizeUrl(challenge2, state: "s2"));
        Assert.Equal(HttpStatusCode.Redirect, again.StatusCode);
        Assert.StartsWith(OAuthWebFactory.RedirectUri, again.Headers.Location!.GetLeftPart(UriPartial.Path), StringComparison.Ordinal);
        var (status2, _) = await RedeemAsync(browser, Query(again.Headers.Location!)["code"], verifier2);
        Assert.Equal(HttpStatusCode.OK, status2);

        // The code is single-use; replaying it also revokes the tokens issued from it (RFC 6749, section 4.1.2).
        var (replayStatus, replay) = await RedeemAsync(browser, parameters["code"], verifier);
        Assert.Equal(HttpStatusCode.BadRequest, replayStatus);
        Assert.Equal("invalid_grant", replay.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.GetAsync("/api/v1/projects")).StatusCode);

        // A replay also revokes the remembered consent (OpenIddict 7.10, GHSA-46m5-h4wg-43f6): the user is asked again.
        var (_, challenge3) = NewPkce();
        var afterReplay = await browser.GetAsync(AuthorizeUrl(challenge3, state: "s3"));
        Assert.Equal(HttpStatusCode.Redirect, afterReplay.StatusCode);
        Assert.StartsWith("/account/consent", afterReplay.Headers.Location!.OriginalString, StringComparison.Ordinal);

        using var scope = factory.Services.CreateScope();
        var actions = scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.Select(a => a.Action).ToList();
        Assert.Contains("oauth.consent-granted", actions);
        Assert.Contains("oauth.code-issued", actions);
        Assert.Contains("oauth.token-issued", actions);
        Assert.Contains("oauth.client-created", actions);
    }

    [Fact]
    public async Task Access_tokens_are_read_only_even_for_administrators()
    {
        using var browser = factory.NewBrowser();
        var tokens = await GetTokensAsync(browser, "admin", OAuthWebFactory.AdminPassword);
        using var api = Bearer(factory, tokens.GetProperty("access_token").GetString()!);

        var search = await api.GetFromJsonAsync<JsonElement>("/api/v1/search?q=Orders&mode=keyword&pageSize=50");
        var projects = search.GetProperty("results").EnumerateArray().Select(r => r.GetProperty("projectId").GetString()).Distinct().Order().ToList();
        Assert.Equal(["alpha", "beta"], projects);

        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync("/api/v1/manage/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.PostAsJsonAsync("/api/v1/manage/projects", new { id = "x", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync("/api/v1/admin/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync("/api/v1/admin/oauth-clients")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "escalate" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.PostAsJsonAsync("/api/v1/manage/projects/alpha/index", new { fullRebuild = true })).StatusCode);
        // Tokens never authenticate the UI or the consent endpoint as the user.
        var ui = await api.GetAsync("/admin/users");
        Assert.NotEqual(HttpStatusCode.OK, ui.StatusCode);
    }

    [Fact]
    public async Task Refresh_tokens_work_and_revoked_tokens_are_rejected()
    {
        using var browser = factory.NewBrowser();
        var tokens = await GetTokensAsync(browser, "reader", OAuthWebFactory.UserPassword);
        var refreshToken = tokens.GetProperty("refresh_token").GetString()!;

        var (status, refreshed) = await TokenAsync(browser, new()
        {
            ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken, ["client_id"] = OAuthWebFactory.ClientId,
        });
        Assert.Equal(HttpStatusCode.OK, status);
        var accessToken = refreshed.GetProperty("access_token").GetString()!;
        var rotatedRefreshToken = refreshed.GetProperty("refresh_token").GetString()!;
        using var api = Bearer(factory, accessToken);
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/v1/projects")).StatusCode);

        // Revoke the access token (RFC 7009): rejected immediately.
        var revoke = await browser.PostFormAsync("/connect/revoke", new Dictionary<string, string>
        {
            ["token"] = accessToken, ["token_type_hint"] = "access_token", ["client_id"] = OAuthWebFactory.ClientId,
        });
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.GetAsync("/api/v1/projects")).StatusCode);
        var (mcpStatus, _) = await CallToolAsync(api, "get_project_information", new { });
        Assert.Equal(HttpStatusCode.Unauthorized, mcpStatus);

        // Revoke the refresh token: it can no longer be redeemed.
        revoke = await browser.PostFormAsync("/connect/revoke", new Dictionary<string, string>
        {
            ["token"] = rotatedRefreshToken, ["token_type_hint"] = "refresh_token", ["client_id"] = OAuthWebFactory.ClientId,
        });
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        var (afterRevoke, error) = await TokenAsync(browser, new()
        {
            ["grant_type"] = "refresh_token", ["refresh_token"] = rotatedRefreshToken, ["client_id"] = OAuthWebFactory.ClientId,
        });
        Assert.Equal(HttpStatusCode.BadRequest, afterRevoke);
        Assert.Equal("invalid_grant", error.GetProperty("error").GetString());

        using var scope = factory.Services.CreateScope();
        Assert.Contains(scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents, a => a.Action == "oauth.token-revoked");
    }

    [Fact]
    public async Task Invalid_authorization_requests_are_rejected()
    {
        using var browser = factory.NewBrowser();
        await browser.SignInAsync("reader", OAuthWebFactory.UserPassword);
        var (verifier, challenge) = NewPkce();

        // Missing PKCE and "plain" PKCE are rejected before any code is issued.
        await AssertAuthorizationErrorAsync(browser, AuthorizeUrl(""), "invalid_request");
        await AssertAuthorizationErrorAsync(browser, AuthorizeUrl(verifier, method: "plain"), "invalid_request");
        // Unknown client and unregistered redirect URI: no redirect to the (untrusted) URI.
        var unknown = await browser.GetAsync(AuthorizeUrl(challenge, clientId: "unknown-client"));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        var mismatch = await browser.GetAsync(AuthorizeUrl(challenge, redirectUri: "http://127.0.0.1:53682/other"));
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);
        var foreign = await browser.GetAsync(AuthorizeUrl(challenge, redirectUri: "https://attacker.example/callback"));
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        // Implicit flow / unsupported response types.
        await AssertAuthorizationErrorAsync(browser, AuthorizeUrl(challenge).Replace("response_type=code", "response_type=token", StringComparison.Ordinal), null);

        // A valid code with a wrong verifier, or redeemed with another redirect URI, is rejected.
        var redirect = await AuthorizeAsync(browser, AuthorizeUrl(challenge));
        var (wrongVerifier, error) = await RedeemAsync(browser, Query(redirect)["code"], NewPkce().Verifier);
        Assert.Equal(HttpStatusCode.BadRequest, wrongVerifier);
        Assert.Equal("invalid_grant", error.GetProperty("error").GetString());

        (verifier, challenge) = NewPkce();
        redirect = await AuthorizeAsync(browser, AuthorizeUrl(challenge));
        var (wrongRedirect, _) = await RedeemAsync(browser, Query(redirect)["code"], verifier, redirectUri: "http://127.0.0.1:1234/callback");
        Assert.Equal(HttpStatusCode.BadRequest, wrongRedirect);

        // The password grant is not enabled.
        var (password, passwordError) = await TokenAsync(browser, new()
        {
            ["grant_type"] = "password", ["username"] = "reader", ["password"] = OAuthWebFactory.UserPassword, ["client_id"] = OAuthWebFactory.ClientId,
        });
        Assert.Equal(HttpStatusCode.BadRequest, password);
        Assert.Equal("unsupported_grant_type", passwordError.GetProperty("error").GetString());
    }

    /// <summary>OpenIddict either redirects the error to the (validated) client or answers 400; never with a code.</summary>
    private static async Task AssertAuthorizationErrorAsync(Browser browser, string url, string? error)
    {
        var response = await browser.GetAsync(url);
        if (response.StatusCode == HttpStatusCode.Redirect)
        {
            var query = Query(response.Headers.Location!);
            Assert.False(query.ContainsKey("code"));
            if (error is not null) Assert.Equal(error, query["error"]);
            else Assert.True(query.ContainsKey("error"));
            return;
        }
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        if (error is not null) Assert.Contains(error, await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Denied_consent_returns_access_denied_to_the_client()
    {
        using var browser = factory.NewBrowser();
        await browser.SignInAsync("outsider", OAuthWebFactory.UserPassword);
        var (_, challenge) = NewPkce();
        var redirect = await AuthorizeAsync(browser, AuthorizeUrl(challenge, state: "deny-state"), approve: false);
        var query = Query(redirect);
        Assert.Equal("access_denied", query["error"]);
        Assert.Equal("deny-state", query["state"]);
        Assert.False(query.ContainsKey("code"));

        // A consent decision without the antiforgery token is refused.
        var (_, challenge2) = NewPkce();
        var start = await browser.GetAsync(AuthorizeUrl(challenge2));
        var html = await browser.GetStringAsync(start.Headers.Location!.OriginalString);
        var forged = Browser.HiddenInputs(html).Where(i => i.Key != "__RequestVerificationToken").ToList();
        forged.Add(new("ci_decision", "approve"));
        var response = await browser.PostFormAsync("/connect/authorize", forged);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Tokens_are_bound_to_the_mcp_resource()
    {
        using var browser = factory.NewBrowser();
        await browser.SignInAsync("reader", OAuthWebFactory.UserPassword);
        var (_, challenge) = NewPkce();
        var foreign = await AuthorizeAsync(browser, AuthorizeUrl(challenge, resource: "https://other.example/mcp"));
        Assert.Equal("invalid_target", Query(foreign)["error"]);

        // Without a resource parameter the MCP resource is the default audience.
        var tokens = await GetTokensAsync(browser, "reader", OAuthWebFactory.UserPassword, signIn: false);
        var accessToken = tokens.GetProperty("access_token").GetString()!;
        using var sameHost = Bearer(factory, accessToken);
        Assert.Equal(HttpStatusCode.OK, (await CallToolAsync(sameHost, "get_project_information", new { })).Status);

        // The same token presented to a differently named resource (other audience) is rejected.
        using var otherHost = Bearer(factory, accessToken, "http://contextindex.other.test");
        Assert.Equal(HttpStatusCode.Unauthorized, (await CallToolAsync(otherHost, "get_project_information", new { })).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await otherHost.GetAsync("/api/v1/projects")).StatusCode);
        // Garbage bearer tokens are rejected with the MCP challenge.
        using var garbage = Bearer(factory, "not-a-token");
        var response = await garbage.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("resource_metadata=", response.Headers.WwwAuthenticate.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disabled_users_and_changed_credentials_invalidate_tokens()
    {
        using var browser = factory.NewBrowser();
        var tokens = await GetTokensAsync(browser, "disabled", OAuthWebFactory.UserPassword);
        using var api = Bearer(factory, tokens.GetProperty("access_token").GetString()!);
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/v1/projects")).StatusCode);

        var userId = await factory.UserIdAsync("disabled");
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(AccessScope.LocalAdministrator("test"), userId, "disabled", null,
                enabled: false, Roles.Reader, CancellationToken.None);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await CallToolAsync(api, "get_project_information", new { })).Status);
        var (status, error) = await TokenAsync(browser, new()
        {
            ["grant_type"] = "refresh_token", ["refresh_token"] = tokens.GetProperty("refresh_token").GetString()!, ["client_id"] = OAuthWebFactory.ClientId,
        });
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("invalid_grant", error.GetProperty("error").GetString());

        // Re-enabling does not resurrect tokens issued before the security stamp changed.
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(AccessScope.LocalAdministrator("test"), userId, "disabled", null,
                enabled: true, Roles.Reader, CancellationToken.None);
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Unauthenticated_mcp_requests_get_the_protected_resource_metadata_challenge()
    {
        using var anonymous = factory.NewBrowser();
        var response = await anonymous.Http.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        var challenge = response.Headers.WwwAuthenticate.ToString();
        Assert.Contains("Bearer", challenge, StringComparison.Ordinal);
        Assert.Contains("resource_metadata=\"http://localhost/.well-known/oauth-protected-resource/mcp\"", challenge, StringComparison.Ordinal);

        foreach (var path in new[] { "/.well-known/oauth-protected-resource/mcp", "/.well-known/oauth-protected-resource" })
        {
            var metadata = await anonymous.Http.GetFromJsonAsync<JsonElement>(path);
            Assert.Equal("http://localhost/mcp", metadata.GetProperty("resource").GetString());
            Assert.Equal(["http://localhost/"], metadata.GetProperty("authorization_servers").EnumerateArray().Select(e => e.GetString()));
            Assert.Contains("contextindex.read", metadata.GetProperty("scopes_supported").EnumerateArray().Select(e => e.GetString()));
            Assert.Contains("mcp:write", metadata.GetProperty("scopes_supported").EnumerateArray().Select(e => e.GetString()));
        }

        foreach (var path in new[] { "/.well-known/oauth-authorization-server", "/.well-known/openid-configuration" })
        {
            var server = await anonymous.Http.GetFromJsonAsync<JsonElement>(path);
            Assert.Equal("http://localhost/", server.GetProperty("issuer").GetString());
            Assert.Equal(["S256"], server.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(e => e.GetString()));
            Assert.Equal("http://localhost/connect/authorize", server.GetProperty("authorization_endpoint").GetString());
            Assert.Equal("http://localhost/connect/token", server.GetProperty("token_endpoint").GetString());
            Assert.Equal("http://localhost/connect/revoke", server.GetProperty("revocation_endpoint").GetString());
            var grants = server.GetProperty("grant_types_supported").EnumerateArray().Select(e => e.GetString()).ToList();
            Assert.DoesNotContain("password", grants);
            Assert.DoesNotContain("implicit", grants);
            // Every client is public (PKCE without a secret): the endpoints authenticate clients with "none" only.
            Assert.Equal(["none"], server.GetProperty("token_endpoint_auth_methods_supported").EnumerateArray().Select(e => e.GetString()));
            Assert.Equal(["none"], server.GetProperty("revocation_endpoint_auth_methods_supported").EnumerateArray().Select(e => e.GetString()));
            Assert.False(server.TryGetProperty("registration_endpoint", out _));
        }

        // Dynamic client registration is disabled by default.
        var register = await anonymous.Http.PostAsJsonAsync("/connect/register", new { redirect_uris = new[] { "http://127.0.0.1/cb" } });
        Assert.Equal(HttpStatusCode.NotFound, register.StatusCode);
    }

    [Fact]
    public async Task Plain_http_from_non_loopback_clients_is_refused()
    {
        using var browser = factory.NewBrowser();
        var request = new HttpRequestMessage(HttpMethod.Get, "/.well-known/oauth-authorization-server");
        request.Headers.Add("X-Test-Client-Address", "203.0.113.7");
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.Http.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task Api_keys_keep_working_on_mcp_and_api()
    {
        var readerId = await factory.UserIdAsync("reader");
        string key;
        using (var scope = factory.Services.CreateScope())
        {
            var scopeFor = new AccessScope { IsAuthenticated = true, UserId = readerId, DisplayName = "reader", ReadableProjects = new HashSet<string> { "alpha" } };
            key = (await scope.ServiceProvider.GetRequiredService<ApiKeyService>().CreateAsync(scopeFor, "k", null, null, null, CancellationToken.None)).Secret;
        }
        using var bearer = Bearer(factory, key);
        Assert.Equal(HttpStatusCode.OK, (await bearer.GetAsync("/api/v1/projects/alpha")).StatusCode);
        var (status, body) = await CallToolAsync(bearer, "search_knowledge", new { query = "Orders", mode = "keyword" });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Contains("\"projectId\":\"alpha\"", ToolText(body!.Value), StringComparison.Ordinal);
        using var header = factory.CreateDefaultClient(new Uri("http://localhost"));
        header.DefaultRequestHeaders.Add("X-Api-Key", key);
        Assert.Equal(HttpStatusCode.OK, (await header.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await header.GetAsync("/api/v1/admin/oauth-clients")).StatusCode);
    }

    [Fact]
    public async Task The_mcp_write_scope_needs_its_own_consent_and_lets_tokens_manage_on_mcp_only()
    {
        using var browser = factory.NewBrowser();
        await browser.SignInAsync("admin", OAuthWebFactory.AdminPassword);
        // A consent to read only does not cover mcp:write: the consent page asks again, names the scope and warns.
        await GetTokensAsync(browser, "admin", OAuthWebFactory.AdminPassword, signIn: false);
        var (verifier, challenge) = NewPkce();
        var url = AuthorizeUrl(challenge, scope: "contextindex.read mcp:write offline_access");
        var start = await browser.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
        Assert.StartsWith("/account/consent", start.Headers.Location!.OriginalString, StringComparison.Ordinal);
        var html = await browser.GetStringAsync(start.Headers.Location!.OriginalString);
        Assert.Contains("mcp:write", html, StringComparison.Ordinal);
        Assert.Contains("data-testid=\"oauth-consent-mcp-write\"", html, StringComparison.Ordinal);
        Assert.Contains("change data in the projects you manage through plugin MCP tools", html, StringComparison.Ordinal);

        var redirect = await AuthorizeAsync(browser, url);
        var (status, tokens) = await RedeemAsync(browser, Query(redirect)["code"], verifier);
        Assert.Equal(HttpStatusCode.OK, status);
        if (tokens.TryGetProperty("scope", out var grantedScopes)) Assert.Contains("mcp:write", grantedScopes.GetString()!.Split(' '));
        // Over the HTTP API the token stays read-only.
        using var api = Bearer(factory, tokens.GetProperty("access_token").GetString()!);
        Assert.Equal(HttpStatusCode.Forbidden, (await api.PostAsJsonAsync("/api/v1/manage/projects", new { id = "x", name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/v1/projects")).StatusCode);

        // The resolved permissions: manage rights on MCP with the scope (never administration), read-only without it or elsewhere.
        var adminId = await factory.UserIdAsync("admin");
        using var scope = factory.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>();
        static ClaimsPrincipal Token(string userId, string channel, bool mcpWrite) => new(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ContextIndexClaims.AuthMethod, "oauth"), new Claim(ContextIndexClaims.Channel, channel) }
                .Concat(mcpWrite ? [new Claim(ContextIndexClaims.OAuthScope, ApiKeyScopes.McpWrite)] : []), "test"));
        var writer = await resolver.ResolveAsync(Token(adminId, "mcp", mcpWrite: true), CancellationToken.None);
        Assert.True(writer.CanManageAll);
        Assert.False(writer.IsAdministrator);
        var reader = await resolver.ResolveAsync(Token(adminId, "mcp", mcpWrite: false), CancellationToken.None);
        Assert.False(reader.CanManageAll);
        Assert.Empty(reader.ManageableProjects!);
        var onApi = await resolver.ResolveAsync(Token(adminId, "api", mcpWrite: true), CancellationToken.None);
        Assert.False(onApi.CanManageAll);
        Assert.Empty(onApi.ManageableProjects!);

        var granted = scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.Where(a => a.Action == "oauth.consent-granted").Select(a => a.Details).ToList();
        Assert.Contains(granted, d => d!.Contains("mcp:write", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Clients_registered_before_the_mcp_write_scope_get_its_permission_at_startup_and_it_is_audited()
    {
        using var scope = factory.Services.CreateScope();
        var applications = scope.ServiceProvider.GetRequiredService<OpenIddict.Abstractions.IOpenIddictApplicationManager>();
        var descriptor = new OpenIddict.Abstractions.OpenIddictApplicationDescriptor
        {
            ClientId = "legacy-client", DisplayName = "Legacy", ClientType = OpenIddict.Abstractions.OpenIddictConstants.ClientTypes.Public,
            Permissions =
            {
                OpenIddict.Abstractions.OpenIddictConstants.Permissions.Endpoints.Authorization,
                OpenIddict.Abstractions.OpenIddictConstants.Permissions.Prefixes.Scope + "contextindex.read",
            },
        };
        descriptor.RedirectUris.Add(new Uri("http://127.0.0.1/legacy"));
        var application = await applications.CreateAsync(descriptor);
        var clients = scope.ServiceProvider.GetRequiredService<ContextIndex.Web.Security.OAuth.OAuthClientService>();

        Assert.True(await clients.EnsureScopePermissionsAsync(CancellationToken.None) >= 1);
        Assert.Contains("scp:mcp:write", await applications.GetPermissionsAsync(application));
        var audit = scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents
            .Where(a => a.Action == "oauth.client-updated" && a.Target == "legacy-client").ToList();
        var upgraded = Assert.Single(audit);
        Assert.Equal("system", upgraded.Actor);
        Assert.Contains("scp:mcp:write", upgraded.Details, StringComparison.Ordinal);
        // Idempotent: nothing left to add.
        await clients.EnsureScopePermissionsAsync(CancellationToken.None);
        Assert.Single(scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.Where(a => a.Action == "oauth.client-updated" && a.Target == "legacy-client"));
    }

    [Fact]
    public async Task Administrators_manage_clients_and_deleting_a_client_revokes_its_tokens()
    {
        using var admin = factory.NewBrowser();
        await admin.SignInAsync("admin", OAuthWebFactory.AdminPassword);
        // CSRF header required for cookie-authenticated changes.
        var noHeader = await admin.Http.PostAsJsonAsync("/api/v1/admin/oauth-clients", new { displayName = "x", redirectUris = new[] { "http://127.0.0.1/cb" } });
        Assert.Equal(HttpStatusCode.Forbidden, noHeader.StatusCode);
        var invalid = await admin.SendJsonAsync(HttpMethod.Post, "/api/v1/admin/oauth-clients", new { displayName = "Bad", redirectUris = new[] { "http://attacker.example/cb" } });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var created = await admin.SendJsonAsync(HttpMethod.Post, "/api/v1/admin/oauth-clients",
            new { clientId = "ide-ext", displayName = "IDE", redirectUris = new[] { "http://localhost/cb", "com.example.ide:/oauth" } });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var duplicate = await admin.SendJsonAsync(HttpMethod.Post, "/api/v1/admin/oauth-clients", new { clientId = "ide-ext", displayName = "IDE", redirectUris = new[] { "http://localhost/cb" } });
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var updated = await admin.SendJsonAsync(HttpMethod.Put, "/api/v1/admin/oauth-clients/ide-ext",
            new { displayName = "IDE extension", redirectUris = new[] { "http://localhost/cb" } });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var list = await admin.Http.GetFromJsonAsync<JsonElement>("/api/v1/admin/oauth-clients");
        Assert.Contains(list.EnumerateArray(), c => c.GetProperty("clientId").GetString() == "ide-ext" && c.GetProperty("displayName").GetString() == "IDE extension");

        // Obtain a token for the new client, then delete the client.
        var (verifier, challenge) = NewPkce();
        var redirect = await AuthorizeAsync(admin, AuthorizeUrl(challenge, clientId: "ide-ext", redirectUri: "http://localhost:41234/cb"));
        var (status, tokens) = await RedeemAsync(admin, Query(redirect)["code"], verifier, "http://localhost:41234/cb", "ide-ext");
        Assert.Equal(HttpStatusCode.OK, status);
        using var api = Bearer(factory, tokens.GetProperty("access_token").GetString()!);
        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync("/api/v1/projects")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.SendJsonAsync(HttpMethod.Delete, "/api/v1/admin/oauth-clients/ide-ext")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Http.GetAsync("/api/v1/admin/oauth-clients/ide-ext")).StatusCode);

        // Non-administrators cannot manage clients.
        using var reader = factory.NewBrowser();
        await reader.SignInAsync("reader", OAuthWebFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.Http.GetAsync("/api/v1/admin/oauth-clients")).StatusCode);
    }
}
