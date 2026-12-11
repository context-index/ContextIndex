// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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
/// nested (a holder never waits for a second permit), so a budget of one thread cannot deadlock. A holder that awaits work which may wait
/// (a file's analyzers, the linking of a run) does so with <see cref="Permit.AwaitAsync{T}"/>, which hands the slot on only while the work
/// waits, judged by the CPU time the work itself uses:
/// <list type="bullet">
/// <item>The CPU time of the awaited work is measured per asynchronous flow: every thread that runs a part of it (its synchronous start, its
/// continuations, the tasks it starts) adds the CPU time it spent there (per-thread CPU clocks, <see cref="ThreadCpuClock"/>). Work under a
/// permit of its own (the items of a parallel loop) is not counted.</item>
/// <item>The slot stays taken while the work finishes within <see cref="WaitingGrace"/> (2 s, nearly every file). After that the work's CPU
/// time is checked every grace period: while it used at least <see cref="ComputingShare"/> of one thread in the last period (a CPU-bound
/// analysis of a big file), the slot stays taken, however long that lasts, so indexing never uses more CPU than
/// <c>IndexingMaxCpuPercent</c> allows.</item>
/// <item>A period with less (the work waits for I/O, a plugin, a database, a lock, or hangs until its time limit) hands the slot on to the
/// next waiter: a permit held across a wait would stop the indexing of every other run of the process (two processors: one slot).</item>
/// <item>While the slot is handed on the work is still checked every grace period; when it computes again, or when it has finished, the
/// slot is taken again (in turn) before the work goes on being measured or the caller continues.</item>
/// <item>Where threads have no CPU clock (macOS) the time alone decides, as before: the slot is handed on after the grace and taken again
/// when the work has finished.</item>
/// </list>
/// The CPU of the work that was handed on is therefore outside the budget only for at most one grace period after it starts computing again
/// (plus the time until the slot is free). Parallel loops run on
/// dedicated below-normal-priority threads, never on the thread pool that serves requests and Blazor circuits, and no thread-pool thread
/// waits synchronously for a permit or a parallel loop (<see cref="AcquireAsync"/>, <see cref="ParallelForAsync"/>,
/// <see cref="RunDedicatedAsync{T}"/>): on two processors the budget is one thread and the pool starts with two. Configured by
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
    /// Blocks the calling thread until an indexing thread slot is free. Only for dedicated worker threads (<see cref="ParallelFor"/>,
    /// <see cref="RunDedicatedAsync{T}"/>), never for thread-pool threads: a slot is handed to the oldest waiter, often an asynchronous
    /// one that needs a pool thread to run and to release it again, so pool threads blocked here can starve the slot they wait for (two
    /// processors: one slot, two pool threads). Dispose the permit when the unit of work is done.
    /// </summary>
    public static Permit Acquire(CancellationToken cancellationToken) => AcquireAsync(cancellationToken).AsTask().GetAwaiter().GetResult();

    /// <summary>Asynchronous waiters for a slot (diagnostics, tests).</summary>
    public static int Waiting
    {
        get { lock (Gate) return Waiters.Count; }
    }

    /// <summary>
    /// Runs <paramref name="body"/> for 0..count-1 on dedicated below-normal-priority threads (at most <see cref="MaxThreads"/>),
    /// each item under a permit, so the parallel indexing work of all runs together stays within the budget. The calling
    /// thread only waits and holds no permit. Cancellation stops handing out items; the first failure is rethrown as itself.
    /// </summary>
    /// <remarks>
    /// For callers on dedicated threads (an analysis started with <see cref="RunDedicatedAsync{T}"/>, an embedding call). Asynchronous code
    /// uses <see cref="ParallelForAsync"/>, which waits without a thread. A thread-pool caller waits on a task, so the pool adds a thread
    /// meanwhile instead of starving.
    /// </remarks>
    public static void ParallelFor(int count, Action<int> body, CancellationToken cancellationToken, string name = "ContextIndex indexing worker", int maxWorkers = int.MaxValue)
    {
        if (count <= 0) return;
        var loop = new ParallelLoop(count, body, cancellationToken);
        loop.Start(name, maxWorkers).GetAwaiter().GetResult();
        loop.ThrowIfFailed();
    }

    /// <summary>
    /// <see cref="ParallelFor"/> for asynchronous callers: the same dedicated workers and permits, but the caller awaits them and blocks no
    /// thread (a thread-pool thread blocked for the length of a parallel loop is one fewer for web requests, MCP calls and the asynchronous
    /// permit holders the loop waits for).
    /// </summary>
    public static async Task ParallelForAsync(int count, Action<int> body, CancellationToken cancellationToken, string name = "ContextIndex indexing worker",
        int maxWorkers = int.MaxValue)
    {
        if (count <= 0) return;
        var loop = new ParallelLoop(count, body, cancellationToken);
        await loop.Start(name, maxWorkers).ConfigureAwait(false);
        loop.ThrowIfFailed();
    }

    /// <summary>
    /// Runs synchronous indexing work (a corpus analysis, an embedding call) on a dedicated background thread and completes the task when it
    /// returns: the work may wait for permits (<see cref="Acquire"/>) and for its parallel loops without holding a thread-pool thread. The
    /// work itself holds no permit (its parallel loops and per-text steps take them). Cancellation before the start cancels the task; an
    /// <see cref="OperationCanceledException"/> after cancellation cancels it, any other failure is rethrown as itself.
    /// </summary>
    /// <remarks>
    /// The threads are kept for <see cref="DedicatedIdleTimeout"/> and reused (one per concurrent call, never fewer than the calls that wait):
    /// ONNX inference on a fresh thread per call measured about 100 ms more per 16 texts than on a warm thread, which made indexing on two
    /// processors (one text at a time on this thread) about 15 % slower. They keep normal priority, like the pool threads that ran this work
    /// before; the parallel loops and embedding workers run at background priority as before. The caller's execution context flows.
    /// </remarks>
    public static Task<T> RunDedicatedAsync<T>(Func<T> work, string name, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (cancellationToken.IsCancellationRequested) return Task.FromCanceled<T>(cancellationToken);
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var context = ExecutionContext.Capture();
        void Run()
        {
            try
            {
                done.TrySetResult(work());
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                done.TrySetCanceled(cancellationToken);
            }
            catch (Exception ex)
            {
                done.TrySetException(ex);
            }
        }
        DedicatedThreads.Post(context is null ? Run : () => ExecutionContext.Run(context, static state => ((Action)state!)(), (Action)Run), name);
        return done.Task;
    }

    /// <summary>How long an idle dedicated thread (<see cref="RunDedicatedAsync{T}"/>) waits for the next call before it ends.</summary>
    public static readonly TimeSpan DedicatedIdleTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Dedicated threads currently kept (busy or idle; diagnostics, tests).</summary>
    public static int DedicatedThreadCount => DedicatedThreads.Count;

    /// <summary>
    /// Reusable dedicated threads: a call takes an idle thread or starts a new one, so a call never waits for another (they may block for as
    /// long as their work waits for the budget); an idle thread ends after <see cref="DedicatedIdleTimeout"/>. Thread.Name is the name of the
    /// call that started the thread.
    /// </summary>
    private static class DedicatedThreads
    {
        private static readonly System.Collections.Concurrent.ConcurrentQueue<Action> Work = new();
        private static readonly SemaphoreSlim Signal = new(0);
        private static int idle;
        private static int count;

        public static int Count => Volatile.Read(ref count);

        /// <summary>Every item gets a thread of its own: an idle one that is claimed (and signalled) or a new one.</summary>
        public static void Post(Action action, string name)
        {
            Work.Enqueue(action);
            if (TryClaimIdle())
            {
                Signal.Release();
                return;
            }
            Interlocked.Increment(ref count);
            // Without the caller's execution context: the thread outlives the call (it waits for the next one), and a captured context would
            // keep whatever the caller's asynchronous locals hold (a request, a test and its host) for as long as the thread lives. Each item
            // brings its own context (RunDedicatedAsync).
            new Thread(Loop) { IsBackground = true, Name = name }.UnsafeStart();
        }

        private static bool TryClaimIdle()
        {
            int current;
            while ((current = Volatile.Read(ref idle)) > 0)
                if (Interlocked.CompareExchange(ref idle, current - 1, current) == current) return true;
            return false;
        }

        private static void Loop()
        {
            try
            {
                while (true)
                {
                    // One item per start or signal: an item never waits behind another one's (possibly long) work.
                    RunNext();
                    Interlocked.Increment(ref idle);
                    if (Signal.Wait(DedicatedIdleTimeout)) continue;
                    // Timed out: end, unless a call claimed this thread meanwhile (its signal is on the way).
                    if (TryClaimIdle()) return;
                    Signal.Wait();
                }
            }
            finally
            {
                Interlocked.Decrement(ref count);
            }
        }

        /// <summary>
        /// Runs the next item in a frame of its own: an idle thread then holds no reference to the item it ran (its closure, the services and
        /// the host it used), which a local of the loop would keep until the next item.
        /// </summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void RunNext()
        {
            if (Work.TryDequeue(out var action)) action();
        }
    }

    /// <summary>The workers of one parallel loop; the task completes when the last worker has stopped.</summary>
    private sealed class ParallelLoop(int count, Action<int> body, CancellationToken cancellationToken)
    {
        private readonly TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int next = -1;
        private int running;
        private Exception? failure;

        public Task Start(string name, int maxWorkers)
        {
            var workers = Math.Clamp(Math.Min(count, MaxThreads), 1, Math.Max(1, maxWorkers));
            running = workers;
            for (var i = 0; i < workers; i++)
            {
                var thread = new Thread(Work) { IsBackground = true, Name = name };
                TrySetBelowNormal(thread);
                thread.Start();
            }
            return done.Task;
        }

        private void Work()
        {
            // The items hold permits of their own: their CPU time is not the awaited work's of a permit that started the loop.
            LeaveAwaitedWork();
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
            finally
            {
                if (Interlocked.Decrement(ref running) == 0) done.TrySetResult();
            }
        }

        public void ThrowIfFailed()
        {
            if (failure is OperationCanceledException) cancellationToken.ThrowIfCancellationRequested();
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>
    /// Gives a background thread below-normal priority while the setting <c>BackgroundPriority</c> is on (normal when it is off; no-op where
    /// the platform does not allow it).
    /// </summary>
    public static void TrySetBelowNormal(Thread thread) => Resources.BackgroundPriority.Apply(thread);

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

    /// <summary>
    /// How long work awaited under a permit (<see cref="Permit.AwaitAsync{T}"/>) keeps the slot before its CPU time is checked, and the period of
    /// every further check (2 s).
    /// </summary>
    public static TimeSpan WaitingGrace => TimeSpan.FromTicks(Interlocked.Read(ref waitingGraceTicks));

    /// <summary>
    /// The share of one thread that awaited work must have used in the last <see cref="WaitingGrace"/> to count as computing (it then keeps its
    /// slot): a tenth. Work that waits uses next to nothing.
    /// </summary>
    public const double ComputingShare = 0.1;

    private static readonly TimeSpan DefaultWaitingGrace = TimeSpan.FromSeconds(2);
    private static long waitingGraceTicks = DefaultWaitingGrace.Ticks;

    /// <summary>Overrides <see cref="WaitingGrace"/> (tests only; null restores the default).</summary>
    public static void SetWaitingGraceForTesting(TimeSpan? grace) => Interlocked.Exchange(ref waitingGraceTicks, (grace ?? DefaultWaitingGrace).Ticks);

    /// <summary>True when the CPU time of awaited work can be measured on this platform (false: the time alone decides).</summary>
    public static bool MeasuresAwaitedWork => ThreadCpuClock.IsSupported;

    private static bool IsComputing(long cpuTicks, TimeSpan period) => cpuTicks >= period.Ticks * ComputingShare;

    /// <summary>
    /// The awaited work of the current asynchronous flow (<see cref="Permit.AwaitAsync{T}"/>): every change of the value on a thread (the flow's
    /// parts starting and stopping there) moves the thread's CPU time into or out of the meter.
    /// </summary>
    private static readonly AsyncLocal<WorkCpuMeter?> Metered = new(OnMeteredChanged);

    private static void OnMeteredChanged(AsyncLocalValueChangedArgs<WorkCpuMeter?> change)
    {
        if (ReferenceEquals(change.PreviousValue, change.CurrentValue)) return;
        try
        {
            if (ThreadCpuClock.Current is not { } clock) return;
            change.PreviousValue?.Leave(clock);
            change.CurrentValue?.Enter(clock);
        }
        catch (Exception)
        {
            // Never fail a context switch over a measurement: the meter only reads less.
        }
    }

    /// <summary>CPU time used by one awaited unit of work on all the threads that ran parts of it.</summary>
    private sealed class WorkCpuMeter
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<ThreadCpuClock, long> running = new();
        private long finished;
        private volatile bool closed;

        public void Enter(ThreadCpuClock clock)
        {
            if (!closed) running[clock] = clock.ReadTicks();
        }

        public void Leave(ThreadCpuClock clock)
        {
            if (!running.TryGetValue(clock, out var start)) return;
            // Counted before it is removed: a concurrent Total reads it twice rather than not at all (keeping the slot is the safe side).
            Interlocked.Add(ref finished, Math.Max(0, clock.ReadTicks() - start));
            running.TryRemove(clock, out _);
        }

        /// <summary>CPU time so far, including the parts that are running now (100 ns ticks).</summary>
        public long Total()
        {
            var total = Interlocked.Read(ref finished);
            foreach (var (clock, start) in running) total += Math.Max(0, clock.ReadTicks() - start);
            return total;
        }

        /// <summary>The awaited call has returned: parts of the work that outlive it (abandoned after a time limit) are no longer tracked.</summary>
        public void Close()
        {
            closed = true;
            running.Clear();
        }
    }

    /// <summary>A held indexing thread slot.</summary>
    public sealed class Permit : IDisposable
    {
        private const int Held = 0;
        private const int HandedOn = 1;
        private const int Disposed = 2;
        private int state;

        internal Permit()
        {
        }

        /// <summary>
        /// Starts and awaits work that runs elsewhere on behalf of this permit's unit of work (the analyzers of a file run on the thread pool
        /// under the file's permit). The slot stays taken while the work computes, however long; when it has not finished within
        /// <see cref="WaitingGrace"/> and used less than <see cref="ComputingShare"/> of one thread in the last grace period (measured on every
        /// thread that ran a part of it), it is waiting (for I/O, a plugin, a database, or a hang until its time limit) and the slot is handed on
        /// meanwhile: a permit held across a wait stops the indexing of every other run of the process (two processors: one slot) for as long
        /// as the wait lasts. The slot is taken again (in turn) as soon as the work computes again, and before this call returns, so the
        /// caller's further CPU work stays within the budget; when the work fails while the slot is handed on, the failure is rethrown at once
        /// (the permit then holds no slot, and disposing it releases nothing). See the remarks of <see cref="IndexingCpuBudget"/>.
        /// </summary>
        /// <param name="start">Starts the work; called once, at once, with the flow marked for the measurement.</param>
        public async Task<T> AwaitAsync<T>(Func<Task<T>> start, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(start);
            if (Volatile.Read(ref state) != Held) return await start().ConfigureAwait(false);
            var meter = ThreadCpuClock.IsSupported ? new WorkCpuMeter() : null;
            Task<T> work;
            var outer = Metered.Value;
            if (meter is not null) Metered.Value = meter;
            try
            {
                work = start();
            }
            finally
            {
                if (meter is not null) Metered.Value = outer;
            }
            try
            {
                return await AwaitWorkAsync(work, meter, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                meter?.Close();
            }
        }

        private async Task<T> AwaitWorkAsync<T>(Task<T> work, WorkCpuMeter? meter, CancellationToken cancellationToken)
        {
            if (work.IsCompleted) return await work.ConfigureAwait(false);
            var period = WaitingGrace;
            var measured = meter?.Total() ?? 0;
            while (true)
            {
                // Held: the slot stays taken while the work computes.
                while (true)
                {
                    if (await FinishedWithinAsync(work, period, cancellationToken).ConfigureAwait(false)) return await work.ConfigureAwait(false);
                    if (meter is null || cancellationToken.IsCancellationRequested) break;
                    var now = meter.Total();
                    var used = now - measured;
                    measured = now;
                    if (!IsComputing(used, period)) break;
                }
                if (Interlocked.CompareExchange(ref state, HandedOn, Held) != Held) return await work.ConfigureAwait(false);
                Release();
                // Handed on: taken again when the work computes again or has finished.
                if (meter is null || cancellationToken.IsCancellationRequested) await work.ConfigureAwait(false);
                else
                {
                    while (!await FinishedWithinAsync(work, period, cancellationToken).ConfigureAwait(false))
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            await work.ConfigureAwait(false);
                            break;
                        }
                        var now = meter.Total();
                        var used = now - measured;
                        measured = now;
                        if (IsComputing(used, period)) break;
                    }
                    // A failure is rethrown at once, without the slot.
                    if (work.IsCompleted && !work.IsCompletedSuccessfully) return await work.ConfigureAwait(false);
                }
                await TakeAgainAsync(cancellationToken).ConfigureAwait(false);
                if (work.IsCompleted) return await work.ConfigureAwait(false);
                measured = meter!.Total();
            }
        }

        /// <summary>True when the work finished within the period; false after the period (or at once on cancellation).</summary>
        private static async Task<bool> FinishedWithinAsync(Task work, TimeSpan period, CancellationToken cancellationToken)
        {
            if (work.IsCompleted) return true;
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var finished = await Task.WhenAny(work, Task.Delay(period, timer.Token)).ConfigureAwait(false) == work;
            if (finished) await timer.CancelAsync().ConfigureAwait(false); // stops the timer
            return finished;
        }

        /// <summary>Takes a slot again (in turn) for this permit after it was handed on.</summary>
        private async Task TakeAgainAsync(CancellationToken cancellationToken)
        {
            var again = await AcquireAsync(cancellationToken).ConfigureAwait(false);
            // The slot of the new permit becomes this permit's (the caller disposes this one).
            Interlocked.Exchange(ref again.state, Disposed);
            if (Interlocked.CompareExchange(ref state, Held, HandedOn) != HandedOn) Release();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref state, Disposed) == Held) Release();
        }
    }

    /// <summary>
    /// Stops attributing the current thread's CPU time to awaited work (<see cref="Permit.AwaitAsync{T}"/>): for threads that hold a permit
    /// of their own (the workers of a parallel loop started by the work).
    /// </summary>
    private static void LeaveAwaitedWork()
    {
        if (Metered.Value is not null) Metered.Value = null;
    }
}
