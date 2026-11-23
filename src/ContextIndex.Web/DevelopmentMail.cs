using ContextIndex.Modules.Notifications;

namespace ContextIndex.Web;

/// <summary>
/// Development only (the Aspire AppHost sets <c>ContextIndex:DevMail:SmtpHost</c> and <c>:SmtpPort</c> for its MailDev server): when the
/// e-mail settings of Administration → Notifications have no SMTP server yet, they are set to the development mail server so that
/// notifications, password e-mails and log e-mails can be tried without a real mail server. Settings that name a server are never
/// changed. Uses the notification settings as they are (no change to the mail sender).
/// </summary>
public sealed class DevelopmentMail(IConfiguration configuration, NotificationSettingsStore settings, ILogger<DevelopmentMail> logger) : BackgroundService
{
    public const string FromAddress = "contextindex@example.test";

    public static bool Configured(IConfiguration configuration, IHostEnvironment environment) =>
        environment.IsDevelopment() && !string.IsNullOrWhiteSpace(configuration["ContextIndex:DevMail:SmtpHost"]);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The database may still be set up (first run): a few attempts.
        for (var attempt = 0; attempt < 20 && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await ApplyAsync(stoppingToken);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogDebug(ex, "The development mail server could not be configured yet");
            }
            try { await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken); }
            catch (OperationCanceledException) { return; }
        }
    }

    internal async Task<bool> ApplyAsync(CancellationToken cancellationToken)
    {
        var host = configuration["ContextIndex:DevMail:SmtpHost"]!.Trim();
        var port = int.TryParse(configuration["ContextIndex:DevMail:SmtpPort"], out var value) && value is > 0 and <= 65535 ? value : 1025;
        settings.Invalidate();
        var current = await settings.GetAsync(cancellationToken);
        if (!string.IsNullOrWhiteSpace(current.Email.Host))
        {
            logger.LogInformation("E-mail uses {Host}:{Port} (saved settings; the development mail server is not applied)", current.Email.Host, current.Email.Port);
            return false;
        }
        var next = current.Clone();
        next.Email.Enabled = true;
        next.Email.Host = host;
        next.Email.Port = port;
        next.Email.Security = SmtpSecurityModes.None;
        next.Email.UserName = null;
        next.Email.FromAddress ??= FromAddress;
        await settings.SaveAsync(next, "development", null, cancellationToken);
        logger.LogInformation("E-mail goes to the development mail server {Host}:{Port}; read it at {WebUrl}", host, port,
            configuration["ContextIndex:DevMail:WebUrl"] ?? "(MailDev web UI)");
        return true;
    }
}
