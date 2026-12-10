// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Text.Json;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Notifications.Delivery;

/// <summary>
/// Fans an event out into the durable outbox (<c>ci_notification_deliveries</c>): one delivery per recipient, channel and target,
/// rendered in the recipient's language, after permission checks (<see cref="SubscriptionResolver"/>), deduplication, rate limiting and
/// quiet hours. Never throws: when the database cannot be written (it is unreachable) the event is kept in memory (at most 200) and
/// stored by the dispatcher once the database answers again.
/// </summary>
public sealed class NotificationPublisher(
    IServiceScopeFactory scopeFactory,
    NotificationSettingsStore settingsStore,
    INotificationTextLocalizer localizer,
    NotificationSignal signal,
    NotificationOptions options,
    TimeProvider time,
    ILogger<NotificationPublisher> logger,
    NotificationTypeAvailability? availability = null) : INotificationPublisher
{
    private const int MaxPending = 200;
    private readonly ConcurrentQueue<NotificationEvent> pending = new();

    /// <summary>Events waiting for the database.</summary>
    public int PendingCount => pending.Count;

    public async Task PublishAsync(NotificationEvent notification, CancellationToken cancellationToken = default)
    {
        if (!options.Enabled) return;
        try
        {
            await FanOutAsync(notification, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "Notification {Type} could not be queued; it is kept in memory and queued when the database is reachable", notification.Type);
            pending.Enqueue(notification);
            while (pending.Count > MaxPending && pending.TryDequeue(out _))
            {
            }
        }
    }

    /// <summary>Queues the events kept in memory (called by the dispatcher).</summary>
    internal async Task FlushPendingAsync(CancellationToken cancellationToken)
    {
        while (pending.TryPeek(out var notification))
        {
            await FanOutAsync(notification, cancellationToken);
            pending.TryDequeue(out _);
        }
    }

    /// <summary>Creates the deliveries of an event; returns them (tests and the delivery log).</summary>
    internal async Task<IReadOnlyList<NotificationDelivery>> FanOutAsync(NotificationEvent notification, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        if (!settings.Enabled) return [];
        // A plugin's type is delivered only while its plugin is usable (free, in trial or licensed).
        var type = availability is null ? NotificationCatalog.Find(notification.Type) : availability.FindDeliverable(notification.Type);
        if (type is null)
        {
            logger.LogDebug("Ignoring notification of unknown or unavailable type {Type}", notification.Type);
            return [];
        }
        var policy = settings.TypePolicyFor(type);
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var identity = scope.ServiceProvider.GetRequiredService<IIdentityDb>();
        var now = time.GetUtcNow();

        var administrators = (await (from ur in identity.UserRoles.AsNoTracking()
                                     join r in identity.Roles.AsNoTracking() on ur.RoleId equals r.Id
                                     where r.Name == Roles.Administrator
                                     select ur.UserId).ToListAsync(cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var users = identity.Users.AsNoTracking().Where(u => u.IsEnabled);
        if (policy.AdministratorsOnly) users = users.Where(u => administrators.Contains(u.Id));
        else if (notification.UserId is { } subject) users = users.Where(u => u.Id == subject || administrators.Contains(u.Id));
        var candidates = await users.Select(u => new { u.Id, u.Email }).ToListAsync(cancellationToken);
        var ids = candidates.Select(c => c.Id).ToList();
        var preferences = (await db.NotificationPreferences.AsNoTracking().Where(p => p.EventType == type.Id && ids.Contains(p.UserId)).ToListAsync(cancellationToken))
            .GroupBy(p => p.UserId).ToDictionary(g => g.Key, g => (IReadOnlyDictionary<(string, string), bool>)g.ToDictionary(p => (p.EventType, p.Channel), p => p.Enabled));
        var userSettings = await db.NotificationUserSettings.AsNoTracking().Where(s => ids.Contains(s.UserId)).ToDictionaryAsync(s => s.UserId, cancellationToken);
        var personalWebhooks = settings.Webhooks.AllowPersonalWebhooks
            ? await db.NotificationWebhooks.AsNoTracking().Where(w => w.OwnerUserId != null && w.Enabled && ids.Contains(w.OwnerUserId)).ToListAsync(cancellationToken)
            : [];
        var resolver = scope.ServiceProvider.GetRequiredService<AccessScopeResolver>();
        var empty = new Dictionary<(string, string), bool>();

        var deliveries = new List<NotificationDelivery>();
        foreach (var candidate in candidates)
        {
            var isAdministrator = administrators.Contains(candidate.Id);
            IReadOnlySet<string>? readable = null;
            IReadOnlySet<string>? hidden = null;
            if (notification.ProjectId is not null)
            {
                // Also for administrators: another user's personal project is hidden from them (privacy boundary of personal projects).
                var userScope = await resolver.ResolveUserAsync(candidate.Id, cancellationToken);
                if (userScope is null) continue;
                readable = userScope.ReadableProjects;
                hidden = userScope.HiddenProjects;
            }
            var recipient = new NotificationRecipient(candidate.Id, isAdministrator, isAdministrator ? null : readable ?? new HashSet<string>(), hidden);
            var channels = SubscriptionResolver.ChannelsFor(settings, policy, recipient, notification, preferences.GetValueOrDefault(candidate.Id) ?? empty);
            if (channels.Count == 0) continue;
            userSettings.TryGetValue(candidate.Id, out var personal);
            var culture = personal?.Language ?? "en";
            var (title, body) = localizer.Render(culture, notification);
            foreach (var channel in channels)
            {
                string? target;
                Guid? webhookId = null;
                switch (channel)
                {
                    case NotificationChannels.InApp:
                        // The bell already shows the source alert to those who can see it.
                        var bellVisible = notification.ProjectId is null || type.Id == NotificationEventTypes.LargeSqliteProject
                            ? isAdministrator && !recipient.IsHidden(notification.ProjectId) : recipient.CanRead(notification.ProjectId);
                        target = notification.ShownInBell && bellVisible ? null : "in-app";
                        break;
                    case NotificationChannels.Email:
                        target = settings.Email.Enabled && !string.IsNullOrWhiteSpace(candidate.Email) ? candidate.Email : null;
                        break;
                    case NotificationChannels.Telegram:
                        target = settings.Telegram.Enabled && personal is { TelegramChatId: { } chat, TelegramVerifiedAt: not null } ? chat : null;
                        break;
                    default:
                        var webhook = personalWebhooks.FirstOrDefault(w => w.OwnerUserId == candidate.Id);
                        target = webhook is null ? null : $"{webhook.Name} ({webhook.Display})";
                        webhookId = webhook?.Id;
                        break;
                }
                if (target is null) continue;
                var delivery = Create(notification, channel, candidate.Id, webhookId, target, culture, title, body, now);
                if (channel != NotificationChannels.InApp && notification.Severity < NotificationSeverity.Critical && personal is not null
                    && QuietHours.QuietUntil(now, personal.QuietHoursStart, personal.QuietHoursEnd, QuietHours.FindZone(personal.TimeZoneId, time.LocalTimeZone)) is { } until)
                    delivery.NextAttemptAt = until;
                deliveries.Add(delivery);
            }
        }

        // System webhooks receive the selected types whatever their audience (they are configured by administrators).
        // Never events about a personal project (client agent): it is readable by its owner only, and their text can name it.
        var personalEvent = notification.ProjectId is { } eventProject
            && (await scope.ServiceProvider.GetRequiredService<Core.Security.IPersonalProjectDirectory>().GetAsync(cancellationToken)).IsPersonal(eventProject);
        var systemWebhooks = personalEvent ? []
            : await db.NotificationWebhooks.AsNoTracking().Where(w => w.OwnerUserId == null && w.Enabled).ToListAsync(cancellationToken);
        foreach (var webhook in systemWebhooks)
        {
            var types = ParseTypes(webhook.EventTypesJson);
            if (types.Count > 0 && !types.Contains(type.Id)) continue;
            if (notification.Severity < NotificationSeverities.Parse(webhook.MinSeverity)
                || notification.Severity < NotificationSeverities.Parse(settings.ChannelPolicyFor(NotificationChannels.Webhook).MinSeverity)) continue;
            var (title, body) = localizer.Render(webhook.Language, notification);
            deliveries.Add(Create(notification, NotificationChannels.Webhook, null, webhook.Id, $"{webhook.Name} ({webhook.Display})", webhook.Language, title, body, now));
        }
        if (deliveries.Count == 0) return deliveries;

        await ApplyThrottleAsync(db, notification, settings, deliveries, now, cancellationToken);
        db.NotificationDeliveries.AddRange(deliveries);
        await db.SaveChangesAsync(cancellationToken);
        signal.Notify();
        return deliveries;
    }

    private static async Task ApplyThrottleAsync(INotificationsDb db, NotificationEvent notification, NotificationSettings settings, List<NotificationDelivery> deliveries,
        DateTimeOffset now, CancellationToken cancellationToken)
    {
        var window = notification.DedupWindow ?? TimeSpan.FromMinutes(settings.Delivery.DedupWindowMinutes);
        var key = notification.EffectiveDedupKey;
        var since = now - (window > TimeSpan.FromHours(1) ? window : TimeSpan.FromHours(1));
        var userIds = deliveries.Where(d => d.UserId != null).Select(d => d.UserId!).Distinct().ToList();
        var webhookIds = deliveries.Where(d => d.WebhookId != null).Select(d => d.WebhookId!.Value).Distinct().ToList();
        var recent = await db.NotificationDeliveries.AsNoTracking()
            .Where(d => d.CreatedAt >= since && d.Status != DeliveryStatus.Suppressed && d.EventType != NotificationEventTypes.Test
                        && ((d.UserId != null && userIds.Contains(d.UserId)) || (d.WebhookId != null && webhookIds.Contains(d.WebhookId.Value))))
            .Select(d => new { d.Channel, d.UserId, d.WebhookId, d.DedupKey, d.CreatedAt }).ToListAsync(cancellationToken);
        foreach (var delivery in deliveries)
        {
            var same = recent.Where(r => r.Channel == delivery.Channel && r.UserId == delivery.UserId && r.WebhookId == delivery.WebhookId).ToList();
            var last = same.Where(r => r.DedupKey == key && r.CreatedAt >= now - window).Select(r => (DateTimeOffset?)r.CreatedAt).Max();
            var lastHour = same.Count(r => r.CreatedAt >= now.AddHours(-1));
            switch (DeliveryThrottle.Decide(notification.Severity, now, last, window, lastHour, settings.Delivery.MaxPerRecipientPerHour))
            {
                case ThrottleDecision.Duplicate:
                    delivery.Status = DeliveryStatus.Suppressed;
                    delivery.LastError = $"Duplicate: already delivered within {Math.Round(window.TotalMinutes)} minutes.";
                    break;
                case ThrottleDecision.RateLimited:
                    delivery.Status = DeliveryStatus.Suppressed;
                    delivery.LastError = $"Rate limit: {settings.Delivery.MaxPerRecipientPerHour} messages per hour reached.";
                    break;
            }
        }
    }

    private static NotificationDelivery Create(NotificationEvent notification, string channel, string? userId, Guid? webhookId, string target, string culture,
        string title, string body, DateTimeOffset now) => new()
    {
        EventId = notification.Id, EventType = notification.Type, Severity = notification.Severity.ToId(), Channel = channel, UserId = userId,
        WebhookId = webhookId, Target = Limit(target, 320), Culture = culture, Title = Limit(title, 300), Body = Limit(body, 1000),
        Link = notification.Link is { Length: <= 500 } link && link.StartsWith('/') ? link : null, ProjectId = notification.ProjectId,
        DedupKey = Limit(notification.EffectiveDedupKey, 300), Status = DeliveryStatus.Pending, NextAttemptAt = now, CreatedAt = now, UpdatedAt = now,
    };

    internal static IReadOnlySet<string> ParseTypes(string json)
    {
        try { return (JsonSerializer.Deserialize<List<string>>(json) ?? []).ToHashSet(StringComparer.Ordinal); }
        catch (JsonException) { return new HashSet<string>(); }
    }

    private static string Limit(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
}
