// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Local accounts: password policy, lockout after five failures (with the loopback exemption of local mode only),
/// disabled accounts and antiforgery-protected sign-in forms.
/// </summary>
public sealed class AuthenticationSecurityTests : IClassFixture<AuthenticationSecurityTests.Fixture>
{
    private const string WrongPassword = "not-the-right-password";
    private readonly Fixture fixture;

    public AuthenticationSecurityTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public CountingPasswordHasher Hasher { get; } = new();

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.AddSingleton<IPasswordHasher<ApplicationUser>>(Hasher);
        }
    }

    /// <summary>The default hasher, counting password verifications.</summary>
    public sealed class CountingPasswordHasher : IPasswordHasher<ApplicationUser>
    {
        private readonly PasswordHasher<ApplicationUser> inner = new();
        private int verifications;
        public int Verifications => Volatile.Read(ref verifications);
        public string HashPassword(ApplicationUser user, string password) => inner.HashPassword(user, password);

        public PasswordVerificationResult VerifyHashedPassword(ApplicationUser user, string hashedPassword, string providedPassword)
        {
            Interlocked.Increment(ref verifications);
            return inner.VerifyHashedPassword(user, hashedPassword, providedPassword);
        }
    }

    [Fact]
    public async Task Unknown_user_names_cost_a_password_check_like_existing_ones()
    {
        var before = fixture.Hasher.Verifications;
        var response = await WebTestFactory.PostLoginAsync(fixture.CreateClientFrom("203.0.113.31"), "nobody-" + Guid.NewGuid().ToString("N")[..8], WrongPassword);
        Assert.Contains("error=invalid", Location(response), StringComparison.Ordinal);
        Assert.True(fixture.Hasher.Verifications > before, "no password check for an unknown user name");
    }

    [Fact]
    public async Task Wrong_current_passwords_of_password_changes_are_limited_per_account()
    {
        var (id, name) = await NewUserAsync();
        var self = new AccessScope { IsAuthenticated = true, UserId = id, DisplayName = name };
        using var scope = fixture.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserService>();
        for (var i = 0; i < 5; i++)
        {
            var wrong = await Assert.ThrowsAsync<ValidationException>(() => users.ChangeOwnPasswordAsync(self, WrongPassword, "Another-password-44", CancellationToken.None));
            Assert.True(wrong.Errors.ContainsKey("currentPassword"));
        }
        // Even the right current password is refused until the window has passed.
        var throttled = await Assert.ThrowsAsync<ValidationException>(() =>
            users.ChangeOwnPasswordAsync(self, WebTestFactory.UserPassword, "Another-password-44", CancellationToken.None));
        Assert.Equal(ContextIndex.Core.Text.ServiceMessages.PasswordChangeThrottled, Assert.Single(throttled.Errors["currentPassword"]));
        Assert.Contains("user.password-change-failed", await AuditActionsAsync(id));
    }

    private async Task<(string Id, string Name)> NewUserAsync()
    {
        var name = "user-" + Guid.NewGuid().ToString("N")[..8];
        return (await fixture.CreateUserAsync(name, Roles.Reader), name);
    }

    private static string Location(HttpResponseMessage response) => response.Headers.Location?.OriginalString ?? "";

    private async Task<ApplicationUser> LoadAsync(string id)
    {
        using var scope = fixture.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(id))!;
    }

    private async Task<List<string>> AuditActionsAsync(string userId)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.Where(a => a.ActorId == userId).Select(a => a.Action).ToListAsync();
    }

    [Theory]
    [InlineData("elevenchars", false)]          // 11 characters
    [InlineData("aaaaaaaaaaaa", false)]         // 12 characters, 1 distinct
    [InlineData("abcabcabcabc", false)]         // 12 characters, 3 distinct
    [InlineData("abcdabcdabcd", true)]          // 12 characters, 4 distinct
    [InlineData("correct horse battery staple", true)]
    public async Task Passwords_need_twelve_characters_and_four_distinct_characters(string password, bool accepted)
    {
        using var scope = fixture.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserService>();
        var name = "policy-" + Guid.NewGuid().ToString("N")[..8];
        var create = () => users.CreateAsync(WebTestFactory.Admin, name, name, null, password, Roles.Reader, CancellationToken.None);
        if (accepted) Assert.Equal(name, (await create()).UserName);
        // Password rule violations are reported on the password field (the UI shows them there).
        else Assert.Contains("password", (await Assert.ThrowsAsync<ValidationException>(create)).Errors["password"].Single(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Five_failed_sign_ins_from_a_remote_client_lock_the_account_for_fifteen_minutes()
    {
        var (id, name) = await NewUserAsync();
        var client = fixture.CreateClientFrom("203.0.113.20");
        for (var i = 1; i <= 4; i++)
            Assert.Contains("error=invalid", Location(await WebTestFactory.PostLoginAsync(client, name, WrongPassword)), StringComparison.Ordinal);
        Assert.Contains("error=locked", Location(await WebTestFactory.PostLoginAsync(client, name, WrongPassword)), StringComparison.Ordinal);

        // The correct password does not help while the account is locked.
        Assert.Contains("error=locked", Location(await WebTestFactory.PostLoginAsync(client, name, WebTestFactory.UserPassword)), StringComparison.Ordinal);
        var user = await LoadAsync(id);
        Assert.InRange(user.LockoutEnd!.Value, DateTimeOffset.UtcNow.AddMinutes(14), DateTimeOffset.UtcNow.AddMinutes(16));
        var actions = await AuditActionsAsync(id);
        Assert.Equal(4, actions.Count(a => a == "login.failed"));
        Assert.Equal(2, actions.Count(a => a == "login.locked-out"));
        Assert.DoesNotContain("login.succeeded", actions);
    }

    /// <summary>An administrator's password reset (Users &amp; Access) ends a lockout like <c>contextindex reset-password</c> and is audited.</summary>
    [Fact]
    public async Task A_password_reset_by_an_administrator_ends_the_lockout()
    {
        var (id, name) = await NewUserAsync();
        var client = fixture.CreateClientFrom("203.0.113.22");
        for (var i = 0; i < 5; i++) await WebTestFactory.PostLoginAsync(client, name, WrongPassword);
        Assert.True((await LoadAsync(id)).LockoutEnd > DateTimeOffset.UtcNow);

        const string newPassword = "Reset-by-admin-55";
        using (var scope = fixture.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<UserService>().ResetPasswordAsync(WebTestFactory.Admin, id, newPassword, CancellationToken.None);
        var user = await LoadAsync(id);
        Assert.False(user.LockoutEnd > DateTimeOffset.UtcNow);
        Assert.Equal(0, user.AccessFailedCount);
        Assert.Equal("/", Location(await WebTestFactory.PostLoginAsync(client, name, newPassword)));

        using var check = fixture.Services.CreateScope();
        Assert.Single(await check.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents
            .Where(a => a.Target == name && a.Action == "user.password-reset").ToListAsync());
    }

    /// <summary>Users &amp; Access → Unlock: administrators only, ends the lockout without touching the password, audited as user.unlocked.</summary>
    [Fact]
    public async Task An_administrator_can_unlock_a_locked_out_account()
    {
        var (id, name) = await NewUserAsync();
        var client = fixture.CreateClientFrom("203.0.113.23");
        for (var i = 0; i < 5; i++) await WebTestFactory.PostLoginAsync(client, name, WrongPassword);
        Assert.True((await LoadAsync(id)).LockoutEnd > DateTimeOffset.UtcNow);

        using (var scope = fixture.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<UserService>();
            Assert.True((await service.ListAsync(WebTestFactory.Admin, CancellationToken.None)).Single(u => u.Id == id).IsLockedOut);
            var reader = new AccessScope { IsAuthenticated = true, UserId = id, DisplayName = name };
            await Assert.ThrowsAsync<AccessDeniedException>(() => service.UnlockAsync(reader, id, CancellationToken.None));
            await Assert.ThrowsAsync<NotFoundException>(() => service.UnlockAsync(WebTestFactory.Admin, "no-such-user", CancellationToken.None));
            Assert.True((await LoadAsync(id)).LockoutEnd > DateTimeOffset.UtcNow);

            await service.UnlockAsync(WebTestFactory.Admin, id, CancellationToken.None);
            Assert.False((await service.ListAsync(WebTestFactory.Admin, CancellationToken.None)).Single(u => u.Id == id).IsLockedOut);
        }
        var user = await LoadAsync(id);
        Assert.False(user.LockoutEnd > DateTimeOffset.UtcNow);
        Assert.Equal(0, user.AccessFailedCount);
        // The password is unchanged: the user signs in with it right away.
        Assert.Equal("/", Location(await WebTestFactory.PostLoginAsync(client, name, WebTestFactory.UserPassword)));

        using var check = fixture.Services.CreateScope();
        var audit = Assert.Single(await check.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents
            .Where(a => a.Target == name && a.Action == "user.unlocked").ToListAsync());
        Assert.Equal(WebTestFactory.Admin.DisplayName, audit.Actor);
    }

    [Fact]
    public async Task Direct_loopback_sign_ins_in_local_mode_are_never_locked_out()
    {
        var (id, name) = await NewUserAsync();
        var client = fixture.CreateClientFrom("127.0.0.1", "localhost");
        for (var i = 0; i < 8; i++)
            Assert.Contains("error=invalid", Location(await WebTestFactory.PostLoginAsync(client, name, WrongPassword)), StringComparison.Ordinal);
        var success = await WebTestFactory.PostLoginAsync(client, name, WebTestFactory.UserPassword);
        Assert.Equal("/", Location(success));
        Assert.Null((await LoadAsync(id)).LockoutEnd);
    }

    [Theory]
    [InlineData("X-Forwarded-For")]
    [InlineData("Forwarded")]
    [InlineData("X-Forwarded-Host")]
    public async Task Loopback_requests_relayed_by_a_proxy_are_not_exempt_from_lockout(string header)
    {
        var (_, name) = await NewUserAsync();
        var client = fixture.CreateClientFrom("127.0.0.1", "localhost");
        client.DefaultRequestHeaders.TryAddWithoutValidation(header, header == "Forwarded" ? "for=203.0.113.7" : "203.0.113.7");
        for (var i = 0; i < 4; i++) await WebTestFactory.PostLoginAsync(client, name, WrongPassword);
        Assert.Contains("error=locked", Location(await WebTestFactory.PostLoginAsync(client, name, WrongPassword)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disabled_accounts_cannot_sign_in_and_the_attempt_is_audited()
    {
        var (id, name) = await NewUserAsync();
        using (var scope = fixture.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<UserService>().UpdateAsync(WebTestFactory.Admin, id, name, null, false, Roles.Reader, CancellationToken.None);
        var response = await WebTestFactory.PostLoginAsync(fixture.CreateClientFrom("127.0.0.1"), name, WebTestFactory.UserPassword);
        Assert.Contains("error=invalid", Location(response), StringComparison.Ordinal);
        using var check = fixture.Services.CreateScope();
        Assert.Contains(check.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents,
            a => a.Actor == name && a.Action == "login.failed" && !a.Success);
    }

    [Theory]
    [InlineData("/account/login")]
    [InlineData("/account/setup")]
    [InlineData("/account/logout")]
    public async Task Account_forms_without_the_antiforgery_token_are_rejected(string path)
    {
        var (_, name) = await NewUserAsync();
        var client = fixture.CreateClientFrom("127.0.0.1");
        var response = await client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["userName"] = name, ["password"] = WebTestFactory.UserPassword, ["confirmPassword"] = WebTestFactory.UserPassword, ["returnUrl"] = "/",
        }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }

    [Theory]
    [InlineData("https://evil.example/phish", "/")]
    [InlineData("//evil.example/phish", "/")]
    [InlineData("/\\evil.example/phish", "/")]
    [InlineData("/projects", "/projects")]
    public async Task Sign_in_only_redirects_to_local_urls(string returnUrl, string expected)
    {
        var (_, name) = await NewUserAsync();
        var client = fixture.CreateClientFrom("127.0.0.1");
        var token = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/login");
        var response = await client.PostAsync("/account/login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["userName"] = name, ["password"] = WebTestFactory.UserPassword, ["returnUrl"] = returnUrl,
        }));
        Assert.Equal(expected, Location(response));
    }
}

/// <summary>Central mode without a public base URL: the OAuth server does not take its issuer from the Host header, it refuses instead.</summary>
public sealed class CentralModeOAuthIssuerTests
{
    private sealed class Factory(string? publicBaseUrl) : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:DeploymentMode"] = "Central", ["ContextIndex:PublicBaseUrl"] = publicBaseUrl, ["ContextIndex:AllowInsecureHttp"] = "true",
        };
    }

    [Fact]
    public async Task Oauth_endpoints_are_refused_until_a_public_base_url_is_configured()
    {
        await using (var unconfigured = new Factory(null))
        {
            await unconfigured.InitializeDatabaseAsync();
            var client = unconfigured.CreateClientFrom("203.0.113.40", "attacker.example");
            var metadata = await client.GetAsync("/.well-known/oauth-authorization-server");
            Assert.Equal(HttpStatusCode.ServiceUnavailable, metadata.StatusCode);
            Assert.Contains("PublicBaseUrl", await metadata.Content.ReadAsStringAsync(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PostAsync("/connect/token", new FormUrlEncodedContent([]))).StatusCode);
        }
        await using var configured = new Factory("https://contextindex.example.org");
        await configured.InitializeDatabaseAsync();
        var json = await configured.CreateClientFrom("203.0.113.40", "attacker.example").GetStringAsync("/.well-known/oauth-authorization-server");
        Assert.Contains("https://contextindex.example.org/", json, StringComparison.Ordinal);
        Assert.DoesNotContain("attacker.example", json, StringComparison.Ordinal);
    }
}

/// <summary>Central mode: the loopback lockout exemption does not apply (requests may arrive through a local proxy).</summary>
public sealed class CentralModeAuthenticationTests : IClassFixture<CentralModeAuthenticationTests.Fixture>
{
    private readonly Fixture fixture;

    public CentralModeAuthenticationTests(Fixture fixture) => this.fixture = fixture;

    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:DeploymentMode"] = "Central",
        };

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    [Fact]
    public async Task Loopback_sign_ins_are_locked_out_in_central_mode()
    {
        var name = "central-" + Guid.NewGuid().ToString("N")[..8];
        await fixture.CreateUserAsync(name, Roles.Reader);
        var client = fixture.CreateClientFrom("127.0.0.1", "localhost", "https://localhost");
        for (var i = 0; i < 4; i++) await WebTestFactory.PostLoginAsync(client, name, "not-the-right-password");
        var locked = await WebTestFactory.PostLoginAsync(client, name, "not-the-right-password");
        Assert.Contains("error=locked", locked.Headers.Location?.OriginalString ?? "", StringComparison.Ordinal);
    }
}

/// <summary>
/// <c>contextindex unlock</c> and <c>contextindex reset-password</c> (direct access to the data directory): they clear a
/// lockout, apply the same password policy as the web host, sign out existing sessions, are audited and keep the Data
/// Protection key ring encrypted at rest.
/// </summary>
public sealed class CliAccountRecoveryTests
{
    private const string OriginalPassword = "Original-password-1";

    [Fact]
    public async Task Unlock_and_reset_password_clear_the_lockout_enforce_the_policy_and_are_audited()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var userId = await env.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<SetupService>().EnsureRolesAsync();
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var user = new ApplicationUser { UserName = "locked-user", DisplayName = "Locked" };
            Assert.True((await users.CreateAsync(user, OriginalPassword)).Succeeded);
            await users.AddToRoleAsync(user, Roles.Reader);
            return user.Id;
        });
        await LockAsync(env, userId);

        var unlock = await CliRunner.RunAsync(env.DataDirectory, null, "unlock", "locked-user");
        Assert.True(unlock.ExitCode == 0, unlock.Error);
        var unlocked = await LoadAsync(env, userId);
        Assert.False(unlocked.LockoutEnd > DateTimeOffset.UtcNow);
        Assert.Equal(0, unlocked.AccessFailedCount);

        await LockAsync(env, userId);
        var stamp = (await LoadAsync(env, userId)).SecurityStamp;
        var weak = await CliRunner.RunAsync(env.DataDirectory, new Dictionary<string, string> { ["CONTEXTINDEX_ADMIN_PASSWORD"] = "aaaaaaaaaaaa" },
            "reset-password", "locked-user");
        Assert.NotEqual(0, weak.ExitCode);
        Assert.True(await CheckPasswordAsync(env, userId, OriginalPassword), "A password violating the policy was accepted.");

        const string newPassword = "A-new-password-2";
        var reset = await CliRunner.RunAsync(env.DataDirectory, new Dictionary<string, string> { ["CONTEXTINDEX_ADMIN_PASSWORD"] = newPassword },
            "reset-password", "locked-user");
        Assert.True(reset.ExitCode == 0, reset.Error);
        var after = await LoadAsync(env, userId);
        Assert.False(after.LockoutEnd > DateTimeOffset.UtcNow);
        Assert.NotEqual(stamp, after.SecurityStamp); // existing cookies and circuits are invalidated
        Assert.True(await CheckPasswordAsync(env, userId, newPassword));
        Assert.False(await CheckPasswordAsync(env, userId, OriginalPassword));
        Assert.DoesNotContain(newPassword, reset.Output + reset.Error, StringComparison.Ordinal);

        var audit = await env.WithScopeAsync(sp => sp.GetRequiredService<IIdentityDb>().AuditEvents.Where(a => a.Target == "locked-user").ToListAsync());
        // Attributed to the operating-system user who ran the command, on the cli channel.
        Assert.Contains(audit, a => a.Action == "user.unlocked" && a.Actor == "cli:" + Environment.UserName && a.Channel == "cli");
        Assert.Single(audit, a => a.Action == "user.password-reset" && a.Actor == "cli:" + Environment.UserName && a.Channel == "cli");

        // The password-reset token created the installation's first Data Protection key: it must be encrypted at rest.
        if (OperatingSystem.IsWindows())
        {
            var keys = Directory.GetFiles(Path.Combine(env.DataDirectory, "keys"), "key-*.xml");
            Assert.NotEmpty(keys);
            Assert.All(keys, k => DataProtectionKeyTests.AssertEncryptedKey(File.ReadAllText(k), "DpapiXmlDecryptor"));
        }
    }

    private static Task LockAsync(TestEnvironment env, string userId) => env.WithScopeAsync(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(userId))!;
        await users.SetLockoutEnabledAsync(user, true);
        await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(15));
        for (var i = 0; i < 3; i++) await users.AccessFailedAsync(user);
        return 0;
    });

    private static Task<ApplicationUser> LoadAsync(TestEnvironment env, string userId) =>
        env.WithScopeAsync(async sp => (await sp.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(userId))!);

    private static Task<bool> CheckPasswordAsync(TestEnvironment env, string userId, string password) => env.WithScopeAsync(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        return await users.CheckPasswordAsync((await users.FindByIdAsync(userId))!, password);
    });
}
