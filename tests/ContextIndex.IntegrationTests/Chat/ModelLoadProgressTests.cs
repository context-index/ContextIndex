// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using System.Diagnostics;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// The progress of a model load: the tracker (bands per phase, monotonic, never 100 % before ready, the estimate without native progress,
/// throttled publication, cancellation through the callback), the shared runtime (live per instance in the status and the model states, pushed
/// to the waiting question and to a second question waiting for the same load, phases, the self-test, cancellation) and the llama.cpp backend
/// with a fake native layer that calls the progress callback like llama.cpp (phases of a GPU, self-test and CPU load, the queue of loads, a
/// cancelled load stopped by the callback).
/// </summary>
public sealed class ModelLoadProgressTests
{
    private static readonly ChatModelRef Alpha = new(FakeResidentBackend.ProviderName, "alpha");
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    private readonly FakeResidentBackend backend = new();
    private readonly ChatModelRuntime runtime;

    public ModelLoadProgressTests() => runtime = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance);

    private static ChatSettings Settings(Func<ChatRuntimeSettings, ChatRuntimeSettings>? runtime = null) => new()
    {
        Enabled = true, DefaultModel = Alpha.ToString(), MaxConcurrentGenerations = 8, MaxQueueLength = 8,
        Runtime = runtime is null ? new ChatRuntimeSettings() : runtime(new ChatRuntimeSettings()),
    };

    private async Task<string> RunAsync(ChatSettings settings, GenerationProgress progress, CancellationToken cancellationToken = default)
    {
        var parts = new List<string>();
        await foreach (var token in runtime.GenerateAsync(new GenerationRequest
                       {
                           Model = Alpha, Settings = settings, Messages = [new ChatPromptMessage(ChatPromptMessage.User, "hello")],
                       }, new GenerationStats(), progress, cancellationToken))
            parts.Add(token);
        return string.Concat(parts);
    }

    private static GenerationProgress Collect(ConcurrentQueue<ModelLoadProgress> seen) => new()
    {
        LoadProgressChanged = p =>
        {
            seen.Enqueue(p);
            return Task.CompletedTask;
        },
    };

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out waiting for: " + what);
            await Task.Delay(10);
        }
    }

    /// <summary>llama.cpp's callback: synchronous on its own thread, <paramref name="ticks"/> steps over <paramref name="duration"/>; false aborts.</summary>
    private static Task NativeAsync(IModelLoadProgress progress, int ticks, TimeSpan duration, Action? stopped = null) =>
        Task.Factory.StartNew(() =>
        {
            var watch = Stopwatch.StartNew();
            for (var i = 1; i <= ticks; i++)
            {
                var due = duration * i / ticks;
                while (watch.Elapsed < due) Thread.Sleep(1);
                if (!progress.Report(i / (double)ticks))
                {
                    stopped?.Invoke();
                    throw new OperationCanceledException("The progress callback returned false.");
                }
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private static void AssertMonotonic(IReadOnlyList<ModelLoadProgress> seen)
    {
        for (var i = 1; i < seen.Count; i++)
        {
            Assert.True(seen[i].Percent >= seen[i - 1].Percent, $"The percent went back: {seen[i - 1].Percent} then {seen[i].Percent}");
            Assert.True(seen[i].Fraction >= seen[i - 1].Fraction, "The fraction went back");
        }
        Assert.All(seen.Where(p => p.Phase != ModelLoadPhases.Ready), p => Assert.InRange(p.Percent, 0, 99));
    }

    // ---- The tracker ----

    [Fact]
    public void Native_ticks_fill_the_weights_band_monotonically_and_the_bar_is_full_only_when_ready()
    {
        var clock = new TokenClock();
        var tracker = new ModelLoadTracker(ModelInstances.Default, clock, TimeSpan.FromSeconds(4), CancellationToken.None);
        var queued = tracker.Snapshot();
        Assert.Equal((ModelLoadPhases.Queued, 0, false), (queued.Phase, queued.Percent, queued.Estimated));
        Assert.Null(queued.RemainingSeconds);
        tracker.Begin();
        tracker.Phase(ModelLoadPhases.Offloading);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(tracker.Report(0.5));
        var half = tracker.Snapshot();
        Assert.Equal((ModelLoadPhases.Offloading, 47, false), (half.Phase, half.Percent, half.Estimated));
        // From the rate so far: 1 s for 47.5 % leaves about 1.1 s.
        Assert.InRange(half.RemainingSeconds!.Value, 1.0, 1.2);
        // A lower value (another tensor batch) never moves the bar back.
        tracker.Report(0.3);
        Assert.Equal(47, tracker.Snapshot().Percent);
        tracker.Report(1);
        Assert.Equal(95, tracker.Snapshot().Percent);
        tracker.Phase(ModelLoadPhases.CreatingContext);
        clock.Advance(TimeSpan.FromSeconds(30));
        var late = tracker.Snapshot();
        Assert.Equal(ModelLoadPhases.CreatingContext, late.Phase);
        Assert.InRange(late.Percent, 95, 99);
        tracker.Complete();
        var done = tracker.Snapshot();
        Assert.Equal((ModelLoadPhases.Ready, 100, 1.0, 0.0), (done.Phase, done.Percent, done.Fraction, done.RemainingSeconds));
        Assert.Equal(3, tracker.Ticks);
    }

    [Fact]
    public void Without_native_ticks_the_weights_are_estimated_from_the_expected_time_and_stop_below_the_end()
    {
        var clock = new TokenClock();
        var tracker = new ModelLoadTracker(ModelInstances.Default, clock, TimeSpan.FromSeconds(10), CancellationToken.None);
        tracker.Begin();
        clock.Advance(TimeSpan.FromMilliseconds(500));
        // A short grace: llama.cpp reads the metadata before its first callback.
        Assert.Equal((0, false), (tracker.Snapshot().Percent, tracker.Snapshot().Estimated));
        clock.Advance(TimeSpan.FromSeconds(4));
        var estimated = tracker.Snapshot();
        Assert.True(estimated.Estimated);
        Assert.Equal(ModelLoadPhases.Reading, estimated.Phase);
        Assert.InRange(estimated.Percent, 45, 50);
        Assert.Equal(5.5, estimated.RemainingSeconds);
        clock.Advance(TimeSpan.FromMinutes(5));
        var overdue = tracker.Snapshot();
        Assert.True(overdue.Estimated);
        Assert.InRange(overdue.Percent, 85, 95);
        Assert.Null(overdue.RemainingSeconds);
        // Native progress that arrives later takes over (and the bar does not go back).
        tracker.Report(0.2);
        Assert.False(tracker.Snapshot().Estimated);
        Assert.InRange(tracker.Snapshot().Percent, overdue.Percent, overdue.Percent + 2);
        tracker.Complete();
        Assert.Equal((100, false), (tracker.Snapshot().Percent, tracker.Snapshot().Estimated));
    }

    [Fact]
    public void Native_ticks_after_an_estimate_continue_from_what_the_bar_showed()
    {
        // llama.cpp reads the metadata and allocates before its first tick: the estimate has moved meanwhile.
        var clock = new TokenClock();
        var tracker = new ModelLoadTracker(ModelInstances.Default, clock, TimeSpan.FromSeconds(4), CancellationToken.None);
        tracker.Begin();
        clock.Advance(TimeSpan.FromSeconds(2));
        var estimated = tracker.Snapshot();
        Assert.True(estimated.Estimated);
        Assert.InRange(estimated.Percent, 50, 54);
        // The first ticks move the bar at once (no freeze until the native share catches up), and the end of the weights is still 95 %.
        tracker.Report(0.1);
        var first = tracker.Snapshot();
        Assert.False(first.Estimated);
        Assert.InRange(first.Percent, estimated.Percent + 2, estimated.Percent + 6);
        tracker.Report(0.5);
        Assert.InRange(tracker.Snapshot().Percent, first.Percent + 15, 80);
        tracker.Report(1);
        Assert.Equal(95, tracker.Snapshot().Percent);
    }

    [Fact]
    public void A_first_gpu_load_leaves_room_for_the_self_test_as_its_own_phase()
    {
        var clock = new TokenClock();
        var tracker = new ModelLoadTracker(ModelInstances.Default, clock, TimeSpan.FromSeconds(8), CancellationToken.None);
        tracker.ExpectSelfTest();
        tracker.Phase(ModelLoadPhases.Offloading);
        tracker.Report(1);
        Assert.Equal(50, tracker.Snapshot().Percent);
        tracker.Phase(ModelLoadPhases.SelfTest);
        tracker.Report(0.5);
        var testing = tracker.Snapshot();
        Assert.Equal((ModelLoadPhases.SelfTest, 77, true), (testing.Phase, testing.Percent, testing.SelfTest));
        tracker.Report(1);
        Assert.Equal(99, tracker.Snapshot().Percent);
        tracker.Complete();
        Assert.Equal(100, tracker.Snapshot().Percent);
    }

    [Fact]
    public void The_native_callback_is_told_to_stop_once_the_load_is_cancelled()
    {
        using var cancel = new CancellationTokenSource();
        var tracker = new ModelLoadTracker(ModelInstances.Default, TimeProvider.System, null, cancel.Token);
        Assert.True(tracker.Report(0.1));
        cancel.Cancel();
        Assert.False(tracker.Report(0.2));
        Assert.False(new ScaledLoadProgress(tracker, 0.45, 0.25).Report(0.5));
    }

    /// <remarks>
    /// The load's time is a fake clock that the native thread advances by 1 ms per tick (10 s of loading in 10,000 ticks), so the count is
    /// exact however loaded the machine is. It used to run on the wall clock for 800 ms measured from before the native thread started: under
    /// load the thread started after the window had closed ("only 0 ticks"), and the publications were counted on the thread pool after a fixed
    /// 300 ms wait.
    /// </remarks>
    [Fact]
    public async Task Thousands_of_native_ticks_are_published_at_most_about_eight_times_a_second()
    {
        var clock = new TokenClock();
        var delivered = 0;
        var tracker = new ModelLoadTracker(ModelInstances.Default, clock, null, CancellationToken.None, () => Interlocked.Increment(ref delivered));
        tracker.Phase(ModelLoadPhases.Reading);
        Assert.Equal(1, tracker.Published);
        const int ticks = 10_000;
        var step = TimeSpan.FromMilliseconds(1);
        // llama.cpp's callback: synchronous, on its own thread.
        await Task.Factory.StartNew(() =>
        {
            for (var i = 1; i <= ticks; i++)
            {
                clock.Advance(step);
                Assert.True(tracker.Report(i / (double)ticks));
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        Assert.Equal(ticks, tracker.Ticks);
        // One for the phase, the first tick at once, then one per interval while the ticks keep coming (and never more).
        var loading = step * ticks;
        Assert.InRange(tracker.Published, 1 + (int)Math.Floor(loading / ModelLoadTracker.PublishInterval), 2 + (int)Math.Ceiling(loading / ModelLoadTracker.PublishInterval));
        // Every publication reaches the listener (on the thread pool, whenever it runs them), none twice.
        await UntilAsync(() => Volatile.Read(ref delivered) >= tracker.Published, "every publication is delivered");
        Assert.Equal(tracker.Published, Volatile.Read(ref delivered));
        // The snapshot shows the native progress, not an estimate.
        Assert.Equal((ModelLoadPhases.Reading, 95, false), (tracker.Snapshot().Phase, tracker.Snapshot().Percent, tracker.Snapshot().Estimated));
    }

    // ---- The shared runtime ----

    [Fact]
    public async Task The_waiting_question_and_the_status_see_the_load_live_per_instance_until_ready()
    {
        var seen = new ConcurrentQueue<ModelLoadProgress>();
        var statusChecked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool Seen(string phase, int percent) => seen.Any(p => p.Phase == phase && p.Percent >= percent);
        backend.LoadScript = async (load, cancellationToken) =>
        {
            var progress = load.Progress!;
            progress.Phase(ModelLoadPhases.Offloading);
            // 300 native ticks in 1.5 s, in three parts. The question is told on the thread pool (the load never waits for a listener), which a
            // loaded machine may not run within 1.5 s: before each next part the question has seen the load move, so it sees it live whatever
            // the scheduling. Native progress from the start (no estimate).
            progress.Report(0.001);
            await UntilAsync(() => Seen(ModelLoadPhases.Offloading, 0), "the question sees the offloading");
            for (var part = 0; part < 3; part++)
            {
                await NativeAsync(new ScaledLoadProgress(progress, part / 3.0, 1 / 3.0), 100, TimeSpan.FromMilliseconds(500));
                if (part == 2) break;
                // The weights are 0-95 % of the bar.
                var reached = (int)Math.Floor(95.0 * (part + 1) / 3);
                await UntilAsync(() => Seen(ModelLoadPhases.Offloading, reached), $"the question sees {reached} %");
                // The status (below) is read while the weights are still being offloaded.
                if (part == 0) await statusChecked.Task.WaitAsync(Wait, cancellationToken);
            }
            progress.Phase(ModelLoadPhases.CreatingContext);
            await UntilAsync(() => Seen(ModelLoadPhases.CreatingContext, 0), "the question sees the context being created");
        };
        var settings = Settings();
        var answer = RunAsync(settings, Collect(seen));

        ModelRuntimeStatus? status = null;
        await UntilAsync(() => (status = runtime.GetStatus(settings).Models.FirstOrDefault(m => m.Ref == Alpha.ToString()))?.LoadProgress is { Phase: ModelLoadPhases.Offloading, Percent: > 5 },
            "the status shows the offloading");
        Assert.Equal(ModelRuntimeStates.Loading, status!.State);
        var instance = Assert.Single(status.Instances);
        Assert.Equal((ModelInstances.Default, ModelLoadPhases.Offloading), (instance.LoadProgress!.InstanceId, instance.LoadProgress.Phase));
        Assert.False(instance.LoadProgress.Estimated);
        // The model lists (chat picker) carry it too.
        Assert.NotNull(runtime.ModelStates()[Alpha.ToString()].LoadProgress);
        statusChecked.SetResult();

        Assert.StartsWith("first", await answer.WaitAsync(Wait), StringComparison.Ordinal);
        var list = seen.ToList();
        AssertMonotonic(list);
        Assert.Equal((ModelLoadPhases.Ready, 100), (list[^1].Phase, list[^1].Percent));
        Assert.True(list.Select(p => p.Percent).Distinct().Count() >= 4, "the percent moves: " + string.Join(", ", list.Select(p => p.Percent)));
        var phases = list.Select(p => p.Phase).Distinct().ToList();
        // Queued (placement) and reading may be too short to be seen; the backend's phases are, in order.
        Assert.Equal([ModelLoadPhases.Offloading, ModelLoadPhases.CreatingContext, ModelLoadPhases.Ready],
            phases.Where(p => p is not (ModelLoadPhases.Queued or ModelLoadPhases.Reading)));
        // 300 native ticks in 1.5 s: a few updates a second reach the question, not every tick.
        Assert.InRange(list.Count, 4, 40);
        Assert.Null(runtime.GetStatus(settings).Models.Single(m => m.Ref == Alpha.ToString()).LoadProgress);
        Assert.Null(runtime.ModelStates()[Alpha.ToString()].LoadProgress);
    }

    [Fact]
    public async Task The_self_test_of_a_first_gpu_load_is_shown_as_its_own_phase()
    {
        backend.LoadScript = async (load, cancellationToken) =>
        {
            var progress = load.Progress!;
            progress.ExpectSelfTest();
            progress.Phase(ModelLoadPhases.Offloading);
            await NativeAsync(progress, 40, TimeSpan.FromMilliseconds(400));
            progress.Phase(ModelLoadPhases.SelfTest);
            for (var i = 1; i <= 8; i++)
            {
                await Task.Delay(120, cancellationToken);
                progress.Report(i / 8.0);
            }
        };
        var seen = new ConcurrentQueue<ModelLoadProgress>();
        await RunAsync(Settings(), Collect(seen)).WaitAsync(Wait);
        var list = seen.ToList();
        AssertMonotonic(list);
        var testing = list.Where(p => p.Phase == ModelLoadPhases.SelfTest).ToList();
        Assert.NotEmpty(testing);
        Assert.All(testing, p => Assert.True(p.SelfTest));
        Assert.All(testing, p => Assert.InRange(p.Percent, 50, 99));
        Assert.True(list.FindIndex(p => p.Phase == ModelLoadPhases.Offloading) < list.FindIndex(p => p.Phase == ModelLoadPhases.SelfTest));
        Assert.Equal(ModelLoadPhases.Ready, list[^1].Phase);
    }

    [Fact]
    public async Task Without_native_progress_the_load_is_estimated_from_the_last_load_time_and_never_shows_100_before_ready()
    {
        var settings = Settings();
        backend.LoadDelay = TimeSpan.FromMilliseconds(4000);
        await runtime.LoadAsync(Alpha, settings, "admin", null, CancellationToken.None);
        var lastLoad = runtime.GetStatus(settings).Models.Single(m => m.Ref == Alpha.ToString()).LastLoadMs!.Value;
        await runtime.EjectAsync(Alpha, force: false, "admin", null);

        var seen = new ConcurrentQueue<ModelLoadProgress>();
        await RunAsync(settings, Collect(seen)).WaitAsync(Wait);
        var list = seen.ToList();
        AssertMonotonic(list);
        var estimated = list.Where(p => p.Estimated).ToList();
        Assert.NotEmpty(estimated);
        Assert.All(estimated, p => Assert.Equal(ModelLoadPhases.Reading, p.Phase));
        // The remaining time comes from the last load (about 4 s), not from nothing.
        Assert.Contains(estimated, p => p.RemainingSeconds is > 0 && p.RemainingSeconds <= lastLoad / 1000.0);
        Assert.Equal((ModelLoadPhases.Ready, 100, false), (list[^1].Phase, list[^1].Percent, list[^1].Estimated));
    }

    [Fact]
    public async Task Stopping_the_question_stops_the_load_through_the_native_callback()
    {
        var stopped = 0;
        backend.LoadScript = (load, _) =>
        {
            load.Progress!.Phase(ModelLoadPhases.Reading);
            return NativeAsync(load.Progress, 20_000, TimeSpan.FromSeconds(60), () => Interlocked.Increment(ref stopped));
        };
        var settings = Settings();
        using var stop = new CancellationTokenSource();
        var question = RunAsync(settings, new GenerationProgress
        {
            LoadProgressChanged = p =>
            {
                if (p.Percent > 0) stop.Cancel();
                return Task.CompletedTask;
            },
        }, stop.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => question.WaitAsync(Wait));
        await UntilAsync(() => Volatile.Read(ref stopped) == 1, "the callback returned false");
        await UntilAsync(() => runtime.GetStatus(settings).Models.SingleOrDefault(m => m.Ref == Alpha.ToString()) is null or { LoadProgress: null, State: ModelRuntimeStates.NotLoaded },
            "the load ended");
        Assert.Empty(backend.Loaded);
        Assert.Equal(0, runtime.Load.Active);
    }

    [Fact]
    public async Task A_second_question_waiting_for_the_same_load_sees_its_progress_too()
    {
        backend.LoadScript = async (load, _) =>
        {
            load.Progress!.Phase(ModelLoadPhases.Reading);
            await NativeAsync(load.Progress, 100, TimeSpan.FromMilliseconds(1200));
        };
        var settings = Settings(r => r with { DefaultParallelChats = 2 });
        var first = new ConcurrentQueue<ModelLoadProgress>();
        var second = new ConcurrentQueue<ModelLoadProgress>();
        var one = RunAsync(settings, Collect(first));
        await UntilAsync(() => !first.IsEmpty, "the first question hears the load");
        var two = RunAsync(settings, Collect(second));
        await Task.WhenAll(one, two).WaitAsync(Wait);
        Assert.NotEmpty(second);
        AssertMonotonic(second.ToList());
        Assert.Equal(ModelLoadPhases.Ready, second.Last().Phase);
        // One load for both.
        Assert.Single(backend.Loads);
    }

    // ---- The llama.cpp backend with a fake native layer ----

    /// <summary>Records what the backend reports (consecutive equal phases once).</summary>
    private sealed class RecordingProgress(CancellationToken cancellationToken = default) : IModelLoadProgress
    {
        private readonly Lock gate = new();
        public List<string> Phases { get; } = [];
        public bool SelfTestExpected { get; private set; }
        public int Ticks;
        public int Refused;
        public CancellationToken CancellationToken => cancellationToken;

        public void Phase(string phase)
        {
            lock (gate)
                if (Phases.Count == 0 || Phases[^1] != phase) Phases.Add(phase);
        }

        public void ExpectSelfTest() => SelfTestExpected = true;

        public bool Report(double fraction)
        {
            Interlocked.Increment(ref Ticks);
            if (!cancellationToken.IsCancellationRequested) return true;
            Interlocked.Increment(ref Refused);
            return false;
        }
    }

    private static readonly ChatModelRef Local = new("local", FakeModelStore.Qwen.Id);
    private const long Gb = 1L << 30;
    private static ChatSettings Auto => new() { Enabled = true, DefaultModel = Local.ToString(), ContextLength = 8192 };

    private static (LlamaCppChatBackend Backend, FakeLlamaRuntime Runtime, string Directory) Native(bool gpu)
    {
        var directory = Path.Combine(Path.GetTempPath(), "ci-load-" + Guid.NewGuid().ToString("N"));
        var runtime = new FakeLlamaRuntime { ProgressTicks = 50 };
        var device = new GpuDevice
        {
            Index = 0, Name = "Discrete Test GPU", Kind = GpuDeviceKind.Discrete, MemoryBytes = 16 * Gb, FreeMemoryBytes = 14 * Gb, ApiVersion = "1.4.0", VendorId = 0x1234,
        };
        if (gpu) runtime.VulkanDevices.Add(new LlamaDevice("Vulkan0", "Discrete Test GPU", "gpu", 14 * Gb, 16 * Gb));
        var probe = new FakeGpuProbe(gpu ? new GpuProbeResult { LoaderFound = true, InstanceVersion = "1.4.0", Devices = [device] }
            : GpuProbeResult.Unavailable(GpuFallbackReasons.NoLoader, "no loader"));
        var backend = new LlamaCppChatBackend(new FakeModelStore(directory), new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, runtime, probe, runtime.Clock)
        {
            SystemMemoryProvider = () => new SystemMemory(32 * Gb, 20 * Gb),
        };
        return (backend, runtime, directory);
    }

    private static Task<ModelPlacement> LoadAsync(LlamaCppChatBackend backend, IModelLoadProgress progress, ChatSettings settings, string instance = ModelInstances.Default,
        CancellationToken cancellationToken = default) =>
        backend.LoadInstanceAsync(new ModelInstanceLoad(Local, instance, settings, 1, InstanceTarget.Automatic) { Progress = progress }, cancellationToken);

    private static void Cleanup(string directory)
    {
        try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
        catch (IOException) { }
    }

    [Fact]
    public async Task The_backend_reports_offloading_and_the_self_test_on_the_first_gpu_load_and_reading_on_the_cpu()
    {
        var (backend, runtime, directory) = Native(gpu: true);
        try
        {
            using var owner = backend;
            var first = new RecordingProgress();
            var placement = await LoadAsync(backend, first, Auto);
            Assert.True(placement.UsesGpu);
            Assert.Equal([ModelLoadPhases.Reading, ModelLoadPhases.Offloading, ModelLoadPhases.SelfTest, ModelLoadPhases.CreatingContext], first.Phases);
            Assert.True(first.SelfTestExpected);
            // The GPU load's ticks and the CPU load inside the self-test, and the self-test's own steps.
            Assert.True(first.Ticks >= 2 * runtime.ProgressTicks, $"{first.Ticks} ticks");

            // The self-test result is remembered: the next load on the device has no self-test.
            await backend.UnloadModelAsync(Local);
            var second = new RecordingProgress();
            await LoadAsync(backend, second, Auto);
            Assert.Equal([ModelLoadPhases.Reading, ModelLoadPhases.Offloading, ModelLoadPhases.CreatingContext], second.Phases);
            Assert.False(second.SelfTestExpected);
            Assert.Equal(runtime.ProgressTicks, second.Ticks);
        }
        finally { Cleanup(directory); }

        var (cpu, _, cpuDirectory) = Native(gpu: false);
        try
        {
            using var owner = cpu;
            var reading = new RecordingProgress();
            Assert.False((await LoadAsync(cpu, reading, Auto)).UsesGpu);
            Assert.Equal([ModelLoadPhases.Reading, ModelLoadPhases.CreatingContext], reading.Phases);
            Assert.Equal(50, reading.Ticks);
        }
        finally { Cleanup(cpuDirectory); }
    }

    [Fact]
    public async Task A_load_that_waits_for_another_load_is_queued_first()
    {
        var (backend, runtime, directory) = Native(gpu: false);
        try
        {
            using var owner = backend;
            runtime.ProgressTicks = 200;
            runtime.TickDelay = TimeSpan.FromMilliseconds(3);
            var first = new RecordingProgress();
            var second = new RecordingProgress();
            var one = LoadAsync(backend, first, Auto);
            await UntilAsync(() => Volatile.Read(ref first.Ticks) > 0, "the first load runs");
            var two = LoadAsync(backend, second, Auto, instance: "1");
            await Task.WhenAll(one, two).WaitAsync(Wait);
            Assert.Equal(ModelLoadPhases.Reading, first.Phases[0]);
            Assert.Equal([ModelLoadPhases.Queued, ModelLoadPhases.Reading, ModelLoadPhases.CreatingContext], second.Phases);
        }
        finally { Cleanup(directory); }
    }

    [Fact]
    public async Task A_cancelled_load_is_stopped_by_the_native_callback()
    {
        var (backend, runtime, directory) = Native(gpu: false);
        try
        {
            using var owner = backend;
            runtime.ProgressTicks = 5_000;
            runtime.TickDelay = TimeSpan.FromMilliseconds(1);
            using var stop = new CancellationTokenSource();
            var progress = new RecordingProgress(stop.Token);
            var load = LoadAsync(backend, progress, Auto, cancellationToken: stop.Token);
            await UntilAsync(() => Volatile.Read(ref progress.Ticks) >= 20, "the load reports");
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load.WaitAsync(Wait));
            Assert.Equal(1, runtime.StoppedByCallback);
            Assert.Equal(1, progress.Refused);
            Assert.True(runtime.TicksDelivered < runtime.ProgressTicks);
            Assert.Null(backend.Placement(Local));
        }
        finally { Cleanup(directory); }
    }
}
