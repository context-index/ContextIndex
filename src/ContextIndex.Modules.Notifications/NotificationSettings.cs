using System.Net.Mail;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Notifications;

/// <summary>SMTP transport security.</summary>
public static class SmtpSecurityModes
{
    /// <summary>Plain connection (only for a relay on the same host or a trusted network).</summary>
    public const string None = "none";
    /// <summary>Plain connection upgraded with STARTTLS (required; port 587).</summary>
    public const string StartTls = "starttls";
    /// <summary>TLS from the first byte ("implicit TLS", SMTPS; port 465).</summary>
    public const string Tls = "tls";

    public static bool IsValid(string? value) => value is None or StartTls or Tls;
}

public sealed class EmailChannelSettings
{
    public bool Enabled { get; set; }
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string Security { get; set; } = SmtpSecurityModes.StartTls;
    /// <summary>SMTP user name (optional; the password is a protected secret).</summary>
    public string? UserName { get; set; }
    public string? FromAddress { get; set; }
    public string FromName { get; set; } = "ContextIndex";
    /// <summary>
    /// "Forgot password?" on the sign-in page sends a reset link to local accounts with an e-mail address (on by default; offered only while
    /// the channel is on and its last test message with the current settings succeeded).
    /// </summary>
    public bool AllowPasswordReset { get; set; } = true;
}

/// <summary>The last test message of the e-mail channel: when, the result and the settings it was sent with (as a fingerprint).</summary>
public sealed record EmailTestRecord(DateTimeOffset At, bool Succeeded, string? Error, string Fingerprint)
{
    /// <summary>The settings that decide whether mail can be delivered (server, port, security, user, sender); not the password.</summary>
    public static string FingerprintOf(EmailChannelSettings email) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(
            string.Join('|', email.Host ?? "", email.Port.ToString(System.Globalization.CultureInfo.InvariantCulture), email.Security, email.UserName ?? "", email.FromAddress ?? ""))));

    /// <summary>True when the test succeeded with exactly these settings.</summary>
    public bool Proves(EmailChannelSettings email) => Succeeded && string.Equals(Fingerprint, FingerprintOf(email), StringComparison.Ordinal);
}

public sealed class TelegramChannelSettings
{
    public bool Enabled { get; set; }
    /// <summary>The bot's user name as reported by the Bot API (getMe) when the token was tested.</summary>
    public string? BotUsername { get; set; }
}

public sealed class WebhookPolicySettings
{
    /// <summary>Allows webhook targets on loopback, private and link-local addresses (on-premises Teams, Mattermost …).</summary>
    public bool AllowInternalTargets { get; set; }
    /// <summary>Allows plain http URLs (otherwise https only).</summary>
    public bool AllowHttp { get; set; }
    /// <summary>Lets users add a personal webhook as a notification target.</summary>
    public bool AllowPersonalWebhooks { get; set; }
    public int TimeoutSeconds { get; set; } = 10;
}

public sealed class DeliverySettings
{
    /// <summary>The same event (deduplication key) is delivered at most once per target within this window.</summary>
    public int DedupWindowMinutes { get; set; } = 30;
    /// <summary>At most this many messages per target and hour (critical events are exempt).</summary>
    public int MaxPerRecipientPerHour { get; set; } = 30;
    public int MaxAttempts { get; set; } = 6;
    /// <summary>Days the delivery log keeps finished deliveries.</summary>
    public int RetentionDays { get; set; } = 30;
}

/// <summary>Administrator policy of a channel.</summary>
public sealed class ChannelPolicy
{
    /// <summary>False: only administrators may use the channel.</summary>
    public bool AllowUsers { get; set; } = true;
    /// <summary>Events below this severity are never sent on the channel.</summary>
    public string MinSeverity { get; set; } = NotificationSeverities.Info;
}

/// <summary>Administrator policy of an event type (null values: the catalog defaults).</summary>
public sealed class TypePolicy
{
    public bool? AdministratorsOnly { get; set; }
    /// <summary>Recipients cannot turn off the default channels of the type.</summary>
    public bool Mandatory { get; set; }
    /// <summary>Default channels (null: the catalog's).</summary>
    public List<string>? Channels { get; set; }
}

/// <summary>The effective policy of an event type.</summary>
public sealed record EffectiveTypePolicy(NotificationTypeDefinition Type, bool AdministratorsOnly, bool Mandatory, IReadOnlySet<string> DefaultChannels);

/// <summary>Administrator settings of the notification system (ci_settings key <c>notifications</c>; secrets are stored separately, encrypted).</summary>
public sealed class NotificationSettings
{
    public bool Enabled { get; set; } = true;
    /// <summary>Public address of the application for links in messages (default: <c>ContextIndex:PublicBaseUrl</c>).</summary>
    public string? PublicBaseUrl { get; set; }
    public EmailChannelSettings Email { get; set; } = new();
    public TelegramChannelSettings Telegram { get; set; } = new();
    public WebhookPolicySettings Webhooks { get; set; } = new();
    public DeliverySettings Delivery { get; set; } = new();
    public Dictionary<string, ChannelPolicy> Channels { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, TypePolicy> Types { get; set; } = new(StringComparer.Ordinal);

    public static ChannelPolicy DefaultChannelPolicy(string channel) => new()
    {
        AllowUsers = true,
        MinSeverity = channel == NotificationChannels.Telegram ? NotificationSeverities.Warning : NotificationSeverities.Info,
    };

    public ChannelPolicy ChannelPolicyFor(string channel) =>
        Channels.TryGetValue(channel, out var policy) && policy is not null ? policy : DefaultChannelPolicy(channel);

    public EffectiveTypePolicy TypePolicyFor(NotificationTypeDefinition type)
    {
        Types.TryGetValue(type.Id, out var policy);
        return new EffectiveTypePolicy(type, policy?.AdministratorsOnly ?? type.AdministratorsOnly, policy?.Mandatory ?? false,
            new HashSet<string>(policy?.Channels ?? type.DefaultChannels, StringComparer.Ordinal));
    }

    public NotificationSettings Clone() =>
        JsonSerializer.Deserialize<NotificationSettings>(JsonSerializer.Serialize(this, NotificationJson.Options), NotificationJson.Options)!;

    /// <summary>Validates and normalizes; throws <see cref="ValidationException"/> with field keys.</summary>
    public void Validate()
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Fail(string key, string message) => errors[key] = [message];

        PublicBaseUrl = string.IsNullOrWhiteSpace(PublicBaseUrl) ? null : PublicBaseUrl.Trim().TrimEnd('/');
        if (PublicBaseUrl is not null && (!Uri.TryCreate(PublicBaseUrl, UriKind.Absolute, out var baseUri) || baseUri.Scheme is not ("http" or "https")
                                          || !string.IsNullOrEmpty(baseUri.Query) || !string.IsNullOrEmpty(baseUri.UserInfo)))
            Fail("publicBaseUrl", ServiceMessages.NtfBaseUrlInvalid);

        Email ??= new EmailChannelSettings();
        Email.Host = Trim(Email.Host);
        Email.UserName = Trim(Email.UserName);
        Email.FromAddress = Trim(Email.FromAddress);
        Email.FromName = string.IsNullOrWhiteSpace(Email.FromName) ? "ContextIndex" : Email.FromName.Trim();
        Email.Security = (Email.Security ?? "").Trim().ToLowerInvariant();
        if (!SmtpSecurityModes.IsValid(Email.Security)) Fail("email.security", ServiceMessages.NtfSmtpSecurityInvalid);
        if (Email.Port is < 1 or > 65535) Fail("email.port", ServiceMessages.ConnectorPortRange);
        if (Email.Host is { Length: > 255 } || (Email.Host is not null && Email.Host.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))))
            Fail("email.host", ServiceMessages.NtfSmtpHostInvalid);
        if (Email.UserName is { Length: > 256 }) Fail("email.userName", ServiceMessages.Format(ServiceMessages.NtfTooLong, 256));
        if (Email.FromName.Length > 100 || Email.FromName.Any(char.IsControl)) Fail("email.fromName", ServiceMessages.Format(ServiceMessages.NtfTooLong, 100));
        if (Email.FromAddress is not null && !IsEmail(Email.FromAddress)) Fail("email.fromAddress", ServiceMessages.NtfEmailAddressInvalid);
        if (Email.Enabled)
        {
            if (Email.Host is null) Fail("email.host", ServiceMessages.NtfSmtpHostRequired);
            if (Email.FromAddress is null) Fail("email.fromAddress", ServiceMessages.NtfSenderRequired);
        }

        Telegram ??= new TelegramChannelSettings();
        Telegram.BotUsername = Trim(Telegram.BotUsername)?.TrimStart('@');
        if (Telegram.BotUsername is { } bot && (bot.Length > 64 || !bot.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')))
            Fail("telegram.botUsername", ServiceMessages.NtfTelegramBotNameInvalid);

        Webhooks ??= new WebhookPolicySettings();
        if (Webhooks.TimeoutSeconds is < 2 or > 60) Fail("webhooks.timeoutSeconds", ServiceMessages.Format(ServiceMessages.ChatRange, 2, 60));

        Delivery ??= new DeliverySettings();
        if (Delivery.DedupWindowMinutes is < 0 or > 10080) Fail("delivery.dedupWindowMinutes", ServiceMessages.Format(ServiceMessages.ChatRange, 0, 10080));
        if (Delivery.MaxPerRecipientPerHour is < 1 or > 1000) Fail("delivery.maxPerRecipientPerHour", ServiceMessages.Format(ServiceMessages.ChatRange, 1, 1000));
        if (Delivery.MaxAttempts is < 1 or > 12) Fail("delivery.maxAttempts", ServiceMessages.Format(ServiceMessages.ChatRange, 1, 12));
        if (Delivery.RetentionDays is < 1 or > 365) Fail("delivery.retentionDays", ServiceMessages.Format(ServiceMessages.ChatRange, 1, 365));

        Channels = new Dictionary<string, ChannelPolicy>(Channels ?? [], StringComparer.Ordinal);
        foreach (var (channel, policy) in Channels)
        {
            if (!NotificationChannels.IsValid(channel)) Fail("channels", ServiceMessages.Format(ServiceMessages.NtfUnknownChannel, channel));
            else if (policy is null || !NotificationSeverities.IsValid(policy.MinSeverity)) Fail($"channels.{channel}.minSeverity", ServiceMessages.NtfSeverityInvalid);
        }
        Types = new Dictionary<string, TypePolicy>(Types ?? [], StringComparer.Ordinal);
        foreach (var (type, policy) in Types)
        {
            if (NotificationCatalog.Find(type) is null) { Fail("types", ServiceMessages.Format(ServiceMessages.NtfUnknownType, type)); continue; }
            if (policy?.Channels is { } channels)
            {
                if (channels.FirstOrDefault(c => !NotificationChannels.IsValid(c)) is { } unknown)
                    Fail($"types.{type}", ServiceMessages.Format(ServiceMessages.NtfUnknownChannel, unknown));
                policy.Channels = channels.Distinct(StringComparer.Ordinal).ToList();
            }
        }
        if (errors.Count > 0) throw new ValidationException(errors);
    }

    public static bool IsEmail(string value)
    {
        if (value.Length > 254 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
        try
        {
            var address = new MailAddress(value);
            return address.Address == value && address.Host.Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

internal static class NotificationJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}

/// <summary>Encrypts notification secrets (SMTP password, bot token, webhook URLs and keys) with the installation's Data Protection key ring.</summary>
public interface INotificationSecretProtector
{
    string Protect(string value);
    /// <summary>Null when the value cannot be decrypted (key ring changed).</summary>
    string? Unprotect(string protectedValue);
}

/// <summary>Names of the protected channel secrets.</summary>
public static class NotificationSecrets
{
    public const string SmtpPassword = "smtp-password";
    public const string TelegramBotToken = "telegram-token";
}

/// <summary>Reads and writes the notification settings (cached for 15 seconds) and the protected channel secrets.</summary>
public sealed class NotificationSettingsStore(IServiceScopeFactory scopeFactory, INotificationSecretProtector protector)
{
    public const string Key = "notifications";
    private const string SecretPrefix = "notifications.secret.";
    internal const string TelegramOffsetKey = "notifications.telegram.offset";
    internal const string EmailTestKey = "notifications.email.last-test";
    private readonly SemaphoreSlim gate = new(1, 1);
    private NotificationSettings current = new();
    private DateTimeOffset loadedAt = DateTimeOffset.MinValue;

    /// <summary>The last loaded settings without touching the database (may be stale).</summary>
    public NotificationSettings Snapshot => current;

    public async Task<NotificationSettings> GetAsync(CancellationToken cancellationToken = default)
    {
        if (DateTimeOffset.UtcNow - loadedAt < TimeSpan.FromSeconds(15)) return current;
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (DateTimeOffset.UtcNow - loadedAt < TimeSpan.FromSeconds(15)) return current;
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
            var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
            current = Parse(row?.Value);
            loadedAt = DateTimeOffset.UtcNow;
            return current;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Validates, stores and audits the settings (the audit lists the changed sections, never secrets).</summary>
    public async Task<NotificationSettings> SaveAsync(NotificationSettings settings, string actor, string? actorId, CancellationToken cancellationToken = default)
    {
        settings.Validate();
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == Key, cancellationToken);
        var previous = Parse(row?.Value);
        var json = JsonSerializer.Serialize(settings, NotificationJson.Options);
        if (row is null) db.Settings.Add(new SettingEntry { Key = Key, Value = json, UpdatedBy = actor });
        else
        {
            row.Value = json;
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
        current = settings.Clone();
        loadedAt = DateTimeOffset.UtcNow;
        var changed = Changes(previous, settings);
        if (changed.Count > 0 && scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent { Actor = actor, ActorId = actorId, Action = "notifications.settings-updated", Target = Key, Details = string.Join(", ", changed) },
                cancellationToken);
        return current;
    }

    public void Invalidate() => loadedAt = DateTimeOffset.MinValue;

    public async Task<string?> GetSecretAsync(string name, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == SecretPrefix + name, cancellationToken);
        return row is null || row.Value.Length == 0 ? null : protector.Unprotect(row.Value);
    }

    public async Task<bool> HasSecretAsync(string name, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        return await db.Settings.AsNoTracking().AnyAsync(s => s.Key == SecretPrefix + name && s.Value != "", cancellationToken);
    }

    /// <summary>Stores (or with null/empty removes) a channel secret, encrypted; audited without the value.</summary>
    public async Task SetSecretAsync(string name, string? value, string actor, string? actorId, CancellationToken cancellationToken = default)
    {
        if (name is not (NotificationSecrets.SmtpPassword or NotificationSecrets.TelegramBotToken)) throw new ArgumentException("Unknown secret.");
        value = string.IsNullOrEmpty(value) ? null : value;
        if (value is { Length: > 512 }) throw new ValidationException(new Dictionary<string, string[]> { [name] = [ServiceMessages.NtfSecretTooLong] });
        if (value is not null && name == NotificationSecrets.TelegramBotToken && !TelegramText.IsBotToken(value.Trim()))
            throw new ValidationException(new Dictionary<string, string[]> { ["telegram.token"] = [ServiceMessages.NtfTelegramTokenInvalid] });
        if (name == NotificationSecrets.TelegramBotToken) value = value?.Trim();
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == SecretPrefix + name, cancellationToken);
        if (value is null)
        {
            if (row is null) return;
            db.Settings.Remove(row);
        }
        else if (row is null) db.Settings.Add(new SettingEntry { Key = SecretPrefix + name, Value = protector.Protect(value), UpdatedBy = actor });
        else
        {
            row.Value = protector.Protect(value);
            row.UpdatedAt = DateTimeOffset.UtcNow;
            row.UpdatedBy = actor;
        }
        await db.SaveChangesAsync(cancellationToken);
        // A new SMTP password has not been tested yet.
        if (name == NotificationSecrets.SmtpPassword) await RecordEmailTestAsync(null, false, null, cancellationToken);
        if (scope.ServiceProvider.GetService<IAuditLog>() is { } audit)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = actor, ActorId = actorId, Action = value is null ? "notifications.secret-removed" : "notifications.secret-stored", Target = name,
                Details = value is null ? "removed" : "stored (encrypted; the value is not logged)",
            }, cancellationToken);
    }

    /// <summary>The last test message of the e-mail channel (null: never tested, or the SMTP password changed since).</summary>
    public async Task<EmailTestRecord?> GetEmailTestAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == EmailTestKey, cancellationToken);
        if (row is null || string.IsNullOrWhiteSpace(row.Value)) return null;
        try
        {
            return JsonSerializer.Deserialize<EmailTestRecord>(row.Value, NotificationJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Records the result of a test message sent with <paramref name="email"/> (or with null forgets it).</summary>
    public async Task RecordEmailTestAsync(EmailChannelSettings? email, bool succeeded, string? error, CancellationToken cancellationToken = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == EmailTestKey, cancellationToken);
        if (email is null)
        {
            if (row is null) return;
            db.Settings.Remove(row);
        }
        else
        {
            var value = JsonSerializer.Serialize(new EmailTestRecord(DateTimeOffset.UtcNow, succeeded, error, EmailTestRecord.FingerprintOf(email)), NotificationJson.Options);
            if (row is null) db.Settings.Add(new SettingEntry { Key = EmailTestKey, Value = value, UpdatedBy = "notifications" });
            else
            {
                row.Value = value;
                row.UpdatedAt = DateTimeOffset.UtcNow;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    internal async Task<long> GetTelegramOffsetAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var row = await db.Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Key == TelegramOffsetKey, cancellationToken);
        return long.TryParse(row?.Value, System.Globalization.CultureInfo.InvariantCulture, out var offset) ? offset : 0;
    }

    internal async Task SetTelegramOffsetAsync(long offset, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var row = await db.Settings.FirstOrDefaultAsync(s => s.Key == TelegramOffsetKey, cancellationToken);
        var value = offset.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (row is null) db.Settings.Add(new SettingEntry { Key = TelegramOffsetKey, Value = value, UpdatedBy = "notifications" });
        else
        {
            row.Value = value;
            row.UpdatedAt = DateTimeOffset.UtcNow;
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    private static List<string> Changes(NotificationSettings before, NotificationSettings after)
    {
        var changed = new List<string>();
        void Compare(string name, object? a, object? b)
        {
            if (JsonSerializer.Serialize(a, NotificationJson.Options) != JsonSerializer.Serialize(b, NotificationJson.Options)) changed.Add(name);
        }
        Compare("enabled", before.Enabled, after.Enabled);
        Compare("publicBaseUrl", before.PublicBaseUrl, after.PublicBaseUrl);
        // The e-mail settings field by field, old -> new (the password is a separate secret and never part of them).
        foreach (var (name, a, b) in new (string, object?, object?)[]
                 {
                     ("enabled", before.Email.Enabled, after.Email.Enabled), ("host", before.Email.Host, after.Email.Host), ("port", before.Email.Port, after.Email.Port),
                     ("security", before.Email.Security, after.Email.Security), ("userName", before.Email.UserName, after.Email.UserName),
                     ("fromAddress", before.Email.FromAddress, after.Email.FromAddress), ("fromName", before.Email.FromName, after.Email.FromName),
                     ("allowPasswordReset", before.Email.AllowPasswordReset, after.Email.AllowPasswordReset),
                 })
            if (!Equals(a, b)) changed.Add($"email.{name}: {Show(a)} -> {Show(b)}");
        Compare("telegram", before.Telegram, after.Telegram);
        Compare("webhooks", before.Webhooks, after.Webhooks);
        Compare("delivery", before.Delivery, after.Delivery);
        Compare("channels", before.Channels, after.Channels);
        Compare("types", before.Types, after.Types);
        return changed;
    }

    private static string Show(object? value) => value switch
    {
        null => "(none)",
        bool flag => flag ? "true" : "false",
        string text when text.Length > 80 => text[..80] + "…",
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "",
    };

    private static NotificationSettings Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new NotificationSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<NotificationSettings>(json, NotificationJson.Options) ?? new NotificationSettings();
            settings.Email ??= new EmailChannelSettings();
            settings.Telegram ??= new TelegramChannelSettings();
            settings.Webhooks ??= new WebhookPolicySettings();
            settings.Delivery ??= new DeliverySettings();
            settings.Channels = new Dictionary<string, ChannelPolicy>(settings.Channels ?? [], StringComparer.Ordinal);
            settings.Types = new Dictionary<string, TypePolicy>(settings.Types ?? [], StringComparer.Ordinal);
            return settings;
        }
        catch (JsonException)
        {
            return new NotificationSettings();
        }
    }
}
