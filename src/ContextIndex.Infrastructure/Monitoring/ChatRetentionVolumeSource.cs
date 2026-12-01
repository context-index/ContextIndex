// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Monitoring.Analytics;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Infrastructure.Monitoring;

/// <summary>
/// Storage estimate of the chat history for the monitoring retention overview: answer records (no text, usage retention) and
/// conversations with their messages (chat retention; 0 = kept until deleted by their owner).
/// </summary>
internal sealed class ChatRetentionVolumeSource(ContextIndexDbContext db, IChatSettingsStore chat, ISettingsStore system) : IRetentionVolumeSource
{
    public const int UsageRowBytes = 220;
    /// <summary>A message with its question or answer text, sources and metrics (average, text dominates).</summary>
    public const int MessageRowBytes = 2600;

    public async Task<IReadOnlyList<RetentionItem>> GetAsync(DateTimeOffset now, bool postgres, CancellationToken cancellationToken)
    {
        var settings = await chat.GetAsync(cancellationToken);
        var usageRetention = (await system.GetAsync(cancellationToken)).UsageRetentionDays;
        var usage = await StorageEstimateService.RateAsync(db.ChatUsage.Select(u => u.Timestamp), now, 0, cancellationToken);
        var messages = await StorageEstimateService.RateAsync(db.ChatMessages.Select(m => m.CreatedAt), now, 0, cancellationToken);
        return
        [
            new RetentionItem
            {
                Key = "chat.usage", RowsPerDay = usage.Rate, BytesPerRow = StorageEstimateService.Bytes(UsageRowBytes, postgres), RetentionDays = usageRetention,
                Measured = usage.Measured, Rows = usage.Rows, SettingsUrl = "/admin/settings",
            },
            new RetentionItem
            {
                Key = "chat.conversations", RowsPerDay = messages.Rate, BytesPerRow = StorageEstimateService.Bytes(MessageRowBytes, postgres),
                RetentionDays = settings.RetentionDays, Measured = messages.Measured, Rows = messages.Rows, SettingsUrl = "/admin/ai-models",
            },
        ];
    }
}
