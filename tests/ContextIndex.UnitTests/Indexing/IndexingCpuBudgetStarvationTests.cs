// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.CSharp;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Tests.Shared;

namespace ContextIndex.UnitTests.Indexing;

/// <summary>
/// Waiting for the indexing CPU budget never blocks a thread-pool thread (<see cref="IndexingBudgetStarvation"/>): with more concurrent
/// callers than pool threads and the only budget thread handed to an asynchronous holder, the calls still finish. Before the fix every corpus
/// analysis blocked a pool thread for its whole length (Thread.Join on its parallel loop), and these tests hung until the watchdog.
/// </summary>
[Collection(IndexingCpuBudgetCollection.Name)]
public sealed class IndexingCpuBudgetStarvationTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        IndexingCpuBudget.Configure(IndexingCpuBudget.DefaultPercent);
        IndexingCpuBudget.SetProcessorCountForTesting(null);
    }

    [Fact]
    public async Task Awaited_parallel_loops_of_more_runs_than_pool_threads_finish_while_the_budget_is_handed_to_an_asynchronous_holder()
    {
        var items = 0;
        await IndexingBudgetStarvation.AssertNoStarvationAsync(token => IndexingCpuBudget.ParallelForAsync(3, _ => Interlocked.Increment(ref items), token), Ct);
        Assert.Equal(3 * ScarceThreadPool.MaxThreads, items);
    }

    [Fact]
    public async Task Corpus_analyses_of_more_runs_than_pool_threads_finish_while_the_budget_is_handed_to_an_asynchronous_holder()
    {
        SourceFile[] files =
        [
            new("src/Orders/Order.cs", ".cs", "namespace Shop.Orders;\npublic sealed record Order(int Id, decimal Total);\n", SourceKind.Code),
            new("src/Orders/OrderService.cs", ".cs",
                "namespace Shop.Orders;\npublic sealed class OrderService\n{\n    public Order Create(int id) => new(id, 0m);\n}\n", SourceKind.Code),
        ];
        var context = new CorpusContext { ProjectId = "shop", SourceName = "src", SourceKind = SourceKind.Code, DocumentKeyFor = path => "document:src/" + path };
        await IndexingBudgetStarvation.AssertNoStarvationAsync(async token =>
        {
            var results = await new CSharpCorpusAnalyzer().AnalyzeAsync(context, files, token);
            Assert.Equal(files.Select(f => f.RelativePath).Order(), results.Keys.Order());
        }, Ct);
    }

    [Fact]
    public async Task Dedicated_work_runs_off_the_pool_at_normal_priority_and_reports_failures_and_cancellation_as_itself()
    {
        var (pool, priority) = await IndexingCpuBudget.RunDedicatedAsync(
            () => (Thread.CurrentThread.IsThreadPoolThread, Thread.CurrentThread.Priority), "ContextIndex test work", Ct);
        Assert.False(pool);
        Assert.Equal(ThreadPriority.Normal, priority);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            IndexingCpuBudget.RunDedicatedAsync<int>(() => throw new InvalidOperationException("analysis failed"), "ContextIndex test work", Ct));
        Assert.Equal("analysis failed", failure.Message);

        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancel.CancelAsync();
        var started = false;
        var cancelled = IndexingCpuBudget.RunDedicatedAsync(() => started = true, "ContextIndex test work", cancel.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        Assert.True(cancelled.IsCanceled);
        Assert.False(started);
    }

    [Fact]
    public async Task Dedicated_threads_are_reused_and_a_call_never_waits_behind_another()
    {
        // Warm threads: ONNX inference on a fresh thread per call costs far more than on a reused one.
        await IndexingCpuBudget.RunDedicatedAsync(() => 0, "ContextIndex test work", Ct);
        await Task.Delay(20, Ct); // the thread has gone back to waiting for the next call
        var kept = IndexingCpuBudget.DedicatedThreadCount;
        Assert.True(kept >= 1);
        for (var i = 0; i < 10; i++)
        {
            Assert.False(await IndexingCpuBudget.RunDedicatedAsync(() => Thread.CurrentThread.IsThreadPoolThread, "ContextIndex test work", Ct));
            await Task.Delay(20, Ct);
        }
        // Sequential calls take the waiting threads: none is started (threads idle for 30 s end, so the count can only shrink).
        Assert.True(IndexingCpuBudget.DedicatedThreadCount <= kept, $"{IndexingCpuBudget.DedicatedThreadCount} dedicated threads after 10 sequential calls, {kept} before");

        // A call that blocks (as one waiting for the budget) does not hold up the next calls: each gets a thread of its own.
        using var release = new ManualResetEventSlim();
        var blocked = IndexingCpuBudget.RunDedicatedAsync(() => release.Wait(TimeSpan.FromSeconds(30), Ct), "ContextIndex test work", Ct);
        var others = Enumerable.Range(0, 4).Select(_ => IndexingCpuBudget.RunDedicatedAsync(() => Environment.CurrentManagedThreadId, "ContextIndex test work", Ct)).ToArray();
        var finished = await Task.WhenAll(others).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(blocked.IsCompleted);
        release.Set();
        Assert.True(await blocked);
        Assert.Equal(4, finished.Length);
    }

    private static readonly AsyncLocal<object?> CallerState = new();

    [Fact]
    public async Task An_idle_dedicated_thread_keeps_neither_the_execution_context_of_the_call_that_started_it_nor_its_last_work()
    {
        // A thread that waits for the next call must not keep what the caller's asynchronous locals held (in the integration tests: the test,
        // its factory and the whole stopped host) or the closure of the work it ran last.
        var (state, work) = await RunWithCallerStateAsync();
        for (var attempt = 0; attempt < 20 && (state.IsAlive || work.IsAlive); attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            await Task.Delay(50, Ct);
        }
        Assert.True(IndexingCpuBudget.DedicatedThreadCount >= 1);
        Assert.False(state.IsAlive, "The caller's asynchronous local is still reachable from the idle dedicated thread.");
        Assert.False(work.IsAlive, "The last work item is still reachable from the idle dedicated thread.");
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static async Task<(WeakReference State, WeakReference Work)> RunWithCallerStateAsync()
    {
        var state = new object();
        CallerState.Value = state;
        var payload = new object();
        // More concurrent calls than idle threads: at least one thread is started by this caller. Each item still sees the caller's context.
        using var release = new ManualResetEventSlim();
        var calls = Enumerable.Range(0, IndexingCpuBudget.DedicatedThreadCount + 2).Select(_ => IndexingCpuBudget.RunDedicatedAsync(() =>
        {
            release.Wait(TimeSpan.FromSeconds(30));
            GC.KeepAlive(payload);
            return CallerState.Value;
        }, "ContextIndex test work", Ct)).ToArray();
        release.Set();
        Assert.All(await Task.WhenAll(calls), seen => Assert.Same(state, seen));
        await Task.Delay(20, Ct); // the threads have gone back to waiting for the next call
        CallerState.Value = null;
        return (new WeakReference(state), new WeakReference(payload));
    }
}
