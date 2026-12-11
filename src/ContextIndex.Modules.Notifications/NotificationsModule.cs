// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Modules.Notifications.Delivery;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.Modules.Notifications;

public static class NotificationsModule
{
    /// <summary>
    /// Registers the notification system. Hosts provide <see cref="INotificationsDb"/>, <see cref="INotificationSecretProtector"/> and
    /// <see cref="IInAppNotificationSink"/>; the web host replaces <see cref="INotificationTextLocalizer"/> with its resources.
    /// <paramref name="dispatcher"/> (web host) starts the background delivery; other hosts only queue (or, without it, drop) events.
    /// </summary>
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, NotificationOptions options, string? publicBaseUrl, bool dispatcher,
        string? instanceName = null)
    {
        services.TryAddSingleton(new NotificationInstance(string.IsNullOrWhiteSpace(instanceName) ? Environment.MachineName : instanceName.Trim()));
        services.TryAddSingleton(options);
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new NotificationBaseUrl(string.IsNullOrWhiteSpace(publicBaseUrl) ? null : publicBaseUrl.Trim().TrimEnd('/')));
        services.TryAddSingleton<INotificationTextLocalizer, EnglishNotificationTextLocalizer>();
        services.TryAddSingleton<NotificationSettingsStore>();
        services.TryAddSingleton<NotificationSignal>();
        services.TryAddSingleton<TelegramClient>();
        services.TryAddSingleton<EmailSender>();
        services.TryAddSingleton<WebhookSender>();
        services.TryAddSingleton<DeliveryExecutor>();
        services.TryAddSingleton<TelegramVerification>();
        services.TryAddSingleton<NotificationPublisher>();
        services.TryAddSingleton<NotificationDispatcher>();
        services.TryAddSingleton<PasswordResetMailer>();
        // The limit of reset e-mails per account (shared with the Identity module when the host has it).
        services.TryAddSingleton<Identity.AccountThrottles>();
        // Codes and sign-in links of the sign-in methods (replaces the Identity module's "not available").
        services.TryAddSingleton<SignInMailer>();
        services.Replace(ServiceDescriptor.Singleton<Identity.SignIn.ISignInMailer>(sp => sp.GetRequiredService<SignInMailer>()));
        // Password reset e-mails are sent by the web host (the sign-in page), also when notifications are switched off in the configuration.
        if (dispatcher) services.AddHostedService<PasswordResetMailWorker>();
        if (dispatcher && options.Enabled)
        {
            services.Replace(ServiceDescriptor.Singleton<INotificationPublisher>(sp => sp.GetRequiredService<NotificationPublisher>()));
            services.AddHostedService(sp => sp.GetRequiredService<NotificationDispatcher>());
        }
        else
        {
            services.TryAddSingleton<INotificationPublisher>(NullNotificationPublisher.Instance);
        }
        services.TryAddSingleton<IAiModelNotifications, AiModelNotifications>();
        services.TryAddScoped<WebhookManager>();
        services.TryAddScoped<NotificationTestSender>();
        services.TryAddScoped<NotificationAdminService>();
        services.TryAddScoped<MyNotificationsService>();
        return services;
    }
}
