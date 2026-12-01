// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Text.RegularExpressions;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Notifications;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Recovery codes: format and storage (hashes only), one use per code, the same answer for unknown accounts and wrong codes, limits per
/// account, accounts of an identity provider, the "save your codes" gate after sign-in, and the administrator and self-service paths.
/// </summary>
public sealed class PasswordRecoveryTests
{
    private const string NewPassword = "Brand-New-Password-77";

    [Fact]
    public void Codes_have_ten_characters_of_the_alphabet_in_two_groups_and_normalize_case_spaces_and_dashes()
    {
        var codes = Enumerable.Range(0, 200).Select(_ => RecoveryCodeFormat.NewCode()).ToList();
        Assert.All(codes, c => Assert.Matches("^[a-km-np-z2-9]{5}-[a-km-np-z2-9]{5}$", c));
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.Equal("abcdefgh23", RecoveryCodeFormat.Normalize(" ABCDE-fgh23 "));
        Assert.Equal("abcdefgh23", RecoveryCodeFormat.Normalize("abcde fgh23"));
        Assert.Null(RecoveryCodeFormat.Normalize("abcde-fgh2"));
        Assert.Null(RecoveryCodeFormat.Normalize("abcde-fgh0l"));
        Assert.Null(RecoveryCodeFormat.Normalize(null));
    }

    private static async Task<(ApplicationUser User, RecoveryCodeSet Codes)> UserWithCodesAsync(WebTestFactory factory, string name = "alice")
    {
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync(name, Roles.Reader);
        using var scope = factory.Services.CreateScope();
        var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(id))!;
        var set = await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().GenerateAsync(user, CancellationToken.None);
        return (user, set);
    }

    private static async Task<PasswordRecoveryResult> RedeemAsync(WebTestFactory factory, string user, string code, string password = NewPassword)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().RedeemAsync(user, code, password, CancellationToken.None);
    }

    [Fact]
    public async Task Only_password_hashes_of_the_codes_are_stored()
    {
        await using var factory = new WebTestFactory();
        var (user, set) = await UserWithCodesAsync(factory);
        Assert.Equal(10, set.Codes.Count);
        using var scope = factory.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().RecoveryCodes.AsNoTracking().Where(c => c.UserId == user.Id).ToListAsync();
        Assert.Equal(10, rows.Count);
        Assert.All(rows, r => Assert.Equal(set.BatchId, r.BatchId));
        foreach (var code in set.Codes)
        {
            Assert.DoesNotContain(rows, r => r.Hash.Contains(code, StringComparison.OrdinalIgnoreCase) || r.Hash.Contains(code.Replace("-", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase));
        }
        // ASP.NET Core Identity's password hash format (version 3: PBKDF2 with a salt per hash).
        Assert.All(rows, r => Assert.Equal(0x01, Convert.FromBase64String(r.Hash)[0]));
        Assert.Equal(10, rows.Select(r => r.Hash).Distinct().Count());
    }

    [Fact]
    public async Task A_code_resets_the_password_once_ends_sessions_and_lockouts_and_is_audited_without_the_code()
    {
        await using var factory = new WebTestFactory();
        var (user, set) = await UserWithCodesAsync(factory);
        string stampBefore;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var tracked = (await users.FindByIdAsync(user.Id))!;
            await users.SetLockoutEndDateAsync(tracked, DateTimeOffset.UtcNow.AddMinutes(10));
            stampBefore = tracked.SecurityStamp!;
        }

        var result = await RedeemAsync(factory, "alice", set.Codes[3].ToUpperInvariant());
        Assert.Equal(PasswordRecoveryOutcome.Succeeded, result.Outcome);
        // The same code works only once.
        Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(factory, "alice", set.Codes[3], "Another-Password-88")).Outcome);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var after = (await users.FindByIdAsync(user.Id))!;
            Assert.True(await users.CheckPasswordAsync(after, NewPassword));
            Assert.NotEqual(stampBefore, after.SecurityStamp);
            Assert.False(await users.IsLockedOutAsync(after));
            var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
            Assert.Equal(9, await db.RecoveryCodes.CountAsync(c => c.UserId == user.Id && c.UsedAt == null));
            var audit = await db.AuditEvents.AsNoTracking().SingleAsync(a => a.Action == "user.recovery-code-used");
            Assert.Equal("alice", audit.Target);
            Assert.True(audit.Success);
            foreach (var code in set.Codes) Assert.DoesNotContain(code, audit.Details ?? "", StringComparison.OrdinalIgnoreCase);
        }
        // Administrators are notified like for other account changes.
        var notification = NotifyingAuditLog.ToNotification(new AuditEvent { Action = "user.recovery-code-used", Actor = "alice", Target = "alice" });
        Assert.NotNull(notification);
        Assert.Equal(ContextIndex.Core.Notifications.NotificationEventTypes.AdminChange, notification!.Type);
    }

    [Fact]
    public async Task Unknown_users_disabled_users_and_wrong_codes_get_the_same_answer_and_the_password_rules_apply_first()
    {
        await using var factory = new WebTestFactory();
        var (user, set) = await UserWithCodesAsync(factory);
        Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(factory, "nobody", set.Codes[0])).Outcome);
        Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(factory, "alice", "aaaaa-bbbbb")).Outcome);
        Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(factory, "alice", "not a code")).Outcome);
        var weak = await RedeemAsync(factory, "alice", set.Codes[0], "short");
        Assert.Equal(PasswordRecoveryOutcome.PasswordRejected, weak.Outcome);
        Assert.NotEmpty(weak.Errors);
        using (var scope = factory.Services.CreateScope())
        {
            // A rejected password does not use up the code.
            Assert.Equal(10, await scope.ServiceProvider.GetRequiredService<IIdentityDb>().RecoveryCodes.CountAsync(c => c.UserId == user.Id && c.UsedAt == null));
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var tracked = (await users.FindByIdAsync(user.Id))!;
            tracked.IsEnabled = false;
            await users.UpdateAsync(tracked);
        }
        Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(factory, "alice", set.Codes[0])).Outcome);
    }

    [Fact]
    public async Task Wrong_codes_are_limited_per_account()
    {
        await using var factory = new WebTestFactory();
        var name = "limited-" + Guid.NewGuid().ToString("N")[..6];
        var (_, set) = await UserWithCodesAsync(factory, name);
        for (var i = 0; i < 5; i++) Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(factory, name, "aaaaa-bbbbb")).Outcome);
        // Now even the right code is refused until the window has passed.
        Assert.Equal(PasswordRecoveryOutcome.Throttled, (await RedeemAsync(factory, name, set.Codes[0])).Outcome);
        factory.Services.GetRequiredService<AccountThrottles>().RecoveryCodes.Reset(name.ToUpperInvariant());
        Assert.Equal(PasswordRecoveryOutcome.Succeeded, (await RedeemAsync(factory, name, set.Codes[0])).Outcome);
    }

    [Fact]
    public async Task Each_host_counts_its_own_wrong_codes()
    {
        // The limits belong to the host, not to the process: they were static, so the hosts of one test run counted the wrong codes of
        // each other's "alice" and refused a right code as too many attempts.
        await using var first = new WebTestFactory();
        await UserWithCodesAsync(first, "dora");
        for (var i = 0; i < 5; i++) Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(first, "dora", "aaaaa-bbbbb")).Outcome);
        Assert.Equal(PasswordRecoveryOutcome.Throttled, (await RedeemAsync(first, "dora", "aaaaa-bbbbb")).Outcome);

        await using var second = new WebTestFactory();
        var (_, set) = await UserWithCodesAsync(second, "dora");
        Assert.Equal(PasswordRecoveryOutcome.Succeeded, (await RedeemAsync(second, "dora", set.Codes[0])).Outcome);
    }

    [Fact]
    public async Task Accounts_of_an_identity_provider_are_told_to_reset_the_password_there()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.CreateAsync(new ApplicationUser { UserName = "ext-abc-bob", DisplayName = "Bob", ExternalProvider = "oidc|https://idp.example", ExternalSubject = "bob" });
            var bob = (await users.FindByNameAsync("ext-abc-bob"))!;
            await Assert.ThrowsAsync<ValidationException>(() => scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().GenerateAsync(bob, CancellationToken.None));
        }
        Assert.Equal(PasswordRecoveryOutcome.ExternalAccount, (await RedeemAsync(factory, "ext-abc-bob", "aaaaa-bbbbb")).Outcome);
    }

    [Fact]
    public async Task Using_the_last_code_asks_for_a_new_set_at_the_next_sign_in()
    {
        await using var factory = new WebTestFactory();
        var (user, set) = await UserWithCodesAsync(factory);
        for (var i = 0; i < 10; i++)
            Assert.Equal(PasswordRecoveryOutcome.Succeeded, (await RedeemAsync(factory, "alice", set.Codes[i], NewPassword + i)).Outcome);
        using var scope = factory.Services.CreateScope();
        var status = await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().GetStatusAsync(user.Id, CancellationToken.None);
        Assert.Equal(0, status.Unused);
        Assert.True(status.Required);
    }

    private static async Task<string> CodesPageAsync(HttpClient client) => await (await client.GetAsync("/account/recovery-codes")).Content.ReadAsStringAsync();

    private static IReadOnlyList<string> CodesOf(string page) =>
        Regex.Matches(page, "data-testid=\"recovery-code\"[^>]*>([a-z2-9]{5}-[a-z2-9]{5})<").Select(m => m.Groups[1].Value).ToList();

    private static string BatchOf(string page) => Regex.Match(page, "name=\"batch\" value=\"([0-9a-f]{32})\"").Groups[1].Value;

    [Fact]
    public async Task New_users_must_save_their_codes_before_using_the_application()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<UserService>().CreateAsync(WebTestFactory.Admin, "newbie", "Newbie", null, WebTestFactory.UserPassword, Roles.Reader,
                CancellationToken.None);
        var client = await factory.LoginAsync("newbie", WebTestFactory.UserPassword);

        // Every page leads to the recovery codes, the API answers 403 for this session.
        var home = await client.GetAsync("/projects");
        Assert.Equal(HttpStatusCode.Redirect, home.StatusCode);
        Assert.Equal("/account/recovery-codes?returnUrl=%2Fprojects", home.Headers.Location?.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/projects")).StatusCode);

        var first = await CodesPageAsync(client);
        var firstCodes = CodesOf(first);
        Assert.Equal(10, firstCodes.Count);
        Assert.Contains("contextindex reset-password", first, StringComparison.Ordinal);
        // A second visit replaces the unsaved set: the first one cannot be confirmed any more.
        var second = await CodesPageAsync(client);
        Assert.Empty(firstCodes.Intersect(CodesOf(second)));
        var antiforgery = Regex.Match(second, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

        async Task<HttpResponseMessage> ConfirmAsync(string batch, bool saved) => await client.PostAsync("/account/recovery-codes/confirm", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = WebUtility.HtmlDecode(antiforgery), ["batch"] = batch, ["returnUrl"] = "/projects",
                ["saved"] = saved ? "true" : "",
            }));

        Assert.StartsWith("/account/recovery-codes?error=confirm", (await ConfirmAsync(BatchOf(second), saved: false)).Headers.Location?.ToString());
        var third = await CodesPageAsync(client);
        antiforgery = Regex.Match(third, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.StartsWith("/account/recovery-codes?error=outdated", (await ConfirmAsync(BatchOf(first), saved: true)).Headers.Location?.ToString());
        var fourth = await CodesPageAsync(client);
        antiforgery = Regex.Match(fourth, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.Equal("/projects", (await ConfirmAsync(BatchOf(fourth), saved: true)).Headers.Location?.ToString());

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/projects")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/projects")).StatusCode);
        // The saved set works.
        Assert.Equal(PasswordRecoveryOutcome.Succeeded, (await RedeemAsync(factory, "newbie", CodesOf(fourth)[0])).Outcome);
    }

    [Fact]
    public async Task Administrators_regenerate_codes_and_password_resets_require_new_codes()
    {
        await using var factory = new WebTestFactory();
        var (user, set) = await UserWithCodesAsync(factory);
        using (var scope = factory.Services.CreateScope())
        {
            var recovery = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
            await Assert.ThrowsAsync<AccessDeniedException>(() =>
                recovery.RegenerateForUserAsync(AccessScope.LocalReader("test") with { UserId = "x" }, user.Id, CancellationToken.None));
            await recovery.RegenerateForUserAsync(WebTestFactory.Admin, user.Id, CancellationToken.None);
            var status = await recovery.GetStatusAsync(user.Id, CancellationToken.None);
            Assert.True(status.Required);
            Assert.Equal(0, status.Unused);
            Assert.Single(await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking()
                .Where(a => a.Action == "user.recovery-codes-regenerated").ToListAsync());
        }
        // The old codes no longer work.
        Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(factory, "alice", set.Codes[0])).Outcome);

        using (var scope = factory.Services.CreateScope())
        {
            var recovery = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var fresh = await recovery.GenerateAsync((await users.FindByIdAsync(user.Id))!, CancellationToken.None);
            Assert.True(await recovery.ConfirmAsync(user.Id, fresh.BatchId, CancellationToken.None));
            Assert.False((await recovery.GetStatusAsync(user.Id, CancellationToken.None)).Required);
            await scope.ServiceProvider.GetRequiredService<UserService>().ResetPasswordAsync(WebTestFactory.Admin, user.Id, NewPassword, CancellationToken.None);
            var status = await recovery.GetStatusAsync(user.Id, CancellationToken.None);
            Assert.True(status.Required);
            Assert.Equal(0, status.Unused);
        }
    }

    [Fact]
    public async Task Users_regenerate_their_own_codes_with_the_current_password()
    {
        await using var factory = new WebTestFactory();
        var (user, set) = await UserWithCodesAsync(factory);
        var scopeOfAlice = AccessScope.LocalAdministrator("alice") with { UserId = user.Id, IsAdministrator = false, DisplayName = "alice" };
        using var scope = factory.Services.CreateScope();
        var recovery = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
        var wrong = await Assert.ThrowsAsync<ValidationException>(() => recovery.RegenerateOwnAsync(scopeOfAlice, "wrong-password-123", CancellationToken.None));
        Assert.Contains("recoveryPassword", wrong.Errors.Keys);
        var fresh = await recovery.RegenerateOwnAsync(scopeOfAlice, WebTestFactory.UserPassword, CancellationToken.None);
        Assert.Equal(10, fresh.Codes.Count);
        Assert.Empty(fresh.Codes.Intersect(set.Codes));
        Assert.Equal(10, (await recovery.GetStatusAsync(user.Id, CancellationToken.None)).Unused);
        Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(factory, "alice", set.Codes[1])).Outcome);
        Assert.Equal(PasswordRecoveryOutcome.Succeeded, (await RedeemAsync(factory, "alice", fresh.Codes[1])).Outcome);
    }

    [Fact]
    public async Task The_recovery_form_answers_generically_and_signs_in_with_the_new_password()
    {
        await using var factory = new WebTestFactory();
        var (_, set) = await UserWithCodesAsync(factory);
        var client = factory.CreateClientFrom("198.51.100.20");
        async Task<string?> PostAsync(string user, string code, string password, string confirm)
        {
            var token = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/recover");
            var response = await client.PostAsync("/account/recover", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, ["userName"] = user, ["code"] = code, ["password"] = password, ["confirmPassword"] = confirm,
            }));
            return response.Headers.Location?.ToString();
        }

        Assert.Equal("/account/recover?error=invalid", await PostAsync("nobody", set.Codes[0], NewPassword, NewPassword));
        Assert.Equal("/account/recover?error=invalid", await PostAsync("alice", "aaaaa-bbbbb", NewPassword, NewPassword));
        Assert.Equal("/account/recover?error=mismatch", await PostAsync("alice", set.Codes[0], NewPassword, NewPassword + "x"));
        var weak = await PostAsync("alice", set.Codes[0], "short", "short");
        Assert.StartsWith("/account/recover?error=password&details=", weak, StringComparison.Ordinal);
        Assert.Contains("12", WebUtility.HtmlDecode(await client.GetStringAsync(weak)), StringComparison.Ordinal);
        Assert.Equal("/account/login?changed=recovery", await PostAsync("alice", set.Codes[0], NewPassword, NewPassword));
        Assert.Contains("data-testid=\"login-password-changed\"", await client.GetStringAsync("/account/login?changed=recovery"), StringComparison.Ordinal);
        await factory.LoginAsync("alice", NewPassword);
    }

    [Fact]
    public async Task Every_state_change_of_recovery_codes_is_audited_with_channel_and_without_codes()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<UserService>().CreateAsync(WebTestFactory.Admin, "audited", "Audited", null, WebTestFactory.UserPassword, Roles.Reader,
                CancellationToken.None);
        var client = await factory.LoginAsync("audited", WebTestFactory.UserPassword);
        var page = await CodesPageAsync(client);
        var antiforgery = WebUtility.HtmlDecode(Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        await client.PostAsync("/account/recovery-codes/confirm", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgery, ["batch"] = "0123456789abcdef0123456789abcdef", ["saved"] = "true", ["returnUrl"] = "/",
        }));
        page = await CodesPageAsync(client);
        antiforgery = WebUtility.HtmlDecode(Regex.Match(page, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value);
        await client.PostAsync("/account/recovery-codes/confirm", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = antiforgery, ["batch"] = BatchOf(page), ["saved"] = "true", ["returnUrl"] = "/",
        }));
        var codes = CodesOf(page);
        string userId;
        using (var scope = factory.Services.CreateScope())
        {
            userId = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync("audited"))!.Id;
            var recovery = scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>();
            var self = AccessScope.LocalReader("ui") with { UserId = userId, DisplayName = "audited" };
            await Assert.ThrowsAsync<ValidationException>(() => recovery.RegenerateOwnAsync(self, "wrong-password-123", CancellationToken.None));
            codes = (await recovery.RegenerateOwnAsync(self, WebTestFactory.UserPassword, CancellationToken.None)).Codes;
        }
        Assert.Equal(PasswordRecoveryOutcome.Invalid, (await RedeemAsync(factory, "audited", "aaaaa-bbbbb")).Outcome);
        Assert.Equal(PasswordRecoveryOutcome.PasswordRejected, (await RedeemAsync(factory, "audited", codes[0], "short")).Outcome);
        Assert.Equal(PasswordRecoveryOutcome.Succeeded, (await RedeemAsync(factory, "audited", codes[0])).Outcome);
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().RegenerateForUserAsync(WebTestFactory.Admin, userId, CancellationToken.None);

        using var check = factory.Services.CreateScope();
        var events = await check.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().OrderBy(a => a.Id).ToListAsync();
        AuditEvent Single(string action, bool success = true) => Assert.Single(events, e => e.Action == action && e.Success == success && e.Target is "audited" or null);
        Assert.Contains("channel=ui", Single("user.recovery-codes-saved").Details, StringComparison.Ordinal);
        Assert.Contains("true -> false", Single("user.recovery-codes-saved").Details, StringComparison.Ordinal);
        Assert.Contains(events, e => e.Action == "user.recovery-codes-save-failed" && !e.Success);
        Assert.Equal(2, events.Count(e => e.Action == "user.recovery-codes-generated" && e.Details!.Contains("channel=ui", StringComparison.Ordinal)));
        Assert.Contains(events, e => e.Action == "user.recovery-codes-regenerate-failed" && !e.Success);
        Assert.Contains(events, e => e.Action == "user.recovery-codes-regenerated" && e.Details!.Contains("by the user", StringComparison.Ordinal));
        Assert.Contains(events, e => e.Action == "user.recovery-codes-regenerated" && e.Details!.Contains("by an administrator", StringComparison.Ordinal));
        Assert.Equal(2, events.Count(e => e.Action == "user.recovery-code-failed" && !e.Success));
        Assert.Single(events, e => e.Action == "user.recovery-code-used");
        foreach (var e in events)
            foreach (var code in codes)
                Assert.DoesNotContain(code, e.Details ?? "", StringComparison.OrdinalIgnoreCase);
    }
}
