// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.Core.Indexing;

namespace ContextIndex.Modules.Indexing.Pipeline;

/// <summary>
/// Thread-safe counters of one stage of a run (<see cref="IndexStages"/>): items done and known, state, queue depth, and the throughput.
/// The ETA is the items left at a rate smoothed over the last minutes (<see cref="SmoothingTime"/>: an exponentially weighted average over
/// the running time, not the rate of the last batches); until that rate has been measured for <see cref="WarmUp"/> there is no ETA (the UI
/// says it is estimating). Stages run concurrently, so every member may be called from any thread.
/// </summary>
public sealed class StageMeter(string stage, string unit, TimeProvider? clock = null)
{
    /// <summary>The recent throughput is measured over this window (shown until the smoothed rate is stable).</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    /// <summary>Time constant of the smoothed rate the ETA uses: the last few minutes count, older throughput fades out.</summary>
    public static readonly TimeSpan SmoothingTime = TimeSpan.FromMinutes(2);

    /// <summary>Running time with progress the smoothed rate needs before it gives an ETA (the first batches include warm-up).</summary>
    public static readonly TimeSpan WarmUp = TimeSpan.FromSeconds(30);

    private readonly TimeProvider time = clock ?? TimeProvider.System;

    private readonly Lock gate = new();
    private readonly Queue<(long Ticks, long Done)> samples = new();
    private long done;
    private long total = -1;
    private long estimatedTotal = -1;
    private long totalAtStart = -1;
    private int queueDepth;
    private long queuedItems;
    private string? queueDevice;
    // The smoothed rate: exponentially weighted over the running time since the first progress (bias-corrected in SmoothedRate).
    private double smoothed;
    private double observedSeconds;
    private long lastSampleTicks;
    private long lastSampleDone = -1;
    private string state = IndexStageStates.Pending;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, WorkerMeter> workers = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DeviceMeter> devices = new(StringComparer.Ordinal);
    private long startedAt;
    private long finishedAt;
    private DateTimeOffset? startedUtc;
    private DateTimeOffset? finishedUtc;

    public string Stage { get; } = stage;
    public string Unit { get; } = unit;

    /// <summary>
    /// The workers' finished items run ahead of the stage's count (the embedding stage: vectors computed, not written yet); the snapshot
    /// reports the difference (<see cref="IndexStageProgress.ComputedAhead"/>), so the bar moves with every batch.
    /// </summary>
    public bool WorkersRunAhead { get; init; }

    /// <summary>The total when the stage started (null: no total was known then).</summary>
    public long? TotalAtStart => Interlocked.Read(ref totalAtStart) is var t && t >= 0 ? t : null;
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
                return time.GetElapsedTime(startedAt, finishedAt == 0 ? time.GetTimestamp() : finishedAt);
            }
        }
    }

    public void Start()
    {
        lock (gate)
        {
            if (startedAt == 0)
            {
                startedAt = time.GetTimestamp();
                startedUtc = time.GetUtcNow();
                Interlocked.Exchange(ref totalAtStart, Math.Max(0, Interlocked.Read(ref total)));
            }
            finishedAt = 0;
            finishedUtc = null;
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
            if (startedAt == 0)
            {
                startedAt = time.GetTimestamp();
                startedUtc = time.GetUtcNow();
            }
            finishedAt = time.GetTimestamp();
            finishedUtc = time.GetUtcNow();
            state = finalState;
        }
        Volatile.Write(ref step, null);
        Volatile.Write(ref currentItem, null);
        Interlocked.Exchange(ref estimatedTotal, -1);
    }

    public void Add(long count = 1) => Interlocked.Add(ref done, count);

    /// <summary>The meter of one worker of the stage (created on first use; shown as its own bar).</summary>
    public WorkerMeter Worker(string id, string label, string? device = null) => workers.GetOrAdd(id, _ => new WorkerMeter(id, label, device));

    public IReadOnlyCollection<WorkerMeter> Workers => workers.Values.ToList();

    /// <summary>The meter of one device of a device pool (created on first use).</summary>
    public DeviceMeter Device(string id, string label, string kind, int sessions) => devices.GetOrAdd(id, _ => new DeviceMeter(id, label, kind, sessions));

    /// <summary>Shows a device meter that measured before the stage listed devices (the device a pool stage started on); the one shown already wins.</summary>
    public DeviceMeter Attach(DeviceMeter device) => devices.GetOrAdd(device.Id, device);

    public IReadOnlyCollection<DeviceMeter> Devices => devices.Values.OrderBy(d => d.Order).ToList();

    public void SetDone(long value) => Interlocked.Exchange(ref done, value);

    public void SetTotal(long? value) => Interlocked.Exchange(ref total, value ?? -1);

    /// <summary>The total the stage will most likely reach (<see cref="IndexStageProgress.EstimatedTotal"/>; null: none).</summary>
    public void SetEstimatedTotal(long? value) => Interlocked.Exchange(ref estimatedTotal, value ?? -1);

    public void AddTotal(long count)
    {
        long current;
        do current = Interlocked.Read(ref total);
        while (Interlocked.CompareExchange(ref total, Math.Max(0, current) + count, current) != current);
    }

    public void SetQueueDepth(int depth) => Volatile.Write(ref queueDepth, depth);

    /// <summary>Prepared batches waiting for a worker, the items in them, and the device kind they wait for (null: mixed or unknown).</summary>
    public void SetQueue(int batches, long items, string? device)
    {
        Volatile.Write(ref queueDepth, batches);
        Interlocked.Exchange(ref queuedItems, items);
        Volatile.Write(ref queueDevice, device);
    }

    private string? note;
    private string? step;
    private string? currentItem;

    /// <summary>What the stage works on now, when it does one thing at a time (the code analysis: "C# semantic model · src"); null: nothing.</summary>
    public void SetCurrent(string? value) => Volatile.Write(ref currentItem, value);

    /// <summary>Why the stage is in its state (shown with its bar).</summary>
    public void SetNote(string? value) => Volatile.Write(ref note, value);

    /// <summary>What the stage does right now when it has several steps (<see cref="IndexStageSteps"/>; null: none).</summary>
    public void SetStep(string? value) => Volatile.Write(ref step, value);

    /// <summary>
    /// The run ended: a stage that still works ends as <paramref name="activeState"/> (failed, stopped, done), a stage that never started as
    /// <paramref name="pendingState"/> (skipped when the run succeeded without needing it, otherwise still not started). Final states stay, and
    /// so does a stage paused by its device in a run that succeeded.
    /// </summary>
    public void Settle(string activeState, string pendingState)
    {
        lock (gate)
        {
            if (state is IndexStageStates.Pending)
            {
                state = pendingState;
                return;
            }
            if (!IndexStageStates.IsActive(state)) return;
            // Paused by its device in a run that succeeded: the rest waits for the device (the next run embeds it); the state says so.
            if (state is IndexStageStates.Paused && activeState is IndexStageStates.Done) return;
            finishedAt = time.GetTimestamp();
            finishedUtc = time.GetUtcNow();
            state = activeState;
        }
        Volatile.Write(ref step, null);
        Volatile.Write(ref currentItem, null);
        Interlocked.Exchange(ref estimatedTotal, -1);
    }

    /// <summary>Items per second over the recent window (null until two samples a second apart exist).</summary>
    public double? PerSecond()
    {
        var now = time.GetTimestamp();
        var current = Done;
        lock (gate)
        {
            Smooth(now, current);
            samples.Enqueue((now, current));
            var horizon = now - (long)(Window.TotalSeconds * time.TimestampFrequency);
            // Keep one sample older than the window, so the rate always spans the whole window once it is full.
            while (samples.Count > 2 && samples.ElementAt(1).Ticks < horizon) samples.Dequeue();
            if (samples.Count > 512) samples.Dequeue();
            var (firstTicks, firstDone) = samples.Peek();
            var seconds = (now - firstTicks) / (double)time.TimestampFrequency;
            if (seconds < 1 || state is not (IndexStageStates.Running or IndexStageStates.Waiting)) return OverallRate();
            return Math.Max(0, (current - firstDone) / seconds);
        }

        double? OverallRate()
        {
            if (startedAt == 0) return null;
            var seconds = time.GetElapsedTime(startedAt, finishedAt == 0 ? now : finishedAt).TotalSeconds;
            return seconds < 1 ? null : current / seconds;
        }
    }

    /// <summary>
    /// Adds the time since the last sample to the smoothed rate, only while the stage runs (waiting for an earlier stage and pauses do not
    /// drag the rate down) and only from the first progress on (loading the model before the first batch is not throughput).
    /// </summary>
    private void Smooth(long now, long current)
    {
        if (state is not IndexStageStates.Running || lastSampleDone < 0 || (observedSeconds == 0 && current == lastSampleDone))
        {
            // Not measuring now (waiting, paused, done), the first sample, or no progress yet: the next measured interval starts here.
            MarkSample(now, current);
            return;
        }
        var seconds = (now - lastSampleTicks) / (double)time.TimestampFrequency;
        if (seconds <= 0) return;
        var alpha = 1 - Math.Exp(-seconds / SmoothingTime.TotalSeconds);
        smoothed += alpha * ((current - lastSampleDone) / seconds - smoothed);
        observedSeconds += seconds;
        MarkSample(now, current);
    }

    private void MarkSample(long now, long current)
    {
        lastSampleTicks = now;
        lastSampleDone = current;
    }

    /// <summary>The smoothed items per second once measured for <see cref="WarmUp"/> (null before).</summary>
    private double? SmoothedRate()
    {
        if (observedSeconds < WarmUp.TotalSeconds) return null;
        // The average starts at zero: dividing by the weight the measured time has gives the exact mean over a short observation.
        var weight = 1 - Math.Exp(-observedSeconds / SmoothingTime.TotalSeconds);
        return weight <= 0 ? null : smoothed / weight;
    }

    public IndexStageProgress Snapshot()
    {
        var windowRate = PerSecond();
        var known = Total;
        var current = Done;
        string currentState;
        double? stable;
        bool started;
        DateTimeOffset? began, ended;
        lock (gate)
        {
            currentState = state;
            stable = SmoothedRate();
            started = startedAt != 0;
            began = startedUtc;
            ended = finishedUtc;
        }
        var running = currentState is IndexStageStates.Running or IndexStageStates.Waiting;
        var rate = running && stable is { } smoothedRate ? smoothedRate : windowRate;
        // The estimate counts only while the stage works and lies above the known total; the time left is measured against it.
        long? estimate = running && Interlocked.Read(ref estimatedTotal) is var e && e > (known ?? 0) ? e : null;
        var expected = estimate ?? known;
        double? eta = !running || expected is not { } t || stable is not { } perSecond ? null
            : current >= t ? 0
            : perSecond > 0.0001 ? (t - current) / perSecond
            : null;
        var workerSnapshots = workers.Values.OrderBy(w => w.Order).Select(w => w.Snapshot(currentState)).ToList();
        var deviceSnapshots = devices.Values.OrderBy(d => d.Order).Select(d => d.Snapshot(currentState)).ToList();
        var pooled = deviceSnapshots.Sum(d => d.Done);
        if (pooled > 0) deviceSnapshots = deviceSnapshots.Select(d => d with { Share = Math.Round((double)d.Done / pooled, 4) }).ToList();
        var ahead = WorkersRunAhead && running ? Math.Max(0, workerSnapshots.Sum(w => w.Done) - current) : 0;
        return new IndexStageProgress(Stage, currentState, current, known, rate is { } r ? Math.Round(r, 2) : null, eta is { } left ? Math.Round(left) : null,
            Volatile.Read(ref queueDepth), Unit)
        {
            Workers = workerSnapshots,
            Devices = deviceSnapshots,
            Parallelism = workerSnapshots.Count,
            EstimatedTotal = estimate,
            ComputedAhead = ahead,
            Note = Volatile.Read(ref note),
            QueuedItems = Interlocked.Read(ref queuedItems),
            QueueDevice = Volatile.Read(ref queueDevice),
            ElapsedSeconds = started ? Math.Round(Elapsed.TotalSeconds, 1) : null,
            Step = Volatile.Read(ref step),
            Current = running ? Volatile.Read(ref currentItem) : null,
            StartedAt = began,
            FinishedAt = ended,
        };
    }
}

/// <summary>
/// One device of a device pool (the embedding stage on several devices at once): texts it finished, its throughput and the share of the time it
/// had a batch to compute, over the last <see cref="StageMeter.Window"/>. Thread-safe.
/// </summary>
public sealed class DeviceMeter(string id, string label, string kind, int sessions)
{
    private static long order;
    private readonly Lock gate = new();
    private readonly Queue<(long Ticks, long Done, long Busy)> samples = new();
    private int inFlight;
    private long busySince;
    private long busyTicks;
    private long done;
    private string state = "active";
    private string? note;

    public string Id { get; } = id;
    public string Label { get; } = label;
    public string Kind { get; } = kind;
    public int Sessions { get; } = sessions;
    internal long Order { get; } = Interlocked.Increment(ref order);
    public long Done { get { lock (gate) return done; } }

    /// <summary>A batch started on the device.</summary>
    public void Started()
    {
        lock (gate)
            if (inFlight++ == 0) busySince = Stopwatch.GetTimestamp();
    }

    /// <summary>A batch ended on the device (<paramref name="texts"/>: its texts when it succeeded, else 0).</summary>
    public void Ended(long texts)
    {
        lock (gate)
        {
            done += texts;
            if (inFlight > 0 && --inFlight == 0) busyTicks += Stopwatch.GetTimestamp() - busySince;
        }
    }

    /// <summary>The device takes no more work (failed, refused, paused) and why.</summary>
    public void SetState(string newState, string? reason)
    {
        lock (gate)
        {
            state = newState;
            note = reason;
        }
    }

    /// <summary>Busy seconds so far (the batch in flight counted up to now).</summary>
    public double BusySeconds
    {
        get
        {
            lock (gate) return (busyTicks + (inFlight > 0 ? Stopwatch.GetTimestamp() - busySince : 0)) / (double)Stopwatch.Frequency;
        }
    }

    public string State { get { lock (gate) return state; } }

    public string? Note { get { lock (gate) return note; } }

    public IndexDeviceProgress Snapshot(string stageState)
    {
        var now = Stopwatch.GetTimestamp();
        double? rate = null, utilization = null;
        long value;
        string current;
        string? reason;
        lock (gate)
        {
            value = done;
            current = state;
            reason = note;
            var busy = busyTicks + (inFlight > 0 ? now - busySince : 0);
            samples.Enqueue((now, value, busy));
            var horizon = now - (long)(StageMeter.Window.TotalSeconds * Stopwatch.Frequency);
            while (samples.Count > 2 && samples.ElementAt(1).Ticks < horizon) samples.Dequeue();
            if (samples.Count > 512) samples.Dequeue();
            var (firstTicks, firstDone, firstBusy) = samples.Peek();
            var elapsed = now - firstTicks;
            var seconds = elapsed / (double)Stopwatch.Frequency;
            if (seconds >= 1)
            {
                rate = Math.Round(Math.Max(0, (value - firstDone) / seconds), 2);
                utilization = Math.Round(Math.Clamp((busy - firstBusy) / (double)elapsed, 0, 1), 3);
            }
        }
        if (current == "active" && stageState is not (IndexStageStates.Running or IndexStageStates.Waiting)) (rate, utilization) = (null, null);
        return new IndexDeviceProgress(Id, Label, Kind, current, value, rate, utilization, Sessions, reason);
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

/// <summary>The linker's progress on the run's linking bar: references resolved of all references, after the mention scan (no total).</summary>
internal sealed class LinkProgress(StageMeter meter) : Linking.ILinkProgress
{
    public void FindingMentions()
    {
        meter.SetStep(IndexStageSteps.Mentions);
        meter.SetTotal(null);
    }

    public void Resolving(long total)
    {
        meter.SetStep(IndexStageSteps.Resolving);
        meter.SetDone(0);
        meter.SetTotal(total);
    }

    public void Resolved(long count)
    {
        if (count > 0) meter.Add(count);
    }
}
