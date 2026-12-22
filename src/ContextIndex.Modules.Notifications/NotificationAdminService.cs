// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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

/// <summary>Sends "test" messages immediately (not through the queue) and records them in the delivery log.</summary>
public sealed class NotificationTestSender(INotificationsDb db, DeliveryExecutor executor, INotificationTextLocalizer localizer, TimeProvider time,
    IAuditLog? audit = null)
{
    /// <summary>Sends a test message and audits it with its target and outcome (administrators and users, every channel; the caller comes from the context).</summary>
    public async Task<NotificationTestResult> SendAsync(string channel, string? userId, Guid? webhookId, string target, string culture, string link,
        CancellationToken cancellationToken)
    {
        var result = await SendUnauditedAsync(channel, userId, webhookId, target, culture, link, cancellationToken);
        if (audit is not null)
            await audit.WriteAsync(new AuditEvent
            {
                Action = "notifications.test-sent", Target = channel, Success = result.Success,
                Details = $"to: {Stored(target)}" + (webhookId is { } id ? $"; webhook: {id}" : "") + (result.Success ? "" : "; error: " + result.Error),
            }, CancellationToken.None);
        return result;
    }

    private static string Stored(string target) => target.Length <= 320 ? target : target[..320];

    /// <summary>Sends a test message for a caller that writes its own, more specific audit entry (the SMTP test: notifications.email-tested).</summary>
    public async Task<NotificationTestResult> SendUnauditedAsync(string channel, string? userId, Guid? webhookId, string target, string culture, string link,
        CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var delivery = new NotificationDelivery
        {
            EventId = Guid.NewGuid(), EventType = NotificationEventTypes.Test, Severity = NotificationSeverities.Info, Channel = channel, UserId = userId,
            WebhookId = webhookId, Target = Stored(target), Culture = culture,
            Title = localizer.Text(culture, NotificationTextKeys.TestTitle, "ContextIndex test message"),
            Body = localizer.Text(culture, NotificationTextKeys.TestBody, "If you can read this, notifications on this channel work."),
            Link = link, DedupKey = "test|" + Guid.NewGuid().ToString("N"), Status = DeliveryStatus.Sending, LockedUntil = now + NotificationDispatcher.Lease,
            CreatedAt = now, UpdatedAt = now, NextAttemptAt = now,
        };
        db.NotificationDeliveries.Add(delivery);
        await db.SaveChangesAsync(cancellationToken);
        DeliveryResult result;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(60));
            result = await executor.ExecuteAsync(delivery, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            result = DeliveryResult.Transient("The attempt timed out.");
        }
        delivery.Attempts = 1;
        delivery.LockedUntil = null;
        delivery.UpdatedAt = time.GetUtcNow();
        delivery.Status = result.Success ? DeliveryStatus.Sent : DeliveryStatus.Failed;
        delivery.SentAt = result.Success ? delivery.UpdatedAt : null;
        delivery.LastError = result.Error;
        await db.SaveChangesAsync(CancellationToken.None);
        return new NotificationTestResult(result.Success, result.Error, delivery.Id);
    }
}

/// <summary>
/// Administration of notifications (Administration → Notifications, <c>/api/v1/admin/notifications</c>): channels and their
/// secrets, the event type matrix, system webhooks, test messages, the delivery log and Telegram chat ids of users.
/// Every method requires an administrator scope.
/// </summary>
public sealed class NotificationAdminService(
    INotificationsDb db,
    IIdentityDb identity,
    NotificationSettingsStore settingsStore,
    WebhookManager webhooks,
    NotificationTestSender tester,
    TelegramClient telegram,
    NotificationBaseUrl baseUrl,
    IAuditLog audit,
    TimeProvider time,
    NotificationTypeAvailability? availability = null)
{
    public async Task<NotificationAdminView> GetAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        Require(scope);
        var settings = (await settingsStore.GetAsync(cancellationToken)).Clone();
        var since = time.GetUtcNow().AddHours(-24);
        var hooks = await db.NotificationWebhooks.AsNoTracking().Where(w => w.OwnerUserId == null).OrderBy(w => w.Name).ToListAsync(cancellationToken);
        return new NotificationAdminView
        {
            Settings = settings,
            HasSmtpPassword = await settingsStore.HasSecretAsync(NotificationSecrets.SmtpPassword, cancellationToken),
            HasTelegramToken = await settingsStore.HasSecretAsync(NotificationSecrets.TelegramBotToken, cancellationToken),
            ConfiguredBaseUrl = baseUrl.Value,
            Types = TypeViews(settings, availability),
            Webhooks = hooks.Select(WebhookManager.ToView).ToList(),
            PendingDeliveries = await db.NotificationDeliveries.CountAsync(d => d.Status == DeliveryStatus.Pending || d.Status == DeliveryStatus.Retrying
                                                                             || d.Status == DeliveryStatus.Sending, cancellationToken),
            FailedDeliveries24h = await db.NotificationDeliveries.CountAsync(d => d.Status == DeliveryStatus.Failed && d.CreatedAt >= since, cancellationToken),
        };
    }

    public static IReadOnlyList<NotificationTypeView> TypeViews(NotificationSettings settings, NotificationTypeAvailability? availability = null)
    {
        var states = (availability?.PluginTypes() ?? []).ToDictionary(t => t.Type.Id, StringComparer.Ordinal);
        var culture = System.Globalization.CultureInfo.CurrentUICulture.Name;
        return NotificationCatalog.Offered(availability).Select(t =>
        {
            var policy = settings.TypePolicyFor(t);
            var view = new NotificationTypeView(t.Id, t.Group, t.TypicalSeverity.ToId(), policy.AdministratorsOnly, t.AdministratorsOnly, policy.Mandatory,
                NotificationChannels.All.Where(policy.DefaultChannels.Contains).ToList(), t.DefaultChannels, t.Scope);
            if (t.PluginId is null || !states.TryGetValue(t.Id, out var state)) return view;
            var (name, description) = t.TextFor(culture);
            return view with
            {
                PluginId = t.PluginId, PluginName = t.PluginName, Name = name, Description = description, Available = state.Usable,
                Unavailable = state.Usable ? null : state.Reason, UnavailableDetail = state.Usable ? null : state.Detail,
            };
        }).ToList();
    }

    /// <summary>Saves the settings and, when given, the SMTP password and the bot token (null keeps them, empty removes them).</summary>
    public async Task<NotificationAdminView> SaveAsync(AccessScope scope, NotificationSettingsUpdate update, CancellationToken cancellationToken)
    {
        Require(scope);
        var settings = update.Settings ?? throw new ValidationException(new Dictionary<string, string[]> { ["settings"] = [ServiceMessages.NtfSettingsRequired] });
        var previous = await settingsStore.GetAsync(cancellationToken);
        if (update.TelegramBotToken is { Length: > 0 }) settings.Telegram.BotUsername = null; // a new bot: asked again by the next test
        else if (settings.Telegram.BotUsername is null) settings.Telegram.BotUsername = previous.Telegram.BotUsername;
        settings.Validate();
        // The policy of a plugin's type cannot change while its plugin is not usable (it applies again, unchanged, once the plugin is usable).
        foreach (var state in (availability?.PluginTypes() ?? []).Where(t => !t.Usable))
        {
            var before = previous.Types.GetValueOrDefault(state.Type.Id);
            var after = settings.Types.GetValueOrDefault(state.Type.Id);
            if (!SamePolicy(before, after))
                throw new ValidationException(new Dictionary<string, string[]> { ["types." + state.Type.Id] = [ServiceMessages.Format(ServiceMessages.NtfPluginTypeUnavailable, state.Type.Id)] });
        }
        if (update.TelegramBotToken is { Length: > 0 } token && !TelegramText.IsBotToken(token.Trim()))
            throw new ValidationException(new Dictionary<string, string[]> { ["telegram.token"] = [ServiceMessages.NtfTelegramTokenInvalid] });
        if (update.SmtpPassword is { Length: > 512 })
            throw new ValidationException(new Dictionary<string, string[]> { ["email.password"] = [ServiceMessages.NtfSecretTooLong] });
        var hasToken = update.TelegramBotToken is { Length: > 0 } || (update.TelegramBotToken is null && await settingsStore.HasSecretAsync(NotificationSecrets.TelegramBotToken, cancellationToken));
        if (settings.Telegram.Enabled && !hasToken)
            throw new ValidationException(new Dictionary<string, string[]> { ["telegram.token"] = [ServiceMessages.NtfTelegramTokenRequired] });
        if (update.SmtpPassword is not null)
            await settingsStore.SetSecretAsync(NotificationSecrets.SmtpPassword, update.SmtpPassword, scope.DisplayName, scope.UserId, cancellationToken);
        if (update.TelegramBotToken is not null)
            await settingsStore.SetSecretAsync(NotificationSecrets.TelegramBotToken, update.TelegramBotToken, scope.DisplayName, scope.UserId, cancellationToken);
        await settingsStore.SaveAsync(settings, scope.DisplayName, scope.UserId, cancellationToken);
        return await GetAsync(scope, cancellationToken);
    }

    private static bool SamePolicy(TypePolicy? a, TypePolicy? b)
    {
        static bool Empty(TypePolicy? p) => p is null || (p.AdministratorsOnly is null && !p.Mandatory && p.Channels is null);
        if (Empty(a) || Empty(b)) return Empty(a) && Empty(b);
        return a!.AdministratorsOnly == b!.AdministratorsOnly && a.Mandatory == b.Mandatory
               && (a.Channels ?? []).OrderBy(c => c, StringComparer.Ordinal).SequenceEqual((b.Channels ?? []).OrderBy(c => c, StringComparer.Ordinal), StringComparer.Ordinal)
               && (a.Channels is null) == (b.Channels is null);
    }

    /// <summary>Sends a test e-mail with the saved settings to <paramref name="to"/> (default: the administrator's own address).</summary>
    public async Task<NotificationTestResult> TestEmailAsync(AccessScope scope, string? to, CancellationToken cancellationToken)
    {
        Require(scope);
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        if (!settings.Email.Enabled) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.NtfChannelNotConfigured, "e-mail"));
        var address = string.IsNullOrWhiteSpace(to) ? await identity.Users.AsNoTracking().Where(u => u.Id == scope.UserId).Select(u => u.Email).FirstOrDefaultAsync(cancellationToken) : to.Trim();
        if (string.IsNullOrWhiteSpace(address)) throw new InvalidOperationException(ServiceMessages.NtfNoEmailAddress);
        if (!NotificationSettings.IsEmail(address))
            throw new ValidationException(new Dictionary<string, string[]> { ["to"] = [ServiceMessages.NtfEmailAddressInvalid] });
        var result = await tester.SendUnauditedAsync(NotificationChannels.Email, null, null, address, await LanguageAsync(scope, cancellationToken), "/admin/notifications", cancellationToken);
        // "Forgot password?" is offered only while the last test with the current settings succeeded.
        await settingsStore.RecordEmailTestAsync(settings.Email, result.Success, result.Error, CancellationToken.None);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "notifications.email-tested", Target = address, Success = result.Success,
            Details = $"server {settings.Email.Host}:{settings.Email.Port} ({settings.Email.Security}); " + (result.Success ? "test message sent" : "failed: " + result.Error) +
                      $"; channel={scope.Channel}",
        }, CancellationToken.None);
        return result;
    }

    /// <summary>Checks the bot token (getMe, stores the bot's user name) and sends a test message to <paramref name="chatId"/> (default: the administrator's connected chat).</summary>
    public async Task<NotificationTestResult> TestTelegramAsync(AccessScope scope, string? chatId, CancellationToken cancellationToken)
    {
        Require(scope);
        var settings = await settingsStore.GetAsync(cancellationToken);
        var token = await settingsStore.GetSecretAsync(NotificationSecrets.TelegramBotToken, cancellationToken);
        if (!settings.Telegram.Enabled || token is null) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.NtfChannelNotConfigured, "Telegram"));
        var (username, error) = await telegram.GetMeAsync(token, cancellationToken);
        if (username is null) return new NotificationTestResult(false, error, null);
        if (settings.Telegram.BotUsername != username)
        {
            var updated = settings.Clone();
            updated.Telegram.BotUsername = username;
            await settingsStore.SaveAsync(updated, scope.DisplayName, scope.UserId, cancellationToken);
        }
        var chat = string.IsNullOrWhiteSpace(chatId)
            ? await db.NotificationUserSettings.AsNoTracking().Where(s => s.UserId == scope.UserId && s.TelegramVerifiedAt != null).Select(s => s.TelegramChatId).FirstOrDefaultAsync(cancellationToken)
            : chatId.Trim();
        if (chat is null) return new NotificationTestResult(true, null, null, "@" + username);
        if (!TelegramText.IsChatId(chat)) throw new ValidationException(new Dictionary<string, string[]> { ["chatId"] = [ServiceMessages.NtfTelegramChatIdInvalid] });
        var result = await tester.SendAsync(NotificationChannels.Telegram, null, null, chat, await LanguageAsync(scope, cancellationToken), "/admin/notifications", cancellationToken);
        return result with { Detail = "@" + username };
    }

    public async Task<IReadOnlyList<WebhookView>> ListWebhooksAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        Require(scope);
        return (await db.NotificationWebhooks.AsNoTracking().Where(w => w.OwnerUserId == null).OrderBy(w => w.Name).ToListAsync(cancellationToken))
            .Select(WebhookManager.ToView).ToList();
    }

    public async Task<WebhookView> SaveWebhookAsync(AccessScope scope, Guid? id, WebhookRequest request, CancellationToken cancellationToken)
    {
        Require(scope);
        return WebhookManager.ToView(await webhooks.SaveAsync(scope, id, null, request, cancellationToken));
    }

    public async Task DeleteWebhookAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        Require(scope);
        await webhooks.DeleteAsync(scope, id, null, cancellationToken);
    }

    public async Task<NotificationTestResult> TestWebhookAsync(AccessScope scope, Guid id, CancellationToken cancellationToken)
    {
        Require(scope);
        var webhook = await db.NotificationWebhooks.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id && w.OwnerUserId == null, cancellationToken)
                      ?? throw new NotFoundException(ServiceMessages.NtfWebhookNotFound);
        return await tester.SendAsync(NotificationChannels.Webhook, null, webhook.Id, $"{webhook.Name} ({webhook.Display})", webhook.Language, "/admin/notifications",
            cancellationToken);
    }

    public async Task<DeliveryPage> ListDeliveriesAsync(AccessScope scope, DeliveryQuery query, CancellationToken cancellationToken)
    {
        Require(scope);
        var rows = db.NotificationDeliveries.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Status)) rows = rows.Where(d => d.Status == query.Status);
        if (!string.IsNullOrWhiteSpace(query.Channel)) rows = rows.Where(d => d.Channel == query.Channel);
        if (!string.IsNullOrWhiteSpace(query.EventType)) rows = rows.Where(d => d.EventType == query.EventType);
        if (!string.IsNullOrWhiteSpace(query.UserId)) rows = rows.Where(d => d.UserId == query.UserId);
        if (query.BeforeId is { } before) rows = rows.Where(d => d.Id < before);
        var limit = Math.Clamp(query.Limit, 1, 500);
        var page = await rows.OrderByDescending(d => d.Id).Take(limit + 1).ToListAsync(cancellationToken);
        var userIds = page.Where(d => d.UserId != null).Select(d => d.UserId!).Distinct().ToList();
        var names = await identity.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.UserName ?? u.Id, cancellationToken);
        var since = time.GetUtcNow().AddDays(-1);
        var counts = (await db.NotificationDeliveries.AsNoTracking().Where(d => d.CreatedAt >= since).GroupBy(d => d.Status)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(cancellationToken)).ToDictionary(c => c.Key, c => c.Count, StringComparer.Ordinal);
        var items = page.Take(limit).Select(d => new DeliveryView
        {
            Id = d.Id, EventId = d.EventId, EventType = d.EventType, Severity = d.Severity, Channel = d.Channel, UserId = d.UserId,
            // The title of a delivery about another user's personal project can name it: metadata only (privacy boundary).
            UserName = d.UserId is null ? null : names.GetValueOrDefault(d.UserId), Target = d.Target,
            Title = d.ProjectId is { } project && scope.IsHidden(project) ? project : d.Title, Status = d.Status, Attempts = d.Attempts,
            LastError = d.LastError, CreatedAt = d.CreatedAt, UpdatedAt = d.UpdatedAt, SentAt = d.SentAt, NextAttemptAt = d.NextAttemptAt, Culture = d.Culture,
        }).ToList();
        return new DeliveryPage(items, page.Count > limit ? items[^1].Id : null, counts);
    }

    /// <summary>Queues a failed or suppressed delivery again (a fresh set of attempts).</summary>
    public async Task<DeliveryView> RetryDeliveryAsync(AccessScope scope, long id, CancellationToken cancellationToken)
    {
        Require(scope);
        var delivery = await db.NotificationDeliveries.FirstOrDefaultAsync(d => d.Id == id, cancellationToken)
                       ?? throw new NotFoundException(ServiceMessages.NtfDeliveryNotFound);
        if (delivery.Status is not (DeliveryStatus.Failed or DeliveryStatus.Suppressed or DeliveryStatus.Retrying))
            throw new InvalidOperationException(ServiceMessages.NtfDeliveryNotRetryable);
        var now = time.GetUtcNow();
        delivery.Status = DeliveryStatus.Pending;
        delivery.Attempts = 0;
        delivery.NextAttemptAt = now;
        delivery.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "notifications.delivery-retried", Target = id.ToString(System.Globalization.CultureInfo.InvariantCulture) },
            cancellationToken);
        return (await ListDeliveriesAsync(scope, new DeliveryQuery { BeforeId = id + 1, Limit = 1 }, cancellationToken)).Items[0];
    }

    /// <summary>Sets (or with null removes) the Telegram chat id of a user, verified by the administrator.</summary>
    public async Task SetUserTelegramAsync(AccessScope scope, string userId, string? chatId, CancellationToken cancellationToken)
    {
        Require(scope);
        if (!await identity.Users.AnyAsync(u => u.Id == userId, cancellationToken)) throw new NotFoundException(ServiceMessages.NtfUserNotFound);
        chatId = string.IsNullOrWhiteSpace(chatId) ? null : chatId.Trim();
        if (chatId is not null && !TelegramText.IsChatId(chatId))
            throw new ValidationException(new Dictionary<string, string[]> { ["chatId"] = [ServiceMessages.NtfTelegramChatIdInvalid] });
        var row = await TelegramVerification.UserSettingsAsync(db, userId, cancellationToken);
        row.TelegramChatId = chatId;
        row.TelegramVerifiedAt = chatId is null ? null : time.GetUtcNow();
        row.TelegramVerifiedBy = chatId is null ? null : scope.DisplayName;
        row.TelegramCodeHash = null;
        row.TelegramCodeExpiresAt = null;
        row.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = chatId is null ? "notifications.telegram-removed" : "notifications.telegram-set", Target = userId,
        }, cancellationToken);
    }

    /// <summary>Telegram connection of every user that has one (Administration → Notifications → Telegram).</summary>
    public async Task<IReadOnlyList<TelegramRecipientView>> TelegramRecipientsAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        Require(scope);
        var rows = await db.NotificationUserSettings.AsNoTracking().Where(s => s.TelegramChatId != null).ToListAsync(cancellationToken);
        var ids = rows.Select(r => r.UserId).ToList();
        var names = await identity.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.UserName ?? u.Id, cancellationToken);
        return rows.Select(r => new TelegramRecipientView(r.UserId, names.GetValueOrDefault(r.UserId) ?? r.UserId, r.TelegramChatId!, r.TelegramVerifiedAt, r.TelegramVerifiedBy))
            .OrderBy(r => r.UserName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private async Task<string> LanguageAsync(AccessScope scope, CancellationToken cancellationToken) =>
        await db.NotificationUserSettings.AsNoTracking().Where(s => s.UserId == scope.UserId).Select(s => s.Language).FirstOrDefaultAsync(cancellationToken) ?? "en";

    private static void Require(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.NtfAdministratorRequired);
    }
}
