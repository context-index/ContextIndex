// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Screenshots of the sign-in methods in English and Arabic, light and dark (when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> names a folder).</summary>
internal static class SignInScreenshots
{
    public static async Task ShootAsync(IPage page, string name, bool arabic = true)
    {
        if (RecoveryScreenshots.Directory is null) return;
        await RecoveryScreenshots.ShootAsync(page, "sign-in-" + name + "-en");
        if (!arabic) return;
        var path = new Uri(page.Url).PathAndQuery;
        await page.GotoAsync("/culture/set?culture=ar&returnUrl=" + Uri.EscapeDataString(path));
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await RecoveryScreenshots.ShootAsync(page, "sign-in-" + name + "-ar");
        await page.GotoAsync("/culture/set?culture=en&returnUrl=" + Uri.EscapeDataString(path));
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }
}

/// <summary>
/// The sign-in rate limit per client address of these servers: the tests sign in many times from one address (production default: 10 in 5 minutes).
/// </summary>
internal static class SignInTestSettings
{
    public static Dictionary<string, string?> Settings => new() { ["ContextIndex:RateLimiting:AuthPermitLimit"] = "1000" };
}

/// <summary>A server of its own: these tests change the sign-in policy.</summary>
public sealed class SignInMethodsServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { Settings = SignInTestSettings.Settings };
}

/// <summary>
/// Authenticator apps through the real pages: set up in the profile (QR code and key), the second step after the password, rename and remove,
/// the administrator's policy (required for everyone, remembered devices), the required setup at the next sign-in, and the reset in Users &amp; Access.
/// </summary>
[Collection(SignInMethodsCollection.Name)]
public sealed class AuthenticatorAppBrowserTests(SignInMethodsServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SignInMethodsServerFixture>(fixture, playwright), IClassFixture<SignInMethodsServerFixture>
{
    private async Task<string> CreateUserAsync(string name, string password, string role = Roles.Reader, string? email = null) => await Server.WithScopeAsync(async sp =>
        (await sp.GetRequiredService<UserService>().CreateAsync(AppServer.AdminScope, name, name, email, password, role, CancellationToken.None)).Id);

    private async Task PasswordAsync(string user, string password)
    {
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password").FillAsync(password);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
    }

    private static string KeyOf(string formatted) => formatted.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();

    private Task SetPolicyAsync(Action<SignInPolicy> change) => Server.WithScopeAsync(async sp =>
    {
        var store = sp.GetRequiredService<SignInPolicyStore>();
        var policy = (await store.GetAsync()).Clone();
        change(policy);
        await store.SaveAsync(policy, "e2e", null);
    });

    [Fact]
    public async Task A_user_adds_an_authenticator_app_signs_in_with_it_renames_and_removes_it()
    {
        await CreateUserAsync("lena", "Lena-Password-123");
        await PasswordAsync("lena", "Lena-Password-123");
        await SaveRecoveryCodesAsync();
        await GotoAsync("/account/profile");
        var section = Page.GetByTestId("profile-security");
        await Expect(section.GetByTestId("security-status")).ToHaveTextAsync("Two-step verification is off: your password alone signs you in.");
        // Signed in a moment ago: changes are possible without confirming again.
        await Expect(section.GetByTestId("security-confirmed")).ToBeVisibleAsync();
        await SignInScreenshots.ShootAsync(Page, "profile-security-empty");
        await section.GetByTestId("security-add-authenticator-button").ClickAsync();
        var setup = section.GetByTestId("security-add-authenticator");
        await Expect(setup.GetByTestId("qr-code")).ToBeVisibleAsync();
        var key = KeyOf(await setup.GetByTestId("authenticator-key").InnerTextAsync());
        Assert.Equal(32, key.Length);
        await SignInScreenshots.ShootAsync(Page, "profile-add-authenticator", arabic: false);
        await setup.GetByLabel("Code from the authenticator app").FillAsync("000000");
        await setup.GetByTestId("security-authenticator-confirm").ClickAsync();
        await Expect(setup.GetByText("The code is not valid. Check it and try again.").First).ToBeVisibleAsync();
        await setup.GetByLabel("Name (optional)").FillAsync("Pixel");
        await setup.GetByLabel("Code from the authenticator app").FillAsync(await TotpTiming.PreviousStepCodeAsync(key));
        await setup.GetByTestId("security-authenticator-confirm").ClickAsync();
        await ExpectSnackbarAsync("The authenticator app was added.");
        await Expect(section.GetByTestId("security-method-name")).ToHaveTextAsync(["Pixel"]);
        await Expect(section.GetByTestId("security-status")).ToHaveTextAsync("Two-step verification is on: a second factor is asked after your password.");
        await SignInScreenshots.ShootAsync(Page, "profile-security-methods");

        // The second step after the password.
        await PasswordAsync("lena", "Lena-Password-123");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/two-factor\\?returnUrl=%2F$"));
        await Expect(Page.GetByTestId("two-factor-intro")).ToContainTextAsync("lena");
        await SignInScreenshots.ShootAsync(Page, "two-factor-authenticator");
        await Page.GetByLabel("Code from the authenticator app").FillAsync("123456");
        await Page.GetByTestId("two-factor-verify").ClickAsync();
        await Expect(Page.GetByTestId("two-factor-error")).ToHaveTextAsync("The code is not valid. Check it and try again.");
        await Page.GetByTestId("two-factor-way-recovery-code").ClickAsync();
        await Expect(Page.GetByLabel("Recovery code")).ToBeVisibleAsync();
        await SignInScreenshots.ShootAsync(Page, "two-factor-recovery-code", arabic: false);
        await Page.GetByTestId("two-factor-way-totp").ClickAsync();
        await Page.GetByLabel("Code from the authenticator app").FillAsync(AuthenticatorApp.Code(key, DateTimeOffset.UtcNow));
        await Page.GetByTestId("two-factor-verify").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/$"));
        await WaitForInteractiveAsync();

        // Rename and remove (signed in a moment ago).
        await GotoAsync("/account/profile");
        section = Page.GetByTestId("profile-security");
        await section.GetByTestId("security-method-rename").ClickAsync();
        await Dialog.GetByLabel("Name (optional)").FillAsync("Work phone");
        await Dialog.GetByTestId("security-rename-save").ClickAsync();
        await ExpectSnackbarAsync("The sign-in method was renamed.");
        await Expect(section.GetByTestId("security-method-name")).ToHaveTextAsync(["Work phone"]);
        await section.GetByTestId("security-method-remove").ClickAsync();
        await ConfirmDialogAsync("Remove");
        await ExpectSnackbarAsync("The sign-in method was removed.");
        await Expect(section.GetByTestId("security-no-methods")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Administrators_require_a_second_factor_users_set_it_up_and_administrators_reset_it()
    {
        await GotoAsync("/admin/sign-in");
        await Expect(Page.GetByTestId("sign-in-policy-coverage")).ToBeVisibleAsync();
        await SignInScreenshots.ShootAsync(Page, "admin-policy");
        await Page.GetByTestId("sign-in-policy-requirement").GetByText("Everyone", new() { Exact = true }).ClickAsync();
        await Page.GetByLabel("Remember devices (days)").FillAsync("14");
        // SMS alone is refused.
        await Page.GetByLabel("Authenticator app").UncheckAsync();
        await Page.GetByLabel("Passkey").UncheckAsync();
        await Page.GetByLabel("Code by e-mail").UncheckAsync();
        await Page.GetByLabel("Code by SMS").CheckAsync();
        await Page.GetByTestId("sign-in-policy-save").ClickAsync();
        await Expect(Page.GetByText("SMS cannot be the only allowed second factor").First).ToBeVisibleAsync();
        await Page.GetByLabel("Code by SMS").UncheckAsync();
        await Page.GetByLabel("Authenticator app").CheckAsync();
        await Page.GetByTestId("sign-in-policy-save").ClickAsync();
        await ExpectSnackbarAsync("The sign-in policy was saved.");
        try
        {
            var policy = await Server.WithScopeAsync(sp => sp.GetRequiredService<SignInPolicyStore>().GetAsync());
            Assert.Equal(TwoFactorRequirement.Everyone, policy.Requirement);
            Assert.Equal(14, policy.RememberDeviceDays);

            // A user without a second factor: the codes first, then the required setup; every page leads there.
            var id = await CreateUserAsync("mats", "Mats-Password-123");
            await PasswordAsync("mats", "Mats-Password-123");
            await SaveRecoveryCodesAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/account/two-factor/setup\\?returnUrl=%2F$"));
            await Page.GotoAsync("/projects");
            await Expect(Page).ToHaveURLAsync(new Regex("/account/two-factor/setup\\?returnUrl=%2Fprojects$"));
            await Expect(Page.GetByTestId("two-factor-setup-sign-out")).ToBeVisibleAsync();
            await SignInScreenshots.ShootAsync(Page, "two-factor-setup");
            var key = KeyOf(await Page.GetByTestId("authenticator-key").InnerTextAsync());
            await Page.GetByLabel("Code from the authenticator app").FillAsync(await TotpTiming.PreviousStepCodeAsync(key));
            await Page.GetByTestId("two-factor-setup-authenticator-submit").ClickAsync();
            await Expect(Page.GetByTestId("two-factor-setup-done")).ToBeVisibleAsync();
            await Page.GetByTestId("two-factor-setup-continue").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));

            // Remembered for 14 days when chosen.
            await PasswordAsync("mats", "Mats-Password-123");
            await Expect(Page.GetByTestId("two-factor-remember")).ToBeVisibleAsync();
            await Page.GetByLabel("Code from the authenticator app").FillAsync(AuthenticatorApp.Code(key, DateTimeOffset.UtcNow));
            await Page.GetByTestId("two-factor-remember").CheckAsync();
            await Page.GetByTestId("two-factor-verify").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/$"));
            // The page's circuit has to be up before the sign-in cookie goes: a WebSocket that starts without the cookie the circuit was
            // negotiated with is refused (403), and the browser and Blazor report the failed connection on the console.
            await WaitForInteractiveAsync();
            var cookies = await Context.CookiesAsync();
            await Page.Context.ClearCookiesAsync(new() { Name = "ContextIndex.Auth" });
            await Page.GotoAsync("/account/login");
            await Page.GetByLabel("User name").FillAsync("mats");
            await Page.GetByLabel("Password").FillAsync("Mats-Password-123");
            await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/$"));
            Assert.Contains(cookies, c => c.Name.StartsWith("ContextIndex.Device.", StringComparison.Ordinal) && c.HttpOnly && c.SameSite == SameSiteAttribute.Strict);

            // Users & Access: the methods per user and the reset (the administrator of this server has no second factor).
            await SetPolicyAsync(p => p.Requirement = TwoFactorRequirement.Optional);
            await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
            await GotoAsync("/admin/users");
            var row = Page.Locator("tr").Filter(new() { HasText = "mats" });
            await Expect(row.GetByTestId("user-authenticators")).ToHaveTextAsync("1");
            await SignInScreenshots.ShootAsync(Page, "admin-users-methods");
            await row.GetByRole(AriaRole.Button, new() { Name = "Reset sign-in methods of mats" }).ClickAsync();
            await ConfirmDialogAsync("Reset sign-in methods");
            await ExpectSnackbarAsync("The sign-in methods of mats were reset.");
            await Expect(row.GetByTestId("user-password-only")).ToBeVisibleAsync();
            var counts = await Server.WithScopeAsync(sp => sp.GetRequiredService<SignInMethodService>().CountsAsync(AppServer.AdminScope, CancellationToken.None));
            Assert.False(counts.ContainsKey(id));
        }
        finally
        {
            await SetPolicyAsync(p => { p.Requirement = TwoFactorRequirement.Optional; p.RememberDeviceDays = 0; p.AllowPasskeys = true; p.AllowEmailCodes = true; });
        }
        await AssertHealthyAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class SignInMethodsCollection
{
    public const string Name = "sign-in-methods";
}

/// <summary>A server of its own for the passkey tests (the policy changes).</summary>
public sealed class PasskeyServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { Settings = SignInTestSettings.Settings };
}

/// <summary>
/// Passkeys with Chromium's virtual authenticator (CDP WebAuthn, a platform authenticator with user verification and discoverable credentials):
/// added in the profile, sign-in without a password, the passkey as second factor, the confirmation of identity, and the message on an IP address.
/// The ceremonies run on http://localhost (an IP address is never a relying party id).
/// </summary>
[Collection(SignInMethodsCollection.Name)]
public sealed class PasskeyBrowserTests(PasskeyServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PasskeyServerFixture>(fixture, playwright), IClassFixture<PasskeyServerFixture>
{
    private string LocalhostUrl => Server.BaseUrl.Replace("127.0.0.1", "localhost", StringComparison.Ordinal);

    private async Task<(IBrowserContext Context, IPage Page, string AuthenticatorId)> LocalhostBrowserAsync()
    {
        var context = await Playwright.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = LocalhostUrl, Locale = "en-US", ViewportSize = new ViewportSize { Width = 1440, Height = 1000 }, ReducedMotion = Motion,
        });
        context.SetDefaultTimeout(20_000);
        var page = await context.NewPageAsync();
        AttachListeners(page);
        var cdp = await context.NewCDPSessionAsync(page);
        await cdp.SendAsync("WebAuthn.enable");
        var added = await cdp.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object>
            {
                ["protocol"] = "ctap2", ["transport"] = "internal", ["hasResidentKey"] = true, ["hasUserVerification"] = true,
                ["isUserVerified"] = true, ["automaticPresenceSimulation"] = true,
            },
        });
        return (context, page, added!.Value.GetProperty("authenticatorId").GetString()!);
    }

    private static async Task PasswordAsync(IPage page, string user, string password)
    {
        await page.GotoAsync("/account/login");
        await page.GetByLabel("User name").FillAsync(user);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_passkey_is_added_signs_in_without_a_password_and_serves_as_second_factor()
    {
        await Server.WithScopeAsync(sp => sp.GetRequiredService<UserService>().CreateAsync(AppServer.AdminScope, "pia", "Pia", null, "Pia-Password-1234", Roles.Reader,
            CancellationToken.None));
        var (context, page, _) = await LocalhostBrowserAsync();
        try
        {
            await PasswordAsync(page, "pia", "Pia-Password-1234");
            await page.GetByTestId("recovery-codes-saved-check").CheckAsync();
            await page.GetByTestId("recovery-codes-continue").ClickAsync();
            await page.WaitForURLAsync(url => !url.Contains("/account/recovery-codes", StringComparison.Ordinal));
            await page.GotoAsync("/account/profile");
            await WaitForInteractiveAsync(page);
            var section = page.GetByTestId("profile-security");
            await section.GetByTestId("security-add-passkey-button").ClickAsync();
            await section.GetByLabel("Name (optional)").FillAsync("Laptop");
            await SignInScreenshots.ShootAsync(page, "profile-add-passkey", arabic: false);
            await section.GetByTestId("security-passkey-create").ClickAsync();
            await Expect(section.GetByTestId("security-method-name")).ToHaveTextAsync(["Laptop"]);
            await Expect(section.Locator("[data-testid=security-method][data-kind=passkey]")).ToHaveCountAsync(1);
            await SignInScreenshots.ShootAsync(page, "profile-passkey");

            // The identity can be confirmed with the passkey (the profile's "Confirm with a passkey").
            var confirmed = await page.EvaluateAsync<System.Text.Json.JsonElement>("() => window.ci.passkeys.reauthenticate()");
            Assert.True(confirmed.GetProperty("ok").GetBoolean());
            Assert.False(string.IsNullOrEmpty(confirmed.GetProperty("data").GetProperty("token").GetString()));

            // Sign-in without user name and password.
            await context.ClearCookiesAsync(new() { Name = "ContextIndex.Auth" });
            await page.GotoAsync("/account/login");
            await Expect(page.GetByTestId("login-passkey")).ToBeVisibleAsync();
            await SignInScreenshots.ShootAsync(page, "login-passkey");
            await page.GetByTestId("login-passkey").ClickAsync();
            await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
            await page.GotoAsync("/account/profile");
            await Expect(page.GetByTestId("profile-security")).ToBeVisibleAsync();
            // The circuit is up before the sign-in cookie goes (see above: otherwise its WebSocket is refused).
            await WaitForInteractiveAsync(page);

            // After the password, the passkey is the second factor.
            await context.ClearCookiesAsync(new() { Name = "ContextIndex.Auth" });
            await PasswordAsync(page, "pia", "Pia-Password-1234");
            await Expect(page).ToHaveURLAsync(new Regex("/account/two-factor"));
            await Expect(page.GetByTestId("two-factor-passkey")).ToBeVisibleAsync();
            await SignInScreenshots.ShootAsync(page, "two-factor-passkey");
            await page.GetByTestId("two-factor-passkey").ClickAsync();
            await page.WaitForURLAsync(url => !url.Contains("/account/two-factor", StringComparison.Ordinal));
            var audit = await Server.WithScopeAsync(async sp => await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                sp.GetRequiredService<IIdentityDb>().AuditEvents.Where(e => e.Target == "pia" || e.Actor == "pia")));
            Assert.Contains(audit, e => e.Action == "user.sign-in-method-added" && e.Details!.Contains("kind=passkey; name=Laptop", StringComparison.Ordinal));
            Assert.Contains(audit, e => e.Action == "login.succeeded" && e.Details == "factors: passkey");
            Assert.Contains(audit, e => e.Action == "login.succeeded" && e.Details == "factors: password + passkey");
            Assert.Contains(audit, e => e.Action == "user.reauthenticated" && e.Details!.Contains("passkey", StringComparison.Ordinal));

            // Rename and remove the passkey (stored by ASP.NET Core Identity).
            await page.GotoAsync("/account/profile");
            await WaitForInteractiveAsync(page);
            section = page.GetByTestId("profile-security");
            await section.GetByTestId("security-method-rename").ClickAsync();
            await page.Locator("dialog[open]").GetByLabel("Name (optional)").FillAsync("Work laptop");
            await page.Locator("dialog[open]").GetByTestId("security-rename-save").ClickAsync();
            await Expect(section.GetByTestId("security-method-name")).ToHaveTextAsync(["Work laptop"]);
            await section.GetByTestId("security-method-remove").ClickAsync();
            await page.Locator("dialog[open]").Last.GetByRole(AriaRole.Button, new() { Name = "Remove", Exact = true }).ClickAsync();
            await Expect(section.GetByTestId("security-no-methods")).ToBeVisibleAsync();
            var left = await Server.WithScopeAsync(sp => sp.GetRequiredService<SignInMethodService>().CountsAsync(AppServer.AdminScope, CancellationToken.None));
            Assert.DoesNotContain(left, c => c.Value.Passkeys > 0);
        }
        finally
        {
            await context.CloseAsync();
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task On_an_ip_address_the_profile_explains_where_passkeys_work_and_the_sign_in_page_stays_clean()
    {
        await GotoAsync("/account/profile");
        await Expect(Page.GetByTestId("passkey-unavailable")).ToContainTextAsync(LocalhostUrl);
        await Expect(Page.GetByTestId("security-add-passkey-button")).ToHaveCountAsync(0);
        await SignInScreenshots.ShootAsync(Page, "profile-passkey-ip-address", arabic: false);
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Expect(Page.GetByTestId("login-passkey")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }
}

/// <summary>An SMS provider for the browser tests: nothing is sent, the texts are kept.</summary>
public sealed class FakeSmsSender : ISmsSender
{
    public System.Collections.Concurrent.ConcurrentQueue<(string To, string Text)> Sent { get; } = new();
    public Task<bool> AvailableAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
    public Task<SignInSendResult> SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default)
    {
        Sent.Enqueue((phoneNumber, message));
        return Task.FromResult(SignInSendResult.Ok);
    }
}

/// <summary>A server with a fake SMS provider (these tests change the sign-in policy and the e-mail settings).</summary>
public sealed class CodeMethodsServerFixture : ServerFixture
{
    public FakeSmsSender Sms { get; } = new();

    protected override AppServerOptions Options => new()
    {
        ConfigureServices = services => services.Replace(ServiceDescriptor.Singleton<ISmsSender>(Sms)),
        Settings = SignInTestSettings.Settings,
    };
}

/// <summary>
/// Codes by e-mail and SMS and sign-in links through the real pages, with the e-mails captured by an SMTP sink and SMS by a fake provider; and
/// previews of the new e-mails in English and Arabic.
/// </summary>
[Collection(SignInMethodsCollection.Name)]
public sealed class CodeMethodBrowserTests(CodeMethodsServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<CodeMethodsServerFixture>(fixture, playwright), IClassFixture<CodeMethodsServerFixture>
{
    private static string CodeIn(string? text) => Regex.Match(text ?? "", @"\b(\d{6})\b").Groups[1].Value;

    private static async Task<MimeKit.MimeMessage> MailAsync(ContextIndex.IntegrationTests.Notifications.FakeSmtpServer smtp, int count)
    {
        for (var i = 0; i < 150 && smtp.Messages.Count < count; i++) await Task.Delay(100);
        Assert.True(smtp.Messages.Count >= count, $"Expected {count} e-mail(s), got {smtp.Messages.Count}.");
        return MimeKit.MimeMessage.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(smtp.Messages.ToArray()[count - 1].Data)));
    }

    private Task SmtpAsync(int port) => Server.WithScopeAsync(async sp =>
    {
        var store = sp.GetRequiredService<ContextIndex.Modules.Notifications.NotificationSettingsStore>();
        var settings = (await store.GetAsync()).Clone();
        settings.Email = new ContextIndex.Modules.Notifications.EmailChannelSettings
        {
            Enabled = true, Host = "127.0.0.1", Port = port, Security = ContextIndex.Modules.Notifications.SmtpSecurityModes.None, FromAddress = "ci@example.com",
        };
        await store.SaveAsync(settings, "e2e", null);
        Assert.True((await sp.GetRequiredService<ContextIndex.Modules.Notifications.NotificationAdminService>().TestEmailAsync(AppServer.AdminScope, "admin@example.com",
            CancellationToken.None)).Success);
    });

    private Task SetPolicyAsync(bool sms, bool links) => Server.WithScopeAsync(async sp =>
    {
        var store = sp.GetRequiredService<SignInPolicyStore>();
        var policy = (await store.GetAsync()).Clone();
        policy.AllowSms = sms;
        policy.AllowSignInLinks = links;
        await store.SaveAsync(policy, "e2e", null);
    });

    private async Task PasswordAsync(string user, string password)
    {
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password").FillAsync(password);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in", Exact = true }).ClickAsync();
        await Page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Codes_by_e_mail_and_sms_and_a_sign_in_link_work_through_the_pages()
    {
        await using var smtp = new ContextIndex.IntegrationTests.Notifications.FakeSmtpServer();
        await SmtpAsync(smtp.Port);
        await SetPolicyAsync(sms: true, links: true);
        try
        {
            await Server.WithScopeAsync(sp => sp.GetRequiredService<UserService>().CreateAsync(AppServer.AdminScope, "nina", "Nina", "nina@example.com", "Nina-Password-123",
                Roles.Reader, CancellationToken.None));
            await PasswordAsync("nina", "Nina-Password-123");
            await SaveRecoveryCodesAsync();
            await GotoAsync("/account/profile");
            var section = Page.GetByTestId("profile-security");

            // Codes by e-mail: the address is confirmed with a code first.
            var mails = smtp.Messages.Count;
            await section.GetByTestId("security-add-email-button").ClickAsync();
            await section.GetByTestId("security-code-send").ClickAsync();
            await Expect(section.GetByTestId("security-code-sent")).ToContainTextAsync("n•••@example.com");
            var verify = await MailAsync(smtp, mails + 1);
            await section.GetByLabel("Code", new() { Exact = true }).FillAsync(CodeIn(verify.TextBody));
            await section.GetByTestId("security-code-confirm").ClickAsync();
            await ExpectSnackbarAsync("Codes by e-mail were added.");

            // Codes by SMS: the number is confirmed with a code first.
            await section.GetByTestId("security-add-sms-button").ClickAsync();
            await section.GetByLabel("Mobile phone number").FillAsync("+41 79 444 55 66");
            await section.GetByTestId("security-code-send").ClickAsync();
            await Expect(section.GetByTestId("security-code-sent")).ToContainTextAsync("+41 ••••••• 66");
            await section.GetByLabel("Name (optional)").FillAsync("Mobile");
            await section.GetByLabel("Code", new() { Exact = true }).FillAsync(CodeIn(Fixture.Sms.Sent.Last().Text));
            await section.GetByTestId("security-code-confirm").ClickAsync();
            await ExpectSnackbarAsync("Codes by SMS were added.");
            await Expect(section.GetByTestId("security-method")).ToHaveCountAsync(2);
            await SignInScreenshots.ShootAsync(Page, "profile-code-methods");

            // The second step with a code by e-mail.
            await PasswordAsync("nina", "Nina-Password-123");
            await Expect(Page).ToHaveURLAsync(new Regex("/account/two-factor"));
            mails = smtp.Messages.Count;
            await Page.GetByTestId("two-factor-send").ClickAsync();
            await Expect(Page.GetByTestId("two-factor-sent")).ToContainTextAsync("n•••@example.com");
            await SignInScreenshots.ShootAsync(Page, "two-factor-email", arabic: false);
            var mail = await MailAsync(smtp, mails + 1);
            await Page.GetByLabel("Code", new() { Exact = true }).FillAsync(CodeIn(mail.TextBody));
            await Page.GetByTestId("two-factor-verify").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/$"));

            // A sign-in link (the second factor still follows: by SMS this time).
            await SwitchUserAsync(null, null);
            await Page.GotoAsync("/account/login");
            await SignInScreenshots.ShootAsync(Page, "login-all-options");
            await Page.GetByTestId("login-sign-in-link").ClickAsync();
            await SignInScreenshots.ShootAsync(Page, "sign-in-link-request");
            mails = smtp.Messages.Count;
            await Page.GetByLabel("User name or e-mail address").FillAsync("nina@example.com");
            await Page.GetByTestId("sign-in-link-send").ClickAsync();
            await Expect(Page.GetByTestId("sign-in-link-sent")).ToBeVisibleAsync();
            await SignInScreenshots.ShootAsync(Page, "sign-in-link-sent", arabic: false);
            var linkMail = await MailAsync(smtp, mails + 1);
            var link = Regex.Match(linkMail.TextBody ?? "", @"https?://[^\s]+/account/sign-in-link/confirm\?token=[^\s]+").Value;
            await Page.GotoAsync(link);
            await SignInScreenshots.ShootAsync(Page, "sign-in-link-confirm", arabic: false);
            await Page.GetByTestId("sign-in-link-continue").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/account/two-factor"));
            await Page.GetByTestId("two-factor-way-sms").ClickAsync();
            var texts = Fixture.Sms.Sent.Count;
            await Page.GetByTestId("two-factor-send").ClickAsync();
            await Expect(Page.GetByTestId("two-factor-sent")).ToContainTextAsync("+41 ••••••• 66");
            await SignInScreenshots.ShootAsync(Page, "two-factor-sms");
            Assert.Equal(texts + 1, Fixture.Sms.Sent.Count);
            await Page.GetByLabel("Code", new() { Exact = true }).FillAsync(CodeIn(Fixture.Sms.Sent.Last().Text));
            await Page.GetByTestId("two-factor-verify").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex("/$"));

            // A forwarded link (another browser) is refused.
            await SwitchUserAsync(null, null);
            await Page.GotoAsync("/account/sign-in-link");
            mails = smtp.Messages.Count;
            await Page.GetByLabel("User name or e-mail address").FillAsync("nina");
            await Page.GetByTestId("sign-in-link-send").ClickAsync();
            await Expect(Page.GetByTestId("sign-in-link-sent")).ToBeVisibleAsync();
            var forwardedLink = Regex.Match((await MailAsync(smtp, mails + 1)).TextBody ?? "", @"https?://[^\s]+/account/sign-in-link/confirm\?token=[^\s]+").Value;
            await SwitchUserAsync(null, null);
            await Page.GotoAsync(forwardedLink);
            await Page.GetByTestId("sign-in-link-continue").ClickAsync();
            await Expect(Page.GetByTestId("sign-in-link-invalid")).ToContainTextAsync("requested in another browser");
            await SignInScreenshots.ShootAsync(Page, "sign-in-link-other-browser", arabic: false);
        }
        finally
        {
            await SetPolicyAsync(sms: false, links: false);
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_code_and_link_e_mails_render_in_english_and_arabic_light_and_dark()
    {
        var directory = RecoveryScreenshots.Directory is { } root ? Path.Combine(root, "emails") : null;
        if (directory is not null) Directory.CreateDirectory(directory);
        var mailer = Server.Services.GetRequiredService<ContextIndex.Modules.Notifications.SignInMailer>();
        foreach (var culture in new[] { "en", "ar" })
        {
            var user = new ApplicationUser { UserName = "mira", DisplayName = culture == "ar" ? "ميرا" : "Mira Keller" };
            foreach (var (name, content) in new[]
                     {
                         ("sign-in-code", mailer.CodeContent(culture, user, "482913", SignInCodePurpose.SignIn, "ci-server-01")),
                         ("verify-code", mailer.CodeContent(culture, user, "482913", SignInCodePurpose.Verify, "ci-server-01")),
                         ("sign-in-link", mailer.LinkContent(culture, user, "https://contextindex.example.com/account/sign-in-link/confirm?token=Example", "ci-server-01")),
                     })
            {
                var html = ContextIndex.Modules.Notifications.Channels.EmailLayout.PreviewHtml(content);
                Assert.Contains(culture == "ar" ? "dir=\"rtl\"" : "dir=\"ltr\"", html, StringComparison.Ordinal);
                if (name != "sign-in-link") Assert.Contains("482913", html, StringComparison.Ordinal);
                foreach (var (scheme, schemeName) in new[] { (ColorScheme.Light, "light"), (ColorScheme.Dark, "dark") })
                {
                    await Page.SetViewportSizeAsync(760, 900);
                    await Page.EmulateMediaAsync(new() { ColorScheme = scheme });
                    await Page.SetContentAsync(html);
                    Assert.False(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1"));
                    if (directory is not null)
                        await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, $"{name}-{culture}-{schemeName}.png"), FullPage = true });
                }
            }
        }
    }
}

/// <summary>
/// The code of the previous 30-second step (the current one stays free for the next sign-in, a step is accepted once). It is only
/// valid while the server still counts that step as the previous one, so the code is made at the start of a step: near a step's end
/// the test waits for the next step, otherwise a slow runner submits it after the boundary, two steps old, and it is refused.
/// </summary>
internal static class TotpTiming
{
    public static async Task<string> PreviousStepCodeAsync(string key)
    {
        var intoStep = DateTimeOffset.UtcNow.ToUnixTimeSeconds() % 30;
        if (intoStep > 12) await Task.Delay(TimeSpan.FromSeconds(30 - intoStep + 1));
        return AuthenticatorApp.Code(key, DateTimeOffset.UtcNow.AddSeconds(-30));
    }
}
