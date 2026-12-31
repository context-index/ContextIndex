// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Rotating an API key: revoke-and-replace in one step (same name, projects, scopes and the old key's exact expiry), owner only
/// (never an administrator over the HTTP API or a remote key: unlike Revoke, Rotate hands the caller a live secret), and a caller
/// authenticated with an API key may rotate only the exact key that authenticated it.
/// </summary>
public sealed class ApiKeyRotateTests : IClassFixture<ApiKeyRotateTests.Fixture>
{
    private readonly Fixture fixture;

    public ApiKeyRotateTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string> { ["alpha.md"] = "# Alpha\n\nAlpha content.\n" });
        }
    }

    private async Task<(string Id, string Name)> NewReaderAsync(params string[] grants)
    {
        var name = "rotate-owner-" + Guid.NewGuid().ToString("N")[..8];
        var id = await fixture.CreateUserAsync(name, Roles.Reader);
        foreach (var project in grants) await fixture.GrantAsync(project, PrincipalType.User, id, AccessLevel.Read);
        return (id, name);
    }

    private async Task<ApiKey> FindByPrefixAsync(string secret)
    {
        var prefix = secret[..12];
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityDb>().ApiKeys.AsNoTracking().SingleAsync(k => k.Prefix == prefix);
    }

    [Fact]
    public async Task Owner_rotates_their_own_key_and_the_replacement_carries_over_name_projects_scopes_and_expiry()
    {
        var (id, name) = await NewReaderAsync("alpha");
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        var secret = (await (await client.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "ci", projectIds = new[] { "alpha" }, expiresInDays = 30 }))
            .Content.ReadFromJsonAsync<JsonElement>()).GetProperty("secret").GetString()!;
        var original = await FindByPrefixAsync(secret);

        var response = await client.PostAsync($"/api/v1/account/api-keys/{original.Id}/rotate", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        var newSecret = body.GetProperty("secret").GetString()!;
        Assert.NotEqual(secret, newSecret);
        Assert.Equal("ci", body.GetProperty("name").GetString());
        Assert.Equal(["alpha"], body.GetProperty("projectIds").EnumerateArray().Select(p => p.GetString()).ToArray());

        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
            var old = await db.ApiKeys.AsNoTracking().SingleAsync(k => k.Id == original.Id);
            Assert.NotNull(old.RevokedAt);
            var newPrefix = newSecret[..12];
            var replacement = await db.ApiKeys.AsNoTracking().SingleAsync(k => k.Prefix == newPrefix);
            Assert.Null(replacement.RevokedAt);
            Assert.Equal(old.ExpiresAt, replacement.ExpiresAt);
            Assert.Equal(old.Name, replacement.Name);
            Assert.Equal(old.OwnerUserId, replacement.OwnerUserId);
        }

        // The old secret stops working; the new one works with the same project access.
        var oldClient = fixture.CreateKeyClient(secret);
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldClient.GetAsync("/api/v1/projects")).StatusCode);
        var newClient = fixture.CreateKeyClient(newSecret);
        Assert.Equal(HttpStatusCode.OK, (await newClient.GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Two_concurrent_rotations_of_the_same_key_produce_exactly_one_replacement()
    {
        var (id, name) = await NewReaderAsync("alpha");
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        var secret = await fixture.CreateKeyAsync(id, ["alpha"]);
        var key = await FindByPrefixAsync(secret);

        var responses = await Task.WhenAll(
            client.PostAsync($"/api/v1/account/api-keys/{key.Id}/rotate", null),
            client.PostAsync($"/api/v1/account/api-keys/{key.Id}/rotate", null));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.BadRequest);

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        Assert.Equal(1, await db.ApiKeys.CountAsync(k => k.OwnerUserId == id && k.RevokedAt == null));
    }

    [Fact]
    public async Task Rotating_an_already_revoked_key_is_rejected()
    {
        var (id, name) = await NewReaderAsync("alpha");
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        var secret = await fixture.CreateKeyAsync(id, ["alpha"]);
        var key = await FindByPrefixAsync(secret);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/v1/account/api-keys/{key.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync($"/api/v1/account/api-keys/{key.Id}/rotate", null)).StatusCode);
    }

    [Fact]
    public async Task An_administrator_cannot_rotate_another_users_key_over_the_http_api()
    {
        var (id, _) = await NewReaderAsync("alpha");
        var secret = await fixture.CreateKeyAsync(id, ["alpha"]);
        var key = await FindByPrefixAsync(secret);
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PostAsync($"/api/v1/account/api-keys/{key.Id}/rotate", null)).StatusCode);
        // Revoke, in contrast, is available to administrators for any user's key.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/account/api-keys/{key.Id}")).StatusCode);
    }

    [Fact]
    public async Task A_write_scoped_key_can_rotate_itself_but_not_a_sibling_admin_scoped_key_of_the_same_owner()
    {
        var name = "rotate-admin-" + Guid.NewGuid().ToString("N")[..8];
        var ownerId = await fixture.CreateUserAsync(name, Roles.Administrator);
        var writeSecret = await fixture.CreateScopedKeyAsync(ownerId, [ApiKeyScopes.Write]);
        var adminSecret = await fixture.CreateScopedKeyAsync(ownerId, [ApiKeyScopes.Admin]);
        var writeKey = await FindByPrefixAsync(writeSecret);
        var adminKey = await FindByPrefixAsync(adminSecret);
        var writeClient = fixture.CreateKeyClient(writeSecret);

        // Self-rotation works for a write-scoped key.
        var selfRotate = await writeClient.PostAsync($"/api/v1/account/api-keys/{writeKey.Id}/rotate", null);
        Assert.Equal(HttpStatusCode.OK, selfRotate.StatusCode);

        // The same write-scoped key cannot rotate a sibling key of the same owner with broader (admin) scope.
        var newWriteSecret = (await selfRotate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("secret").GetString()!;
        var newWriteClient = fixture.CreateKeyClient(newWriteSecret);
        Assert.Equal(HttpStatusCode.Forbidden, (await newWriteClient.PostAsync($"/api/v1/account/api-keys/{adminKey.Id}/rotate", null)).StatusCode);
    }
}
