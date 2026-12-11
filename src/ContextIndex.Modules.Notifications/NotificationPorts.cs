// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Core.Notifications;
using ContextIndex.Modules.Notifications.Channels;

namespace ContextIndex.Modules.Notifications;

/// <summary>Configuration section <c>ContextIndex:Notifications</c> (docs/CONFIGURATION.md#notifications).</summary>
public sealed class NotificationOptions
{
    /// <summary>False disables delivery entirely (no dispatcher, events are dropped).</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>A self-hosted Telegram Bot API server (https://github.com/tdlib/telegram-bot-api); default https://api.telegram.org.</summary>
    public string? TelegramApiBaseUrl { get; set; }
    /// <summary>How often the dispatcher looks for due deliveries when nothing signals it (seconds).</summary>
    public int DispatchIntervalSeconds { get; set; } = 5;
}

/// <summary>Localized texts of notifications. The web host renders the <c>SharedResource</c> templates; other hosts use English.</summary>
public interface INotificationTextLocalizer
{
    /// <summary>Title and body of an event in a UI language (falls back to the event's English texts).</summary>
    (string Title, string Body) Render(string culture, NotificationEvent notification);

    /// <summary>A text resource (<paramref name="fallback"/> when the key is missing), formatted with <paramref name="arguments"/>.</summary>
    string Text(string culture, string key, string fallback, params object[] arguments);
}

/// <summary>English texts (hosts without UI resources).</summary>
public sealed class EnglishNotificationTextLocalizer : INotificationTextLocalizer
{
    public (string Title, string Body) Render(string culture, NotificationEvent notification) => (notification.Title, notification.Body);

    public string Text(string culture, string key, string fallback, params object[] arguments) =>
        arguments.Length == 0 ? fallback : string.Format(CultureInfo.InvariantCulture, fallback, arguments);
}

/// <summary>Resource keys of the notification texts.</summary>
public static class NotificationTextKeys
{
    public static string TypeName(string type) => "NtfType_" + Key(type);
    public static string Title(string type) => "NtfTitle_" + Key(type);
    public static string Body(string type) => "NtfBody_" + Key(type);
    public const string OpenInApp = "NtfOpenInApp";
    public const string EmailFooter = "NtfEmailFooter";
    public const string SettingsLink = "NtfSettingsLink";
    public const string TestTitle = "NtfTestTitle";
    public const string TestBody = "NtfTestBody";
    public const string TelegramConnected = "NtfTelegramConnectedMessage";
    public const string MailSentBy = "MailSentBy";
    public const string MailLinkFallback = "MailLinkFallback";
    public const string MailTestReason = "MailTestReason";

    public static string Severity(NotificationSeverity severity) => severity switch
    {
        NotificationSeverity.Critical => "SeverityCritical",
        NotificationSeverity.Warning => "SeverityWarning",
        _ => "SeverityInfo",
    };

    private static string Key(string type) => type.Replace('.', '_');
}

/// <summary>Writes in-app notifications (the notification bell; implemented by the web host's monitoring storage).</summary>
public interface IInAppNotificationSink
{
    Task DeliverAsync(NotificationDelivery delivery, CancellationToken cancellationToken);
}

/// <summary>Wakes the dispatcher when new deliveries were queued.</summary>
public sealed class NotificationSignal
{
    private readonly SemaphoreSlim signal = new(0, 1);

    public void Notify()
    {
        try { if (signal.CurrentCount == 0) signal.Release(); }
        catch (SemaphoreFullException) { }
    }

    public Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken) => signal.WaitAsync(timeout, cancellationToken);
}

/// <summary>Builds the channel message of a delivery (localized chrome texts, absolute links).</summary>
public static class NotificationMessages
{
    public const string SettingsPath = "/account/notifications";

    /// <param name="typeName">The name of a plugin's type in the delivery's language (the built-in types have resources).</param>
    public static NotificationMessage For(NotificationDelivery delivery, NotificationSettings settings, INotificationTextLocalizer localizer, string? configuredBaseUrl,
        string? instanceName = null, string? typeName = null)
    {
        var culture = delivery.Culture;
        var severity = NotificationSeverities.Parse(delivery.Severity);
        var baseUrl = settings.PublicBaseUrl ?? configuredBaseUrl?.TrimEnd('/');
        return new NotificationMessage
        {
            EventType = delivery.EventType,
            TypeName = typeName ?? localizer.Text(culture, NotificationTextKeys.TypeName(delivery.EventType), delivery.EventType),
            Severity = severity,
            SeverityName = localizer.Text(culture, NotificationTextKeys.Severity(severity), severity switch
            {
                NotificationSeverity.Critical => "Critical", NotificationSeverity.Warning => "Warning", _ => "Info",
            }),
            Title = delivery.Title,
            Body = delivery.Body,
            Url = Absolute(baseUrl, delivery.Link),
            OpenLabel = localizer.Text(culture, NotificationTextKeys.OpenInApp, "Open in ContextIndex"),
            Footer = delivery.UserId is not null
                ? localizer.Text(culture, NotificationTextKeys.EmailFooter, "You receive this message because of your notification settings in ContextIndex.")
                : delivery.EventType == NotificationEventTypes.Test
                    ? localizer.Text(culture, NotificationTextKeys.MailTestReason, "You receive this message because an administrator sent a test message to this address.")
                    : null,
            LinkFallback = localizer.Text(culture, NotificationTextKeys.MailLinkFallback, "If the button does not work, copy this address into your browser:"),
            SentBy = localizer.Text(culture, NotificationTextKeys.MailSentBy, "Sent by ContextIndex on {0}", string.IsNullOrWhiteSpace(instanceName) ? "ContextIndex" : instanceName),
            SettingsUrl = delivery.UserId is null ? null : Absolute(baseUrl, SettingsPath),
            SettingsLabel = localizer.Text(culture, NotificationTextKeys.SettingsLink, "Notification settings"),
            OccurredAt = delivery.CreatedAt,
            EventId = delivery.EventId,
            DeliveryId = delivery.Id,
            Culture = culture,
        };
    }

    /// <summary>An absolute URL for an application-relative link (only paths starting with a single '/').</summary>
    public static string? Absolute(string? baseUrl, string? link)
    {
        if (string.IsNullOrEmpty(baseUrl) || string.IsNullOrEmpty(link) || !link.StartsWith('/') || link.StartsWith("//", StringComparison.Ordinal)) return null;
        return baseUrl + link;
    }
}
