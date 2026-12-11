// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Notifications.Channels;

/// <summary>A one-time code that connects a Telegram chat to a user.</summary>
public sealed record TelegramCode(string Code, string BotUsername, string Link, DateTimeOffset ExpiresAt);

/// <summary>
/// Telegram chat verification: the user gets a one-time code (8 characters, 15 minutes, stored as a SHA-256 hash) and sends it to
/// the bot (<c>/start CODE</c> through the t.me deep link, or the code alone). ContextIndex reads the bot's recent messages
/// (getUpdates, no webhook needed), connects the chat that sent a valid code and confirms in the chat. An administrator can also
/// enter a chat id for a user.
/// </summary>
public sealed class TelegramVerification(
    IServiceScopeFactory scopeFactory,
    NotificationSettingsStore settingsStore,
    TelegramClient client,
    INotificationTextLocalizer localizer,
    TimeProvider time,
    ILogger<TelegramVerification> logger)
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(15);
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private readonly SemaphoreSlim pollGate = new(1, 1);

    public async Task<TelegramCode> CreateCodeAsync(string userId, CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var token = await settingsStore.GetSecretAsync(NotificationSecrets.TelegramBotToken, cancellationToken);
        if (!settings.Telegram.Enabled || token is null) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.NtfChannelNotConfigured, "Telegram"));
        var bot = settings.Telegram.BotUsername;
        if (bot is null)
        {
            var (username, error) = await client.GetMeAsync(token, cancellationToken);
            if (username is null) throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.NtfTestFailed, error ?? "getMe"));
            bot = username;
            var updated = settings.Clone();
            updated.Telegram.BotUsername = username;
            await settingsStore.SaveAsync(updated, "notifications", null, cancellationToken);
        }
        var code = string.Create(8, 0, (span, _) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        });
        var expires = time.GetUtcNow() + CodeLifetime;
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var row = await UserSettingsAsync(db, userId, cancellationToken);
        row.TelegramCodeHash = Hash(code);
        row.TelegramCodeExpiresAt = expires;
        row.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        return new TelegramCode(code, bot, $"https://t.me/{bot}?start={code}", expires);
    }

    /// <summary>Reads the bot's new messages when codes are pending (dispatcher, every 10 seconds).</summary>
    public async Task PollIfPendingAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
        var now = time.GetUtcNow();
        if (!await db.NotificationUserSettings.AnyAsync(s => s.TelegramCodeHash != null && s.TelegramCodeExpiresAt > now, cancellationToken)) return;
        await PollAsync(cancellationToken);
    }

    /// <summary>Reads the bot's new messages and connects chats that sent a pending code; returns the sanitized error, if any.</summary>
    public async Task<string?> PollAsync(CancellationToken cancellationToken)
    {
        var settings = await settingsStore.GetAsync(cancellationToken);
        var token = await settingsStore.GetSecretAsync(NotificationSecrets.TelegramBotToken, cancellationToken);
        if (!settings.Telegram.Enabled || token is null) return ServiceMessages.Format(ServiceMessages.NtfChannelNotConfigured, "Telegram");
        await pollGate.WaitAsync(cancellationToken);
        try
        {
            var offset = await settingsStore.GetTelegramOffsetAsync(cancellationToken);
            var (updates, error) = await client.GetUpdatesAsync(token, offset, cancellationToken);
            if (error is not null) return error;
            if (updates.Count == 0) return null;
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<INotificationsDb>();
            var now = time.GetUtcNow();
            var pending = await db.NotificationUserSettings.Where(s => s.TelegramCodeHash != null && s.TelegramCodeExpiresAt > now).ToListAsync(cancellationToken);
            var connected = new List<(string ChatId, string Culture, string UserId)>();
            foreach (var update in updates)
            {
                if (update.Text is not { } text || update.ChatId.Length == 0) continue;
                var candidate = text.Trim();
                if (candidate.StartsWith("/start", StringComparison.OrdinalIgnoreCase)) candidate = candidate[6..].Trim();
                if (candidate.Length != 8) continue;
                var hash = Hash(candidate.ToUpperInvariant());
                var match = pending.FirstOrDefault(p => p.TelegramCodeHash == hash);
                if (match is null) continue;
                match.TelegramChatId = update.ChatId;
                match.TelegramVerifiedAt = now;
                match.TelegramVerifiedBy = "code";
                match.TelegramCodeHash = null;
                match.TelegramCodeExpiresAt = null;
                match.UpdatedAt = now;
                connected.Add((update.ChatId, match.Language ?? "en", match.UserId));
                logger.LogInformation("Telegram chat connected for user {UserId}", match.UserId);
            }
            await db.SaveChangesAsync(cancellationToken);
            await settingsStore.SetTelegramOffsetAsync(updates.Max(u => u.UpdateId) + 1, cancellationToken);
            if (scope.ServiceProvider.GetService<Core.Auditing.IAuditLog>() is { } audit)
                foreach (var (chatId, _, userId) in connected)
                    await audit.WriteAsync(new Core.Auditing.AuditEvent
                    {
                        Action = "notifications.telegram-linked", Target = userId, Details = $"chat: {chatId}; the user sent the one-time code to the bot",
                    }, cancellationToken);
            foreach (var (chatId, culture, _) in connected)
            {
                var text = localizer.Text(culture, NotificationTextKeys.TelegramConnected, "ContextIndex: this chat now receives your notifications.");
                await client.SendMessageAsync(token, chatId, TelegramText.Escape(text), cancellationToken);
            }
            return null;
        }
        finally
        {
            pollGate.Release();
        }
    }

    /// <summary>
    /// The user's notification settings (tracked), created on first use: inserted only when missing, atomically, and then read - requests
    /// that create them at the same time (the language picker in two tabs, a Telegram code) neither fail on the key nor lose a change.
    /// </summary>
    internal static async Task<NotificationUserSettings> UserSettingsAsync(INotificationsDb db, string userId, CancellationToken cancellationToken)
    {
        if (await db.NotificationUserSettings.FirstOrDefaultAsync(s => s.UserId == userId, cancellationToken) is { } row) return row;
        await db.InsertIfMissingAsync(new NotificationUserSettings { UserId = userId }, cancellationToken);
        return await db.NotificationUserSettings.FirstAsync(s => s.UserId == userId, cancellationToken);
    }

    internal static string Hash(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}
