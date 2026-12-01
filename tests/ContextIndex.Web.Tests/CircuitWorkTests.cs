// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Claims;
using ContextIndex.Core.Security;
using ContextIndex.Web.Components.Shared;
using ContextIndex.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Tests;

/// <summary>
/// Page work never runs on the circuit's dispatcher: a query that blocks synchronously (Microsoft.Data.Sqlite executes "async"
/// commands synchronously, ONNX loads and infers synchronously) must not hold back renders, navigation or disposal. Before
/// the fix, navigating away while a search loaded vectors or a page recomputed statistics waited for that work (up to ~30 s).
/// </summary>
public sealed class CircuitWorkTests : IAsyncDisposable
{
    /// <summary>
    /// Upper bound for waits that only guard against a hang. The proof that nothing waited for the work is not a wall-clock budget (which
    /// failed under the load of the full test run) but that it happened while the work was still blocked: <see cref="BlockingWork"/> only
    /// finishes when the test releases it.
    /// </summary>
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(30);
    private readonly BunitContext context = TestHost.Create();
    private readonly InteractiveOperationLimiter limiter = new(new RateLimiting.Settings(10, TimeSpan.FromMinutes(1), 60, 10, 10, InteractiveConcurrency: 1));

    private sealed class Anonymous : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(new ClaimsPrincipal()));
    }

    private sealed class Resolver : IAccessScopeResolver
    {
        public Task<AccessScope> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken) => Task.FromResult(AccessScope.LocalAdministrator("ui"));
    }

    /// <summary>Synchronous work standing in for a running SQLite statement: blocks its thread until released.</summary>
    public sealed class BlockingWork : IDisposable
    {
        private readonly ManualResetEventSlim release = new(false);
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Started => started.Task;
        public Task Finished => finished.Task;
        public int? ThreadId { get; private set; }
        public bool OnThreadPool { get; private set; }

        public int Run()
        {
            ThreadId = Environment.CurrentManagedThreadId;
            OnThreadPool = Thread.CurrentThread.IsThreadPoolThread;
            started.TrySetResult();
            // Far beyond every wait of the tests: the work never finishes on its own while a test still relies on it being blocked.
            release.Wait(TimeSpan.FromMinutes(5));
            finished.TrySetResult();
            return 42;
        }

        public void Release() => release.Set();

        public void Dispose()
        {
            release.Set();
            release.Dispose();
        }
    }

    /// <summary>A page that loads its data with <see cref="AppComponentBase.QueryAsync{T}"/> when it is initialized.</summary>
    public sealed class LoadingPage : AppComponentBase
    {
        [Parameter] public BlockingWork Work { get; set; } = default!;

        private int? value;
        private bool loading = true;

        protected override async Task OnInitializedAsync()
        {
            await TryAsync(async () => value = await QueryAsync((_, _, _) => Task.FromResult(Work.Run())));
            loading = false;
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "p");
            builder.AddAttribute(1, "id", "state");
            builder.AddContent(2, loading ? "loading" : $"value {value}");
            builder.CloseElement();
        }
    }

    public CircuitWorkTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
        context.Services.AddLogging();
        context.Services.AddScoped(_ => new UiSession(new Anonymous(), new Resolver()));
        context.Services.AddSingleton(limiter);
    }

    public async ValueTask DisposeAsync()
    {
        await context.DisposeAsync();
        limiter.Dispose();
    }

    [Fact]
    public async Task A_page_whose_query_blocks_synchronously_renders_at_once_and_keeps_the_dispatcher_free()
    {
        using var work = new BlockingWork();
        var render = Task.Run(() => context.Render<LoadingPage>(p => p.Add(c => c.Work, work)));
        // The first render (loading state) is not held back by the blocked query: it completes while the work is still blocked.
        var cut = await render.WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);
        await work.Started.WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);
        Assert.Contains(">loading<", cut.Markup, StringComparison.Ordinal);
        Assert.False(work.Finished.IsCompleted);

        // Other circuit events (clicks, navigation, live updates) are processed while the query runs.
        await cut.InvokeAsync(() => { }).WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);
        Assert.False(work.Finished.IsCompleted, "The dispatcher event ran only after the work had finished.");

        work.Release();
        cut.WaitForAssertion(() => Assert.Contains(">value 42<", cut.Markup, StringComparison.Ordinal), Generous);
    }

    [Fact]
    public async Task Leaving_a_page_with_a_running_query_does_not_wait_for_it_and_the_work_releases_its_slot_when_done()
    {
        using var work = new BlockingWork();
        var render = Task.Run(() => context.Render<LoadingPage>(p => p.Add(c => c.Work, work)));
        await render.WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);
        await work.Started.WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);

        // Navigation away disposes the page without waiting for the query (it completes while the work is still blocked); the abandoned
        // query is no error.
        await context.DisposeComponentsAsync().WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);
        Assert.False(work.Finished.IsCompleted, "Disposing the page waited for the work.");

        // The next page's query waits for the user's slot (concurrency 1 here) without blocking, and runs once the
        // abandoned work has finished in the background.
        using var next = new BlockingWork();
        next.Release();
        var nextRender = Task.Run(() => context.Render<LoadingPage>(p => p.Add(c => c.Work, next)));
        var cut = await nextRender.WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);
        Assert.Contains(">loading<", cut.Markup, StringComparison.Ordinal);
        Assert.False(next.Started.IsCompleted);
        work.Release();
        await work.Finished.WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);
        cut.WaitForAssertion(() => Assert.Contains(">value 42<", cut.Markup, StringComparison.Ordinal), Generous);
    }

    [Fact]
    public async Task CircuitWork_runs_on_the_thread_pool_and_stops_waiting_when_aborted()
    {
        using var work = new BlockingWork();
        using var aborted = new CancellationTokenSource();
        var running = CircuitWork.RunAsync(_ => Task.FromResult(work.Run()), aborted.Token);
        // RunAsync returned while the work is still blocked, so the work did not run inline on the caller; it runs on the thread pool. (Comparing
        // thread ids is not reliable: the test itself runs on the pool, and its thread may pick up the work item after the test awaits.)
        await work.Started.WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);
        Assert.True(work.OnThreadPool);
        Assert.False(running.IsCompleted);

        await aborted.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken));
        Assert.False(work.Finished.IsCompleted);
        work.Release();
        await work.Finished.WaitAsync(Generous, Xunit.TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task CircuitWork_returns_results_and_failures_of_completed_work()
    {
        Assert.Equal(7, await CircuitWork.RunAsync(_ => Task.FromResult(7), CancellationToken.None));
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CircuitWork.RunAsync(_ => Task.FromException(new InvalidOperationException("boom")), CancellationToken.None));
        Assert.Equal("boom", failure.Message);
    }
}
