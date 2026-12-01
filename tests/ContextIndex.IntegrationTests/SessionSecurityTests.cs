// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>Administrator rights come from the database, sessions are re-validated and interactive policies only accept cookies.</summary>
public sealed class SessionSecurityTests : IClassFixture<SessionSecurityTests.Fixture>
{
    private readonly Fixture fixture;

    public SessionSecurityTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:Security:SessionRevalidationInterval"] = "00:00:01",
        };

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    private async Task<(string Id, string Name)> NewUserAsync(string role)
    {
        var name = role.ToLowerInvariant() + "-" + Guid.NewGuid().ToString("N")[..6];
        return (await fixture.CreateUserAsync(name, role), name);
    }

    private async Task UpdateUserAsync(string userId, bool enabled, string role)
    {
        using var scope = fixture.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserService>();
        await users.UpdateAsync(WebTestFactory.Admin, userId, "x", null, enabled, role, CancellationToken.None);
    }

    [Fact]
    public async Task Demoted_administrator_loses_admin_api_access()
    {
        var (id, name) = await NewUserAsync(Roles.Administrator);
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/settings")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/audit")).StatusCode);

        await UpdateUserAsync(id, enabled: true, Roles.Reader);
        // Immediately: the administrator check is resolved from the database, not from the cookie's role claims.
        Assert.NotEqual(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/settings")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/v1/admin/settings", new { })).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/embedding-profiles")).StatusCode);
        Assert.NotEqual(HttpStatusCode.Accepted, (await client.PostAsync("/api/v1/admin/models/x/download", null)).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/audit")).StatusCode);

        // After the re-validation interval the changed security stamp invalidates the cookie itself.
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/manage/projects")).StatusCode);
    }

    [Fact]
    public async Task Disabled_administrator_loses_access()
    {
        var (id, name) = await NewUserAsync(Roles.Administrator);
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/users")).StatusCode);
        await UpdateUserAsync(id, enabled: false, Roles.Administrator);
        Assert.NotEqual(HttpStatusCode.OK, (await client.GetAsync("/api/v1/admin/users")).StatusCode);
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Circuit_revalidation_rejects_changed_disabled_or_demoted_users()
    {
        var (id, name) = await NewUserAsync(Roles.Administrator);
        ClaimsPrincipal principal;
        using (var scope = fixture.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            principal = await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>().CreateUserPrincipalAsync((await users.FindByIdAsync(id))!);
        }
        Assert.True(await ValidateAsync(principal));
        await UpdateUserAsync(id, enabled: true, Roles.Maintainer);
        Assert.False(await ValidateAsync(principal));
        Assert.Equal(TimeSpan.FromSeconds(1), SessionSecurity.RevalidationInterval(fixture.Services.GetRequiredService<IConfiguration>()));
    }

    [Fact]
    public async Task Changing_the_own_password_ends_every_session_of_the_account_including_the_current_one()
    {
        // The profile page says so (ChangePasswordHint): the new security stamp signs out every cookie and circuit within the interval.
        var (id, name) = await NewUserAsync(Roles.Reader);
        var current = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        var other = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        ClaimsPrincipal principal;
        using (var scope = fixture.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            principal = await scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>().CreateUserPrincipalAsync((await users.FindByIdAsync(id))!);
        }
        Assert.Equal(HttpStatusCode.OK, (await current.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.GetAsync("/api/v1/projects")).StatusCode);
        Assert.True(await ValidateAsync(principal));

        using (var scope = fixture.Services.CreateScope())
        {
            var self = new AccessScope { IsAuthenticated = true, UserId = id, DisplayName = name };
            await scope.ServiceProvider.GetRequiredService<UserService>().ChangeOwnPasswordAsync(self, WebTestFactory.UserPassword, "Changed-password-71", CancellationToken.None);
        }

        Assert.False(await ValidateAsync(principal));
        await Task.Delay(TimeSpan.FromSeconds(1.5));
        Assert.Equal(HttpStatusCode.Unauthorized, (await current.GetAsync("/api/v1/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task A_circuit_that_outlives_its_host_is_not_signed_out_once_the_host_has_stopped()
    {
        var factory = new WebTestFactory();
        var id = await factory.EnsureAdminAsync();
        // The circuit's scope: disconnected circuits are retained beyond the host (in-process restart, test processes with many hosts).
        var circuit = factory.Services.CreateScope();
        var users = circuit.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var principal = await circuit.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>().CreateUserPrincipalAsync((await users.FindByIdAsync(id))!);
        var provider = Assert.IsType<IdentityRevalidatingAuthenticationStateProvider>(circuit.ServiceProvider.GetRequiredService<AuthenticationStateProvider>());
        Assert.True(await provider.RevalidateAsync(principal, CancellationToken.None));

        await factory.DisposeAsync();
        // The host's services are gone: the check itself fails, the periodic revalidation skips it instead of logging an error every interval
        // and signing the circuit out.
        await Assert.ThrowsAsync<ObjectDisposedException>(() => provider.IsValidAsync(principal, CancellationToken.None));
        Assert.True(await provider.RevalidateAsync(principal, CancellationToken.None));
    }

    private async Task<bool> ValidateAsync(ClaimsPrincipal principal)
    {
        using var scope = fixture.Services.CreateScope();
        var provider = Assert.IsType<IdentityRevalidatingAuthenticationStateProvider>(scope.ServiceProvider.GetRequiredService<AuthenticationStateProvider>());
        return await provider.IsValidAsync(principal, CancellationToken.None);
    }

    [Theory]
    [InlineData("cookie", true)]
    [InlineData("oauth", false)]
    [InlineData("api_key", false)]
    [InlineData(null, false)]
    public async Task Interactive_policies_only_accept_cookie_sessions(string? authMethod, bool expected)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, "u"), new(ClaimTypes.Role, Roles.Administrator) };
        if (authMethod is not null) claims.Add(new Claim(ContextIndexClaims.AuthMethod, authMethod));
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test", ClaimTypes.Name, ClaimTypes.Role));
        var authorization = fixture.Services.GetRequiredService<IAuthorizationService>();
        foreach (var policy in new[] { Policies.Interactive, Policies.Manage, Policies.Administrator })
            Assert.Equal(expected, (await authorization.AuthorizeAsync(principal, policy)).Succeeded);
        Assert.True((await authorization.AuthorizeAsync(principal, Policies.KnowledgeRead)).Succeeded);
    }

    [Fact]
    public async Task Logout_requires_the_antiforgery_token()
    {
        var (_, name) = await NewUserAsync(Roles.Reader);
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsync("/account/logout", new FormUrlEncodedContent([]))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects")).StatusCode);

        var token = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/profile");
        var logout = await client.PostAsync("/account/logout", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/projects")).StatusCode);
    }

    [Fact]
    public async Task Cookie_requests_without_the_csrf_header_are_rejected()
    {
        var (_, name) = await NewUserAsync(Roles.Reader);
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        client.DefaultRequestHeaders.Remove("X-Requested-With");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "k" })).StatusCode);
        client.DefaultRequestHeaders.Add("X-Requested-With", "ContextIndex");
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync("/api/v1/account/api-keys", new { name = "k" })).StatusCode);
    }

    [Fact]
    public async Task Statistics_of_readers_cover_only_their_projects_and_hide_storage_details()
    {
        var (id, name) = await NewUserAsync(Roles.Reader);
        var client = await fixture.LoginAsync(name, WebTestFactory.UserPassword);
        var stats = await client.GetFromJsonAsync<JsonElement>("/api/v1/reports/statistics");
        Assert.Equal(0, stats.GetProperty("projects").GetInt32());
        Assert.DoesNotContain(fixture.DataDirectory, stats.GetProperty("storageDescription").GetString() ?? "", StringComparison.OrdinalIgnoreCase);
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var adminStats = await admin.GetFromJsonAsync<JsonElement>("/api/v1/reports/statistics");
        Assert.Contains("contextindex.db", adminStats.GetProperty("storageDescription").GetString() ?? "", StringComparison.OrdinalIgnoreCase);
        _ = id;
    }
}
