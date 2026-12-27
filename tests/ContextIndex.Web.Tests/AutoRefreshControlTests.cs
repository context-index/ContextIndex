// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Components.UI;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>A clock that only moves when the test advances it, and tells how many timers are still alive.</summary>
internal sealed class ManualTimers : TimeProvider
{
    private readonly Lock gate = new();
    private readonly List<Timer> timers = [];
    private TimeSpan now;

    public int Active
    {
        get { lock (gate) return timers.Count; }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new Timer(this, callback, state);
        timer.Change(dueTime, period);
        lock (gate) timers.Add(timer);
        return timer;
    }

    public void Advance(TimeSpan by)
    {
        List<Timer> due;
        lock (gate)
        {
            now += by;
            due = timers.Where(t => t.Due <= now).ToList();
            foreach (var timer in due) timer.Due = now + timer.Period;
        }
        foreach (var timer in due) timer.Fire();
    }

    private sealed class Timer(ManualTimers owner, TimerCallback callback, object? state) : ITimer
    {
        public TimeSpan Due;
        public TimeSpan Period;

        public void Fire() => callback(state);

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            Due = owner.now + dueTime;
            Period = period;
            return true;
        }

        public void Dispose()
        {
            lock (owner.gate) owner.timers.Remove(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

public sealed class AutoRefreshControlTests : IAsyncDisposable
{
    private const string Key = "ci-test-auto-refresh:user";
    private readonly BunitContext context = TestHost.Create();
    private readonly ManualTimers clock = new();
    private int refreshes;

    public AutoRefreshControlTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddSingleton<TimeProvider>(clock);
        context.Services.AddScoped<PageVisibility>();
    }

    public ValueTask DisposeAsync() => context.DisposeAsync();

    [Fact]
    public void It_is_off_until_the_user_turns_it_on()
    {
        var cut = Render();

        Assert.False(cut.Find("input[role=switch]").HasAttribute("checked"));
        Assert.Empty(cut.FindAll("select"));
        Assert.Equal(0, clock.Active);
        clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(0, refreshes);
    }

    [Fact]
    public async Task It_refreshes_on_the_chosen_interval_and_stops_completely_when_the_page_is_left()
    {
        var cut = Render();
        cut.Find("input[role=switch]").Change(true);
        Assert.Equal(["5", "10", "20", "50"], cut.FindAll("option").Select(o => o.GetAttribute("value")));
        context.JSInterop.VerifyInvoke("localStorage.setItem");

        clock.Advance(TimeSpan.FromSeconds(10));
        cut.WaitForAssertion(() => Assert.Equal(1, Volatile.Read(ref refreshes)));
        cut.Find("select").Change("5");
        cut.WaitForAssertion(() => Assert.Equal(1, clock.Active));
        clock.Advance(TimeSpan.FromSeconds(5));
        cut.WaitForAssertion(() => Assert.Equal(2, Volatile.Read(ref refreshes)));

        await context.DisposeComponentsAsync();

        Assert.True(SpinWait.SpinUntil(() => clock.Active == 0, TestHost.Wait), "The timer is still alive after the page was left");
        clock.Advance(TimeSpan.FromHours(1));
        await Task.Delay(100, Xunit.TestContext.Current.CancellationToken);
        Assert.Equal(2, refreshes);
    }

    [Fact]
    public void Turning_it_off_stops_the_clock()
    {
        var cut = Render();
        cut.Find("input[role=switch]").Change(true);
        cut.Find("input[role=switch]").Change(false);

        Assert.True(SpinWait.SpinUntil(() => clock.Active == 0, TestHost.Wait));
        Assert.Empty(cut.FindAll("select"));
        Assert.Equal("off:10", context.JSInterop.Invocations["localStorage.setItem"].Last().Arguments[1]);
    }

    [Theory]
    [InlineData("on:20", true, "20")]
    [InlineData("on:1", true, "10")]
    [InlineData("off:50", false, null)]
    [InlineData("nonsense", false, null)]
    public void The_stored_choice_is_restored_and_only_offered_intervals_count(string stored, bool on, string? interval)
    {
        context.JSInterop.Setup<string?>("localStorage.getItem", Key).SetResult(stored);
        var cut = Render();

        cut.WaitForAssertion(() => Assert.Equal(on, cut.Find("input[role=switch]").HasAttribute("checked")));
        Assert.Equal(on ? 1 : 0, clock.Active);
        if (interval is not null) Assert.Equal(interval, cut.Find("option[selected]").GetAttribute("value"));
    }

    [Fact]
    public async Task No_clock_starts_when_the_page_was_left_before_the_browser_answered()
    {
        var read = context.JSInterop.Setup<string?>("localStorage.getItem", Key);
        var cut = Render();

        await context.DisposeComponentsAsync();
        read.SetResult("on:5");
        await Task.Delay(100, Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(0, clock.Active);
    }

    private IRenderedComponent<AutoRefreshControl> Render() => context.Render<AutoRefreshControl>(p => p
        .Add(c => c.OnRefresh, () =>
        {
            Interlocked.Increment(ref refreshes);
            return Task.CompletedTask;
        })
        .Add(c => c.StorageKey, Key));
}
