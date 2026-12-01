// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace ContextIndex.Api;

public sealed record TelegramVerifyResult(MyNotificationsView View, string? Error);

/// <summary>
/// Notification API (docs/API.md#notifications). <c>/api/v1/admin/notifications</c>: channels, secrets (write-only), the event type
/// matrix, system webhooks, test messages and the delivery log for administrators (role re-checked per request).
/// <c>/api/v1/account/notifications</c>: the caller's own subscriptions and targets. Browser sessions only (API keys and OAuth
/// tokens never), CSRF header for changes; the same services and permission checks as the UI.
/// </summary>
public static class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationApi(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/api/v1/admin/notifications").RequireAuthorization(Policies.Administrator).AddEndpointFilter<AdministratorScopeFilter>()
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api")
            .WithTags("Notification administration").WithProblemResponses();

        admin.MapGet("", async (HttpContext http, NotificationAdminService service) => Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Channel settings (secrets only as hasSmtpPassword/hasTelegramToken), the event type matrix, system webhooks and queue counts.")
            .Produces<NotificationAdminView>();
        admin.MapPut("/settings", async (HttpContext http, NotificationAdminService service, NotificationSettingsUpdate update) =>
                Results.Ok(await service.SaveAsync(await http.GetAccessScopeAsync(), update, http.RequestAborted)))
            .Audited("notifications.settings-updated", "notifications").WithSummary("Save channels, delivery rules, channel policies and the event type matrix. Secrets are write-only: null keeps, \"\" removes (audited without values).")
            .Produces<NotificationAdminView>();
        admin.MapPost("/test/email", async (HttpContext http, NotificationAdminService service, TestRequest? request) =>
                Results.Ok(await service.TestEmailAsync(await http.GetAccessScopeAsync(), request?.To, http.RequestAborted)))
            .Audited("notifications.test-sent", "email").WithSummary("Send a test e-mail with the saved SMTP settings (default recipient: the administrator's own address).").Produces<NotificationTestResult>();
        admin.MapPost("/test/telegram", async (HttpContext http, NotificationAdminService service, TestRequest? request) =>
                Results.Ok(await service.TestTelegramAsync(await http.GetAccessScopeAsync(), request?.To, http.RequestAborted)))
            .Audited("notifications.test-sent", "telegram").WithSummary("Check the bot token (getMe) and send a test message to a chat id (default: the administrator's connected chat).").Produces<NotificationTestResult>();

        admin.MapGet("/webhooks", async (HttpContext http, NotificationAdminService service) =>
                Results.Ok(await service.ListWebhooksAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("System webhooks (never the URL or secrets).").Produces<IReadOnlyList<WebhookView>>();
        admin.MapGet("/webhooks/{id:guid}", async (HttpContext http, NotificationAdminService service, Guid id) =>
                (await service.ListWebhooksAsync(await http.GetAccessScopeAsync(), http.RequestAborted)).FirstOrDefault(w => w.Id == id) is { } webhook
                    ? Results.Ok(webhook) : throw new Core.Security.NotFoundException("Webhook not found."))
            .WithSummary("One system webhook (never the URL or secrets); the Location of a created webhook.").Produces<WebhookView>();
        admin.MapPost("/webhooks", async (HttpContext http, NotificationAdminService service, WebhookRequest request) =>
            {
                var created = await service.SaveWebhookAsync(await http.GetAccessScopeAsync(), null, request, http.RequestAborted);
                return Results.Created($"/api/v1/admin/notifications/webhooks/{created.Id}", created);
            })
            .Audited("notifications.webhook-created").WithSummary("Add a system webhook (URL checked against the SSRF rules; URL and secrets stored encrypted).").Produces<WebhookView>(StatusCodes.Status201Created);
        admin.MapPut("/webhooks/{id:guid}", async (HttpContext http, NotificationAdminService service, Guid id, WebhookRequest request) =>
                Results.Ok(await service.SaveWebhookAsync(await http.GetAccessScopeAsync(), id, request, http.RequestAborted)))
            .Audited("notifications.webhook-updated").WithSummary("Change a system webhook (url null keeps the URL; secrets: null keeps, \"\" removes).").Produces<WebhookView>();
        admin.MapDelete("/webhooks/{id:guid}", async (HttpContext http, NotificationAdminService service, Guid id) =>
            {
                await service.DeleteWebhookAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("notifications.webhook-deleted").WithSummary("Remove a system webhook.").Produces(StatusCodes.Status204NoContent);
        admin.MapPost("/webhooks/{id:guid}/test", async (HttpContext http, NotificationAdminService service, Guid id) =>
                Results.Ok(await service.TestWebhookAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("notifications.test-sent").WithSummary("Send a test message to a system webhook now.").Produces<NotificationTestResult>();

        admin.MapGet("/deliveries", async (HttpContext http, NotificationAdminService service, string? status, string? channel, string? type, string? userId, int? limit,
                long? before) =>
                Results.Ok(await service.ListDeliveriesAsync(await http.GetAccessScopeAsync(),
                    new DeliveryQuery { Status = status, Channel = channel, EventType = type, UserId = userId, Limit = limit ?? 100, BeforeId = before }, http.RequestAborted)))
            .WithSummary("Delivery log, newest first (status, attempts, sanitized error; never message secrets). Page with ?before=<nextBeforeId>.")
            .Produces<DeliveryPage>();
        admin.MapPost("/deliveries/{id:long}/retry", async (HttpContext http, NotificationAdminService service, long id) =>
                Results.Ok(await service.RetryDeliveryAsync(await http.GetAccessScopeAsync(), id, http.RequestAborted)))
            .Audited("notifications.delivery-retried").WithSummary("Queue a failed or suppressed delivery again (audited).").Produces<DeliveryView>();
        admin.MapGet("/telegram", async (HttpContext http, NotificationAdminService service) =>
                Results.Ok(await service.TelegramRecipientsAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("Users with a connected Telegram chat.").Produces<IReadOnlyList<TelegramRecipientView>>();
        admin.MapPut("/users/{userId}/telegram", async (HttpContext http, NotificationAdminService service, string userId, AdminTelegramRequest request) =>
            {
                await service.SetUserTelegramAsync(await http.GetAccessScopeAsync(), userId, request.ChatId, http.RequestAborted);
                return Results.NoContent();
            })
            .Audited("notifications.telegram-set").WithSummary("Set (or with null remove) a user's Telegram chat id, verified by the administrator (audited).").Produces(StatusCodes.Status204NoContent);

        var mine = app.MapGroup("/api/v1/account/notifications").RequireAuthorization(Policies.Write)
            .AddEndpointFilter<DomainExceptionFilter>().AddEndpointFilter<CsrfHeaderFilter>().WithMetadata(new CsrfHeaderFilter.Metadata()).RequireRateLimiting("api")
            .WithTags("My notifications").WithProblemResponses();

        mine.MapGet("", async (HttpContext http, MyNotificationsService service) => Results.Ok(await service.GetAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .WithSummary("The caller's subscription matrix (only event types the caller may receive), channels and targets.").Produces<MyNotificationsView>();
        mine.MapPut("/preferences", async (HttpContext http, MyNotificationsService service, IReadOnlyList<PreferenceChange> changes) =>
                Results.Ok(await service.SavePreferencesAsync(await http.GetAccessScopeAsync(), changes, http.RequestAborted)))
            .Audited("notifications.preferences-saved").WithSummary("Turn event types on or off per channel. 403 for types reserved for administrators; 400 for unavailable or mandatory channels.")
            .Produces<MyNotificationsView>();
        mine.MapDelete("/preferences", async (HttpContext http, MyNotificationsService service) =>
                Results.Ok(await service.ResetPreferencesAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("notifications.preferences-reset").WithSummary("Back to the administrator's defaults.").Produces<MyNotificationsView>();
        mine.MapPut("/settings", async (HttpContext http, MyNotificationsService service, MySettingsUpdate update) =>
                Results.Ok(await service.SaveSettingsAsync(await http.GetAccessScopeAsync(), update, http.RequestAborted)))
            .Audited("notifications.my-settings-saved").WithSummary("Quiet hours (minutes after midnight, time zone) and the language of messages.").Produces<MyNotificationsView>();
        mine.MapPost("/telegram/code", async (HttpContext http, MyNotificationsService service) =>
                Results.Ok(await service.CreateTelegramCodeAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("notifications.telegram-code-created").WithSummary("A one-time code (15 minutes) to send to the bot; the response has the t.me link.").Produces<TelegramCode>();
        mine.MapPost("/telegram/verify", async (HttpContext http, MyNotificationsService service) =>
            {
                var (view, error) = await service.VerifyTelegramAsync(await http.GetAccessScopeAsync(), http.RequestAborted);
                return Results.Ok(new TelegramVerifyResult(view, error));
            })
            .Audited("notifications.telegram-linked").WithSummary("Look for the code among the bot's recent messages now (also done in the background every 10 seconds).").Produces<TelegramVerifyResult>();
        mine.MapDelete("/telegram", async (HttpContext http, MyNotificationsService service) =>
                Results.Ok(await service.DisconnectTelegramAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("notifications.telegram-removed").WithSummary("Disconnect the Telegram chat.").Produces<MyNotificationsView>();
        mine.MapPut("/webhook", async (HttpContext http, MyNotificationsService service, WebhookRequest request) =>
                Results.Ok(await service.SaveWebhookAsync(await http.GetAccessScopeAsync(), request, http.RequestAborted)))
            .Audited("notifications.webhook-updated", "personal webhook").WithSummary("Set the personal webhook (only when an administrator allows personal webhooks).").Produces<MyNotificationsView>();
        mine.MapDelete("/webhook", async (HttpContext http, MyNotificationsService service) =>
                Results.Ok(await service.DeleteWebhookAsync(await http.GetAccessScopeAsync(), http.RequestAborted)))
            .Audited("notifications.webhook-deleted", "personal webhook").WithSummary("Remove the personal webhook.").Produces<MyNotificationsView>();
        mine.MapPost("/test", async (HttpContext http, MyNotificationsService service, TestRequest request) =>
                Results.Ok(await service.SendTestAsync(await http.GetAccessScopeAsync(), request.Channel ?? NotificationChannels.InApp, http.RequestAborted)))
            .Audited("notifications.test-sent", "own channel").WithSummary("Send a test message to the caller's own target on a channel.").Produces<NotificationTestResult>();
        return app;
    }
}
