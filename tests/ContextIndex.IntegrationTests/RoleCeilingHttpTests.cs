// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The role ceiling over the HTTP API: a Manage grant to the Reader role or to a user who is demoted to Reader gives read access only,
/// the grant list reports the effective level, and administrators (at least one always remains) still manage every project.
/// </summary>
public sealed class RoleCeilingHttpTests : IClassFixture<RoleCeilingHttpTests.Fixture>
{
    private readonly Fixture fixture;

    public RoleCeilingHttpTests(Fixture fixture) => this.fixture = fixture;

    /// <summary>One administrator only: no test of this class creates another, so the last-administrator guards apply.</summary>
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AdminId { get; private set; } = "";

        public async ValueTask InitializeAsync()
        {
            AdminId = await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string> { ["alpha.md"] = "# Alpha\n\nAlpha content.\n" });
            await CreateIndexedProjectAsync("beta", new Dictionary<string, string> { ["beta.md"] = "# Beta\n\nBeta content.\n" });
        }
    }

    private async Task<(string Id, HttpClient Client)> SignedInAsync(string role)
    {
        var name = role.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N")[..8];
        var id = await fixture.CreateUserAsync(name, role);
        return (id, await fixture.LoginAsync(name, WebTestFactory.UserPassword));
    }

    private static async Task<HttpStatusCode> IndexAsync(HttpClient client, string projectId) =>
        (await client.PostAsync($"/api/v1/manage/projects/{projectId}/index", null)).StatusCode;

    private static async Task<HttpStatusCode> RenameAsync(HttpClient client, string projectId)
    {
        var projects = await client.GetFromJsonAsync<JsonElement>("/api/v1/manage/projects");
        var project = projects.EnumerateArray().Single(p => p.GetProperty("id").GetString() == projectId);
        var body = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(project.GetRawText())!;
        body["name"] = JsonSerializer.SerializeToElement(projectId + " (renamed)");
        return (await client.PutAsJsonAsync($"/api/v1/manage/projects/{projectId}", body)).StatusCode;
    }

    [Fact]
    public async Task A_manage_grant_to_the_reader_role_gives_readers_read_access_only()
    {
        var (_, reader) = await SignedInAsync(Roles.Reader);
        var (_, maintainer) = await SignedInAsync(Roles.Maintainer);
        var readerGrant = await fixture.GrantAsync("alpha", PrincipalType.Role, Roles.Reader, AccessLevel.Manage);
        var maintainerGrant = await fixture.GrantAsync("beta", PrincipalType.Role, Roles.Maintainer, AccessLevel.Manage);
        try
        {
            Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/v1/projects/alpha")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, await RenameAsync(reader, "alpha"));
            Assert.Equal(HttpStatusCode.Forbidden, await IndexAsync(reader, "alpha"));
            Assert.Equal(HttpStatusCode.Accepted, await IndexAsync(maintainer, "beta"));

            using var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
            var grants = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/permissions");
            var capped = grants.EnumerateArray().Single(g => g.GetProperty("id").GetInt64() == readerGrant);
            Assert.Equal("Manage", capped.GetProperty("level").GetString());
            Assert.Equal("Read", capped.GetProperty("effectiveLevel").GetString());
            Assert.Equal("Role", capped.GetProperty("ceiling").GetString());
            Assert.Equal(Roles.Reader, capped.GetProperty("ceilingRole").GetString());
            var full = grants.EnumerateArray().Single(g => g.GetProperty("id").GetInt64() == maintainerGrant);
            Assert.Equal("Manage", full.GetProperty("effectiveLevel").GetString());
            Assert.Equal("None", full.GetProperty("ceiling").GetString());
        }
        finally
        {
            await fixture.RevokeAsync(readerGrant);
            await fixture.RevokeAsync(maintainerGrant);
        }
    }

    [Fact]
    public async Task Demoting_a_maintainer_caps_their_manage_grants_and_records_it()
    {
        var (id, user) = await SignedInAsync(Roles.Maintainer);
        await fixture.GrantAsync("alpha", PrincipalType.User, id, AccessLevel.Manage);
        await fixture.GrantAsync("beta", PrincipalType.Group, "ops-" + id, AccessLevel.Manage);
        Assert.Equal(HttpStatusCode.Accepted, await IndexAsync(user, "alpha"));

        using var scope = fixture.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserService>();
        await users.UpdateAsync(WebTestFactory.Admin, id, "demoted", null, true, Roles.Reader, CancellationToken.None);
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/v1/projects/alpha")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await IndexAsync(user, "alpha"));
        Assert.Equal(HttpStatusCode.Forbidden, await RenameAsync(user, "alpha"));

        var grants = await users.ListPermissionsAsync(WebTestFactory.Admin, null, CancellationToken.None);
        var own = grants.Single(g => g.PrincipalType == "User" && g.PrincipalId == id);
        Assert.Equal(("Manage", "Read", GrantCeiling.Role, Roles.Reader), (own.Level, own.EffectiveLevel, own.Ceiling, own.CeilingRole));
        var group = grants.Single(g => g.PrincipalType == "Group" && g.PrincipalId == "ops-" + id);
        Assert.Equal(("Manage", "Manage", GrantCeiling.MemberRole), (group.Level, group.EffectiveLevel, group.Ceiling));

        var audit = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "user.updated" && a.Details!.Contains("Role: ") && a.Details!.Contains("→ Reader")).Select(a => a.Details).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Contains(audit, d => d!.Contains("manage grants capped at read: 1", StringComparison.Ordinal));

        // Raising the role again restores management (no grant was changed).
        await users.UpdateAsync(WebTestFactory.Admin, id, "restored", null, true, Roles.Maintainer, CancellationToken.None);
        Assert.Equal(HttpStatusCode.Accepted, await IndexAsync(user, "alpha"));
    }

    [Fact]
    public async Task Administrators_manage_every_project_without_grants_and_the_last_one_cannot_be_demoted_or_deleted()
    {
        using var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.OK, await RenameAsync(admin, "alpha"));
        Assert.Equal(HttpStatusCode.Accepted, await IndexAsync(admin, "beta"));

        using var scope = fixture.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserService>();
        var demote = await Assert.ThrowsAsync<ValidationException>(() =>
            users.UpdateAsync(WebTestFactory.Admin, fixture.AdminId, "admin", null, true, Roles.Maintainer, CancellationToken.None));
        Assert.Contains(ServiceMessages.UserLastEnabledAdministrator, demote.Message, StringComparison.Ordinal);
        var delete = await Assert.ThrowsAsync<ValidationException>(() => users.DeleteAsync(WebTestFactory.Admin, fixture.AdminId, CancellationToken.None));
        Assert.Contains(ServiceMessages.UserLastAdministrator, delete.Message, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Accepted, await IndexAsync(admin, "alpha"));
    }
}
