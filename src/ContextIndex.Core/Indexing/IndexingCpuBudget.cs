namespace ContextIndex.Core.Indexing;

/// <summary>
/// Process-wide CPU budget for background indexing: reading and analyzing files, corpus (code) analysis, hashing working
/// trees, tokenizing and embedding passages. It is shared by every indexing run of the process, so indexing several projects
/// at once never keeps more than the configured share of the logical processors busy. Interactive work (search queries,
/// the UI, chat) is not limited by it.
/// </summary>
/// <remarks>
/// The budget is a number of concurrently busy indexing threads (<see cref="MaxThreads"/>): <c>percent × logical
/// processors</c>, at least one. CPU-heavy indexing work holds a <see cref="Permit"/> while it computes: embedding workers
/// per text, parallel loops (<see cref="ParallelFor"/>) per item, an indexing run per changed file. Permits are never
/// nested (a holder never waits for a second permit), so a budget of one thread cannot deadlock. Parallel loops run on
/// dedicated below-normal-priority threads, never on the thread pool that serves requests and Blazor circuits. Configured by
/// the runtime setting <c>IndexingMaxCpuPercent</c> (Administration → Settings).
/// </remarks>
public static class IndexingCpuBudget
{
    /// <summary>Default share of the logical processors for indexing.</summary>
    public const int DefaultPercent = 50;
    public const int MinPercent = 10;
    public const int MaxPercent = 100;

    private static readonly Lock Gate = new();
    private static readonly LinkedList<TaskCompletionSource<Permit>> Waiters = new();
    private static int percent = DefaultPercent;
    private static int processors = Environment.ProcessorCount;
    private static int active;
    private static int peak;

    /// <summary>Current share of the logical processors (10–100).</summary>
    public static int Percent
    {
        get { lock (Gate) return EffectiveLocked(); }
    }

    /// <summary>Indexing threads that may be busy at the same time (at least 1).</summary>
    public static int MaxThreads
    {
        get { lock (Gate) return ThreadsFor(EffectiveLocked(), processors); }
    }

    /// <summary>Permits currently held.</summary>
    public static int Active
    {
        get { lock (Gate) return active; }
    }

    /// <summary>Highest number of permits held at the same time since the last <see cref="ResetPeak"/> (diagnostics, tests).</summary>
    public static int Peak
    {
        get { lock (Gate) return peak; }
    }

    public static void ResetPeak()
    {
        lock (Gate) peak = active;
    }

    /// <summary>Threads for a share of <paramref name="processorCount"/> logical processors (at least 1, at most all).</summary>
    public static int ThreadsFor(int share, int processorCount)
    {
        var count = Math.Max(1, processorCount);
        return Math.Clamp((int)Math.Floor(count * Math.Clamp(share, MinPercent, MaxPercent) / 100.0), 1, count);
    }

    /// <summary>Sets the share (clamped to 10–100 %); waiting work starts at once when the budget grows.</summary>
    public static void Configure(int share)
    {
        List<TaskCompletionSource<Permit>> granted;
        lock (Gate)
        {
            percent = Math.Clamp(share, MinPercent, MaxPercent);
            granted = GrantLocked();
        }
        Complete(granted);
    }

    private static int? policyCap;

    /// <summary>
    /// A lower share requested by the indexing schedule plugin while a run it admitted is in progress (null: none). The effective share is
    /// the lower of <see cref="Configure"/>d share and the cap.
    /// </summary>
    public static void SetPolicyCap(int? capPercent)
    {
        List<TaskCompletionSource<Permit>> granted;
        lock (Gate)
        {
            policyCap = capPercent is { } cap ? Math.Clamp(cap, MinPercent, MaxPercent) : null;
            granted = GrantLocked();
        }
        Complete(granted);
    }

    /// <summary>The configured share (without the cap of a schedule plugin).</summary>
    public static int ConfiguredPercent
    {
        get { lock (Gate) return percent; }
    }

    private static int EffectiveLocked() => policyCap is { } cap ? Math.Min(percent, cap) : percent;

    /// <summary>Overrides the processor count the budget is computed from (tests only; null restores the real count).</summary>
    public static void SetProcessorCountForTesting(int? count)
    {
        List<TaskCompletionSource<Permit>> granted;
        lock (Gate)
        {
            processors = count ?? Environment.ProcessorCount;
            granted = GrantLocked();
        }
        Complete(granted);
    }

    /// <summary>Waits (asynchronously, first come first served) until an indexing thread slot is free.</summary>
    public static ValueTask<Permit> AcquireAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TaskCompletionSource<Permit> waiter;
        LinkedListNode<TaskCompletionSource<Permit>> node;
        lock (Gate)
        {
            if (Waiters.Count == 0 && active < ThreadsFor(EffectiveLocked(), processors)) return ValueTask.FromResult(TakeLocked());
            waiter = new TaskCompletionSource<Permit>(TaskCreationOptions.RunContinuationsAsynchronously);
            node = Waiters.AddLast(waiter);
        }
        if (cancellationToken.CanBeCanceled)
        {
            var registration = cancellationToken.Register(() =>
            {
                lock (Gate)
                {
                    if (node.List is null) return; // already granted: the permit is delivered
                    Waiters.Remove(node);
                }
                waiter.TrySetCanceled(cancellationToken);
            });
            _ = waiter.Task.ContinueWith(_ => registration.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
        return new ValueTask<Permit>(waiter.Task);
    }

    /// <summary>
    /// Blocks the calling thread until an indexing thread slot is free. Only for dedicated worker threads (never thread-pool
    /// threads that serve requests). Dispose the permit when the unit of work is done.
    /// </summary>
    public static Permit Acquire(CancellationToken cancellationToken) => AcquireAsync(cancellationToken).AsTask().GetAwaiter().GetResult();

    /// <summary>
    /// Runs <paramref name="body"/> for 0..count-1 on dedicated below-normal-priority threads (at most <see cref="MaxThreads"/>),
    /// each item under a permit, so the parallel indexing work of all runs together stays within the budget. The calling
    /// thread only waits and holds no permit. Cancellation stops handing out items; the first failure is rethrown as itself.
    /// </summary>
    public static void ParallelFor(int count, Action<int> body, CancellationToken cancellationToken, string name = "ContextIndex indexing worker", int maxWorkers = int.MaxValue)
    {
        if (count <= 0) return;
        var next = -1;
        Exception? failure = null;
        void Work()
        {
            try
            {
                int item;
                while (Volatile.Read(ref failure) is null && !cancellationToken.IsCancellationRequested && (item = Interlocked.Increment(ref next)) < count)
                {
                    using (Acquire(cancellationToken)) body(item);
                }
            }
            catch (Exception ex)
            {
                Interlocked.CompareExchange(ref failure, ex, null);
            }
        }

        var workers = Math.Clamp(Math.Min(count, MaxThreads), 1, Math.Max(1, maxWorkers));
        var threads = new Thread[workers];
        for (var i = 0; i < workers; i++)
        {
            threads[i] = new Thread(Work) { IsBackground = true, Name = name };
            TrySetBelowNormal(threads[i]);
            threads[i].Start();
        }
        foreach (var thread in threads) thread.Join();
        if (failure is OperationCanceledException) cancellationToken.ThrowIfCancellationRequested();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Gives a thread below-normal priority (no-op where the platform does not allow it).</summary>
    public static void TrySetBelowNormal(Thread thread)
    {
        try { thread.Priority = ThreadPriority.BelowNormal; }
        catch (Exception ex) when (ex is ThreadStateException or PlatformNotSupportedException or System.Security.SecurityException) { }
    }

    private static Permit TakeLocked()
    {
        active++;
        if (active > peak) peak = active;
        return new Permit();
    }

    /// <summary>Hands free slots to the oldest waiters (counted as taken here; delivered by <see cref="Complete"/>).</summary>
    private static List<TaskCompletionSource<Permit>> GrantLocked()
    {
        var granted = new List<TaskCompletionSource<Permit>>();
        var limit = ThreadsFor(EffectiveLocked(), processors);
        while (active < limit && Waiters.First is { } first)
        {
            Waiters.RemoveFirst();
            granted.Add(first.Value);
            active++;
            if (active > peak) peak = active;
        }
        return granted;
    }

    private static void Complete(List<TaskCompletionSource<Permit>> granted)
    {
        foreach (var waiter in granted)
            if (!waiter.TrySetResult(new Permit())) Release();
    }

    private static void Release()
    {
        List<TaskCompletionSource<Permit>> granted;
        lock (Gate)
        {
            active--;
            granted = GrantLocked();
        }
        Complete(granted);
    }

    /// <summary>A held indexing thread slot.</summary>
    public sealed class Permit : IDisposable
    {
        private int released;

        internal Permit()
        {
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0) Release();
        }
    }
}
