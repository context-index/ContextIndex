// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Modules.Chat.Runtime;

/// <summary>The phases of a model load, in order (<see cref="ModelLoadProgress.Phase"/>).</summary>
public static class ModelLoadPhases
{
    /// <summary>Waiting to load: room is made (idle models are unloaded), or another load runs first.</summary>
    public const string Queued = "queued";
    /// <summary>The model file is read (metadata, weights in system memory): llama.cpp's progress callback while nothing goes to a GPU.</summary>
    public const string Reading = "reading";
    /// <summary>The weights are read and copied to the GPU: llama.cpp's progress callback of a load with GPU layers.</summary>
    public const string Offloading = "offloading";
    /// <summary>The loaded weights are prepared for answering (placement, video memory measured).</summary>
    public const string CreatingContext = "creating-context";
    /// <summary>The first load on a GPU: a short generation on the GPU and on the CPU decides which one is used.</summary>
    public const string SelfTest = "self-test";
    public const string Ready = "ready";

    private static readonly string[] Ordered = [Queued, Reading, Offloading, CreatingContext, SelfTest, Ready];

    public static IReadOnlyList<string> All => Ordered;

    /// <summary>The phase's position in <see cref="All"/> (an unknown phase counts as reading).</summary>
    public static int Order(string phase) => Array.IndexOf(Ordered, phase) is var index and >= 0 ? index : 1;

    public static bool IsKnown(string phase) => Array.IndexOf(Ordered, phase) >= 0;
}

/// <summary>
/// What a backend reports while it loads one instance (<see cref="ModelInstanceLoad.Progress"/>). <see cref="Report"/> is called from
/// llama.cpp's progress callback on the native loading thread: it is cheap (a few atomic operations), never blocks and never throws; the
/// updates are published at most about eight times a second.
/// </summary>
public interface IModelLoadProgress
{
    /// <summary>The load's cancellation (the question was stopped, the server shuts down).</summary>
    CancellationToken CancellationToken { get; }

    /// <summary>Enters a phase (<see cref="ModelLoadPhases"/>); fractions reported afterwards belong to it.</summary>
    void Phase(string phase);

    /// <summary>This load runs the GPU self-test after the weights (the first load on a GPU): the bar leaves room for it.</summary>
    void ExpectSelfTest();

    /// <summary>
    /// Progress of the current phase, 0..1 (llama.cpp's <c>progress_callback</c>). Returns false when the load is cancelled: a native callback
    /// returns that to llama.cpp, which stops loading.
    /// </summary>
    bool Report(double fraction);

    /// <summary>
    /// Where the model's layers go, once the placement is known: <paramref name="total"/> transformer layers, <paramref name="onGpu"/> of them
    /// on the GPU (llama.cpp offloads the last layers; 0: all on the CPU). Shown by the warm-up meter while the weights load.
    /// </summary>
    void Layers(int total, int onGpu)
    {
    }
}

/// <summary>
/// The progress of a model load (per instance and for the model): the phase, the share done, whether it is only estimated (no progress from
/// the native layer: from the last load time or the file size), the time since the load was asked for, and the expected remaining time.
/// <see cref="Percent"/> is 100 only when the model is ready; it never goes back during a load.
/// </summary>
public sealed record ModelLoadProgress
{
    /// <summary><see cref="ModelLoadPhases"/>.</summary>
    public required string Phase { get; init; }
    /// <summary>0..100 (an integer; 100 only in <see cref="ModelLoadPhases.Ready"/>).</summary>
    public int Percent { get; init; }
    /// <summary>0..1 (1 only when ready).</summary>
    public double Fraction { get; init; }
    /// <summary>The share is an estimate (the native progress callback did not report), not measured.</summary>
    public bool Estimated { get; init; }
    /// <summary>Seconds since the load was asked for (with the time it waited).</summary>
    public double ElapsedSeconds { get; init; }
    /// <summary>Expected seconds until the model is ready (null: unknown, e.g. while it waits).</summary>
    public double? RemainingSeconds { get; init; }
    /// <summary>The GPU self-test is part of this load.</summary>
    public bool SelfTest { get; init; }
    /// <summary>The instance (null: the whole model, several instances combined).</summary>
    public string? InstanceId { get; init; }
    /// <summary>The model's transformer layers, once the placement is known (null: unknown).</summary>
    public int? TotalLayers { get; init; }
    /// <summary>Of <see cref="TotalLayers"/>, the layers placed on the GPU (0: all on the CPU; null: unknown).</summary>
    public int? GpuLayers { get; init; }

    /// <summary>A model's progress from its instances' (loaded one after the other): the mean share, the least advanced phase.</summary>
    public static ModelLoadProgress? Combine(IReadOnlyList<ModelLoadProgress> instances)
    {
        if (instances.Count == 0) return null;
        if (instances.Count == 1) return instances[0];
        var fraction = instances.Average(i => i.Fraction);
        var ready = instances.All(i => i.Phase == ModelLoadPhases.Ready);
        var phase = instances.OrderBy(i => ModelLoadPhases.Order(i.Phase)).First().Phase;
        var waiting = instances.Any(i => i.Phase == ModelLoadPhases.Queued && i.RemainingSeconds is null);
        return new ModelLoadProgress
        {
            Phase = ready ? ModelLoadPhases.Ready : phase, Fraction = ready ? 1 : Math.Min(fraction, 0.99),
            Percent = ready ? 100 : Math.Min(99, (int)Math.Floor(instances.Average(i => (double)i.Percent))), Estimated = instances.Any(i => i.Estimated),
            ElapsedSeconds = instances.Max(i => i.ElapsedSeconds), SelfTest = instances.Any(i => i.SelfTest),
            RemainingSeconds = ready ? 0 : waiting ? null : instances.Sum(i => i.RemainingSeconds ?? 0),
            // One placement for the model only when every instance has the same one.
            TotalLayers = instances.All(i => i.TotalLayers == instances[0].TotalLayers && i.GpuLayers == instances[0].GpuLayers) ? instances[0].TotalLayers : null,
            GpuLayers = instances.All(i => i.TotalLayers == instances[0].TotalLayers && i.GpuLayers == instances[0].GpuLayers) ? instances[0].GpuLayers : null,
        };
    }

    /// <summary>The same load with <paramref name="before"/>'s share when this one is lower (a retry on another device): never backwards.</summary>
    public ModelLoadProgress AtLeast(ModelLoadProgress? before) =>
        before is null || (before.Percent <= Percent && before.Fraction <= Fraction) ? this
            : this with { Percent = Math.Max(Percent, before.Percent), Fraction = Math.Max(Fraction, before.Fraction) };

    /// <summary>The finished load (<see cref="ModelLoadPhases.Ready"/>, 100 %).</summary>
    public static ModelLoadProgress Done(ModelLoadProgress? last, double elapsedSeconds) => new()
    {
        Phase = ModelLoadPhases.Ready, Percent = 100, Fraction = 1, RemainingSeconds = 0, ElapsedSeconds = Math.Max(elapsedSeconds, last?.ElapsedSeconds ?? 0),
        SelfTest = last?.SelfTest ?? false, InstanceId = last?.InstanceId, TotalLayers = last?.TotalLayers, GpuLayers = last?.GpuLayers,
    };
}

/// <summary>
/// The progress of one instance's load (<see cref="IModelLoadProgress"/>): the backend enters phases and reports llama.cpp's fractions; the
/// shared runtime reads <see cref="Snapshot"/>. Each phase has a band of the bar (weights 0-95 %, the context the rest; with the GPU self-test
/// the weights take 0-50 %, the self-test 55-99 %). Without native progress the share of the weights is estimated from the expected load time
/// (the model's last load, else its file size) and marked as such; it stops below 100 % until the model is ready. The shown share never goes
/// back (a GPU load that falls back to the CPU starts its new phase from the share reached). <see cref="Report"/> is lock-free and publishes
/// at most every <see cref="PublishInterval"/> on the thread pool, so llama.cpp's loading thread is never blocked.
/// </summary>
public sealed class ModelLoadTracker : IModelLoadProgress
{
    /// <summary>At most about eight published updates per second (llama.cpp calls its callback for every tensor).</summary>
    public static readonly TimeSpan PublishInterval = TimeSpan.FromMilliseconds(125);
    /// <summary>A load without native progress for this long shows an estimate.</summary>
    public static readonly TimeSpan EstimateAfter = TimeSpan.FromMilliseconds(1500);
    /// <summary>The bar never shows more than this before the model is ready.</summary>
    public const double MaxBeforeReady = 0.99;

    private readonly TimeProvider time;
    private readonly Action? changed;
    private readonly Lock gate = new();
    private readonly long created;
    private string phase = ModelLoadPhases.Queued;
    private long phaseStarted;
    private long begun;
    private bool started;
    private bool selfTest;
    private double shown;
    private int? totalLayers;
    private int? gpuLayers;
    // Written by the native thread (lock-free): the phase's highest fraction (as double bits), its ticks, the last publication.
    private long nativeBits;
    private int nativeTicks;
    private int totalTicks;
    private long lastPublish;
    private int published;

    public ModelLoadTracker(string instanceId, TimeProvider time, TimeSpan? expected, CancellationToken cancellationToken, Action? changed = null)
    {
        InstanceId = instanceId;
        this.time = time;
        this.changed = changed;
        Expected = expected;
        CancellationToken = cancellationToken;
        created = phaseStarted = time.GetTimestamp();
        interval = Math.Max(1, (long)(PublishInterval.TotalSeconds * time.TimestampFrequency));
        // The first native tick is published at once.
        lastPublish = created - interval;
    }

    private readonly long interval;

    public string InstanceId { get; }

    /// <summary>The expected duration of the whole load (the model's last load, else from its file size); null: unknown.</summary>
    public TimeSpan? Expected { get; set; }

    public CancellationToken CancellationToken { get; }

    /// <summary>
    /// Updates published so far (for tests: the throttling). Counted when an update is handed to the thread pool, not when the listener runs,
    /// so it is exact as soon as the reporting call returns, however busy the thread pool is.
    /// </summary>
    public int Published => Volatile.Read(ref published);

    /// <summary>Native progress reports received (all phases).</summary>
    public int Ticks => Volatile.Read(ref totalTicks);

    public string CurrentPhase
    {
        get
        {
            lock (gate) return phase;
        }
    }

    /// <summary>The load itself starts (the default first phase: reading; the backend may say it waits or offloads).</summary>
    public void Begin()
    {
        lock (gate)
        {
            if (phase != ModelLoadPhases.Queued || started) return;
        }
        Phase(ModelLoadPhases.Reading);
    }

    public void Phase(string next)
    {
        if (!ModelLoadPhases.IsKnown(next)) return;
        lock (gate)
        {
            if (phase == next) return;
            // Freeze the share reached in the old phase before its band is left.
            shown = Math.Max(shown, OverallLocked(time.GetTimestamp(), out _));
            phase = next;
            phaseStarted = time.GetTimestamp();
            if (!started && next != ModelLoadPhases.Queued)
            {
                started = true;
                begun = phaseStarted;
            }
            Interlocked.Exchange(ref nativeBits, 0);
            Volatile.Write(ref nativeTicks, 0);
            estimateWithin = 0;
            nativeBase = null;
        }
        Publish();
    }

    // The phase's last estimate shown, and where its native progress starts (guarded by the gate).
    private double estimateWithin;
    private double? nativeBase;

    public void ExpectSelfTest()
    {
        lock (gate) selfTest = true;
    }

    public void Layers(int total, int onGpu)
    {
        if (total <= 0) return;
        lock (gate)
        {
            totalLayers = total;
            gpuLayers = Math.Clamp(onGpu, 0, total);
        }
        Publish();
    }

    /// <summary>The model is ready (100 %).</summary>
    public void Complete() => Phase(ModelLoadPhases.Ready);

    public bool Report(double fraction)
    {
        if (CancellationToken.IsCancellationRequested) return false;
        if (double.IsNaN(fraction)) return true;
        var value = Math.Clamp(fraction, 0, 1);
        while (true)
        {
            var current = Interlocked.Read(ref nativeBits);
            if (BitConverter.Int64BitsToDouble(current) >= value) break;
            if (Interlocked.CompareExchange(ref nativeBits, BitConverter.DoubleToInt64Bits(value), current) == current) break;
        }
        Interlocked.Increment(ref nativeTicks);
        Interlocked.Increment(ref totalTicks);
        var now = time.GetTimestamp();
        var last = Interlocked.Read(ref lastPublish);
        if (now - last >= interval && Interlocked.CompareExchange(ref lastPublish, now, last) == last) Publish();
        return !CancellationToken.IsCancellationRequested;
    }

    /// <summary>The progress now (phase, share, estimate, elapsed and remaining time).</summary>
    public ModelLoadProgress Snapshot()
    {
        lock (gate)
        {
            var now = time.GetTimestamp();
            var overall = OverallLocked(now, out var estimated);
            if (phase != ModelLoadPhases.Ready) overall = Math.Min(MaxBeforeReady, Math.Max(shown, overall));
            shown = overall;
            var elapsed = Seconds(created, now);
            var sinceBegin = started ? Seconds(begun, now) : 0;
            double? remaining = phase switch
            {
                ModelLoadPhases.Ready => 0,
                ModelLoadPhases.Queued => null,
                _ when estimated => Expected is { } expected && expected.TotalSeconds - sinceBegin > 0.5 ? expected.TotalSeconds - sinceBegin : null,
                _ when overall >= 0.02 && sinceBegin >= 0.2 => sinceBegin * (1 - overall) / overall,
                _ => Expected?.TotalSeconds,
            };
            return new ModelLoadProgress
            {
                Phase = phase, Fraction = Math.Round(overall, 4), Percent = phase == ModelLoadPhases.Ready ? 100 : Math.Min(99, (int)Math.Floor(overall * 100 + 1e-6)),
                Estimated = estimated && phase != ModelLoadPhases.Ready, ElapsedSeconds = Math.Round(elapsed, 1),
                RemainingSeconds = remaining is { } r ? Math.Round(Math.Max(0, r), 1) : null, SelfTest = selfTest, InstanceId = InstanceId,
                TotalLayers = totalLayers, GpuLayers = gpuLayers,
            };
        }
    }

    /// <summary>The share of the whole load from the phase's band and its progress (measured, else estimated).</summary>
    private double OverallLocked(long now, out bool estimated)
    {
        estimated = false;
        if (phase == ModelLoadPhases.Ready) return 1;
        if (phase == ModelLoadPhases.Queued) return shown;
        var (start, end) = Band(phase, selfTest);
        var ticks = Volatile.Read(ref nativeTicks);
        var native = BitConverter.Int64BitsToDouble(Interlocked.Read(ref nativeBits));
        var inPhase = Seconds(phaseStarted, now);
        double within;
        if (ticks > 0)
        {
            // Native progress after an estimate (llama.cpp reads the metadata and allocates before its first tick): it continues from what
            // the bar showed, so it neither jumps back nor stands still until it has caught up.
            nativeBase ??= estimateWithin;
            within = nativeBase.Value + (1 - nativeBase.Value) * native;
        }
        else if (phase is ModelLoadPhases.Reading or ModelLoadPhases.Offloading && inPhase < EstimateAfter.TotalSeconds) within = 0;
        else
        {
            // No progress from the native layer: from the time the phase is expected to take (never all of it).
            within = estimateWithin = Math.Min(0.95, Curve(inPhase / ExpectedSeconds(phase)));
            estimated = true;
        }
        return start + (end - start) * within;
    }

    private double ExpectedSeconds(string current)
    {
        var total = Math.Max(0.5, Expected?.TotalSeconds ?? 5);
        return current switch
        {
            ModelLoadPhases.CreatingContext => 0.5,
            ModelLoadPhases.SelfTest => Math.Max(1, total * 0.4),
            _ => Math.Max(0.5, total * (selfTest ? 0.5 : 0.9)),
        };
    }

    /// <summary>Linear up to 90 % of the expected time, then slowly towards the end of the band.</summary>
    private static double Curve(double t) => t <= 0.9 ? Math.Max(0, t) : 0.9 + 0.1 * (1 - Math.Exp(-(t - 0.9) * 3));

    /// <summary>The share of the bar each phase covers.</summary>
    public static (double Start, double End) Band(string phase, bool selfTest) => phase switch
    {
        ModelLoadPhases.Queued => (0, 0),
        ModelLoadPhases.CreatingContext => selfTest ? (0.50, 0.55) : (0.95, MaxBeforeReady),
        ModelLoadPhases.SelfTest => (selfTest ? 0.55 : 0.95, MaxBeforeReady),
        ModelLoadPhases.Ready => (1, 1),
        _ => selfTest ? (0, 0.50) : (0, 0.95),
    };

    private double Seconds(long from, long to) => (to - from) / (double)time.TimestampFrequency;

    /// <summary>Hands the update to the thread pool: the caller (llama.cpp's loading thread, or a lock holder) never runs the listeners.</summary>
    private void Publish()
    {
        if (changed is null) return;
        Interlocked.Increment(ref published);
        ThreadPool.UnsafeQueueUserWorkItem(static tracker =>
        {
            try { tracker.changed!(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
        }, this, preferLocal: false);
    }
}

/// <summary>
/// A part of another load's progress: fractions reported here cover [<paramref name="offset"/>, offset + <paramref name="width"/>] of the
/// parent's current phase (the CPU load inside the GPU self-test); phases are ignored.
/// </summary>
public sealed class ScaledLoadProgress(IModelLoadProgress parent, double offset, double width) : IModelLoadProgress
{
    public CancellationToken CancellationToken => parent.CancellationToken;
    public void Phase(string phase) { }
    public void ExpectSelfTest() { }
    public bool Report(double fraction) => parent.Report(offset + width * Math.Clamp(double.IsNaN(fraction) ? 0 : fraction, 0, 1));
}
