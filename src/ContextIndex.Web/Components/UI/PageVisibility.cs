// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using Microsoft.JSInterop;

namespace ContextIndex.Web.Components.UI;

/// <summary>
/// Whether the browser tab of this circuit is hidden (Page Visibility API, see <c>ci.visibility</c> in js/ci.js). Polling
/// views pause while the tab is hidden and refresh as soon as it becomes visible again. Started once by the main layout.
/// </summary>
public sealed class PageVisibility(IJSRuntime js) : IAsyncDisposable
{
    private DotNetObjectReference<PageVisibility>? reference;

    /// <summary>True while the tab is hidden (false until the browser reported otherwise).</summary>
    public bool Hidden { get; private set; }

    /// <summary>Raised when <see cref="Hidden"/> changes (on the JS interop thread; use InvokeAsync in components).</summary>
    public event Action? Changed;

    public async Task StartAsync()
    {
        if (reference is not null) return;
        reference = DotNetObjectReference.Create(this);
        try
        {
            Hidden = await js.InvokeAsync<bool>("ci.visibility.watch", reference);
        }
        catch (JSException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (InvalidOperationException)
        {
            // Prerendering: no JS runtime yet.
            reference.Dispose();
            reference = null;
        }
    }

    [JSInvokable]
    public void SetHidden(bool hidden)
    {
        if (Hidden == hidden) return;
        Hidden = hidden;
        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        if (reference is null) return;
        try
        {
            await js.InvokeVoidAsync("ci.visibility.unwatch");
        }
        catch (JSException)
        {
        }
        catch (JSDisconnectedException)
        {
        }
        catch (InvalidOperationException)
        {
        }
        reference.Dispose();
        reference = null;
    }
}

/// <summary>
/// Repeats an action at an interval while the page is visible (skips ticks while the tab is hidden and runs once as soon as it
/// becomes visible again). The action runs through the component's dispatcher (pass <c>() =&gt; InvokeAsync(LoadAsync)</c>).
/// </summary>
public sealed class Poller : IDisposable
{
    private readonly Func<Task> tick;
    private readonly PageVisibility visibility;
    private readonly TimeProvider time;
    private CancellationTokenSource? loop;
    private TimeSpan interval;
    private int running;

    /// <param name="tick">The repeated action.</param>
    /// <param name="visibility">Whether the tab is hidden.</param>
    /// <param name="time">The clock of the interval (tests); null: the system clock.</param>
    public Poller(Func<Task> tick, PageVisibility visibility, TimeProvider? time = null)
    {
        this.time = time ?? TimeProvider.System;
        this.tick = tick;
        this.visibility = visibility;
        visibility.Changed += OnVisibilityChanged;
    }

    public TimeSpan Interval => interval;

    public bool Active => loop is not null;

    /// <summary>Starts (or restarts with a new interval) the polling loop.</summary>
    public void Start(TimeSpan every)
    {
        Stop();
        interval = every < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : every;
        loop = new CancellationTokenSource();
        _ = RunAsync(interval, loop.Token);
    }

    public void Stop()
    {
        loop?.Cancel();
        loop?.Dispose();
        loop = null;
    }

    private async Task RunAsync(TimeSpan every, CancellationToken cancellationToken)
    {
        try
        {
            using var timer = new PeriodicTimer(every, time);
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                if (!visibility.Hidden) await TickAsync();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task TickAsync()
    {
        // One tick at a time: a slow query is not stacked up by the next tick.
        if (Interlocked.Exchange(ref running, 1) == 1) return;
        try
        {
            await tick();
        }
        catch (ObjectDisposedException)
        {
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            Volatile.Write(ref running, 0);
        }
    }

    private void OnVisibilityChanged()
    {
        if (!visibility.Hidden && loop is not null) _ = TickAsync();
    }

    public void Dispose()
    {
        visibility.Changed -= OnVisibilityChanged;
        Stop();
    }
}
