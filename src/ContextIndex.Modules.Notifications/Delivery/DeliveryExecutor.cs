// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Modules.Notifications.Delivery;

/// <summary>Sends one delivery on its channel (loads the target and the decrypted secrets just for the attempt).</summary>
public sealed class DeliveryExecutor(
    IServiceScopeFactory scopeFactory,
    NotificationSettingsStore settingsStore,
    INotificationTextLocalizer localizer,
    INotificationSecretProtector protector,
    EmailSender email,
    TelegramClient telegram,
    WebhookSender webhooks,
    NotificationBaseUrl baseUrl,
    NotificationInstance? instance = null,
    NotificationTypeAvailability? availability = null)
{
    public async Task<DeliveryResult> ExecuteAsync(NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetDeliverySettingsAsync(cancellationToken);
        // A plugin's type is no longer delivered once its plugin is not usable (also deliveries already queued or waiting for a retry).
        PluginNotificationTypeState? plugin = null;
        if (NotificationCatalog.IsPluginType(delivery.EventType) && availability is not null)
        {
            plugin = availability.StateOf(delivery.EventType);
            if (plugin is not { Usable: true }) return DeliveryResult.Fatal("The plugin of this notification type is not usable now (" + (plugin?.Reason ?? "unknown type") + ").");
        }
        var message = NotificationMessages.For(delivery, settings, localizer, baseUrl.Value, instance?.Name, plugin?.Type.TextFor(delivery.Culture).Name);
        await using var scope = scopeFactory.CreateAsyncScope();
        switch (delivery.Channel)
        {
            case NotificationChannels.InApp:
                await scope.ServiceProvider.GetRequiredService<IInAppNotificationSink>().DeliverAsync(delivery, cancellationToken);
                return DeliveryResult.Ok;
            case NotificationChannels.Email:
            {
                if (!settings.Email.Enabled) return DeliveryResult.Fatal("The e-mail channel is turned off.");
                var to = delivery.UserId is null ? delivery.Target : await CurrentEmailAsync(scope.ServiceProvider, delivery.UserId, cancellationToken) ?? delivery.Target;
                var password = string.IsNullOrEmpty(settings.Email.UserName) ? null : await settingsStore.GetSecretAsync(NotificationSecrets.SmtpPassword, cancellationToken);
                return await email.SendAsync(settings.Email, password, to, message, cancellationToken);
            }
            case NotificationChannels.Telegram:
            {
                if (!settings.Telegram.Enabled) return DeliveryResult.Fatal("The Telegram channel is turned off.");
                var token = await settingsStore.GetSecretAsync(NotificationSecrets.TelegramBotToken, cancellationToken);
                if (token is null) return DeliveryResult.Fatal("No Telegram bot token is configured.");
                return await telegram.SendMessageAsync(token, delivery.Target, TelegramText.Format(message), cancellationToken);
            }
            case NotificationChannels.Webhook:
            {
                if (delivery.WebhookId is not { } id) return DeliveryResult.Fatal("The webhook no longer exists.");
                var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
                var webhook = await db.NotificationWebhooks.AsNoTracking().FirstOrDefaultAsync(w => w.Id == id, cancellationToken);
                if (webhook is null) return DeliveryResult.Fatal("The webhook no longer exists.");
                if (!webhook.Enabled) return DeliveryResult.Fatal("The webhook is turned off.");
                if (webhook.OwnerUserId is not null && !settings.Webhooks.AllowPersonalWebhooks) return DeliveryResult.Fatal("Personal webhooks are not allowed.");
                var target = Decrypt(webhook);
                if (target is null) return DeliveryResult.Fatal("The webhook secrets cannot be decrypted (the Data Protection key ring changed); save the webhook again.");
                var result = await webhooks.SendAsync(target, message, settings.Webhooks, cancellationToken, personal: webhook.OwnerUserId is not null);
                await RecordWebhookResultAsync(db, id, result, cancellationToken);
                return result;
            }
            default:
                return DeliveryResult.Fatal("Unknown channel.");
        }
    }

    /// <summary>The decrypted webhook target, or null when a secret cannot be decrypted.</summary>
    public WebhookTarget? Decrypt(NotificationWebhook webhook)
    {
        var url = protector.Unprotect(webhook.ProtectedUrl);
        if (url is null) return null;
        string? header = null, key = null;
        if (webhook.ProtectedSecretHeaderValue is { } protectedHeader && (header = protector.Unprotect(protectedHeader)) is null) return null;
        if (webhook.ProtectedSigningKey is { } protectedKey && (key = protector.Unprotect(protectedKey)) is null) return null;
        return new WebhookTarget(url, webhook.Format, webhook.SecretHeaderName, header, key);
    }

    private static async Task<string?> CurrentEmailAsync(IServiceProvider services, string userId, CancellationToken cancellationToken) =>
        await services.GetRequiredService<IIdentityDb>().Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Email).FirstOrDefaultAsync(cancellationToken);

    private static async Task RecordWebhookResultAsync(INotificationsDb db, Guid id, DeliveryResult result, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        if (result.Success)
            await db.NotificationWebhooks.Where(w => w.Id == id).ExecuteUpdateAsync(s => s.SetProperty(w => w.LastSuccessAt, now), cancellationToken);
        else
            await db.NotificationWebhooks.Where(w => w.Id == id).ExecuteUpdateAsync(s => s.SetProperty(w => w.LastFailureAt, now).SetProperty(w => w.LastError, result.Error),
                cancellationToken);
    }
}

/// <summary>The configured public address (<c>ContextIndex:PublicBaseUrl</c>) for links; the notification settings can override it.</summary>
public sealed record NotificationBaseUrl(string? Value);

/// <summary>The name of this installation in e-mail footers (<c>ContextIndex:Monitoring:InstanceName</c>, else the machine name).</summary>
public sealed record NotificationInstance(string Name);
