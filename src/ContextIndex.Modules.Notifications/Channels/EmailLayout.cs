// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using MimeKit;
using MimeKit.Utils;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>HTML that the template mechanism produced itself (from templates and HTML-encoded values); the only HTML it inserts unencoded.</summary>
public readonly struct SafeHtml
{
    internal SafeHtml(string value) => Value = value;

    public string Value { get; }

    public static SafeHtml Empty => new("");

    /// <summary>Text, HTML-encoded.</summary>
    public static SafeHtml Text(string? text) => new(WebUtility.HtmlEncode(text ?? ""));

    public static SafeHtml Join(IEnumerable<SafeHtml> parts) => new(string.Concat(parts.Select(p => p.Value)));

    public override string ToString() => Value;
}

/// <summary>
/// A small template mechanism for e-mails: <c>{{name}}</c> inserts a value HTML-encoded, <c>{{{name}}}</c> inserts a <see cref="SafeHtml"/>
/// fragment (built by this mechanism from encoded values). A placeholder without a value is an error, so a template and its data cannot
/// drift apart unnoticed. There are no expressions, loops or includes.
/// </summary>
public static class MailTemplate
{
    private static readonly Regex Placeholder = new(@"\{\{(\{?)([A-Za-z][A-Za-z0-9]*)\}?\}\}", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    public static SafeHtml Render(string template, IReadOnlyDictionary<string, string?>? values = null, IReadOnlyDictionary<string, SafeHtml>? fragments = null) =>
        new(Placeholder.Replace(template, match =>
        {
            var name = match.Groups[2].Value;
            if (match.Groups[1].Value.Length > 0)
                return fragments is not null && fragments.TryGetValue(name, out var fragment)
                    ? fragment.Value
                    : throw new InvalidOperationException($"The e-mail template has no fragment '{name}'.");
            return values is not null && values.TryGetValue(name, out var value)
                ? WebUtility.HtmlEncode(value ?? "")
                : throw new InvalidOperationException($"The e-mail template has no value '{name}'.");
        }));
}

/// <summary>The content of one e-mail; every text is already localized. <see cref="EmailLayout"/> renders it.</summary>
public sealed record EmailContent
{
    public required string Culture { get; init; }
    public required string Subject { get; init; }
    public required string Title { get; init; }
    /// <summary>Small line above the title (e.g. "Warning · Disk space low").</summary>
    public string? Eyebrow { get; init; }
    /// <summary>Preview text of mail clients (hidden in the message).</summary>
    public string? Preheader { get; init; }
    public IReadOnlyList<string> Paragraphs { get; init; } = [];
    public IReadOnlyList<KeyValuePair<string, string>> Facts { get; init; } = [];
    public string? ActionLabel { get; init; }
    public string? ActionUrl { get; init; }
    /// <summary>"If the button does not work, copy this address:" (shown with the address under the button).</summary>
    public string? ActionFallback { get; init; }
    /// <summary>Small text after the action (e.g. "If you did not ask for this, ignore this e-mail").</summary>
    public string? Note { get; init; }
    /// <summary>Accent colour (top line and button): <see cref="EmailLayout.AccentInfo"/>, <see cref="EmailLayout.AccentWarning"/> or <see cref="EmailLayout.AccentCritical"/>.</summary>
    public string Accent { get; init; } = EmailLayout.AccentInfo;
    /// <summary>"Sent by ContextIndex on host" (footer).</summary>
    public string? SentBy { get; init; }
    /// <summary>Why the recipient gets this e-mail (footer).</summary>
    public string? Reason { get; init; }
    public string? SettingsLabel { get; init; }
    public string? SettingsUrl { get; init; }
}

/// <summary>
/// The one layout of every e-mail ContextIndex sends (notifications, test messages, password reset): table layout with inline styles for
/// Outlook, Gmail and Apple Mail, at most 600 px wide and full width on phones, light and dark colour schemes, right-to-left for Arabic,
/// the logo as an inline (CID) image so nothing is loaded from outside, and a plain-text alternative (multipart/alternative).
/// </summary>
public static class EmailLayout
{
    public const string AccentInfo = "#0e8f7e";
    public const string AccentWarning = "#b26a00";
    public const string AccentCritical = "#c62828";
    public const string LogoContentId = "logo@contextindex";
    public const string Brand = "ContextIndex";

    private const string Font = "font-family:'Segoe UI',Roboto,Helvetica,Arial,sans-serif;";

    private static readonly Lazy<string> Layout = new(() => Resource("layout.html"));
    private static readonly Lazy<byte[]> LogoBytes = new(() =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(typeof(EmailLayout).Namespace + ".Templates.logo.png")
                           ?? throw new InvalidOperationException("The e-mail logo resource is missing.");
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    });

    /// <summary>The logo (PNG, 128 px) embedded in every HTML e-mail (the branding plugin's when one is selected).</summary>
    public static byte[] Logo => CurrentBrand()?.LogoPng ?? LogoBytes.Value;

    /// <summary>
    /// The e-mail branding of the <c>branding</c> extension point (set by the host; null or a null result: the ContextIndex brand). Values are
    /// validated by the host (PNG logo, #rrggbb accent, plain-text name).
    /// </summary>
    public static Func<EmailBrandOverride?>? Branding { get; set; }

    /// <summary>The brand name in the e-mail header and alt texts.</summary>
    public static string BrandName => CurrentBrand()?.Name ?? Brand;

    private static EmailBrandOverride? CurrentBrand()
    {
        try { return Branding?.Invoke(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    public static bool IsRightToLeft(string culture) => culture.StartsWith("ar", StringComparison.OrdinalIgnoreCase);

    /// <summary>The HTML part. <paramref name="logoSource"/> is <c>cid:…</c> in a sent message (a data URI in previews).</summary>
    public static string Html(EmailContent content, string logoSource = "cid:" + LogoContentId)
    {
        var rtl = IsRightToLeft(content.Culture);
        var align = rtl ? "right" : "left";
        var values = new Dictionary<string, string?>
        {
            ["lang"] = content.Culture, ["dir"] = rtl ? "rtl" : "ltr", ["align"] = align, ["start"] = rtl ? "right" : "left",
            ["subject"] = content.Subject, ["preheader"] = content.Preheader ?? content.Paragraphs.FirstOrDefault() ?? content.Title, ["brand"] = BrandName,
            ["logoSrc"] = logoSource, ["title"] = content.Title, ["accent"] = SafeColor(Accent(content)),
        };
        var fragments = new Dictionary<string, SafeHtml>
        {
            ["eyebrow"] = string.IsNullOrEmpty(content.Eyebrow) ? SafeHtml.Empty : MailTemplate.Render(
                "<p class=\"ci-muted\" style=\"margin:0 0 8px 0;" + Font + "font-size:12px;line-height:1.4;font-weight:600;letter-spacing:0.4px;text-transform:uppercase;color:{{accent}};\">{{text}}</p>",
                new Dictionary<string, string?> { ["text"] = content.Eyebrow, ["accent"] = SafeColor(Accent(content)) }),
            ["body"] = SafeHtml.Join(content.Paragraphs.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => MailTemplate.Render(
                "<p class=\"ci-text\" style=\"margin:0 0 16px 0;" + Font + "font-size:15px;line-height:1.6;color:#1b2330;\">{{{text}}}</p>",
                fragments: new Dictionary<string, SafeHtml> { ["text"] = Lines(p) }))),
            ["facts"] = Facts(content, align),
            ["action"] = Action(content, rtl),
            ["note"] = string.IsNullOrEmpty(content.Note) ? SafeHtml.Empty : MailTemplate.Render(
                "<p class=\"ci-muted\" style=\"margin:0 0 16px 0;" + Font + "font-size:13px;line-height:1.6;color:#5b6675;\">{{{text}}}</p>",
                fragments: new Dictionary<string, SafeHtml> { ["text"] = Lines(content.Note) }),
            ["footer"] = Footer(content),
        };
        return MailTemplate.Render(Layout.Value, values, fragments).Value;
    }

    /// <summary>The accent of the content: the branding's accent replaces the informational one.</summary>
    private static string Accent(EmailContent content) =>
        content.Accent == AccentInfo && CurrentBrand()?.AccentColor is { Length: 7 } accent ? accent : content.Accent;

    /// <summary>The plain-text part (the same content without markup).</summary>
    public static string Text(EmailContent content)
    {
        var text = new StringBuilder();
        if (!string.IsNullOrEmpty(content.Eyebrow)) text.AppendLine(content.Eyebrow);
        text.AppendLine(content.Title).AppendLine(new string('=', Math.Min(60, Math.Max(3, content.Title.Length)))).AppendLine();
        foreach (var paragraph in content.Paragraphs.Where(p => !string.IsNullOrWhiteSpace(p))) text.AppendLine(paragraph).AppendLine();
        foreach (var (label, value) in content.Facts) text.Append(label).Append(": ").AppendLine(value);
        if (content.Facts.Count > 0) text.AppendLine();
        if (content.ActionUrl is not null) text.Append(content.ActionLabel ?? "Open").Append(": ").AppendLine(content.ActionUrl).AppendLine();
        if (!string.IsNullOrEmpty(content.Note)) text.AppendLine(content.Note).AppendLine();
        text.AppendLine("--");
        if (!string.IsNullOrEmpty(content.SentBy)) text.AppendLine(content.SentBy);
        if (!string.IsNullOrEmpty(content.Reason)) text.AppendLine(content.Reason);
        if (content.SettingsUrl is not null) text.Append(content.SettingsLabel ?? "Settings").Append(": ").AppendLine(content.SettingsUrl);
        return text.ToString();
    }

    /// <summary>The message body: multipart/alternative of the plain text and the HTML (with the logo as a related inline image).</summary>
    public static MimeEntity Body(EmailContent content)
    {
        var builder = new BodyBuilder { TextBody = Text(content), HtmlBody = Html(content) };
        var logo = builder.LinkedResources.Add("contextindex.png", Logo, new ContentType("image", "png"));
        logo.ContentId = LogoContentId;
        logo.ContentDisposition = new ContentDisposition(ContentDisposition.Inline) { FileName = "contextindex.png" };
        return builder.ToMessageBody();
    }

    /// <summary>The HTML with the logo as a data URI (previews and screenshots; sent e-mails use the inline CID image).</summary>
    public static string PreviewHtml(EmailContent content) => Html(content, "data:image/png;base64," + Convert.ToBase64String(Logo));

    private static SafeHtml Lines(string text) =>
        new(string.Join("<br>", text.ReplaceLineEndings("\n").Split('\n').Select(WebUtility.HtmlEncode)));

    private static SafeHtml Facts(EmailContent content, string align)
    {
        if (content.Facts.Count == 0) return SafeHtml.Empty;
        var rows = SafeHtml.Join(content.Facts.Select(f => MailTemplate.Render(
            "<tr><td class=\"ci-muted\" style=\"padding:6px 12px;" + Font + "font-size:13px;line-height:1.5;color:#5b6675;white-space:nowrap;vertical-align:top;text-align:{{align}};\">{{label}}</td>" +
            "<td class=\"ci-text\" style=\"padding:6px 12px;" + Font + "font-size:13px;line-height:1.5;color:#1b2330;font-weight:600;text-align:{{align}};word-break:break-word;\">{{value}}</td></tr>",
            new Dictionary<string, string?> { ["label"] = f.Key, ["value"] = f.Value, ["align"] = align })));
        return MailTemplate.Render(
            "<table role=\"presentation\" width=\"100%\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\" class=\"ci-facts\" style=\"margin:0 0 20px 0;background-color:#f6f8fa;border:1px solid #e1e6ec;border-radius:8px;\">{{{rows}}}</table>",
            fragments: new Dictionary<string, SafeHtml> { ["rows"] = rows });
    }

    private static SafeHtml Action(EmailContent content, bool rtl)
    {
        if (string.IsNullOrEmpty(content.ActionUrl) || !IsHttpUrl(content.ActionUrl)) return SafeHtml.Empty;
        var button = MailTemplate.Render(
            "<table role=\"presentation\" cellspacing=\"0\" cellpadding=\"0\" border=\"0\" class=\"ci-button-table\" style=\"margin:4px 0 20px 0;\" align=\"{{align}}\"><tr>" +
            "<td align=\"center\" bgcolor=\"{{accent}}\" style=\"border-radius:8px;background-color:{{accent}};\">" +
            "<a href=\"{{url}}\" class=\"ci-button-link\" target=\"_blank\" rel=\"noopener\" style=\"display:inline-block;padding:13px 26px;" + Font +
            "font-size:15px;font-weight:600;line-height:1.2;color:#ffffff;text-decoration:none;border-radius:8px;\">{{label}}</a></td></tr></table>" +
            "<div style=\"clear:both;line-height:0;font-size:0;\">&nbsp;</div>",
            new Dictionary<string, string?> { ["url"] = content.ActionUrl, ["label"] = content.ActionLabel ?? content.ActionUrl, ["accent"] = SafeColor(Accent(content)),
                ["align"] = rtl ? "right" : "left" });
        var fallback = string.IsNullOrEmpty(content.ActionFallback) ? SafeHtml.Empty : MailTemplate.Render(
            "<p class=\"ci-muted\" style=\"margin:0 0 16px 0;" + Font + "font-size:12px;line-height:1.5;color:#5b6675;\">{{text}}<br>" +
            "<a href=\"{{url}}\" class=\"ci-link\" style=\"color:#0b7a6b;word-break:break-all;\" dir=\"ltr\">{{url}}</a></p>",
            new Dictionary<string, string?> { ["text"] = content.ActionFallback, ["url"] = content.ActionUrl });
        return SafeHtml.Join([button, fallback]);
    }

    private static SafeHtml Footer(EmailContent content)
    {
        var parts = new List<SafeHtml>();
        if (!string.IsNullOrEmpty(content.SentBy))
            parts.Add(MailTemplate.Render("<p style=\"margin:0 0 6px 0;\">{{text}}</p>", new Dictionary<string, string?> { ["text"] = content.SentBy }));
        if (!string.IsNullOrEmpty(content.Reason))
            parts.Add(MailTemplate.Render("<p style=\"margin:0 0 6px 0;\">{{text}}</p>", new Dictionary<string, string?> { ["text"] = content.Reason }));
        if (!string.IsNullOrEmpty(content.SettingsUrl) && IsHttpUrl(content.SettingsUrl))
            parts.Add(MailTemplate.Render("<p style=\"margin:0;\"><a href=\"{{url}}\" class=\"ci-link\" style=\"color:#0b7a6b;\">{{label}}</a></p>",
                new Dictionary<string, string?> { ["url"] = content.SettingsUrl, ["label"] = content.SettingsLabel ?? content.SettingsUrl }));
        return SafeHtml.Join(parts);
    }

    /// <summary>Links are http(s) only (no javascript:, data: or mailto: from data).</summary>
    private static bool IsHttpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";

    private static string SafeColor(string color) => Regex.IsMatch(color, "^#[0-9a-fA-F]{6}$", RegexOptions.None, TimeSpan.FromMilliseconds(100)) ? color : AccentInfo;

    private static string Resource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(typeof(EmailLayout).Namespace + ".Templates." + name)
                           ?? throw new InvalidOperationException($"The e-mail template '{name}' is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>A new Message-Id for the sender's domain.</summary>
    internal static string MessageId(string? fromAddress) =>
        MimeUtils.GenerateMessageId(fromAddress is { } from && from.Contains('@', StringComparison.Ordinal) ? from[(from.LastIndexOf('@') + 1)..] : "contextindex.local");
}

/// <summary>E-mail branding of the branding extension point: brand name, PNG logo, accent colour (#rrggbb); null members keep the defaults.</summary>
public sealed record EmailBrandOverride(string? Name, byte[]? LogoPng, string? AccentColor);
