// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity.SignIn;
using static ContextIndex.IntegrationTests.SignIn.SignInTestKit;

namespace ContextIndex.IntegrationTests.SignIn;

/// <summary>
/// The passkey endpoints without an authenticator (the ceremonies themselves run in the browser tests with a virtual authenticator): the options
/// ASP.NET Core Identity creates, the CSRF header, secure contexts, the policy switch, single-use state and the confirmation of identity.
/// </summary>
public sealed class PasskeyEndpointTests
{
    private static async Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string path, object body, bool header = true)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
        if (header) request.Headers.Add("X-Requested-With", "ContextIndex");
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Sign_in_options_ask_for_user_verification_and_discoverable_passkeys_of_this_host()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var client = Client(factory);
        // Without the CSRF header (a cross-site form or simple request): refused.
        Assert.Equal(HttpStatusCode.Forbidden, (await PostJsonAsync(client, "/account/passkeys/sign-in/options", new { }, header: false)).StatusCode);
        var response = await PostJsonAsync(client, "/account/passkeys/sign-in/options", new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var options = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("localhost", options.GetProperty("rpId").GetString());
        Assert.Equal("required", options.GetProperty("userVerification").GetString());
        Assert.True(options.GetProperty("challenge").GetString()!.Length >= 22);
        Assert.False(options.TryGetProperty("allowCredentials", out var allow) && allow.ValueKind == JsonValueKind.Array && allow.GetArrayLength() > 0);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("ContextIndex.Passkey=", StringComparison.Ordinal) && c.Contains("httponly", StringComparison.OrdinalIgnoreCase)
            && c.Contains("samesite=strict", StringComparison.OrdinalIgnoreCase));

        // A forged response fails and uses up the pending state; a second answer finds none.
        var forged = new { credential = new { id = "AAAA", rawId = "AAAA", type = "public-key", response = new { clientDataJSON = "e30", authenticatorData = "AAAA", signature = "AAAA" } }, returnUrl = "/" };
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/account/passkeys/sign-in", forged)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/account/passkeys/sign-in", forged)).StatusCode);
        var audit = await AuditAsync(factory, "login.failed");
        Assert.Contains(audit, e => e.Details!.StartsWith("passkey: verification failed", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Details!.StartsWith("passkey: no pending sign-in", StringComparison.Ordinal));
        Assert.False(await SignedInAsync(client));
    }

    [Fact]
    public async Task Passkeys_need_a_host_name_and_https_or_localhost_and_follow_the_policy()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var byIp = factory.CreateClientFrom("203.0.113.20", host: "127.0.0.1:5184");
        var ip = await PostJsonAsync(byIp, "/account/passkeys/sign-in/options", new { });
        Assert.Equal(HttpStatusCode.BadRequest, ip.StatusCode);
        Assert.Equal("IpAddress", (await ip.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("problem").GetString());
        // The sign-in page then offers no passkey button.
        Assert.DoesNotContain("data-testid=\"login-passkey\"", await byIp.GetStringAsync("/account/login"), StringComparison.Ordinal);
        var localhost = Client(factory);
        Assert.Contains("data-testid=\"login-passkey\"", await localhost.GetStringAsync("/account/login"), StringComparison.Ordinal);

        await SetPolicyAsync(factory, p => p.AllowPasskeys = false);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(localhost, "/account/passkeys/sign-in/options", new { })).StatusCode);
        Assert.DoesNotContain("data-testid=\"login-passkey\"", await localhost.GetStringAsync("/account/login"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Adding_a_passkey_needs_a_session_and_a_confirmation_of_identity()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("pia", Roles.Reader);
        var anonymous = Client(factory);
        var denied = await PostJsonAsync(anonymous, "/account/passkeys/register/options", new { });
        Assert.True(denied.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Redirect, denied.StatusCode.ToString());

        var client = Client(factory, "203.0.113.21");
        Assert.Equal("/", await PasswordAsync(client, "pia", WebTestFactory.UserPassword));
        // Signed in a moment ago: no further confirmation needed.
        var response = await PostJsonAsync(client, "/account/passkeys/register/options", new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var options = body.GetProperty("options");
        Assert.Equal("localhost", options.GetProperty("rp").GetProperty("id").GetString());
        Assert.Equal("pia", options.GetProperty("user").GetProperty("name").GetString());
        Assert.Equal("required", options.GetProperty("authenticatorSelection").GetProperty("userVerification").GetString());
        Assert.Equal("preferred", options.GetProperty("authenticatorSelection").GetProperty("residentKey").GetString());

        // An attestation that is not real is refused and audited; nothing is stored.
        var forged = new { credential = new { id = "AAAA", rawId = "AAAA", type = "public-key", response = new { clientDataJSON = "e30", attestationObject = "AAAA" } }, name = "x" };
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/account/passkeys/register", forged)).StatusCode);
        Assert.Contains(await AuditAsync(factory, "user.sign-in-method-add-failed"), e => e.ActorId == id && e.Details!.StartsWith("kind=passkey; verification failed", StringComparison.Ordinal));
        var counts = await AllCountsAsync(factory);
        Assert.False(counts.ContainsKey(id));

        // Confirming with a passkey starts an assertion for this account's passkeys only.
        var reauth = await PostJsonAsync(client, "/account/passkeys/reauthenticate/options", new { });
        Assert.Equal(HttpStatusCode.OK, reauth.StatusCode);
        Assert.Equal("required", (await reauth.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("userVerification").GetString());
    }

    [Fact]
    public async Task The_second_step_passkey_options_need_the_ticket_of_the_first_step()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("quinn", Roles.Reader);
        await AddAuthenticatorAsync(factory, id);
        var client = Client(factory);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostJsonAsync(client, "/account/passkeys/two-factor/options", new { })).StatusCode);
        await PasswordAsync(client, "quinn", WebTestFactory.UserPassword);
        var response = await PostJsonAsync(client, "/account/passkeys/two-factor/options", new { });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Quinn has no passkey: nothing is allowed.
        var options = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(!options.TryGetProperty("allowCredentials", out var allow) || allow.GetArrayLength() == 0);
    }

    private static async Task<IReadOnlyDictionary<string, SignInMethodCounts>> AllCountsAsync(WebTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<SignInMethodService>().CountsAsync(WebTestFactory.Admin, CancellationToken.None);
    }
}
