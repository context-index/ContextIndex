// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.OAuth;

/// <summary>
/// ContextIndex web host for OAuth tests: first-run setup over HTTP, two indexed projects (alpha, beta), users with
/// different grants and a registered public client. Every <see cref="Browser"/> gets its own loopback client address so
/// per-IP rate limits of one test do not affect another.
/// </summary>
public class OAuthWebFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string AdminPassword = "CorrectHorseBattery1";
    public const string UserPassword = "CorrectHorseBattery2";
    public const string ClientId = "test-cli";
    /// <summary>Registered without a port: any loopback port is accepted (RFC 8252).</summary>
    public const string RegisteredRedirectUri = "http://127.0.0.1/callback";
    public const string RedirectUri = "http://127.0.0.1:53682/callback";

    private static int nextAddress;
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-oauth-" + Guid.NewGuid().ToString("N")[..8]);

    public string DataDirectory => Path.Combine(root, "data");

    protected virtual void ConfigureSettings(IWebHostBuilder builder)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ContextIndex:Commerce:Enabled", "false");
        builder.UseSetting("ContextIndex:DataDirectory", DataDirectory);
        builder.UseSetting("urls", "http://127.0.0.1:0");
        // The audience test presents tokens under a second host name; local mode otherwise only accepts loopback host names.
        builder.UseSetting("AllowedHosts", "localhost;127.0.0.1;[::1];contextindex.other.test");
        builder.UseEnvironment("Development");
        builder.WithoutEventLog();
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        TestKeyProtection.Configure(this.root, (key, value) => builder.UseSetting(key, value));
        ConfigureSettings(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter, TestClientAddressStartupFilter>();
            services.AddSingleton<IEmbeddingProviderFactory, HashEmbeddingProviderFactory>();
        });
    }

    public Browser NewBrowser(string baseAddress = "http://localhost")
    {
        var n = Interlocked.Increment(ref nextAddress);
        var address = new IPAddress([127, 10, (byte)(n / 250 % 250), (byte)(n % 250 + 1)]);
        var cookies = new CookieContainer();
        var client = CreateDefaultClient(new Uri(baseAddress), new CookieContainerHandler(cookies), new ClientAddressHandler(address.ToString()));
        return new Browser(client);
    }

    public virtual async ValueTask InitializeAsync()
    {
        // First-run setup through the real form (loopback request), which also signs the administrator in.
        var setup = NewBrowser();
        var page = await setup.GetStringAsync("/account/setup");
        var response = await setup.PostFormAsync("/account/setup", new()
        {
            ["__RequestVerificationToken"] = Browser.AntiforgeryToken(page),
            ["userName"] = "admin", ["displayName"] = "Admin", ["password"] = AdminPassword, ["confirmPassword"] = AdminPassword,
            ["setupToken"] = Services.GetRequiredService<ISetupTokenStore>().Issue().Value,
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/account/recovery-codes?setup=1", response.Headers.Location?.OriginalString);

        using (var scope = Services.CreateScope())
        {
            // The next setup step: the administrator saves the recovery codes.
            var administrator = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync("admin"))!;
            var recovery = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
            var codes = await recovery.GenerateAsync(administrator, CancellationToken.None, "ui", "test");
            Assert.True(await recovery.ConfirmAsync(administrator.Id, codes.BatchId, CancellationToken.None));

            var profiles = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
            var profile = (await profiles.GetDefaultAsync())!;
            profile.Provider = HashEmbeddingProviderFactory.Id;
            profile.Model = "hash-test";
            profile.Dimensions = 64;
            await profiles.SaveAsync(profile);

            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            foreach (var name in new[] { "reader", "flow", "outsider", "disabled" })
            {
                var user = new ApplicationUser { UserName = name, DisplayName = name };
                Assert.True((await users.CreateAsync(user, UserPassword)).Succeeded);
                await users.AddToRoleAsync(user, Roles.Reader);
            }
            foreach (var id in new[] { "alpha", "beta" })
            {
                var folder = CopyExamples("legacy-docs", id);
                await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(AccessScope.LocalAdministrator("test"), new Project
                {
                    Id = id, Name = id, IndexingMode = IndexingMode.Manual,
                    Folders = [new SourceFolder { Name = "docs", Path = folder, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
                });
            }
            var userService = scope.ServiceProvider.GetRequiredService<UserService>();
            foreach (var name in new[] { "reader", "flow", "disabled" })
            {
                var user = await users.FindByNameAsync(name);
                await userService.GrantAsync(AccessScope.LocalAdministrator("test"), "alpha", PrincipalType.User, user!.Id, AccessLevel.Read, CancellationToken.None);
            }
        }
        foreach (var id in new[] { "alpha", "beta" }) await IndexAsync(id);

        var created = await setup.SendJsonAsync(HttpMethod.Post, "/api/v1/admin/oauth-clients",
            new { clientId = ClientId, displayName = "Test CLI", redirectUris = new[] { RegisteredRedirectUri } });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    private async Task IndexAsync(string projectId)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
        var run = new IndexRun { ProjectId = projectId, Trigger = IndexTrigger.Manual, Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow };
        db.IndexRuns.Add(run);
        await db.SaveChangesAsync();
        await scope.ServiceProvider.GetRequiredService<IndexingPipeline>().ExecuteAsync(run, CancellationToken.None);
        run.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    private string CopyExamples(string name, string target)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "examples", name);
        var destination = Path.Combine(root, "sources", target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var path = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(file, path, true);
        }
        return destination;
    }

    public async Task<string> UserIdAsync(string userName)
    {
        using var scope = Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync(userName))!.Id;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        Hosting.FactoryRelease.Release(this);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        GC.SuppressFinalize(this);
    }

    private sealed class TestClientAddressStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                context.Connection.RemoteIpAddress =
                    IPAddress.TryParse(context.Request.Headers[ClientAddressHandler.Header].ToString(), out var address) ? address : IPAddress.Loopback;
                return nextMiddleware(context);
            });
            next(app);
        };
    }

    private sealed class ClientAddressHandler(string address) : DelegatingHandler
    {
        public const string Header = "X-Test-Client-Address";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!request.Headers.Contains(Header)) request.Headers.Add(Header, address);
            return base.SendAsync(request, cancellationToken);
        }
    }
}

/// <summary>A cookie-keeping HTTP client that does not follow redirects (like a browser driven step by step).</summary>
public sealed partial class Browser(HttpClient http) : IDisposable
{
    public HttpClient Http { get; } = http;

    public Task<HttpResponseMessage> GetAsync(string url) => Http.GetAsync(url);
    public Task<string> GetStringAsync(string url) => Http.GetStringAsync(url);

    public Task<HttpResponseMessage> PostFormAsync(string url, Dictionary<string, string> form) =>
        Http.PostAsync(url, new FormUrlEncodedContent(form));

    public Task<HttpResponseMessage> PostFormAsync(string url, IEnumerable<KeyValuePair<string, string>> form) =>
        Http.PostAsync(url, new FormUrlEncodedContent(form));

    /// <summary>Cookie-authenticated management call (with the CSRF header).</summary>
    public Task<HttpResponseMessage> SendJsonAsync(HttpMethod method, string url, object? body = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Add("X-Requested-With", "ContextIndex");
        return Http.SendAsync(request);
    }

    public async Task SignInAsync(string userName, string password, string returnUrl = "/")
    {
        var page = await GetStringAsync("/account/login?returnUrl=" + Uri.EscapeDataString(returnUrl));
        var response = await PostFormAsync("/account/login", new()
        {
            ["__RequestVerificationToken"] = AntiforgeryToken(page), ["userName"] = userName, ["password"] = password, ["returnUrl"] = returnUrl,
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("error=", response.Headers.Location?.OriginalString ?? "", StringComparison.Ordinal);
    }

    public static string AntiforgeryToken(string html) =>
        WebUtility.HtmlDecode(HiddenInputs(html).First(i => i.Key == "__RequestVerificationToken").Value);

    public static List<KeyValuePair<string, string>> HiddenInputs(string html) =>
        HiddenInputPattern().Matches(html).Select(m => new KeyValuePair<string, string>(WebUtility.HtmlDecode(m.Groups[1].Value), WebUtility.HtmlDecode(m.Groups[2].Value))).ToList();

    [GeneratedRegex("<input type=\"hidden\" name=\"([^\"]+)\" value=\"([^\"]*)\"")]
    private static partial Regex HiddenInputPattern();

    public void Dispose() => Http.Dispose();
}

/// <summary>Client side of the authorization code flow with PKCE.</summary>
public static class OAuthClient
{
    public static (string Verifier, string Challenge) NewPkce()
    {
        var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        return (verifier, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
    }

    public static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static string AuthorizeUrl(string challenge, string? state = "xyz", string clientId = OAuthWebFactory.ClientId,
        string redirectUri = OAuthWebFactory.RedirectUri, string? resource = "http://localhost/mcp", string method = "S256",
        string scope = "contextindex.read offline_access", string? prompt = null)
    {
        var query = new Dictionary<string, string?>
        {
            ["response_type"] = "code", ["client_id"] = clientId, ["redirect_uri"] = redirectUri, ["scope"] = scope, ["state"] = state,
            ["code_challenge"] = challenge.Length == 0 ? null : challenge, ["code_challenge_method"] = challenge.Length == 0 ? null : method,
            ["resource"] = resource, ["prompt"] = prompt,
        };
        return "/connect/authorize" + Microsoft.AspNetCore.Http.QueryString.Create(query.Where(q => q.Value is not null));
    }

    /// <summary>Drives authorize (and the consent page when shown) and returns the final redirect to the client.</summary>
    public static async Task<Uri> AuthorizeAsync(Browser browser, string url, bool approve = true)
    {
        var response = await browser.GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        if (!location.OriginalString.StartsWith("/account/consent", StringComparison.Ordinal)) return location;

        var page = await browser.GetStringAsync(location.OriginalString);
        var form = Browser.HiddenInputs(page);
        form.Add(new("ci_decision", approve ? "approve" : "deny"));
        var decision = await browser.PostFormAsync("/connect/authorize", form);
        Assert.Equal(HttpStatusCode.Redirect, decision.StatusCode);
        return decision.Headers.Location!;
    }

    public static Dictionary<string, string> Query(Uri uri) =>
        Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(uri.Query).ToDictionary(q => q.Key, q => q.Value.ToString());

    public static async Task<(HttpStatusCode Status, JsonElement Body)> TokenAsync(Browser browser, Dictionary<string, string> form)
    {
        var response = await browser.PostFormAsync("/connect/token", form);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return (response.StatusCode, body);
    }

    public static Task<(HttpStatusCode Status, JsonElement Body)> RedeemAsync(Browser browser, string code, string verifier,
        string redirectUri = OAuthWebFactory.RedirectUri, string clientId = OAuthWebFactory.ClientId) =>
        TokenAsync(browser, new()
        {
            ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = redirectUri, ["client_id"] = clientId, ["code_verifier"] = verifier,
        });

    /// <summary>Signs in (if needed), approves consent and redeems the code. Returns the token response.</summary>
    public static async Task<JsonElement> GetTokensAsync(Browser browser, string userName, string password, bool signIn = true)
    {
        if (signIn) await browser.SignInAsync(userName, password);
        var (verifier, challenge) = NewPkce();
        var redirect = await AuthorizeAsync(browser, AuthorizeUrl(challenge));
        var query = Query(redirect);
        Assert.True(query.ContainsKey("code"), "Expected an authorization code but got " + redirect);
        var (status, body) = await RedeemAsync(browser, query["code"], verifier);
        Assert.Equal(HttpStatusCode.OK, status);
        return body;
    }

    public static HttpClient Bearer(OAuthWebFactory factory, string token, string baseAddress = "http://localhost")
    {
        var client = factory.CreateDefaultClient(new Uri(baseAddress));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Calls an MCP tool over Streamable HTTP (stateless) and returns the JSON-RPC response.</summary>
    public static async Task<(HttpStatusCode Status, JsonElement? Body)> CallToolAsync(HttpClient client, string tool, object arguments)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } }),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        var response = await client.SendAsync(request);
        if (!response.IsSuccessStatusCode) return (response.StatusCode, null);
        var text = await response.Content.ReadAsStringAsync();
        var json = text.TrimStart().StartsWith('{')
            ? text
            : string.Join("", text.Split('\n').Where(l => l.StartsWith("data:", StringComparison.Ordinal)).Select(l => l["data:".Length..].Trim()));
        return (response.StatusCode, JsonDocument.Parse(json).RootElement.Clone());
    }

    /// <summary>The text content of a tools/call result.</summary>
    public static string ToolText(JsonElement response) =>
        string.Join("\n", response.GetProperty("result").GetProperty("content").EnumerateArray().Where(c => c.GetProperty("type").GetString() == "text").Select(c => c.GetProperty("text").GetString()));
}
