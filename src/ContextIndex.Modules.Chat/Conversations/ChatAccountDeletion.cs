// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using Microsoft.EntityFrameworkCore;

namespace ContextIndex.Modules.Chat.Conversations;

/// <summary>The chat data of a user account as administrators see it: the number of conversations only (never titles or text).</summary>
public sealed record ChatUserData(string UserId, int Conversations);

/// <summary>
/// Deleting a user account deletes the user's chat data with it (owner decision 2026-12-12): every conversation with its messages, evidence,
/// citations, attachment references and memory notes, and the user's own chat preferences and memory. Running answers are stopped first. Audited
/// with the number only (<c>chat.account-conversations-deleted</c>). Called by the user service for every account deletion (dashboard, HTTP API,
/// CLI); disabling an account deletes nothing. The anonymous answer records of the chat analytics (no text) follow the usage retention.
/// </summary>
public sealed class ChatAccountDeletion(IChatDb db, ChatGenerationRegistry registry, ChatAnswerManager? answers = null, IAuditLog? audit = null,
    Attachments.ChatAttachmentStore? attachments = null)
    : IUserDeletionParticipant
{
    /// <summary>How many conversations deleting the account of <paramref name="userId"/> deletes with it (the delete confirmation names it).</summary>
    public async Task<ChatUserData> GetAsync(AccessScope scope, string userId, CancellationToken cancellationToken)
    {
        if (!scope.IsAuthenticated || !scope.IsAdministrator) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
        return new ChatUserData(userId, await db.ChatConversations.CountAsync(c => c.UserId == userId, cancellationToken));
    }

    public async Task<string?> UserDeletingAsync(string userId, AccessScope deletedBy, CancellationToken cancellationToken)
    {
        var ids = await db.ChatConversations.Where(c => c.UserId == userId).Select(c => c.Id).ToListAsync(cancellationToken);
        foreach (var id in ids)
        {
            answers?.Stop(userId, id);
            registry.Stop(id, userId);
        }
        foreach (var batch in ids.Chunk(200))
            await db.ChatMessages.Where(m => batch.Contains(m.ConversationId)).ExecuteDeleteAsync(cancellationToken);
        var deleted = await db.ChatConversations.Where(c => c.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        foreach (var id in ids) attachments?.DeleteConversation(id);
        var preferences = await db.ChatUserSettings.Where(s => s.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        if (deleted == 0 && preferences == 0) return null;
        if (audit is not null)
            await audit.WriteAsync(new AuditEvent
            {
                Actor = deletedBy.DisplayName, ActorId = deletedBy.UserId, Action = "chat.account-conversations-deleted", Target = userId,
                Details = $"conversations: {deleted}",
            }, cancellationToken);
        return $"{deleted} chat conversation(s) deleted";
    }
}
