// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Threading.Channels;
using ContextIndex.Core.Auditing;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Modules.Notifications.Delivery;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Notifications;

/// <summary>Why "Forgot password?" is (not) offered.</summary>
public enum EmailResetAvailability
{
    Available,
    /// <summary>The e-mail channel is off or has no server or sender.</summary>
    EmailNotConfigured,
    /// <summary>An administrator switched the e-mail reset off.</summary>
    TurnedOff,
    /// <summary>No test message was sent with the current e-mail settings (or the SMTP password changed since).</summary>
    NotTested,
    /// <summary>The last test message with the current settings failed.</summary>
    TestFailed,
    /// <summary>No public address is known for the link (<c>ContextIndex:PublicBaseUrl</c> or the notification settings).</summary>
    NoPublicAddress,
}

/// <summary>A queued reset request (the account is looked up in the background, so the answer does not depend on it).</summary>
internal sealed record PasswordResetRequest(string NameOrEmail, string Culture, string BaseUrl, string? IpAddress);

/// <summary>
/// Password reset by e-mail (docs/SECURITY.md#forgotten-passwords): the sign-in page offers it only while the e-mail channel works (its
/// last test with the current settings succeeded) and an administrator has not switched it off. A request is answered the same way whether
/// an account exists or not: it is queued and handled in the background. Local, enabled accounts with an e-mail address get a link
/// (valid 30 minutes, once, bound to the account's security stamp) in their language; at most 3 per account and hour. The link never goes
/// through the notification outbox, so it is not stored in the delivery log.
/// </summary>
public sealed class PasswordResetMailer(
    IServiceScopeFactory scopes,
    NotificationSettingsStore settingsStore,
    NotificationBaseUrl configuredBaseUrl,
    EmailSender email,
    INotificationTextLocalizer localizer,
    ILogger<PasswordResetMailer> logger,
    AccountThrottles throttles,
    NotificationInstance? instance = null)
{
    public const string ResetPath = "/account/reset-password";
    public static readonly TimeSpan LinkLifetime = TimeSpan.FromMinutes(30);

    private readonly Channel<PasswordResetRequest> queue = Channel.CreateBounded<PasswordResetRequest>(
        new BoundedChannelOptions(200) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });

    /// <summary>Whether reset links can be sent; <paramref name="fallbackBaseUrl"/> is used when no public address is configured.</summary>
    public async Task<EmailResetAvailability> AvailabilityAsync(string? fallbackBaseUrl, CancellationToken cancellationToken = default)
    {
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        if (!settings.Email.Enabled || string.IsNullOrEmpty(settings.Email.Host) || string.IsNullOrEmpty(settings.Email.FromAddress))
            return EmailResetAvailability.EmailNotConfigured;
        if (!settings.Email.AllowPasswordReset) return EmailResetAvailability.TurnedOff;
        var test = await settingsStore.GetEmailTestAsync(cancellationToken);
        if (test is null || test.Fingerprint != EmailTestRecord.FingerprintOf(settings.Email)) return EmailResetAvailability.NotTested;
        if (!test.Succeeded) return EmailResetAvailability.TestFailed;
        return BaseUrl(settings, fallbackBaseUrl) is null ? EmailResetAvailability.NoPublicAddress : EmailResetAvailability.Available;
    }

    /// <summary>Queues a reset request (returns at once; nothing tells whether an account matched). False when e-mail reset is unavailable.</summary>
    public async Task<bool> RequestAsync(string? nameOrEmail, string culture, string? fallbackBaseUrl, string? ipAddress, CancellationToken cancellationToken = default)
    {
        if (await AvailabilityAsync(fallbackBaseUrl, cancellationToken) != EmailResetAvailability.Available) return false;
        var value = (nameOrEmail ?? "").Trim();
        if (value.Length is 0 or > 256) return true;
        var baseUrl = BaseUrl(await settingsStore.GetDeliverySettingsAsync(cancellationToken), fallbackBaseUrl)!;
        if (!queue.Writer.TryWrite(new PasswordResetRequest(value, culture, baseUrl, ipAddress)))
            logger.LogWarning("Password reset requests are arriving faster than they can be sent; a request was dropped");
        return true;
    }

    internal ChannelReader<PasswordResetRequest> Requests => queue.Reader;

    /// <summary>Handles one request: finds the local accounts, applies the per-account limit, sends the links and audits.</summary>
    internal async Task ProcessAsync(PasswordResetRequest request, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLog>();
        var normalized = users.NormalizeName(request.NameOrEmail);
        var normalizedEmail = users.NormalizeEmail(request.NameOrEmail);
        // Several accounts can share an e-mail address: each gets its own link (at most 5).
        var accounts = await identity.Users.Where(u => u.NormalizedUserName == normalized || (u.NormalizedEmail == normalizedEmail && u.Email != null))
            .OrderBy(u => u.UserName).Take(5).ToListAsync(cancellationToken);
        var recipients = accounts.Where(u => u.IsEnabled && u.ExternalProvider is null && !string.IsNullOrWhiteSpace(u.Email)).ToList();
        if (recipients.Count == 0)
        {
            await audit.WriteAsync(new AuditEvent
            {
                Actor = Short(request.NameOrEmail), Action = "user.password-reset-requested", Success = false, IpAddress = request.IpAddress,
                Details = "no enabled local account with an e-mail address matches; nothing sent",
            }, cancellationToken);
            return;
        }
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        var password = string.IsNullOrEmpty(settings.Email.UserName) ? null : await settingsStore.GetSecretAsync(NotificationSecrets.SmtpPassword, cancellationToken);
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        foreach (var user in recipients)
        {
            var now = DateTimeOffset.UtcNow;
            if (!throttles.PasswordResetMails.Allows(user.Id, now))
            {
                await audit.WriteAsync(new AuditEvent { Actor = user.UserName!, ActorId = user.Id, Action = "user.password-reset-requested", Success = false,
                    IpAddress = request.IpAddress, Details = "limit reached (3 e-mails per hour); nothing sent" }, cancellationToken);
                continue;
            }
            throttles.PasswordResetMails.RecordFailure(user.Id, now);
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var link = $"{request.BaseUrl}{ResetPath}?user={Uri.EscapeDataString(user.Id)}&token={Uri.EscapeDataString(token)}";
            var culture = await notifications.NotificationUserSettings.AsNoTracking().Where(s => s.UserId == user.Id).Select(s => s.Language)
                .FirstOrDefaultAsync(cancellationToken) ?? request.Culture;
            var content = Content(culture, user, link, request.BaseUrl);
            var result = await email.SendAsync(settings.Email, password, user.Email!, content, "account.password_reset", cancellationToken);
            await audit.WriteAsync(new AuditEvent
            {
                Actor = user.UserName!, ActorId = user.Id, Action = "user.password-reset-requested", Target = user.UserName, Success = result.Success,
                IpAddress = request.IpAddress,
                Details = result.Success ? "reset link sent by e-mail (valid 30 minutes)" : "sending the reset e-mail failed: " + result.Error,
            }, cancellationToken);
            if (!result.Success) logger.LogWarning("The password reset e-mail for {User} could not be sent: {Error}", user.UserName, result.Error);
        }
    }

    /// <summary>The reset e-mail in <paramref name="culture"/>.</summary>
    public EmailContent Content(string culture, ApplicationUser user, string link, string baseUrl)
    {
        string T(string key, string fallback, params object[] arguments) => localizer.Text(culture, key, fallback, arguments);
        var name = string.IsNullOrWhiteSpace(user.DisplayName) ? user.UserName ?? "" : user.DisplayName;
        return new EmailContent
        {
            Culture = culture,
            Subject = T("MailResetSubject", "Reset your ContextIndex password"),
            Title = T("MailResetTitle", "Reset your password"),
            Eyebrow = T("MailResetEyebrow", "Account security"),
            Preheader = T("MailResetPreheader", "Choose a new password. The link is valid for 30 minutes."),
            Paragraphs =
            [
                T("MailResetGreeting", "Hello {0},", name),
                T("MailResetBody", "Someone asked to reset the password of your ContextIndex account. Choose a new password with the button below."),
            ],
            Facts =
            [
                new(T("MailResetAccount", "Account"), user.UserName ?? ""),
                new(T("MailResetValidFor", "Link valid for"), T("MailResetMinutes", "{0} minutes, once", (int)LinkLifetime.TotalMinutes)),
            ],
            ActionLabel = T("MailResetButton", "Choose a new password"),
            ActionUrl = link,
            ActionFallback = T(NotificationTextKeys.MailLinkFallback, "If the button does not work, copy this address into your browser:"),
            Note = T("MailResetNote", "Setting a new password signs you out on every device. If you did not ask for this, ignore this e-mail: your password stays as it is."),
            Accent = EmailLayout.AccentInfo,
            SentBy = T(NotificationTextKeys.MailSentBy, "Sent by ContextIndex on {0}", instance?.Name ?? new Uri(baseUrl).Host),
            Reason = T("MailResetReason", "You receive this e-mail because a password reset was requested for your account. Security e-mails cannot be turned off."),
        };
    }

    private string? BaseUrl(NotificationSettings settings, string? fallback) =>
        settings.PublicBaseUrl ?? configuredBaseUrl.Value ?? (string.IsNullOrWhiteSpace(fallback) ? null : fallback.TrimEnd('/'));

    private static string Short(string value) => value.Length <= 100 ? value : value[..100];
}

/// <summary>Sends the queued password reset e-mails (web host).</summary>
public sealed class PasswordResetMailWorker(PasswordResetMailer mailer, ILogger<PasswordResetMailWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var request in mailer.Requests.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await mailer.ProcessAsync(request, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "A password reset request failed");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
