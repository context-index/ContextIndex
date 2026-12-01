// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.PostgreSql;

/// <summary>The chat tables on PostgreSQL: migration, per-user queries, cascade deletion and retention (skipped unless CONTEXTINDEX_TEST_POSTGRES is set).</summary>
public sealed class PostgresChatTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    private sealed class FixedSettings(ChatSettings settings) : IChatSettingsStore
    {
        public Task<ChatSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(settings);
        public Task SaveAsync(ChatSettings value, string actor, string? actorId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<(ChatSettings Previous, ChatSettings Saved)> UpdateAsync(Func<ChatSettings, ChatSettings> change, string actor, string? actorId,
            CancellationToken cancellationToken = default) => Task.FromResult((settings, settings));
    }

    [PostgresFact]
    public async Task Conversations_and_messages_are_stored_queried_per_user_and_purged()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.Contains(database.AppliedMigrations, m => m.EndsWith("_ChatConversations", StringComparison.Ordinal));
        var now = DateTimeOffset.UtcNow;
        var recent = new ChatConversation { UserId = "alice", Title = "Orders", ScopeMode = ChatScopeModes.Project, ProjectIdsJson = "[\"shop\"]", UpdatedAt = now };
        var old = new ChatConversation { UserId = "alice", Title = "Old", UpdatedAt = now.AddDays(-200) };
        var other = new ChatConversation { UserId = "bob", Title = "Bob's", UpdatedAt = now };
        await using (var db = database.CreateDbContext())
        {
            db.ChatConversations.AddRange(recent, old, other);
            db.ChatMessages.Add(new ChatMessage { ConversationId = recent.Id, Role = ChatRoles.User, Content = "How are orders closed? Ünïcödé ✓" });
            db.ChatMessages.Add(new ChatMessage
            {
                ConversationId = recent.Id, Role = ChatRoles.Assistant, Content = "Via usp_CloseOrder [S1].", Status = ChatMessageStatus.Complete,
                EvidenceJson = "[]", CitationsJson = "[]", Model = "local:qwen3-4b-q4km", PromptTokens = 900, CompletionTokens = 40, DurationMs = 2100, FirstTokenMs = 800,
            });
            db.ChatMessages.Add(new ChatMessage { ConversationId = old.Id, Role = ChatRoles.User, Content = "old question" });
            await db.SaveChangesAsync(ct);
        }

        await using (var db = database.CreateDbContext())
        {
            var mine = await db.ChatConversations.AsNoTracking().Where(c => c.UserId == "alice").OrderByDescending(c => c.UpdatedAt).Select(c => c.Title).ToListAsync(ct);
            Assert.Equal(["Orders", "Old"], mine);
            var messages = await db.ChatMessages.AsNoTracking().Where(m => m.ConversationId == recent.Id).OrderBy(m => m.Id).ToListAsync(ct);
            Assert.Equal("How are orders closed? Ünïcödé ✓", messages[0].Content);
            Assert.Equal(40, messages[1].CompletionTokens);

            var deleted = await new ChatRetentionService(db, new FixedSettings(new ChatSettings { RetentionDays = 90 }), NullLogger<ChatRetentionService>.Instance)
                .PurgeAsync(now, ct);
            Assert.Equal(1, deleted);
            Assert.False(await db.ChatMessages.AnyAsync(m => m.ConversationId == old.Id, ct));
        }

        // Deleting a conversation removes its messages (foreign key with cascade).
        await using (var db = database.CreateDbContext())
        {
            await db.ChatConversations.Where(c => c.Id == recent.Id).ExecuteDeleteAsync(ct);
            Assert.False(await db.ChatMessages.AnyAsync(m => m.ConversationId == recent.Id, ct));
            Assert.Equal(1, await db.ChatConversations.CountAsync(ct));
        }
    }

    [PostgresFact]
    public async Task Model_events_are_stored_filtered_paged_and_deleted_after_their_retention_on_postgresql()
    {
        var ct = TestContext.Current.CancellationToken;
        Assert.Contains(database.AppliedMigrations, m => m.EndsWith("_ChatModelEvents", StringComparison.Ordinal));
        var now = DateTimeOffset.UtcNow;
        await using (var db = database.CreateDbContext())
        {
            db.ChatModelEvents.AddRange(
                ChatModelEventRecord.From("local:qwen3-4b-q4km", new ModelRuntimeEvent { At = now.AddDays(-400), Kind = ModelRuntimeEventKinds.Loaded, Actor = "admin" }),
                ChatModelEventRecord.From("local:qwen3-4b-q4km", new ModelRuntimeEvent { At = now.AddMinutes(-5), Kind = ModelRuntimeEventKinds.UnloadedIdle, Minutes = 30 }),
                ChatModelEventRecord.From("local:gemma-3-4b-it-q4km", new ModelRuntimeEvent
                {
                    At = now.AddMinutes(-1), Kind = ModelRuntimeEventKinds.DevicePinFallback, Reason = GpuFallbackReasons.NoMemory, Detail = new string('x', 5000), InstanceId = "0",
                }));
            await db.SaveChangesAsync(ct);
        }
        await using (var db = database.CreateDbContext())
        {
            var events = new ModelEventService(db);
            var all = await events.ListAsync(new ModelEventQuery(), ct);
            Assert.Equal(3, all.Total);
            Assert.Equal(["local:gemma-3-4b-it-q4km", "local:qwen3-4b-q4km"], all.Models);
            // Newest first; a long detail is clipped to the column.
            Assert.Equal(ModelRuntimeEventKinds.DevicePinFallback, all.Items[0].Event.Kind);
            Assert.Equal(ChatModelEventRecord.DetailLength, all.Items[0].Event.Detail!.Length);
            var qwen = await events.ListAsync(new ModelEventQuery { Model = "local:qwen3-4b-q4km", From = now.AddDays(-1) }, ct);
            Assert.Equal(30, Assert.Single(qwen.Items).Event.Minutes);
            var page = await events.ListAsync(new ModelEventQuery { Kind = ModelRuntimeEventKinds.Loaded, PageSize = 1 }, ct);
            Assert.Equal((1, "admin"), (page.Total, Assert.Single(page.Items).Event.Actor));
            // Never by default; one year deletes the older event only.
            Assert.Equal(0, await events.PurgeAsync(0, now, ct));
            Assert.Equal(1, await events.PurgeAsync(365, now, ct));
            Assert.Equal(2, (await events.ListAsync(new ModelEventQuery(), ct)).Total);
        }
    }
}
