// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Core.Notifications;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using MimeKit;

namespace ContextIndex.IntegrationTests.Notifications;

/// <summary>
/// The shared e-mail layout: the template mechanism encodes every value, the layout works without external resources (logo as an inline
/// CID image), in light and dark mode, right to left for Arabic, and every e-mail is multipart/alternative with a plain-text part.
/// </summary>
public sealed class EmailTemplateTests
{
    private static EmailContent Sample(string culture = "en", string? title = null, string? url = "https://ci.example.com/x?a=1&b=2") => new()
    {
        Culture = culture, Subject = "Subject", Title = title ?? "Disk space low", Eyebrow = "Warning · Resources", Paragraphs = ["First paragraph.", "Line 1\nLine 2"],
        Facts = [new("Host", "server-1")], ActionLabel = "Open in ContextIndex", ActionUrl = url, ActionFallback = "Copy this address:",
        Note = "A note.", Accent = EmailLayout.AccentWarning, SentBy = "Sent by ContextIndex on server-1", Reason = "Because of your settings.",
        SettingsLabel = "Notification settings", SettingsUrl = "https://ci.example.com/account/notifications",
    };

    [Fact]
    public void The_template_mechanism_encodes_values_inserts_only_its_own_fragments_and_rejects_unknown_placeholders()
    {
        var html = MailTemplate.Render("<p>{{a}}</p>{{{b}}}", new Dictionary<string, string?> { ["a"] = "<script>alert(1)</script> & \"x\"" },
            new Dictionary<string, SafeHtml> { ["b"] = SafeHtml.Text("<b>") });
        Assert.Equal("<p>&lt;script&gt;alert(1)&lt;/script&gt; &amp; &quot;x&quot;</p>&lt;b&gt;", html.Value);
        Assert.Throws<InvalidOperationException>(() => MailTemplate.Render("{{missing}}"));
        Assert.Throws<InvalidOperationException>(() => MailTemplate.Render("{{{missing}}}"));
    }

    [Fact]
    public void Every_value_in_the_layout_is_encoded_and_unsafe_links_are_dropped()
    {
        var html = EmailLayout.Html(Sample(title: "<img src=x onerror=alert(1)>", url: "javascript:alert(1)"));
        Assert.DoesNotContain("<img src=x", html, StringComparison.Ordinal);
        Assert.Contains("&lt;img src=x onerror=alert(1)&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("javascript:", html, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_layout_is_offline_responsive_dark_mode_ready_and_has_one_button()
    {
        var html = EmailLayout.Html(Sample());
        Assert.Contains("<meta name=\"color-scheme\" content=\"light dark\">", html, StringComparison.Ordinal);
        Assert.Contains("<meta name=\"supported-color-schemes\" content=\"light dark\">", html, StringComparison.Ordinal);
        Assert.Contains("@media (prefers-color-scheme: dark)", html, StringComparison.Ordinal);
        Assert.Contains("max-width:600px", html, StringComparison.Ordinal);
        // Fluid card: Gmail on a desktop shows the mail in a pane narrower than the window, where the max-width media query never applies;
        // a fixed 600 px card was cut off there (owner, 2026-11-29). Only the Outlook (mso) ghost table keeps a fixed width.
        Assert.Contains("class=\"ci-container\" style=\"width:100%;max-width:600px;\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("style=\"width:600px", html, StringComparison.Ordinal);
        Assert.Contains("@media only screen and (max-width: 620px)", html, StringComparison.Ordinal);
        Assert.Contains("src=\"cid:" + EmailLayout.LogoContentId + "\"", html, StringComparison.Ordinal);
        // No external resources: every src is the inline logo, no style sheets or fonts are loaded.
        Assert.All(Regex.Matches(html, "src=\"([^\"]+)\"").Select(m => m.Groups[1].Value), src => Assert.StartsWith("cid:", src, StringComparison.Ordinal));
        Assert.DoesNotContain("<link", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("@import", html, StringComparison.OrdinalIgnoreCase);
        Assert.Single(Regex.Matches(html, "class=\"ci-button-link\""));
        Assert.Contains("href=\"https://ci.example.com/x?a=1&amp;b=2\"", html, StringComparison.Ordinal);
        Assert.Contains("Line 1<br>Line 2", html, StringComparison.Ordinal);
        Assert.Contains("dir=\"ltr\"", html, StringComparison.Ordinal);
        Assert.Contains("background-color:" + EmailLayout.AccentWarning, html, StringComparison.Ordinal);
    }

    [Fact]
    public void Arabic_e_mails_run_right_to_left_and_are_aligned_right()
    {
        var html = EmailLayout.Html(Sample("ar", title: "مساحة القرص منخفضة"));
        Assert.Contains("<html lang=\"ar\" dir=\"rtl\"", html, StringComparison.Ordinal);
        Assert.Contains("text-align:right", html, StringComparison.Ordinal);
        Assert.DoesNotContain("text-align:left", html, StringComparison.Ordinal);
        // The brand row (logo + English name) stays left-to-right on the left also in right-to-left mails (owner, 2026-11-29).
        Assert.Contains("align=\"left\" dir=\"ltr\"", html, StringComparison.Ordinal);
        Assert.Contains("border=\"0\" dir=\"ltr\" align=\"left\"", html, StringComparison.Ordinal);
        Assert.Contains("مساحة القرص منخفضة", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_message_is_multipart_alternative_with_plain_text_and_the_logo_as_a_related_inline_image()
    {
        var body = EmailLayout.Body(Sample());
        var alternative = Assert.IsType<MultipartAlternative>(body);
        var text = Assert.IsType<TextPart>(alternative[0]);
        Assert.True(text.IsPlain);
        Assert.Contains("Open in ContextIndex: https://ci.example.com/x?a=1&b=2", text.Text, StringComparison.Ordinal);
        Assert.Contains("Because of your settings.", text.Text, StringComparison.Ordinal);
        var related = Assert.IsType<MultipartRelated>(alternative[1]);
        Assert.Contains(related, p => p is TextPart { IsHtml: true });
        var logo = Assert.Single(related.OfType<MimePart>(), p => p.ContentType.MimeType == "image/png");
        Assert.Equal(EmailLayout.LogoContentId, logo.ContentId);
        Assert.True(EmailLayout.Logo.Length > 1000);
    }

    [Fact]
    public void Notification_e_mails_use_the_layout_with_severity_type_and_footer()
    {
        var message = new NotificationMessage
        {
            EventType = NotificationEventTypes.DiskLow, TypeName = "Disk space low", Severity = NotificationSeverity.Critical, SeverityName = "Critical",
            Title = "Low disk space", Body = "Only 2% free.", Url = "https://ci.example.com/monitoring", Footer = "You receive this because of your settings.",
            SettingsUrl = "https://ci.example.com/account/notifications", SentBy = "Sent by ContextIndex on server-1", Culture = "en",
        };
        var mail = EmailSender.Build(new EmailChannelSettings { Host = "smtp.example.com", FromAddress = "ci@example.com" }, "admin@example.com", message);
        Assert.Equal("[Critical] Low disk space", mail.Subject);
        Assert.Equal("auto-generated", mail.Headers["Auto-Submitted"]);
        var html = System.Net.WebUtility.HtmlDecode(mail.HtmlBody);
        Assert.Contains("Critical · Disk space low", html, StringComparison.Ordinal);
        Assert.Contains(EmailLayout.AccentCritical, html, StringComparison.Ordinal);
        Assert.Contains("Sent by ContextIndex on server-1", html, StringComparison.Ordinal);
        Assert.Contains("You receive this because of your settings.", mail.TextBody, StringComparison.Ordinal);
    }
}
