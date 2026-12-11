// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;

namespace ContextIndex.Modules.Notifications;

/// <summary>
/// A user who may receive notifications: role and readable projects (from the user's own access, not an API key). <paramref name="HiddenProjects"/>:
/// other users' personal projects (client agent), never readable, also not for administrators.
/// </summary>
public sealed record NotificationRecipient(string UserId, bool IsAdministrator, IReadOnlySet<string>? ReadableProjects, IReadOnlySet<string>? HiddenProjects = null)
{
    public bool CanRead(string projectId) =>
        !IsHidden(projectId) && (IsAdministrator || ReadableProjects is null || ReadableProjects.Contains(projectId));

    /// <summary>True when the event's project is another user's personal project.</summary>
    public bool IsHidden(string? projectId) => projectId is not null && HiddenProjects?.Contains(projectId) == true;

    public static NotificationRecipient From(AccessScope scope) =>
        new(scope.UserId ?? "", scope.IsAdministrator, scope.IsAdministrator ? null : scope.ReadableProjects ?? new HashSet<string>(), scope.HiddenProjects);
}

/// <summary>Why a cell of the subscription matrix cannot be changed by the user.</summary>
public static class SubscriptionLocks
{
    /// <summary>Required by an administrator (default channel of a mandatory type).</summary>
    public const string Mandatory = "mandatory";
    /// <summary>The channel is reserved for administrators.</summary>
    public const string ChannelNotAllowed = "channel-not-allowed";
    /// <summary>A plugin's type while its plugin is not usable (licence, switched off, removed): kept, shown, not changeable.</summary>
    public const string PluginUnavailable = "plugin-unavailable";
}

/// <summary>
/// Who receives what (docs/NOTIFICATIONS.md#permissions), enforced on the server for every event and every preference change:
/// <list type="bullet">
/// <item>Administrators may receive every type. Other users only types that are not for administrators only, and only events
///   about a project they can read, about themselves, or system-wide events of types an administrator opened to everyone.</item>
/// <item>A channel reserved for administrators is never used for other users; events below a channel's minimum severity are never
///   sent on it.</item>
/// <item>A user's choice wins over the administrator's default, except for the default channels of a mandatory type.</item>
/// </list>
/// </summary>
public static class SubscriptionResolver
{
    /// <summary>True when the user may see (and subscribe to) the event type at all.</summary>
    public static bool CanSubscribe(EffectiveTypePolicy type, NotificationRecipient recipient) => recipient.IsAdministrator || !type.AdministratorsOnly;

    /// <summary>True when the user may receive this event (type audience and the event's project/user scope).</summary>
    public static bool CanReceive(EffectiveTypePolicy type, NotificationRecipient recipient, NotificationEvent notification)
    {
        // Events about another user's personal project reach nobody else, also no administrator (their text can name the project).
        if (recipient.IsHidden(notification.ProjectId)) return false;
        if (recipient.IsAdministrator) return true;
        if (type.AdministratorsOnly) return false;
        if (notification.UserId is { } userId) return string.Equals(userId, recipient.UserId, StringComparison.Ordinal);
        if (notification.ProjectId is { } projectId) return recipient.CanRead(projectId);
        // System-wide events of a type an administrator opened to everyone (project- and user-scoped types always name their scope).
        return type.Type.Scope == NotificationCatalog.ScopeSystem;
    }

    /// <summary>Whether the channel is available to the user at all (administrator policy).</summary>
    public static bool ChannelAllowed(NotificationSettings settings, string channel, NotificationRecipient recipient) =>
        recipient.IsAdministrator || settings.ChannelPolicyFor(channel).AllowUsers;

    /// <summary>The lock of one matrix cell, or null when the user may change it.</summary>
    public static string? LockOf(NotificationSettings settings, EffectiveTypePolicy type, string channel, NotificationRecipient recipient)
    {
        if (!ChannelAllowed(settings, channel, recipient)) return SubscriptionLocks.ChannelNotAllowed;
        if (type.Mandatory && type.DefaultChannels.Contains(channel)) return SubscriptionLocks.Mandatory;
        return null;
    }

    /// <summary>The effective subscription of one cell (the user's choice, else the default; locks applied).</summary>
    public static bool IsSubscribed(NotificationSettings settings, EffectiveTypePolicy type, string channel, NotificationRecipient recipient,
        IReadOnlyDictionary<(string Type, string Channel), bool> preferences)
    {
        if (!CanSubscribe(type, recipient)) return false;
        switch (LockOf(settings, type, channel, recipient))
        {
            case SubscriptionLocks.ChannelNotAllowed:
                return false;
            case SubscriptionLocks.Mandatory:
                return true;
        }
        return preferences.TryGetValue((type.Type.Id, channel), out var chosen) ? chosen : type.DefaultChannels.Contains(channel);
    }

    /// <summary>The channels on which the recipient receives this event (before target checks, deduplication and rate limits).</summary>
    public static IReadOnlyList<string> ChannelsFor(NotificationSettings settings, EffectiveTypePolicy type, NotificationRecipient recipient,
        NotificationEvent notification, IReadOnlyDictionary<(string Type, string Channel), bool> preferences)
    {
        if (!CanReceive(type, recipient, notification)) return [];
        var channels = new List<string>();
        foreach (var channel in NotificationChannels.All)
        {
            if (!ChannelAllowed(settings, channel, recipient)) continue;
            if (notification.Severity < NotificationSeverities.Parse(settings.ChannelPolicyFor(channel).MinSeverity)) continue;
            var subscribed = type.Mandatory && type.DefaultChannels.Contains(channel)
                || (preferences.TryGetValue((type.Type.Id, channel), out var chosen) ? chosen : type.DefaultChannels.Contains(channel));
            if (subscribed) channels.Add(channel);
        }
        return channels;
    }
}
