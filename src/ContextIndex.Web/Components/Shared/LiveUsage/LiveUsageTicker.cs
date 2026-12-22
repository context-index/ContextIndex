// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.LiveUsage;
using ContextIndex.Modules.Chat.Runtime;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Web.Components.Shared.LiveUsage;

/// <summary>
/// The one clock of the live model cards in a circuit (scoped): every card subscribes to it, and it fetches one shared
/// <see cref="LiveUsageSnapshot"/> per tick for all of them. It ticks only while a card is shown, the tab is visible and something is in use
/// (indexing, embedding, a recent search query, a chat answer); when everything is idle it shows the idle state once and stops. The indexing
/// progress, the embedding calls, the chat runtime and the tab becoming visible wake it again - events, not polling.
/// </summary>
public sealed class LiveUsageTicker : IDisposable
{
    /// <summary>One tick per second (the system monitor's default sampling interval; the snapshot reads its latest sample).</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly ModelLiveUsageService service;
    private readonly UiSession session;
    private readonly PageVisibility visibility;
    private readonly IIndexProgressTracker progress;
    private readonly EmbeddingActivity activity;
    private readonly ChatModelRuntime? chat;
    private readonly TimeProvider time;
    private readonly ILogger<LiveUsageTicker> logger;
    private readonly Lock gate = new();
    private readonly List<Action> listeners = [];
    private CancellationTokenSource? loop;
    private int wake;
    /// <summary>When the clock was woken while the last snapshot was idle (UTC ticks; 0: not): a shared snapshot from before is not used.</summary>
    private long wokeAt;
    private bool hooked;
    private bool disposed;

    public LiveUsageTicker(ModelLiveUsageService service, PageVisibility visibility, IIndexProgressTracker progress, EmbeddingActivity activity,
        UiSession session, ILogger<LiveUsageTicker> logger, ChatModelRuntime? chat = null, TimeProvider? time = null)
    {
        this.service = service;
        this.session = session;
        this.visibility = visibility;
        this.progress = progress;
        this.activity = activity;
        this.chat = chat;
        this.time = time ?? TimeProvider.System;
        this.logger = logger;
    }

    /// <summary>The last snapshot (null before the first).</summary>
    public LiveUsageSnapshot? Current { get; private set; }

    /// <summary>The clock is running (something is in use and a card is shown on a visible tab).</summary>
    public bool Running
    {
        get { lock (gate) return loop is not null; }
    }

    /// <summary>Snapshots fetched since the circuit started (tests: no polling storm, nothing while idle or hidden).</summary>
    public int Ticks { get; private set; }

    /// <summary>Calls <paramref name="onUpdate"/> after every new snapshot (on a background thread: use InvokeAsync) until the result is disposed.</summary>
    public IDisposable Subscribe(Action onUpdate)
    {
        lock (gate)
        {
            listeners.Add(onUpdate);
            if (!hooked)
            {
                hooked = true;
                progress.Changed += OnProgress;
                progress.Completed += OnCompleted;
                activity.Changed += Wake;
                visibility.Changed += Wake;
                if (chat is not null) chat.Changed += Wake;
            }
        }
        Wake();
        return new Subscription(this, onUpdate);
    }

    /// <summary>Something may have started (or the tab became visible): fetch now and keep ticking while it is in use.</summary>
    public void Wake()
    {
        lock (gate)
        {
            if (disposed || listeners.Count == 0 || visibility.Hidden) return;
            Interlocked.Exchange(ref wake, 1);
            if (Current is not { Active: true }) Interlocked.Exchange(ref wokeAt, time.GetUtcNow().UtcTicks);
            if (loop is not null) return;
            loop = new CancellationTokenSource();
            _ = RunAsync(loop);
        }
    }

    private void OnProgress(ContextIndex.Core.Indexing.IndexProgress _) => Wake();

    private void OnCompleted(string _) => Wake();

    private async Task RunAsync(CancellationTokenSource owner)
    {
        var cancellationToken = owner.Token;
        try
        {
            await Task.Yield();
            using var timer = new PeriodicTimer(Interval, time);
            while (!cancellationToken.IsCancellationRequested)
            {
                Interlocked.Exchange(ref wake, 0);
                var snapshot = await FetchAsync(cancellationToken);
                // Idle (shown once) or hidden: stop, unless something woke the clock meanwhile.
                if ((snapshot is { Active: false } || visibility.Hidden) && Volatile.Read(ref wake) == 0) break;
                if (!await timer.WaitForNextTickAsync(cancellationToken)) break;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The live model usage clock stopped");
        }
        finally
        {
            var again = false;
            lock (gate)
            {
                if (ReferenceEquals(loop, owner))
                {
                    loop = null;
                    again = !disposed && Volatile.Read(ref wake) == 1 && listeners.Count > 0 && !visibility.Hidden;
                }
            }
            owner.Dispose();
            if (again) Wake();
        }
    }

    private async Task<LiveUsageSnapshot?> FetchAsync(CancellationToken cancellationToken)
    {
        LiveUsageSnapshot snapshot;
        try
        {
            var since = Interlocked.Exchange(ref wokeAt, 0);
            var shared = await service.GetAsync(since == 0 ? null : new DateTimeOffset(since, TimeSpan.Zero), cancellationToken);
            snapshot = shared.VisibleTo(await session.GetScopeAsync(cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The live model usage could not be read");
            return null;
        }
        Current = snapshot;
        Ticks++;
        Action[] targets;
        lock (gate) targets = [.. listeners];
        foreach (var target in targets)
        {
            try { target(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "A live model card failed to update"); }
        }
        return snapshot;
    }

    private void Unsubscribe(Action onUpdate)
    {
        CancellationTokenSource? stop = null;
        lock (gate)
        {
            listeners.Remove(onUpdate);
            if (listeners.Count > 0) return;
            Unhook();
            stop = loop;
            loop = null;
        }
        Cancel(stop);
    }

    private void Unhook()
    {
        if (!hooked) return;
        hooked = false;
        progress.Changed -= OnProgress;
        progress.Completed -= OnCompleted;
        activity.Changed -= Wake;
        visibility.Changed -= Wake;
        if (chat is not null) chat.Changed -= Wake;
    }

    private static void Cancel(CancellationTokenSource? source)
    {
        try { source?.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        CancellationTokenSource? stop;
        lock (gate)
        {
            disposed = true;
            listeners.Clear();
            Unhook();
            stop = loop;
            loop = null;
        }
        Cancel(stop);
    }

    private sealed class Subscription(LiveUsageTicker owner, Action onUpdate) : IDisposable
    {
        private int done;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref done, 1) == 0) owner.Unsubscribe(onUpdate);
        }
    }
}
