namespace ContextIndex.Core.Indexing;

/// <summary>
/// Process-wide CPU budget for background indexing (embedding passages, code analysis, hashing working trees). It is shared by
/// every indexing run of the process, so indexing several projects at once never uses more than the configured share of the
/// logical processors. Interactive work (search queries, the UI, chat) is not limited by it.
/// </summary>
/// <remarks>
/// The budget is a number of concurrently busy worker threads (<see cref="MaxThreads"/>): <c>percent × logical processors</c>,
/// at least one. Embedding workers take a <see cref="Permit"/> per text, so the limit holds across runs; parallel loops use
/// <see cref="MaxThreads"/> as their degree of parallelism. Configured by the runtime setting
/// <c>IndexingMaxCpuPercent</c> (Administration → Settings).
/// </remarks>
public static class IndexingCpuBudget
{
    /// <summary>Default share of the logical processors for indexing.</summary>
    public const int DefaultPercent = 50;
    public const int MinPercent = 10;
    public const int MaxPercent = 100;

    private static readonly object Gate = new();
    private static int percent = DefaultPercent;
    private static int active;

    /// <summary>Current share of the logical processors (10–100).</summary>
    public static int Percent
    {
        get { lock (Gate) return percent; }
    }

    /// <summary>Worker threads indexing may keep busy at the same time (at least 1).</summary>
    public static int MaxThreads
    {
        get { lock (Gate) return ThreadsFor(percent, Environment.ProcessorCount); }
    }

    /// <summary>Worker threads currently holding a permit.</summary>
    public static int Active
    {
        get { lock (Gate) return active; }
    }

    /// <summary>Threads for a share of <paramref name="processors"/> logical processors (at least 1, at most all).</summary>
    public static int ThreadsFor(int share, int processors)
    {
        var count = Math.Max(1, processors);
        return Math.Clamp((int)Math.Floor(count * Math.Clamp(share, MinPercent, MaxPercent) / 100.0), 1, count);
    }

    /// <summary>Sets the share (clamped to 10–100 %); waiting workers re-check the new limit immediately.</summary>
    public static void Configure(int share)
    {
        lock (Gate)
        {
            percent = Math.Clamp(share, MinPercent, MaxPercent);
            Monitor.PulseAll(Gate);
        }
    }

    /// <summary>
    /// Blocks the calling thread until a worker slot is free. Only for dedicated worker threads (never thread-pool threads that
    /// serve requests). Dispose the permit when the unit of work is done.
    /// </summary>
    public static Permit Acquire(CancellationToken cancellationToken)
    {
        lock (Gate)
        {
            while (active >= ThreadsFor(percent, Environment.ProcessorCount))
            {
                cancellationToken.ThrowIfCancellationRequested();
                Monitor.Wait(Gate, 200);
            }
            cancellationToken.ThrowIfCancellationRequested();
            active++;
        }
        return new Permit();
    }

    /// <summary>A held worker slot.</summary>
    public sealed class Permit : IDisposable
    {
        private int released;

        internal Permit()
        {
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) != 0) return;
            lock (Gate)
            {
                active--;
                Monitor.Pulse(Gate);
            }
        }
    }
}
