// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Settings;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Notifications;

/// <summary>Persistence surface of the notification module (implemented by the shared database context).</summary>
public interface INotificationsDb
{
    DbSet<NotificationDelivery> NotificationDeliveries { get; }
    DbSet<NotificationWebhook> NotificationWebhooks { get; }
    DbSet<NotificationPreference> NotificationPreferences { get; }
    DbSet<NotificationUserSettings> NotificationUserSettings { get; }
    DbSet<SettingEntry> Settings { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    /// <summary>
    /// Inserts <paramref name="row"/> unless a row with its key exists, in one atomic statement (no race between requests that create the
    /// same row at the same time); true when this call inserted it. Runs at once and does not use the change tracker.
    /// </summary>
    Task<bool> InsertIfMissingAsync<TEntity>(TEntity row, CancellationToken cancellationToken = default) where TEntity : class;
}

/// <summary>States of a delivery (outbox row).</summary>
public static class DeliveryStatus
{
    /// <summary>Waiting for its first attempt (or deferred until the end of quiet hours).</summary>
    public const string Pending = "pending";
    /// <summary>Claimed by a dispatcher (lease in <see cref="NotificationDelivery.LockedUntil"/>).</summary>
    public const string Sending = "sending";
    /// <summary>An attempt failed with a temporary error; retried at <see cref="NotificationDelivery.NextAttemptAt"/>.</summary>
    public const string Retrying = "retrying";
    public const string Sent = "sent";
    /// <summary>Permanently failed (permanent error or all attempts used).</summary>
    public const string Failed = "failed";
    /// <summary>Not sent: duplicate within the deduplication window, rate limit, or the channel was not configured.</summary>
    public const string Suppressed = "suppressed";

    public static readonly IReadOnlyList<string> All = [Pending, Sending, Retrying, Sent, Failed, Suppressed];
    public static bool IsFinal(string status) => status is Sent or Failed or Suppressed;
}

/// <summary>
/// One message to one target on one channel: the durable outbox and the delivery log. Title and body are rendered in the
/// recipient's language when the event is published; they never contain secrets or project content. Errors are sanitized.
/// </summary>
public sealed class NotificationDelivery
{
    public long Id { get; set; }
    public Guid EventId { get; set; }
    public string EventType { get; set; } = "";
    public string Severity { get; set; } = "info";
    public string Channel { get; set; } = "";
    /// <summary>Recipient user (null for system webhooks).</summary>
    public string? UserId { get; set; }
    /// <summary>Webhook target (system or personal webhook).</summary>
    public Guid? WebhookId { get; set; }
    /// <summary>What the log shows as the target: e-mail address, Telegram chat id, webhook name and host (never a webhook URL).</summary>
    public string Target { get; set; } = "";
    public string Culture { get; set; } = "en";
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";
    /// <summary>Application-relative link.</summary>
    public string? Link { get; set; }
    public string? ProjectId { get; set; }
    public string DedupKey { get; set; } = "";
    public string Status { get; set; } = DeliveryStatus.Pending;
    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LockedUntil { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SentAt { get; set; }
}

/// <summary>Webhook payload formats.</summary>
public static class WebhookFormats
{
    public const string Generic = "generic";
    /// <summary>Microsoft Teams Workflows ("Post to a channel when a webhook request is received"): Adaptive Card message.</summary>
    public const string Teams = "teams";
    public const string Slack = "slack";
    public const string Discord = "discord";

    public static readonly IReadOnlyList<string> All = [Generic, Teams, Slack, Discord];
    public static bool IsValid(string? format) => format is Generic or Teams or Slack or Discord;
}

/// <summary>
/// A webhook target: a system webhook (configured by administrators, receives the selected event types) or a user's personal
/// webhook (<see cref="OwnerUserId"/>; receives the user's webhook subscriptions). The URL and both secrets are encrypted with
/// the installation's Data Protection key ring and never returned by the API: webhook URLs often embed a token.
/// </summary>
public sealed class NotificationWebhook
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Null for system webhooks.</summary>
    public string? OwnerUserId { get; set; }
    public string Name { get; set; } = "";
    public string ProtectedUrl { get; set; } = "";
    /// <summary>Scheme, host and port of the URL (shown instead of the URL).</summary>
    public string Display { get; set; } = "";
    public string Format { get; set; } = WebhookFormats.Generic;
    public string? SecretHeaderName { get; set; }
    public string? ProtectedSecretHeaderValue { get; set; }
    /// <summary>Key of the <c>X-ContextIndex-Signature</c> HMAC-SHA256 signature (optional).</summary>
    public string? ProtectedSigningKey { get; set; }
    /// <summary>System webhooks: event type ids as JSON array (empty array = all types).</summary>
    public string EventTypesJson { get; set; } = "[]";
    public string MinSeverity { get; set; } = "warning";
    /// <summary>Language of system webhook messages.</summary>
    public string Language { get; set; } = "en";
    public bool Enabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastSuccessAt { get; set; }
    public DateTimeOffset? LastFailureAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>A user's choice for one event type on one channel (absent = the administrator's default).</summary>
public sealed class NotificationPreference
{
    public string UserId { get; set; } = "";
    public string EventType { get; set; } = "";
    public string Channel { get; set; } = "";
    public bool Enabled { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Per-user notification targets and options.</summary>
public sealed class NotificationUserSettings
{
    public string UserId { get; set; } = "";
    /// <summary>UI language for messages (set from the language picker; null = English).</summary>
    public string? Language { get; set; }
    public string? TelegramChatId { get; set; }
    public DateTimeOffset? TelegramVerifiedAt { get; set; }
    /// <summary>"code" (the user sent the one-time code to the bot) or the administrator who entered the chat id.</summary>
    public string? TelegramVerifiedBy { get; set; }
    /// <summary>SHA-256 of the pending one-time code (hex).</summary>
    public string? TelegramCodeHash { get; set; }
    public DateTimeOffset? TelegramCodeExpiresAt { get; set; }
    /// <summary>Quiet hours as minutes after midnight in <see cref="TimeZoneId"/>; non-critical messages wait until they end.</summary>
    public int? QuietHoursStart { get; set; }
    public int? QuietHoursEnd { get; set; }
    public string? TimeZoneId { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
