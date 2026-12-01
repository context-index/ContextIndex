// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// OAuth for remote MCP clients in a real browser: an administrator registers a client on the admin page, the user approves
/// (or denies) the consent page, and the issued access token is read-only.
/// </summary>
public sealed class OAuthBrowserTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private const string Callback = "http://127.0.0.1:9/callback";

    [Fact]
    public async Task Administrator_registers_a_client_and_the_user_grants_read_only_access()
    {
        var clientId = await RegisterClientAsync("e2e-agent-approve");
        var (verifier, challenge) = Pkce();
        var callback = CaptureCallback();

        await Page.GotoAsync(AuthorizeUrl(clientId, challenge));
        await Expect(Page.GetByText("Authorize application")).ToBeVisibleAsync();
        await Expect(Page.GetByText("Access is read-only", new() { Exact = false })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Allow read-only access" }).ClickAsync();

        var query = await EventuallyAsync(() => Task.FromResult(callback.Query), q => q is not null, "redirect to the client");
        Assert.Equal("xyz", query!["state"]);
        var code = query["code"];
        Assert.False(string.IsNullOrEmpty(code));

        using var http = new HttpClient { BaseAddress = Server.BaseUri };
        using var tokenResponse = await http.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["code"] = code!, ["redirect_uri"] = Callback, ["client_id"] = clientId,
            ["code_verifier"] = verifier, ["resource"] = Server.BaseUrl + "/mcp",
        }));
        var tokenJson = await tokenResponse.Content.ReadAsStringAsync();
        Assert.True(tokenResponse.IsSuccessStatusCode, tokenJson);
        var accessToken = JsonDocument.Parse(tokenJson).RootElement.GetProperty("access_token").GetString()!;

        using var search = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/search?q=orders&project={SeededServerFixture.ShopProject}");
        search.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var searchResponse = await http.SendAsync(search);
        Assert.Equal(HttpStatusCode.OK, searchResponse.StatusCode);
        Assert.True(JsonDocument.Parse(await searchResponse.Content.ReadAsStringAsync()).RootElement.GetProperty("results").GetArrayLength() > 0);

        using var manage = new HttpRequestMessage(HttpMethod.Get, "/api/v1/admin/settings");
        manage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var manageResponse = await http.SendAsync(manage);
        Assert.Equal(HttpStatusCode.Forbidden, manageResponse.StatusCode);
    }

    [Fact]
    public async Task Denying_consent_returns_access_denied_to_the_client()
    {
        var clientId = await RegisterClientAsync("e2e-agent-deny");
        var (_, challenge) = Pkce();
        var callback = CaptureCallback();

        await Page.GotoAsync(AuthorizeUrl(clientId, challenge));
        await Page.GetByRole(AriaRole.Button, new() { Name = "Deny" }).ClickAsync();

        var query = await EventuallyAsync(() => Task.FromResult(callback.Query), q => q is not null, "redirect to the client");
        Assert.Equal("access_denied", query!["error"]);
        Assert.False(query.ContainsKey("code"));
    }

    private async Task<string> RegisterClientAsync(string clientId)
    {
        await GotoAsync("/admin/oauth-clients");
        await Page.GetByLabel("Display name").FillAsync("E2E " + clientId);
        await Page.GetByLabel("Client ID").FillAsync(clientId);
        await Page.GetByLabel("Redirect URIs").FillAsync("http://127.0.0.1/callback");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await ExpectSnackbarAsync(clientId);
        await Expect(Page.Locator("td").GetByText(clientId, new() { Exact = true })).ToBeVisibleAsync();
        await AssertHealthyAsync();
        return clientId;
    }

    private string AuthorizeUrl(string clientId, string challenge) =>
        $"{Server.BaseUrl}/connect/authorize?client_id={Uri.EscapeDataString(clientId)}&response_type=code" +
        $"&redirect_uri={Uri.EscapeDataString(Callback)}&scope={Uri.EscapeDataString("contextindex.read offline_access")}" +
        $"&code_challenge={challenge}&code_challenge_method=S256&state=xyz&resource={Uri.EscapeDataString(Server.BaseUrl + "/mcp")}";

    /// <summary>
    /// Records the browser's redirect to the client's loopback callback. Nothing listens on that port (routes do not see
    /// requests issued by server redirects), so the navigation itself fails after the request has been observed.
    /// </summary>
    private CallbackCapture CaptureCallback()
    {
        var capture = new CallbackCapture();
        AllowFailedRequest("127\\.0\\.0\\.1:9/callback");
        AllowConsoleError("127\\.0\\.0\\.1:9");
        Page.Request += (_, request) =>
        {
            if (!request.Url.StartsWith(Callback, StringComparison.Ordinal)) return;
            capture.Query = new Uri(request.Url).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Split('=', 2))
                .ToDictionary(p => Uri.UnescapeDataString(p[0]), p => p.Length > 1 ? Uri.UnescapeDataString(p[1].Replace('+', ' ')) : "");
        };
        return capture;
    }

    private static (string Verifier, string Challenge) Pkce()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        return (verifier, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed class CallbackCapture
    {
        public volatile Dictionary<string, string>? Query;
    }
}
