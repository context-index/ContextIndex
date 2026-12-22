// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ContextIndex.TestIdentityProvider;

/// <summary>A user of the simulated identity provider.</summary>
public sealed record TestIdpUser(string UserName, string Password, string Subject, string Name, string Email, IReadOnlyList<string> Groups)
{
    /// <summary>When false, groups are only returned by the userinfo endpoint (as some providers do).</summary>
    public bool GroupsInIdToken { get; init; } = true;
    /// <summary>Issue an ID token with a wrong nonce (negative test).</summary>
    public bool TamperNonce { get; init; }
}

public sealed class TestIdpOptions
{
    public string ClientId { get; set; } = "contextindex";
    /// <summary>Test-only secret; never use this provider or its defaults outside tests and local trials.</summary>
    public string ClientSecret { get; set; } = "test-only-secret";
    public List<string> RedirectUris { get; set; } = ["http://127.0.0.1:5184/signin-oidc"];
    public string GroupsClaim { get; set; } = "groups";
    public List<TestIdpUser> Users { get; set; } =
    [
        new("alice", "alice", "sub-alice", "Alice Admin", "alice@example.test", ["contextindex-admins"]),
        new("bob", "bob", "sub-bob", "Bob Builder", "bob@example.test", ["team-alpha"]),
        new("carol", "carol", "sub-carol", "Carol Reader", "carol@example.test", []),
        new("dave", "dave", "sub-dave", "Dave Userinfo", "dave@example.test", ["team-alpha"]) { GroupsInIdToken = false },
        new("mallory", "mallory", "sub-mallory", "Mallory Nonce", "mallory@example.test", []) { TamperNonce = true },
    ];
}

/// <summary>
/// Minimal, deliberately strict OpenID Connect provider for tests: discovery, JWKS, authorization endpoint with a login
/// form (and a cancel button that returns <c>error=access_denied</c>), authorization code + PKCE (S256 only), client
/// secret authentication, RS256 ID tokens with nonce, userinfo with group claims, query and form_post response modes.
/// State is kept in memory. This simulates a company IdP; it is not a substitute for testing against the real one.
/// </summary>
public sealed class TestIdentityProvider : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, PendingAuthorization> pending = new();
    private readonly ConcurrentDictionary<string, IssuedCode> codes = new();
    private readonly ConcurrentDictionary<string, TestIdpUser> accessTokens = new();
    private readonly RsaSecurityKey key;
    private readonly WebApplication app;

    private TestIdentityProvider(TestIdpOptions options, string url)
    {
        Options = options;
        var rsa = RSA.Create(2048);
        key = new RsaSecurityKey(rsa) { KeyId = "test-idp-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4)) };
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(url);
        builder.Logging.SetMinimumLevel(LogLevel.Warning);
        builder.Services.AddRouting();
        app = builder.Build();
        Map(app);
    }

    public TestIdpOptions Options { get; }

    /// <summary>Base URL (issuer) of the running provider, e.g. http://127.0.0.1:53123.</summary>
    public string Issuer { get; private set; } = "";

    public static async Task<TestIdentityProvider> StartAsync(TestIdpOptions options, string url = "http://127.0.0.1:0")
    {
        var idp = new TestIdentityProvider(options, url);
        await idp.app.StartAsync();
        var address = idp.app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        idp.Issuer = address.Replace("://[::]", "://127.0.0.1", StringComparison.Ordinal).Replace("://localhost", "://127.0.0.1", StringComparison.Ordinal).TrimEnd('/');
        return idp;
    }

    public Task WaitForShutdownAsync() => app.WaitForShutdownAsync();

    public async ValueTask DisposeAsync()
    {
        await app.StopAsync();
        await app.DisposeAsync();
    }

    private void Map(WebApplication web)
    {
        web.MapGet("/.well-known/openid-configuration", () => Results.Json(new Dictionary<string, object>
        {
            ["issuer"] = Issuer,
            ["authorization_endpoint"] = Issuer + "/authorize",
            ["token_endpoint"] = Issuer + "/token",
            ["userinfo_endpoint"] = Issuer + "/userinfo",
            ["jwks_uri"] = Issuer + "/jwks",
            ["response_types_supported"] = new[] { "code" },
            ["response_modes_supported"] = new[] { "query", "form_post" },
            ["grant_types_supported"] = new[] { "authorization_code" },
            ["subject_types_supported"] = new[] { "public" },
            ["id_token_signing_alg_values_supported"] = new[] { "RS256" },
            ["code_challenge_methods_supported"] = new[] { "S256" },
            ["token_endpoint_auth_methods_supported"] = new[] { "client_secret_post", "client_secret_basic" },
            ["scopes_supported"] = new[] { "openid", "profile", "email", Options.GroupsClaim },
            ["claims_supported"] = new[] { "sub", "name", "preferred_username", "email", Options.GroupsClaim },
            ["authorization_response_iss_parameter_supported"] = true,
        }));

        web.MapGet("/jwks", () =>
        {
            var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(key.Rsa.ExportParameters(false)) { KeyId = key.KeyId });
            return Results.Json(new { keys = new[] { new { kty = jwk.Kty, use = "sig", alg = "RS256", kid = jwk.Kid, n = jwk.N, e = jwk.E } } });
        });

        web.MapGet("/authorize", (HttpContext http) =>
        {
            var q = http.Request.Query;
            var redirectUri = q["redirect_uri"].ToString();
            // Never redirect to an unregistered URI.
            if (q["client_id"] != Options.ClientId || !Options.RedirectUris.Contains(redirectUri, StringComparer.Ordinal))
                return Results.Text("Unknown client or unregistered redirect_uri.", statusCode: 400);
            var responseMode = q["response_mode"].ToString() is { Length: > 0 } mode ? mode : "query";
            var state = q["state"].ToString();
            if (q["response_type"] != "code") return Respond(redirectUri, responseMode, new() { ["error"] = "unsupported_response_type", ["state"] = state });
            if (!q["scope"].ToString().Split(' ').Contains("openid"))
                return Respond(redirectUri, responseMode, new() { ["error"] = "invalid_scope", ["state"] = state });
            if (q["code_challenge"].ToString().Length < 43 || q["code_challenge_method"] != "S256")
                return Respond(redirectUri, responseMode, new() { ["error"] = "invalid_request", ["error_description"] = "PKCE (S256) is required.", ["state"] = state });
            var id = Random();
            pending[id] = new PendingAuthorization(redirectUri, responseMode, state, q["nonce"].ToString(), q["code_challenge"].ToString(), q["scope"].ToString());
            return SignInForm(id, null);
        });

        web.MapPost("/login", async (HttpContext http) =>
        {
            var form = await http.Request.ReadFormAsync();
            if (!pending.TryRemove(form["request_id"].ToString(), out var request)) return Results.Text("Unknown or expired request.", statusCode: 400);
            if (form["action"] == "cancel")
                return Respond(request.RedirectUri, request.ResponseMode, new() { ["error"] = "access_denied", ["error_description"] = "The user cancelled.", ["state"] = request.State });
            var user = Options.Users.FirstOrDefault(u => u.UserName == form["username"] && u.Password == form["password"]);
            if (user is null)
            {
                var retry = Random();
                pending[retry] = request;
                return SignInForm(retry, "Invalid user name or password.");
            }
            var code = Random();
            codes[code] = new IssuedCode(request, user, DateTimeOffset.UtcNow.AddMinutes(2));
            return Respond(request.RedirectUri, request.ResponseMode, new() { ["code"] = code, ["state"] = request.State, ["iss"] = Issuer });
        });

        web.MapPost("/token", async (HttpContext http) =>
        {
            var form = await http.Request.ReadFormAsync();
            var (clientId, secret) = ClientCredentials(http, form);
            if (clientId != Options.ClientId || secret != Options.ClientSecret) return Error("invalid_client", 401);
            if (form["grant_type"] != "authorization_code") return Error("unsupported_grant_type");
            if (!codes.TryRemove(form["code"].ToString(), out var issued) || issued.ExpiresAt < DateTimeOffset.UtcNow) return Error("invalid_grant");
            if (form["redirect_uri"] != issued.Request.RedirectUri) return Error("invalid_grant");
            var verifier = form["code_verifier"].ToString();
            var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            if (verifier.Length < 43 || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(challenge), Encoding.ASCII.GetBytes(issued.Request.CodeChallenge)))
                return Error("invalid_grant");

            var user = issued.User;
            var now = DateTime.UtcNow;
            var claims = new Dictionary<string, object>
            {
                ["sub"] = user.Subject, ["name"] = user.Name, ["preferred_username"] = user.UserName, ["email"] = user.Email,
                ["auth_time"] = new DateTimeOffset(now).ToUnixTimeSeconds(),
            };
            if (issued.Request.Nonce.Length > 0) claims["nonce"] = user.TamperNonce ? "tampered-" + Random() : issued.Request.Nonce;
            if (user.GroupsInIdToken && user.Groups.Count > 0) claims[Options.GroupsClaim] = user.Groups.ToArray();
            var idToken = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = Issuer, Audience = Options.ClientId, IssuedAt = now, NotBefore = now, Expires = now.AddMinutes(5), Claims = claims,
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
            });
            var accessToken = Random();
            accessTokens[accessToken] = user;
            return Results.Json(new Dictionary<string, object>
            {
                ["access_token"] = accessToken, ["token_type"] = "Bearer", ["expires_in"] = 300, ["id_token"] = idToken, ["scope"] = issued.Request.Scope,
            });
        });

        web.MapMethods("/userinfo", [HttpMethods.Get, HttpMethods.Post], (HttpContext http) =>
        {
            var header = http.Request.Headers.Authorization.ToString();
            if (!header.StartsWith("Bearer ", StringComparison.Ordinal) || !accessTokens.TryGetValue(header["Bearer ".Length..], out var user))
            {
                http.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
                return Results.StatusCode(401);
            }
            return Results.Json(new Dictionary<string, object>
            {
                ["sub"] = user.Subject, ["name"] = user.Name, ["preferred_username"] = user.UserName, ["email"] = user.Email,
                [Options.GroupsClaim] = user.Groups.ToArray(),
            });
        });
    }

    private static (string? ClientId, string? Secret) ClientCredentials(HttpContext http, IFormCollection form)
    {
        var header = http.Request.Headers.Authorization.ToString();
        if (header.StartsWith("Basic ", StringComparison.Ordinal))
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(header["Basic ".Length..])).Split(':', 2);
            return (Uri.UnescapeDataString(decoded[0]), decoded.Length > 1 ? Uri.UnescapeDataString(decoded[1]) : null);
        }
        return (form["client_id"], form["client_secret"]);
    }

    private static IResult Error(string error, int status = 400) => Results.Json(new { error }, statusCode: status);

    /// <summary>Authorization response in query or form_post mode.</summary>
    private static IResult Respond(string redirectUri, string responseMode, Dictionary<string, string?> parameters)
    {
        var values = parameters.Where(p => !string.IsNullOrEmpty(p.Value)).ToList();
        if (responseMode == "form_post")
        {
            var html = new StringBuilder("<!doctype html><html><body onload=\"document.forms[0].submit()\"><form method=\"post\" action=\"")
                .Append(WebUtility.HtmlEncode(redirectUri)).Append("\">");
            foreach (var (name, value) in values)
                html.Append("<input type=\"hidden\" name=\"").Append(WebUtility.HtmlEncode(name)).Append("\" value=\"").Append(WebUtility.HtmlEncode(value)).Append("\" />");
            html.Append("<noscript><button type=\"submit\">Continue</button></noscript></form></body></html>");
            return Results.Content(html.ToString(), "text/html; charset=utf-8");
        }
        var separator = redirectUri.Contains('?', StringComparison.Ordinal) ? "&" : "?";
        return Results.Redirect(redirectUri + separator + string.Join("&", values.Select(p => p.Key + "=" + Uri.EscapeDataString(p.Value!))));
    }

    /// <summary>
    /// The sign-in form of a pending authorization request. It only shows the form: the user name and password are checked by <c>/login</c>
    /// against the request it stored, so the request checks before it (response type, scope, PKCE, the cancel button) guard nothing secret.
    /// </summary>
    private static IResult SignInForm(string requestId, string? error) => Results.Content(
        "<!doctype html><html><head><title>Test identity provider</title></head><body>" +
        "<h1>Test identity provider (simulated company sign-in)</h1>" +
        (error is null ? "" : "<p role=\"alert\">" + WebUtility.HtmlEncode(error) + "</p>") +
        "<form method=\"post\" action=\"/login\">" +
        "<input type=\"hidden\" name=\"request_id\" value=\"" + requestId + "\" />" +
        "<label>User <input name=\"username\" autocomplete=\"username\" /></label> " +
        "<label>Password <input name=\"password\" type=\"password\" /></label> " +
        "<button type=\"submit\" name=\"action\" value=\"login\">Sign in</button> " +
        "<button type=\"submit\" name=\"action\" value=\"cancel\">Cancel</button></form></body></html>",
        "text/html; charset=utf-8");

    private static string Random() => Base64Url(RandomNumberGenerator.GetBytes(24));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private sealed record PendingAuthorization(string RedirectUri, string ResponseMode, string State, string Nonce, string CodeChallenge, string Scope);

    private sealed record IssuedCode(PendingAuthorization Request, TestIdpUser User, DateTimeOffset ExpiresAt);
}
