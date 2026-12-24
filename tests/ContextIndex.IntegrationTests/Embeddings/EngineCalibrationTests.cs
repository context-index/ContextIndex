// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The comparison of the CPU with a GPU by ContextIndex Engine behaves like the previous one
/// (<c>ContextIndex:Embeddings:EngineCalibration</c> = <c>false</c>): every rule is checked on both.
/// </summary>
public sealed class EngineCalibrationTests(ITestOutputHelper output)
{
    private const int Count = 32;
    private static readonly string[] Texts = [.. Enumerable.Range(0, Count).Select(i => $"Passage {i}")];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static EmbeddingCalibration Measure(bool engine, Action<CancellationToken> cpu, Action<CancellationToken> gpu, TimeSpan budget, CancellationToken stop,
        TimeProvider? clock = null) =>
        engine ? EngineCalibration.Measure("GPU", Texts, cpu, gpu, budget, stop, clock) : EmbeddingCalibration.Measure("GPU", Count, cpu, gpu, budget, stop, clock);

    [Fact]
    public void The_engine_measures_unless_it_is_turned_off() => Assert.True(new EmbeddingOptions().EngineCalibration);

    /// <summary>The same times give the same speeds and the same decision, also close to the limits of 5 % and 1.2.</summary>
    [Fact]
    public void The_same_times_give_the_same_decision()
    {
        var random = new Random(20261224);
        var states = new Dictionary<string, int>();
        for (var i = 0; i < 600; i++)
        {
            // A third each: any lead, a lead around 5 %, a lead around 1.2; with more or less noise, in both directions.
            var lead = (i % 3) switch { 0 => Math.Exp(random.NextDouble() * 2 - 1), 1 => 1.05 + (random.NextDouble() - 0.5) * 0.02, _ => 1.2 + (random.NextDouble() - 0.5) * 0.02 };
            if (random.Next(2) == 0) lead = 1 / lead;
            var noise = new[] { 0.002, 0.03, 0.3 }[random.Next(3)];
            var cpu = Times(1);
            var gpu = Times(lead);
            Check(cpu, gpu);

            TimeSpan[] Times(double speed) => [.. Enumerable.Range(0, 3).Select(_ => TimeSpan.FromSeconds(1 / speed * (1 + (random.NextDouble() - 0.5) * noise)))];
        }
        // One outlier, and the edges of both limits.
        Check(Seconds(1, 1, 1), Seconds(0.5, 1.4, 0.5));
        foreach (var lead in new[] { 1.0499, 1.0501, 1.1999, 1.2001 })
        {
            Check(Seconds(1, 1, 1), Seconds(1 / lead, 1 / lead, 1 / lead));
            Check(Seconds(1, 1, 1), Seconds(1 / lead, 1 / lead, 1));
            Check(Seconds(1 / lead, 1, 1 / lead), Seconds(1, 1, 1));
        }
        output.WriteLine(string.Join(", ", states.Select(s => $"{s.Key}: {s.Value}")));
        Assert.Equal(3, states.Count);

        void Check(TimeSpan[] cpu, TimeSpan[] gpu)
        {
            var clock = new ManualClock();
            var (cpuCalls, gpuCalls) = (0, 0);
            var engine = EngineCalibration.Measure("GPU", Texts, _ => clock.Advance(Next(cpu, ref cpuCalls)), _ => clock.Advance(Next(gpu, ref gpuCalls)),
                TimeSpan.FromMinutes(5), Ct, clock);
            var previous = EmbeddingCalibration.FromRates("GPU", [.. cpu.Select(t => Count / t.TotalSeconds)], [.. gpu.Select(t => Count / t.TotalSeconds)]);
            Assert.Equal(previous, engine);
            states[engine.State] = states.GetValueOrDefault(engine.State) + 1;
        }

        // The two warm-up calls are much slower and must not count.
        static TimeSpan Next(TimeSpan[] times, ref int calls) => calls++ < 2 ? TimeSpan.FromSeconds(100) : times[calls - 3];

        static TimeSpan[] Seconds(params double[] values) => [.. values.Select(TimeSpan.FromSeconds)];
    }

    /// <summary>Two warm-up rounds, then three rounds in alternating order, each device once per round, however short a round is.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_devices_work_in_the_same_order_and_once_per_round(bool engine)
    {
        var order = new List<string>();
        var measured = Measure(engine, _ => order.Add("cpu"), _ => order.Add("gpu"), TimeSpan.FromMinutes(1), Ct);
        Assert.Equal(["gpu", "cpu", "gpu", "cpu", "gpu", "cpu", "cpu", "gpu", "gpu", "cpu"], order);
        Assert.NotNull(measured.CpuTextsPerSecond);
        Assert.NotNull(measured.GpuTextsPerSecond);
    }

    /// <summary>
    /// The time limit begins after the warm-up: a device that compiles for longer than the limit still gets a result. The time is the test's own:
    /// on a real clock a busy computer can use up the limit in the rounds, and the comparison then rightly ends before the tenth call.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_warm_up_longer_than_the_limit_does_not_end_the_comparison(bool engine)
    {
        var clock = new ManualClock();
        var calls = 0;
        void Batch(CancellationToken token, double seconds)
        {
            // A limit of 2 s: 2.4 s of warm-up, then 1.98 s in the rounds.
            clock.Advance(TimeSpan.FromSeconds(++calls <= 4 ? 0.6 : seconds));
            token.ThrowIfCancellationRequested();
        }
        var measured = Measure(engine, token => Batch(token, 0.6), token => Batch(token, 0.06), TimeSpan.FromSeconds(2), Ct, clock);
        Assert.Equal(10, calls);
        Assert.Equal("gpu-faster", measured.State);
        Assert.Equal(0, clock.ActiveTimers);
    }

    /// <summary>At the time limit there is no result, also none from the complete rounds, whatever the device then reports.</summary>
    [Theory]
    [InlineData(false, 5, false)]
    [InlineData(true, 5, false)]
    [InlineData(false, 10, false)]
    [InlineData(true, 10, false)]
    [InlineData(false, 7, true)]
    [InlineData(true, 7, true)]
    public void The_time_limit_gives_no_result(bool engine, int slowCall, bool otherError)
    {
        var clock = new ManualClock();
        var limit = TimeSpan.FromMilliseconds(200);
        var calls = 0;
        void Batch(CancellationToken token)
        {
            if (++calls <= 4) { Assert.False(token.CanBeCanceled); return; }
            Assert.False(token.IsCancellationRequested);
            if (calls < slowCall) return;
            clock.Advance(limit);
            Assert.True(token.IsCancellationRequested);
            if (otherError) throw new InvalidOperationException("The run was terminated.");
            token.ThrowIfCancellationRequested();
        }
        var measured = Measure(engine, Batch, Batch, limit, CancellationToken.None, clock);
        Assert.Equal(new EmbeddingCalibration("GPU", null, null, false), measured);
        Assert.Equal(slowCall, calls);
    }

    /// <summary>Without a clock of a test the limit is real time. The limit begins with the fifth call, so its length does not matter here.</summary>
    [Fact]
    public void The_time_limit_of_the_engine_comparison_runs_in_real_time()
    {
        var calls = 0;
        void Batch(CancellationToken token)
        {
            if (++calls <= 4) return;
            Assert.True(token.WaitHandle.WaitOne(TimeSpan.FromSeconds(30)));
            token.ThrowIfCancellationRequested();
        }
        Assert.Equal("inconclusive", Measure(engine: true, Batch, Batch, TimeSpan.FromMilliseconds(5), CancellationToken.None).State);
        Assert.Equal(5, calls);
    }

    /// <summary>A device that fails ends the comparison at once, with its own error: the caller writes it to the log and tries again later.</summary>
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    [InlineData(false, 6)]
    [InlineData(true, 6)]
    public void An_error_of_a_device_reaches_the_caller(bool engine, int failingCall)
    {
        var calls = 0;
        var error = new InvalidOperationException("The device was removed.");
        void Batch(CancellationToken token)
        {
            if (++calls == failingCall) throw error;
        }
        Assert.Same(error, Assert.Throws<InvalidOperationException>(() => Measure(engine, Batch, Batch, TimeSpan.FromMinutes(1), Ct)));
        Assert.Equal(failingCall, calls);
    }

    /// <summary>A search query stops the comparison, in the warm-up and in a round.</summary>
    [Theory]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    [InlineData(false, 8)]
    [InlineData(true, 8)]
    public void A_stop_gives_no_result(bool engine, int stoppedCall)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var calls = 0;
        void Batch(CancellationToken token)
        {
            if (++calls == stoppedCall) stop.Cancel();
            token.ThrowIfCancellationRequested();
        }
        Assert.ThrowsAny<OperationCanceledException>(() => Measure(engine, Batch, Batch, TimeSpan.FromMinutes(1), stop.Token));
        Assert.Equal(stoppedCall, calls);
    }

    private static string? Root(string id) => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT") is { Length: > 0 } root
        && ModelCatalog.Find(id)!.Files.All(f => File.Exists(Path.Join(root, id, f.LocalName))) ? root : null;

    /// <summary>
    /// The provider on a real GPU (DirectML; not on an integrated one, where a model can reset the display driver): both choose the same device,
    /// and a measurement stored by the previous code is used by the engine's. Needs CONTEXTINDEX_TEST_MODELS_ROOT; skipped elsewhere.
    /// </summary>
    [Theory]
    [InlineData(ModelCatalog.Fp16ModelId)]
    [InlineData(ModelCatalog.DefaultModelId)]
    public async Task Both_choose_the_same_device_on_a_real_gpu(string id)
    {
        Assert.SkipUnless(OperatingSystem.IsWindows() && OrtEnv.Instance().GetAvailableProviders().Contains("DmlExecutionProvider"), "This build does not contain DirectML.");
        var root = Root(id);
        Assert.SkipWhen(root is null, $"Set CONTEXTINDEX_TEST_MODELS_ROOT to a folder with the files of {id}.");
        var gpu = EmbeddingHardwareResolver.Match(DxgiAdapters.Enumerate(), []).FirstOrDefault(g => g.Backend == EmbeddingGpuBackend.DirectML && !g.ResetRisk);
        Assert.SkipWhen(gpu is null, "No GPU for this test.");
        var temporary = Directory.CreateTempSubdirectory();
        try
        {
            var directory = Directory.CreateDirectory(Path.Join(temporary.FullName, id));
            foreach (var file in ModelCatalog.Find(id)!.Files) File.Copy(Path.Join(root, id, file.LocalName), Path.Join(directory.FullName, file.LocalName));
            var records = Path.Join(directory.FullName, ".calibration");

            var previous = await CalibrateAsync(engine: false);
            var stored = await CalibrateAsync(engine: true);
            if (Directory.Exists(records)) Directory.Delete(records, recursive: true);
            var engine = await CalibrateAsync(engine: true);
            var repeated = Directory.Exists(records) ? await CalibrateAsync(engine: false) : null;

            Assert.False(previous.Cached);
            Assert.False(engine.Cached);
            Assert.True(previous.Complete);
            Assert.Equal(previous.State, engine.State);
            // Without a driver version nothing is stored.
            if (gpu!.DriverVersion is { Length: > 0 })
            {
                Assert.Equal(previous with { Cached = true }, stored);
                Assert.Equal(engine with { Cached = true }, repeated);
            }
        }
        finally { temporary.Delete(recursive: true); }

        async Task<EmbeddingCalibration> CalibrateAsync(bool engine)
        {
            var profile = ModelCatalog.CreateProfile(ModelCatalog.Find(id)!, "test", id);
            using var provider = new OnnxEmbeddingProvider(profile, temporary.FullName, OnnxEmbeddingProvider.DefaultParallelism,
                new EmbeddingOptions { Acceleration = EmbeddingAcceleration.Auto, EngineCalibration = engine }, planner: new AutomaticPlanner(gpu!));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await provider.EmbedAsync(["A first passage starts the comparison."], EmbeddingPurpose.Passage, Ct);
            while (provider.Execution.Calibration is not { State: "cpu-faster" or "gpu-faster" } && watch.Elapsed < TimeSpan.FromMinutes(3)) await Task.Delay(100, Ct);
            var result = Assert.IsType<EmbeddingCalibration>(provider.Execution.Calibration);
            var line = FormattableString.Invariant(
                $"calibration {id} on {gpu!.Name}: {(engine ? "engine" : "previous")}: CPU {result.CpuTextsPerSecond:F1}, GPU {result.GpuTextsPerSecond:F1} texts/s, {result.State}, cached={result.Cached}, {watch.Elapsed.TotalSeconds:F1} s with the load");
            output.WriteLine(line);
            if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_RESULTS_FILE") is { Length: > 0 } file) await File.AppendAllTextAsync(file, line + Environment.NewLine, Ct);
            return result;
        }
    }

    private sealed class AutomaticPlanner(EmbeddingGpu gpu) : IEmbeddingDevicePlanner
    {
        public long Version => 1;

        public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Auto, Gpu = gpu });
    }

    /// <summary>A clock that moves only when a device works. Its timers fire once, in the call that reaches their time.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private readonly Lock gate = new();
        private readonly List<ManualTimer> timers = [];
        private long ticks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        /// <summary>The timers that still wait for their time.</summary>
        public int ActiveTimers { get { lock (this.gate) return this.timers.Count; } }

        public override long GetTimestamp() => Interlocked.Read(ref this.ticks);

        public void Advance(TimeSpan time)
        {
            ManualTimer[] due;
            lock (this.gate)
            {
                var now = Interlocked.Add(ref this.ticks, time.Ticks);
                due = [.. this.timers.Where(t => t.Due <= now).OrderBy(t => t.Due)];
                this.timers.RemoveAll(due.Contains);
            }
            foreach (var timer in due) timer.Fire();
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new ManualTimer(this, callback, state);
            timer.Change(dueTime, period);
            return timer;
        }

        private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
        {
            public long Due { get; private set; }

            public void Fire() => callback(state);

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Assert.Equal(Timeout.InfiniteTimeSpan, period);
                lock (clock.gate)
                {
                    clock.timers.Remove(this);
                    if (dueTime == Timeout.InfiniteTimeSpan) return true;
                    this.Due = clock.GetTimestamp() + dueTime.Ticks;
                    clock.timers.Add(this);
                }
                return true;
            }

            public void Dispose() { lock (clock.gate) clock.timers.Remove(this); }

            public ValueTask DisposeAsync()
            {
                this.Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }
}
