// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Plugins;

public static partial class PluginExtensionPoints
{
    /// <summary>
    /// The plugin's own notification types (plugin API 1.6, <see cref="INotificationTypeProvider"/>): listed in every user's notification
    /// settings and in the administrators' event type matrix, raised by the plugin through <see cref="IPluginNotifications"/> and delivered
    /// through the host's channels (in-app, e-mail, Telegram, webhooks) - only while the plugin is usable.
    /// </summary>
    public const string NotificationTypes = "notification-types";
}

/// <summary>
/// The extension point <c>notification-types</c> (plugin API 1.6): notification types of a plugin, delivered by the host like its own. A type
/// is offered (listed, subscribable, delivered) only while its plugin is usable: installed, switched on, selected under Extension points and
/// free, in its trial or licensed. While it is not, the settings show the type as unavailable with the reason, nothing of it is delivered,
/// it cannot be switched on, and every stored choice (the users' subscriptions, the administrators' policy) is kept and applies again as soon
/// as the plugin is usable again.
/// </summary>
/// <remarks>
/// <see cref="GetNotificationTypes"/> is read often: fast, no I/O. The host remembers the types it saw (so that it can name them while the
/// plugin is missing) and hands the provider its sender once (<see cref="AttachNotifications"/>).
/// </remarks>
public interface INotificationTypeProvider : IPluginExtension
{
    /// <summary>The plugin's notification types (at most <see cref="PluginNotificationLimits.MaxTypes"/>; invalid ones are left out).</summary>
    IReadOnlyList<PluginNotificationType> GetNotificationTypes();

    /// <summary>
    /// The host's sender for this plugin's types, handed over once while the provider is in use (keep it; it refuses everything while the
    /// plugin is not usable). The default ignores it.
    /// </summary>
    void AttachNotifications(IPluginNotifications notifications)
    {
    }
}

/// <summary>
/// A notification type of a plugin. The host's id of the type is <c>plugins.&lt;plugin id&gt;.&lt;id&gt;</c> (subscriptions, the event type
/// matrix, webhook payloads, the delivery log).
/// </summary>
/// <param name="Id">Stable within the plugin: lower-case letters and digits separated by '-' (at most 60 characters).</param>
/// <param name="Name">The name in the settings (plain text, at most 80 characters are shown).</param>
/// <param name="Description">What the notification says and when it comes (plain text, at most 300 characters).</param>
public sealed record PluginNotificationType(string Id, string Name, string Description)
{
    /// <summary>The group of the matrix (<see cref="PluginNotificationGroups"/>; unknown values: <see cref="PluginNotificationGroups.Plugins"/>).</summary>
    public string Group { get; init; } = PluginNotificationGroups.Plugins;

    /// <summary>The channels recipients receive it on until they change their subscription (<see cref="PluginNotificationChannels"/>).</summary>
    public IReadOnlyList<string> DefaultChannels { get; init; } = [PluginNotificationChannels.InApp];

    /// <summary>
    /// True (default): for administrators only (an administrator can open it to users in the matrix). False: per user - every user may
    /// subscribe, and a notification about one user (<see cref="PluginNotification.UserId"/>) goes to that user (and the administrators).
    /// </summary>
    public bool AdministratorsOnly { get; init; } = true;

    /// <summary>The usual severity shown in the matrix: info, warning or critical.</summary>
    public string Severity { get; init; } = PluginNotificationSeverities.Info;

    /// <summary>Name and description in other UI languages: culture ("de", "ar", "pt-PT") → texts. Missing languages show <see cref="Name"/>.</summary>
    public IReadOnlyDictionary<string, PluginNotificationText>? Translations { get; init; }
}

/// <summary>A name and description (types) or a title and body (notifications) in one language.</summary>
public sealed record PluginNotificationText(string Title, string Body);

/// <summary>The groups of the event type matrix a plugin type can be filed under.</summary>
public static class PluginNotificationGroups
{
    public const string System = "system";
    public const string Resources = "resources";
    public const string Usage = "usage";
    public const string AiModels = "ai";
    public const string Updates = "updates";
    public const string Licenses = "licenses";
    public const string Security = "security";

    /// <summary>The plugins' own group (the default).</summary>
    public const string Plugins = "plugins";

    public static IReadOnlyList<string> All { get; } = [System, Resources, Usage, AiModels, Updates, Licenses, Security, Plugins];
}

/// <summary>The delivery channels.</summary>
public static class PluginNotificationChannels
{
    public const string InApp = "inapp";
    public const string Email = "email";
    public const string Telegram = "telegram";
    public const string Webhook = "webhook";

    public static IReadOnlyList<string> All { get; } = [InApp, Email, Telegram, Webhook];
}

/// <summary>The severities of notifications.</summary>
public static class PluginNotificationSeverities
{
    public const string Info = "info";
    public const string Warning = "warning";
    public const string Critical = "critical";

    public static IReadOnlyList<string> All { get; } = [Info, Warning, Critical];
}

/// <summary>The limits of plugin notifications.</summary>
public static partial class PluginNotificationLimits
{
    public const int MaxTypes = 50;
    public const int MaxTitle = 200;
    public const int MaxBody = 1000;

    /// <summary>Notifications one plugin may raise per minute (more are refused with <see cref="PluginNotificationResult.RateLimited"/>).</summary>
    public const int MaxPerMinute = 60;

    /// <summary>A valid type id.</summary>
    public static bool IsValidTypeId(string? id) => id is { Length: >= 1 and <= 60 } && TypeId().IsMatch(id);

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex TypeId();
}

/// <summary>Raises the plugin's notifications (handed over by <see cref="INotificationTypeProvider.AttachNotifications"/>).</summary>
public interface IPluginNotifications
{
    /// <summary>
    /// Raises one notification of one of the plugin's types. The host checks that the type is the plugin's and that the plugin is usable,
    /// then delivers it to the type's subscribers like its own notifications (permissions, subscriptions, quiet hours, deduplication, rate
    /// limits). Never throws for a refusal: the result says why.
    /// </summary>
    Task<PluginNotificationResult> RaiseAsync(PluginNotification notification, CancellationToken cancellationToken);
}

/// <summary>One notification of a plugin. Texts are plain text: never project content, secrets or personal data the recipient may not see.</summary>
/// <param name="TypeId">The type's <see cref="PluginNotificationType.Id"/>.</param>
/// <param name="Title">The English title (at most <see cref="PluginNotificationLimits.MaxTitle"/> characters).</param>
/// <param name="Body">The English body: one or two short sentences (at most <see cref="PluginNotificationLimits.MaxBody"/> characters).</param>
public sealed record PluginNotification(string TypeId, string Title, string Body)
{
    /// <summary>info, warning or critical (<see cref="PluginNotificationSeverities"/>).</summary>
    public string Severity { get; init; } = PluginNotificationSeverities.Info;

    /// <summary>Title and body in other languages: culture → texts (each recipient gets his language, else the English text).</summary>
    public IReadOnlyDictionary<string, PluginNotificationText>? Translations { get; init; }

    /// <summary>A path of ContextIndex the notification opens ("/plugins/acme.analytics/savings"); anything else is dropped.</summary>
    public string? Link { get; init; }

    /// <summary>The project it is about: its readers may receive it (unless the type is for administrators only).</summary>
    public string? ProjectId { get; init; }

    /// <summary>The user it is about (per-user types): that user may receive it.</summary>
    public string? UserId { get; init; }

    /// <summary>Notifications with the same key are delivered once per deduplication window (default: type, project and user).</summary>
    public string? DedupKey { get; init; }
}

/// <summary>The outcome of <see cref="IPluginNotifications.RaiseAsync"/>.</summary>
/// <param name="Accepted">The notification was handed to the delivery (recipients without a subscription receive nothing).</param>
/// <param name="Reason">Why it was refused (<see cref="NotUsable"/>, <see cref="UnknownType"/>, <see cref="Invalid"/>, <see cref="RateLimited"/>).</param>
public sealed record PluginNotificationResult(bool Accepted, string? Reason = null)
{
    public const string NotUsable = "not-usable";
    public const string UnknownType = "unknown-type";
    public const string Invalid = "invalid";
    public const string RateLimited = "rate-limited";

    public static PluginNotificationResult Delivered { get; } = new(true);
}
