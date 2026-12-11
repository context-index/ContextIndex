// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Modules.Notifications.Delivery;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Notifications;

/// <summary>
/// The signed-in user's own notification settings (My notifications, <c>/api/v1/account/notifications</c>): the subscription
/// matrix of the event types the user may receive, targets (e-mail from the profile, Telegram with verification, a personal webhook
/// when allowed), quiet hours, language and test messages. Every method acts on the caller's own user only; the permission
/// rules of <see cref="SubscriptionResolver"/> are enforced here, not in the UI.
/// </summary>
public sealed class MyNotificationsService(
    INotificationsDb db,
    IIdentityDb identity,
    NotificationSettingsStore settingsStore,
    WebhookManager webhooks,
    NotificationTestSender tester,
    TelegramVerification telegram,
    IAuditLog audit,
    TimeProvider time,
    NotificationTypeAvailability? availability = null)
{
    public static readonly IReadOnlyList<string> Languages = ["en", "de", "ar", "tr", "fr", "es", "it", "pt", "el"];

    public async Task<MyNotificationsView> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        var recipient = NotificationRecipient.From(scope);
        var email = await identity.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Email).FirstOrDefaultAsync(cancellationToken);
        var personal = await db.NotificationUserSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);
        var webhook = await db.NotificationWebhooks.AsNoTracking().FirstOrDefaultAsync(w => w.OwnerUserId == userId, cancellationToken);
        var preferences = await PreferencesAsync(userId, cancellationToken);
        var hasToken = await settingsStore.HasSecretAsync(NotificationSecrets.TelegramBotToken, cancellationToken);
        var telegramReady = settings.Telegram.Enabled && hasToken;
        var connected = personal is { TelegramChatId: not null, TelegramVerifiedAt: not null };
        var now = time.GetUtcNow();
        var channels = NotificationChannels.All.Select(channel => new MyChannelView(
            channel,
            SubscriptionResolver.ChannelAllowed(settings, channel, recipient) && (channel != NotificationChannels.Webhook || settings.Webhooks.AllowPersonalWebhooks),
            channel switch
            {
                NotificationChannels.Email => settings.Email.Enabled,
                NotificationChannels.Telegram => telegramReady,
                NotificationChannels.Webhook => settings.Webhooks.AllowPersonalWebhooks,
                _ => true,
            },
            channel switch
            {
                NotificationChannels.Email => !string.IsNullOrWhiteSpace(email),
                NotificationChannels.Telegram => connected,
                NotificationChannels.Webhook => webhook is { Enabled: true },
                _ => true,
            },
            settings.ChannelPolicyFor(channel).MinSeverity)).ToList();
        var states = (availability?.PluginTypes() ?? []).ToDictionary(t => t.Type.Id, StringComparer.Ordinal);
        var culture = System.Globalization.CultureInfo.CurrentUICulture.Name;
        var rows = NotificationCatalog.Offered(availability)
            .Select(settings.TypePolicyFor)
            .Where(policy => SubscriptionResolver.CanSubscribe(policy, recipient))
            .Select(policy =>
            {
                // A plugin's type whose plugin is not usable: the stored choices are shown and kept, nothing can be changed.
                var state = policy.Type.PluginId is null ? null : states.GetValueOrDefault(policy.Type.Id);
                var unavailable = state is { Usable: false };
                var row = new SubscriptionRow(policy.Type.Id, policy.Type.Group, policy.Type.TypicalSeverity.ToId(), policy.Type.Scope,
                    NotificationChannels.All.Select(channel =>
                    {
                        var locked = SubscriptionResolver.LockOf(settings, policy, channel, recipient)
                                     ?? (channel == NotificationChannels.Webhook && !settings.Webhooks.AllowPersonalWebhooks ? SubscriptionLocks.ChannelNotAllowed : null);
                        var subscribed = locked == SubscriptionLocks.ChannelNotAllowed ? false
                            : SubscriptionResolver.IsSubscribed(settings, policy, channel, recipient, preferences);
                        return new SubscriptionCell(channel, subscribed, policy.DefaultChannels.Contains(channel),
                            unavailable && locked != SubscriptionLocks.ChannelNotAllowed ? SubscriptionLocks.PluginUnavailable : locked);
                    }).ToList());
                if (state is null) return row;
                var (name, description) = policy.Type.TextFor(culture);
                return row with
                {
                    PluginId = policy.Type.PluginId, PluginName = policy.Type.PluginName, Name = name, Description = description, Available = !unavailable,
                    Unavailable = unavailable ? state.Reason : null, UnavailableDetail = unavailable ? state.Detail : null,
                };
            })
            .ToList();
        return new MyNotificationsView
        {
            UserId = userId,
            Email = email,
            IsAdministrator = scope.IsAdministrator,
            Telegram = new MyTelegramView(telegramReady, settings.Telegram.BotUsername, connected, connected ? personal!.TelegramChatId : null, personal?.TelegramVerifiedAt,
                personal?.TelegramVerifiedBy, personal?.TelegramCodeExpiresAt is { } expires && expires > now && personal.TelegramCodeHash is not null ? expires : null),
            PersonalWebhooksAllowed = settings.Webhooks.AllowPersonalWebhooks,
            Webhook = webhook is null ? null : WebhookManager.ToView(webhook),
            QuietHoursStart = personal?.QuietHoursStart,
            QuietHoursEnd = personal?.QuietHoursEnd,
            TimeZoneId = personal?.TimeZoneId,
            Language = personal?.Language,
            Channels = channels,
            Types = rows,
        };
    }

    /// <summary>
    /// Changes subscriptions. Rejects (403) types the user may not receive and (400) channels reserved for administrators or turning off a
    /// mandatory channel. A choice equal to the default is stored as "default" (follows later changes of the administrator's defaults).
    /// </summary>
    public async Task<MyNotificationsView> SavePreferencesAsync(AccessScope scope, IReadOnlyList<PreferenceChange> changes, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        if (changes.Count > 1000) throw new ValidationException(new Dictionary<string, string[]> { ["preferences"] = [ServiceMessages.Format(ServiceMessages.ChatRange, 0, 1000)] });
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        var recipient = NotificationRecipient.From(scope);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            var type = availability?.Find(change.Type) ?? NotificationCatalog.Find(change.Type);
            if (type is null) throw new ValidationException(new Dictionary<string, string[]> { ["type"] = [ServiceMessages.Format(ServiceMessages.NtfUnknownType, change.Type)] });
            // A plugin's type cannot be switched on while its plugin is not usable (renew the licence, start a trial, switch it on again).
            if (change.Enabled && availability?.StateOf(change.Type) is { Usable: false })
            {
                errors[$"{change.Type}.{change.Channel}"] = [ServiceMessages.Format(ServiceMessages.NtfPluginTypeUnavailable, change.Type)];
                continue;
            }
            var policy = settings.TypePolicyFor(type);
            if (!SubscriptionResolver.CanSubscribe(policy, recipient)) throw new AccessDeniedException(ServiceMessages.Format(ServiceMessages.NtfTypeNotAllowed, change.Type));
            if (!NotificationChannels.IsValid(change.Channel))
            {
                errors[$"{change.Type}.{change.Channel}"] = [ServiceMessages.Format(ServiceMessages.NtfUnknownChannel, change.Channel)];
                continue;
            }
            var locked = SubscriptionResolver.LockOf(settings, policy, change.Channel, recipient);
            if (change.Enabled && (locked == SubscriptionLocks.ChannelNotAllowed
                                   || (change.Channel == NotificationChannels.Webhook && !settings.Webhooks.AllowPersonalWebhooks)))
                errors[$"{change.Type}.{change.Channel}"] = [ServiceMessages.Format(ServiceMessages.NtfChannelNotAllowed, change.Channel)];
            else if (!change.Enabled && locked == SubscriptionLocks.Mandatory)
                errors[$"{change.Type}.{change.Channel}"] = [ServiceMessages.Format(ServiceMessages.NtfMandatory, change.Type)];
        }
        if (errors.Count > 0) throw new ValidationException(errors);

        var existing = await db.NotificationPreferences.Where(p => p.UserId == userId).ToListAsync(cancellationToken);
        foreach (var change in changes)
        {
            var policy = settings.TypePolicyFor((availability?.Find(change.Type) ?? NotificationCatalog.Find(change.Type))!);
            var row = existing.FirstOrDefault(p => p.EventType == change.Type && p.Channel == change.Channel);
            if (change.Enabled == policy.DefaultChannels.Contains(change.Channel))
            {
                if (row is not null)
                {
                    db.NotificationPreferences.Remove(row);
                    existing.Remove(row);
                }
                continue;
            }
            if (row is null)
            {
                // Inserted only when missing, atomically (another request of the user may save the same choice right now), then updated.
                await db.InsertIfMissingAsync(new NotificationPreference { UserId = userId, EventType = change.Type, Channel = change.Channel, Enabled = change.Enabled },
                    cancellationToken);
                row = await db.NotificationPreferences.FirstAsync(p => p.UserId == userId && p.EventType == change.Type && p.Channel == change.Channel, cancellationToken);
                existing.Add(row);
            }
            row.Enabled = change.Enabled;
            row.UpdatedAt = time.GetUtcNow();
        }
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, "notifications.preferences-saved", userId,
            string.Join("; ", changes.Take(50).Select(c => $"{c.Type}.{c.Channel}: {(c.Enabled ? "on" : "off")}")) + (changes.Count > 50 ? $"; (+{changes.Count - 50} more)" : ""),
            cancellationToken);
        return await GetAsync(scope, cancellationToken);
    }

    /// <summary>Removes every personal choice (back to the administrator's defaults).</summary>
    public async Task<MyNotificationsView> ResetPreferencesAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var removed = await db.NotificationPreferences.Where(p => p.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await AuditAsync(scope, "notifications.preferences-reset", userId, $"personal choices removed: {removed}", cancellationToken);
        return await GetAsync(scope, cancellationToken);
    }

    public async Task<MyNotificationsView> SaveSettingsAsync(AccessScope scope, MySettingsUpdate update, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var quiet = update.QuietHoursStart is not null || update.QuietHoursEnd is not null;
        if (quiet && (update.QuietHoursStart is not (>= 0 and < 1440) || update.QuietHoursEnd is not (>= 0 and < 1440)))
            errors["quietHours"] = [ServiceMessages.NtfQuietHoursInvalid];
        var zone = string.IsNullOrWhiteSpace(update.TimeZoneId) ? null : update.TimeZoneId.Trim();
        if (zone is not null)
        {
            try { TimeZoneInfo.FindSystemTimeZoneById(zone); }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException)
            {
                errors["timeZone"] = [ServiceMessages.Format(ServiceMessages.NtfTimeZoneInvalid, zone.Length > 64 ? zone[..64] : zone)];
            }
        }
        var language = string.IsNullOrWhiteSpace(update.Language) ? null : update.Language.Trim().ToLowerInvariant();
        if (language is not null && !Languages.Contains(language)) errors["language"] = [ServiceMessages.Format(ServiceMessages.NtfLanguageInvalid, language.Length > 8 ? language[..8] : language)];
        if (errors.Count > 0) throw new ValidationException(errors);
        var row = await TelegramVerification.UserSettingsAsync(db, userId, cancellationToken);
        var before = (row.QuietHoursStart, row.QuietHoursEnd, row.TimeZoneId, row.Language);
        row.QuietHoursStart = quiet ? update.QuietHoursStart : null;
        row.QuietHoursEnd = quiet ? update.QuietHoursEnd : null;
        row.TimeZoneId = zone;
        if (language is not null) row.Language = language;
        row.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await AuditAsync(scope, "notifications.my-settings-saved", userId, AuditChanges.Describe(("QuietHoursStart", before.QuietHoursStart, row.QuietHoursStart),
            ("QuietHoursEnd", before.QuietHoursEnd, row.QuietHoursEnd), ("TimeZone", before.TimeZoneId, row.TimeZoneId), ("Language", before.Language, row.Language)) ?? "no changes",
            cancellationToken);
        return await GetAsync(scope, cancellationToken);
    }

    /// <summary>Remembers the UI language for messages (the language picker calls this for signed-in users).</summary>
    public async Task SetLanguageAsync(string userId, string language, CancellationToken cancellationToken)
    {
        if (!Languages.Contains(language)) return;
        var row = await TelegramVerification.UserSettingsAsync(db, userId, cancellationToken);
        if (row.Language == language) return;
        var previous = row.Language;
        row.Language = language;
        row.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent { Action = "user.language-changed", Target = userId, Details = AuditChanges.Change("Language", previous, language) },
            cancellationToken);
    }

    public async Task<TelegramCode> CreateTelegramCodeAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        await RequireChannelAsync(scope, NotificationChannels.Telegram, cancellationToken);
        var code = await telegram.CreateCodeAsync(userId, cancellationToken);
        await AuditAsync(scope, "notifications.telegram-code-created", userId, "valid for 15 minutes", cancellationToken);
        return code;
    }

    /// <summary>Checks the bot's messages for the pending code now; returns the updated view (and the error of the check, if any).</summary>
    public async Task<(MyNotificationsView View, string? Error)> VerifyTelegramAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireUser(scope);
        var error = await telegram.PollAsync(cancellationToken);
        var view = await GetAsync(scope, cancellationToken);
        if (error is null && !view.Telegram.Connected) error = ServiceMessages.NtfTelegramCodeNotFound;
        // A connection is audited where it happens (TelegramVerification); a failed check here.
        if (error is not null) await AuditAsync(scope, "notifications.telegram-linked", scope.UserId, error, cancellationToken, success: false);
        return (view, error);
    }

    public async Task<MyNotificationsView> DisconnectTelegramAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var row = await TelegramVerification.UserSettingsAsync(db, userId, cancellationToken);
        row.TelegramChatId = null;
        row.TelegramVerifiedAt = null;
        row.TelegramVerifiedBy = null;
        row.TelegramCodeHash = null;
        row.TelegramCodeExpiresAt = null;
        row.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = userId, Action = "notifications.telegram-removed", Target = userId }, cancellationToken);
        return await GetAsync(scope, cancellationToken);
    }

    public async Task<MyNotificationsView> SaveWebhookAsync(AccessScope scope, WebhookRequest request, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var settings = await settingsStore.GetAsync(cancellationToken);
        if (!settings.Webhooks.AllowPersonalWebhooks || !SubscriptionResolver.ChannelAllowed(settings, NotificationChannels.Webhook, NotificationRecipient.From(scope)))
            throw new AccessDeniedException(ServiceMessages.NtfPersonalWebhooksDisabled);
        var existing = await db.NotificationWebhooks.AsNoTracking().Where(w => w.OwnerUserId == userId).Select(w => (Guid?)w.Id).FirstOrDefaultAsync(cancellationToken);
        await webhooks.SaveAsync(scope, existing, userId, request with { EventTypes = [] }, cancellationToken);
        return await GetAsync(scope, cancellationToken);
    }

    public async Task<MyNotificationsView> DeleteWebhookAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        var existing = await db.NotificationWebhooks.AsNoTracking().Where(w => w.OwnerUserId == userId).Select(w => (Guid?)w.Id).FirstOrDefaultAsync(cancellationToken);
        if (existing is { } id) await webhooks.DeleteAsync(scope, id, userId, cancellationToken);
        return await GetAsync(scope, cancellationToken);
    }

    /// <summary>Sends a test message to the caller's own target on a channel.</summary>
    private Task AuditAsync(AccessScope scope, string action, string? target, string? details, CancellationToken cancellationToken, bool success = true) =>
        audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = target, Details = details, Success = success },
            cancellationToken);

    public async Task<NotificationTestResult> SendTestAsync(AccessScope scope, string channel, CancellationToken cancellationToken)
    {
        var userId = RequireUser(scope);
        if (!NotificationChannels.IsValid(channel))
            throw new ValidationException(new Dictionary<string, string[]> { ["channel"] = [ServiceMessages.Format(ServiceMessages.NtfUnknownChannel, channel)] });
        await RequireChannelAsync(scope, channel, cancellationToken);
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        var personal = await db.NotificationUserSettings.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken);
        var culture = personal?.Language ?? "en";
        switch (channel)
        {
            case NotificationChannels.Email:
                var email = await identity.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Email).FirstOrDefaultAsync(cancellationToken);
                if (string.IsNullOrWhiteSpace(email)) throw new InvalidOperationException(ServiceMessages.NtfNoEmailAddress);
                return await tester.SendAsync(channel, userId, null, email, culture, NotificationMessages.SettingsPath, cancellationToken);
            case NotificationChannels.Telegram:
                if (personal is not { TelegramChatId: { } chat, TelegramVerifiedAt: not null }) throw new InvalidOperationException(ServiceMessages.NtfTelegramNotConnected);
                return await tester.SendAsync(channel, userId, null, chat, culture, NotificationMessages.SettingsPath, cancellationToken);
            case NotificationChannels.Webhook:
                if (!settings.Webhooks.AllowPersonalWebhooks) throw new AccessDeniedException(ServiceMessages.NtfPersonalWebhooksDisabled);
                var webhook = await db.NotificationWebhooks.AsNoTracking().FirstOrDefaultAsync(w => w.OwnerUserId == userId, cancellationToken)
                              ?? throw new InvalidOperationException(ServiceMessages.NtfWebhookNotConfigured);
                return await tester.SendAsync(channel, userId, webhook.Id, $"{webhook.Name} ({webhook.Display})", culture, NotificationMessages.SettingsPath, cancellationToken);
            default:
                return await tester.SendAsync(channel, userId, null, "in-app", culture, NotificationMessages.SettingsPath, cancellationToken);
        }
    }

    private async Task RequireChannelAsync(AccessScope scope, string channel, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        if (!SubscriptionResolver.ChannelAllowed(settings, channel, NotificationRecipient.From(scope)))
            throw new AccessDeniedException(ServiceMessages.Format(ServiceMessages.NtfChannelNotAllowed, channel));
        var configured = channel switch
        {
            NotificationChannels.Email => settings.Email.Enabled,
            NotificationChannels.Telegram => settings.Telegram.Enabled && await settingsStore.HasSecretAsync(NotificationSecrets.TelegramBotToken, cancellationToken),
            NotificationChannels.Webhook => settings.Webhooks.AllowPersonalWebhooks,
            _ => true,
        };
        if (!configured) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.NtfChannelNotConfigured, channel));
    }

    private async Task<IReadOnlyDictionary<(string Type, string Channel), bool>> PreferencesAsync(string userId, CancellationToken cancellationToken) =>
        (await db.NotificationPreferences.AsNoTracking().Where(p => p.UserId == userId).ToListAsync(cancellationToken))
        .ToDictionary(p => (p.EventType, p.Channel), p => p.Enabled);

    private static string RequireUser(AccessScope scope)
    {
        if (!scope.IsAuthenticated || string.IsNullOrEmpty(scope.UserId) || scope.UserId == "local" || scope.IsReadOnlyApiKey)
            throw new AccessDeniedException(ServiceMessages.NtfSignInRequired);
        return scope.UserId;
    }
}
