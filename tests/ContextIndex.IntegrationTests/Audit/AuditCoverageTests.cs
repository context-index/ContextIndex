using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests.Audit;

/// <summary>
/// Every security-relevant action writes an audit event (with actor, outcome and client address) and mirrors it to the
/// structured log: setup, sign-in/out, users, passwords, permissions, API keys, projects, OAuth clients and model downloads.
/// (Settings and embedding profiles: <see cref="ConfigurationAuditTests"/>; OAuth consent/tokens and external sign-in: OAuth tests.)
/// </summary>
public sealed class AuditCoverageTests : IClassFixture<AuditCoverageTests.Fixture>
{
    private readonly Fixture fixture;

    public AuditCoverageTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public LogCapture Logs { get; } = new();

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            // Model downloads must not leave the machine in tests: an unreachable mirror makes them fail fast.
            ["ContextIndex:Models:DownloadBaseUrl"] = "http://127.0.0.1:9/",
        };

        protected override void ConfigureTestServices(IServiceCollection services) =>
            services.AddLogging(b => b.AddProvider(Logs).SetMinimumLevel(LogLevel.Information));

        public async ValueTask InitializeAsync()
        {
            // First-run setup over HTTP from a remote client with the setup token.
            await InitializeDatabaseAsync();
            var client = CreateClientFrom("203.0.113.30");
            var token = await AntiforgeryTokenAsync(client, "/account/setup");
            var response = await client.PostAsync("/account/setup", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["userName"] = "admin", ["displayName"] = "Admin", ["password"] = AdminPassword,
                ["confirmPassword"] = AdminPassword, ["setupToken"] = IssueSetupToken(),
            }));
            Assert.Equal(AfterSetupLocation, response.Headers.Location?.OriginalString);
            // The next step of the setup: the administrator saves the recovery codes (audited as well).
            using var scope = Services.CreateScope();
            var admin = (await scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<ApplicationUser>>().FindByNameAsync("admin"))!;
            var recovery = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
            var codes = await recovery.GenerateAsync(admin, CancellationToken.None, "ui", "test");
            Assert.True(await recovery.ConfirmAsync(admin.Id, codes.BatchId, CancellationToken.None));
        }
    }

    private async Task<List<AuditEvent>> EventsAsync()
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().ToListAsync();
    }

    private async Task<AuditEvent> SingleAsync(string action, string? target = null, string? actor = null)
    {
        var events = (await EventsAsync()).Where(e => e.Action == action && (target is null || e.Target == target) && (actor is null || e.Actor == actor)).ToList();
        Assert.True(events.Count >= 1, $"No audit event '{action}' (target {target ?? "any"}).");
        Assert.Contains(fixture.Logs.Entries, l => l.Contains("AUDIT " + action, StringComparison.Ordinal));
        return events[^1];
    }

    [Fact]
    public async Task Setup_and_sign_in_events_are_audited_with_the_client_address()
    {
        var setup = await SingleAsync("setup.administrator-created", "admin");
        Assert.Equal("203.0.113.30", setup.IpAddress);

        var client = fixture.CreateClientFrom("198.51.100.20");
        await WebTestFactory.PostLoginAsync(client, "admin", "not-the-password");
        var failed = await SingleAsync("login.failed", actor: "admin");
        Assert.False(failed.Success);
        Assert.Equal("198.51.100.20", failed.IpAddress);
        Assert.Equal("/", (await WebTestFactory.PostLoginAsync(client, "admin", WebTestFactory.AdminPassword)).Headers.Location?.OriginalString);
        Assert.True((await SingleAsync("login.succeeded", actor: "admin")).Success);

        var token = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/profile");
        await client.PostAsync("/account/logout", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
        await SingleAsync("logout", actor: "admin");
    }

    [Fact]
    public async Task User_password_and_permission_changes_are_audited()
    {
        var adminScope = await AdminScopeAsync();
        using var scope = fixture.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserService>();
        var created = await users.CreateAsync(adminScope, "audited-user", "Audited", null, "Initial-password-1", Roles.Reader, CancellationToken.None);
        Assert.Equal(adminScope.UserId, (await SingleAsync("user.created", "audited-user")).ActorId);
        await users.UpdateAsync(adminScope, created.Id, "Audited", null, true, Roles.Maintainer, CancellationToken.None);
        Assert.Contains("role=Maintainer", (await SingleAsync("user.updated", "audited-user")).Details, StringComparison.Ordinal);
        await users.ResetPasswordAsync(adminScope, created.Id, "Reset-password-22", CancellationToken.None);
        await SingleAsync("user.password-reset", "audited-user");

        var self = await fixture.Services.CreateScope().ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(
            new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, created.Id)], "test")), CancellationToken.None);
        await users.ChangeOwnPasswordAsync(self, "Reset-password-22", "Changed-password-33", CancellationToken.None);
        await SingleAsync("user.password-changed", "audited-user");

        var grant = await users.GrantAsync(adminScope, "*", PrincipalType.User, created.Id, AccessLevel.Read, CancellationToken.None);
        Assert.Contains("project=*", (await SingleAsync("permission.granted", "User:" + created.Id)).Details, StringComparison.Ordinal);
        await users.RevokePermissionAsync(adminScope, grant.Id, CancellationToken.None);
        await SingleAsync("permission.revoked", "User:" + created.Id);
        await users.DeleteAsync(adminScope, created.Id, CancellationToken.None);
        await SingleAsync("user.deleted", "audited-user");
    }

    [Fact]
    public async Task Api_key_project_oauth_client_and_model_actions_over_the_api_are_audited()
    {
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);

        var key = await (await admin.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "audited-key" })).Content.ReadFromJsonAsync<JsonElement>();
        var created = await SingleAsync("apikey.created", $"{key.GetProperty("prefix").GetString()} (audited-key)");
        Assert.DoesNotContain(key.GetProperty("secret").GetString()![12..], created.Target + created.Details, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/account/api-keys/{key.GetProperty("id").GetGuid()}")).StatusCode);
        await SingleAsync("apikey.revoked");

        var folder = Directory.CreateDirectory(Path.Combine(fixture.Root, "sources", "audited")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "readme.md"), "# Audited\n");
        var project = new { id = "audited", name = "Audited", indexingMode = "Manual", folders = new[] { new { name = "docs", path = folder, gitMode = "None" } } };
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/manage/projects", project)).StatusCode);
        await SingleAsync("project.created", "audited");
        var stored = await admin.GetFromJsonAsync<JsonElement>("/api/v1/manage/projects");
        var body = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stored.EnumerateArray().Single(p => p.GetProperty("id").GetString() == "audited").GetRawText())!;
        body["name"] = JsonSerializer.SerializeToElement("Audited (renamed)");
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/v1/manage/projects/audited", body)).StatusCode);
        await SingleAsync("project.updated", "audited");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/v1/manage/projects/audited")).StatusCode);
        await SingleAsync("project.deleted", "audited");

        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/admin/oauth-clients",
            new { clientId = "audited-client", displayName = "Audited", redirectUris = new[] { "http://127.0.0.1/callback" } })).StatusCode);
        await SingleAsync("oauth.client-created", "audited-client");
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/v1/admin/oauth-clients/audited-client")).StatusCode);
        await SingleAsync("oauth.client-deleted", "audited-client");

        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync("/api/v1/admin/models/multilingual-e5-small/download", null)).StatusCode);
        await SingleAsync("model.download-started", "multilingual-e5-small");
        // Models with license terms: refused without explicit acceptance; the acceptance is audited.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsync("/api/v1/admin/models/embeddinggemma-300m/download", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await admin.PostAsync("/api/v1/admin/models/embeddinggemma-300m/download?acceptLicense=true", null)).StatusCode);
        await SingleAsync("model.license-accepted", "embeddinggemma-300m");
        await SingleAsync("model.download-started", "embeddinggemma-300m");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync("/api/v1/admin/models/bge-m3")).StatusCode);
        await SingleAsync("model.deleted", "bge-m3");
    }

    private async Task<AccessScope> AdminScopeAsync()
    {
        using var scope = fixture.Services.CreateScope();
        var admin = await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync("admin");
        return await scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(
            new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, admin!.Id)], "test")), CancellationToken.None);
    }
}
