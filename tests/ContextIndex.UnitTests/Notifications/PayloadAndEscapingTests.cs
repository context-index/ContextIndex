// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.Notifications;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;

namespace ContextIndex.UnitTests.Notifications;

/// <summary>Webhook payloads (generic, Teams Adaptive Card, Slack, Discord), the HMAC signature and Telegram MarkdownV2 escaping.</summary>
public sealed class PayloadAndEscapingTests
{
    private static NotificationMessage Message(string title = "Indexing of shop failed", string body = "The last indexing run failed.",
        NotificationSeverity severity = NotificationSeverity.Critical, string? url = "https://ci.example.com/indexing?project=shop") => new()
    {
        EventType = "indexing.failed", TypeName = "Indexing failed", Severity = severity, SeverityName = "Critical", Title = title, Body = body, Url = url,
        OpenLabel = "Open in ContextIndex", OccurredAt = new DateTimeOffset(2026, 11, 21, 10, 30, 0, TimeSpan.Zero),
        EventId = Guid.Parse("11111111-2222-3333-4444-555555555555"), DeliveryId = 42, Culture = "en",
    };

    [Fact]
    public void Generic_payload_has_the_documented_fields()
    {
        using var json = JsonDocument.Parse(WebhookPayloads.Build(WebhookFormats.Generic, Message()));
        var root = json.RootElement;
        Assert.Equal(WebhookPayloads.Schema, root.GetProperty("schema").GetString());
        Assert.Equal("11111111-2222-3333-4444-555555555555", root.GetProperty("id").GetString());
        Assert.Equal(42, root.GetProperty("deliveryId").GetInt64());
        Assert.Equal("indexing.failed", root.GetProperty("type").GetString());
        Assert.Equal("critical", root.GetProperty("severity").GetString());
        Assert.Equal("Indexing of shop failed", root.GetProperty("title").GetString());
        Assert.Equal("https://ci.example.com/indexing?project=shop", root.GetProperty("url").GetString());
        Assert.Equal("2026-11-21T10:30:00.0000000+00:00", root.GetProperty("occurredAt").GetString());
        Assert.Equal("ContextIndex", root.GetProperty("source").GetString());
    }

    [Fact]
    public void Teams_payload_is_a_message_with_one_adaptive_card()
    {
        using var json = JsonDocument.Parse(WebhookPayloads.Build(WebhookFormats.Teams, Message(title: "Project [x](https://evil) failed")));
        var root = json.RootElement;
        Assert.Equal("message", root.GetProperty("type").GetString());
        var attachment = Assert.Single(root.GetProperty("attachments").EnumerateArray());
        Assert.Equal("application/vnd.microsoft.card.adaptive", attachment.GetProperty("contentType").GetString());
        var card = attachment.GetProperty("content");
        Assert.Equal("AdaptiveCard", card.GetProperty("type").GetString());
        Assert.Equal("1.4", card.GetProperty("version").GetString());
        var body = card.GetProperty("body").EnumerateArray().ToList();
        Assert.Equal("TextBlock", body[0].GetProperty("type").GetString());
        Assert.Equal("Attention", body[0].GetProperty("color").GetString());
        // Names in titles never become links.
        Assert.DoesNotContain("](", body[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal("FactSet", body[^1].GetProperty("type").GetString());
        var action = Assert.Single(card.GetProperty("actions").EnumerateArray());
        Assert.Equal("Action.OpenUrl", action.GetProperty("type").GetString());
        Assert.Equal("https://ci.example.com/indexing?project=shop", action.GetProperty("url").GetString());
        // No retired O365 connector MessageCard fields.
        Assert.False(root.TryGetProperty("@type", out _));
        Assert.False(root.TryGetProperty("themeColor", out _));
    }

    [Fact]
    public void Teams_payload_without_link_has_no_actions_and_warning_color()
    {
        using var json = JsonDocument.Parse(WebhookPayloads.Build(WebhookFormats.Teams, Message(url: null, severity: NotificationSeverity.Warning)));
        var card = json.RootElement.GetProperty("attachments")[0].GetProperty("content");
        Assert.False(card.TryGetProperty("actions", out _));
        Assert.Equal("Warning", card.GetProperty("body")[0].GetProperty("color").GetString());
    }

    [Fact]
    public void Slack_payload_escapes_control_characters_and_has_blocks()
    {
        using var json = JsonDocument.Parse(WebhookPayloads.Build(WebhookFormats.Slack, Message(title: "<!channel> & co", body: "a <https://x|y> b")));
        var root = json.RootElement;
        var text = root.GetProperty("text").GetString()!;
        Assert.StartsWith("&lt;!channel&gt; &amp; co", text, StringComparison.Ordinal);
        Assert.Contains("<https://ci.example.com/indexing?project=shop|Open in ContextIndex>", text, StringComparison.Ordinal);
        var blocks = root.GetProperty("blocks").EnumerateArray().ToList();
        Assert.Equal("header", blocks[0].GetProperty("type").GetString());
        Assert.Equal("plain_text", blocks[0].GetProperty("text").GetProperty("type").GetString());
        Assert.Equal("a &lt;https://x|y&gt; b", blocks[1].GetProperty("text").GetProperty("text").GetString());
        Assert.Equal("actions", blocks[^1].GetProperty("type").GetString());
        Assert.Equal("https://ci.example.com/indexing?project=shop", blocks[^1].GetProperty("elements")[0].GetProperty("url").GetString());
    }

    [Fact]
    public void Discord_payload_has_one_embed_and_never_mentions()
    {
        using var json = JsonDocument.Parse(WebhookPayloads.Build(WebhookFormats.Discord, Message(title: "@everyone *bold*")));
        var root = json.RootElement;
        Assert.Empty(root.GetProperty("allowed_mentions").GetProperty("parse").EnumerateArray());
        var embed = Assert.Single(root.GetProperty("embeds").EnumerateArray());
        var title = embed.GetProperty("title").GetString()!;
        Assert.DoesNotContain("@everyone", title, StringComparison.Ordinal);
        Assert.Contains("\\*bold\\*", title, StringComparison.Ordinal);
        Assert.Equal(0xD93F3F, embed.GetProperty("color").GetInt32());
        Assert.Equal("https://ci.example.com/indexing?project=shop", embed.GetProperty("url").GetString());
    }

    [Fact]
    public void Hmac_signature_matches_a_known_vector_and_verifies()
    {
        // HMAC-SHA256(key "secret", "1700000000.{}") computed independently.
        var signature = WebhookSignature.Sign("secret", 1_700_000_000, "{}");
        Assert.Equal("sha256=" + Convert.ToHexStringLower(System.Security.Cryptography.HMACSHA256.HashData("secret"u8, "1700000000.{}"u8)), signature);
        Assert.True(WebhookSignature.Verify("secret", 1_700_000_000, "{}", signature));
        Assert.False(WebhookSignature.Verify("other", 1_700_000_000, "{}", signature));
        Assert.False(WebhookSignature.Verify("secret", 1_700_000_001, "{}", signature));
        Assert.False(WebhookSignature.Verify("secret", 1_700_000_000, "{ }", signature));
        Assert.False(WebhookSignature.Verify("secret", 1_700_000_000, "{}", null));
    }

    [Theory]
    [InlineData("X-Webhook-Token", true)]
    [InlineData("Authorization", true)]
    [InlineData("Host", false)]
    [InlineData("Content-Length", false)]
    [InlineData("X-ContextIndex-Signature", false)]
    [InlineData("Bad Header", false)]
    [InlineData("X-Line\nBreak", false)]
    [InlineData("", false)]
    public void Secret_header_names_are_validated(string name, bool valid) => Assert.Equal(valid, WebhookSignature.IsValidHeaderName(name));

    [Fact]
    public void Telegram_escape_prefixes_every_markdown_v2_special_character()
    {
        Assert.Equal(@"a\_b\*c\[d\]e\(f\)g\~h\`i\>j\#k\+l\-m\=n\|o\{p\}q\.r\!s\\t", TelegramText.Escape(@"a_b*c[d]e(f)g~h`i>j#k+l-m=n|o{p}q.r!s\t"));
        Assert.Equal("plain text 123", TelegramText.Escape("plain text 123"));
        Assert.Equal("Größe äöü", TelegramText.Escape("Größe äöü"));
    }

    [Fact]
    public void Telegram_link_urls_escape_only_parenthesis_and_backslash()
    {
        Assert.Equal(@"https://x.test/a_b?c=(1\)\\", TelegramText.EscapeUrl(@"https://x.test/a_b?c=(1)\"));
    }

    [Fact]
    public void Telegram_message_has_bold_title_body_and_link()
    {
        var text = TelegramText.Format(Message(title: "Disk 1.0 full!", body: "Only 5% free."));
        Assert.Contains(@"*Disk 1\.0 full\!*", text, StringComparison.Ordinal);
        Assert.Contains(@"Only 5% free\.", text, StringComparison.Ordinal);
        Assert.Contains(@"[Open in ContextIndex](https://ci.example.com/indexing?project=shop)", text, StringComparison.Ordinal);
        Assert.True(text.Length <= 4096);
        Assert.True(TelegramText.Format(Message(body: new string('x', 10_000))).Length <= 4096);
    }

    [Theory]
    [InlineData("123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw", true)]
    [InlineData("123456789:short", false)]
    [InlineData("bot123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw", false)]
    [InlineData("123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw\n", false)]
    public void Bot_tokens_are_recognized(string token, bool valid) => Assert.Equal(valid, TelegramText.IsBotToken(token));

    [Theory]
    [InlineData("123456789", true)]
    [InlineData("-1001234567890", true)]
    [InlineData("@contextindex_alerts", true)]
    [InlineData("12ab", false)]
    [InlineData("@ab", false)]
    [InlineData("", false)]
    public void Chat_ids_are_validated(string chatId, bool valid) => Assert.Equal(valid, TelegramText.IsChatId(chatId));

    [Fact]
    public void Delivery_errors_never_keep_secrets_or_url_tokens()
    {
        var error = DeliveryErrors.Sanitize("POST https://hooks.slack.com/services/T000/B000/XXXXSECRET failed with token s3cr3t-value\nand bot123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw",
            "s3cr3t-value");
        Assert.DoesNotContain("XXXXSECRET", error, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cr3t-value", error, StringComparison.Ordinal);
        Assert.DoesNotContain("AAHdqTcv", error, StringComparison.Ordinal);
        Assert.Contains("https://hooks.slack.com/…", error, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', error);
        Assert.True(DeliveryErrors.Sanitize(new string('x', 1000)).Length <= 300);
    }
}
