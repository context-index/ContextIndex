// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Notifications;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>A rendered message as the channels send it (already localized; never contains secrets or project content).</summary>
public sealed record NotificationMessage
{
    public required string EventType { get; init; }
    /// <summary>Localized name of the event type.</summary>
    public required string TypeName { get; init; }
    public required NotificationSeverity Severity { get; init; }
    /// <summary>Localized severity.</summary>
    public required string SeverityName { get; init; }
    public required string Title { get; init; }
    public string Body { get; init; } = "";
    /// <summary>Absolute link into the application (null when no public address is known).</summary>
    public string? Url { get; init; }
    public string OpenLabel { get; init; } = "Open in ContextIndex";
    /// <summary>Why the recipient gets the message (e-mail footer).</summary>
    public string? Footer { get; init; }
    /// <summary>Link to the recipient's notification settings (e-mail footer).</summary>
    public string? SettingsUrl { get; init; }
    public string SettingsLabel { get; init; } = "Notification settings";
    /// <summary>"If the button does not work, copy this address into your browser:" (e-mail).</summary>
    public string LinkFallback { get; init; } = "If the button does not work, copy this address into your browser:";
    /// <summary>"Sent by ContextIndex on …" with the instance name (e-mail footer).</summary>
    public string? SentBy { get; init; }
    public DateTimeOffset OccurredAt { get; init; } = DateTimeOffset.UtcNow;
    public Guid EventId { get; init; }
    public long DeliveryId { get; init; }
    public string Culture { get; init; } = "en";
}

/// <summary>Result of one delivery attempt. Errors are sanitized (no secrets, no URLs with tokens) and short.</summary>
public sealed record DeliveryResult(bool Success, bool Permanent, string? Error, TimeSpan? RetryAfter = null)
{
    public static readonly DeliveryResult Ok = new(true, false, null);
    public static DeliveryResult Transient(string error, TimeSpan? retryAfter = null) => new(false, false, error, retryAfter);
    public static DeliveryResult Fatal(string error) => new(false, true, error);
}

/// <summary>Sanitizes error texts before they are stored in the delivery log.</summary>
public static class DeliveryErrors
{
    /// <summary>Removes every given secret, query strings of URLs and line breaks; at most 300 characters.</summary>
    public static string Sanitize(string? message, params string?[] secrets)
    {
        var text = (message ?? "").ReplaceLineEndings(" ").Trim();
        foreach (var secret in secrets)
            if (!string.IsNullOrEmpty(secret) && secret.Length >= 4) text = text.Replace(secret, "***", StringComparison.Ordinal);
        // URLs can carry tokens (Teams workflow signatures, Slack/Discord webhook tokens, bot tokens): keep only scheme and host.
        text = System.Text.RegularExpressions.Regex.Replace(text, @"(https?://[^/\s""']+)[^\s""']*", "$1/…", System.Text.RegularExpressions.RegexOptions.None,
            TimeSpan.FromMilliseconds(200));
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\bbot\d{3,}:[A-Za-z0-9_-]{20,}", "bot***", System.Text.RegularExpressions.RegexOptions.None,
            TimeSpan.FromMilliseconds(200));
        return text.Length <= 300 ? text : text[..299] + "…";
    }
}
