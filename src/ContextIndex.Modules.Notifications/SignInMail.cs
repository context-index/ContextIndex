// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Identity.SignIn;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Modules.Notifications.Delivery;

namespace ContextIndex.Modules.Notifications;

/// <summary>
/// Security e-mails of the sign-in methods (docs/SECURITY.md, "Sign-in methods"): one-time codes (second step and confirming an address) and
/// sign-in links, in the recipient's language and the shared HTML layout. Available only while the e-mail channel works - the condition of the
/// e-mail password reset: set up, and its last test message with the current settings succeeded. Codes and links never go through the
/// notification outbox, so they are not stored in the delivery log.
/// </summary>
public sealed class SignInMailer(
    NotificationSettingsStore settingsStore,
    NotificationBaseUrl configuredBaseUrl,
    EmailSender email,
    INotificationTextLocalizer localizer,
    NotificationInstance? instance = null) : ISignInMailer
{
    public async Task<bool> CodesAvailableAsync(CancellationToken cancellationToken = default)
    {
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        if (!settings.Email.Enabled || string.IsNullOrEmpty(settings.Email.Host) || string.IsNullOrEmpty(settings.Email.FromAddress)) return false;
        return await settingsStore.GetEmailTestAsync(cancellationToken) is { } test && test.Proves(settings.Email);
    }

    public async Task<bool> LinksAvailableAsync(string? fallbackBaseUrl, CancellationToken cancellationToken = default) =>
        await CodesAvailableAsync(cancellationToken) && await LinkBaseUrlAsync(fallbackBaseUrl, cancellationToken) is not null;

    public async Task<string?> LinkBaseUrlAsync(string? fallbackBaseUrl, CancellationToken cancellationToken = default)
    {
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        return settings.PublicBaseUrl ?? configuredBaseUrl.Value ?? (string.IsNullOrWhiteSpace(fallbackBaseUrl) ? null : fallbackBaseUrl.TrimEnd('/'));
    }

    public async Task<SignInSendResult> SendCodeAsync(ApplicationUser user, string address, string code, SignInCodePurpose purpose, string culture,
        CancellationToken cancellationToken = default)
    {
        var content = CodeContent(culture, user, code, purpose, await HostAsync(cancellationToken));
        return await SendAsync(address, content, purpose == SignInCodePurpose.SignIn ? "account.sign_in_code" : "account.verification_code", cancellationToken);
    }

    public async Task<SignInSendResult> SendLinkAsync(ApplicationUser user, string address, string link, string culture, CancellationToken cancellationToken = default) =>
        await SendAsync(address, LinkContent(culture, user, link, await HostAsync(cancellationToken)), "account.sign_in_link", cancellationToken);

    private async Task<SignInSendResult> SendAsync(string address, EmailContent content, string kind, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        var password = string.IsNullOrEmpty(settings.Email.UserName) ? null : await settingsStore.GetSecretAsync(NotificationSecrets.SmtpPassword, cancellationToken);
        var result = await email.SendAsync(settings.Email, password, address, content, kind, cancellationToken);
        return result.Success ? SignInSendResult.Ok : SignInSendResult.Failed(result.Error ?? "unknown error");
    }

    private async Task<string> HostAsync(CancellationToken cancellationToken) =>
        instance?.Name ?? (Uri.TryCreate(await LinkBaseUrlAsync(null, cancellationToken), UriKind.Absolute, out var uri) ? uri.Host : "ContextIndex");

    private static string Name(ApplicationUser user) => string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName ?? "" : user.DisplayName;

    /// <summary>The code e-mail in <paramref name="culture"/> (previews use it too).</summary>
    public EmailContent CodeContent(string culture, ApplicationUser user, string code, SignInCodePurpose purpose, string host)
    {
        string T(string key, string fallback, params object[] arguments) => localizer.Text(culture, key, fallback, arguments);
        var minutes = (int)OneTimeCodeStore.Lifetime.TotalMinutes;
        var signIn = purpose == SignInCodePurpose.SignIn;
        return new EmailContent
        {
            Culture = culture,
            Subject = signIn ? T("MailCodeSubject", "Your ContextIndex sign-in code") : T("MailVerifySubject", "Confirm your e-mail address for ContextIndex"),
            Title = signIn ? T("MailCodeTitle", "Your sign-in code") : T("MailVerifyTitle", "Confirm your e-mail address"),
            Eyebrow = T("MailResetEyebrow", "Account security"),
            Preheader = T("MailCodePreheader", "The code is valid for {0} minutes, once.", minutes),
            Paragraphs =
            [
                T("MailResetGreeting", "Hello {0},", Name(user)),
                signIn
                    ? T("MailCodeBody", "Your password was correct. Enter this code to finish signing in to ContextIndex:")
                    : T("MailVerifyBody", "Enter this code in ContextIndex to receive sign-in codes at this address:"),
            ],
            Facts =
            [
                new(T("MailCodeLabel", "Code"), code),
                new(T("MailResetAccount", "Account"), user.UserName ?? ""),
                new(T("MailCodeValidFor", "Valid for"), T("MailResetMinutes", "{0} minutes, once", minutes)),
            ],
            Note = signIn
                ? T("MailCodeNote", "Never share this code. If you did not just sign in, someone knows your password: change it now.")
                : T("MailVerifyNote", "If you did not ask for this, ignore this e-mail: nothing changes."),
            Accent = EmailLayout.AccentInfo,
            SentBy = T(NotificationTextKeys.MailSentBy, "Sent by ContextIndex on {0}", host),
            Reason = T("MailCodeReason", "You receive this e-mail because codes by e-mail are a sign-in method of your account. Security e-mails cannot be turned off."),
        };
    }

    /// <summary>The sign-in link e-mail in <paramref name="culture"/> (previews use it too).</summary>
    public EmailContent LinkContent(string culture, ApplicationUser user, string link, string host)
    {
        string T(string key, string fallback, params object[] arguments) => localizer.Text(culture, key, fallback, arguments);
        var minutes = (int)SignInLinks.Lifetime.TotalMinutes;
        return new EmailContent
        {
            Culture = culture,
            Subject = T("MailLinkSubject", "Your ContextIndex sign-in link"),
            Title = T("MailLinkTitle", "Sign in to ContextIndex"),
            Eyebrow = T("MailResetEyebrow", "Account security"),
            Preheader = T("MailLinkPreheader", "The link is valid for {0} minutes, once, in the browser that asked for it.", minutes),
            Paragraphs =
            [
                T("MailResetGreeting", "Hello {0},", Name(user)),
                T("MailLinkBody", "Someone asked for a sign-in link for your ContextIndex account. Open it in the same browser to sign in."),
            ],
            Facts =
            [
                new(T("MailResetAccount", "Account"), user.UserName ?? ""),
                new(T("MailResetValidFor", "Link valid for"), T("MailResetMinutes", "{0} minutes, once", minutes)),
            ],
            ActionLabel = T("MailLinkButton", "Sign in"),
            ActionUrl = link,
            ActionFallback = T(NotificationTextKeys.MailLinkFallback, "If the button does not work, copy this address into your browser:"),
            Note = T("MailLinkNote", "The link works only in the browser where the sign-in link was requested. If you did not ask for it, ignore this e-mail."),
            Accent = EmailLayout.AccentInfo,
            SentBy = T(NotificationTextKeys.MailSentBy, "Sent by ContextIndex on {0}", host),
            Reason = T("MailLinkReason", "You receive this e-mail because a sign-in link was requested for your account. Security e-mails cannot be turned off."),
        };
    }
}
