// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat.Conversations;

/// <summary>
/// Deletes conversations that were not updated within <see cref="ChatSettings.RetentionDays"/> (never by default: a conversation is kept until
/// its user deletes it) and the model runtime's events older than <see cref="ChatSettings.ModelEventRetentionDays"/> (never by default) - run by
/// the daily maintenance. A run that deleted conversations is audited (<c>chat.conversations-expired</c>: the number, never user content).
/// </summary>
public sealed class ChatRetentionService(IChatDb db, IChatSettingsStore settings, ILogger<ChatRetentionService> logger, IAuditLog? audit = null,
    Attachments.ChatAttachmentStore? attachments = null)
{
    public async Task<int> PurgeAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        var events = await new Runtime.ModelEventService(db).PurgeAsync(current.ModelEventRetentionDays, now, cancellationToken);
        if (events > 0) logger.LogInformation("Model event retention deleted {Count} events older than {Days} days", events, current.ModelEventRetentionDays);
        if (current.RetentionDays <= 0) return 0;
        var cutoff = now.AddDays(-current.RetentionDays);
        var expired = await db.ChatConversations.Where(c => c.UpdatedAt < cutoff).Select(c => c.Id).ToListAsync(cancellationToken);
        if (expired.Count == 0) return 0;
        var deleted = 0;
        foreach (var batch in expired.Chunk(200))
        {
            await db.ChatMessages.Where(m => batch.Contains(m.ConversationId)).ExecuteDeleteAsync(cancellationToken);
            deleted += await db.ChatConversations.Where(c => batch.Contains(c.Id)).ExecuteDeleteAsync(cancellationToken);
            foreach (var id in batch) attachments?.DeleteConversation(id);
        }
        logger.LogInformation("Chat retention deleted {Count} conversations not updated since {Cutoff:u}", deleted, cutoff);
        if (deleted > 0 && audit is not null)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = AuditActor.System.Actor, Action = "chat.conversations-expired", Target = "chat",
                Details = $"deleted: {deleted}; not updated since: {cutoff:yyyy-MM-dd HH:mm}Z; RetentionDays: {current.RetentionDays}",
            }, cancellationToken);
        return deleted;
    }
}
