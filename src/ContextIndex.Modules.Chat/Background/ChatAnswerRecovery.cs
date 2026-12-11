// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat.Conversations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat;

/// <summary>
/// Runs once when the web host starts, before it accepts requests: answers that were being written when the previous process ended
/// (restart, crash, power loss) cannot continue - their generation lived in that process. Each one is stored as
/// <see cref="ChatMessageStatus.Interrupted"/> with the text of its last checkpoint and a clear message, and the conversation is no longer
/// "being written". Nothing is left in a generating state.
/// </summary>
public sealed class ChatAnswerRecovery(IChatDb db, ILogger<ChatAnswerRecovery> logger)
{
    public async Task<int> MarkInterruptedAsync(CancellationToken cancellationToken)
    {
        var stale = await db.ChatConversations.Where(c => c.AnswerStartedAt != null).ToListAsync(cancellationToken);
        if (stale.Count == 0) return 0;
        var now = DateTimeOffset.UtcNow;
        var stored = 0;
        foreach (var conversation in stale)
        {
            var started = conversation.AnswerStartedAt!.Value;
            var id = conversation.Id;
            // The answer was stored, but the process ended before the mark was cleared: nothing to add.
            var answered = await db.ChatMessages.AnyAsync(m => m.ConversationId == id && m.Role == ChatRoles.Assistant && m.CreatedAt >= started, cancellationToken);
            if (!answered)
            {
                db.ChatMessages.Add(new ChatMessage
                {
                    ConversationId = id, Role = ChatRoles.Assistant, Status = ChatMessageStatus.Interrupted, Content = (conversation.PartialAnswer ?? "").Trim(),
                    Error = ServiceMessages.ChatAnswerInterrupted, ProjectIdsJson = conversation.PartialProjectIdsJson ?? "[]", CreatedAt = now,
                });
                conversation.LastAnswerAt = now;
                conversation.LastAnswerStatus = ChatMessageStatus.Interrupted;
                stored++;
            }
            conversation.AnswerStartedAt = null;
            conversation.PartialAnswer = null;
            conversation.PartialProjectIdsJson = null;
        }
        await db.SaveChangesAsync(cancellationToken);
        logger.LogWarning("{Count} chat answer(s) were interrupted by the end of the previous process and are stored as interrupted", stored);
        return stored;
    }
}
