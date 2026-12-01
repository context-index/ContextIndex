// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Text;
using System.Threading.Channels;
using ContextIndex.Core.Security;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Chat.Conversations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Chat;

/// <summary>What a running answer does now, as the conversation list shows it.</summary>
public static class ChatAnswerPhases
{
    /// <summary>Searching, looking up project data, loading the model (the list says "Answering…").</summary>
    public const string Preparing = "preparing";
    /// <summary>Waiting for a free chat slot of the model (<see cref="ChatAnswerActivity.QueuePosition"/>).</summary>
    public const string Queued = "queued";
    /// <summary>The model thinks or writes.</summary>
    public const string Generating = "generating";
}

/// <summary>A running answer of a conversation (counts and phase only - never its text).</summary>
public sealed record ChatAnswerActivity(Guid ConversationId, string Phase, int? QueuePosition = null);

/// <summary>Kinds of <see cref="ChatActivityEvent"/>.</summary>
public static class ChatActivityKinds
{
    public const string Started = "started";
    /// <summary>The phase or the queue position of a running answer changed.</summary>
    public const string Changed = "changed";
    /// <summary>The answer was stored (complete, stopped, failed) - <see cref="ChatActivityEvent.Status"/>.</summary>
    public const string Finished = "finished";
    /// <summary>The owner opened the conversation (its "new answer" mark is gone, also in other tabs and on other devices).</summary>
    public const string Seen = "seen";
}

/// <summary>Pushed to the open pages of the owner of a conversation; carries no question or answer text.</summary>
public sealed record ChatActivityEvent(string Kind, Guid ConversationId)
{
    public ChatAnswerActivity? Activity { get; init; }
    /// <summary>The stored answer's <see cref="ChatMessageStatus"/> (<see cref="ChatActivityKinds.Finished"/>).</summary>
    public string? Status { get; init; }
    /// <summary>The answer finished while a page showed the conversation: it counts as seen (no "new answer" mark).</summary>
    public bool Seen { get; init; }
}

/// <summary>
/// Answers of the chat page that run independently of the page (and of its Blazor circuit). One singleton per process; every run belongs to
/// one user and one conversation.
/// <list type="bullet">
/// <item>A run executes <see cref="ChatService.AskAsync"/> in its own DI scope and keeps the stream so far in memory (tokens merged), so a page
/// that opens the conversation again <see cref="ChatAnswerRun.Attach">attaches</see> and receives what was written plus the live events.
/// Leaving the page ends only its subscription; stop is an explicit action (<see cref="Stop"/> or <see cref="ChatService.StopAsync"/>).</item>
/// <item>The answer is stored by the pipeline as before when it ends. While it runs, the text so far is written to the conversation every
/// <see cref="CheckpointInterval"/> (one small UPDATE instead of one per token), so a restart can keep it (<see cref="ChatAnswerRecovery"/>).</item>
/// <item>Limits: one answer per conversation, at most <see cref="ChatSettings.MaxBackgroundAnswersPerUser"/> per user; every answer still
/// takes a chat slot of its model or waits in the model's queue (<see cref="Runtime.ChatModelRuntime"/>).</item>
/// <item>The owner's open pages get <see cref="ChatActivityEvent"/>s (started, phase changes, finished, seen) - no polling. Only the owner
/// can find, attach to or stop a run.</item>
/// </list>
/// </summary>
public sealed class ChatAnswerManager(IServiceScopeFactory scopes, IChatSettingsStore settings, ILogger<ChatAnswerManager> logger)
{
    /// <summary>Longest text kept as the checkpoint of a running answer.</summary>
    public const int MaxCheckpointLength = 64_000;

    private readonly ConcurrentDictionary<Guid, ChatAnswerRun> runs = new();
    private readonly List<Subscriber<ChatActivityEvent>> listeners = [];
    private readonly Lock gate = new();

    /// <summary>How often the text of a running answer is written to the database (restart recovery).</summary>
    public TimeSpan CheckpointInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Asks the question (or regenerates, or answers an access request) in the background and returns the run once the question is stored
    /// (its first event). Errors before that - validation, permissions, an unavailable model, a running answer, too many answers - are thrown.
    /// </summary>
    public async Task<ChatAnswerRun> StartAsync(AccessScope scope, Guid conversationId, AskRequest request, CancellationToken cancellationToken = default)
    {
        if (!scope.IsAuthenticated || string.IsNullOrEmpty(scope.UserId)) throw new AccessDeniedException("Authentication is required.");
        var userId = scope.UserId;
        var limit = Math.Clamp((await settings.GetAsync(cancellationToken)).MaxBackgroundAnswersPerUser, 1, ChatSettings.MaxBackgroundAnswersLimit);
        var run = new ChatAnswerRun(conversationId, userId, request.Regenerate, logger);
        lock (gate)
        {
            if (runs.TryGetValue(conversationId, out var existing))
            {
                // Another user's conversation is not found (no information about its existence).
                if (!string.Equals(existing.UserId, userId, StringComparison.Ordinal)) throw new NotFoundException(ServiceMessages.ChatConversationNotFound);
                throw new InvalidOperationException(ServiceMessages.ChatGenerationRunning);
            }
            if (runs.Values.Count(r => string.Equals(r.UserId, userId, StringComparison.Ordinal)) >= limit)
                throw new InvalidOperationException(ServiceMessages.Format(ServiceMessages.ChatTooManyAnswers, limit));
            runs[conversationId] = run;
        }
        var services = scopes.CreateAsyncScope();
        IAsyncEnumerator<ChatStreamEvent>? events = null;
        try
        {
            // Not the caller's token: the answer must not end with the page that asked.
            events = services.ServiceProvider.GetRequiredService<ChatService>().AskAsync(scope, conversationId, request, run.Token).GetAsyncEnumerator(run.Token);
            if (await events.MoveNextAsync()) run.Publish(events.Current);
        }
        catch
        {
            Remove(run);
            if (events is not null) await DisposeQuietlyAsync(events);
            await services.DisposeAsync();
            run.Complete();
            throw;
        }
        Notify(userId, new ChatActivityEvent(ChatActivityKinds.Started, conversationId) { Activity = run.Activity });
        _ = Task.Run(() => PumpAsync(run, events, services), CancellationToken.None);
        return run;
    }

    /// <summary>The running answer of the user's conversation; null when none runs or the conversation is someone else's.</summary>
    public ChatAnswerRun? Find(string? userId, Guid conversationId) =>
        userId is not null && runs.TryGetValue(conversationId, out var run) && string.Equals(run.UserId, userId, StringComparison.Ordinal) && !run.IsCompleted
            ? run : null;

    /// <summary>The user's running answers (for the conversation list).</summary>
    public IReadOnlyList<ChatAnswerActivity> ActivitiesOf(string? userId) =>
        userId is null ? [] : runs.Values.Where(r => string.Equals(r.UserId, userId, StringComparison.Ordinal) && !r.IsCompleted).Select(r => r.Activity).ToList();

    /// <summary>Stops the user's running answer of the conversation (the partial answer is stored as stopped).</summary>
    public bool Stop(string? userId, Guid conversationId)
    {
        if (Find(userId, conversationId) is not { } run) return false;
        run.Stop();
        return true;
    }

    /// <summary>
    /// The user's <see cref="ChatActivityEvent"/>s until the subscription is disposed. Handlers run one at a time per subscription, off the
    /// generation (a slow page never delays an answer). <paramref name="userId"/> must come from the authenticated session.
    /// </summary>
    public IDisposable SubscribeUser(string userId, Func<ChatActivityEvent, Task> handler)
    {
        var listener = new Subscriber<ChatActivityEvent>(handler, logger) { Key = userId };
        lock (gate) listeners.Add(listener);
        return new Subscription(() =>
        {
            lock (gate) listeners.Remove(listener);
            listener.Cancel();
        });
    }

    /// <summary>The owner opened the conversation: its other pages remove the "new answer" mark.</summary>
    public void NotifySeen(string userId, Guid conversationId) => Notify(userId, new ChatActivityEvent(ChatActivityKinds.Seen, conversationId));

    private void Notify(string userId, ChatActivityEvent item)
    {
        lock (gate)
            foreach (var listener in listeners)
                if (string.Equals(listener.Key, userId, StringComparison.Ordinal)) listener.Post(item);
    }

    private void Remove(ChatAnswerRun run) => runs.TryRemove(new KeyValuePair<Guid, ChatAnswerRun>(run.ConversationId, run));

    private async Task PumpAsync(ChatAnswerRun run, IAsyncEnumerator<ChatStreamEvent> events, AsyncServiceScope services)
    {
        ChatStreamEvent? terminal = null;
        var unexpected = false;
        var checkpointAt = DateTime.UtcNow;
        var checkpointed = 0;
        try
        {
            while (await events.MoveNextAsync())
            {
                var item = events.Current;
                if (item.IsTerminal)
                {
                    terminal = item;
                    break;
                }
                if (run.Publish(item))
                    Notify(run.UserId, new ChatActivityEvent(ChatActivityKinds.Changed, run.ConversationId) { Activity = run.Activity });
                if (run.AnswerLength != checkpointed && DateTime.UtcNow - checkpointAt >= CheckpointInterval)
                {
                    checkpointAt = DateTime.UtcNow;
                    var text = run.AnswerText;
                    checkpointed = run.AnswerLength;
                    await CheckpointAsync(run.ConversationId, text.Length > MaxCheckpointLength ? text[..MaxCheckpointLength] : text);
                }
            }
        }
        catch (Exception ex)
        {
            // The pipeline stores failures itself; this is an unexpected end (database gone, conversation deleted meanwhile).
            unexpected = true;
            logger.LogError(ex, "The background answer of conversation {Conversation} ended unexpectedly", run.ConversationId);
            terminal = new ChatStreamEvent
            {
                Type = ChatStreamEventTypes.Error, ConversationId = run.ConversationId, Error = SafeErrors.MessageFor(ex), Code = "failed",
            };
        }
        finally
        {
            // Ends the pipeline (its registry entry) before the page hears about the end, so it can ask again at once.
            await DisposeQuietlyAsync(events);
            await services.DisposeAsync();
        }
        if (unexpected || terminal is null) await EndWithoutAnswerAsync(run.ConversationId);
        // A page that shows the conversation watched the answer arrive: it is seen (no "new answer" mark, no announcement).
        var seen = run.ViewerCount > 0 && terminal?.Message is not null;
        if (seen) await MarkViewedAsync(run.UserId, run.ConversationId);
        Remove(run);
        if (terminal is not null) run.Publish(terminal);
        run.Complete();
        Notify(run.UserId, new ChatActivityEvent(ChatActivityKinds.Finished, run.ConversationId)
        {
            Status = terminal?.Message?.Status ?? ChatMessageStatus.Error, Seen = seen,
        });
    }

    private async Task CheckpointAsync(Guid conversationId, string text)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IChatDb>();
            // Only while the answer is still being written (the stored answer clears the mark).
            await db.ChatConversations.Where(c => c.Id == conversationId && c.AnswerStartedAt != null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.PartialAnswer, text), CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The checkpoint of the answer of conversation {Conversation} could not be written", conversationId);
        }
    }

    /// <summary>No answer was stored: the conversation is no longer "being written" (no zombie state), and its last answer failed.</summary>
    private async Task EndWithoutAnswerAsync(Guid conversationId)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IChatDb>();
            var now = DateTimeOffset.UtcNow;
            await db.ChatConversations.Where(c => c.Id == conversationId && c.AnswerStartedAt != null)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.AnswerStartedAt, (DateTimeOffset?)null).SetProperty(c => c.PartialAnswer, (string?)null)
                    .SetProperty(c => c.LastAnswerAt, now).SetProperty(c => c.LastAnswerStatus, ChatMessageStatus.Error), CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The answer state of conversation {Conversation} could not be reset", conversationId);
        }
    }

    private async Task MarkViewedAsync(string userId, Guid conversationId)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<IChatDb>();
            var now = DateTimeOffset.UtcNow;
            await db.ChatConversations.Where(c => c.Id == conversationId && c.UserId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.LastViewedAt, now), CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The seen state of conversation {Conversation} could not be written", conversationId);
        }
    }

    private async Task DisposeQuietlyAsync(IAsyncEnumerator<ChatStreamEvent> events)
    {
        try { await events.DisposeAsync(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Ending an answer stream failed"); }
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        private int disposed;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) dispose();
        }
    }

    /// <summary>Delivers items to one handler in order, on its own task (unbounded: items are small and a run ends).</summary>
    internal sealed class Subscriber<T>
    {
        private readonly Channel<T> channel = Channel.CreateUnbounded<T>(new UnboundedChannelOptions { SingleReader = true });
        private volatile bool cancelled;

        public Subscriber(Func<T, Task> handler, ILogger logger)
        {
            _ = Task.Run(async () =>
            {
                await foreach (var item in channel.Reader.ReadAllAsync())
                {
                    if (cancelled) break;
                    try { await handler(item); }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "A chat answer subscriber failed"); }
                }
            });
        }

        public string? Key { get; init; }

        public void Post(T item) => channel.Writer.TryWrite(item);

        /// <summary>No more items; the queued ones are still delivered.</summary>
        public void Complete() => channel.Writer.TryComplete();

        /// <summary>No more items, and the queued ones are dropped.</summary>
        public void Cancel()
        {
            cancelled = true;
            channel.Writer.TryComplete();
        }
    }

    internal static IDisposable Unsubscribe(Action dispose) => new Subscription(dispose);
}

/// <summary>
/// One answer running in the background (<see cref="ChatAnswerManager"/>). Keeps the stream so far - consecutive tokens and reasoning texts
/// merged into one event, the latest queue position only - for pages that attach later.
/// </summary>
public sealed class ChatAnswerRun
{
    private readonly Lock gate = new();
    private readonly List<ChatStreamEvent> log = [];
    private readonly List<ChatAnswerManager.Subscriber<ChatStreamEvent>> subscribers = [];
    // Not disposed: Stop may still be called after the end (it has no timer to release).
    private readonly CancellationTokenSource cancellation = new();
    private readonly StringBuilder answer = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ILogger logger;

    internal ChatAnswerRun(Guid conversationId, string userId, bool regenerate, ILogger logger)
    {
        ConversationId = conversationId;
        UserId = userId;
        Regenerate = regenerate;
        this.logger = logger;
    }

    public Guid ConversationId { get; }
    public string UserId { get; }
    /// <summary>The answer replaces the last one (the old answer stays visible to others until the new one is stored).</summary>
    public bool Regenerate { get; }
    public DateTimeOffset StartedAt { get; } = DateTimeOffset.UtcNow;
    public string Phase { get; private set; } = ChatAnswerPhases.Preparing;
    public int? QueuePosition { get; private set; }
    public bool IsCompleted { get; private set; }
    /// <summary>Completes after the last event was published (the answer is stored).</summary>
    public Task Completion => completion.Task;
    public ChatAnswerActivity Activity
    {
        get
        {
            lock (gate) return new ChatAnswerActivity(ConversationId, Phase, QueuePosition);
        }
    }

    internal CancellationToken Token => cancellation.Token;

    /// <summary>Pages attached now.</summary>
    public int ViewerCount
    {
        get
        {
            lock (gate) return subscribers.Count;
        }
    }

    internal int AnswerLength
    {
        get
        {
            lock (gate) return answer.Length;
        }
    }

    internal string AnswerText
    {
        get
        {
            lock (gate) return answer.ToString();
        }
    }

    /// <summary>
    /// Receives the events so far (merged) and then the live ones, in order, until the subscription is disposed or the run ends with its
    /// terminal event. Disposing never stops the answer.
    /// </summary>
    public IDisposable Attach(Func<ChatStreamEvent, Task> handler)
    {
        var subscriber = new ChatAnswerManager.Subscriber<ChatStreamEvent>(handler, logger);
        lock (gate)
        {
            foreach (var item in log) subscriber.Post(item);
            if (IsCompleted) subscriber.Complete();
            else subscribers.Add(subscriber);
        }
        return ChatAnswerManager.Unsubscribe(() =>
        {
            lock (gate) subscribers.Remove(subscriber);
            subscriber.Cancel();
        });
    }

    /// <summary>Stops the answer (stored as stopped with the text so far).</summary>
    public void Stop()
    {
        try { cancellation.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    /// <summary>Records and forwards an event; true when the phase or the queue position changed.</summary>
    internal bool Publish(ChatStreamEvent item)
    {
        lock (gate)
        {
            var before = (Phase, QueuePosition);
            switch (item.Type)
            {
                case ChatStreamEventTypes.Queued:
                    Phase = ChatAnswerPhases.Queued;
                    QueuePosition = item.QueuePosition;
                    break;
                case ChatStreamEventTypes.Loading or ChatStreamEventTypes.LoadProgress:
                    Phase = ChatAnswerPhases.Preparing;
                    QueuePosition = null;
                    break;
                case ChatStreamEventTypes.Generating or ChatStreamEventTypes.Token or ChatStreamEventTypes.Reasoning:
                    Phase = ChatAnswerPhases.Generating;
                    QueuePosition = null;
                    break;
            }
            if (item.Type == ChatStreamEventTypes.Token && item.Text is { } text) answer.Append(text);
            Append(item);
            foreach (var subscriber in subscribers) subscriber.Post(item);
            return before != (Phase, QueuePosition);
        }
    }

    private void Append(ChatStreamEvent item)
    {
        var last = log.Count > 0 ? log[^1] : null;
        if (last is not null && item.Type == last.Type && item.Type is ChatStreamEventTypes.Token or ChatStreamEventTypes.Reasoning
            && item.Text is not null && last.Text is not null)
            log[^1] = last with { Text = last.Text + item.Text };
        // Only the latest queue position and load progress matter to a page that attaches later.
        else if (last is not null && item.Type is ChatStreamEventTypes.Queued or ChatStreamEventTypes.LoadProgress && last.Type == item.Type) log[^1] = item;
        else log.Add(item);
    }

    internal void Complete()
    {
        lock (gate)
        {
            IsCompleted = true;
            foreach (var subscriber in subscribers) subscriber.Complete();
            subscribers.Clear();
        }
        completion.TrySetResult();
    }
}
