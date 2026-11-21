using System.Net;
using System.Net.Sockets;
using System.Text;
using ContextIndex.Core.Notifications;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>Sends e-mail over SMTP with MailKit (MIT): plain, STARTTLS (required) or implicit TLS; HTML and plain-text parts.</summary>
public sealed class EmailSender
{
    public async Task<DeliveryResult> SendAsync(EmailChannelSettings settings, string? password, string to, NotificationMessage message,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(settings.Host) || string.IsNullOrEmpty(settings.FromAddress)) return DeliveryResult.Fatal("The e-mail channel is not configured.");
        MimeMessage mail;
        try
        {
            mail = Build(settings, to, message);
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

    internal static MimeMessage Build(EmailChannelSettings settings, string to, NotificationMessage message)
    {
        var mail = new MimeMessage();
        mail.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress ?? ""));
        mail.To.Add(MailboxAddress.Parse(to));
        var prefix = message.Severity switch { NotificationSeverity.Critical => "[" + message.SeverityName + "] ", NotificationSeverity.Warning => "[" + message.SeverityName + "] ", _ => "" };
        mail.Subject = Limit(prefix + message.Title, 200);
        mail.Headers.Add("Auto-Submitted", "auto-generated");
        mail.Headers.Add("X-ContextIndex-Event", message.EventType);
        mail.Body = new BodyBuilder { TextBody = PlainText(message), HtmlBody = Html(message) }.ToMessageBody();
        return mail;
    }

    public static string PlainText(NotificationMessage m)
    {
        var text = new StringBuilder();
        text.AppendLine(m.Title).AppendLine();
        if (m.Body.Length > 0) text.AppendLine(m.Body).AppendLine();
        text.Append(m.SeverityName).Append(" · ").AppendLine(m.TypeName);
        if (m.Url is not null) text.AppendLine().Append(m.OpenLabel).Append(": ").AppendLine(m.Url);
        if (m.Footer is not null)
        {
            text.AppendLine().AppendLine("--").AppendLine(m.Footer);
            if (m.SettingsUrl is not null) text.Append(m.SettingsLabel).Append(": ").AppendLine(m.SettingsUrl);
        }
        return text.ToString();
    }

    /// <summary>A small self-contained HTML mail (inline styles, every value HTML-encoded, right-to-left for Arabic).</summary>
    public static string Html(NotificationMessage m)
    {
        static string E(string value) => WebUtility.HtmlEncode(value);
        var accent = m.Severity switch { NotificationSeverity.Critical => "#c62828", NotificationSeverity.Warning => "#b26a00", _ => "#00796b" };
        var dir = m.Culture.StartsWith("ar", StringComparison.OrdinalIgnoreCase) ? "rtl" : "ltr";
        var html = new StringBuilder();
        html.Append($"<!DOCTYPE html><html lang=\"{E(m.Culture)}\" dir=\"{dir}\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width\">");
        html.Append($"<title>{E(m.Title)}</title></head>");
        html.Append("<body style=\"margin:0;padding:24px;background:#f4f5f7;font-family:Segoe UI,Helvetica,Arial,sans-serif;color:#1f2328\">");
        html.Append("<table role=\"presentation\" width=\"100%\" style=\"max-width:600px;margin:0 auto;background:#ffffff;border-radius:8px;border:1px solid #d8dde3\">");
        html.Append($"<tr><td style=\"padding:20px 24px;border-top:4px solid {accent};border-radius:8px 8px 0 0\">");
        html.Append($"<p style=\"margin:0 0 8px;font-size:12px;color:#57606a\">ContextIndex · {E(m.SeverityName)} · {E(m.TypeName)}</p>");
        html.Append($"<h1 style=\"margin:0 0 12px;font-size:20px;line-height:1.3\">{E(m.Title)}</h1>");
        if (m.Body.Length > 0) html.Append($"<p style=\"margin:0 0 16px;font-size:15px;line-height:1.5\">{E(m.Body)}</p>");
        if (m.Url is not null)
            html.Append($"<p style=\"margin:0 0 8px\"><a href=\"{E(m.Url)}\" style=\"display:inline-block;padding:10px 16px;background:{accent};color:#ffffff;text-decoration:none;border-radius:6px\">{E(m.OpenLabel)}</a></p>");
        html.Append("</td></tr>");
        if (m.Footer is not null)
        {
            html.Append($"<tr><td style=\"padding:12px 24px 20px;font-size:12px;color:#57606a;border-top:1px solid #eaeef2\">{E(m.Footer)}");
            if (m.SettingsUrl is not null) html.Append($" <a href=\"{E(m.SettingsUrl)}\" style=\"color:#0969da\">{E(m.SettingsLabel)}</a>");
            html.Append("</td></tr>");
        }
        html.Append("</table></body></html>");
        return html.ToString();
    }

    private static string Limit(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
