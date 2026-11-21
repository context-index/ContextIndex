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
        var busy = 0;
        var maximum = 0;
        void Item(int _)
        {
            var now = Interlocked.Increment(ref busy);
            InterlockedMax(ref maximum, now);
            Thread.SpinWait(20_000);
            Interlocked.Decrement(ref busy);
        }

        // Three "runs" at once, each asking for as many threads as the budget allows.
        var runs = Enumerable.Range(0, 3).Select(_ => Task.Factory.StartNew(() => IndexingCpuBudget.ParallelFor(300, Item, Ct),
            Ct, TaskCreationOptions.LongRunning, TaskScheduler.Default)).ToArray();
        await Task.WhenAll(runs);

        Assert.InRange(maximum, 2, 4);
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
