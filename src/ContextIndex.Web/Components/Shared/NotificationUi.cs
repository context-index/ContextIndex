// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Delivery;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>An editable row of the event type matrix (Administration → Notifications).</summary>
public sealed class NotificationTypeRow
{
    public bool AdministratorsOnly { get; set; }
    public bool Mandatory { get; set; }
    public HashSet<string> Channels { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>Localized names and icons of the notification pages (Administration → Notifications, My notifications).</summary>
public static class NotificationUi
{
    public const string AdminUrl = "/admin/notifications";
    public const string MyUrl = "/account/notifications";

    public static string TypeName(IStringLocalizer localizer, string type) => Lookup(localizer, NotificationTextKeys.TypeName(type), type);

    public static string GroupName(IStringLocalizer localizer, string group) => Lookup(localizer, "NtfGroup_" + group, group);

    public static string ChannelName(IStringLocalizer localizer, string channel) => Lookup(localizer, "NtfChannel_" + channel, channel);

    public static string FormatName(IStringLocalizer localizer, string format) => Lookup(localizer, "NtfFormat_" + format, format);

    public static string StatusName(IStringLocalizer localizer, string status) => Lookup(localizer, "NtfStatus_" + status, status);

    public static string ChannelIcon(string channel) => channel switch
    {
        NotificationChannels.Email => Icons.Mail,
        NotificationChannels.Telegram => Icons.Send,
        NotificationChannels.Webhook => Icons.Link,
        _ => Icons.Bell,
    };

    public static StatusKind StatusKindOf(string status) => status switch
    {
        DeliveryStatus.Sent => StatusKind.Success,
        DeliveryStatus.Failed => StatusKind.Failed,
        DeliveryStatus.Retrying => StatusKind.Warning,
        DeliveryStatus.Sending => StatusKind.Running,
        DeliveryStatus.Pending => StatusKind.Queued,
        _ => StatusKind.Disabled,
    };

    public static string LockText(IStringLocalizer localizer, string? lockId) => lockId switch
    {
        SubscriptionLocks.Mandatory => localizer["NtfLockMandatory"],
        SubscriptionLocks.ChannelNotAllowed => localizer["NtfLockChannel"],
        SubscriptionLocks.PluginUnavailable => localizer["NtfLockPluginUnavailable"],
        _ => "",
    };

    /// <summary>
    /// Why a plugin's notification type is not available now, for the settings ("renew the licence", "switch it on", "install it again"),
    /// with the plugin's name and the host's detail (the licence state).
    /// </summary>
    public static string PluginUnavailableText(IStringLocalizer localizer, string? reason, string? pluginName, string? detail) => reason switch
    {
        PluginNotificationUnavailable.Licence => localizer["NtfPluginUnavailableLicence", pluginName ?? ""],
        PluginNotificationUnavailable.NotSelected => localizer["NtfPluginUnavailableNotSelected", pluginName ?? ""],
        PluginNotificationUnavailable.NotInstalled => localizer["NtfPluginUnavailableNotInstalled", pluginName ?? ""],
        _ => detail ?? "",
    };

    /// <summary>The name of a type: the plugin's own name for plugin types (in the request's language), else the resource.</summary>
    public static string TypeName(IStringLocalizer localizer, NotificationTypeDefinition type) =>
        type.PluginId is null ? TypeName(localizer, type.Id) : type.TextFor(System.Globalization.CultureInfo.CurrentUICulture.Name).Name;

    /// <summary>"HH:mm" of minutes after midnight.</summary>
    public static string Time(int? minutes) => minutes is { } m ? $"{m / 60:00}:{m % 60:00}" : "";

    /// <summary>
    /// Which time zone quiet hours are evaluated in (My notifications): the saved zone, or - without one, or with an id this server
    /// does not know - the server's local time zone, the same fallback as <see cref="QuietHours.FindZone"/>.
    /// </summary>
    public static string TimeZoneHint(IStringLocalizer localizer, string? savedZoneId, TimeZoneInfo? serverZone = null) =>
        QuietHours.TryFindZone(savedZoneId) is { } saved
            ? localizer["NtfTimeZoneInUse", saved.DisplayName]
            : localizer["NtfTimeZoneServerDefault", QuietHours.FindZone(null, serverZone).DisplayName];

    /// <summary>Minutes after midnight of "HH:mm", or null.</summary>
    public static int? ParseTime(string? value) =>
        TimeOnly.TryParseExact(value?.Trim(), ["HH:mm", "H:mm"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var time)
            ? time.Hour * 60 + time.Minute : null;

    private static string Lookup(IStringLocalizer localizer, string key, string fallback)
    {
        var text = localizer[key];
        return text.ResourceNotFound ? fallback : text.Value;
    }
}
