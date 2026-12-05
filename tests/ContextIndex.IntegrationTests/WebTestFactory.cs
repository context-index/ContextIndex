// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Pipeline;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// A web host in a temporary data directory with helpers to create users, projects, grants and API keys.
/// Rate limits are raised so tests are not throttled (individual tests override settings where needed).
/// </summary>
public class WebTestFactory : WebApplicationFactory<Program>
{
    public const string AdminPassword = "CorrectHorseBattery1";
    public const string UserPassword = "CorrectHorseBattery2";

    public WebTestFactory() : this(null)
    {
    }

    /// <summary>
    /// A host over the folder of an earlier host (<paramref name="root"/>, null: a new one): a restart with the same data directory and keys.
    /// The earlier factory sets <see cref="KeepRoot"/> before it is disposed.
    /// </summary>
    protected WebTestFactory(string? root)
    {
        Root = root ?? Path.Combine(Path.GetTempPath(), "ci-webtest-" + Guid.NewGuid().ToString("N")[..10]);
        Directory.CreateDirectory(Root);
    }

    /// <summary>Keeps <see cref="Root"/> when the factory is disposed (a later factory restarts over it and deletes it).</summary>
    public bool KeepRoot { get; set; }

    public bool UsePlatformKeyProtection { get; init; }
    public string Root { get; }
    public string DataDirectory => Path.Combine(Root, "data");
    public static AccessScope Admin => AccessScope.LocalAdministrator("test");

    /// <summary>Additional configuration (applied after the defaults).</summary>
    protected virtual IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>();

    /// <summary>Hosting environment (Production enables the exception handler and HSTS in central mode).</summary>
    protected virtual string EnvironmentName => "Development";

    /// <summary>Additional test services (e.g. log capture), registered after the application's services.</summary>
    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ContextIndex:Commerce:Enabled", "false");
        builder.UseSetting("ContextIndex:DataDirectory", DataDirectory);
        builder.UseSetting("urls", "http://127.0.0.1:0");
        builder.UseSetting("ContextIndex:RateLimiting:AuthPermitLimit", "10000");
        builder.UseSetting("ContextIndex:RateLimiting:ApiRequestsPerMinute", "100000");
        // Tests never send usage statistics to a real receiver (a test that sends sets its fake receiver in Settings).
        builder.UseSetting("ContextIndex:UsageStatistics:Endpoint", "");
        foreach (var (key, value) in Settings) builder.UseSetting(key, value);
        if (!this.UsePlatformKeyProtection && string.IsNullOrWhiteSpace(builder.GetSetting("ContextIndex:DataProtection:CertificatePath")))
            TestKeyProtection.Configure(this.Root, (key, value) => builder.UseSetting(key, value));
        builder.UseEnvironment(EnvironmentName);
        builder.WithoutEventLog();
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IStartupFilter, ClientAddressStartupFilter>();
            if (!this.UsePlatformKeyProtection && Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_EPHEMERAL_KEYS") == "1")
                services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
            ConfigureTestServices(services);
        });
    }

    /// <summary>
    /// A client whose requests come from <paramref name="address"/> (the in-memory test server has no client address
    /// otherwise, i.e. requests are "remote"). Cookies are kept and redirects are not followed.
    /// </summary>
    public HttpClient CreateClientFrom(string address, string? host = null, string baseAddress = "http://localhost")
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true, BaseAddress = new Uri(baseAddress) });
        client.DefaultRequestHeaders.Add(ClientAddressStartupFilter.Header, address);
        if (host is not null) client.DefaultRequestHeaders.Host = host;
        return client;
    }

    public async Task InitializeDatabaseAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<SetupService>().EnsureRolesAsync();
    }

    /// <summary>Where the first-run setup continues after the administrator was created: saving the recovery codes.</summary>
    public const string AfterSetupLocation = "/account/recovery-codes?setup=1";

    /// <summary>Issues a first-run setup token (as the console banner or <c>contextindex setup-token --new</c> would) and returns it.</summary>
    public string IssueSetupToken() => Services.GetRequiredService<ISetupTokenStore>().Issue().Value;

    public async Task<string> EnsureAdminAsync(string userName = "admin")
    {
        await InitializeDatabaseAsync();
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var existing = await users.FindByNameAsync(userName);
        if (existing is not null) return existing.Id;
        var setup = scope.ServiceProvider.GetRequiredService<SetupService>();
        if (await setup.IsSetupRequiredAsync()) return (await setup.CreateAdministratorAsync(userName, userName, AdminPassword, null)).Id;
        return await CreateUserAsync(userName, Roles.Administrator, AdminPassword);
    }

    public async Task<string> CreateUserAsync(string userName, string role, string password = UserPassword)
    {
        using var scope = Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var existing = await users.FindByNameAsync(userName);
        if (existing is not null) return existing.Id;
        var user = new ApplicationUser { UserName = userName, DisplayName = userName };
        var result = await users.CreateAsync(user, password);
        Assert.True(result.Succeeded, string.Join("; ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, role);
        return user.Id;
    }

    public async Task<long> GrantAsync(string projectId, PrincipalType type, string principalId, AccessLevel level)
    {
        using var scope = Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserService>().GrantAsync(Admin, projectId, type, principalId, level, CancellationToken.None)).Id;
    }

    public async Task RevokeAsync(long permissionId)
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<UserService>().RevokePermissionAsync(Admin, permissionId, CancellationToken.None);
    }

    /// <summary>Creates an API key as its owner would (the owner's current permissions apply).</summary>
    public async Task<string> CreateKeyAsync(string userId, IReadOnlyCollection<string>? projects = null)
    {
        using var scope = Services.CreateScope();
        var owner = await scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(
            new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId)], "test")), CancellationToken.None);
        return (await scope.ServiceProvider.GetRequiredService<ApiKeyService>().CreateAsync(owner, "test", projects, null, null, CancellationToken.None)).Secret;
    }

    /// <summary>Creates an API key with scopes (write, admin) as its owner would.</summary>
    public async Task<string> CreateScopedKeyAsync(string userId, IReadOnlyCollection<string> scopes, IReadOnlyCollection<string>? projects = null)
    {
        using var scope = Services.CreateScope();
        var owner = await scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(
            new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId)], "test")), CancellationToken.None);
        return (await scope.ServiceProvider.GetRequiredService<ApiKeyService>().CreateAsync(owner, "scoped", projects, null, null, scopes, CancellationToken.None)).Secret;
    }

    /// <summary>Creates a project with one folder containing <paramref name="files"/> and indexes it.</summary>
    public async Task<Project> CreateIndexedProjectAsync(string id, IReadOnlyDictionary<string, string> files, SourceKind kind = SourceKind.Mixed)
    {
        var folder = Path.Combine(Root, "sources", id);
        foreach (var (relative, content) in files)
        {
            var path = Path.Combine(folder, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, content);
        }
        Project project;
        using (var scope = Services.CreateScope())
        {
            project = await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(Admin, new Project
            {
                Id = id, Name = id, IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "src", Path = folder, Kind = kind, GitMode = GitMode.None }],
            });
        }
        var run = await IndexAsync(id);
        Assert.True(run.Status is IndexRunStatus.Succeeded or IndexRunStatus.CompletedWithErrors, $"{id}: {run.Status} {run.Error} {run.Summary}");
        return project;
    }

    public async Task<IndexRun> IndexAsync(string projectId)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIndexingDb>();
        var run = new IndexRun { ProjectId = projectId, Trigger = IndexTrigger.Manual, Status = IndexRunStatus.Running, StartedAt = DateTimeOffset.UtcNow };
        db.IndexRuns.Add(run);
        await db.SaveChangesAsync();
        await scope.ServiceProvider.GetRequiredService<IndexingPipeline>().ExecuteAsync(run, CancellationToken.None);
        run.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        return run;
    }

    public HttpClient CreateKeyClient(string key)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Api-Key", key);
        return client;
    }

    /// <summary>Signs in through the login form (with antiforgery token) and returns a cookie-authenticated client.</summary>
    public async Task<HttpClient> LoginAsync(string userName, string password, string? host = null)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = true });
        if (host is not null) client.DefaultRequestHeaders.Host = host;
        var response = await PostLoginAsync(client, userName, password);
        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        Assert.DoesNotContain("error=", response.Headers.Location?.ToString() ?? "", StringComparison.Ordinal);
        client.DefaultRequestHeaders.Add("X-Requested-With", "ContextIndex");
        return client;
    }

    /// <summary>Posts the login form (fetching its antiforgery token first) and returns the raw response.</summary>
    public static async Task<HttpResponseMessage> PostLoginAsync(HttpClient client, string userName, string password)
    {
        var token = await AntiforgeryTokenAsync(client, "/account/login");
        return await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["userName"] = userName, ["password"] = password, ["returnUrl"] = "/",
        }));
    }

    public static async Task<string> AntiforgeryTokenAsync(HttpClient client, string page)
    {
        var html = await client.GetStringAsync(page);
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        if (!match.Success) match = Regex.Match(html, "value=\"([^\"]+)\"[^>]*name=\"__RequestVerificationToken\"");
        Assert.True(match.Success, "No antiforgery token on " + page);
        return System.Net.WebUtility.HtmlDecode(match.Groups[1].Value);
    }

    /// <summary>Calls an MCP tool over Streamable HTTP and returns the JSON-RPC response.</summary>
    public static async Task<JsonElement> CallMcpToolAsync(HttpClient client, string tool, object arguments)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = tool, arguments } }),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"MCP {tool}: {(int)response.StatusCode} {body}");
        var json = body.TrimStart().StartsWith('{')
            ? body
            : string.Join("", body.Split('\n').Where(l => l.StartsWith("data:", StringComparison.Ordinal)).Select(l => l[5..].Trim()));
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    /// <summary>The text payload of an MCP tool result (structured JSON as text), or null when the call failed.</summary>
    public static string McpText(JsonElement response, out bool isError)
    {
        isError = response.TryGetProperty("error", out _);
        if (isError) return response.GetProperty("error").GetProperty("message").GetString() ?? "";
        var result = response.GetProperty("result");
        isError = result.TryGetProperty("isError", out var e) && e.GetBoolean();
        return string.Join("\n", result.GetProperty("content").EnumerateArray().Select(c => c.TryGetProperty("text", out var t) ? t.GetString() : ""));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        Hosting.FactoryRelease.Release(this);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (KeepRoot) return;
        try { Directory.Delete(Root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Sets the connection's client address from <see cref="Header"/> (tests of loopback and proxy handling).</summary>
    private sealed class ClientAddressStartupFilter : IStartupFilter
    {
        public const string Header = "X-Test-Client-Address";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (System.Net.IPAddress.TryParse(context.Request.Headers[Header].ToString(), out var address))
                {
                    context.Connection.RemoteIpAddress = address;
                    context.Request.Headers.Remove(Header);
                }
                return nextMiddleware(context);
            });
            next(app);
        };
    }
}
