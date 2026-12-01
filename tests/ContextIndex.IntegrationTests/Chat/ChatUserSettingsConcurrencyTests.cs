// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Chat;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Per-user rows created on first use ("get or create") under concurrency, on SQLite and PostgreSQL: a new user who starts several first
/// conversations at once (bug 102: <c>UNIQUE constraint failed: ci_chat_user_settings.UserId</c>), the language picker of two tabs, and the
/// atomic insert-if-missing underneath.
/// </summary>
public sealed class ChatUserSettingsConcurrencyTests
{
    private const int Parallel = 24;

    private static AccessScope NewUser(string id) => new()
    {
        IsAuthenticated = true, UserId = id, DisplayName = id, ReadableProjects = new HashSet<string>(), ManageableProjects = new HashSet<string>(),
    };

    /// <summary>
    /// Runs <paramref name="count"/> calls at the same moment, each in its own scope (as separate requests do). The database connection of each
    /// scope is opened before, one after the other: the calls race on the rows, not on opening <paramref name="count"/> physical connections at
    /// once. A fresh PostgreSQL database starts with an empty connection pool, and 24 simultaneous connection handshakes on a loaded machine
    /// (the full suite) took longer than Npgsql's 15-second connect timeout - the flaky failure of these tests, not a race in the product.
    /// </summary>
    private static async Task<T[]> AllAtOnceAsync<T>(TestEnvironment env, int count, Func<IServiceProvider, int, Task<T>> call)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var scopes = new List<AsyncServiceScope>(count);
        try
        {
            for (var i = 0; i < count; i++)
            {
                var scope = env.Services.CreateAsyncScope();
                scopes.Add(scope);
                await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Database.OpenConnectionAsync(cancellationToken);
            }
            using var start = new ManualResetEventSlim(false);
            var tasks = scopes.Select((scope, i) => Task.Run(async () =>
            {
                start.Wait(cancellationToken);
                return await call(scope.ServiceProvider, i);
            }, cancellationToken)).ToArray();
            start.Set();
            return await Task.WhenAll(tasks);
        }
        finally
        {
            foreach (var scope in scopes) await scope.DisposeAsync();
        }
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task A_new_user_can_start_many_first_conversations_at_the_same_time(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        await env.Services.GetRequiredService<ChatSettingsStore>().SaveAsync(new ChatSettings { Enabled = true }, "test", null);
        var user = NewUser("new-user-" + Guid.NewGuid().ToString("N")[..8]);

        // Every first request of the user creates the user's chat preferences: some only read them, some remember "Think", some save the
        // memory switch - all at once.
        var results = await AllAtOnceAsync(env, Parallel, async (services, i) =>
        {
            var chat = services.GetRequiredService<ChatService>();
            if (i % 4 == 3)
            {
                await chat.UpdateUserMemoryAsync(user, new UpdateMemoryRequest { Enabled = false }, CancellationToken.None);
                return (Guid?)null;
            }
            var created = await chat.CreateAsync(user, new CreateConversationRequest { Title = $"First {i}", ShowReasoning = i % 2 == 0 ? true : null },
                CancellationToken.None);
            return created.Conversation.Id;
        });

        Assert.Equal(Parallel - Parallel / 4, results.Count(r => r is not null));
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            Assert.Equal(Parallel - Parallel / 4, await db.ChatConversations.CountAsync(c => c.UserId == user.UserId));
            var settings = Assert.Single(await db.ChatUserSettings.AsNoTracking().Where(u => u.UserId == user.UserId).ToListAsync());
            // "Think" switched on before the first question was remembered (no request lost its change on the shared row).
            Assert.True(settings.LastShowReasoning);
            Assert.False(settings.MemoryEnabled);
            return true;
        });
        // The next conversation starts with the remembered choice.
        var next = await env.WithScopeAsync(sp => sp.GetRequiredService<ChatService>().CreateAsync(user, new CreateConversationRequest(), CancellationToken.None));
        Assert.True(next.Conversation.ShowReasoning);
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_notification_settings_of_a_new_user_are_created_once_by_concurrent_first_requests(TestDatabase database)
    {
        var ct = TestContext.Current.CancellationToken;
        var barrier = new NotificationInsertBarrier();
        await using var env = await TestEnvironment.CreateAsync(database: database,
            configureServices: services => services.ConfigureDbContext<ContextIndexDbContext>(options => options.AddInterceptors(barrier)));
        var userId = "new-user-" + Guid.NewGuid().ToString("N")[..8];

        await using var first = env.Services.CreateAsyncScope();
        await using var second = env.Services.CreateAsyncScope();
        await first.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Database.OpenConnectionAsync(ct);
        await second.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Database.OpenConnectionAsync(ct);
        Task SetLanguageAsync(AsyncServiceScope scope) =>
            scope.ServiceProvider.GetRequiredService<MyNotificationsService>().SetLanguageAsync(userId, "ar", ct);

        await Task.WhenAll(SetLanguageAsync(first), SetLanguageAsync(second));
        Assert.Equal(2, barrier.Arrivals);

        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            var row = Assert.Single(await db.NotificationUserSettings.AsNoTracking().Where(s => s.UserId == userId).ToListAsync());
            Assert.Equal("ar", row.Language);
            return true;
        });
    }

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task Insert_if_missing_inserts_once_keeps_the_stored_row_and_writes_every_column(TestDatabase database)
    {
        await using var env = await TestEnvironment.CreateAsync(database: database);
        var at = new DateTimeOffset(2026, 11, 20, 18, 30, 15, TimeSpan.Zero).AddMilliseconds(123);
        var first = new ChatUserSettings
        {
            UserId = "alice", LastModel = "local:qwen3-4b-q4km", LastShowReasoning = true, MemoryEnabled = true, Memory = "Prefers SQL.", MemoryUpdatedAt = at, UpdatedAt = at,
        };
        var inserted = await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            // A pending change of the same context is neither saved nor discarded by the statement.
            db.ChatConversations.Add(new ChatConversation { UserId = "alice", Title = "Pending" });
            var result = (await db.InsertIfMissingAsync(first), await db.InsertIfMissingAsync(new ChatUserSettings { UserId = "alice", LastModel = "other" }));
            Assert.Equal(EntityState.Added, db.ChangeTracker.Entries<ChatConversation>().Single().State);
            Assert.Empty(db.ChangeTracker.Entries<ChatUserSettings>());
            return result;
        });
        Assert.Equal((true, false), inserted);

        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            Assert.False(await db.ChatConversations.AnyAsync());
            var row = await db.ChatUserSettings.AsNoTracking().SingleAsync(u => u.UserId == "alice");
            Assert.Equal(("local:qwen3-4b-q4km", true, true, "Prefers SQL."), (row.LastModel, row.LastShowReasoning, row.MemoryEnabled, row.Memory));
            Assert.Equal(at, row.MemoryUpdatedAt);
            Assert.Equal(at, row.UpdatedAt);
            // Ordering and comparing the converted dates still works (SQLite stores them as ticks).
            Assert.True(await db.ChatUserSettings.AnyAsync(u => u.UpdatedAt > at.AddSeconds(-1) && u.UpdatedAt < at.AddSeconds(1)));
            // A composite key.
            Assert.True(await db.InsertIfMissingAsync(new PluginProtectedEntry { PluginId = "p", Key = "k", Value = "v" }));
            Assert.False(await db.InsertIfMissingAsync(new PluginProtectedEntry { PluginId = "p", Key = "k", Value = "w" }));
            Assert.True(await db.InsertIfMissingAsync(new PluginProtectedEntry { PluginId = "p", Key = "k2", Value = "w" }));
            Assert.Equal("v", (await db.PluginProtectedValues.AsNoTracking().SingleAsync(v => v.PluginId == "p" && v.Key == "k")).Value);
            return true;
        });
    }
}
