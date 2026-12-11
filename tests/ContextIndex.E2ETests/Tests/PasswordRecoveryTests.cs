// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.IntegrationTests.Notifications;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using MimeKit;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Screenshots of this feature (pages in light and dark, e-mails) when <c>CONTEXTINDEX_E2E_SCREENSHOTS</c> names a folder.</summary>
internal static class RecoveryScreenshots
{
    public static string? Directory => Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is { Length: > 0 } directory ? directory : null;

    public static async Task ShootAsync(IPage page, string name, bool themes = true)
    {
        if (Directory is not { } directory) return;
        System.IO.Directory.CreateDirectory(directory);
        foreach (var theme in themes ? new[] { "light", "dark" } : ["light"])
        {
            if (themes) await page.EvaluateAsync("t => document.documentElement.setAttribute('data-theme', t)", theme);
            await page.WaitForTimeoutAsync(200);
            await page.ScreenshotAsync(new() { Path = Path.Combine(directory, $"{name}-{theme}.png"), FullPage = true });
        }
    }
}

public sealed class SetupTokenFirstRunFixture : ServerFixture
{
    protected override AppServerOptions Options => new() { SeedAdministrator = false };
}

/// <summary>
/// First-run setup with the setup token (where to find it, an expired token, "Request a new token") and the recovery codes and e-mail
/// steps that follow the administrator form.
/// </summary>
public sealed class SetupTokenAndCodesTests(SetupTokenFirstRunFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SetupTokenFirstRunFixture>(fixture, playwright), IClassFixture<SetupTokenFirstRunFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    private sealed class PastClock(TimeSpan ago) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow - ago;
    }

    /// <summary>The token step: enters the token and continues (a refused token stays on the step with its error).</summary>
    private async Task SubmitTokenAsync(string token)
    {
        await Page.Locator("#setupToken").FillAsync(token);
        await Page.GetByTestId("setup-token-continue").ClickAsync();
    }

    [Fact]
    public async Task The_setup_needs_the_token_shows_where_to_find_it_handles_expiry_and_ends_with_codes_and_e_mail()
    {
        await Page.GotoAsync("/account/setup");
        var section = Page.GetByTestId("setup-token");
        // Where to find the token is under "More help" (closed while the token is valid).
        await Page.GetByTestId("setup-token-help-summary").ClickAsync();
        await Expect(section).ToContainTextAsync("It is never shown on this page");
        await Expect(Page.GetByTestId("setup-token-places")).ToContainTextAsync("journalctl -u contextindex");
        await Expect(Page.GetByTestId("setup-token-places")).ToContainTextAsync("Windows Event Viewer → Application → ContextIndex");
        await Expect(Page.GetByTestId("setup-token-places")).ToContainTextAsync("docker logs <container>");
        await Expect(Page.GetByTestId("setup-token-places")).ToContainTextAsync("contextindex setup-token --new");
        // The token issued at start is valid; the page never shows it.
        await Expect(Page.GetByTestId("setup-token-valid-until")).ToBeVisibleAsync();
        await RecoveryScreenshots.ShootAsync(Page, "setup-token");

        // An expired token: its own message, and the page says so ("More help" opens with "Request a new token").
        var expired = new ContextIndex.Infrastructure.Setup.SetupTokenFile(Server.DataDirectory, TimeSpan.FromMinutes(30), new PastClock(TimeSpan.FromMinutes(31))).Issue();
        await Page.GotoAsync("/account/setup");
        await Expect(Page.GetByTestId("setup-token-expired")).ToBeVisibleAsync();
        await SubmitTokenAsync(expired.Value);
        await Expect(Page.GetByRole(AriaRole.Alert).First).ToContainTextAsync("The setup token has expired.");
        await RecoveryScreenshots.ShootAsync(Page, "setup-token-expired");

        // "Request a new token": issued (shown in the console and the log only), the page confirms it; a second request within a minute waits.
        await Page.GetByTestId("setup-token-request").ClickAsync();
        await Expect(Page.GetByTestId("setup-token-issued")).ToBeVisibleAsync();
        Assert.DoesNotContain(expired.Value, await Page.ContentAsync(), StringComparison.Ordinal);
        await Expect(Page.GetByTestId("setup-token-valid-until")).ToBeVisibleAsync();
        await Page.GetByTestId("setup-token-request").ClickAsync();
        await Expect(Page.GetByTestId("setup-token-wait")).ToBeVisibleAsync();

        // A wrong token, then the right one (what `contextindex setup-token --new` prints); then the administrator.
        await SubmitTokenAsync("AAAAA-BBBBB-CCCCC-DDDDD");
        await Expect(Page.GetByRole(AriaRole.Alert).First).ToContainTextAsync("The setup token is invalid.");
        await AcceptSetupTokenAsync(Server.IssueSetupToken());
        await ContinueToAdministratorAsync();
        await SubmitAdministratorAsync("owner", AppServer.AdminPassword);

        // Step 2: the recovery codes with the explanation; Continue needs the confirmation.
        await Expect(Page).ToHaveURLAsync(new Regex(@"/account/recovery-codes\?setup=1$"));
        await Expect(Page.GetByTestId("recovery-codes-explanation")).ToContainTextAsync("contextindex reset-password");
        await Expect(Page.GetByTestId("recovery-codes-explanation")).ToContainTextAsync("only when e-mail (SMTP) is set up");
        var codes = await Page.GetByTestId("recovery-code").AllTextContentsAsync();
        Assert.Equal(10, codes.Count);
        Assert.All(codes, c => Assert.Matches("^[a-km-np-z2-9]{5}-[a-km-np-z2-9]{5}$", c));
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        var copied = await CopyAndReadClipboardAsync(Page.GetByTestId("recovery-copy"), t => t.Contains(codes[0], StringComparison.Ordinal), "the recovery codes");
        Assert.All(codes, c => Assert.Contains(c, copied, StringComparison.Ordinal));
        var download = await Page.RunAndWaitForDownloadAsync(() => Page.GetByTestId("recovery-download").ClickAsync());
        Assert.Equal("contextindex-recovery-codes-owner.txt", download.SuggestedFilename);
        var file = await File.ReadAllTextAsync((await download.PathAsync())!);
        Assert.All(codes, c => Assert.Contains(c, file, StringComparison.Ordinal));
        Assert.Contains("Use a recovery code", file, StringComparison.Ordinal);
        await Expect(Page.GetByTestId("recovery-print")).ToBeEnabledAsync();
        await RecoveryScreenshots.ShootAsync(Page, "setup-recovery-codes");
        await Page.GetByTestId("recovery-codes-continue").ClickAsync();
        // The browser requires the checkbox.
        await Expect(Page).ToHaveURLAsync(new Regex(@"/account/recovery-codes\?setup=1$"));
        await Page.GetByTestId("recovery-codes-saved-check").CheckAsync();
        await Page.GetByTestId("recovery-codes-continue").ClickAsync();

        // Step 3: e-mail, optional, with the hint where to set it up later.
        await Expect(Page).ToHaveURLAsync(new Regex("/account/setup/email$"));
        await Expect(Page.GetByTestId("setup-email-later")).ToContainTextAsync("Administration → Notifications → Channels → E-mail");
        await Expect(Page.GetByTestId("setup-email-later").GetByRole(AriaRole.Link)).ToHaveAttributeAsync("href", "/admin/notifications");
        await RecoveryScreenshots.ShootAsync(Page, "setup-email-step");
        await Page.GetByTestId("setup-email-skip").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/$"));
        // The token no longer exists.
        Assert.False(Server.Services.GetRequiredService<ISetupTokenStore>().GetState().Exists);
        await AssertHealthyAsync();
    }
}

/// <summary>Recovery codes and e-mail reset with an administrator and users (signs in through the real forms).</summary>
public sealed class PasswordRecoveryBrowserTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    private async Task<string> CreateUserAsync(string name, string password, string? email = null) => await Server.WithScopeAsync(async sp =>
    {
        var created = await sp.GetRequiredService<UserService>().CreateAsync(AppServer.AdminScope, name, name, email, password, Roles.Reader, CancellationToken.None);
        return created.Id;
    });

    private async Task SignInAsync(string user, string password)
    {
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password").FillAsync(password);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_new_user_saves_the_codes_first_and_resets_a_forgotten_password_with_one()
    {
        await CreateUserAsync("nora", "Nora-Password-123");
        await SignInAsync("nora", "Nora-Password-123");
        // Every page leads to the codes; only signing out is possible.
        await Expect(Page).ToHaveURLAsync(new Regex(@"/account/recovery-codes\?returnUrl=%2F$"));
        await Page.GotoAsync("/projects");
        await Expect(Page).ToHaveURLAsync(new Regex(@"/account/recovery-codes\?returnUrl=%2Fprojects$"));
        await Expect(Page.GetByTestId("recovery-codes-sign-out")).ToBeVisibleAsync();
        await RecoveryScreenshots.ShootAsync(Page, "new-user-recovery-codes");
        var codes = await SaveRecoveryCodesAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));

        // Forgotten password: the sign-in page offers the recovery code (no e-mail is set up, so no "Forgot password?").
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Expect(Page.GetByTestId("login-forgot-password")).ToHaveCountAsync(0);
        await RecoveryScreenshots.ShootAsync(Page, "login-recovery-links");
        await Page.GetByTestId("login-use-recovery-code").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/account/recover$"));
        // The link is an enhanced navigation: the address changes before the new page is in the document. The fields are looked up in the
        // recovery form, not on the whole page: "User name" also found the sign-in form still shown, the user name went there, and the
        // page update emptied it (the form was then not sent: the field is required).
        var form = Page.GetByTestId("recover-form");
        await form.GetByLabel("User name").FillAsync("nora");
        await form.GetByLabel("Recovery code").FillAsync("aaaaa-bbbbb");
        await form.GetByLabel("New password").FillAsync("Nora-Recovered-456");
        await form.GetByLabel("Confirm password").FillAsync("Nora-Recovered-456");
        await form.GetByRole(AriaRole.Button, new() { Name = "Set the new password" }).ClickAsync();
        await Expect(Page.GetByTestId("recover-error")).ToHaveTextAsync("The user name or the recovery code is not valid, or the code was already used.");
        await RecoveryScreenshots.ShootAsync(Page, "recover-error");
        await form.GetByLabel("User name").FillAsync("nora");
        await form.GetByLabel("Recovery code").FillAsync(codes[2].ToUpperInvariant());
        await form.GetByLabel("New password").FillAsync("Nora-Recovered-456");
        await form.GetByLabel("Confirm password").FillAsync("Nora-Recovered-456");
        await form.GetByRole(AriaRole.Button, new() { Name = "Set the new password" }).ClickAsync();
        await Expect(Page.GetByTestId("login-password-changed")).ToBeVisibleAsync();
        await Page.GetByLabel("User name").FillAsync("nora");
        await Page.GetByLabel("Password").FillAsync("Nora-Recovered-456");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/$"));
        await WaitForInteractiveAsync();

        // The profile counts the unused codes and creates a new set with the current password.
        await GotoAsync("/account/profile");
        var section = Page.GetByTestId("profile-recovery-codes");
        await Expect(section.GetByTestId("recovery-codes-left")).ToHaveTextAsync("Unused recovery codes: 9 of 10.");
        await section.GetByLabel("Confirm with your password").FillAsync("wrong-password-1");
        await section.GetByTestId("recovery-codes-regenerate").ClickAsync();
        await Expect(section.GetByText("The current password is not correct.").First).ToBeVisibleAsync();
        await section.GetByLabel("Confirm with your password").FillAsync("Nora-Recovered-456");
        await section.GetByTestId("recovery-codes-regenerate").ClickAsync();
        await Expect(section.GetByTestId("recovery-codes-new")).ToBeVisibleAsync();
        var fresh = await section.GetByTestId("recovery-code").AllTextContentsAsync();
        Assert.Equal(10, fresh.Count);
        Assert.Empty(fresh.Intersect(codes));
        await RecoveryScreenshots.ShootAsync(Page, "profile-recovery-codes");
        await section.GetByTestId("recovery-codes-done").ClickAsync();
        await Expect(section.GetByTestId("recovery-codes-left")).ToHaveTextAsync("Unused recovery codes: 10 of 10.");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Administrators_regenerate_codes_and_the_user_sees_a_new_set_at_the_next_sign_in()
    {
        var id = await CreateUserAsync("otto", "Otto-Password-123");
        await SignInAsync("otto", "Otto-Password-123");
        var first = await SaveRecoveryCodesAsync();

        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/admin/users");
        var row = Page.Locator("tr").Filter(new() { HasText = "otto" });
        // E-mail reset is not set up: administrators see why, with a link to the settings.
        await Expect(Page.GetByTestId("email-reset-unavailable")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("email-reset-smtp-link")).ToHaveAttributeAsync("href", "/admin/notifications");
        await row.GetByRole(AriaRole.Button, new() { Name = "Regenerate recovery codes of otto" }).ClickAsync();
        await ConfirmDialogAsync("Regenerate recovery codes");
        await ExpectSnackbarAsync("The recovery codes of otto were invalidated; new ones are shown at the next sign-in.");
        await Expect(row.GetByTestId("recovery-codes-pending")).ToBeVisibleAsync();
        await RecoveryScreenshots.ShootAsync(Page, "admin-users-recovery");

        await SignInAsync("otto", "Otto-Password-123");
        await Expect(Page).ToHaveURLAsync(new Regex("/account/recovery-codes"));
        var second = await SaveRecoveryCodesAsync();
        Assert.Empty(first.Intersect(second));
        var status = await Server.WithScopeAsync(sp => sp.GetRequiredService<PasswordRecoveryService>().GetStatusAsync(id, CancellationToken.None));
        Assert.False(status.Required);
        await AssertHealthyAsync();
    }

}

/// <summary>A server of its own: the e-mail settings of this test must not change what the other recovery tests see.</summary>
public sealed class EmailResetServerFixture : ServerFixture;

/// <summary>"Forgot password?" only with working e-mail, and the reset link (captured by an SMTP sink).</summary>
public sealed class EmailPasswordResetBrowserTests(EmailResetServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<EmailResetServerFixture>(fixture, playwright), IClassFixture<EmailResetServerFixture>
{
    private async Task<string> CreateUserAsync(string name, string password, string? email = null) => await Server.WithScopeAsync(async sp =>
    {
        var created = await sp.GetRequiredService<UserService>().CreateAsync(AppServer.AdminScope, name, name, email, password, Roles.Reader, CancellationToken.None);
        return created.Id;
    });

    private async Task SignInAsync(string user, string password)
    {
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password").FillAsync(password);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Forgot_password_appears_only_with_working_e_mail_and_the_link_resets_the_password()
    {
        await using var smtp = new FakeSmtpServer();
        await CreateUserAsync("erin", "Erin-Password-123", "erin@example.com");
        await SignInAsync("erin", "Erin-Password-123");
        await SaveRecoveryCodesAsync();

        // E-mail configured but not tested: no link.
        var store = Server.Services.GetRequiredService<NotificationSettingsStore>();
        var settings = (await store.GetAsync()).Clone();
        settings.Email = new EmailChannelSettings { Enabled = true, Host = "127.0.0.1", Port = smtp.Port, Security = SmtpSecurityModes.None, FromAddress = "ci@example.com" };
        await store.SaveAsync(settings, "e2e", null);
        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Expect(Page.GetByTestId("login-use-recovery-code")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("login-forgot-password")).ToHaveCountAsync(0);

        // A successful test message (Administration → Notifications) makes it available.
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/admin/notifications");
        await Expect(Page.GetByTestId("ntf-email-password-reset")).ToBeVisibleAsync();
        await Page.Locator("#ntf-test-email-to").FillAsync("admin@example.com");
        await Page.GetByTestId("ntf-test-email").ClickAsync();
        await EventuallyAsync(() => Server.Services.GetRequiredService<PasswordResetMailer>().AvailabilityAsync("http://127.0.0.1"),
            a => a == EmailResetAvailability.Available, "a successful test message", 30_000);

        await SwitchUserAsync(null, null);
        await Page.GotoAsync("/account/login");
        await Expect(Page.GetByTestId("login-forgot-password")).ToBeVisibleAsync();
        await RecoveryScreenshots.ShootAsync(Page, "login-with-forgot-password");
        await Page.GetByTestId("login-forgot-password").ClickAsync();
        var before = smtp.Messages.Count;
        await Page.GetByLabel("User name or e-mail address").FillAsync("erin@example.com");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Send the link" }).ClickAsync();
        await Expect(Page.GetByTestId("forgot-sent")).ToBeVisibleAsync();
        await RecoveryScreenshots.ShootAsync(Page, "forgot-password-sent");

        var received = await EventuallyAsync(() => Task.FromResult(smtp.Messages.Skip(before).FirstOrDefault()), m => m is not null, "the reset e-mail");
        var mail = MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(received!.Data)));
        Assert.Equal("Reset your ContextIndex password", mail.Subject);
        var link = Regex.Match(mail.TextBody ?? "", @"https?://[^\s]+/account/reset-password\?user=[^\s]+").Value;
        Assert.NotEmpty(link);
        await Page.GotoAsync(link);
        await Expect(Page.GetByTestId("reset-form")).ToBeVisibleAsync();
        await RecoveryScreenshots.ShootAsync(Page, "reset-password-form");
        await Page.GetByLabel("New password").FillAsync("Erin-By-Mail-789");
        await Page.GetByLabel("Confirm password").FillAsync("Erin-By-Mail-789");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Set the new password" }).ClickAsync();
        await Expect(Page.GetByTestId("login-password-changed")).ToBeVisibleAsync();
        // The link works once.
        await Page.GotoAsync(link);
        await Page.GetByLabel("New password").FillAsync("Erin-Again-Mail-1");
        await Page.GetByLabel("Confirm password").FillAsync("Erin-Again-Mail-1");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Set the new password" }).ClickAsync();
        await Expect(Page.GetByTestId("reset-invalid")).ToBeVisibleAsync();
        await SignInAsync("erin", "Erin-By-Mail-789");
        await Expect(Page).ToHaveURLAsync(new Regex("/$"));
        await AssertHealthyAsync();
    }
}

/// <summary>
/// Previews of every e-mail template (password reset, test message, notifications of each severity) in English and Arabic, light and
/// dark, desktop and phone width, rendered with the real layout and texts (logo as a data URI instead of the inline CID image).
/// </summary>
public sealed class EmailPreviewTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    protected override (string User, string Password)? DefaultUser => null;

    private IReadOnlyList<(string Name, EmailContent Content)> Templates(string culture)
    {
        var localizer = Server.Services.GetRequiredService<INotificationTextLocalizer>();
        var settings = new NotificationSettings { PublicBaseUrl = "https://contextindex.example.com" };
        var mailer = Server.Services.GetRequiredService<PasswordResetMailer>();
        var user = new ApplicationUser { UserName = "mira", DisplayName = culture == "ar" ? "ميرا" : "Mira Keller" };
        var list = new List<(string, EmailContent)>
        {
            ("password-reset", mailer.Content(culture, user, "https://contextindex.example.com/account/reset-password?user=u-1&token=CfDJ8Example", "https://contextindex.example.com")),
        };
        EmailContent Notification(NotificationEvent e, string? userId)
        {
            var (title, body) = localizer.Render(culture, e);
            var delivery = new NotificationDelivery
            {
                EventId = e.Id, EventType = e.Type, Severity = e.Severity.ToId(), Channel = NotificationChannels.Email, UserId = userId, Target = "mira@example.com",
                Culture = culture, Title = title, Body = body, Link = e.Link, DedupKey = "preview", CreatedAt = DateTimeOffset.UtcNow, UpdatedAt = DateTimeOffset.UtcNow,
                NextAttemptAt = DateTimeOffset.UtcNow,
            };
            return EmailSender.Content(NotificationMessages.For(delivery, settings, localizer, null, "ci-server-01"));
        }
        list.Add(("test-message", Notification(new NotificationEvent
        {
            Type = NotificationEventTypes.Test, Title = localizer.Text(culture, NotificationTextKeys.TestTitle, "ContextIndex test message"),
            Body = localizer.Text(culture, NotificationTextKeys.TestBody, "If you can read this, notifications on this channel work."), Link = "/admin/notifications",
        }, null)));
        list.Add(("notification-info", Notification(new NotificationEvent
        {
            Type = NotificationEventTypes.UpdateAvailable, Severity = NotificationSeverity.Info, Title = "ContextIndex 2.4.0 is available",
            Body = "Installed: 2.3.1. Open Updates for the release notes and the upgrade steps.", Arguments = ["2.4.0", "2.3.1"], Link = "/admin/updates",
        }, "u-1")));
        list.Add(("notification-warning", Notification(new NotificationEvent
        {
            Type = NotificationEventTypes.SignInLockout, Severity = NotificationSeverity.Warning, Title = "Account mira locked after failed sign-ins",
            Body = "Further sign-in attempts are refused until the lockout ends.", Arguments = ["mira"], Link = "/admin/users",
        }, "u-1")));
        list.Add(("notification-critical", Notification(new NotificationEvent
        {
            Type = NotificationEventTypes.IndexingFailed, Severity = NotificationSeverity.Critical, Title = "Indexing of shop failed",
            Body = "The run stopped: the source folder is not accessible.", Arguments = ["shop", "The source folder is not accessible."], Link = "/projects/shop",
        }, "u-1")));
        return list;
    }

    [Fact]
    public async Task Every_template_renders_in_english_and_arabic_light_and_dark_on_desktop_and_phone()
    {
        var directory = RecoveryScreenshots.Directory is { } root ? Path.Combine(root, "emails") : null;
        if (directory is not null) Directory.CreateDirectory(directory);
        foreach (var culture in new[] { "en", "ar" })
        foreach (var (name, content) in Templates(culture))
        {
            var html = EmailLayout.PreviewHtml(content);
            Assert.Contains(culture == "ar" ? "dir=\"rtl\"" : "dir=\"ltr\"", html, StringComparison.Ordinal);
            if (directory is not null) await File.WriteAllTextAsync(Path.Combine(directory, $"{name}-{culture}.html"), html);
            foreach (var (scheme, schemeName) in new[] { (ColorScheme.Light, "light"), (ColorScheme.Dark, "dark") })
            foreach (var (width, device) in new[] { (760, "desktop"), (390, "phone") })
            {
                await Page.SetViewportSizeAsync(width, 900);
                await Page.EmulateMediaAsync(new() { ColorScheme = scheme });
                await Page.SetContentAsync(html);
                // One layout: 600 px wide at most, the full width on phones; the logo is loaded.
                var cardWidth = await Page.EvaluateAsync<double>("() => document.querySelector('.ci-container').getBoundingClientRect().width");
                Assert.True(cardWidth <= 600.5 && cardWidth >= Math.Min(600, width - 30), $"{name}/{culture}/{device}: width {cardWidth}");
                Assert.True(await Page.EvaluateAsync<bool>("() => [...document.images].every(i => i.complete && i.naturalWidth > 0)"));
                var overflow = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1");
                Assert.False(overflow, $"{name}/{culture}/{device}: horizontal scrolling");
                if (directory is not null)
                    await Page.ScreenshotAsync(new() { Path = Path.Combine(directory, $"{name}-{culture}-{schemeName}-{device}.png"), FullPage = true });
            }
        }
    }
}
