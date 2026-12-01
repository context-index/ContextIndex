// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Notifications;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>Telegram Bot API text helpers (MarkdownV2, https://core.telegram.org/bots/api#markdownv2-style).</summary>
public static partial class TelegramText
{
    /// <summary>Characters that must be escaped everywhere in MarkdownV2 text.</summary>
    public const string SpecialCharacters = "_*[]()~`>#+-=|{}.!\\";

    /// <summary>Escapes text for MarkdownV2: every special character is preceded by a backslash.</summary>
    public static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length + 16);
        foreach (var c in text)
        {
            if (SpecialCharacters.Contains(c, StringComparison.Ordinal)) builder.Append('\\');
            builder.Append(c);
        }
        return builder.ToString();
    }

    /// <summary>Escapes the URL part of an inline link: inside (...) only ')' and '\' must be escaped.</summary>
    public static string EscapeUrl(string url) => url.Replace("\\", "\\\\", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);

    /// <summary>The message: bold title, body and an "open" link; at most 4096 characters (the Bot API limit).</summary>
    public static string Format(NotificationMessage message)
    {
        var icon = message.Severity switch { NotificationSeverity.Critical => "🔴", NotificationSeverity.Warning => "⚠️", _ => "ℹ️" };
        var text = new StringBuilder();
        text.Append(icon).Append(' ').Append('*').Append(Escape(Limit(message.Title, 300))).Append('*');
        if (message.Body.Length > 0) text.Append('\n').Append(Escape(Limit(message.Body, 1500)));
        text.Append('\n').Append('_').Append(Escape(message.SeverityName + " · " + message.TypeName)).Append('_');
        if (message.Url is not null) text.Append('\n').Append('[').Append(Escape(message.OpenLabel)).Append("](").Append(EscapeUrl(message.Url)).Append(')');
        return text.Length <= 4096 ? text.ToString() : text.ToString(0, 4096);
    }

    /// <summary>Bot tokens look like <c>123456789:AA…</c> (numeric bot id, colon, 30+ URL-safe characters).</summary>
    public static bool IsBotToken(string? token) => token is not null && BotToken().IsMatch(token);

    /// <summary>Chat ids are integers (negative for groups and channels) or a public channel's @username.</summary>
    public static bool IsChatId(string? chatId) => chatId is not null && ChatId().IsMatch(chatId);

    private static string Limit(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";

    [GeneratedRegex(@"^\d{3,15}:[A-Za-z0-9_-]{30,100}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex BotToken();

    [GeneratedRegex(@"^(-?\d{1,20}|@[A-Za-z][A-Za-z0-9_]{4,31})\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 200)]
    private static partial Regex ChatId();
}
