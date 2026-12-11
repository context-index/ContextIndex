// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Readers only see projects they were granted (deny by default) across REST, MCP over HTTP and their API keys.
/// Regression tests for non-administrator scopes defaulting to "all projects".
/// </summary>
public sealed class ProjectIsolationTests : IClassFixture<ProjectIsolationTests.Fixture>
{
    private readonly Fixture fixture;

    public ProjectIsolationTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string ReaderId { get; private set; } = "";
        public long AlphaDocumentId { get; private set; }
        public long BetaDocumentId { get; private set; }

        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string>
            {
                ["guide.md"] = "# Alpha guide\n\nThe zanzibarword feature stores orders in AlphaOrders.\n",
                ["schema.sql"] = "CREATE TABLE dbo.AlphaOrders (Id int NOT NULL PRIMARY KEY, Total decimal(10,2));\n",
            });
            await CreateIndexedProjectAsync("beta", new Dictionary<string, string>
            {
                ["secret.md"] = "# Beta secrets\n\nThe quixoticword payroll process reads BetaSalaries.\n",
                ["schema.sql"] = "CREATE TABLE dbo.BetaSalaries (Id int NOT NULL PRIMARY KEY, Amount decimal(10,2));\n",
            });
            ReaderId = await CreateUserAsync("reader", Roles.Reader);
            await GrantAsync("alpha", PrincipalType.User, ReaderId, AccessLevel.Read);
            var admin = CreateKeyClient(await CreateKeyAsync(await EnsureAdminAsync()));
            AlphaDocumentId = await FirstDocumentAsync(admin, "alpha");
            BetaDocumentId = await FirstDocumentAsync(admin, "beta");
        }

        private static async Task<long> FirstDocumentAsync(HttpClient client, string project)
        {
            var documents = await client.GetFromJsonAsync<JsonElement>($"/api/v1/projects/{project}/documents");
            return documents.EnumerateArray().First().GetProperty("documentId").GetInt64();
        }
    }

    private static async Task<HashSet<string>> ProjectIdsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/v1/projects")).EnumerateArray().Select(p => p.GetProperty("id").GetString()!).ToHashSet();

    private static async Task<int> SearchCountAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/v1/search?mode=keyword&q=" + query)).GetProperty("results").GetArrayLength();

    [Fact]
    public async Task Reader_sees_granted_project_and_nothing_of_other_projects_over_rest()
    {
        var client = fixture.CreateKeyClient(await fixture.CreateKeyAsync(fixture.ReaderId));

        Assert.Equal(["alpha"], await ProjectIdsAsync(client));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects/alpha")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/projects/beta")).StatusCode);

        Assert.True(await SearchCountAsync(client, "zanzibarword") > 0);
        Assert.Equal(0, await SearchCountAsync(client, "quixoticword"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/search?q=quixoticword&project=beta")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/documents/{fixture.AlphaDocumentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/documents/{fixture.BetaDocumentId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects/alpha/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/projects/beta/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/projects/beta/document?path=src/secret.md")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects/alpha/hierarchy")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/projects/beta/hierarchy")).StatusCode);

        var alphaEntities = await client.GetFromJsonAsync<JsonElement>("/api/v1/entities?name=AlphaOrders");
        Assert.NotEqual(0, alphaEntities.GetProperty("items").GetArrayLength());
        var betaEntities = await client.GetFromJsonAsync<JsonElement>("/api/v1/entities?name=BetaSalaries");
        Assert.Equal(0, betaEntities.GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/entities?name=BetaSalaries&project=beta")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/entities/details?key=table:dbo.betasalaries")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/tables/AlphaOrders")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/tables/BetaSalaries")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/graph/trace?key=table:dbo.betasalaries")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/graph/impact?key=table:dbo.betasalaries")).StatusCode);

        var status = await client.GetFromJsonAsync<JsonElement>("/api/v1/indexing/status");
        Assert.Equal(["alpha"], status.GetProperty("projects").EnumerateArray().Select(p => p.GetProperty("projectId").GetString()));
        Assert.All(status.GetProperty("recentRuns").EnumerateArray(), r => Assert.Equal("alpha", r.GetProperty("projectId").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/indexing/status?projectId=beta")).StatusCode);
    }

    [Fact]
    public async Task Oversized_query_arrays_are_rejected()
    {
        var client = fixture.CreateKeyClient(await fixture.CreateKeyAsync(fixture.ReaderId));
        var many = string.Join("&", Enumerable.Range(0, 51).Select(i => "kind=k" + i));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/v1/search?q=zanzibarword&" + many)).StatusCode);
        var fifty = string.Join("&", Enumerable.Range(0, 50).Select(i => "kind=k" + i));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/search?q=zanzibarword&" + fifty)).StatusCode);
    }

    [Fact]
    public async Task Reader_sees_only_granted_project_over_mcp()
    {
        var client = fixture.CreateKeyClient(await fixture.CreateKeyAsync(fixture.ReaderId));

        var alpha = WebTestFactory.McpText(await WebTestFactory.CallMcpToolAsync(client, "search_knowledge", new { query = "zanzibarword", mode = "keyword" }), out var alphaError);
        Assert.False(alphaError, alpha);
        Assert.Contains("alpha", alpha, StringComparison.Ordinal);
        var beta = WebTestFactory.McpText(await WebTestFactory.CallMcpToolAsync(client, "search_knowledge", new { query = "quixoticword", mode = "keyword" }), out _);
        Assert.Equal(0, JsonDocument.Parse(beta).RootElement.GetProperty("results").GetArrayLength());
        Assert.DoesNotContain("secret.md", beta, StringComparison.Ordinal);

        var projects = WebTestFactory.McpText(await WebTestFactory.CallMcpToolAsync(client, "get_project_information", new { }), out var listError);
        Assert.False(listError, projects);
        Assert.Contains("\"alpha\"", projects, StringComparison.Ordinal);
        Assert.DoesNotContain("\"beta\"", projects, StringComparison.Ordinal);

        WebTestFactory.McpText(await WebTestFactory.CallMcpToolAsync(client, "get_project_information", new { projectId = "beta" }), out var betaError);
        Assert.True(betaError);
    }

    [Fact]
    public async Task Reader_api_keys_cannot_be_scoped_to_or_reach_ungranted_projects()
    {
        await Assert.ThrowsAsync<AccessDeniedException>(() => fixture.CreateKeyAsync(fixture.ReaderId, ["beta"]));
        var scoped = fixture.CreateKeyClient(await fixture.CreateKeyAsync(fixture.ReaderId, ["alpha"]));
        Assert.Equal(["alpha"], await ProjectIdsAsync(scoped));
        Assert.Equal(HttpStatusCode.NotFound, (await scoped.GetAsync($"/api/v1/documents/{fixture.BetaDocumentId}")).StatusCode);
    }

    [Fact]
    public async Task Role_group_and_wildcard_grants_work_and_revocation_removes_access()
    {
        var userId = await fixture.CreateUserAsync("reader-" + Guid.NewGuid().ToString("N")[..6], Roles.Reader);
        var client = fixture.CreateKeyClient(await fixture.CreateKeyAsync(userId));
        Assert.Empty(await ProjectIdsAsync(client));

        // Grant to the Reader role (applies to every reader).
        var roleGrant = await fixture.GrantAsync("beta", PrincipalType.Role, Roles.Reader, AccessLevel.Read);
        Assert.Equal(["beta"], await ProjectIdsAsync(client));
        await fixture.RevokeAsync(roleGrant);
        Assert.Empty(await ProjectIdsAsync(client));

        // Wildcard grant to the user.
        var wildcard = await fixture.GrantAsync(ProjectPermission.AllProjects, PrincipalType.User, userId, AccessLevel.Read);
        Assert.Equal(["alpha", "beta"], (await ProjectIdsAsync(client)).Order());
        await fixture.RevokeAsync(wildcard);
        Assert.Empty(await ProjectIdsAsync(client));

        // Direct grant, then revocation: access disappears immediately.
        var direct = await fixture.GrantAsync("alpha", PrincipalType.User, userId, AccessLevel.Read);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/v1/documents/{fixture.AlphaDocumentId}")).StatusCode);
        await fixture.RevokeAsync(direct);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/documents/{fixture.AlphaDocumentId}")).StatusCode);
        Assert.Equal(0, await SearchCountAsync(client, "zanzibarword"));
    }

    [Fact]
    public async Task Group_claims_grant_access_through_group_permissions()
    {
        var userId = await fixture.CreateUserAsync("grouped-" + Guid.NewGuid().ToString("N")[..6], Roles.Reader);
        await fixture.GrantAsync("beta", PrincipalType.Group, "payroll-team", AccessLevel.Read);
        using var scope = fixture.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>();
        System.Security.Claims.ClaimsPrincipal Principal(params string[] groups) => new(new System.Security.Claims.ClaimsIdentity(
            new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId),
                    new System.Security.Claims.Claim(ContextIndexClaims.AuthMethod, "cookie") }
                .Concat(groups.Select(g => new System.Security.Claims.Claim("groups", g))), "test"));
        var without = await resolver.ResolveAsync(Principal(), CancellationToken.None);
        Assert.False(without.CanRead("beta"));
        Assert.False(without.CanRead("alpha"));
        var with = await resolver.ResolveAsync(Principal("payroll-team"), CancellationToken.None);
        Assert.True(with.CanRead("beta"));
        Assert.False(with.CanRead("alpha"));
    }

    /// <summary>
    /// Manage grants take effect only for Maintainers, whether they name the user, a role or an identity-provider group: the role
    /// is the ceiling of every grant (the documented rule of Administration → Users &amp; Access and docs/SECURITY.md), so a Reader in a
    /// group with a Manage grant reads the project. The project pages and the API enforce the same <see cref="AccessScope.CanManage"/>,
    /// so what the grant list shows is what a member can do.
    /// </summary>
    [Fact]
    public async Task Manage_grants_take_effect_only_for_maintainers_also_through_groups()
    {
        var group = "ops-" + Guid.NewGuid().ToString("N")[..6];
        var readerId = await fixture.CreateUserAsync("reader-" + Guid.NewGuid().ToString("N")[..6], Roles.Reader);
        var maintainerId = await fixture.CreateUserAsync("maint-" + Guid.NewGuid().ToString("N")[..6], Roles.Maintainer);
        await fixture.GrantAsync("alpha", PrincipalType.User, readerId, AccessLevel.Manage);
        await fixture.GrantAsync("alpha", PrincipalType.User, maintainerId, AccessLevel.Manage);
        await fixture.GrantAsync("beta", PrincipalType.Group, group, AccessLevel.Manage);
        using var scope = fixture.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>();
        System.Security.Claims.ClaimsPrincipal Principal(string userId, params string[] groups) => new(new System.Security.Claims.ClaimsIdentity(
            new[] { new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, userId),
                    new System.Security.Claims.Claim(ContextIndexClaims.AuthMethod, "cookie") }
                .Concat(groups.Select(g => new System.Security.Claims.Claim("groups", g))), "test"));

        var reader = await resolver.ResolveAsync(Principal(readerId, group), CancellationToken.None);
        Assert.True(reader.CanRead("alpha"));
        Assert.False(reader.CanManage("alpha"));   // a user grant does not lift the Reader role
        Assert.True(reader.CanRead("beta"));       // a group's Manage grant counts as Read for a Reader...
        Assert.False(reader.CanManage("beta"));    // ...and never lifts the role either
        var maintainer = await resolver.ResolveAsync(Principal(maintainerId), CancellationToken.None);
        Assert.True(maintainer.CanManage("alpha"));
        Assert.False(maintainer.CanManage("beta"));
        var maintainerInGroup = await resolver.ResolveAsync(Principal(maintainerId, group), CancellationToken.None);
        Assert.True(maintainerInGroup.CanManage("beta"));
    }

    /// <summary>Every combination of role × direct grant × role grant × one or several group grants against the SQLite database.</summary>
    [Fact]
    public async Task The_role_caps_every_combination_of_user_role_and_group_grants()
    {
        using var scope = fixture.Services.CreateScope();
        var checkedCombinations = await RoleCeilingMatrix.VerifyAsync(scope.ServiceProvider.GetRequiredService<IIdentityDb>(), TestContext.Current.CancellationToken);
        Assert.Equal(3 * 3 * 6 * 3, checkedCombinations);
    }
}
