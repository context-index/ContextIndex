// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Tests.Shared;

/// <summary>
/// Caps the process's thread pool at the processor count (the lowest maximum the runtime accepts) for one test, so the pool cannot add the
/// threads it would otherwise add while threads block: as on a two-processor CI runner whose processors are busy, where the pool grows by
/// one thread every few seconds at best. Code that blocks one thread-pool thread per concurrent call while it waits for work that needs a
/// pool thread to finish (an asynchronous permit holder of the indexing CPU budget) then hangs reliably instead of passing by luck.
/// </summary>
/// <remarks>
/// A watchdog on a dedicated thread (timers run on the pool) cancels <see cref="Token"/> after the time limit, so a regression fails the
/// test instead of hanging the run. Only for tests in a collection that never runs in parallel with other tests.
/// </remarks>
public sealed class ScarceThreadPool : IDisposable
{
    private readonly int previousMinWorkers;
    private readonly int previousMinIo;
    private readonly int previousMaxWorkers;
    private readonly int previousMaxIo;
    private readonly CancellationTokenSource cancel;
    private readonly ManualResetEventSlim stop = new();
    private readonly Thread watchdog;
    private volatile bool timedOut;

    public ScarceThreadPool(TimeSpan limit, CancellationToken cancellationToken)
    {
        ThreadPool.GetMinThreads(out this.previousMinWorkers, out this.previousMinIo);
        ThreadPool.GetMaxThreads(out this.previousMaxWorkers, out this.previousMaxIo);
        // A test host can configure a worker minimum above the runner's processor count.
        if (!ThreadPool.SetMinThreads(Math.Min(this.previousMinWorkers, MaxThreads), this.previousMinIo))
            throw new InvalidOperationException("The thread pool minimum could not be lowered for the starvation test.");
        if (!ThreadPool.SetMaxThreads(MaxThreads, this.previousMaxIo))
        {
            ThreadPool.SetMinThreads(this.previousMinWorkers, this.previousMinIo);
            throw new InvalidOperationException("The thread pool maximum could not be lowered to the processor count.");
        }
        cancel = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        watchdog = new Thread(() =>
        {
            if (stop.Wait(limit)) return;
            timedOut = true;
            cancel.Cancel();
        })
        {
            IsBackground = true, Name = "Scarce thread pool watchdog",
        };
        watchdog.Start();
    }

    /// <summary>The thread-pool threads the test may block at most: one per processor.</summary>
    public static int MaxThreads => Environment.ProcessorCount;

    /// <summary>Cancelled when the time limit has passed (or the test is cancelled).</summary>
    public CancellationToken Token => cancel.Token;

    /// <summary>True when the watchdog had to cancel the scenario: something blocked the pool until the time limit.</summary>
    public bool TimedOut => timedOut;

    public void Dispose()
    {
        stop.Set();
        watchdog.Join();
        ThreadPool.SetMaxThreads(this.previousMaxWorkers, this.previousMaxIo);
        ThreadPool.SetMinThreads(this.previousMinWorkers, this.previousMinIo);
        cancel.Dispose();
        stop.Dispose();
    }
}

/// <summary>
/// The CI stall on two-processor runners: the indexing CPU budget is one thread there, and the thread pool starts with two. A file of one
/// run holds the only budget thread while the next file of another run waits for it asynchronously (first in line); meanwhile more runs than
/// there are pool threads call indexing code that waits for the budget (a corpus analysis, a working-tree scan, an embedding call). When that
/// code blocks a pool thread per call, the slot is handed to the waiting file, whose continuation then finds no pool thread to run on: the
/// budget is held by work that cannot run, every request of the process waits with it, and only the pool's slow thread injection ends it.
/// </summary>
public static class IndexingBudgetStarvation
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Runs <paramref name="call"/> once per pool thread (<see cref="ScarceThreadPool.MaxThreads"/>) in that situation and fails unless
    /// every call finishes within <see cref="Limit"/>.
    /// </summary>
    public static async Task AssertNoStarvationAsync(Func<CancellationToken, Task> call, CancellationToken cancellationToken)
    {
        ContextIndex.Core.Indexing.IndexingCpuBudget.SetProcessorCountForTesting(2);
        ContextIndex.Core.Indexing.IndexingCpuBudget.Configure(50);
        Assert.Equal(1, ContextIndex.Core.Indexing.IndexingCpuBudget.MaxThreads);
        Assert.Equal(0, ContextIndex.Core.Indexing.IndexingCpuBudget.Active);
        using var pool = new ScarceThreadPool(Limit, cancellationToken);
        var token = pool.Token;
        Task[] calls = [];
        Task file;
        var held = await ContextIndex.Core.Indexing.IndexingCpuBudget.AcquireAsync(token);
        try
        {
            file = NextFileAsync(token);
            // Started like the pipeline starts analyzers (Task.Run): each call is entered on a pool thread.
            calls = Enumerable.Range(0, ScarceThreadPool.MaxThreads).Select(_ => Task.Run(() => call(token), token)).ToArray();
            // Every call waits for the budget behind the file (its parallel loop or its first text asks for the slot).
            while (ContextIndex.Core.Indexing.IndexingCpuBudget.Waiting < 1 + calls.Length && !token.IsCancellationRequested && !calls.Any(c => c.IsFaulted))
                await Task.Delay(10, CancellationToken.None);
        }
        finally
        {
            held.Dispose();
        }
        try
        {
            await file;
            await Task.WhenAll(calls);
        }
        catch (OperationCanceledException) when (pool.TimedOut)
        {
        }
        Assert.False(pool.TimedOut, $"{calls.Count(c => !c.IsCompletedSuccessfully)} of {calls.Length} calls did not finish within {Limit.TotalSeconds:0} s: " +
            "thread-pool threads were blocked while they waited for the indexing CPU budget");
        Assert.Equal(0, ContextIndex.Core.Indexing.IndexingCpuBudget.Active);
    }

    /// <summary>The next file of another run: an asynchronous permit holder, which needs a pool thread to continue and to release it.</summary>
    private static async Task NextFileAsync(CancellationToken token)
    {
        using (await ContextIndex.Core.Indexing.IndexingCpuBudget.AcquireAsync(token)) await Task.Yield();
    }
}
