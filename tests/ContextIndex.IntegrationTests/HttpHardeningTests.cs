// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Response hardening of the web host in local mode: security headers and CSP on every response, no caching of API/MCP/OAuth
/// responses, cookie flags, CSRF protection of cookie-authenticated API mutations and host filtering.
/// </summary>
public sealed class HttpHardeningTests : IClassFixture<HttpHardeningTests.Fixture>
{
    private readonly Fixture fixture;

    public HttpHardeningTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string ReaderName { get; } = "hardening-reader";

        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateUserAsync(ReaderName, Roles.Reader);
        }
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(",", values)
        : response.Content.Headers.TryGetValues(name, out var content) ? string.Join(",", content) : "";

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        var csp = Header(response, "Content-Security-Policy");
        foreach (var directive in new[] { "default-src 'self'", "frame-ancestors 'none'", "object-src 'none'", "base-uri 'self'", "form-action 'self'" })
            Assert.Contains(directive, csp, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-eval", csp, StringComparison.Ordinal);
        // Scripts: this origin and the response's nonce only; connections: this origin and its own WebSocket (no ws:/wss: wildcard).
        var scripts = csp.Split(';').Select(d => d.Trim()).Single(d => d.StartsWith("script-src ", StringComparison.Ordinal));
        Assert.DoesNotContain("unsafe-inline", scripts, StringComparison.Ordinal);
        Assert.Matches("^script-src 'self' 'nonce-[0-9a-f]{32}'$", scripts);
        // Style elements: this origin and the same nonce only, never 'unsafe-inline' and no hashes (the reconnection dialog is the
        // application's own, so Blazor inserts no style sheet). Style attributes stay allowed (dynamic widths and positions); style-src
        // is only the fallback of browsers without the two.
        var directives = csp.Split(';').Select(d => d.Trim()).ToList();
        var nonce = scripts["script-src 'self' 'nonce-".Length..^1];
        Assert.Equal($"style-src-elem 'self' 'nonce-{nonce}'", directives.Single(d => d.StartsWith("style-src-elem ", StringComparison.Ordinal)));
        Assert.Equal("style-src-attr 'unsafe-inline'", directives.Single(d => d.StartsWith("style-src-attr ", StringComparison.Ordinal)));
        Assert.Equal("style-src 'self' 'unsafe-inline'", directives.Single(d => d.StartsWith("style-src ", StringComparison.Ordinal)));
        var connect = csp.Split(';').Select(d => d.Trim()).Single(d => d.StartsWith("connect-src ", StringComparison.Ordinal));
        Assert.DoesNotContain(" ws: ", connect + " ", StringComparison.Ordinal);
        Assert.DoesNotContain(" wss: ", connect + " ", StringComparison.Ordinal);
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("no-referrer", Header(response, "Referrer-Policy"));
        Assert.Contains("camera=()", Header(response, "Permissions-Policy"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/account/login", HttpStatusCode.OK)]
    [InlineData("/api/v1/health", HttpStatusCode.OK)]
    [InlineData("/api/v1/projects", HttpStatusCode.Unauthorized)]
    [InlineData("/does-not-exist", HttpStatusCode.NotFound)]
    [InlineData("/.well-known/oauth-authorization-server", HttpStatusCode.OK)]
    public async Task Every_response_carries_the_security_headers(string path, HttpStatusCode expected)
    {
        var response = await fixture.CreateClientFrom("127.0.0.1").GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
        AssertSecurityHeaders(response);
        if (path == "/api/v1/health")
        {
            var health = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("ok", health.GetProperty("status").GetString());
            Assert.Empty(health.GetProperty("embeddingDevices").EnumerateArray());
        }
        // HSTS is only sent in central mode (local mode may legitimately run over plain HTTP on loopback).
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Theory]
    [InlineData("/api/v1/health")]
    [InlineData("/api/v1/projects")]
    [InlineData("/mcp")]
    [InlineData("/connect/token")]
    public async Task Api_mcp_and_oauth_responses_are_not_cached(string path)
    {
        var client = fixture.CreateClientFrom("127.0.0.1");
        var response = path == "/connect/token"
            ? await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string> { ["grant_type"] = "authorization_code" }))
            : await client.GetAsync(path);
        Assert.Contains("no-store", Header(response, "Cache-Control"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Inline_scripts_and_style_elements_of_the_application_carry_the_nonce_of_their_response()
    {
        var client = await fixture.LoginAsync(fixture.ReaderName, WebTestFactory.UserPassword);
        foreach (var path in new[] { "/", "/api/docs/" })
        {
            var first = await client.GetAsync(path);
            // The API reference answers /api/docs with a redirect to its canonical address.
            if (first.StatusCode == HttpStatusCode.Redirect) first = await client.GetAsync(first.Headers.Location!.OriginalString);
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            var nonce = System.Text.RegularExpressions.Regex.Match(Header(first, "Content-Security-Policy"), "'nonce-([^']+)'").Groups[1].Value;
            Assert.NotEmpty(nonce);
            var html = await first.Content.ReadAsStringAsync();
            var inline = System.Text.RegularExpressions.Regex.Matches(html, "<script(?![^>]*\\ssrc=)[^>]*>").Select(m => m.Value).ToList();
            Assert.NotEmpty(inline);
            Assert.All(inline, tag => Assert.Contains($"nonce=\"{nonce}\"", tag, StringComparison.Ordinal));
            var styles = System.Text.RegularExpressions.Regex.Matches(html, @"<style\b[^>]*>").Select(m => m.Value).ToList();
            Assert.All(styles, tag => Assert.Contains($"nonce=\"{nonce}\"", tag, StringComparison.Ordinal));
            if (path == "/api/docs/")
            {
                // Scalar reads the nonce for the style elements it creates from this meta element (and js/api-docs-csp.js for the rest).
                Assert.Contains($"<meta property=\"csp-nonce\" content=\"{nonce}\" />", html, StringComparison.Ordinal);
                Assert.True(html.IndexOf("/js/api-docs-csp.js", StringComparison.Ordinal) is var helper and > 0
                            && helper < html.IndexOf("scalar.js", StringComparison.Ordinal), "js/api-docs-csp.js must load before Scalar");
                // The layout corrections (markdown tables, right-to-left) are a style sheet of this origin: no inline style needed.
                Assert.Contains("<link rel=\"stylesheet\" href=\"/css/api-docs.css\" />", html, StringComparison.Ordinal);
                var css = await client.GetAsync("/css/api-docs.css");
                Assert.Equal(HttpStatusCode.OK, css.StatusCode);
                Assert.Equal("text/css", css.Content.Headers.ContentType?.MediaType);
            }
            // A fresh nonce for every response.
            Assert.DoesNotContain(nonce, Header(await client.GetAsync(first.RequestMessage!.RequestUri!.PathAndQuery), "Content-Security-Policy"), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task The_html_report_is_served_in_a_sandbox()
    {
        var client = await fixture.LoginAsync(fixture.ReaderName, WebTestFactory.UserPassword);
        var response = await client.GetAsync("/api/v1/reports/summary.html");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var csp = Header(response, "Content-Security-Policy");
        Assert.Contains("sandbox", csp, StringComparison.Ordinal);
        Assert.Contains("default-src 'none'", csp, StringComparison.Ordinal);
        Assert.DoesNotContain("script-src", csp, StringComparison.Ordinal);
        // Its one style sheet is allowed by hash (of the text as a browser parses it: LF line endings), nothing else inline.
        Assert.DoesNotContain("unsafe-inline", csp, StringComparison.Ordinal);
        var html = await response.Content.ReadAsStringAsync();
        var sheets = System.Text.RegularExpressions.Regex.Matches(html, "<style>(.*?)</style>", System.Text.RegularExpressions.RegexOptions.Singleline);
        var sheet = Assert.Single(sheets).Groups[1].Value;
        Assert.DoesNotContain('\r', sheet);
        Assert.Contains($"style-src {ContextIndex.Core.Security.ContentSecurityPolicyHash.Sha256(sheet)};", csp, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Session_cookie_is_http_only_same_site_lax_and_not_persistent()
    {
        var client = fixture.CreateClientFrom("127.0.0.1");
        var response = await WebTestFactory.PostLoginAsync(client, fixture.ReaderName, WebTestFactory.UserPassword);
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("ContextIndex.Auth=", StringComparison.Ordinal)).ToLowerInvariant();
        Assert.Contains("httponly", cookie, StringComparison.Ordinal);
        Assert.Contains("samesite=lax", cookie, StringComparison.Ordinal);
        Assert.Contains("path=/", cookie, StringComparison.Ordinal);
        // Not persistent: the browser drops it at the end of the session (the ticket itself expires after 8 h, sliding).
        Assert.DoesNotContain("expires=", cookie, StringComparison.Ordinal);
        Assert.DoesNotContain("max-age", cookie, StringComparison.Ordinal);
        // Local mode over plain HTTP on loopback: not "secure" (central mode always sets it, see CentralModeHardeningTests).
        Assert.DoesNotContain("secure", cookie, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Cookie_authenticated_mutations_need_the_csrf_header_on_every_method_and_endpoint_group()
    {
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        admin.DefaultRequestHeaders.Remove("X-Requested-With");
        var keyId = await CreateOwnKeyAsync(admin);

        var attempts = new Func<HttpClient, Task<HttpResponseMessage>>[]
        {
            c => c.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "csrf" }),
            c => c.DeleteAsync($"/api/v1/account/api-keys/{keyId}"),
            c => c.PutAsJsonAsync("/api/v1/admin/settings", new { }),
            c => c.PostAsJsonAsync("/api/v1/manage/projects", new { id = "csrf", name = "csrf" }),
            c => c.PostAsync("/api/v1/manage/projects/csrf/index", null),
            c => c.PostAsJsonAsync("/api/v1/admin/oauth-clients", new { clientId = "csrf", displayName = "csrf", redirectUris = new[] { "http://127.0.0.1/cb" } }),
        };
        foreach (var attempt in attempts)
        {
            var missing = await attempt(admin);
            Assert.Equal(HttpStatusCode.Forbidden, missing.StatusCode);
            Assert.Contains("CSRF", await missing.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        // A different value (e.g. the jQuery convention) is not accepted either.
        admin.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        Assert.Equal(HttpStatusCode.Forbidden, (await attempts[1](admin)).StatusCode);

        // Nothing was changed by the rejected requests.
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        Assert.Null((await db.ApiKeys.SingleAsync(k => k.Id == keyId)).RevokedAt);
        Assert.False(await db.ApiKeys.AnyAsync(k => k.Name == "csrf"));
        // Reads need no header.
        admin.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/account/api-keys")).StatusCode);
    }

    private static async Task<Guid> CreateOwnKeyAsync(HttpClient client)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/account/api-keys") { Content = JsonContent.Create(new { name = "csrf-target" }) };
        request.Headers.Add("X-Requested-With", "ContextIndex");
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Theory]
    [InlineData("/api/v1/search?q=x&")]
    [InlineData("/api/v1/entities?name=x&")]
    [InlineData("/api/v1/entities/details?key=table:x&")]
    [InlineData("/api/v1/tables/x?")]
    [InlineData("/api/v1/graph/trace?key=table:x&")]
    [InlineData("/api/v1/graph/impact?key=table:x&")]
    [InlineData("/api/v1/graph/mermaid?key=table:x&")]
    public async Task Repeated_query_parameters_are_capped_on_every_knowledge_endpoint(string path)
    {
        var client = fixture.CreateKeyClient(await fixture.CreateKeyAsync(await fixture.EnsureAdminAsync()));
        var response = await client.GetAsync(path + string.Join("&", Enumerable.Range(0, 51).Select(i => "project=p" + i)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("At most 50 values", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Local_mode_ignores_forwarding_headers()
    {
        var name = "nobody-" + Guid.NewGuid().ToString("N")[..8];
        var client = fixture.CreateClientFrom("10.0.0.5");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", "198.51.100.7");
        await WebTestFactory.PostLoginAsync(client, name, "whatever-password");
        using var scope = fixture.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.SingleAsync(a => a.Actor == name);
        Assert.Equal("10.0.0.5", audit.IpAddress);
    }
}

/// <summary>
/// Central mode: Secure cookies, HSTS (outside development), any host name, and forwarded headers only from trusted proxies
/// or networks (CIDR).
/// </summary>
public sealed class CentralModeHardeningTests : IClassFixture<CentralModeHardeningTests.Fixture>
{
    private readonly Fixture fixture;

    public CentralModeHardeningTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        protected override string EnvironmentName => "Production";

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:DeploymentMode"] = "Central",
            ["ContextIndex:TrustedProxies:0"] = "10.0.0.5",
            ["ContextIndex:TrustedNetworks:0"] = "172.16.0.0/12",
            ["ContextIndex:PublicBaseUrl"] = "https://contextindex.example.org",
        };

        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateUserAsync("central-reader", Roles.Reader);
        }
    }

    [Fact]
    public async Task Hsts_and_secure_cookies_over_https()
    {
        var client = fixture.CreateClientFrom("192.0.2.40", "contextindex.example.org", "https://contextindex.example.org");
        var page = await client.GetAsync("/account/login");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("max-age=", string.Join(",", page.Headers.GetValues("Strict-Transport-Security")), StringComparison.Ordinal);

        var login = await WebTestFactory.PostLoginAsync(client, "central-reader", WebTestFactory.UserPassword);
        Assert.Equal("/", login.Headers.Location?.OriginalString);
        var cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("ContextIndex.Auth=", StringComparison.Ordinal)).ToLowerInvariant();
        Assert.Contains("secure", cookie, StringComparison.Ordinal);
        Assert.Contains("httponly", cookie, StringComparison.Ordinal);
        Assert.Contains("samesite=lax", cookie, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Any_host_name_is_accepted_in_central_mode()
    {
        var client = fixture.CreateClientFrom("192.0.2.40", "intranet-alias.example.org", "https://intranet-alias.example.org");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/health")).StatusCode);
    }

    [Theory]
    [InlineData("10.0.0.5", "198.51.100.7", "198.51.100.7")]     // trusted proxy (address)
    [InlineData("172.20.1.1", "198.51.100.8", "198.51.100.8")]   // trusted network (CIDR)
    [InlineData("10.9.9.9", "198.51.100.9", "10.9.9.9")]         // untrusted sender: header ignored
    public async Task Forwarded_client_addresses_are_used_only_from_trusted_proxies(string proxy, string forwardedFor, string expected)
    {
        var name = "nobody-" + Guid.NewGuid().ToString("N")[..8];
        var client = fixture.CreateClientFrom(proxy, "contextindex.example.org", "https://contextindex.example.org");
        client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
        await WebTestFactory.PostLoginAsync(client, name, "whatever-password");
        using var scope = fixture.Services.CreateScope();
        var audit = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.SingleAsync(a => a.Actor == name);
        Assert.Equal(expected, audit.IpAddress);
    }
}

/// <summary>Local mode with an explicit <c>AllowedHosts</c> list: only those names are accepted.</summary>
public sealed class ExplicitAllowedHostsTests
{
    private sealed class Factory : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["AllowedHosts"] = "contextindex.lan" };
    }

    [Fact]
    public async Task Configured_host_names_replace_the_loopback_default()
    {
        await using var factory = new Factory();
        await factory.EnsureAdminAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Host = "contextindex.lan";
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/health")).StatusCode);
        client.DefaultRequestHeaders.Host = "rebind.attacker.example";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/health")).StatusCode);
    }
}
