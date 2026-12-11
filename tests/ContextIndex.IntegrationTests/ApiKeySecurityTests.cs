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
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// API keys: 256-bit secrets stored only as SHA-256, prefix lookup with a constant-time hash comparison, expiry and
/// revocation, and effective access = key restriction ∩ the owner's current permissions (owner disabled, locked out or
/// demoted, grants revoked).
/// </summary>
public sealed partial class ApiKeySecurityTests : IClassFixture<ApiKeySecurityTests.Fixture>
{
    private readonly Fixture fixture;

    public ApiKeySecurityTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateIndexedProjectAsync("alpha", new Dictionary<string, string> { ["alpha.md"] = "# Alpha\n\nAlpha content.\n" });
            await CreateIndexedProjectAsync("beta", new Dictionary<string, string> { ["beta.md"] = "# Beta\n\nBeta content.\n" });
        }
    }

    [GeneratedRegex("^cix_[A-Za-z0-9_-]{43}$")]
    private static partial Regex SecretFormat();

    private async Task<(string Id, string Name)> NewReaderAsync(params string[] grants)
    {
        var name = "key-owner-" + Guid.NewGuid().ToString("N")[..8];
        var id = await fixture.CreateUserAsync(name, Roles.Reader);
        foreach (var project in grants) await fixture.GrantAsync(project, PrincipalType.User, id, AccessLevel.Read);
        return (id, name);
    }

    private static async Task<HashSet<string>> ProjectsAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/projects");
        if (response.StatusCode != HttpStatusCode.OK) return [$"<{(int)response.StatusCode}>"];
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().Select(p => p.GetProperty("id").GetString()!).ToHashSet();
    }

    private async Task UpdateKeyAsync(string secret, Action<ApiKey> change)
    {
        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var key = await db.ApiKeys.SingleAsync(k => k.Hash == ApiKeyService.HashSecret(secret));
        change(key);
        await db.SaveChangesAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Secrets_have_256_bits_and_only_their_hash_and_prefix_are_stored()
    {
        var (_, name) = await NewReaderAsync("alpha");
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        var secrets = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var created = await (await client.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "k" + i })).Content.ReadFromJsonAsync<JsonElement>();
            secrets.Add(created.GetProperty("secret").GetString()!);
        }
        Assert.All(secrets, s => Assert.Matches(SecretFormat(), s));
        Assert.All(secrets, s => Assert.Equal(32, Convert.FromBase64String(s[4..].Replace('-', '+').Replace('_', '/') + "=").Length));
        Assert.Equal(3, secrets.Distinct().Count());

        using var scope = fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        foreach (var secret in secrets)
        {
            var prefix = secret[..12];
            var stored = await db.ApiKeys.AsNoTracking().SingleAsync(k => k.Prefix == prefix);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret))), stored.Hash);
            Assert.DoesNotContain(secret, JsonSerializer.Serialize(stored), StringComparison.Ordinal);
            Assert.DoesNotContain(secret[12..], JsonSerializer.Serialize(stored), StringComparison.Ordinal);
        }
        // Listing keys never returns secrets.
        var list = await client.GetStringAsync("/api/v1/account/api-keys");
        Assert.All(secrets, s => Assert.DoesNotContain(s[12..], list, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Keys_are_accepted_in_both_headers_and_near_misses_are_rejected()
    {
        var (id, _) = await NewReaderAsync("alpha");
        var secret = await fixture.CreateKeyAsync(id);
        Assert.Equal(["alpha"], await ProjectsAsync(fixture.CreateKeyClient(secret)));
        var bearer = fixture.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secret);
        Assert.Equal(["alpha"], await ProjectsAsync(bearer));

        // Same prefix (database lookup) but a different secret: the hash comparison rejects it.
        var lastChar = secret[^1] == 'A' ? 'B' : 'A';
        foreach (var wrong in new[] { secret[..^1] + lastChar, secret[..12] + new string('x', 43), secret + "x", secret[..20], "cix_" + new string('a', 300) })
            Assert.Equal(["<401>"], await ProjectsAsync(fixture.CreateKeyClient(wrong)));
    }

    [Fact]
    public async Task Expired_and_revoked_keys_are_rejected_and_use_is_tracked()
    {
        var (id, _) = await NewReaderAsync("alpha");
        var secret = await fixture.CreateKeyAsync(id);
        var client = fixture.CreateKeyClient(secret);
        Assert.Equal(["alpha"], await ProjectsAsync(client));
        var prefix = secret[..12];
        using (var scope = fixture.Services.CreateScope())
            Assert.NotNull((await scope.ServiceProvider.GetRequiredService<IIdentityDb>().ApiKeys.AsNoTracking().SingleAsync(k => k.Prefix == prefix)).LastUsedAt);

        await UpdateKeyAsync(secret, k => k.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1));
        Assert.Equal(["<401>"], await ProjectsAsync(client));
        await UpdateKeyAsync(secret, k => { k.ExpiresAt = DateTimeOffset.UtcNow.AddDays(1); k.RevokedAt = DateTimeOffset.UtcNow; });
        Assert.Equal(["<401>"], await ProjectsAsync(client));
    }

    [Fact]
    public async Task Key_expiry_and_name_are_validated()
    {
        var (_, name) = await NewReaderAsync();
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        foreach (var body in new object[] { new { name = "x", expiresInDays = 0 }, new { name = "x", expiresInDays = 3651 }, new { name = " ", expiresInDays = 1 } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/v1/account/api-keys", body)).StatusCode);
        var created = await client.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "short-lived", expiresInDays = 1 });
        var expires = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("expiresAt").GetDateTimeOffset();
        Assert.InRange(expires, DateTimeOffset.UtcNow.AddHours(23), DateTimeOffset.UtcNow.AddHours(25));
    }

    [Fact]
    public async Task Disabled_or_locked_out_owners_lose_access_through_their_keys()
    {
        var (disabledId, disabledName) = await NewReaderAsync("alpha");
        var disabledKey = fixture.CreateKeyClient(await fixture.CreateKeyAsync(disabledId));
        Assert.Equal(["alpha"], await ProjectsAsync(disabledKey));
        using (var scope = fixture.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(WebTestFactory.Admin, disabledId, disabledName, null, false, Roles.Reader, CancellationToken.None);
        Assert.Equal(["<401>"], await ProjectsAsync(disabledKey));
        Assert.Equal(HttpStatusCode.Unauthorized, (await disabledKey.PostAsJsonAsync("/mcp", new { jsonrpc = "2.0", id = 1, method = "tools/list" })).StatusCode);

        var (lockedId, _) = await NewReaderAsync("alpha");
        var lockedKey = fixture.CreateKeyClient(await fixture.CreateKeyAsync(lockedId));
        Assert.Equal(["alpha"], await ProjectsAsync(lockedKey));
        using (var scope = fixture.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.SetLockoutEndDateAsync((await users.FindByIdAsync(lockedId))!, DateTimeOffset.UtcNow.AddMinutes(15));
            scope.ServiceProvider.GetRequiredService<AccessScopeResolver>().Invalidate(lockedId);
        }
        var locked = await ProjectsAsync(lockedKey);
        Assert.DoesNotContain("alpha", locked);
        Assert.NotEqual(HttpStatusCode.OK, (await lockedKey.GetAsync("/api/v1/projects/alpha")).StatusCode);
    }

    [Fact]
    public async Task Keys_of_demoted_administrators_lose_the_unrestricted_project_access()
    {
        var name = "key-admin-" + Guid.NewGuid().ToString("N")[..8];
        var adminId = await fixture.CreateUserAsync(name, Roles.Administrator);
        var key = fixture.CreateKeyClient(await fixture.CreateKeyAsync(adminId));
        Assert.Equal(["alpha", "beta"], (await ProjectsAsync(key)).Order());
        using (var scope = fixture.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(WebTestFactory.Admin, adminId, name, null, true, Roles.Reader, CancellationToken.None);
        Assert.Empty(await ProjectsAsync(key));
        await fixture.GrantAsync("beta", PrincipalType.User, adminId, AccessLevel.Read);
        Assert.Equal(["beta"], await ProjectsAsync(key));
    }

    [Fact]
    public async Task Project_scoped_keys_are_intersected_with_the_owners_current_grants()
    {
        var (id, _) = await NewReaderAsync();
        var alphaGrant = await fixture.GrantAsync("alpha", PrincipalType.User, id, AccessLevel.Read);
        var betaGrant = await fixture.GrantAsync("beta", PrincipalType.User, id, AccessLevel.Read);
        var both = fixture.CreateKeyClient(await fixture.CreateKeyAsync(id, ["alpha", "beta"]));
        var onlyBeta = fixture.CreateKeyClient(await fixture.CreateKeyAsync(id, ["beta"]));
        var unrestricted = fixture.CreateKeyClient(await fixture.CreateKeyAsync(id));
        Assert.Equal(["alpha", "beta"], (await ProjectsAsync(both)).Order());
        Assert.Equal(["beta"], await ProjectsAsync(onlyBeta));

        await fixture.RevokeAsync(betaGrant);
        Assert.Equal(["alpha"], await ProjectsAsync(both));
        Assert.Empty(await ProjectsAsync(onlyBeta)); // never widened to the owner's remaining projects
        Assert.Equal(HttpStatusCode.NotFound, (await onlyBeta.GetAsync("/api/v1/projects/alpha")).StatusCode);
        Assert.Equal(["alpha"], await ProjectsAsync(unrestricted));
        await fixture.RevokeAsync(alphaGrant);
        Assert.Empty(await ProjectsAsync(both));
        Assert.Empty(await ProjectsAsync(unrestricted));
    }

    [Fact]
    public async Task Users_cannot_revoke_or_list_other_users_keys()
    {
        var (ownerId, _) = await NewReaderAsync("alpha");
        var ownerKey = await fixture.CreateKeyAsync(ownerId);
        Guid keyId;
        var prefix = ownerKey[..12];
        using (var scope = fixture.Services.CreateScope())
            keyId = (await scope.ServiceProvider.GetRequiredService<IIdentityDb>().ApiKeys.AsNoTracking().SingleAsync(k => k.Prefix == prefix)).Id;

        var (_, otherName) = await NewReaderAsync();
        var other = await fixture.LoginAsync(otherName, WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync($"/api/v1/account/api-keys/{keyId}")).StatusCode);
        Assert.DoesNotContain(keyId.ToString(), await other.GetStringAsync("/api/v1/account/api-keys?all=true"), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["alpha"], await ProjectsAsync(fixture.CreateKeyClient(ownerKey)));

        // An API key cannot manage keys either (not even its own).
        var keyClient = fixture.CreateKeyClient(ownerKey);
        Assert.Equal(HttpStatusCode.Forbidden, (await keyClient.DeleteAsync($"/api/v1/account/api-keys/{keyId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await keyClient.GetAsync("/api/v1/account/api-keys")).StatusCode);
    }
}
