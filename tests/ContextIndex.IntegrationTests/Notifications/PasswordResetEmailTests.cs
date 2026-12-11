// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MimeKit;

namespace ContextIndex.IntegrationTests.Notifications;

/// <summary>
/// Password reset by e-mail: offered only while the e-mail channel works (last test with the current settings succeeded) and is not
/// switched off; the same answer for every request; a link in the user's language, valid 30 minutes and once; limits per account.
/// </summary>
public sealed class PasswordResetEmailTests
{
    private const string NewPassword = "Reset-By-Mail-Password-5";

    private sealed class PublicFactory : WebTestFactory
    {
        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:PublicBaseUrl"] = "https://ci.example.com" };
    }

    private static async Task<EmailResetAvailability> AvailabilityAsync(WebTestFactory factory) =>
        await factory.Services.GetRequiredService<PasswordResetMailer>().AvailabilityAsync(null);

    private static async Task ConfigureSmtpAsync(WebTestFactory factory, int port, Action<EmailChannelSettings>? change = null)
    {
        var store = factory.Services.GetRequiredService<NotificationSettingsStore>();
        var settings = (await store.GetAsync()).Clone();
        settings.Email = new EmailChannelSettings { Enabled = true, Host = "127.0.0.1", Port = port, Security = SmtpSecurityModes.None, FromAddress = "contextindex@example.com" };
        change?.Invoke(settings.Email);
        await store.SaveAsync(settings, "test", null);
    }

    private static async Task<NotificationTestResult> TestEmailAsync(WebTestFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<NotificationAdminService>().TestEmailAsync(WebTestFactory.Admin, "admin@example.com", CancellationToken.None);
    }

    private static async Task<FakeSmtpServer.Received> WaitForMailAsync(FakeSmtpServer smtp, int count)
    {
        for (var i = 0; i < 100 && smtp.Messages.Count < count; i++) await Task.Delay(100);
        Assert.True(smtp.Messages.Count >= count, $"Expected {count} e-mail(s), got {smtp.Messages.Count}.");
        return smtp.Messages.ToArray()[count - 1];
    }

    private static MimeMessage Parse(FakeSmtpServer.Received received) => MimeMessage.Load(new MemoryStream(Encoding.UTF8.GetBytes(received.Data)));

    [Fact]
    public async Task Forgot_password_is_offered_only_while_e_mail_works_and_reset_is_not_switched_off()
    {
        await using var factory = new PublicFactory();
        await factory.EnsureAdminAsync();
        await using var smtp = new FakeSmtpServer();
        var client = factory.CreateClientFrom("203.0.113.50");
        async Task<bool> LinkShownAsync() => (await client.GetStringAsync("/account/login")).Contains("data-testid=\"login-forgot-password\"", StringComparison.Ordinal);

        Assert.Equal(EmailResetAvailability.EmailNotConfigured, await AvailabilityAsync(factory));
        Assert.False(await LinkShownAsync());
        // The recovery code path is always there.
        Assert.Contains("data-testid=\"login-use-recovery-code\"", await client.GetStringAsync("/account/login"), StringComparison.Ordinal);

        await ConfigureSmtpAsync(factory, smtp.Port);
        Assert.Equal(EmailResetAvailability.NotTested, await AvailabilityAsync(factory));
        Assert.False(await LinkShownAsync());

        Assert.True((await TestEmailAsync(factory)).Success);
        Assert.Equal(EmailResetAvailability.Available, await AvailabilityAsync(factory));
        Assert.True(await LinkShownAsync());

        await ConfigureSmtpAsync(factory, smtp.Port, e => e.AllowPasswordReset = false);
        Assert.Equal(EmailResetAvailability.TurnedOff, await AvailabilityAsync(factory));
        Assert.False(await LinkShownAsync());
        Assert.Contains("data-testid=\"forgot-unavailable\"", await client.GetStringAsync("/account/forgot-password"), StringComparison.Ordinal);

        // Other settings than those of the last test: not proven.
        await ConfigureSmtpAsync(factory, smtp.Port, e => e.FromAddress = "other@example.com");
        Assert.Equal(EmailResetAvailability.NotTested, await AvailabilityAsync(factory));

        // A failed test.
        smtp.RejectRecipients = true;
        Assert.False((await TestEmailAsync(factory)).Success);
        Assert.Equal(EmailResetAvailability.TestFailed, await AvailabilityAsync(factory));
        Assert.False(await LinkShownAsync());
        using var scope = factory.Services.CreateScope();
        var events = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().ToListAsync();
        Assert.Contains(events, e => e.Action == "notifications.email-tested" && e.Success);
        Assert.Contains(events, e => e.Action == "notifications.email-tested" && !e.Success);
        // One entry per SMTP test: the specific one, not also the generic test-send entry.
        Assert.Equal(2, events.Count(e => e.Action == "notifications.email-tested"));
        Assert.DoesNotContain(events, e => e.Action == "notifications.test-sent" && e.Target == NotificationChannels.Email);
        Assert.Contains(events, e => e.Action == "notifications.settings-updated" && e.Details!.Contains("email.allowPasswordReset: true → false", StringComparison.Ordinal));
        Assert.Contains(events, e => e.Action == "notifications.settings-updated"
                                     && e.Details!.Contains("email.fromAddress: contextindex@example.com → other@example.com", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_reset_link_works_once_in_the_users_language_and_the_answer_never_tells_whether_an_account_exists()
    {
        await using var factory = new PublicFactory();
        await factory.EnsureAdminAsync();
        await using var smtp = new FakeSmtpServer();
        await ConfigureSmtpAsync(factory, smtp.Port);
        Assert.True((await TestEmailAsync(factory)).Success);
        var userId = await factory.CreateUserAsync("mira", Roles.Reader);
        string stamp;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var mira = (await users.FindByIdAsync(userId))!;
            mira.Email = "mira@example.com";
            mira.DisplayName = "Mira <Tester>";
            await users.UpdateAsync(mira);
            stamp = mira.SecurityStamp!;
            await scope.ServiceProvider.GetRequiredService<MyNotificationsService>().SetLanguageAsync(userId, "de", CancellationToken.None);
        }
        var client = factory.CreateClientFrom("203.0.113.51");
        async Task<string?> RequestAsync(string value)
        {
            var antiforgery = await WebTestFactory.AntiforgeryTokenAsync(client, "/account/forgot-password");
            return (await client.PostAsync("/account/forgot-password", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = antiforgery, ["nameOrEmail"] = value,
            }))).Headers.Location?.ToString();
        }

        var before = smtp.Messages.Count;
        Assert.Equal("/account/forgot-password?sent=1", await RequestAsync("nobody@example.com"));
        Assert.Equal("/account/forgot-password?sent=1", await RequestAsync("MIRA@example.com"));
        var received = await WaitForMailAsync(smtp, before + 1);
        await Task.Delay(300);
        Assert.Equal(before + 1, smtp.Messages.Count);
        Assert.Equal(["<mira@example.com>"], received.To);
        var mail = Parse(received);
        // German (the fake server reads ASCII, so only the ASCII part of the subject is compared).
        Assert.StartsWith("Setze dein ContextIndex-Passwort zur", mail.Subject, StringComparison.Ordinal);
        Assert.IsType<MultipartAlternative>(mail.Body);
        Assert.Contains("Mira &lt;Tester&gt;", mail.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("cid:" + ContextIndex.Modules.Notifications.Channels.EmailLayout.LogoContentId, mail.HtmlBody, StringComparison.Ordinal);
        var link = Regex.Match(mail.TextBody ?? "", @"https://ci\.example\.com/account/reset-password\?user=[^\s]+").Value;
        Assert.NotEmpty(link);
        var path = link["https://ci.example.com".Length..];

        // The link opens the form; the token is checked when the form is sent.
        var page = await client.GetStringAsync(path);
        Assert.Contains("data-testid=\"reset-form\"", page, StringComparison.Ordinal);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(link).Query);
        async Task<string?> ResetAsync(string password)
        {
            var antiforgery = await WebTestFactory.AntiforgeryTokenAsync(client, path);
            return (await client.PostAsync("/account/reset-password", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = antiforgery, ["user"] = query["user"]!, ["token"] = query["token"]!, ["password"] = password, ["confirmPassword"] = password,
            }))).Headers.Location?.ToString();
        }

        Assert.Contains("error=password", await ResetAsync("short"), StringComparison.Ordinal);
        Assert.Equal("/account/login?changed=email", await ResetAsync(NewPassword));
        // Once only (the security stamp changed).
        Assert.Equal("/account/reset-password?error=invalid", await ResetAsync(NewPassword + "x"));
        await factory.LoginAsync("mira", NewPassword);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            Assert.NotEqual(stamp, (await users.FindByIdAsync(userId))!.SecurityStamp);
            var actions = await scope.ServiceProvider.GetRequiredService<IIdentityDb>().AuditEvents.AsNoTracking().Select(a => new { a.Action, a.Success, a.Details }).ToListAsync();
            Assert.Contains(actions, a => a.Action == "user.password-reset-requested" && !a.Success);
            Assert.Contains(actions, a => a.Action == "user.password-reset-requested" && a.Success);
            Assert.Contains(actions, a => a.Action == "user.password-reset-by-email");
            Assert.DoesNotContain(actions, a => (a.Details ?? "").Contains(query["token"]!, StringComparison.Ordinal));
        }
        // Links are valid 30 minutes.
        Assert.Equal(TimeSpan.FromMinutes(30), factory.Services.GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>().Value.TokenLifespan);
    }

    [Fact]
    public async Task Accounts_get_at_most_three_e_mails_an_hour_and_accounts_without_address_or_of_a_provider_none()
    {
        await using var factory = new PublicFactory();
        await factory.EnsureAdminAsync();
        await using var smtp = new FakeSmtpServer();
        await ConfigureSmtpAsync(factory, smtp.Port);
        Assert.True((await TestEmailAsync(factory)).Success);
        var name = "limit-" + Guid.NewGuid().ToString("N")[..6];
        var id = await factory.CreateUserAsync(name, Roles.Reader);
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(id))!;
            user.Email = name + "@example.com";
            await users.UpdateAsync(user);
            await users.CreateAsync(new ApplicationUser { UserName = "ext-1-carl", Email = "carl@example.com", ExternalProvider = "oidc|https://idp.example", ExternalSubject = "c" });
        }
        await factory.CreateUserAsync("no-address", Roles.Reader);
        var mailer = factory.Services.GetRequiredService<PasswordResetMailer>();
        var before = smtp.Messages.Count;
        for (var i = 0; i < 5; i++) Assert.True(await mailer.RequestAsync(name, "en", null, "203.0.113.52"));
        Assert.True(await mailer.RequestAsync("carl@example.com", "en", null, "203.0.113.52"));
        Assert.True(await mailer.RequestAsync("no-address", "en", null, "203.0.113.52"));
        await WaitForMailAsync(smtp, before + 3);
        await Task.Delay(1000);
        Assert.Equal(before + 3, smtp.Messages.Count);
        Assert.All(smtp.Messages.Skip(before), m => Assert.Equal([$"<{name}@example.com>"], m.To));
    }
}
