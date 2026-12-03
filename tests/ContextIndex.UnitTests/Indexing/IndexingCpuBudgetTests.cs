// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Indexing;

namespace ContextIndex.UnitTests.Indexing;

/// <summary>
/// The process-wide indexing CPU budget: all indexing work together (several runs, parallel loops, embedding workers, per-file
/// work) never keeps more threads busy than the configured share of the logical processors.
/// </summary>
[Collection(IndexingCpuBudgetCollection.Name)]
public sealed class IndexingCpuBudgetTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        IndexingCpuBudget.Configure(IndexingCpuBudget.DefaultPercent);
        IndexingCpuBudget.SetProcessorCountForTesting(null);
    }

    [Theory]
    [InlineData(50, 24, 12)]
    [InlineData(30, 24, 7)]
    [InlineData(100, 8, 8)]
    [InlineData(10, 4, 1)]
    [InlineData(5, 24, 2)] // clamped to 10 %
    [InlineData(150, 6, 6)] // clamped to 100 %
    public void Threads_are_the_share_of_the_logical_processors_and_at_least_one(int percent, int processors, int expected) =>
        Assert.Equal(expected, IndexingCpuBudget.ThreadsFor(percent, processors));

    [Fact]
    public async Task Concurrent_parallel_loops_of_several_runs_share_the_budget()
    {
        IndexingCpuBudget.SetProcessorCountForTesting(8);
        IndexingCpuBudget.Configure(50); // 4 threads
        Assert.Equal(0, IndexingCpuBudget.Active); // no permit leaked by an earlier test
        IndexingCpuBudget.ResetPeak();
        var busy = 0;
        var maximum = 0;
        var done = 0;
        // The workers run at below-normal priority (by design). The previous version of this test spun for a fixed time per
        // item and expected at least two items to overlap by chance; on a host whose processors are all busy with normal-priority
        // work (parallel builds and test runs), below-normal threads are starved and ran one at a time, so it saw 1 and failed
        // although the budget was correct. Now the first items hold their permits until the budget is completely in use, so
        // "the runs together fill the budget" is proven deterministically, and the items keep overlapping afterwards, so a
        // budget that let more than four items run at once would show up as a maximum above four.
        using var full = new ManualResetEventSlim();
        var filled = true;
        void Item(int _)
        {
            var now = Interlocked.Increment(ref busy);
            InterlockedMax(ref maximum, now);
            if (now >= 4) full.Set();
            if (!full.Wait(TimeSpan.FromSeconds(60), Ct))
            {
                Volatile.Write(ref filled, false);
                full.Set(); // fail once, not once per item
            }
            Thread.Sleep(1);
            Interlocked.Decrement(ref busy);
            Interlocked.Increment(ref done);
        }

        // Three "runs" at once, each asking for as many threads as the budget allows (12 worker threads for 4 slots).
        var runs = Enumerable.Range(0, 3).Select(_ => Task.Factory.StartNew(() => IndexingCpuBudget.ParallelFor(100, Item, Ct),
            Ct, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        await Task.WhenAll(runs);

        Assert.True(Volatile.Read(ref filled), "the three runs together never had all four budget threads busy");
        Assert.Equal(300, done);
        Assert.Equal(4, maximum); // the whole budget is used and never exceeded
        Assert.Equal(4, IndexingCpuBudget.Peak);
        Assert.Equal(0, IndexingCpuBudget.Active);
    }

    [Fact]
    public async Task Per_file_work_and_parallel_loops_share_the_same_slots()
    {
        IndexingCpuBudget.SetProcessorCountForTesting(4);
        IndexingCpuBudget.Configure(50); // 2 threads
        IndexingCpuBudget.ResetPeak();
        using var held = await IndexingCpuBudget.AcquireAsync(Ct); // an indexing run analyzing a file
        var seen = new ConcurrentBag<int>();
        IndexingCpuBudget.ParallelFor(50, _ =>
        {
            seen.Add(IndexingCpuBudget.Active);
            Thread.SpinWait(5_000);
        }, Ct);
        Assert.Equal(50, seen.Count);
        Assert.All(seen, active => Assert.InRange(active, 1, 2));
        Assert.True(IndexingCpuBudget.Peak <= 2);
    }

    [Fact]
    public async Task Waiters_are_served_in_order_cancellable_and_released_when_the_budget_grows()
    {
        IndexingCpuBudget.SetProcessorCountForTesting(10);
        IndexingCpuBudget.Configure(10); // 1 thread
        var first = await IndexingCpuBudget.AcquireAsync(Ct);
        var second = IndexingCpuBudget.AcquireAsync(Ct).AsTask();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var cancelled = IndexingCpuBudget.AcquireAsync(cancel.Token).AsTask();
        var third = IndexingCpuBudget.AcquireAsync(Ct).AsTask();
        Assert.False(second.IsCompleted);

        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        first.Dispose();
        using var secondPermit = await second.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.False(third.IsCompleted);

        IndexingCpuBudget.Configure(20); // 2 threads: the next waiter starts without a release
        using var thirdPermit = await third.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(2, IndexingCpuBudget.Active);
        first.Dispose(); // disposing twice releases once
        Assert.Equal(2, IndexingCpuBudget.Active);
    }

    [Fact]
    public void Parallel_loops_run_on_dedicated_below_normal_threads_and_rethrow_the_first_failure()
    {
        var seen = new ConcurrentBag<(bool Pool, ThreadPriority Priority)>();
        IndexingCpuBudget.ParallelFor(20, _ => seen.Add((Thread.CurrentThread.IsThreadPoolThread, Thread.CurrentThread.Priority)), Ct);
        Assert.Equal(20, seen.Count);
        Assert.All(seen, s => Assert.False(s.Pool));
        if (OperatingSystem.IsWindows()) Assert.All(seen, s => Assert.Equal(ThreadPriority.BelowNormal, s.Priority));

        var ex = Assert.Throws<InvalidOperationException>(() => IndexingCpuBudget.ParallelFor(20, i =>
        {
            if (i == 3) throw new InvalidOperationException("analysis failed");
        }, Ct));
        Assert.Equal("analysis failed", ex.Message);
        Assert.Equal(0, IndexingCpuBudget.Active);
    }

    [Fact]
    public void A_cancelled_parallel_loop_stops_and_throws_cancellation()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var done = 0;
        Assert.ThrowsAny<OperationCanceledException>(() => IndexingCpuBudget.ParallelFor(10_000, i =>
        {
            if (Interlocked.Increment(ref done) == 10) cancel.Cancel();
            Thread.SpinWait(1_000);
        }, cancel.Token));
        Assert.True(done < 10_000);
        Assert.Equal(0, IndexingCpuBudget.Active);
    }

    [Fact]
    public async Task Work_awaited_under_a_permit_keeps_the_slot_while_it_computes_and_hands_it_on_while_it_waits()
    {
        IndexingCpuBudget.SetProcessorCountForTesting(2);
        IndexingCpuBudget.Configure(50); // 1 thread, as on a two-processor runner
        IndexingCpuBudget.SetWaitingGraceForTesting(TimeSpan.FromMilliseconds(200));
        try
        {
            // Work that finishes within the grace keeps the slot: the next file still waits.
            using (var file = await IndexingCpuBudget.AcquireAsync(Ct))
            {
                var next = IndexingCpuBudget.AcquireAsync(Ct).AsTask();
                Assert.Equal(7, await file.AwaitAsync(() => Task.Run(() => 7, Ct), Ct));
                Assert.Equal(1, IndexingCpuBudget.Active);
                Assert.False(next.IsCompleted);
                file.Dispose();
                (await next.WaitAsync(TimeSpan.FromSeconds(10), Ct)).Dispose();
            }
            Assert.Equal(0, IndexingCpuBudget.Active);

            // Work that waits hands the slot on to the next file and takes it again, in turn, before the caller continues.
            var waits = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var file = await IndexingCpuBudget.AcquireAsync(Ct))
            {
                var awaiting = file.AwaitAsync(() => waits.Task, Ct);
                using var next = await IndexingCpuBudget.AcquireAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);
                Assert.Equal(1, IndexingCpuBudget.Active);
                waits.SetResult(42);
                await Task.Delay(300, Ct);
                Assert.False(awaiting.IsCompleted); // the next file holds the slot
                next.Dispose();
                Assert.Equal(42, await awaiting.WaitAsync(TimeSpan.FromSeconds(10), Ct));
                Assert.Equal(1, IndexingCpuBudget.Active);
            }
            Assert.Equal(0, IndexingCpuBudget.Active);

            // A failure after the slot was handed on is rethrown as itself; the permit holds nothing then.
            var fails = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var file = await IndexingCpuBudget.AcquireAsync(Ct))
            {
                var awaiting = file.AwaitAsync(() => fails.Task, Ct);
                await WaitUntilAsync(() => IndexingCpuBudget.Active == 0);
                fails.SetException(new InvalidOperationException("analyzer failed"));
                var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => awaiting);
                Assert.Equal("analyzer failed", ex.Message);
            }
            Assert.Equal(0, IndexingCpuBudget.Active);

            // Cancelled while it waits to take the slot again: the permit holds nothing and the slot is not lost.
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            var cancelled = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (var file = await IndexingCpuBudget.AcquireAsync(Ct))
            {
                var awaiting = file.AwaitAsync(() => cancelled.Task, cancel.Token);
                using var other = await IndexingCpuBudget.AcquireAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);
                cancelled.SetResult(1);
                await cancel.CancelAsync();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => awaiting);
                Assert.Equal(1, IndexingCpuBudget.Active);
            }
            Assert.Equal(0, IndexingCpuBudget.Active);
        }
        finally
        {
            IndexingCpuBudget.SetWaitingGraceForTesting(null);
        }
    }

    [Fact]
    public async Task Work_awaited_under_a_permit_that_keeps_computing_past_the_grace_keeps_the_slot()
    {
        Assert.SkipUnless(IndexingCpuBudget.MeasuresAwaitedWork, "no per-thread CPU clock on this platform: the time alone decides");
        IndexingCpuBudget.SetProcessorCountForTesting(2);
        IndexingCpuBudget.Configure(50); // 1 thread
        IndexingCpuBudget.SetWaitingGraceForTesting(TimeSpan.FromMilliseconds(300));
        try
        {
            // CPU-bound work for ten grace periods (a big file's analysis): the next file waits the whole time.
            using (var file = await IndexingCpuBudget.AcquireAsync(Ct))
            {
                var next = IndexingCpuBudget.AcquireAsync(Ct).AsTask();
                var computing = file.AwaitAsync(() => Task.Run(() => Spin(TimeSpan.FromSeconds(3)), Ct), Ct);
                while (!computing.IsCompleted)
                {
                    Assert.False(next.IsCompleted, "the slot was handed on while the awaited work computed");
                    Assert.Equal(1, IndexingCpuBudget.Active);
                    await Task.Delay(50, Ct);
                }
                Assert.True(await computing > 0);
                Assert.False(next.IsCompleted);
                file.Dispose();
                (await next.WaitAsync(TimeSpan.FromSeconds(10), Ct)).Dispose();
            }
            Assert.Equal(0, IndexingCpuBudget.Active);

            // CPU work in the continuations of the started method (not in a task of its own) is measured as well.
            using (var file = await IndexingCpuBudget.AcquireAsync(Ct))
            {
                var next = IndexingCpuBudget.AcquireAsync(Ct).AsTask();
                var computing = Task.Run(() => file.AwaitAsync(async () =>
                {
                    await Task.Yield();
                    return Spin(TimeSpan.FromSeconds(2));
                }, Ct), Ct);
                while (!computing.IsCompleted)
                {
                    Assert.False(next.IsCompleted, "the slot was handed on while the awaited work computed");
                    await Task.Delay(50, Ct);
                }
                await computing;
                file.Dispose();
                (await next.WaitAsync(TimeSpan.FromSeconds(10), Ct)).Dispose();
            }
            Assert.Equal(0, IndexingCpuBudget.Active);
        }
        finally
        {
            IndexingCpuBudget.SetWaitingGraceForTesting(null);
        }
    }

    [Fact]
    public async Task Work_awaited_under_a_permit_takes_its_slot_again_when_it_computes_after_a_wait()
    {
        Assert.SkipUnless(IndexingCpuBudget.MeasuresAwaitedWork, "no per-thread CPU clock on this platform: the time alone decides");
        IndexingCpuBudget.SetProcessorCountForTesting(2);
        IndexingCpuBudget.Configure(50); // 1 thread
        IndexingCpuBudget.SetWaitingGraceForTesting(TimeSpan.FromMilliseconds(300));
        try
        {
            var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var spinning = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stop = new CancellationTokenSource();
            using (var file = await IndexingCpuBudget.AcquireAsync(Ct))
            {
                // Waits first (the slot is handed on), then computes until stopped.
                var awaiting = file.AwaitAsync(async () =>
                {
                    await resume.Task;
                    spinning.TrySetResult();
                    var spun = 0L;
                    while (!stop.IsCancellationRequested) spun += Spin(TimeSpan.FromMilliseconds(20));
                    return spun;
                }, Ct);
                var other = await IndexingCpuBudget.AcquireAsync(Ct).AsTask().WaitAsync(TimeSpan.FromSeconds(10), Ct);
                Assert.Equal(1, IndexingCpuBudget.Active);
                resume.SetResult();
                await spinning.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
                // Computing again: the permit queues for its slot within a grace period or two.
                await WaitUntilAsync(() => IndexingCpuBudget.Waiting == 1);
                other.Dispose();
                await WaitUntilAsync(() => IndexingCpuBudget.Waiting == 0);
                Assert.Equal(1, IndexingCpuBudget.Active);
                // It holds the slot again while it computes: the next one waits.
                var next = IndexingCpuBudget.AcquireAsync(Ct).AsTask();
                await Task.Delay(1000, Ct);
                Assert.False(next.IsCompleted, "the slot was handed on while the awaited work computed");
                await stop.CancelAsync();
                Assert.True(await awaiting.WaitAsync(TimeSpan.FromSeconds(10), Ct) >= 0);
                Assert.Equal(1, IndexingCpuBudget.Active);
                file.Dispose();
                (await next.WaitAsync(TimeSpan.FromSeconds(10), Ct)).Dispose();
            }
            Assert.Equal(0, IndexingCpuBudget.Active);
        }
        finally
        {
            IndexingCpuBudget.SetWaitingGraceForTesting(null);
        }
    }

    /// <summary>Computes (no waiting) for the given time; returns the iterations.</summary>
    private static long Spin(TimeSpan duration)
    {
        var until = System.Diagnostics.Stopwatch.GetTimestamp() + (long)(duration.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
        long n = 0;
        var x = 1.0;
        while (System.Diagnostics.Stopwatch.GetTimestamp() < until)
        {
            for (var i = 0; i < 1000; i++) x = Math.Sqrt(x + i);
            n++;
        }
        return n + (x < 0 ? 1 : 0);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "the condition was not met within 10 s");
            await Task.Delay(10, Ct);
        }
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current) { }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class IndexingCpuBudgetCollection
{
    public const string Name = "Indexing CPU budget (process-wide state, not parallel)";
}
