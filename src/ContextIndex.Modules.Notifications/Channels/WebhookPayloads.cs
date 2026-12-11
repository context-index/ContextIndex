// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Core.Notifications;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>
/// Request bodies of the webhook formats (docs/NOTIFICATIONS.md#webhooks):
/// <list type="bullet">
/// <item><b>generic</b>: a small JSON document (<c>schema: contextindex.notification.v1</c>).</item>
/// <item><b>teams</b>: a message with one Adaptive Card attachment, as expected by the Microsoft Teams Workflows (Power Automate) trigger
///   "When a Teams webhook request is received" / "Post to a channel when a webhook request is received". The retired Office 365
///   connector "MessageCard" format is not produced.</item>
/// <item><b>slack</b>: Slack incoming webhooks (also Mattermost and Rocket.Chat): <c>text</c> plus Block Kit blocks.</item>
/// <item><b>discord</b>: Discord webhooks: one embed, mentions disabled.</item>
/// </list>
/// </summary>
public static class WebhookPayloads
{
    public const string Schema = "contextindex.notification.v1";

    private static readonly JsonSerializerOptions Compact = new() { WriteIndented = false, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Build(string format, NotificationMessage message) => format switch
    {
        WebhookFormats.Teams => Teams(message),
        WebhookFormats.Slack => Slack(message),
        WebhookFormats.Discord => Discord(message),
        _ => Generic(message),
    };

    public static string Generic(NotificationMessage m) => new JsonObject
    {
        ["schema"] = Schema,
        ["id"] = m.EventId.ToString("D"),
        ["deliveryId"] = m.DeliveryId,
        ["type"] = m.EventType,
        ["severity"] = m.Severity.ToId(),
        ["title"] = m.Title,
        ["body"] = m.Body,
        ["url"] = m.Url,
        ["occurredAt"] = m.OccurredAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
        ["language"] = m.Culture,
        ["source"] = "ContextIndex",
    }.ToJsonString(Compact);

    /// <summary>Adaptive Card 1.4 (Teams renders 1.5; 1.4 also works in older clients).</summary>
    public static string Teams(NotificationMessage m)
    {
        var body = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "TextBlock", ["text"] = AdaptiveText(m.Title), ["weight"] = "Bolder", ["size"] = "Medium", ["wrap"] = true,
                ["color"] = m.Severity switch { NotificationSeverity.Critical => "Attention", NotificationSeverity.Warning => "Warning", _ => "Default" },
            },
        };
        if (m.Body.Length > 0) body.Add(new JsonObject { ["type"] = "TextBlock", ["text"] = AdaptiveText(m.Body), ["wrap"] = true });
        body.Add(new JsonObject
        {
            ["type"] = "FactSet",
            ["facts"] = new JsonArray
            {
                new JsonObject { ["title"] = AdaptiveText(m.SeverityName), ["value"] = AdaptiveText(m.TypeName) },
                new JsonObject { ["title"] = "ContextIndex", ["value"] = m.OccurredAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) },
            },
        });
        var card = new JsonObject
        {
            ["$schema"] = "http://adaptivecards.io/schemas/adaptive-card.json",
            ["type"] = "AdaptiveCard",
            ["version"] = "1.4",
            ["body"] = body,
        };
        if (m.Url is not null)
            card["actions"] = new JsonArray { new JsonObject { ["type"] = "Action.OpenUrl", ["title"] = AdaptiveText(m.OpenLabel), ["url"] = m.Url } };
        return new JsonObject
        {
            ["type"] = "message",
            ["attachments"] = new JsonArray
            {
                new JsonObject { ["contentType"] = "application/vnd.microsoft.card.adaptive", ["contentUrl"] = null, ["content"] = card },
            },
        }.ToJsonString(Compact);
    }

    public static string Slack(NotificationMessage m)
    {
        var icon = m.Severity switch { NotificationSeverity.Critical => ":red_circle:", NotificationSeverity.Warning => ":warning:", _ => ":information_source:" };
        var blocks = new JsonArray
        {
            new JsonObject { ["type"] = "header", ["text"] = new JsonObject { ["type"] = "plain_text", ["text"] = Limit(m.Title, 150), ["emoji"] = false } },
        };
        if (m.Body.Length > 0)
            blocks.Add(new JsonObject { ["type"] = "section", ["text"] = new JsonObject { ["type"] = "mrkdwn", ["text"] = Limit(SlackEscape(m.Body), 2900) } });
        blocks.Add(new JsonObject
        {
            ["type"] = "context",
            ["elements"] = new JsonArray { new JsonObject { ["type"] = "mrkdwn", ["text"] = $"{icon} {SlackEscape(m.SeverityName)} · {SlackEscape(m.TypeName)} · ContextIndex" } },
        });
        if (m.Url is not null)
            blocks.Add(new JsonObject
            {
                ["type"] = "actions",
                ["elements"] = new JsonArray
                {
                    new JsonObject
                    {
                        ["type"] = "button", ["text"] = new JsonObject { ["type"] = "plain_text", ["text"] = Limit(m.OpenLabel, 75), ["emoji"] = false }, ["url"] = m.Url,
                    },
                },
            });
        return new JsonObject
        {
            // Fallback for notifications and clients without blocks (Mattermost renders "text").
            ["text"] = SlackEscape(m.Title) + (m.Body.Length > 0 ? "\n" + SlackEscape(m.Body) : "") + (m.Url is null ? "" : $"\n<{m.Url}|{SlackEscape(m.OpenLabel)}>"),
            ["blocks"] = blocks,
        }.ToJsonString(Compact);
    }

    public static string Discord(NotificationMessage m)
    {
        var embed = new JsonObject
        {
            ["title"] = Limit(DiscordEscape(m.Title), 256),
            ["description"] = Limit(DiscordEscape(m.Body), 4000),
            ["color"] = m.Severity switch { NotificationSeverity.Critical => 0xD93F3F, NotificationSeverity.Warning => 0xE5A50A, _ => 0x2E9E8F },
            ["timestamp"] = m.OccurredAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            ["footer"] = new JsonObject { ["text"] = Limit($"ContextIndex · {m.SeverityName} · {m.TypeName}", 2048) },
        };
        if (m.Url is not null) embed["url"] = m.Url;
        return new JsonObject
        {
            ["username"] = "ContextIndex",
            ["embeds"] = new JsonArray { embed },
            // Never ping anyone: titles may contain user-provided names.
            ["allowed_mentions"] = new JsonObject { ["parse"] = new JsonArray() },
        }.ToJsonString(Compact);
    }

    /// <summary>Slack mrkdwn control characters (&amp;, &lt;, &gt;) are entity-encoded, so names cannot form links or mentions.</summary>
    public static string SlackEscape(string text) =>
        text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);

    /// <summary>Escapes Discord markdown and neutralizes mentions (@everyone, @here).</summary>
    public static string DiscordEscape(string text)
    {
        var builder = new StringBuilder(text.Length + 8);
        foreach (var c in text)
        {
            if (c is '\\' or '*' or '_' or '~' or '`' or '|' or '>' or '#' or '[' or ']' or '(' or ')') builder.Append('\\');
            builder.Append(c);
            if (c == '@') builder.Append('​'); // zero-width space: "@everyone" no longer mentions
        }
        return builder.ToString();
    }

    /// <summary>
    /// Adaptive Card TextBlocks render a Markdown subset without a reliable escape character: links (<c>[text](url)</c>) are broken
    /// with a zero-width space so that names in a title can never become links; other markup only changes the emphasis.
    /// </summary>
    public static string AdaptiveText(string text) => text.Replace("](", "]​(", StringComparison.Ordinal);

    private static string Limit(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}

/// <summary>
/// HMAC-SHA256 signature of a webhook request: <c>X-ContextIndex-Signature: sha256=&lt;hex&gt;</c> over
/// <c>&lt;timestamp&gt;.&lt;body&gt;</c>, with the Unix timestamp in <c>X-ContextIndex-Timestamp</c> (receivers reject old
/// timestamps against replays).
/// </summary>
public static class WebhookSignature
{
    public const string SignatureHeader = "X-ContextIndex-Signature";
    public const string TimestampHeader = "X-ContextIndex-Timestamp";
    public const string EventHeader = "X-ContextIndex-Event";
    public const string DeliveryHeader = "X-ContextIndex-Delivery";

    public static string Sign(string key, long timestamp, string body)
    {
        var data = Encoding.UTF8.GetBytes(timestamp.ToString(CultureInfo.InvariantCulture) + "." + body);
        return "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(key), data));
    }

    /// <summary>Constant-time verification (what a receiver does; used by the tests).</summary>
    public static bool Verify(string key, long timestamp, string body, string? signature) =>
        signature is not null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(key, timestamp, body)), Encoding.ASCII.GetBytes(signature));

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "Host", "Content-Length", "Content-Type", "Transfer-Encoding", "Connection", "Upgrade", "Expect", "TE", "Trailer", "Keep-Alive",
        "Proxy-Authorization", "Proxy-Connection", "Cookie", SignatureHeader, TimestampHeader, EventHeader, DeliveryHeader, "User-Agent",
    };

    /// <summary>A custom secret header name: RFC 7230 token characters, at most 100, not a hop-by-hop, framing or ContextIndex header.</summary>
    public static bool IsValidHeaderName(string? name) =>
        !string.IsNullOrEmpty(name) && name.Length <= 100 && !Reserved.Contains(name)
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '^' or '`' or '|' or '~');
}
