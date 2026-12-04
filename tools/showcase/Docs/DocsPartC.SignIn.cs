// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using ContextIndex.Modules.Notifications;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The sign-in pages and the account security screens (user guide "Signing in and account security", Administration → Sign-in methods,
/// the sign-in methods column of Users &amp; Access) on a host of their own (fresh data directory <c>data-signin</c>, local mode):
/// <list type="bullet">
/// <item>The browser opens it as <c>http://localhost:…</c> (passkeys need a host name; an IP address is never a relying party), with
/// Chromium's virtual authenticator where a passkey is created.</item>
/// <item>E-mail goes to <see cref="LocalMailbox"/> (a local SMTP capture in the role of MailDev) and is tested with the real test message,
/// so "Forgot password?", sign-in links and codes by e-mail are offered; codes are read from the captured messages.</item>
/// <item>Single sign-on is configured (an example authority that is never contacted) so the company sign-in button shows.</item>
/// <item>SMS: Twilio with an obvious placeholder account, sender and auth token, and one successful test recorded through the policy
/// store (no request is sent).</item>
/// </list>
/// Accounts: the administrator, <c>reader</c> (a passkey, an authenticator app and codes by e-mail; two recovery codes left),
/// <c>maintainer</c> (never signed in: codes pending, password only) and <c>operator</c> (no second factor; asked to set one up while
/// the policy requires it for everyone).
/// </summary>
public sealed partial class DocsPartC
{
    private const string SignInReaderPassword = "Reader-Docs-Password-1";
    private const string SignInMaintainerPassword = "Maintainer-Docs-Password-1";
    private const string SignInOperatorPassword = "Operator-Docs-Password-1";

    /// <summary>The auth card of the static account pages (sign-in, recovery, second step).</summary>
    private const string AuthCard = "main.ci-auth-card";

    public async Task CaptureSignInAsync(IBrowser browser)
    {
        var data = Path.Combine(options.WorkDirectory, "data-signin");
        if (Directory.Exists(data)) DemoSeeder.DeleteDirectory(data);
        log("Sign-in pages and account security (fresh data directory data-signin)");
        await using var mailbox = new LocalMailbox();
        // The confirmation of identity ("sudo mode") reads its clock here: moved forward for the capture that shows the confirmation form
        // (right after a sign-in it is not asked).
        var clock = new ShiftedTime();
        await using var target = await DemoHost.StartAsync(Path.Combine(options.RepositoryRoot, "src", "ContextIndex.Web"), data, services =>
        {
            DocsResourceProbe.Register(services);
            services.AddSingleton(new MailDeliveryRoute("capture", "127.0.0.1", mailbox.Port, new Uri("http://127.0.0.1:1080")));
            services.RemoveAll<ReauthenticationTokens>();
            services.AddSingleton(new ReauthenticationTokens(clock));
        }, new Dictionary<string, string>
        {
            ["ContextIndex:Monitoring:InstanceName"] = InstanceName,
            ["ContextIndex:RateLimiting:AuthPermitLimit"] = "1000",
            ["ContextIndex:Oidc:Enabled"] = "true",
            ["ContextIndex:Oidc:Authority"] = "https://login.example.org/realms/team",
            ["ContextIndex:Oidc:ClientId"] = "contextindex",
        });
        // Passkeys are offered on a host name only (http://localhost on the machine itself).
        var baseUrl = target.BaseUrl.Replace("127.0.0.1", "localhost", StringComparison.Ordinal);
        log($"  app running at {baseUrl} (data: data-signin)");

        var admin = await target.EnsureAdministratorAsync(DocsScenario.AdminUserName, DocsScenario.AdminDisplayName, "admin@example.org");
        var adminScope = DemoHost.AdminScope with { UserId = admin.Id, DisplayName = DocsScenario.AdminDisplayName };
        await SignInSeedAsync(target, adminScope, mailbox);
        var reader = await SignInCreateUserAsync(target, adminScope, "reader", "Reader", "reader@example.org", SignInReaderPassword, Roles.Reader);
        await SignInCreateUserAsync(target, adminScope, "maintainer", "Maintainer", "maintainer@example.org", SignInMaintainerPassword, Roles.Maintainer);
        var @operator = await SignInCreateUserAsync(target, adminScope, "operator", "Operator", "operator@example.org", SignInOperatorPassword, Roles.Reader);
        // Saved recovery codes for everybody but the maintainer (who has not signed in yet); the reader used eight of them.
        await SignInSaveCodesAsync(target, admin.Id, used: 0);
        await SignInSaveCodesAsync(target, reader, used: 8);
        await SignInSaveCodesAsync(target, @operator, used: 0);

        var key = await SignInReaderMethodsAsync(browser, baseUrl, mailbox);
        var readerState = await SignInReaderSessionAsync(browser, baseUrl, key);
        var adminState = await SignInPasswordSessionAsync(browser, baseUrl, DocsScenario.AdminUserName, DemoHost.AdminPassword);
        await SignInAcknowledgeAlertsAsync(target, adminScope);

        foreach (var variant in DocsVariant.All)
        {
            log($"  capturing sign-in pages {variant}");
            await SignInTryAsync("sign-in pages", variant, async () =>
            {
                await using var context = await SignInContextAsync(browser, baseUrl, variant, null);
                var page = await context.NewPageAsync();
                await SignInStaticAsync(page, "/account/login");
                await PageAsync(page, variant, "sign-in/page", "/account/login", new Regions
                {
                    { "form", "form[action='/account/login']" },
                    { "passkey", "[data-testid=login-passkey]" },
                    { "recovery-links", "[data-testid=login-recovery-links]" },
                    { "sign-in-link", "[data-testid=login-sign-in-link-area]" },
                    { "sso", "a[href^='/account/external']" },
                });

                await SignInStaticAsync(page, "/account/recover");
                await DetailAsync(page, variant, "sign-in/recover", AuthCard, new Regions
                {
                    { "user-name", ".ci-field:has(#userName)" },
                    { "code", ".ci-field:has(#code)" },
                    { "password", ".ci-field:has(#password)" },
                    { "confirm", ".ci-field:has(#confirmPassword)" },
                    { "submit", "[data-testid=recover-form] button[type=submit]" },
                });

                await SignInStaticAsync(page, "/account/forgot-password");
                await DetailAsync(page, variant, "sign-in/forgot-password", AuthCard, new Regions
                {
                    { "name-or-email", ".ci-field:has(#nameOrEmail)" },
                    { "send", "[data-testid=forgot-form] button[type=submit]" },
                    { "links", ".ci-auth-links" },
                });

                await SignInLinkFormAsync(page, variant);
            });

            // The second step after the password: the authenticator app selected, the passkey above, the other ways below.
            await SignInTryAsync("sign-in/two-factor", variant, async () =>
            {
                await using var context = await SignInContextAsync(browser, baseUrl, variant, null);
                var page = await context.NewPageAsync();
                await SignInPasswordAsync(page, "reader", SignInReaderPassword);
                await page.WaitForURLAsync(url => url.Contains("/account/two-factor", StringComparison.Ordinal));
                if (await page.Locator("[data-testid=two-factor-way-totp]").CountAsync() > 0)
                {
                    await page.Locator("[data-testid=two-factor-way-totp]").ClickAsync();
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                }
                await page.Locator("#code").WaitForAsync();
                await SettleAsync(page);
                await DetailAsync(page, variant, "sign-in/two-factor", AuthCard, new Regions
                {
                    { "passkey", "[data-testid=two-factor-passkey]" },
                    { "code", "[data-testid=two-factor-form] .ci-field:has(#code)" },
                    { "remember", "label.ci-check:has(#remember)" },
                    { "verify", "[data-testid=two-factor-verify]" },
                    { "other-ways", "[data-testid=two-factor-other-ways]" },
                });
            });

            // The first sign-in of an account an administrator created: the recovery codes come first (a new set on every visit).
            await SignInTryAsync("sign-in/recovery-codes", variant, async () =>
            {
                await using var context = await SignInContextAsync(browser, baseUrl, variant, null);
                var page = await context.NewPageAsync();
                await SignInPasswordAsync(page, "maintainer", SignInMaintainerPassword);
                await page.WaitForURLAsync(url => url.Contains("/account/recovery-codes", StringComparison.Ordinal));
                await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                await SettleAsync(page);
                await PageAsync(page, variant, "sign-in/recovery-codes", "/account/recovery-codes", DocsScenario.RecoveryCodeRegions);
            });

            // The reader's profile: two recovery codes left, and the security section with the confirmation of identity asked.
            await SignInTryAsync("profile", variant, async () =>
            {
                await using var context = await SignInContextAsync(browser, baseUrl, variant, readerState);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/account/profile");
                await DetailAsync(page, variant, "profile/citation-links", "[data-ui-id='account.profile.citation-links']", new Regions
                {
                    { "style", "[data-ui-id='account.profile.citation-links.style']" },
                });
                await DetailAsync(page, variant, "profile/account", "[data-ui-id='account.profile.account']");
                await DetailAsync(page, variant, "profile/password-fields", "[data-ui-id='account.profile.password']", new Regions
                {
                    { "current", "[data-ui-id='account.profile.password.current-password']" },
                    { "new", "[data-ui-id='account.profile.password.password']" },
                    { "confirm", "[data-ui-id='account.profile.password.confirm-password']" },
                });
                await page.Locator("[data-testid=recovery-codes-left]").WaitForAsync();
                await SettleAsync(page);
                await DetailAsync(page, variant, "profile/recovery-codes", "[data-testid=profile-recovery-codes]", new Regions
                {
                    { "left", "[data-testid=recovery-codes-left]" },
                    { "warning", "[data-testid=recovery-codes-low]" },
                    { "password", ".ci-field:has(#recovery-current-password)" },
                    { "create", "[data-testid=recovery-codes-regenerate]" },
                });
                clock.Offset = ReauthenticationTokens.RecentSignIn + TimeSpan.FromMinutes(1);
                try
                {
                    await GotoAsync(page, "/account/profile");
                    await page.Locator("[data-testid=security-confirm]").WaitForAsync();
                    await SettleAsync(page);
                    await DetailAsync(page, variant, "profile/security", "[data-testid=profile-security]", new Regions
                    {
                        { "confirm", "[data-testid=security-confirm]" },
                        { "methods", "union:[data-testid=security-method] .ci-security-method-text" },
                        { "method-actions", "[data-testid=security-method] >> nth=0 >> .ci-cluster-end" },
                        { "add", "[data-testid=security-add-buttons]" },
                        { "devices", ".ci-security-devices" },
                    });
                }
                finally
                {
                    clock.Offset = TimeSpan.Zero;
                }
                // Renaming a sign-in method (not saved).
                await GuardAsync($"profile/rename-method [{variant}]", async () =>
                {
                    await GotoAsync(page, "/account/profile");
                    await page.Locator("[data-testid=security-method]").First.Locator(".ci-cluster-end button").First.ClickAsync();
                    await page.Locator("dialog[data-testid=security-rename-dialog]").WaitForAsync();
                    await SettleAsync(page, 300);
                    await DetailAsync(page, variant, "profile/rename-method", "dialog[data-testid=security-rename-dialog]");
                    await page.Keyboard.PressAsync("Escape");
                });
            });

            // Administration: the sign-in policy, the SMS provider and the sign-in methods of the accounts.
            await SignInTryAsync("administration", variant, async () =>
            {
                await using var context = await SignInContextAsync(browser, baseUrl, variant, adminState);
                var page = await context.NewPageAsync();
                await GotoAsync(page, "/admin/notifications");
                await DetailAsync(page, variant, "notifications/mail-capture", "[data-ui-id='admin.notifications.mail-capture']");
                await GotoAsync(page, "/admin/sign-in");
                await page.Locator("[data-testid=sign-in-sms-provider]").WaitForAsync();
                await SettleAsync(page);
                await PageAsync(page, variant, "sign-in-methods/page", "/admin/sign-in", new Regions
                {
                    { "requirement", "[data-testid=sign-in-policy-requirement]" },
                    { "methods", "[data-testid=sign-in-policy-methods]" },
                    { "sms", "[data-testid=sign-in-sms-provider]" },
                });
                await page.Locator("#sign-in-allow-passkeys").ClickAsync();
                await DetailAsync(page, variant, "sign-in-methods/save-bar", "[data-ui-id='admin.sign-in.save-bar']");
                await page.Locator("[data-ui-id='admin.sign-in.discard']").ClickAsync();
                await page.Locator("[data-ui-id='admin.sign-in.save-bar']").WaitForAsync(new() { State = WaitForSelectorState.Detached });
                await page.Locator("#sms-test-to").FillAsync("+15005550006");
                await page.WaitForTimeoutAsync(300);
                await DetailAsync(page, variant, "sign-in-methods/sms", "[data-testid=sign-in-sms-provider]", new Regions
                {
                    { "provider", ".ci-field:has(#sms-provider)" },
                    { "account", ".ci-field:has(#sms-twilio-sid)" },
                    { "sender", ".ci-field:has(#sms-twilio-from)" },
                    { "token", ".ci-field:has(#sms-twilio-token)" },
                    { "test", ".ci-sms-test" },
                    { "result", "[data-testid=sms-test-result]" },
                });

                // The row buttons show in the row only while the table's box is wide enough (else one Actions menu): a wider window.
                await GotoAsync(page, "/admin/users");
                await page.Locator("tbody tr", new() { HasText = "reader@example.org" }).First.WaitForAsync();
                await page.SetViewportSizeAsync(1600, DocsShots.ViewportHeight);
                try
                {
                    await SettleAsync(page);
                    const string readerRow = "tbody tr:has-text('reader@example.org')";
                    await DetailAsync(page, variant, "users/sign-in-methods", ".ci-page > section.ci-section:nth-of-type(1)", new Regions
                    {
                        { "codes-badge", $"{readerRow} [data-testid=recovery-codes-few]" },
                        { "methods", $"{readerRow} [data-testid=user-sign-in-methods] .ci-cluster" },
                        { "password-only", "tbody tr:has-text('maintainer@example.org') [data-testid=user-password-only]" },
                        { "regenerate", $"{readerRow} [data-testid=regenerate-recovery-codes]" },
                        { "reset-methods", $"{readerRow} [data-testid=reset-sign-in-methods]" },
                    });
                }
                finally
                {
                    await page.SetViewportSizeAsync(DocsShots.ViewportWidth, DocsShots.ViewportHeight);
                }
            });
            shots.Save();
        }

        // The pages the e-mail links open: a sign-in link and a password reset link of the operator, each requested once and opened in every
        // variant (opening signs nobody in and uses nothing up; the sign-in link works only in the requesting browser, so its cookies are
        // copied into each variant's context). Neither form is submitted: the operator's password stays as it is.
        var links = await SignInRequestLinksAsync(browser, baseUrl, mailbox);
        if (links is { } requested)
        {
            foreach (var variant in DocsVariant.All)
                await SignInTryAsync("sign-in/sign-in-link-confirm, sign-in/reset-password", variant, async () =>
                {
                    await using var context = await SignInContextAsync(browser, baseUrl, variant, null);
                    await context.AddCookiesAsync(requested.Cookies);
                    var page = await context.NewPageAsync();
                    await SignInLinkPagesAsync(page, variant, requested);
                });
            shots.Save();
        }

        // A second factor required for everyone: the operator, who has none, is asked to set one up right after the password.
        await SignInPolicyAsync(target, p => p.Requirement = TwoFactorRequirement.Everyone);
        try
        {
            foreach (var variant in DocsVariant.All)
                await SignInTryAsync("sign-in/two-factor-setup", variant, async () =>
                {
                    await using var context = await SignInContextAsync(browser, baseUrl, variant, null);
                    var page = await context.NewPageAsync();
                    await SignInPasswordAsync(page, "operator", SignInOperatorPassword);
                    await page.WaitForURLAsync(url => url.Contains("/account/two-factor/setup", StringComparison.Ordinal));
                    await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                    await page.Locator("[data-testid=two-factor-setup-authenticator] .ci-authenticator-code").WaitForAsync();
                    await SettleAsync(page);
                    await PageAsync(page, variant, "sign-in/two-factor-setup", "/account/two-factor/setup", new Regions
                    {
                        { "passkey", "[data-testid=two-factor-setup-passkey]" },
                        { "authenticator", "[data-testid=two-factor-setup-authenticator] .ci-authenticator-steps" },
                        { "qr", "[data-testid=two-factor-setup-authenticator] .ci-authenticator-code" },
                        { "code", ".ci-field:has(#authenticator-code)" },
                        { "email", "[data-testid=two-factor-setup-email]" },
                    });
                });
        }
        finally
        {
            await SignInPolicyAsync(target, p => p.Requirement = TwoFactorRequirement.Optional);
            shots.Save();
        }
    }

    // ------------------------------------------------------------------ seeding

    /// <summary>E-mail through the local mailbox (tested), and the sign-in policy: every method allowed, devices remembered 30 days, SMS by Twilio.</summary>
    private static async Task SignInSeedAsync(DemoHost target, AccessScope scope, LocalMailbox mailbox)
    {
        await target.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<NotificationSettingsStore>();
            var settings = (await store.GetAsync()).Clone();
            settings.Email = new EmailChannelSettings
            {
                Enabled = true, Host = "localhost", Port = mailbox.Port, Security = SmtpSecurityModes.None, FromAddress = "contextindex@example.test",
            };
            await store.SaveAsync(settings, "docs", null);
            var test = await sp.GetRequiredService<NotificationAdminService>().TestEmailAsync(scope, "admin@example.org", CancellationToken.None);
            if (!test.Success) throw new InvalidOperationException($"The test e-mail to the local mailbox failed: {test.Error}");
        });
        await SignInPolicyAsync(target, policy =>
        {
            policy.Requirement = TwoFactorRequirement.Optional;
            policy.AllowAuthenticatorApp = true;
            policy.AllowPasskeys = true;
            policy.AllowEmailCodes = true;
            policy.AllowSignInLinks = true;
            policy.AllowSms = true;
            policy.RememberDeviceDays = 30;
            policy.Sms = new SmsProviderSettings
            {
                Provider = SmsProviders.Twilio,
                // Placeholders, not an account: Twilio's documented test sender number and an all-zero account SID.
                TwilioAccountSid = "AC" + new string('0', 32),
                TwilioFrom = "+15005550006",
            };
        });
        await target.WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<SignInPolicyStore>();
            await store.SetSecretAsync(SignInSecrets.TwilioAuthToken, "placeholder-auth-token-for-the-documentation", "docs", null);
            // One successful test, recorded as the test button records it (no SMS is sent from the generator).
            await store.RecordSmsTestAsync((await store.GetAsync()).Sms, true, null);
        });
    }

    private static Task SignInPolicyAsync(DemoHost target, Action<SignInPolicy> change) => target.WithScopeAsync(async sp =>
    {
        var store = sp.GetRequiredService<SignInPolicyStore>();
        var policy = (await store.GetAsync()).Clone();
        change(policy);
        await store.SaveAsync(policy, "docs", null);
    });

    private static Task<string> SignInCreateUserAsync(DemoHost target, AccessScope scope, string name, string displayName, string email, string password,
        string role) => target.WithScopeAsync(async sp =>
        (await sp.GetRequiredService<UserService>().CreateAsync(scope, name, displayName, email, password, role, CancellationToken.None)).Id);

    /// <summary>A saved set of recovery codes (as after "I have saved my recovery codes"), of which <paramref name="used"/> were used.</summary>
    private static Task SignInSaveCodesAsync(DemoHost target, string userId, int used) => target.WithScopeAsync(async sp =>
    {
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        var recovery = sp.GetRequiredService<PasswordRecoveryService>();
        var set = await recovery.GenerateAsync((await users.FindByIdAsync(userId))!, CancellationToken.None);
        if (!await recovery.ConfirmAsync(userId, set.BatchId, CancellationToken.None))
            throw new InvalidOperationException($"The recovery codes of {userId} could not be confirmed.");
        foreach (var code in set.Codes.Take(used))
        {
            var user = (await users.FindByIdAsync(userId))!;
            if (!(await recovery.RedeemForSignInAsync(user, code, CancellationToken.None)).Succeeded)
                throw new InvalidOperationException("A recovery code could not be used.");
        }
    });

    /// <summary>
    /// The reader adds a passkey (Chromium's virtual authenticator), an authenticator app and codes by e-mail in the profile, right after
    /// signing in (no confirmation needed then). Returns the authenticator key.
    /// </summary>
    private async Task<string> SignInReaderMethodsAsync(IBrowser browser, string baseUrl, LocalMailbox mailbox)
    {
        await using var context = await SignInContextAsync(browser, baseUrl, DocsVariant.English, null);
        var page = await context.NewPageAsync();
        var cdp = await context.NewCDPSessionAsync(page);
        await cdp.SendAsync("WebAuthn.enable");
        await cdp.SendAsync("WebAuthn.addVirtualAuthenticator", new Dictionary<string, object>
        {
            ["options"] = new Dictionary<string, object>
            {
                ["protocol"] = "ctap2", ["transport"] = "internal", ["hasResidentKey"] = true, ["hasUserVerification"] = true,
                ["isUserVerified"] = true, ["automaticPresenceSimulation"] = true,
            },
        });
        await SignInPasswordAsync(page, "reader", SignInReaderPassword);
        await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
        await GotoAsync(page, "/account/profile");
        var section = page.Locator("[data-testid=profile-security]");

        await section.Locator("[data-testid=security-add-passkey-button]").ClickAsync();
        await section.Locator("[data-testid=security-add-passkey] input").First.FillAsync("Laptop");
        await section.Locator("[data-testid=security-passkey-create]").ClickAsync();
        await section.Locator("[data-testid=security-method][data-kind=passkey]").WaitForAsync();

        await section.Locator("[data-testid=security-add-authenticator-button]").ClickAsync();
        var setup = section.Locator("[data-testid=security-add-authenticator]");
        var key = (await setup.Locator("[data-testid=authenticator-key]").InnerTextAsync()).Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
        await setup.GetByLabel("Name (optional)").FillAsync("Phone");
        await setup.GetByLabel("Code from the authenticator app").FillAsync(AuthenticatorApp.Code(key, DateTimeOffset.UtcNow.AddSeconds(-30)));
        await setup.Locator("[data-testid=security-authenticator-confirm]").ClickAsync();
        await section.Locator("[data-testid=security-method][data-kind=totp]").WaitForAsync();

        var mails = mailbox.Messages.Count;
        await section.Locator("[data-testid=security-add-email-button]").ClickAsync();
        await section.Locator("[data-testid=security-code-send]").ClickAsync();
        await section.Locator("[data-testid=security-code-sent]").WaitForAsync();
        await section.GetByLabel("Code", new() { Exact = true }).FillAsync(await SignInMailCodeAsync(mailbox, mails + 1));
        await section.Locator("[data-testid=security-code-confirm]").ClickAsync();
        await section.Locator("[data-testid=security-method][data-kind=email]").WaitForAsync();
        log("  reader: passkey, authenticator app and codes by e-mail added");
        return key;
    }

    /// <summary>The reader's session for the profile captures: password, the authenticator code, and this device remembered.</summary>
    private static async Task<string> SignInReaderSessionAsync(IBrowser browser, string baseUrl, string key)
    {
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = baseUrl, Locale = "en-US" });
        var page = await context.NewPageAsync();
        await SignInPasswordAsync(page, "reader", SignInReaderPassword);
        await page.WaitForURLAsync(url => url.Contains("/account/two-factor", StringComparison.Ordinal));
        if (await page.Locator("[data-testid=two-factor-way-totp]").CountAsync() > 0)
        {
            await page.Locator("[data-testid=two-factor-way-totp]").ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        }
        await page.Locator("#code").FillAsync(AuthenticatorApp.Code(key, DateTimeOffset.UtcNow));
        if (await page.Locator("#remember").CountAsync() > 0) await page.Locator("#remember").CheckAsync();
        await page.Locator("[data-testid=two-factor-verify]").ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/account/two-factor", StringComparison.Ordinal));
        return await context.StorageStateAsync();
    }

    private static async Task<string> SignInPasswordSessionAsync(IBrowser browser, string baseUrl, string userName, string password)
    {
        await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = baseUrl, Locale = "en-US" });
        var page = await context.NewPageAsync();
        await SignInPasswordAsync(page, userName, password);
        await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
        return await context.StorageStateAsync();
    }

    private static async Task SignInPasswordAsync(IPage page, string userName, string password)
    {
        await page.GotoAsync("/account/login");
        await page.Locator("#userName").FillAsync(userName);
        await page.Locator("#password").FillAsync(password);
        await page.Locator("form[action='/account/login'] button[type=submit]").ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
    }

    /// <summary>The six-digit code of the <paramref name="count"/>-th message the mailbox received.</summary>
    private static async Task<string> SignInMailCodeAsync(LocalMailbox mailbox, int count)
    {
        for (var i = 0; i < 150 && mailbox.Messages.Count < count; i++) await Task.Delay(100);
        if (mailbox.Messages.Count < count) throw new TimeoutException("The code e-mail did not arrive in the local mailbox.");
        var data = mailbox.Messages.ToArray()[count - 1].Data;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(data));
        var message = MimeKit.MimeMessage.Load(stream);
        var code = Regex.Match(message.TextBody ?? message.HtmlBody ?? "", @"\b(\d{6})\b").Groups[1].Value;
        return code.Length == 6 ? code : throw new InvalidOperationException("The e-mail holds no six-digit code.");
    }

    /// <summary>Passwordless sign-in: the request form of a single-use link by e-mail (its own method: the address is its route).</summary>
    private async Task SignInLinkFormAsync(IPage page, DocsVariant variant)
    {
        await page.GotoAsync("/account/sign-in-link");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SettleAsync(page);
        await DetailAsync(page, variant, "sign-in/sign-in-link", AuthCard, new Regions
        {
            { "name-or-email", ".ci-field:has(#nameOrEmail)" },
            { "send", "[data-testid=sign-in-link-send]" },
        });
    }

    /// <summary>The page a sign-in link opens ("Continue signing in") and the page of a password reset link (choose a new password).</summary>
    private async Task SignInLinkPagesAsync(IPage page, DocsVariant variant, RequestedLinks links)
    {
        await page.GotoAsync($"/account/sign-in-link/confirm?{links.SignInQuery}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SettleAsync(page);
        await DetailAsync(page, variant, "sign-in/sign-in-link-confirm", AuthCard, new Regions
        {
            { "continue", "[data-testid=sign-in-link-continue]" },
        });
        await page.GotoAsync($"/account/reset-password?{links.ResetQuery}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SettleAsync(page);
        await DetailAsync(page, variant, "sign-in/reset-password", AuthCard, new Regions
        {
            { "password", ".ci-field:has(#password)" },
            { "confirm", ".ci-field:has(#confirmPassword)" },
            { "submit", "[data-testid=reset-form] button[type=submit]" },
        });
    }

    /// <summary>The query strings (with their tokens) of the two links, and the cookies of the browser that requested them.</summary>
    private sealed record RequestedLinks(string SignInQuery, string ResetQuery, IReadOnlyList<Microsoft.Playwright.Cookie> Cookies);

    /// <summary>
    /// Requests a sign-in link and a password reset link for the operator through the real forms and reads both from the local mailbox
    /// (paths with their tokens), with the cookies of the requesting browser. Null (and a listed failure) when a mail does not arrive.
    /// </summary>
    private async Task<RequestedLinks?> SignInRequestLinksAsync(IBrowser browser, string baseUrl, LocalMailbox mailbox)
    {
        try
        {
            await using var context = await browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = baseUrl, Locale = "en-US" });
            var page = await context.NewPageAsync();
            var mails = mailbox.Messages.Count;
            await SignInStaticAsync(page, "/account/sign-in-link");
            await page.Locator("#nameOrEmail").FillAsync("operator");
            await page.Locator("[data-testid=sign-in-link-send]").ClickAsync();
            await page.Locator("[data-testid=sign-in-link-sent]").WaitForAsync();
            var signIn = await SignInMailLinkAsync(mailbox, mails + 1, "/account/sign-in-link/confirm");
            mails = mailbox.Messages.Count;
            await SignInStaticAsync(page, "/account/forgot-password");
            await page.Locator("#nameOrEmail").FillAsync("operator");
            await page.Locator("[data-testid=forgot-form] button[type=submit]").ClickAsync();
            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            var reset = await SignInMailLinkAsync(mailbox, mails + 1, "/account/reset-password");
            var cookies = (await context.CookiesAsync())
                .Where(c => c.Name != ".AspNetCore.Culture")
                .Select(c => new Microsoft.Playwright.Cookie
                {
                    Name = c.Name, Value = c.Value, Domain = c.Domain, Path = c.Path, Expires = c.Expires, HttpOnly = c.HttpOnly, Secure = c.Secure, SameSite = c.SameSite,
                })
                .ToList();
            return new RequestedLinks(signIn, reset, cookies);
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException or InvalidOperationException)
        {
            Fail("sign-in and reset links", ex);
            return null;
        }
    }

    /// <summary>The query (without '?') of the first link to <paramref name="path"/> in the <paramref name="count"/>-th message of the mailbox.</summary>
    private static async Task<string> SignInMailLinkAsync(LocalMailbox mailbox, int count, string path)
    {
        for (var i = 0; i < 150 && mailbox.Messages.Count < count; i++) await Task.Delay(100);
        if (mailbox.Messages.Count < count) throw new TimeoutException($"The e-mail with the link to {path} did not arrive in the local mailbox.");
        var data = mailbox.Messages.ToArray()[count - 1].Data;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(data));
        var message = MimeKit.MimeMessage.Load(stream);
        var text = System.Net.WebUtility.HtmlDecode(message.TextBody ?? message.HtmlBody ?? "");
        var match = Regex.Match(text, @"https?://[^\s""'<>]+" + Regex.Escape(path) + @"[^\s""'<>]*");
        if (!match.Success) throw new InvalidOperationException($"The e-mail holds no link to {path}.");
        var link = new Uri(match.Value.TrimEnd('.', ',', ')'));
        if (link.AbsolutePath != path) throw new InvalidOperationException($"The e-mail links {link.AbsolutePath}, not {path}.");
        return link.Query.TrimStart('?');
    }

    /// <summary>Open alerts of the machine running the generator (resources) and setup notices are acknowledged before capturing.</summary>
    private Task SignInAcknowledgeAlertsAsync(DemoHost target, AccessScope adminScope) => target.WithScopeAsync(async sp =>
    {
        var service = sp.GetRequiredService<ContextIndex.Modules.Monitoring.Notifications.NotificationService>();
        var list = await service.ListAsync(adminScope, false, null, 500, CancellationToken.None);
        foreach (var item in list.Items.Where(n => n.AcknowledgedAt is null && n.Id != 0))
            await service.AcknowledgeAsync(adminScope, item.Id, CancellationToken.None);
    });

    // ------------------------------------------------------------------ browser

    private static async Task<IBrowserContext> SignInContextAsync(IBrowser browser, string baseUrl, DocsVariant variant, string? storageState)
    {
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = baseUrl,
            StorageState = storageState,
            Locale = variant.Locale,
            TimezoneId = "Europe/Zurich",
            ColorScheme = variant.Theme == "dark" ? ColorScheme.Dark : ColorScheme.Light,
            ViewportSize = new ViewportSize { Width = DocsShots.ViewportWidth, Height = DocsShots.ViewportHeight },
            DeviceScaleFactor = Capture.Scale,
            ReducedMotion = ReducedMotion.Reduce,
        });
        context.SetDefaultTimeout(30_000);
        await context.AddCookiesAsync([new Microsoft.Playwright.Cookie { Name = ".AspNetCore.Culture", Value = $"c={variant.Language}|uic={variant.Language}", Url = baseUrl }]);
        await context.AddInitScriptAsync($"try {{ localStorage.setItem('ci-theme', '{variant.Theme}'); }} catch (e) {{}}");
        return context;
    }

    /// <summary>A static server-rendered account page (excluded from interactive routing).</summary>
    private static async Task SignInStaticAsync(IPage page, string path)
    {
        await page.GotoAsync(path);
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SettleAsync(page);
    }

    /// <summary>One group of captures; a failure is listed at the end and does not stop the others.</summary>
    private async Task SignInTryAsync(string what, DocsVariant variant, Func<Task> capture)
    {
        try { await capture(); }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException or InvalidOperationException) { Fail($"{what} [{variant}]", ex); }
    }

    /// <summary>The system clock moved by <see cref="Offset"/> (only for the confirmation of identity of the sign-in host).</summary>
    private sealed class ShiftedTime : TimeProvider
    {
        public TimeSpan Offset { get; set; }
        public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
    }
}
