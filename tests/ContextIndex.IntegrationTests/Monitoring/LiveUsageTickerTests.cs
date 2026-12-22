// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Security.Claims;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.LiveUsage;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Web.Components.Shared.LiveUsage;
using ContextIndex.Web.Components.UI;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>
/// The one clock of the live model cards per circuit: one fetch for all cards per tick; nothing while no card is shown; the idle state once,
/// then quiet; woken by indexing progress, an embedding call or the tab becoming visible; stopped while the tab is hidden and when the last
/// card goes away.
/// </summary>
public sealed class LiveUsageTickerTests
{
    private sealed class NoJs : IJSRuntime
    {
        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => ValueTask.FromResult(default(TValue)!);

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => ValueTask.FromResult(default(TValue)!);
    }

    private sealed class SignedIn : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver(Func<AccessScope> caller) : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(caller());
    }

    [Fact]
    public void A_snapshot_names_only_the_projects_the_caller_may_read()
    {
        var indexing = new LiveIndexing { Runs = 2, ProjectIds = ["alpha", "secret-project"] };
        var snapshot = new LiveUsageSnapshot
        {
            Indexing = indexing,
            Embeddings = [new LiveEmbeddingUsage { ProfileId = "default", DisplayName = "Default", Indexing = indexing, Device = new LiveDevice { Kind = LiveDeviceKinds.Cpu } }],
        };
        var seen = snapshot.VisibleTo(new AccessScope { IsAuthenticated = true, DisplayName = "reader", ReadableProjects = new HashSet<string> { "alpha" } });
        Assert.Equal(["alpha"], seen.Indexing.ProjectIds);
        Assert.Equal(["alpha"], Assert.Single(seen.Embeddings).Indexing.ProjectIds);
        Assert.Equal(2, seen.Indexing.Runs);
    }

    private static async Task EventuallyAsync(Func<bool> condition, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(15);
        while (!condition())
        {
            if (DateTime.UtcNow > until) Assert.Fail("Timed out: " + what);
            await Task.Delay(50);
        }
    }

    [Fact]
    public async Task The_clock_ticks_only_while_a_model_is_in_use_a_card_is_shown_and_the_tab_is_visible()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await env.CreateProjectAsync("alpha");
        var progress = env.Services.GetRequiredService<IIndexProgressTracker>();
        var activity = env.Services.GetRequiredService<EmbeddingActivity>();
        var visibility = new PageVisibility(new NoJs());
        var caller = AccessScope.LocalAdministrator("ui");
        using var session = new UiSession(new SignedIn(), new Resolver(() => caller));
        using var ticker = new LiveUsageTicker(env.Services.GetRequiredService<ModelLiveUsageService>(), visibility, progress, activity,
            session, NullLogger<LiveUsageTicker>.Instance);

        // No card: no fetch at all.
        ticker.Wake();
        await Task.Delay(300);
        Assert.Equal(0, ticker.Ticks);

        // Two cards, everything idle: one fetch shows the idle state to both, then the clock stops.
        var updates = new int[2];
        using var first = ticker.Subscribe(() => Interlocked.Increment(ref updates[0]));
        using var second = ticker.Subscribe(() => Interlocked.Increment(ref updates[1]));
        await EventuallyAsync(() => ticker.Ticks >= 1 && !ticker.Running, "the idle state is fetched and the clock stops");
        // The second card's wake can arrive while the first fetch ends: the clock then runs once more (one more idle fetch). Measure once it has
        // stayed stopped.
        await Task.Delay(1500);
        await EventuallyAsync(() => !ticker.Running, "the clock stops after the idle state");
        var idleTicks = ticker.Ticks;
        Assert.InRange(idleTicks, 1, 2);
        Assert.False(ticker.Current!.Active);
        await Task.Delay(1500);
        Assert.Equal(idleTicks, ticker.Ticks);
        Assert.Equal(updates[0], updates[1]);

        // An indexing run starts: the progress wakes the clock, which keeps ticking about once a second.
        progress.Report(new IndexProgress { RunId = Guid.NewGuid(), ProjectId = "alpha", Phase = IndexPhases.Indexing, FilesTotal = 10, FilesProcessed = 1, StartedAt = DateTimeOffset.UtcNow });
        await EventuallyAsync(() => ticker.Current?.Active == true && ticker.Running, "the clock runs while indexing");
        // Measured against the time that really passed: a loaded machine delays the ticks, it must not fail the test.
        var running = ticker.Ticks;
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        await EventuallyAsync(() => ticker.Ticks - running >= 2, "the clock keeps ticking while indexing");
        Assert.True(ticker.Ticks - running <= elapsed.Elapsed.TotalSeconds + 2, $"about once a second: {ticker.Ticks - running} ticks in {elapsed.Elapsed.TotalSeconds:0.0} s");
        Assert.True(Assert.Single(ticker.Current!.Embeddings).Indexing.Running);

        // The tab is hidden: the clock stops; visible again: it runs at once.
        visibility.SetHidden(true);
        await EventuallyAsync(() => !ticker.Running, "the clock stops while the tab is hidden");
        var hidden = ticker.Ticks;
        await Task.Delay(1500);
        Assert.Equal(hidden, ticker.Ticks);
        visibility.SetHidden(false);
        await EventuallyAsync(() => ticker.Ticks > hidden && ticker.Running, "the clock runs again when the tab is visible");

        // The run ends: the idle state is shown once more, then the clock stops.
        progress.Complete("alpha");
        await EventuallyAsync(() => ticker.Current?.Active == false && !ticker.Running, "the clock stops when everything is idle");

        // An embedding call (a search query) wakes it as well.
        var before = ticker.Ticks;
        activity.Begin("default", Core.Plugins.EmbeddingPurpose.Query).Dispose();
        await EventuallyAsync(() => ticker.Ticks > before, "a search query wakes the clock");

        // The last card goes away: the clock stops and nothing is fetched any more.
        first.Dispose();
        second.Dispose();
        await EventuallyAsync(() => !ticker.Running, "the clock stops without cards");
        var gone = ticker.Ticks;
        progress.Report(new IndexProgress { RunId = Guid.NewGuid(), ProjectId = "alpha", Phase = IndexPhases.Indexing, StartedAt = DateTimeOffset.UtcNow });
        await Task.Delay(1500);
        Assert.Equal(gone, ticker.Ticks);
        progress.Complete("alpha");
    }
}
