// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.IntegrationTests.PostgreSql;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static ContextIndex.IntegrationTests.OAuth.OAuthClient;

namespace ContextIndex.IntegrationTests.OAuth;

/// <summary>The OAuth test host with every log entry captured at trace/debug level.</summary>
public sealed class SecretLoggingFactory : OAuthWebFactory
{
    public LogCapture Logs { get; } = new();

    protected override void ConfigureSettings(IWebHostBuilder builder)
    {
        builder.UseSetting("Logging:LogLevel:Default", "Trace");
        builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Trace");
        builder.UseSetting("Logging:LogLevel:OpenIddict", "Trace");
        builder.UseSetting("Logging:LogLevel:ModelContextProtocol", "Trace");
        builder.UseSetting("Logging:LogLevel:Microsoft.EntityFrameworkCore", "Debug");
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
    }
}

/// <summary>
/// Passwords, API keys, OAuth authorization codes, PKCE verifiers, access and refresh tokens never appear in the
/// application log — not even at trace level — while the requests that carried them are logged.
/// </summary>
public sealed class SecretLoggingTests(SecretLoggingFactory factory) : IClassFixture<SecretLoggingFactory>
{
    [Fact]
    public async Task Credentials_and_tokens_never_reach_the_log()
    {
        var secrets = new List<string> { OAuthWebFactory.AdminPassword, OAuthWebFactory.UserPassword };

        // Sign-in (and a failed sign-in with a password-like value).
        var browser = factory.NewBrowser();
        const string wrongPassword = "Wrong-password-that-is-secret-7";
        secrets.Add(wrongPassword);
        var page = await browser.GetStringAsync("/account/login");
        await browser.PostFormAsync("/account/login", new()
        {
            ["__RequestVerificationToken"] = Browser.AntiforgeryToken(page), ["userName"] = "reader", ["password"] = wrongPassword, ["returnUrl"] = "/",
        });
        await browser.SignInAsync("reader", OAuthWebFactory.UserPassword);

        // API key: created over the API, used on REST and MCP; an invalid key is presented too.
        var created = await browser.SendJsonAsync(HttpMethod.Post, "/api/v1/account/api-keys", new { name = "log-test" });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var apiKey = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("secret").GetString()!;
        secrets.Add(apiKey);
        secrets.Add(apiKey[12..]);
        var keyClient = factory.CreateDefaultClient(new Uri("http://localhost"));
        keyClient.DefaultRequestHeaders.Add("X-Api-Key", apiKey);
        Assert.Equal(HttpStatusCode.OK, (await keyClient.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CallToolAsync(keyClient, "search_knowledge", new { query = "invoice" })).Status);
        const string invalidKey = "cix_invalid-but-secret-looking-key-000000000000000";
        secrets.Add(invalidKey);
        var invalid = factory.CreateDefaultClient(new Uri("http://localhost"));
        invalid.DefaultRequestHeaders.Add("X-Api-Key", invalidKey);
        Assert.Equal(HttpStatusCode.Unauthorized, (await invalid.GetAsync("/api/v1/projects")).StatusCode);

        // OAuth: authorization code with PKCE, token use on MCP and REST, refresh, revocation, a replayed code.
        var flow = factory.NewBrowser();
        await flow.SignInAsync("flow", OAuthWebFactory.UserPassword);
        var (verifier, challenge) = NewPkce();
        var code = Query(await AuthorizeAsync(flow, AuthorizeUrl(challenge)))["code"];
        var (status, tokens) = await RedeemAsync(flow, code, verifier);
        Assert.Equal(HttpStatusCode.OK, status);
        var access = tokens.GetProperty("access_token").GetString()!;
        var refresh = tokens.GetProperty("refresh_token").GetString()!;
        secrets.AddRange([code, verifier, access, refresh]);
        Assert.Equal(HttpStatusCode.OK, (await CallToolAsync(Bearer(factory, access), "search_knowledge", new { query = "invoice" })).Status);
        Assert.Equal(HttpStatusCode.OK, (await Bearer(factory, access).GetAsync("/api/v1/projects")).StatusCode);
        var (refreshed, renewed) = await TokenAsync(flow, new()
        {
            ["grant_type"] = "refresh_token", ["refresh_token"] = refresh, ["client_id"] = OAuthWebFactory.ClientId,
        });
        Assert.Equal(HttpStatusCode.OK, refreshed);
        var renewedRefresh = renewed.GetProperty("refresh_token").GetString()!;
        secrets.AddRange([renewed.GetProperty("access_token").GetString()!, renewedRefresh]);
        await flow.PostFormAsync("/connect/revoke", new() { ["token"] = renewedRefresh, ["client_id"] = OAuthWebFactory.ClientId });
        // The rotated (now invalid) refresh token and the used authorization code are presented again.
        await TokenAsync(flow, new() { ["grant_type"] = "refresh_token", ["refresh_token"] = refresh, ["client_id"] = OAuthWebFactory.ClientId });
        Assert.NotEqual(HttpStatusCode.OK, (await RedeemAsync(flow, code, verifier)).Status);

        var log = factory.Logs.AllText;
        Assert.Contains("AUDIT oauth.token-issued", log, StringComparison.Ordinal); // the log is not empty: the requests were logged
        Assert.Contains("/connect/token", log, StringComparison.Ordinal);
        var leaks = secrets.Select((s, i) => (s, i)).Where(s => s.s.Length >= 12)
            .SelectMany(s => factory.Logs.Entries.Where(e => e.Contains(s.s, StringComparison.Ordinal))
                .Select(e => $"#{s.i}: {e.Replace(s.s, "<SECRET>", StringComparison.Ordinal)}"))
            .ToList();
        Assert.True(leaks.Count == 0, "Secrets were written to the log:\n" + string.Join("\n", leaks));

        // The log store on disk (application and security log) holds none of them either.
        var store = factory.Services.GetRequiredService<ContextIndex.Infrastructure.Logging.LogStore>();
        await store.FlushAsync();
        var stored = string.Join("\n", Directory.EnumerateFiles(store.Status.Folder, "*.jsonl", SearchOption.AllDirectories).Select(f =>
        {
            using var stream = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }));
        Assert.Contains("oauth.token-issued", stored, StringComparison.Ordinal);
        var storedLeaks = secrets.Select((s, i) => (s, i)).Where(s => s.s.Length >= 12 && stored.Contains(s.s, StringComparison.Ordinal)).Select(s => "#" + s.i).ToList();
        Assert.True(storedLeaks.Count == 0, "Secrets were written to the log store: " + string.Join(", ", storedLeaks));
    }
}

/// <summary>A PostgreSQL connection string with a password never reaches the log (only provider and source are logged).</summary>
public sealed class ConnectionStringLoggingTests
{
    private sealed class Factory(string connectionString) : WebTestFactory
    {
        public LogCapture Logs { get; } = new();

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:Database:Provider"] = "PostgreSql",
            ["ContextIndex:Database:ConnectionString"] = connectionString,
            ["Logging:LogLevel:Default"] = "Debug",
            ["Logging:LogLevel:Microsoft.EntityFrameworkCore"] = "Debug",
        };

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddLogging(b => b.AddProvider(Logs).SetMinimumLevel(LogLevel.Debug));
    }

    [Fact]
    public async Task Database_passwords_are_not_logged()
    {
        Assert.SkipUnless(PostgresTestDatabase.IsConfigured, PostgresTestDatabase.SkipReason);
        await using var database = new PostgresTestDatabase();
        await database.InitializeAsync();
        // Servers with password authentication need the configured password; trust-auth test servers accept a marker one.
        var builder = new Npgsql.NpgsqlConnectionStringBuilder(database.ConnectionString);
        var password = string.IsNullOrEmpty(builder.Password) ? "Pg-password-never-logged-91" : builder.Password;
        builder.Password = password;
        var connectionString = builder.ToString();
        await using var factory = new Factory(connectionString);
        await factory.EnsureAdminAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/account/login")).StatusCode);
        await WebTestFactory.PostLoginAsync(client, "admin", "wrong-password-xyz");
        Assert.NotEmpty(factory.Logs.Entries);
        Assert.DoesNotContain(password, factory.Logs.AllText, StringComparison.Ordinal);
    }
}
