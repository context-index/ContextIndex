// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using ContextIndex.Modules.Projects;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.IntegrationTests.SignIn.SignInTestKit;

namespace ContextIndex.IntegrationTests.SignIn;

/// <summary>
/// Authenticator apps (TOTP) and the shared foundation: the second step after the password, one use per code, ±1 step, recovery codes instead,
/// limits per account, remembered devices, the required setup gate, the administrator reset, encrypted keys and the audit.
/// </summary>
public sealed class AuthenticatorSignInTests
{
    [Fact]
    public async Task The_password_leads_to_the_second_step_and_a_code_works_once()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("tara", Roles.Reader);
        var key = await AddAuthenticatorAsync(factory, id);

        var client = Client(factory);
        var next = await PasswordAsync(client, "tara", WebTestFactory.UserPassword);
        Assert.Equal("/account/two-factor?returnUrl=%2F", next);
        // Only the ticket of the second step: no session yet.
        Assert.False(await SignedInAsync(client));
        var page = await client.GetStringAsync(next);
        Assert.Contains("data-testid=\"two-factor-form\"", page, StringComparison.Ordinal);
        Assert.Contains("name=\"method\" value=\"totp\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain(key, page, StringComparison.OrdinalIgnoreCase);

        Assert.Equal("/account/two-factor?method=totp&error=invalid", await SecondStepAsync(client, "totp", "000000"));
        var code = AuthenticatorApp.Code(key, DateTimeOffset.UtcNow);
        Assert.Equal("/", await SecondStepAsync(client, "totp", code));
        Assert.True(await SignedInAsync(client));

        // The same code a second time (another browser): refused; the next step's code (clock drift +30 s) works.
        var other = Client(factory, "203.0.113.11");
        await PasswordAsync(other, "tara", WebTestFactory.UserPassword);
        Assert.EndsWith("error=invalid", await SecondStepAsync(other, "totp", code), StringComparison.Ordinal);
        Assert.Equal("/", await SecondStepAsync(other, "totp", AuthenticatorApp.Code(key, DateTimeOffset.UtcNow.AddSeconds(30))));

        var audit = await AuditAsync(factory);
        Assert.Contains(audit, e => e.Action == "user.sign-in-method-added" && e.Details!.Contains("kind=totp; name=Phone", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "login.first-factor-succeeded" && e.ActorId == id);
        Assert.Contains(audit, e => e.Action == "login.second-factor-failed" && e.ActorId == id && !e.Success && e.Details!.StartsWith("kind=totp", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "login.succeeded" && e.ActorId == id && e.Details == "factors: password + totp" && e.Channel == "ui"
                                    && e.IpAddress == "203.0.113.10");
        Assert.All(audit, e => Assert.DoesNotContain(code, e.Details ?? "", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Without_a_second_factor_the_password_signs_in_and_without_the_ticket_the_second_step_leads_back()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        await factory.CreateUserAsync("una", Roles.Reader);
        var client = Client(factory);
        Assert.Equal("/", await PasswordAsync(client, "una", WebTestFactory.UserPassword));
        Assert.True(await SignedInAsync(client));
        var stranger = Client(factory, "203.0.113.12");
        var response = await stranger.GetAsync("/account/two-factor");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.EndsWith("/account/login?error=expired", response.Headers.Location!.ToString(), StringComparison.Ordinal);
        // Unknown accounts and wrong passwords give the same answer as before (no enumeration through the second step).
        Assert.Equal("/account/login?error=invalid&returnUrl=%2F", await PasswordAsync(stranger, "nobody", "whatever-password-1"));
        Assert.Equal("/account/login?error=invalid&returnUrl=%2F", await PasswordAsync(stranger, "una", "wrong-password-1"));
    }

    [Fact]
    public async Task The_key_is_stored_encrypted_and_never_shown_again()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("vera", Roles.Reader);
        var key = await AddAuthenticatorAsync(factory, id);
        using var scope = factory.Services.CreateScope();
        var row = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().SignInMethods.AsNoTracking().SingleAsync(m => m.UserId == id);
        Assert.Equal(SignInMethodKinds.Totp, row.Kind);
        Assert.NotNull(row.ProtectedSecret);
        Assert.DoesNotContain(key, row.ProtectedSecret, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(key, scope.ServiceProvider.GetRequiredService<ISignInSecretProtector>().Unprotect(row.ProtectedSecret!, SignInProtectionPurposes.AuthenticatorKey));
        // Another purpose cannot decrypt it.
        Assert.Null(scope.ServiceProvider.GetRequiredService<ISignInSecretProtector>().Unprotect(row.ProtectedSecret!, SignInProtectionPurposes.ProviderSecret));
        var listed = await scope.ServiceProvider.GetRequiredService<SignInMethodService>().ListForUserAsync(WebTestFactory.Admin, id, CancellationToken.None);
        Assert.Equal("Phone", Assert.Single(listed).Name);
        Assert.Null(listed[0].Target);
    }

    [Fact]
    public async Task Changes_need_a_confirmation_of_identity_and_a_wrong_first_code_adds_nothing()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("walt", Roles.Reader);
        var scope = await ScopeAsync(factory, id);
        using var services = factory.Services.CreateScope();
        var methods = services.ServiceProvider.GetRequiredService<SignInMethodService>();
        var setup = await methods.StartAuthenticatorAsync(scope, CancellationToken.None);
        // The same key while the setup is open (a reload shows the same QR code).
        Assert.Equal(setup.Key, (await methods.StartAuthenticatorAsync(scope, CancellationToken.None)).Key);
        var code = AuthenticatorApp.Code(setup.Key, DateTimeOffset.UtcNow);
        var noProof = await Assert.ThrowsAsync<ValidationException>(() => methods.AddAuthenticatorAsync(scope, SignInProof.None, null, code, CancellationToken.None));
        Assert.Contains("proof", noProof.Errors.Keys);
        var oldSignIn = new SignInProof(null, DateTimeOffset.UtcNow.AddMinutes(-20));
        await Assert.ThrowsAsync<ValidationException>(() => methods.AddAuthenticatorAsync(scope, oldSignIn, null, code, CancellationToken.None));
        // The current password gives a token.
        var wrong = await Assert.ThrowsAsync<ValidationException>(() => methods.ConfirmPasswordAsync(scope, "wrong-password-1", CancellationToken.None));
        Assert.Contains("confirmPassword", wrong.Errors.Keys);
        var (token, until) = await methods.ConfirmPasswordAsync(scope, WebTestFactory.UserPassword, CancellationToken.None);
        Assert.InRange(until - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10));
        var proof = new SignInProof(token, null);
        var bad = await Assert.ThrowsAsync<ValidationException>(() => methods.AddAuthenticatorAsync(scope, proof, null, "000000", CancellationToken.None));
        Assert.Contains("code", bad.Errors.Keys);
        Assert.Empty(await services.ServiceProvider.GetRequiredService<IIdentityDb>().SignInMethods.Where(m => m.UserId == id).ToListAsync());
        var added = await methods.AddAuthenticatorAsync(scope, proof, "", code, CancellationToken.None);
        Assert.Equal("", added.Name);
        await methods.RenameAsync(scope, proof, SignInMethodKinds.Totp, added.Id, "Work phone", CancellationToken.None);
        await Assert.ThrowsAsync<ValidationException>(() => methods.RenameAsync(scope, proof, SignInMethodKinds.Totp, added.Id, new string('x', 65), CancellationToken.None));
        await Assert.ThrowsAsync<NotFoundException>(() => methods.RenameAsync(scope, proof, SignInMethodKinds.Totp, Guid.NewGuid().ToString("N"), "x", CancellationToken.None));
        await methods.RemoveAsync(scope, proof, SignInMethodKinds.Totp, added.Id, CancellationToken.None);
        var audit = await AuditAsync(factory);
        Assert.Contains(audit, e => e.Action == "user.reauthentication-failed" && e.ActorId == id && !e.Success);
        Assert.Contains(audit, e => e.Action == "user.reauthenticated" && e.ActorId == id && e.Details!.Contains("current password", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "user.sign-in-method-add-failed" && e.ActorId == id);
        Assert.Contains(audit, e => e.Action == "user.sign-in-method-renamed" && e.Details!.Contains("name: (none) → Work phone", StringComparison.Ordinal));
        Assert.Contains(audit, e => e.Action == "user.sign-in-method-removed" && e.Details!.Contains("methods: authenticator apps 1 → none", StringComparison.Ordinal));
        // Refusals are audited with their reason; channel and client address come from the audit context, not the details.
        Assert.Contains(audit, e => e.Action == "user.sign-in-method-change-failed" && !e.Success && e.Details!.StartsWith("kind=totp; ", StringComparison.Ordinal));
        Assert.DoesNotContain(audit, e => e.Details?.Contains("channel=", StringComparison.Ordinal) == true && e.Action.Contains("sign-in", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Recovery_codes_replace_the_second_factor_and_wrong_codes_are_limited_per_account()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("xena", Roles.Reader);
        await AddAuthenticatorAsync(factory, id);
        RecoveryCodeSet codes;
        using (var scope = factory.Services.CreateScope())
        {
            var user = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(id))!;
            codes = await scope.ServiceProvider.GetRequiredService<PasswordRecoveryService>().GenerateAsync(user, CancellationToken.None);
        }
        var client = Client(factory);
        await PasswordAsync(client, "xena", WebTestFactory.UserPassword);
        Assert.Contains("data-testid=\"two-factor-way-recovery-code\"", await client.GetStringAsync("/account/two-factor"), StringComparison.Ordinal);
        Assert.Equal("/", await SecondStepAsync(client, SignInMethodKinds.RecoveryCode, codes.Codes[3].ToUpperInvariant()));
        Assert.True(await SignedInAsync(client));
        // Used once.
        var again = Client(factory, "203.0.113.13");
        await PasswordAsync(again, "xena", WebTestFactory.UserPassword);
        Assert.EndsWith("error=invalid", await SecondStepAsync(again, SignInMethodKinds.RecoveryCode, codes.Codes[3]), StringComparison.Ordinal);
        // Four more wrong codes (five in all): the sign-in starts over; even a right code is refused for now.
        for (var i = 0; i < 4; i++) Assert.EndsWith("error=invalid", await SecondStepAsync(again, "totp", "000000"), StringComparison.Ordinal);
        Assert.Equal("/account/login?error=throttled", await SecondStepAsync(again, SignInMethodKinds.RecoveryCode, codes.Codes[4]));
        var third = Client(factory, "203.0.113.14");
        await PasswordAsync(third, "xena", WebTestFactory.UserPassword);
        Assert.Equal("/account/login?error=throttled", await SecondStepAsync(third, SignInMethodKinds.RecoveryCode, codes.Codes[4]));
        Assert.Contains(await AuditAsync(factory, "login.recovery-code-used"), e => e.ActorId == id && e.Details!.Contains("9 unused code(s) left", StringComparison.Ordinal));
        Assert.Contains(await AuditAsync(factory, "login.second-factor-failed"), e => e.ActorId == id && e.Details!.Contains("too many wrong codes", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_remembered_device_skips_the_second_step_while_the_administrator_allows_it()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("yara", Roles.Reader);
        var key = await AddAuthenticatorAsync(factory, id);
        var client = Client(factory);

        // Off by default: the checkbox is not offered and "remember" is ignored.
        await PasswordAsync(client, "yara", WebTestFactory.UserPassword);
        Assert.DoesNotContain("two-factor-remember", await client.GetStringAsync("/account/two-factor"), StringComparison.Ordinal);
        Assert.Equal("/", await SecondStepAsync(client, "totp", AuthenticatorApp.Code(key, DateTimeOffset.UtcNow), remember: true));
        Assert.StartsWith("/account/two-factor", await PasswordAsync(client, "yara", WebTestFactory.UserPassword), StringComparison.Ordinal);

        await SetPolicyAsync(factory, p => p.RememberDeviceDays = 7);
        Assert.Contains("data-testid=\"two-factor-remember\"", await client.GetStringAsync("/account/two-factor"), StringComparison.Ordinal);
        Assert.Equal("/", await SecondStepAsync(client, "totp", AuthenticatorApp.Code(key, DateTimeOffset.UtcNow.AddSeconds(30)), remember: true));
        Assert.Equal("/", await PasswordAsync(client, "yara", WebTestFactory.UserPassword));
        Assert.Contains(await AuditAsync(factory, "login.succeeded"), e => e.ActorId == id && e.Details == "factors: password + remembered device");
        // Another browser is not remembered.
        Assert.StartsWith("/account/two-factor", await PasswordAsync(Client(factory, "203.0.113.15"), "yara", WebTestFactory.UserPassword), StringComparison.Ordinal);

        // Turned off by the administrator: asked again.
        await SetPolicyAsync(factory, p => p.RememberDeviceDays = 0);
        Assert.StartsWith("/account/two-factor", await PasswordAsync(client, "yara", WebTestFactory.UserPassword), StringComparison.Ordinal);
        await SetPolicyAsync(factory, p => p.RememberDeviceDays = 7);
        Assert.Equal("/", await PasswordAsync(client, "yara", WebTestFactory.UserPassword));

        // "Forget remembered devices": asked again.
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<SignInMethodService>().ForgetRememberedDevicesAsync(await ScopeAsync(factory, id), CancellationToken.None);
        Assert.StartsWith("/account/two-factor", await PasswordAsync(client, "yara", WebTestFactory.UserPassword), StringComparison.Ordinal);
        Assert.Contains(await AuditAsync(factory, "user.remembered-devices-forgotten"), e => e.ActorId == id);
    }

    [Fact]
    public async Task A_required_second_factor_is_set_up_at_the_next_sign_in_and_api_keys_are_not_affected()
    {
        await using var factory = new WebTestFactory();
        var adminId = await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("zoe", Roles.Reader);
        var apiKey = await factory.CreateKeyAsync(id);
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<SignInMethodService>().SavePolicyAsync(await ScopeAsync(factory, adminId),
                new SignInPolicy { Requirement = TwoFactorRequirement.Everyone }, CancellationToken.None);
        Assert.Contains(await AuditAsync(factory, "sign-in.policy-updated"), e => e.ActorId == adminId && e.Details == "requirement: optional → everyone");

        var client = Client(factory);
        Assert.Equal("/", await PasswordAsync(client, "zoe", WebTestFactory.UserPassword));
        var page = await client.GetAsync("/projects");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/account/two-factor/setup?returnUrl=%2Fprojects", page.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/projects")).StatusCode);
        // API keys and MCP clients keep working.
        Assert.Equal(HttpStatusCode.OK, (await factory.CreateKeyClient(apiKey).GetAsync("/api/v1/projects")).StatusCode);

        var setup = await client.GetStringAsync("/account/two-factor/setup?returnUrl=%2Fprojects");
        Assert.Contains("data-testid=\"two-factor-setup-authenticator\"", setup, StringComparison.Ordinal);
        // Signed in a moment ago: no password needed in the form.
        Assert.DoesNotContain("name=\"currentPassword\"", setup, StringComparison.Ordinal);
        var key = Regex.Match(setup, "data-testid=\"authenticator-key\"[^>]*>([^<]+)<").Groups[1].Value.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        Assert.Equal(32, key.Length);
        // The key is on this response only.
        Assert.True((await client.GetAsync("/account/two-factor/setup")).Headers.CacheControl?.NoStore);
        var done = await PostAsync(client, "/account/two-factor/setup", "/account/two-factor/setup/authenticator", new Dictionary<string, string>
        {
            ["name"] = "Phone", ["code"] = AuthenticatorApp.Code(key, DateTimeOffset.UtcNow), ["returnUrl"] = "/projects",
        });
        Assert.Equal("/account/two-factor/setup?done=totp&returnUrl=%2Fprojects", done);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/projects")).StatusCode);
        // From now on the second step follows the password.
        Assert.StartsWith("/account/two-factor", await PasswordAsync(Client(factory, "203.0.113.16"), "zoe", WebTestFactory.UserPassword), StringComparison.Ordinal);

        // The last required factor cannot be removed.
        using (var scope = factory.Services.CreateScope())
        {
            var methods = scope.ServiceProvider.GetRequiredService<SignInMethodService>();
            var userScope = await ScopeAsync(factory, id);
            var only = Assert.Single((await methods.OverviewAsync(userScope, CancellationToken.None)).Methods);
            var error = await Assert.ThrowsAsync<ValidationException>(() => methods.RemoveAsync(userScope, Proof, only.Kind, only.Id, CancellationToken.None));
            Assert.Contains("method", error.Errors.Keys);
        }
    }

    [Fact]
    public async Task Administrators_reset_the_methods_the_sessions_end_and_new_recovery_codes_follow()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("abel", Roles.Reader);
        await AddAuthenticatorAsync(factory, id);
        await AddAuthenticatorAsync(factory, id, "Tablet");
        string stamp;
        using (var scope = factory.Services.CreateScope())
            stamp = (await scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>().FindByIdAsync(id))!.SecurityStamp!;
        using (var scope = factory.Services.CreateScope())
        {
            var methods = scope.ServiceProvider.GetRequiredService<SignInMethodService>();
            Assert.Equal(2, (await methods.CountsAsync(WebTestFactory.Admin, CancellationToken.None))[id].AuthenticatorApps);
            var userScope = await ScopeAsync(factory, id);
            await Assert.ThrowsAsync<AccessDeniedException>(() => methods.ResetForUserAsync(userScope, id, CancellationToken.None));
            await methods.ResetForUserAsync(WebTestFactory.Admin, id, CancellationToken.None);
        }
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
            Assert.Empty(await db.SignInMethods.Where(m => m.UserId == id).ToListAsync());
            var user = await db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
            Assert.NotEqual(stamp, user.SecurityStamp);
            Assert.True(user.RecoveryCodesRequired);
            Assert.NotNull(user.RememberedDevicesValidFrom);
        }
        var reset = Assert.Single(await AuditAsync(factory, "user.sign-in-methods-reset"));
        Assert.Equal("abel", reset.Target);
        Assert.Equal("by an administrator; methods: authenticator apps 2 → none; sessions and remembered devices ended; new recovery codes at the next sign-in",
            reset.Details);
        // The password alone signs in again, and the recovery codes come first.
        var client = Client(factory);
        Assert.Equal("/", await PasswordAsync(client, "abel", WebTestFactory.UserPassword));
        var page = await client.GetAsync("/projects");
        Assert.StartsWith("/account/recovery-codes", page.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Accounts_of_an_identity_provider_have_no_sign_in_methods_here()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("ext-carl", Roles.Reader);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = (await users.FindByIdAsync(id))!;
        user.ExternalProvider = "oidc|https://idp.example.com";
        user.ExternalSubject = "carl";
        await users.UpdateAsync(user);
        var methods = scope.ServiceProvider.GetRequiredService<SignInMethodService>();
        var userScope = await ScopeAsync(factory, id);
        var overview = await methods.OverviewAsync(userScope, CancellationToken.None);
        Assert.False(overview.IsLocal);
        Assert.Empty(overview.Methods);
        await Assert.ThrowsAsync<ValidationException>(() => methods.StartAuthenticatorAsync(userScope, CancellationToken.None));
        await Assert.ThrowsAsync<ValidationException>(() => methods.ResetForUserAsync(WebTestFactory.Admin, id, CancellationToken.None));
        // The required-setup gate never applies to them.
        await SetPolicyAsync(factory, p => p.Requirement = TwoFactorRequirement.Everyone);
        var gate = factory.Services.GetRequiredService<TwoFactorEnrollmentGate>();
        Assert.False(await gate.IsRequiredAsync(id));
    }

    [Fact]
    public async Task Disallowed_methods_are_neither_set_up_nor_asked()
    {
        await using var factory = new WebTestFactory();
        await factory.EnsureAdminAsync();
        var id = await factory.CreateUserAsync("bea", Roles.Reader);
        await AddAuthenticatorAsync(factory, id);
        await SetPolicyAsync(factory, p => p.AllowAuthenticatorApp = false);
        Assert.Equal("/", await PasswordAsync(Client(factory), "bea", WebTestFactory.UserPassword));
        var userScope = await ScopeAsync(factory, id);
        using var scope = factory.Services.CreateScope();
        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            scope.ServiceProvider.GetRequiredService<SignInMethodService>().StartAuthenticatorAsync(userScope, CancellationToken.None));
        Assert.Contains("kind", error.Errors.Keys);
    }
}
