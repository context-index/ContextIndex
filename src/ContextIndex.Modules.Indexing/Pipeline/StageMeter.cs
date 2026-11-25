using System.Diagnostics;
using ContextIndex.Core.Indexing;

namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>
/// Thread-safe counters of one stage of a run (<see cref="IndexStages"/>): items done and known, state, queue depth, and the throughput
/// over the last <see cref="Window"/> (for the ETA). Stages run concurrently, so every member may be called from any thread.
/// </summary>
public sealed class StageMeter(string stage, string unit)
{
    /// <summary>The throughput is measured over this window (long enough to smooth batches, short enough to follow changes).</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private readonly Lock gate = new();
    private readonly Queue<(long Ticks, long Done)> samples = new();
    private long done;
    private long total = -1;
    private int queueDepth;
    private string state = IndexStageStates.Pending;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, WorkerMeter> workers = new(StringComparer.Ordinal);
    private long startedAt;
    private long finishedAt;

    public string Stage { get; } = stage;
    public string Unit { get; } = unit;
    public long Done => Interlocked.Read(ref done);
    public long? Total => Interlocked.Read(ref total) is var t && t >= 0 ? t : null;
    public string State { get { lock (gate) return state; } }

    /// <summary>Time the stage was running (until now, or until it finished).</summary>
    public TimeSpan Elapsed
    {
        get
        {
            lock (gate)
            {
                if (startedAt == 0) return TimeSpan.Zero;
                return Stopwatch.GetElapsedTime(startedAt, finishedAt == 0 ? Stopwatch.GetTimestamp() : finishedAt);
            }
        }
    }

    public void Start()
    {
        lock (gate)
        {
            if (startedAt == 0) startedAt = Stopwatch.GetTimestamp();
            finishedAt = 0;
            state = IndexStageStates.Running;
        }
    }

    /// <summary>Running but idle: waiting for work of an earlier stage.</summary>
    public void Wait()
    {
        lock (gate) if (state is IndexStageStates.Running) state = IndexStageStates.Waiting;
    }

    public void Resume()
    {
        lock (gate) if (state is IndexStageStates.Waiting) state = IndexStageStates.Running;
    }

    public void Finish(string finalState = IndexStageStates.Done)
    {
        lock (gate)
        {
            if (startedAt == 0) startedAt = Stopwatch.GetTimestamp();
            finishedAt = Stopwatch.GetTimestamp();
            state = finalState;
        }
    }

    public void Add(long count = 1) => Interlocked.Add(ref done, count);

    /// <summary>The meter of one worker of the stage (created on first use; shown as its own bar).</summary>
    public WorkerMeter Worker(string id, string label, string? device = null) => workers.GetOrAdd(id, _ => new WorkerMeter(id, label, device));

    public IReadOnlyCollection<WorkerMeter> Workers => workers.Values.ToList();

    public void SetDone(long value) => Interlocked.Exchange(ref done, value);

    public void SetTotal(long? value) => Interlocked.Exchange(ref total, value ?? -1);

    public void AddTotal(long count)
    {
        long current;
        do current = Interlocked.Read(ref total);
        while (Interlocked.CompareExchange(ref total, Math.Max(0, current) + count, current) != current);
    }

    public void SetQueueDepth(int depth) => Volatile.Write(ref queueDepth, depth);

    private string? note;

    /// <summary>Why the stage is in its state (shown with its bar).</summary>
    public void SetNote(string? value) => Volatile.Write(ref note, value);

    /// <summary>Items per second over the recent window (null until two samples a second apart exist).</summary>
    public double? PerSecond()
    {
        var now = Stopwatch.GetTimestamp();
        var current = Done;
        lock (gate)
        {
            samples.Enqueue((now, current));
            var horizon = now - (long)(Window.TotalSeconds * Stopwatch.Frequency);
            // Keep one sample older than the window, so the rate always spans the whole window once it is full.
            while (samples.Count > 2 && samples.ElementAt(1).Ticks < horizon) samples.Dequeue();
            if (samples.Count > 512) samples.Dequeue();
            var (firstTicks, firstDone) = samples.Peek();
            var seconds = (now - firstTicks) / (double)Stopwatch.Frequency;
            if (seconds < 1 || state is not (IndexStageStates.Running or IndexStageStates.Waiting)) return OverallRate();
            return Math.Max(0, (current - firstDone) / seconds);
        }

        double? OverallRate()
        {
            if (startedAt == 0) return null;
            var seconds = Stopwatch.GetElapsedTime(startedAt, finishedAt == 0 ? now : finishedAt).TotalSeconds;
            return seconds < 1 ? null : current / seconds;
        }
    }

    public IndexStageProgress Snapshot()
    {
        var rate = PerSecond();
        var known = Total;
        var current = Done;
        string currentState;
        lock (gate) currentState = state;
        double? eta = currentState is IndexStageStates.Running or IndexStageStates.Waiting && known is { } t && rate is > 0.01
            ? Math.Max(0, (t - current) / rate.Value)
            : null;
        return new IndexStageProgress(Stage, currentState, current, known, rate is { } r ? Math.Round(r, 2) : null, eta is { } e ? Math.Round(e) : null,
            Volatile.Read(ref queueDepth), Unit)
        {
            Workers = workers.Values.OrderBy(w => w.Order).Select(w => w.Snapshot(currentState)).ToList(),
            Note = Volatile.Read(ref note),
        };
    }
}

/// <summary>One worker of a stage: items it finished, what it works on, and its own throughput over the last <see cref="StageMeter.Window"/>.</summary>
public sealed class WorkerMeter(string id, string label, string? device)
{
    private static long order;
    private readonly Lock gate = new();
    private readonly Queue<(long Ticks, long Done)> samples = new();
    private long done;
    private string? current;

    public string Id { get; } = id;
    public string Label { get; } = label;
    public string? Device { get; } = device;
    internal long Order { get; } = Interlocked.Increment(ref order);
    public long Done => Interlocked.Read(ref done);

    /// <summary>The worker started an item ("src/Foo.cs", "192 texts").</summary>
    public void Begin(string? item) => Volatile.Write(ref current, item);

    /// <summary>The worker finished its item.</summary>
    public void End(long count = 1)
    {
        Interlocked.Add(ref done, count);
        Volatile.Write(ref current, null);
    }

    public IndexWorkerProgress Snapshot(string stageState)
    {
        var now = Stopwatch.GetTimestamp();
        var value = Done;
        double? rate;
        lock (gate)
        {
            samples.Enqueue((now, value));
            var horizon = now - (long)(StageMeter.Window.TotalSeconds * Stopwatch.Frequency);
            while (samples.Count > 2 && samples.ElementAt(1).Ticks < horizon) samples.Dequeue();
            if (samples.Count > 512) samples.Dequeue();
            var (firstTicks, firstDone) = samples.Peek();
            var seconds = (now - firstTicks) / (double)Stopwatch.Frequency;
            rate = seconds < 1 ? null : Math.Round(Math.Max(0, (value - firstDone) / seconds), 2);
        }
        var item = Volatile.Read(ref current);
        var state = stageState is IndexStageStates.Running or IndexStageStates.Waiting
            ? item is null ? IndexStageStates.Waiting : IndexStageStates.Running
            : stageState;
        return new IndexWorkerProgress(Id, Label, state, value, rate, item, Device);
    }
}
