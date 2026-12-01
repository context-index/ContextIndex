// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net.Sockets;
using ContextIndex.Core.Notifications;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>Sends e-mail over SMTP with MailKit (MIT): plain, STARTTLS (required) or implicit TLS; HTML and plain-text parts.</summary>
public sealed class EmailSender(MailDeliveryRoute? route = null)
{
    public Task<DeliveryResult> SendAsync(EmailChannelSettings settings, string? password, string to, NotificationMessage message,
        CancellationToken cancellationToken) =>
        SendAsync(settings, password, to, Content(message), message.EventType, cancellationToken);

    /// <summary>Sends one e-mail in the shared layout (<see cref="EmailLayout"/>).</summary>
    public async Task<DeliveryResult> SendAsync(EmailChannelSettings settings, string? password, string to, EmailContent content, string eventType,
        CancellationToken cancellationToken)
    {
        settings = (route ?? MailDeliveryRoute.Saved).Resolve(settings);
        if (string.IsNullOrEmpty(settings.Host) || string.IsNullOrEmpty(settings.FromAddress)) return DeliveryResult.Fatal("The e-mail channel is not configured.");
        MimeMessage mail;
        try
        {
            mail = Build(settings, to, content, eventType);
        }
        catch (ParseException)
        {
            return DeliveryResult.Fatal("Invalid e-mail address.");
        }
        using var client = new SmtpClient { Timeout = 30_000 };
        try
        {
            var security = settings.Security switch
            {
                SmtpSecurityModes.None => SecureSocketOptions.None,
                SmtpSecurityModes.Tls => SecureSocketOptions.SslOnConnect,
                _ => SecureSocketOptions.StartTls,
            };
            await client.ConnectAsync(settings.Host, settings.Port, security, cancellationToken);
            if (!string.IsNullOrEmpty(settings.UserName)) await client.AuthenticateAsync(settings.UserName, password ?? "", cancellationToken);
            await client.SendAsync(mail, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
            return DeliveryResult.Ok;
        }
        catch (AuthenticationException ex)
        {
            return DeliveryResult.Fatal(DeliveryErrors.Sanitize("SMTP authentication failed: " + ex.Message, password));
        }
        catch (ServiceNotAuthenticatedException ex)
        {
            // MailKit 5: "530 Authentication required" (before 5.0 an SmtpCommandException with status 530).
            return DeliveryResult.Fatal(DeliveryErrors.Sanitize("SMTP 530: the server requires authentication (set a user name and password): " + ex.Message, password));
        }
        catch (SmtpCommandException ex)
        {
            var text = DeliveryErrors.Sanitize($"SMTP {(int)ex.StatusCode}: {ex.Message}", password);
            // 4xx are temporary (greylisting, mailbox busy), 5xx permanent.
            return (int)ex.StatusCode is >= 400 and < 500 ? DeliveryResult.Transient(text) : DeliveryResult.Fatal(text);
        }
        catch (SmtpProtocolException ex)
        {
            return DeliveryResult.Transient(DeliveryErrors.Sanitize("SMTP protocol error: " + ex.Message, password));
        }
        catch (SslHandshakeException ex)
        {
            return DeliveryResult.Fatal(DeliveryErrors.Sanitize("TLS handshake with the SMTP server failed (certificate or TLS mode): " + ex.Message, password));
        }
        catch (NotSupportedException ex)
        {
            // e.g. STARTTLS required but not offered by the server.
            return DeliveryResult.Fatal(DeliveryErrors.Sanitize(ex.Message, password));
        }
        catch (Exception ex) when (ex is SocketException or IOException or ServiceNotConnectedException or TimeoutException
                                       || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return DeliveryResult.Transient(DeliveryErrors.Sanitize("The SMTP server is not reachable: " + ex.Message, password));
        }
    }

    internal static MimeMessage Build(EmailChannelSettings settings, string to, NotificationMessage message) => Build(settings, to, Content(message), message.EventType);

    internal static MimeMessage Build(EmailChannelSettings settings, string to, EmailContent content, string eventType)
    {
        var mail = new MimeMessage();
        mail.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress ?? ""));
        mail.To.Add(MailboxAddress.Parse(to));
        mail.Subject = Limit(content.Subject.ReplaceLineEndings(" "), 200);
        mail.MessageId = EmailLayout.MessageId(settings.FromAddress);
        mail.Headers.Add("Auto-Submitted", "auto-generated");
        mail.Headers.Add("X-ContextIndex-Event", eventType);
        mail.Body = EmailLayout.Body(content);
        return mail;
    }

    /// <summary>The e-mail of a notification: severity and type above the title, the body, the link as the button and the footer.</summary>
    public static EmailContent Content(NotificationMessage m)
    {
        var prefix = m.Severity is NotificationSeverity.Critical or NotificationSeverity.Warning ? "[" + m.SeverityName + "] " : "";
        return new EmailContent
        {
            Culture = m.Culture,
            Subject = prefix + m.Title,
            Title = m.Title,
            Eyebrow = m.SeverityName + " · " + m.TypeName,
            Paragraphs = m.Body.Length > 0 ? m.Body.ReplaceLineEndings("\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries) : [],
            ActionLabel = m.OpenLabel,
            ActionUrl = m.Url,
            ActionFallback = m.Url is null ? null : m.LinkFallback,
            Accent = m.Severity switch { NotificationSeverity.Critical => EmailLayout.AccentCritical, NotificationSeverity.Warning => EmailLayout.AccentWarning, _ => EmailLayout.AccentInfo },
            SentBy = m.SentBy,
            Reason = m.Footer,
            SettingsLabel = m.SettingsLabel,
            SettingsUrl = m.SettingsUrl,
        };
    }

    public static string PlainText(NotificationMessage m) => EmailLayout.Text(Content(m));

    /// <summary>The HTML part of a notification e-mail (inline styles, every value HTML-encoded, right-to-left for Arabic).</summary>
    public static string Html(NotificationMessage m) => EmailLayout.Html(Content(m));

    private static string Limit(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
