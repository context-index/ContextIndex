// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Notifications;

/// <summary>An event type with its effective administrator policy (matrix row).</summary>
public sealed record NotificationTypeView(string Id, string Group, string TypicalSeverity, bool AdministratorsOnly, bool AdministratorsOnlyByDefault,
    bool Mandatory, IReadOnlyList<string> DefaultChannels, IReadOnlyList<string> CatalogDefaultChannels, string Scope)
{
    /// <summary>Plugin types (plugin API 1.6): the plugin, and the name and description in the request's language.</summary>
    public string? PluginId { get; init; }
    public string? PluginName { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }

    /// <summary>False for a plugin type whose plugin is not usable now: shown, but not delivered and not changeable until the plugin is usable again.</summary>
    public bool Available { get; init; } = true;

    /// <summary>Why it is not available (<see cref="PluginNotificationUnavailable"/>) and the English explanation.</summary>
    public string? Unavailable { get; init; }
    public string? UnavailableDetail { get; init; }
}

/// <summary>A webhook as the API shows it: never the URL (it often embeds a token) or a secret, only whether they are set.</summary>
public sealed record WebhookView
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    /// <summary>Scheme, host and port of the URL.</summary>
    public required string Display { get; init; }
    public required string Format { get; init; }
    public string? SecretHeaderName { get; init; }
    public bool HasSecretHeader { get; init; }
    public bool HasSigningKey { get; init; }
    public IReadOnlyList<string> EventTypes { get; init; } = [];
    public string MinSeverity { get; init; } = "warning";
    public string Language { get; init; } = "en";
    public bool Enabled { get; init; }
    public bool Personal { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? LastSuccessAt { get; init; }
    public DateTimeOffset? LastFailureAt { get; init; }
    public string? LastError { get; init; }
}

/// <summary>
/// Create or update a webhook. Secrets are write-only: null keeps the stored value on update, an empty string removes it;
/// <see cref="Url"/> null keeps the stored URL on update.
/// </summary>
public sealed record WebhookRequest
{
    public string? Name { get; init; }
    public string? Url { get; init; }
    public string Format { get; init; } = WebhookFormats.Generic;
    public string? SecretHeaderName { get; init; }
    public string? SecretHeaderValue { get; init; }
    public string? SigningKey { get; init; }
    /// <summary>System webhooks: event types (empty = all).</summary>
    public IReadOnlyList<string>? EventTypes { get; init; }
    public string MinSeverity { get; init; } = "warning";
    public string Language { get; init; } = "en";
    public bool Enabled { get; init; } = true;
}

/// <summary>The administrator view of the notification settings (secrets only as "is set").</summary>
public sealed record NotificationAdminView
{
    public required NotificationSettings Settings { get; init; }
    public bool HasSmtpPassword { get; init; }
    public bool HasTelegramToken { get; init; }
    /// <summary>The configured <c>ContextIndex:PublicBaseUrl</c> (used when the settings name none).</summary>
    public string? ConfiguredBaseUrl { get; init; }
    public IReadOnlyList<NotificationTypeView> Types { get; init; } = [];
    public IReadOnlyList<WebhookView> Webhooks { get; init; } = [];
    public int PendingDeliveries { get; init; }
    public int FailedDeliveries24h { get; init; }
}

/// <summary>Settings update. Secrets: null keeps the stored value, an empty string removes it.</summary>
public sealed record NotificationSettingsUpdate
{
    public required NotificationSettings Settings { get; init; }
    public string? SmtpPassword { get; init; }
    public string? TelegramBotToken { get; init; }
}

/// <summary>Result of a "Send test" button.</summary>
public sealed record NotificationTestResult(bool Success, string? Error, long? DeliveryId, string? Detail = null);

/// <summary>A delivery log entry (no secrets; webhook targets as name and host).</summary>
public sealed record DeliveryView
{
    public long Id { get; init; }
    public Guid EventId { get; init; }
    public required string EventType { get; init; }
    public required string Severity { get; init; }
    public required string Channel { get; init; }
    public string? UserId { get; init; }
    public string? UserName { get; init; }
    public required string Target { get; init; }
    public required string Title { get; init; }
    public required string Status { get; init; }
    public int Attempts { get; init; }
    public string? LastError { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public DateTimeOffset? SentAt { get; init; }
    public DateTimeOffset NextAttemptAt { get; init; }
    public string Culture { get; init; } = "en";
}

public sealed record DeliveryQuery
{
    public string? Status { get; init; }
    public string? Channel { get; init; }
    public string? EventType { get; init; }
    public string? UserId { get; init; }
    public int Limit { get; init; } = 100;
    /// <summary>Paging: entries with a smaller id.</summary>
    public long? BeforeId { get; init; }
}

public sealed record DeliveryPage(IReadOnlyList<DeliveryView> Items, long? NextBeforeId, IReadOnlyDictionary<string, int> StatusCounts);

/// <summary>A cell of the user's subscription matrix.</summary>
public sealed record SubscriptionCell(string Channel, bool Subscribed, bool Default, string? Lock);

public sealed record SubscriptionRow(string Type, string Group, string TypicalSeverity, string Scope, IReadOnlyList<SubscriptionCell> Cells)
{
    /// <summary>Plugin types (plugin API 1.6): the plugin, and the name and description in the request's language.</summary>
    public string? PluginId { get; init; }
    public string? PluginName { get; init; }
    public string? Name { get; init; }
    public string? Description { get; init; }

    /// <summary>False for a plugin type whose plugin is not usable now: the stored choices are kept and shown, nothing is delivered, nothing can be switched on.</summary>
    public bool Available { get; init; } = true;

    /// <summary>Why it is not available (<see cref="PluginNotificationUnavailable"/>) and the English explanation.</summary>
    public string? Unavailable { get; init; }
    public string? UnavailableDetail { get; init; }
}

/// <summary>A channel as the user sees it.</summary>
public sealed record MyChannelView(string Channel, bool Allowed, bool Configured, bool HasTarget, string MinSeverity);

public sealed record MyTelegramView(bool Available, string? BotUsername, bool Connected, string? ChatId, DateTimeOffset? VerifiedAt, string? VerifiedBy,
    DateTimeOffset? CodeExpiresAt);

/// <summary>The signed-in user's notification settings.</summary>
public sealed record MyNotificationsView
{
    public required string UserId { get; init; }
    public string? Email { get; init; }
    public bool IsAdministrator { get; init; }
    public required MyTelegramView Telegram { get; init; }
    public bool PersonalWebhooksAllowed { get; init; }
    public WebhookView? Webhook { get; init; }
    public int? QuietHoursStart { get; init; }
    public int? QuietHoursEnd { get; init; }
    public string? TimeZoneId { get; init; }
    public string? Language { get; init; }
    public IReadOnlyList<MyChannelView> Channels { get; init; } = [];
    public IReadOnlyList<SubscriptionRow> Types { get; init; } = [];
}

public sealed record PreferenceChange(string Type, string Channel, bool Enabled);

public sealed record MySettingsUpdate
{
    public int? QuietHoursStart { get; init; }
    public int? QuietHoursEnd { get; init; }
    public string? TimeZoneId { get; init; }
    public string? Language { get; init; }
}

public sealed record AdminTelegramRequest(string? ChatId);
public sealed record TestRequest(string? Channel = null, string? To = null);

/// <summary>A user's connected Telegram chat (administrator view).</summary>
public sealed record TelegramRecipientView(string UserId, string UserName, string ChatId, DateTimeOffset? VerifiedAt, string? VerifiedBy);
