// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Conversations;
using ContextIndex.Modules.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>Users and the fake provider without projects (general chat): the background answers need no retrieval.</summary>
public sealed class ChatBackgroundFixture : IAsyncLifetime
{
    public ChatTestFactory Factory { get; } = new();
    public string AliceId { get; private set; } = "";
    public string BobId { get; private set; } = "";

    public ChatAnswerManager Answers => Factory.Services.GetRequiredService<ChatAnswerManager>();

    public async ValueTask InitializeAsync()
    {
        await Factory.EnsureAdminAsync();
        AliceId = await Factory.CreateUserAsync("alice", Roles.Reader);
        BobId = await Factory.CreateUserAsync("bob", Roles.Reader);
        await Factory.ConfigureChatAsync();
        // 40 words in about 2 s: long enough to leave, come back and stop; short enough for a busy machine.
        Factory.Fake.SlowDelay = TimeSpan.FromMilliseconds(50);
        Answers.CheckpointInterval = TimeSpan.FromMilliseconds(100);
    }

    public async Task<AccessScope> ScopeAsync(string userId)
    {
        using var scope = Factory.Services.CreateScope();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ContextIndexClaims.AuthMethod, "cookie")], "test"));
        return await scope.ServiceProvider.GetRequiredService<IAccessScopeResolver>().ResolveAsync(principal, CancellationToken.None);
    }

    public async Task<Guid> CreateAsync(AccessScope user) => (await WithChatAsync(c =>
        c.CreateAsync(user, new CreateConversationRequest { ProjectSearch = false }, CancellationToken.None))).Conversation.Id;

    public async Task<T> WithChatAsync<T>(Func<ChatService, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<ChatService>());
    }

    public async Task<T> WithDbAsync<T>(Func<IChatDb, Task<T>> action)
    {
        using var scope = Factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IChatDb>());
    }

    public async ValueTask DisposeAsync() => await Factory.DisposeAsync();
}

/// <summary>
/// Answers of the chat page run in the background (<see cref="ChatAnswerManager"/>): they continue without a page, are stored, can be
/// re-attached with the stream so far and stopped from any page of the owner, run in parallel within the model's chat slots, mark the
/// conversation unseen until it is opened, survive a restart as "interrupted", and are invisible to other users.
/// </summary>
public sealed class ChatBackgroundAnswerTests(ChatBackgroundFixture fixture) : IClassFixture<ChatBackgroundFixture>
{
    private const string Slow = "slow: tell me a long story";
    private ChatAnswerManager Answers => fixture.Answers;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private static AskRequest Ask(string question) => new() { Question = question, UiLanguage = "en" };

    private static async Task WaitUntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Timeout;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Timed out waiting for " + what);
            await Task.Delay(20);
        }
    }

    /// <summary>Collects the events of an attachment (thread-safe).</summary>
    private sealed class Recorder
    {
        public ConcurrentQueue<ChatStreamEvent> Events { get; } = new();
        public Task Handle(ChatStreamEvent item)
        {
            Events.Enqueue(item);
            return Task.CompletedTask;
        }
        public string Tokens => string.Concat(Events.Where(e => e.Type == ChatStreamEventTypes.Token).Select(e => e.Text));
        public ChatStreamEvent? Terminal => Events.FirstOrDefault(e => e.IsTerminal);
    }

    private async Task<ChatConversationSummary> SummaryAsync(AccessScope user, Guid id) =>
        (await fixture.WithChatAsync(c => c.ListAsync(user, CancellationToken.None))).Single(c => c.Id == id);

    [Fact]
    public async Task The_answer_continues_after_the_page_detached_and_is_stored()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var id = await fixture.CreateAsync(alice);
        var run = await Answers.StartAsync(alice, id, Ask(Slow));
        var page = new Recorder();
        var attachment = run.Attach(page.Handle);
        await WaitUntilAsync(() => page.Tokens.Length > 0, "the first tokens");
        // The page goes away (another conversation, a new chat, another page, a closed tab): only the subscription ends.
        attachment.Dispose();
        Assert.False(run.IsCompleted);
        Assert.NotNull(Answers.Find(fixture.AliceId, id));
        await run.Completion.WaitAsync(Timeout);

        Assert.Null(page.Terminal);
        var stored = await fixture.WithChatAsync(c => c.GetAsync(alice, id, CancellationToken.None));
        var answer = stored.Messages[^1];
        Assert.Equal(ChatRoles.Assistant, answer.Role);
        Assert.Equal(ChatMessageStatus.Complete, answer.Status);
        Assert.Contains("word40", answer.Content, StringComparison.Ordinal);
        Assert.Null(Answers.Find(fixture.AliceId, id));
        // Not "being written" any more: no zombie state, the checkpoint is gone.
        var row = await fixture.WithDbAsync(db => db.ChatConversations.AsNoTracking().SingleAsync(c => c.Id == id));
        Assert.Null(row.AnswerStartedAt);
        Assert.Null(row.PartialAnswer);
        Assert.Equal(ChatMessageStatus.Complete, row.LastAnswerStatus);
    }

    [Fact]
    public async Task A_page_that_attaches_again_gets_the_partial_answer_and_the_live_tokens()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var id = await fixture.CreateAsync(alice);
        var run = await Answers.StartAsync(alice, id, Ask(Slow));
        var first = new Recorder();
        using (run.Attach(first.Handle)) await WaitUntilAsync(() => first.Events.Count(e => e.Type == ChatStreamEventTypes.Token) >= 5, "five tokens");

        // Coming back: the stream so far arrives first (the question, the tokens merged into one event), then the live tokens.
        var again = new Recorder();
        using (run.Attach(again.Handle))
        {
            await WaitUntilAsync(() => again.Terminal is not null, "the end of the answer");
        }
        var events = again.Events.ToList();
        Assert.Equal(ChatStreamEventTypes.Started, events[0].Type);
        Assert.Equal(Slow, events[0].Message!.Content);
        var replayed = events.First(e => e.Type == ChatStreamEventTypes.Token);
        Assert.StartsWith("word1 word2 word3 word4 word5 ", replayed.Text, StringComparison.Ordinal);
        Assert.True(events.Count(e => e.Type == ChatStreamEventTypes.Token) > 1, "live tokens follow the replayed text");
        var done = again.Terminal!;
        Assert.Equal(ChatStreamEventTypes.Done, done.Type);
        // Replay + live = the whole answer, nothing twice, nothing lost.
        Assert.Equal(done.Message!.Content, again.Tokens.Trim());
        Assert.Equal(ChatMessageStatus.Complete, done.Message.Status);
    }

    [Fact]
    public async Task Two_conversations_answer_at_the_same_time_within_the_model_slots_and_a_third_waits()
    {
        await fixture.Factory.ConfigureChatAsync(s => s with { Runtime = s.Runtime with { DefaultParallelChats = 2 } });
        try
        {
            var alice = await fixture.ScopeAsync(fixture.AliceId);
            var one = await fixture.CreateAsync(alice);
            var two = await fixture.CreateAsync(alice);
            var three = await fixture.CreateAsync(alice);
            var first = await Answers.StartAsync(alice, one, Ask(Slow));
            var second = await Answers.StartAsync(alice, two, Ask(Slow));
            // Both write at the same time (two chat slots of the model).
            await WaitUntilAsync(() => first.Phase == ChatAnswerPhases.Generating && second.Phase == ChatAnswerPhases.Generating && !first.IsCompleted && !second.IsCompleted,
                "two answers generating at once");
            // The third waits for a free slot of the model - in its queue, with its position - and is shown so in the list.
            var third = await Answers.StartAsync(alice, three, Ask("a short question"));
            await WaitUntilAsync(() => third.Phase == ChatAnswerPhases.Queued || third.IsCompleted, "the third answer to queue");
            Assert.Equal(ChatAnswerPhases.Queued, third.Phase);
            Assert.Equal(1, third.QueuePosition);
            Assert.Contains(Answers.ActivitiesOf(fixture.AliceId), a => a.ConversationId == three && a.Phase == ChatAnswerPhases.Queued && a.QueuePosition == 1);
            await Task.WhenAll(first.Completion, second.Completion, third.Completion).WaitAsync(Timeout);
            foreach (var id in new[] { one, two, three })
                Assert.Equal(ChatMessageStatus.Complete, (await SummaryAsync(alice, id)).LastAnswerStatus);
        }
        finally
        {
            await fixture.Factory.ConfigureChatAsync();
        }
    }

    [Fact]
    public async Task An_answer_that_finishes_elsewhere_is_unseen_until_the_conversation_is_opened()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var events = new ConcurrentQueue<ChatActivityEvent>();
        using var listener = Answers.SubscribeUser(fixture.AliceId, e =>
        {
            events.Enqueue(e);
            return Task.CompletedTask;
        });
        var unseenBefore = await fixture.WithChatAsync(c => c.CountUnseenAsync(alice, CancellationToken.None));
        var id = await fixture.CreateAsync(alice);
        var run = await Answers.StartAsync(alice, id, Ask("What is a monad?"));
        await run.Completion.WaitAsync(Timeout);
        await WaitUntilAsync(() => events.Any(e => e.ConversationId == id && e.Kind == ChatActivityKinds.Finished), "the finished event");

        var finished = events.Single(e => e.ConversationId == id && e.Kind == ChatActivityKinds.Finished);
        Assert.Equal(ChatMessageStatus.Complete, finished.Status);
        Assert.False(finished.Seen);
        Assert.Contains(events, e => e.ConversationId == id && e.Kind == ChatActivityKinds.Started);
        var summary = await SummaryAsync(alice, id);
        Assert.True(summary.Unseen);
        Assert.False(summary.Generating);
        Assert.Equal(ChatMessageStatus.Complete, summary.LastAnswerStatus);
        Assert.Equal(unseenBefore + 1, await fixture.WithChatAsync(c => c.CountUnseenAsync(alice, CancellationToken.None)));

        // Opening the conversation clears it (for the list, the badge and the user's other pages).
        await fixture.WithChatAsync(async c =>
        {
            await c.MarkViewedAsync(alice, id, CancellationToken.None);
            return 0;
        });
        Assert.False((await SummaryAsync(alice, id)).Unseen);
        Assert.Equal(unseenBefore, await fixture.WithChatAsync(c => c.CountUnseenAsync(alice, CancellationToken.None)));
        await WaitUntilAsync(() => events.Any(e => e.ConversationId == id && e.Kind == ChatActivityKinds.Seen), "the seen event");

        // An answer that arrives while a page shows the conversation is seen at once.
        var watched = await Answers.StartAsync(alice, id, Ask("And a functor?"));
        var page = new Recorder();
        using (watched.Attach(page.Handle)) await watched.Completion.WaitAsync(Timeout);
        await WaitUntilAsync(() => events.Count(e => e.ConversationId == id && e.Kind == ChatActivityKinds.Finished) == 2, "the second finished event");
        Assert.True(events.Last(e => e.ConversationId == id && e.Kind == ChatActivityKinds.Finished).Seen);
        Assert.False((await SummaryAsync(alice, id)).Unseen);
    }

    [Fact]
    public async Task Stop_works_from_a_page_that_attached_again()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var id = await fixture.CreateAsync(alice);
        var run = await Answers.StartAsync(alice, id, Ask(Slow));
        var first = new Recorder();
        using (run.Attach(first.Handle)) await WaitUntilAsync(() => first.Tokens.Length > 0, "the first tokens");

        var again = new Recorder();
        using var attachment = run.Attach(again.Handle);
        await WaitUntilAsync(() => again.Tokens.Length > first.Tokens.Length, "more tokens on the second page");
        Assert.True(Answers.Stop(fixture.AliceId, id));
        await WaitUntilAsync(() => again.Terminal is not null, "the stopped answer");
        var stopped = again.Terminal!;
        Assert.Equal(ChatMessageStatus.Stopped, stopped.Message!.Status);
        Assert.NotEmpty(stopped.Message.Content);
        Assert.DoesNotContain("word40", stopped.Message.Content, StringComparison.Ordinal);
        await run.Completion.WaitAsync(Timeout);
        var stored = await fixture.WithChatAsync(c => c.GetAsync(alice, id, CancellationToken.None));
        Assert.Equal(ChatMessageStatus.Stopped, stored.Messages[^1].Status);
        Assert.Equal(ChatMessageStatus.Stopped, (await SummaryAsync(alice, id)).LastAnswerStatus);

        // Stopping through the service (the API's stop, another tab) reaches a background answer as well.
        var next = await Answers.StartAsync(alice, id, Ask(Slow));
        await WaitUntilAsync(() => next.Phase == ChatAnswerPhases.Generating, "the next answer to generate");
        await fixture.WithChatAsync(async c =>
        {
            await c.StopAsync(alice, id, CancellationToken.None);
            return 0;
        });
        await next.Completion.WaitAsync(Timeout);
        Assert.Equal(ChatMessageStatus.Stopped, (await SummaryAsync(alice, id)).LastAnswerStatus);
    }

    private async Task<List<ContextIndex.Core.Auditing.AuditEvent>> StopEventsAsync(Guid id)
    {
        var target = id.ToString();
        using var scope = fixture.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "chat.answer-stopped" && a.Target == target).ToListAsync();
    }

    /// <summary>
    /// Regression: the chat page's stop stopped its background answer directly and wrote no audit event (only the API's stop did). Both
    /// now stop through <see cref="ChatService.StopAsync"/>, which audits once: the chat page (its stop button calls the service), and the
    /// API (the endpoint filter writes nothing more).
    /// </summary>
    [Fact]
    public async Task Stopping_on_the_chat_page_and_over_the_api_writes_exactly_one_audit_event_each()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);

        // The chat page: a background answer, stopped by the page's stop button (the service, in the page's DI scope).
        var fromPage = await fixture.CreateAsync(alice);
        var run = await Answers.StartAsync(alice, fromPage, Ask(Slow));
        await WaitUntilAsync(() => run.Phase == ChatAnswerPhases.Generating, "the answer to generate");
        await fixture.WithChatAsync(async c =>
        {
            await c.StopAsync(alice, fromPage, CancellationToken.None);
            return 0;
        });
        await run.Completion.WaitAsync(Timeout);
        Assert.Equal(ChatMessageStatus.Stopped, (await SummaryAsync(alice, fromPage)).LastAnswerStatus);
        var pageEvent = Assert.Single(await StopEventsAsync(fromPage));
        Assert.Equal(fixture.AliceId, pageEvent.ActorId);
        Assert.True(pageEvent.Success);

        // Nothing runs any more: refused, and not audited as a stop.
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.WithChatAsync(async c =>
        {
            await c.StopAsync(alice, fromPage, CancellationToken.None);
            return 0;
        }));
        Assert.Single(await StopEventsAsync(fromPage));

        // The API (signed in first: the answer runs for about two seconds).
        using var client = await fixture.Factory.LoginAsync("alice", WebTestFactory.UserPassword);
        var fromApi = await fixture.CreateAsync(alice);
        var next = await Answers.StartAsync(alice, fromApi, Ask(Slow));
        await WaitUntilAsync(() => next.Phase == ChatAnswerPhases.Generating, "the next answer to generate");
        Assert.Equal(System.Net.HttpStatusCode.NoContent, (await client.PostAsync($"/api/v1/chat/conversations/{fromApi}/stop", null)).StatusCode);
        await next.Completion.WaitAsync(Timeout);
        Assert.Equal(ChatMessageStatus.Stopped, (await SummaryAsync(alice, fromApi)).LastAnswerStatus);
        var apiEvent = Assert.Single(await StopEventsAsync(fromApi));
        Assert.Equal(fixture.AliceId, apiEvent.ActorId);
        Assert.True(apiEvent.Success);
    }

    /// <summary>
    /// Regression: Stop right after the start - while the answer was still being prepared (history, memory, search), before the model was
    /// asked - ended the background answer as a failure ("The request could not be completed"): no answer was stored, the conversation's
    /// last answer was an error. It is stored as stopped, and a stopped regeneration replaces the previous answer like any stopped answer.
    /// The stream is driven by hand here, so the stop lands exactly between the start (the question is stored) and the preparation; a
    /// background answer is the same stream with the run's stop token.
    /// </summary>
    [Fact]
    public async Task Stop_before_the_model_answers_stores_the_answer_as_stopped()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var id = await fixture.CreateAsync(alice);
        var first = await Answers.StartAsync(alice, id, Ask("What is a monad?"));
        await first.Completion.WaitAsync(Timeout);

        var events = new List<ChatStreamEvent>();
        using (var scope = fixture.Factory.Services.CreateScope())
        using (var stop = new CancellationTokenSource())
        {
            var stream = scope.ServiceProvider.GetRequiredService<ChatService>()
                .AskAsync(alice, id, new AskRequest { Regenerate = true, UiLanguage = "en" }, stop.Token).GetAsyncEnumerator(CancellationToken.None);
            await using (stream)
            {
                Assert.True(await stream.MoveNextAsync());
                Assert.Equal(ChatStreamEventTypes.Started, stream.Current.Type);
                stop.Cancel();
                while (await stream.MoveNextAsync()) events.Add(stream.Current);
            }
        }

        var terminal = events.Single(e => e.IsTerminal);
        Assert.Equal(ChatStreamEventTypes.Done, terminal.Type);
        Assert.Equal(ChatMessageStatus.Stopped, terminal.Message!.Status);
        Assert.DoesNotContain(events, e => e.Type == ChatStreamEventTypes.Generating);
        var stored = await fixture.WithChatAsync(c => c.GetAsync(alice, id, CancellationToken.None));
        Assert.Equal(ChatMessageStatus.Stopped, stored.Messages[^1].Status);
        Assert.Single(stored.Messages, m => m.Role == ChatRoles.User);
        Assert.Single(stored.Messages, m => m.Role == ChatRoles.Assistant);
        Assert.Equal(ChatMessageStatus.Stopped, (await SummaryAsync(alice, id)).LastAnswerStatus);
        // Not "being written" any more.
        var row = await fixture.WithDbAsync(db => db.ChatConversations.AsNoTracking().SingleAsync(c => c.Id == id));
        Assert.Null(row.AnswerStartedAt);
    }

    [Fact]
    public async Task Checkpoints_are_written_while_the_answer_runs_and_a_restart_stores_it_as_interrupted()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var id = await fixture.CreateAsync(alice);
        var run = await Answers.StartAsync(alice, id, Ask(Slow));
        // While it runs: "being written" since the question, and the text so far a few times per second (not per token).
        var deadline = DateTime.UtcNow + Timeout;
        while (await fixture.WithDbAsync(db => db.ChatConversations.AsNoTracking().SingleAsync(c => c.Id == id)) is not { AnswerStartedAt: not null, PartialAnswer.Length: > 0 })
        {
            Assert.True(DateTime.UtcNow < deadline, "Timed out waiting for a checkpoint");
            Assert.False(run.IsCompleted, "The answer ended before a checkpoint was written");
            await Task.Delay(20);
        }
        var during = await fixture.WithDbAsync(db => db.ChatConversations.AsNoTracking().SingleAsync(c => c.Id == id));
        Assert.StartsWith("word1 ", during.PartialAnswer, StringComparison.Ordinal);
        await run.Completion.WaitAsync(Timeout);

        // The process ends during an answer: what it leaves in the database is the question, the mark and the last checkpoint.
        var crashed = await fixture.CreateAsync(alice);
        await fixture.WithDbAsync(async db =>
        {
            db.ChatMessages.Add(new ChatMessage { ConversationId = crashed, Role = ChatRoles.User, Content = "Explain the theory of relativity", Status = ChatMessageStatus.Complete });
            var row = await db.ChatConversations.SingleAsync(c => c.Id == crashed);
            row.Title = "Relativity";
            row.AnswerStartedAt = DateTimeOffset.UtcNow;
            row.PartialAnswer = "Relativity has two parts: special and";
            row.PartialProjectIdsJson = "[]";
            return await db.SaveChangesAsync();
        });
        // A conversation whose answer was stored just before the end (the mark was not cleared yet) gets nothing twice.
        var almost = await fixture.CreateAsync(alice);
        var finished = await Answers.StartAsync(alice, almost, Ask("Short one"));
        await finished.Completion.WaitAsync(Timeout);
        await fixture.WithDbAsync(async db =>
        {
            var row = await db.ChatConversations.SingleAsync(c => c.Id == almost);
            row.AnswerStartedAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            return await db.SaveChangesAsync();
        });

        // The next start (ContextIndexWebHost.InitializeAsync runs this before serving requests).
        int recovered;
        using (var scope = fixture.Factory.Services.CreateScope())
            recovered = await scope.ServiceProvider.GetRequiredService<ChatAnswerRecovery>().MarkInterruptedAsync(CancellationToken.None);
        Assert.Equal(1, recovered);

        var stored = await fixture.WithChatAsync(c => c.GetAsync(alice, crashed, CancellationToken.None));
        var answer = stored.Messages[^1];
        Assert.Equal(ChatRoles.Assistant, answer.Role);
        Assert.Equal(ChatMessageStatus.Interrupted, answer.Status);
        Assert.Equal("Relativity has two parts: special and", answer.Content);
        Assert.Equal(ServiceMessages.ChatAnswerInterrupted, answer.Error);
        var summary = await SummaryAsync(alice, crashed);
        Assert.False(summary.Generating);
        Assert.True(summary.Unseen);
        Assert.Equal(ChatMessageStatus.Interrupted, summary.LastAnswerStatus);
        var rows = await fixture.WithDbAsync(db => db.ChatConversations.AsNoTracking().Where(c => c.Id == crashed || c.Id == almost).ToListAsync());
        Assert.All(rows, r => Assert.Null(r.AnswerStartedAt));
        Assert.All(rows, r => Assert.Null(r.PartialAnswer));
        Assert.Single((await fixture.WithChatAsync(c => c.GetAsync(alice, almost, CancellationToken.None))).Messages, m => m.Role == ChatRoles.Assistant);
        // Nothing left to recover; the conversation answers normally again.
        using (var scope = fixture.Factory.Services.CreateScope())
            Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<ChatAnswerRecovery>().MarkInterruptedAsync(CancellationToken.None));
        var retry = await Answers.StartAsync(alice, crashed, new AskRequest { Regenerate = true, UiLanguage = "en" });
        await retry.Completion.WaitAsync(Timeout);
        Assert.Equal(ChatMessageStatus.Complete, (await SummaryAsync(alice, crashed)).LastAnswerStatus);
    }

    [Fact]
    public async Task Another_user_can_neither_find_nor_attach_nor_stop_nor_hear_about_an_answer()
    {
        var alice = await fixture.ScopeAsync(fixture.AliceId);
        var bob = await fixture.ScopeAsync(fixture.BobId);
        var bobEvents = new ConcurrentQueue<ChatActivityEvent>();
        using var bobListener = Answers.SubscribeUser(fixture.BobId, e =>
        {
            bobEvents.Enqueue(e);
            return Task.CompletedTask;
        });
        var id = await fixture.CreateAsync(alice);
        var run = await Answers.StartAsync(alice, id, Ask(Slow));

        Assert.Null(Answers.Find(fixture.BobId, id));
        Assert.Null(Answers.Find(null, id));
        Assert.DoesNotContain(Answers.ActivitiesOf(fixture.BobId), a => a.ConversationId == id);
        Assert.False(Answers.Stop(fixture.BobId, id));
        // Asking in someone else's conversation: not found (also while its answer runs - no hint that it exists).
        await Assert.ThrowsAsync<NotFoundException>(() => Answers.StartAsync(bob, id, Ask("hello")));
        await Assert.ThrowsAsync<NotFoundException>(() => fixture.WithChatAsync(async c =>
        {
            await c.StopAsync(bob, id, CancellationToken.None);
            return 0;
        }));
        await Assert.ThrowsAsync<NotFoundException>(() => fixture.WithChatAsync(async c =>
        {
            await c.MarkViewedAsync(bob, id, CancellationToken.None);
            return 0;
        }));
        Assert.False(run.IsCompleted);
        await run.Completion.WaitAsync(Timeout);
        Assert.Equal(ChatMessageStatus.Complete, (await SummaryAsync(alice, id)).LastAnswerStatus);
        Assert.Empty(bobEvents);
        // Bob's list and badge know nothing of it.
        Assert.DoesNotContain(await fixture.WithChatAsync(c => c.ListAsync(bob, CancellationToken.None)), c => c.Id == id);
    }

    [Fact]
    public async Task A_user_has_at_most_the_configured_number_of_answers_running()
    {
        await fixture.Factory.ConfigureChatAsync(s => s with { MaxBackgroundAnswersPerUser = 1, Runtime = s.Runtime with { DefaultParallelChats = 2 } });
        try
        {
            var bob = await fixture.ScopeAsync(fixture.BobId);
            var one = await fixture.CreateAsync(bob);
            var two = await fixture.CreateAsync(bob);
            var run = await Answers.StartAsync(bob, one, Ask(Slow));
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Answers.StartAsync(bob, two, Ask("hello")));
            Assert.Equal(ServiceMessages.Format(ServiceMessages.ChatTooManyAnswers, 1), refused.Message);
            // A second answer in the same conversation is refused as before.
            var running = await Assert.ThrowsAsync<InvalidOperationException>(() => Answers.StartAsync(bob, one, Ask("hello")));
            Assert.Equal(ServiceMessages.ChatGenerationRunning, running.Message);
            // Refused before the question is stored: nothing was added.
            Assert.Empty((await fixture.WithChatAsync(c => c.GetAsync(bob, two, CancellationToken.None))).Messages);
            await run.Completion.WaitAsync(Timeout);
            var next = await Answers.StartAsync(bob, two, Ask("hello"));
            await next.Completion.WaitAsync(Timeout);
        }
        finally
        {
            await fixture.Factory.ConfigureChatAsync();
        }
    }
}
