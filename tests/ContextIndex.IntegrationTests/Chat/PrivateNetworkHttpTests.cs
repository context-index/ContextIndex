// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Json;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Plain HTTP to chat model servers in the private network (owner decision 2026-12-17): only with remote endpoints and its own audited consent;
/// every address a name resolves to must be private (RFC 1918, IPv6 unique local, also IPv4-mapped; never link-local/metadata, unspecified,
/// multicast, carrier-grade NAT or public); the connection is pinned to the checked address (DNS rebinding cannot redirect it), never uses a
/// proxy and never follows a redirect, so the API key never reaches a public address unencrypted.
/// </summary>
public sealed class PrivateNetworkHttpTests(ChatFixture fixture) : IClassFixture<ChatFixture>
{
    [Theory]
    [InlineData("10.0.0.1")]
    [InlineData("10.255.255.254")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.254")]
    [InlineData("192.168.1.10")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456:789a::5")]
    [InlineData("::ffff:10.1.2.3")]
    [InlineData("::ffff:192.168.0.7")]
    public void Private_network_addresses_are_accepted(string address) =>
        Assert.True(NetworkAddresses.IsPrivateNetwork(IPAddress.Parse(address)), address);

    [Theory]
    [InlineData("169.254.169.254")]           // link-local: cloud instance metadata
    [InlineData("169.254.0.1")]
    [InlineData("fe80::1")]                   // IPv6 link-local
    [InlineData("0.0.0.0")]                   // unspecified
    [InlineData("0.1.2.3")]                   // "this network"
    [InlineData("::")]
    [InlineData("224.0.0.1")]                 // multicast
    [InlineData("239.255.255.250")]
    [InlineData("255.255.255.255")]           // broadcast
    [InlineData("ff02::1")]                   // IPv6 multicast
    [InlineData("8.8.8.8")]                   // public
    [InlineData("1.1.1.1")]
    [InlineData("2001:4860:4860::8888")]
    [InlineData("100.64.0.1")]                // carrier-grade NAT is not RFC 1918
    [InlineData("172.15.255.255")]            // just outside 172.16.0.0/12
    [InlineData("172.32.0.0")]
    [InlineData("192.169.0.1")]
    [InlineData("11.0.0.1")]
    [InlineData("fec0::1")]                   // deprecated site-local
    [InlineData("::ffff:169.254.169.254")]    // IPv4-mapped link-local
    [InlineData("::ffff:8.8.8.8")]            // IPv4-mapped public
    [InlineData("::ffff:0.0.0.0")]
    [InlineData("64:ff9b::a00:1")]            // NAT64 of 10.0.0.1: forwarded by a translator, not a private address itself
    [InlineData("2002:a00:1::1")]             // 6to4 of 10.0.0.1
    [InlineData("::a00:1")]                   // IPv4-compatible
    [InlineData("127.0.0.1")]                 // loopback: not a private network (handled as this machine)
    [InlineData("::1")]
    public void Other_addresses_are_not_private(string address) =>
        Assert.False(NetworkAddresses.IsPrivateNetwork(IPAddress.Parse(address)), address);

    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("10.0.0.1", true)]
    [InlineData("169.254.169.254", false)]
    [InlineData("8.8.8.8", false)]
    [InlineData("0.0.0.0", false)]
    public void The_handler_accepts_private_and_loopback_addresses_only(string address, bool accepted) =>
        Assert.Equal(accepted, NetworkAddresses.IsPrivateNetworkOrLoopback(IPAddress.Parse(address)));

    [Theory]
    // Allowed: an address literal in the private network, or a name (checked on every address it resolves to when connecting).
    [InlineData("http://10.0.0.5:11434", true, true, null)]
    [InlineData("http://172.20.1.2:8080/v1", true, true, null)]
    [InlineData("http://192.168.178.20:11434", true, true, null)]
    [InlineData("http://[fd00::5]:11434", true, true, null)]
    [InlineData("http://[::ffff:10.0.0.5]:11434", true, true, null)]
    [InlineData("http://llm.lan:11434", true, true, null)]
    // Not allowed: without the consents, or an address literal outside the private network.
    [InlineData("http://10.0.0.5:11434", false, false, ServiceMessages.ChatEndpointNotLocal)]
    [InlineData("http://10.0.0.5:11434", false, true, ServiceMessages.ChatEndpointNotLocal)]
    [InlineData("http://10.0.0.5:11434", true, false, ServiceMessages.ChatEndpointRemoteHttps)]
    [InlineData("http://llm.lan:11434", true, false, ServiceMessages.ChatEndpointRemoteHttps)]
    [InlineData("http://169.254.169.254/", true, true, "not private")]
    [InlineData("http://[fe80::1]:11434", true, true, "not private")]
    [InlineData("http://0.0.0.0:11434", true, true, "not private")]
    [InlineData("http://224.0.0.1:11434", true, true, "not private")]
    [InlineData("http://[ff02::1]:11434", true, true, "not private")]
    [InlineData("http://8.8.8.8:11434", true, true, "not private")]
    [InlineData("http://100.64.1.2:11434", true, true, "not private")]
    [InlineData("http://[::ffff:169.254.169.254]/", true, true, "not private")]
    [InlineData("http://[::ffff:8.8.8.8]:11434", true, true, "not private")]
    [InlineData("http://[2001:4860:4860::8888]:11434", true, true, "not private")]
    // Unchanged: loopback always, HTTPS to other machines with the remote consent.
    [InlineData("http://127.0.0.1:11434", false, false, null)]
    [InlineData("https://llm.example.org", true, false, null)]
    [InlineData("https://8.8.8.8", true, false, null)]
    public void The_endpoint_policy_allows_plain_http_only_to_the_private_network(string url, bool remote, bool privateHttp, string? expected)
    {
        var settings = new ChatSettings { AllowRemoteEndpoints = remote, AllowPrivateNetworkHttp = privateHttp };
        var problem = EndpointPolicy.Check(url, settings);
        if (expected is null) Assert.Null(problem);
        else if (expected == "not private")
            Assert.Equal(ServiceMessages.Format(ServiceMessages.ChatEndpointHttpNotPrivate, new Uri(url).Host), problem);
        else Assert.Equal(expected, problem);
    }

    [Fact]
    public void Plain_http_in_the_private_network_needs_remote_endpoints()
    {
        var endpoint = new EndpointSettings { Enabled = true, Endpoint = "http://10.0.0.5:11434" };
        var error = Assert.Throws<ValidationException>(() => new ChatSettings { AllowPrivateNetworkHttp = true, Ollama = endpoint }.Validate());
        Assert.Contains(nameof(ChatSettings.AllowPrivateNetworkHttp), error.Errors.Keys);
        new ChatSettings { AllowRemoteEndpoints = true, AllowPrivateNetworkHttp = true, Ollama = endpoint }.Validate();
        Assert.Throws<ValidationException>(() => new ChatSettings
            { AllowRemoteEndpoints = true, AllowPrivateNetworkHttp = true, Ollama = endpoint with { Endpoint = "http://169.254.169.254" } }.Validate());
        // Only plain HTTP to a host that is not loopback goes through the private-network client.
        Assert.True(EndpointPolicy.IsPrivateNetworkHttp(new Uri("http://llm.lan:11434")));
        Assert.False(EndpointPolicy.IsPrivateNetworkHttp(new Uri("http://127.0.0.1:11434")));
        Assert.False(EndpointPolicy.IsPrivateNetworkHttp(new Uri("http://localhost:11434")));
        Assert.False(EndpointPolicy.IsPrivateNetworkHttp(new Uri("https://llm.lan")));
    }

    /// <summary>A resolver that answers each lookup with the next answer (the last one repeats) and counts the lookups.</summary>
    private sealed class ScriptedDns(params string[][] answers)
    {
        private int calls;
        public int Calls => calls;

        public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken)
        {
            var index = Math.Min(Interlocked.Increment(ref calls) - 1, answers.Length - 1);
            return Task.FromResult(answers[index].Select(IPAddress.Parse).ToArray());
        }
    }

    private static HttpClient Client(ScriptedDns dns) =>
        new(NetworkAddresses.CreatePrivateNetworkHandler(TimeSpan.FromSeconds(5), dns.ResolveAsync)) { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>A request that closes its connection afterwards, so the next request connects (and resolves) again.</summary>
    private static HttpRequestMessage Get(string url) => new(HttpMethod.Get, url) { Headers = { ConnectionClose = true } };

    private static bool Refused(Exception ex) =>
        ex.ToString().Contains("not in a private network", StringComparison.Ordinal) || ex.ToString().Contains("resolves to no address", StringComparison.Ordinal);

    [Fact]
    public async Task The_connection_goes_to_the_checked_address_and_a_rebinding_to_a_public_address_is_refused()
    {
        await using var server = await LocalHttpServer.StartAsync(c => c.Response.WriteAsync("ok"));
        // "model-server.invalid" exists in no DNS: the request only arrives because the connection uses the checked address itself.
        var dns = new ScriptedDns(["127.0.0.1"], ["8.8.8.8"], ["169.254.169.254"]);
        using var client = Client(dns);
        var url = $"http://model-server.invalid:{server.Port}/v1/models";
        using (var first = await client.SendAsync(Get(url))) Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        // The next connection resolves again; the name now points to a public, then to the metadata address: nothing is connected.
        Assert.True(Refused(await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(Get(url)))));
        Assert.True(Refused(await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(Get(url)))));
        Assert.Equal(3, dns.Calls);
        Assert.Single(server.Requests);
    }

    [Theory]
    [InlineData("127.0.0.1", "8.8.8.8")]          // one public address among allowed ones refuses the whole name
    [InlineData("169.254.169.254")]
    [InlineData("fe80::1")]
    [InlineData("0.0.0.0")]
    [InlineData("224.0.0.1")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("100.64.0.1")]
    [InlineData]                                  // no address at all
    public async Task Names_that_resolve_outside_the_private_network_are_never_connected_to(params string[] answer)
    {
        await using var server = await LocalHttpServer.StartAsync(c => c.Response.WriteAsync("ok"));
        using var client = Client(new ScriptedDns(answer));
        var request = Get($"http://model-server.invalid:{server.Port}/v1/models");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "test-key");
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(request));
        Assert.True(Refused(error), error.ToString());
        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task Address_literals_are_checked_without_dns_and_redirects_are_not_followed()
    {
        var target = await LocalHttpServer.StartAsync(c => c.Response.WriteAsync("elsewhere"));
        await using var _ = target;
        await using var server = await LocalHttpServer.StartAsync(c =>
        {
            c.Response.StatusCode = StatusCodes.Status302Found;
            c.Response.Headers.Location = target.BaseUrl + "/v1/models";
            return Task.CompletedTask;
        });
        var dns = new ScriptedDns(["8.8.8.8"]);
        using var client = Client(dns);
        using var response = await client.SendAsync(Get(server.BaseUrl + "/v1/models"));
        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Empty(target.Requests);
        Assert.Equal(0, dns.Calls);
        Assert.True(Refused(await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(Get("http://169.254.169.254/latest/meta-data/")))));
    }

    /// <summary>Hands out the private-network client for its name and fails for every other client (the backend must not use them).</summary>
    private sealed class PrivateOnlyClients(ScriptedDns dns) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => name == EndpointChatBackend.PrivateNetworkHttpClientName
            ? new HttpClient(NetworkAddresses.CreatePrivateNetworkHandler(TimeSpan.FromSeconds(5), dns.ResolveAsync), disposeHandler: true)
            : throw new InvalidOperationException($"The client '{name}' must not be used for plain HTTP to another machine.");
    }

    private sealed class KeyStore(string key) : IChatSecretStore
    {
        public Task<string?> GetAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult<string?>(name == ChatSecrets.OpenAiApiKey ? key : null);
        public Task<bool> HasAsync(string name, CancellationToken cancellationToken = default) => Task.FromResult(name == ChatSecrets.OpenAiApiKey);
        public Task SetAsync(string name, string? value, string actor, string? actorId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private static ChatSettings PrivateHttp(int port) => new()
    {
        AllowRemoteEndpoints = true, AllowPrivateNetworkHttp = true,
        OpenAiCompatible = new EndpointSettings { Enabled = true, Endpoint = $"http://model-server.invalid:{port}" },
    };

    [Fact]
    public async Task The_api_key_goes_only_to_the_checked_private_server_and_never_after_a_redirect_or_a_rebinding()
    {
        var elsewhere = await LocalHttpServer.StartAsync(c => c.Response.WriteAsync("""{"data":[{"id":"stolen"}]}"""));
        await using var _ = elsewhere;
        var redirect = false;
        await using var server = await LocalHttpServer.StartAsync(c =>
        {
            if (redirect)
            {
                c.Response.StatusCode = StatusCodes.Status307TemporaryRedirect;
                c.Response.Headers.Location = elsewhere.BaseUrl + "/v1/models";
                return Task.CompletedTask;
            }
            c.Response.ContentType = "application/json";
            return c.Response.WriteAsync("""{"data":[{"id":"local-model"}]}""");
        });
        var dns = new ScriptedDns(["127.0.0.1"], ["127.0.0.1"], ["8.8.8.8"]);
        var backend = new OpenAiCompatibleChatBackend(new PrivateOnlyClients(dns), new KeyStore("test-key-private"), NullLogger<OpenAiCompatibleChatBackend>.Instance);
        var settings = PrivateHttp(server.Port);

        var listed = await backend.ListModelsAsync(settings, CancellationToken.None);
        Assert.Contains(listed, m => m.Ref == "openai:local-model" && m.Available && m.Remote);
        var first = Assert.Single(server.Requests);
        Assert.Equal("Bearer test-key-private", first.Headers["Authorization"]);

        // A redirect is not followed: the model is reported as not reachable, and the other server gets nothing (no key).
        redirect = true;
        listed = await backend.ListModelsAsync(settings with { OpenAiCompatible = settings.OpenAiCompatible with { Models = ["local-model"] } }, CancellationToken.None);
        Assert.All(listed, m => Assert.False(m.Available));
        Assert.Empty(elsewhere.Requests);

        // The name now resolves to a public address: refused before anything is sent.
        redirect = false;
        var before = server.Requests.Count;
        listed = await backend.ListModelsAsync(settings with { OpenAiCompatible = settings.OpenAiCompatible with { Models = ["local-model"] } }, CancellationToken.None);
        Assert.All(listed, m => Assert.False(m.Available));
        Assert.Equal(before, server.Requests.Count);

        // Without the consent the policy refuses before any connection.
        var refused = await backend.CheckAsync(ChatModelRef.Parse("openai:local-model"), settings with { AllowPrivateNetworkHttp = false }, CancellationToken.None);
        Assert.False(refused.Available);
        Assert.Equal(ServiceMessages.ChatEndpointRemoteHttps, refused.Message);
        Assert.Empty(elsewhere.Requests);
    }

    [Fact]
    public async Task Plain_http_in_the_private_network_needs_its_own_audited_consent_over_the_api()
    {
        var factory = fixture.Factory;
        using var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        var current = await factory.Services.GetRequiredService<IChatSettingsStore>().GetAsync();
        var remote = current with { OpenAiCompatible = new EndpointSettings { Enabled = true, Endpoint = "http://10.20.30.40:8080" } };
        try
        {
            // Without the remote consent first: refused (validation).
            var withoutRemote = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings",
                new { settings = remote with { AllowPrivateNetworkHttp = true }, privateNetworkHttpConsent = true }, ChatTestFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.BadRequest, withoutRemote.StatusCode);
            // Remote endpoints alone do not allow plain HTTP.
            var httpsOnly = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings",
                new { settings = remote with { AllowRemoteEndpoints = true }, remoteEndpointsConsent = true }, ChatTestFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.BadRequest, httpsOnly.StatusCode);
            // Plain HTTP without its own consent: refused.
            var withoutConsent = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings",
                new { settings = remote with { AllowRemoteEndpoints = true, AllowPrivateNetworkHttp = true }, remoteEndpointsConsent = true }, ChatTestFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.Conflict, withoutConsent.StatusCode);
            // The metadata address stays refused even with both consents.
            var metadata = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings",
                new
                {
                    settings = remote with
                    {
                        AllowRemoteEndpoints = true, AllowPrivateNetworkHttp = true,
                        OpenAiCompatible = new EndpointSettings { Enabled = true, Endpoint = "http://169.254.169.254" },
                    },
                    remoteEndpointsConsent = true, privateNetworkHttpConsent = true,
                }, ChatTestFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.BadRequest, metadata.StatusCode);

            var consented = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings",
                new { settings = remote with { AllowRemoteEndpoints = true, AllowPrivateNetworkHttp = true }, remoteEndpointsConsent = true, privateNetworkHttpConsent = true },
                ChatTestFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.OK, consented.StatusCode);
            var saved = await consented.Content.ReadFromJsonAsync<ChatSettings>(ChatTestFactory.JsonOptions);
            Assert.True(saved!.AllowPrivateNetworkHttp);
            Assert.Equal("admin", saved.PrivateNetworkHttpConsentBy);
            Assert.NotNull(saved.PrivateNetworkHttpConsentAt);
            using (var scope = factory.Services.CreateScope())
            {
                var audit = scope.ServiceProvider.GetRequiredService<Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents;
                Assert.True(await audit.AnyAsync(a => a.Action == "chat.private-network-http-consented"));
                Assert.True(await audit.AnyAsync(a => a.Action == "chat.settings-changed" && a.Details!.Contains("allowPrivateNetworkHttp: false -> true")));
            }

            // Switching it off clears the consent (audited as a change); switching it on again needs the consent again.
            var off = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings", new { settings = saved with { AllowPrivateNetworkHttp = false } }, ChatTestFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.BadRequest, off.StatusCode); // the http:// endpoint is no longer allowed
            off = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings",
                new { settings = saved with { AllowPrivateNetworkHttp = false, OpenAiCompatible = saved.OpenAiCompatible with { Enabled = false } } }, ChatTestFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.OK, off.StatusCode);
            var cleared = await off.Content.ReadFromJsonAsync<ChatSettings>(ChatTestFactory.JsonOptions);
            Assert.Null(cleared!.PrivateNetworkHttpConsentBy);
            var again = await admin.PutAsJsonAsync("/api/v1/admin/chat/settings", new { settings = cleared with { AllowPrivateNetworkHttp = true } }, ChatTestFactory.JsonOptions);
            Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        }
        finally
        {
            await factory.ConfigureChatAsync();
        }
    }
}
