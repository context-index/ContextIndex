// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Parity;

/// <summary>
/// API keys with scopes and the endpoints added for parity with the user interface: a read-only key reads, a write key manages what its owner
/// may manage, an admin key administers (only while its owner is an administrator, never beyond the owner's rights, never on MCP); every new
/// endpoint writes the page's audit entry with the key's owner as actor on the api channel, and validates like the page.
/// </summary>
public sealed class ScopedApiTests(ScopedApiTests.Fixture fixture) : IClassFixture<ScopedApiTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminId { get; private set; } = "";
        public string MaintainerId { get; private set; } = "";
        public string ReadKey { get; private set; } = "";
        public string WriteKey { get; private set; } = "";
        public string AdminKey { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            AdminId = await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string> { ["alpha.md"] = "# Alpha\n\nAlpha content.\n", ["Program.cs"] = "class Program {}\n" });
            await CreateIndexedProjectAsync("beta", new Dictionary<string, string> { ["beta.md"] = "# Beta\n\nBeta content.\n" });
            MaintainerId = await CreateUserAsync("maintainer", Roles.Maintainer);
            await GrantAsync("alpha", PrincipalType.User, MaintainerId, AccessLevel.Manage);
            ReadKey = await CreateKeyAsync(MaintainerId);
            WriteKey = await CreateScopedKeyAsync(MaintainerId, [ApiKeyScopes.Write]);
            AdminKey = await CreateScopedKeyAsync(AdminId, [ApiKeyScopes.Admin]);
        }
    }

    private async Task<AuditEvent> AuditedAsync(string action, string? target = null)
    {
        using var scope = fixture.Services.CreateScope();
        var events = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking()
            .Where(e => e.Action == action).OrderByDescending(e => e.Id).ToListAsync(TestContext.Current.CancellationToken);
        var match = events.FirstOrDefault(e => target is null || e.Target == target);
        Assert.True(match is not null, $"No audit event {action} ({target ?? "any target"}).");
        return match!;
    }

    [Fact]
    public async Task A_read_only_key_reads_knowledge_but_never_manages_or_administers()
    {
        using var client = fixture.CreateKeyClient(fixture.ReadKey);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects/alpha/structure", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/manage/projects", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/manage/projects/alpha/index", new { }, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/users", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/v1/account/language", new { language = "de" }, TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task A_write_key_manages_its_owners_projects_but_not_others_and_never_administers()
    {
        using var client = fixture.CreateKeyClient(fixture.WriteKey);
        var queued = await client.PostAsJsonAsync("/api/v1/manage/projects/alpha/index", new { fullRebuild = false }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, queued.StatusCode);
        var audit = await AuditedAsync("indexing.run-queued", "alpha");
        Assert.Equal("api", audit.Channel);
        Assert.Equal(fixture.MaintainerId, audit.ActorId);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/manage/projects/beta/index", new { }, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/users", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/v1/manage/projects/alpha", TestContext.Current.CancellationToken)).StatusCode);
        // Keys cannot mint keys unless they have the admin scope.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "child" }, TestContext.Current.CancellationToken)).StatusCode);
        // The owner's language over the API.
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/v1/account/language", new { language = "fr" }, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(fixture.MaintainerId, (await AuditedAsync("user.language-changed", fixture.MaintainerId)).Target);
        var invalid = await client.PutAsJsonAsync("/api/v1/account/language", new { language = "xx" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Elevated_scopes_never_apply_on_mcp()
    {
        using var scope = fixture.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>();
        System.Security.Claims.ClaimsPrincipal Principal(string channel) => new(new System.Security.Claims.ClaimsIdentity(
        [
            new(System.Security.Claims.ClaimTypes.NameIdentifier, fixture.AdminId), new(ContextIndexClaims.AuthMethod, "api_key"),
            new(ContextIndexClaims.ApiKeyId, Guid.NewGuid().ToString()), new(ContextIndexClaims.Channel, channel),
            new(ContextIndexClaims.ApiKeyScope, ApiKeyScopes.Admin),
        ], "ApiKey"));
        var api = await resolver.ResolveAsync(Principal("api"), TestContext.Current.CancellationToken);
        var mcp = await resolver.ResolveAsync(Principal("mcp"), TestContext.Current.CancellationToken);
        Assert.True(api.IsAdministrator);
        Assert.False(api.IsReadOnlyApiKey);
        Assert.False(mcp.IsAdministrator);
        Assert.True(mcp.IsReadOnlyApiKey);
        Assert.Empty(mcp.ManageableProjects!);
    }

    [Fact]
    public async Task An_mcp_write_key_is_counted_and_audited_and_manages_on_mcp_only()
    {
        var counters = fixture.Services.GetRequiredService<ContextIndex.Core.Usage.FeatureUsageCounters>();
        var before = counters.Snapshot();
        long Count(IReadOnlyDictionary<string, long> counts, string key) => counts.TryGetValue("feature:" + key, out var n) ? n : 0;
        var key = await fixture.CreateScopedKeyAsync(fixture.MaintainerId, [ApiKeyScopes.McpWrite]);
        var after = counters.Snapshot();
        // The access level and the MCP write scope are counted separately; a key name like "api-key.mcp:write" is never counted.
        Assert.Equal(Count(before, "api-key.read") + 1, Count(after, "api-key.read"));
        Assert.Equal(Count(before, "api-key.mcp-write") + 1, Count(after, "api-key.mcp-write"));
        Assert.DoesNotContain(after.Keys, k => k.Contains("mcp:write", StringComparison.Ordinal));
        var created = await AuditedAsync("apikey.created");
        Assert.Contains("scopes: read,mcp:write", created.Details, StringComparison.Ordinal);

        using var client = fixture.CreateKeyClient(key);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects/alpha/structure", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/manage/projects/alpha/index", new { }, TestContext.Current.CancellationToken)).StatusCode);

        using var scope = fixture.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>();
        System.Security.Claims.ClaimsPrincipal Principal(string channel) => new(new System.Security.Claims.ClaimsIdentity(
        [
            new(System.Security.Claims.ClaimTypes.NameIdentifier, fixture.MaintainerId), new(ContextIndexClaims.AuthMethod, "api_key"),
            new(ContextIndexClaims.ApiKeyId, Guid.NewGuid().ToString()), new(ContextIndexClaims.Channel, channel),
            new(ContextIndexClaims.ApiKeyScope, ApiKeyScopes.McpWrite),
        ], "ApiKey"));
        var mcp = await resolver.ResolveAsync(Principal("mcp"), TestContext.Current.CancellationToken);
        Assert.False(mcp.IsReadOnlyApiKey);
        Assert.Contains("alpha", mcp.ManageableProjects!);
        Assert.DoesNotContain("beta", mcp.ManageableProjects!);
        var api = await resolver.ResolveAsync(Principal("api"), TestContext.Current.CancellationToken);
        Assert.True(api.IsReadOnlyApiKey);
    }

    [Fact]
    public async Task Only_administrators_get_admin_keys_and_an_admin_key_stops_when_its_owner_is_demoted()
    {
        await Assert.ThrowsAsync<ContextIndex.Modules.Projects.ValidationException>(() => fixture.CreateScopedKeyAsync(fixture.MaintainerId, [ApiKeyScopes.Admin]));
        var formerAdmin = await fixture.CreateUserAsync("former-admin-" + Guid.NewGuid().ToString("N")[..6], Roles.Administrator);
        var key = await fixture.CreateScopedKeyAsync(formerAdmin, [ApiKeyScopes.Admin]);
        using var client = fixture.CreateKeyClient(key);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/users", TestContext.Current.CancellationToken)).StatusCode);
        using (var scope = fixture.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(WebTestFactory.Admin, formerAdmin, "former", null, true, Roles.Reader,
                TestContext.Current.CancellationToken);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/users", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task An_admin_key_creates_keys_with_at_most_its_own_scopes_for_other_users()
    {
        using var client = fixture.CreateKeyClient(fixture.AdminKey);
        var created = await client.PostAsJsonAsync("/api/v1/account/api-keys",
            new { name = "issued", scopes = new[] { "write" }, ownerUserId = fixture.MaintainerId, expiresInDays = 30 }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var body = await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        Assert.Equal(fixture.MaintainerId, body.GetProperty("ownerUserId").GetString());
        Assert.Equal(["read", "write"], body.GetProperty("scopes").EnumerateArray().Select(s => s.GetString()!));
        Assert.Contains("scopes: read,write", (await AuditedAsync("apikey.created")).Details, StringComparison.Ordinal);
        var badScope = await client.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "bad", scopes = new[] { "root" } }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, badScope.StatusCode);
    }

    [Fact]
    public async Task Users_and_permissions_over_the_api_are_audited_and_validated()
    {
        using var client = fixture.CreateKeyClient(fixture.AdminKey);
        var ct = TestContext.Current.CancellationToken;
        var weak = await client.PostAsJsonAsync("/api/v1/admin/users", new { userName = "weak-user", password = "short", role = "Reader" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var created = await client.PostAsJsonAsync("/api/v1/admin/users", new { userName = "api-user", password = "Api-User-Password-1", role = "Reader" }, ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var audit = await AuditedAsync("user.created");
        Assert.Equal(("api", fixture.AdminId), (audit.Channel, audit.ActorId));
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/admin/users/api-user", new { displayName = "API user", role = "Maintainer" }, ct)).StatusCode);
        await AuditedAsync("user.updated");
        var details = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/users/api-user", ct);
        Assert.Equal("API user", details.GetProperty("user").GetProperty("displayName").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/admin/users/api-user/password", new { password = "Another-Password-22" }, ct)).StatusCode);
        await AuditedAsync("user.password-reset", "api-user");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/admin/users/api-user/unlock", null, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/admin/users/api-user/recovery-codes", null, ct)).StatusCode);
        await AuditedAsync("user.recovery-codes-regenerated", "api-user");
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/admin/users/api-user/sign-in-methods/reset", null, ct)).StatusCode);
        await AuditedAsync("user.sign-in-methods-reset");
        var grant = await client.PostAsJsonAsync("/api/v1/admin/permissions", new { projectId = "beta", principalType = "User", principalId = "api-user", level = "Manage" }, ct);
        Assert.Equal(HttpStatusCode.OK, grant.StatusCode);
        var grantId = (await grant.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetInt64();
        await AuditedAsync("permission.granted");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/api/v1/admin/permissions", new { projectId = "beta", principalType = "Robot", principalId = "x", level = "Manage" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/admin/permissions/{grantId}", ct)).StatusCode);
        await AuditedAsync("permission.revoked");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/admin/users/nobody-here", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/v1/admin/users/api-user", ct)).StatusCode);
        await AuditedAsync("user.deleted");
    }

    [Fact]
    public async Task The_sign_in_policy_over_the_api()
    {
        using var client = fixture.CreateKeyClient(fixture.AdminKey);
        var ct = TestContext.Current.CancellationToken;
        var view = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/sign-in-policy", ct);
        Assert.True(view.GetProperty("localUsers").GetInt32() >= 1);
        var policy = view.GetProperty("policy");
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/admin/sign-in-policy", policy, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await client.PutAsJsonAsync("/api/v1/admin/sign-in-policy/secrets/sms-twilio-auth-token", new { value = "secret-token" }, ct)).StatusCode);
        var stored = await AuditedAsync("sign-in.secret-stored");
        Assert.DoesNotContain("secret-token", stored.Details ?? "", StringComparison.Ordinal);
        Assert.Contains("sms-twilio-auth-token", (await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/sign-in-policy", ct)).GetProperty("storedSecrets").ToString(),
            StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync("/api/v1/admin/sign-in-policy/secrets/unknown", new { value = "x" }, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/v1/admin/sign-in-policy/secrets/sms-twilio-auth-token", ct)).StatusCode);
        // No SMS provider is set up: the test is refused with the field, and the refusal is audited.
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/admin/sign-in-policy/sms-test", new { phoneNumber = "+41790000000" }, ct)).StatusCode);
        Assert.False((await AuditedAsync("sign-in.sms-tested")).Success);
        using var writer = fixture.CreateKeyClient(fixture.WriteKey);
        Assert.Equal(HttpStatusCode.Forbidden, (await writer.GetAsync("/api/v1/admin/sign-in-policy", ct)).StatusCode);
    }

    [Fact]
    public async Task Embedding_profiles_models_events_live_usage_and_structure_over_the_api()
    {
        using var client = fixture.CreateKeyClient(fixture.AdminKey);
        var ct = TestContext.Current.CancellationToken;
        var usage = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/embedding-profiles/usage", ct);
        Assert.Equal(JsonValueKind.Array, usage.ValueKind);
        var profiles = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/embedding-profiles", ct);
        var profile = profiles.EnumerateArray().First();
        var id = profile.GetProperty("id").GetString()!;
        var tested = await client.PostAsync($"/api/v1/admin/embedding-profiles/{id}/test", null, ct);
        Assert.Equal(HttpStatusCode.OK, tested.StatusCode);
        Assert.Equal(id, (await AuditedAsync("embedding-profile.tested", id)).Target);
        var reembed = await client.PostAsync($"/api/v1/admin/embedding-profiles/{id}/reembed", null, ct);
        Assert.Equal(HttpStatusCode.OK, reembed.StatusCode);
        await AuditedAsync("embedding-profile.reembed-queued", id);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync("/api/v1/admin/embedding-profiles/no-such-profile", ct)).StatusCode);
        var copy = JsonSerializer.Deserialize<Dictionary<string, object?>>(profile.GetRawText())!;
        copy["id"] = "parity-copy";
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/admin/embedding-profiles/parity-copy", copy, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/api/v1/admin/embedding-profiles/parity-copy", ct)).StatusCode);
        await AuditedAsync("embedding-profile.deleted", "parity-copy");
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync("/api/v1/admin/models/no-such-model/verify", null, ct)).StatusCode);
        var verify = await client.PostAsync("/api/v1/admin/models/multilingual-e5-small/verify", null, ct);
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        await AuditedAsync("model.verified", "multilingual-e5-small");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/chat/model-events?pageSize=5", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/live-usage", ct)).StatusCode);
        var structure = await client.GetFromJsonAsync<JsonElement>("/api/v1/projects/alpha/structure?depth=1", ct);
        Assert.Equal(JsonValueKind.Object, structure.ValueKind);
        using var reader = fixture.CreateKeyClient(fixture.ReadKey);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsync($"/api/v1/admin/embedding-profiles/{id}/test", null, ct)).StatusCode);
    }

    [Fact]
    public async Task Observability_needs_the_pages_second_confirmations()
    {
        using var client = fixture.CreateKeyClient(fixture.AdminKey);
        var ct = TestContext.Current.CancellationToken;
        var view = await client.GetFromJsonAsync<JsonElement>("/api/v1/admin/observability", ct);
        var settings = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(view.GetProperty("settings").GetRawText())!;
        var shortInterval = settings.ToDictionary(p => p.Key, p => (object?)p.Value);
        shortInterval["exportIntervalSeconds"] = 2;
        var refused = await client.PutAsJsonAsync("/api/v1/admin/observability", new { settings = shortInterval, headers = (string?)null }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("confirmShortInterval", await refused.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        var confirmed = await client.PutAsJsonAsync("/api/v1/admin/observability?confirmShortInterval=true", new { settings = shortInterval, headers = (string?)null }, ct);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        await AuditedAsync("observability.short-interval-confirmed");
    }

    [Fact]
    public async Task Live_progress_of_a_run_carries_the_runs_counters()
    {
        var progress = new Core.Indexing.IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "alpha", Phase = "parse", FilesTotal = 3, FilesProcessed = 1,
            Counters = new Core.Indexing.IndexRunCounters(3, 1, 0, 0, 0, 0, 0, 0, 5, 0, 0, 0),
        };
        var json = JsonSerializer.SerializeToElement(progress, JsonSerializerOptions.Web);
        Assert.Equal(3, json.GetProperty("counters").GetProperty("filesDiscovered").GetInt32());
        Assert.Equal(5, json.GetProperty("counters").GetProperty("chunksWritten").GetInt32());
        await Task.CompletedTask;
    }

    [Fact]
    public async Task The_read_views_that_had_no_endpoint_answer_with_the_pages_permissions()
    {
        var ct = TestContext.Current.CancellationToken;
        using var reader = fixture.CreateKeyClient(fixture.ReadKey);
        using var writer = fixture.CreateKeyClient(fixture.WriteKey);
        using var admin = fixture.CreateKeyClient(fixture.AdminKey);
        // Watch state and Git availability: every reader, only readable projects.
        var watch = await reader.GetFromJsonAsync<JsonElement>("/api/v1/indexing/watch", ct);
        Assert.Contains(watch.GetProperty("gitAvailable").ValueKind, new[] { JsonValueKind.True, JsonValueKind.False });
        var projects = watch.GetProperty("projects").EnumerateArray().Select(p => p.GetProperty("projectId").GetString()).ToList();
        Assert.Contains("alpha", projects);
        Assert.DoesNotContain("beta", projects);
        // Own MCP usage: the owner's data, with a key of the owner.
        Assert.Equal(HttpStatusCode.OK, (await writer.GetAsync("/api/v1/account/usage/mcp?range=7d", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/account/usage/mcp", ct)).StatusCode);
        // Administration: diagnostics, knowledge storage, the hardware fit of a model that is not installed.
        var diagnostics = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/diagnostics", ct);
        Assert.True(diagnostics.GetProperty("databaseOk").GetBoolean());
        Assert.True(diagnostics.GetProperty("counts").GetProperty("projects").GetInt32() >= 2);
        Assert.DoesNotContain("Password=", diagnostics.GetProperty("configuration").GetProperty("connectionString").GetString() ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/admin/monitoring/knowledge-storage", ct)).StatusCode);
        var fit = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/embedding-hardware/compatibility?model=candidate&bytes=120000000", ct);
        Assert.False(fit.GetProperty("installed").GetBoolean());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/v1/admin/embedding-hardware/compatibility", ct)).StatusCode);
        foreach (var path in new[] { "/api/v1/admin/diagnostics", "/api/v1/admin/monitoring/knowledge-storage", "/api/v1/admin/embedding-hardware/compatibility?bytes=1" })
            Assert.Equal(HttpStatusCode.Forbidden, (await writer.GetAsync(path, ct)).StatusCode);
    }

    [Fact]
    public async Task Admin_keys_may_not_change_database_infrastructure_unless_the_server_allows_it()
    {
        var ct = TestContext.Current.CancellationToken;
        using var admin = fixture.CreateKeyClient(fixture.AdminKey);
        // Reading stays possible.
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/admin/storage/defaults", ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/admin/database-connectors", ct)).StatusCode);
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Put, "/api/v1/admin/storage/defaults", new { defaultProvider = "sqlite" }),
                     (HttpMethod.Post, "/api/v1/admin/database-connectors/postgresql/test", new { allowProvisioningProbe = false }),
                     (HttpMethod.Delete, "/api/v1/admin/database-connectors/postgresql", null),
                     (HttpMethod.Post, "/api/v1/admin/database/test", new { provider = "sqlite" }),
                     (HttpMethod.Post, "/api/v1/manage/projects/alpha/storage/plan", new { targetProvider = "sqlite" }),
                 })
        {
            using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
            var response = await admin.SendAsync(request, ct);
            Assert.True(response.StatusCode == HttpStatusCode.Forbidden, $"{method} {path}: {response.StatusCode}");
            Assert.Contains("AllowInfrastructureWithApiKeys", await response.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        }
        Assert.Contains("AllowInfrastructureWithApiKeys", (await AuditedAsync("access.denied")).Details, StringComparison.Ordinal);
    }
}
