// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Opt-in, on a real machine: <c>CONTEXTINDEX_TEST_LOAD_PROGRESS=1</c> with <c>CONTEXTINDEX_TEST_REASONING_MODELS_DIR</c> (a chat models folder
/// with <c>&lt;model id&gt;/&lt;catalog file&gt;</c>) and <c>CONTEXTINDEX_TEST_REASONING_MODEL</c> (default <c>qwen3-1.7b-q8</c>);
/// <c>CONTEXTINDEX_TEST_GPU_MODE</c> = <c>auto</c> (default: the GPU, with its self-test on a first load) or <c>off</c> (CPU). The real backend
/// loads the model with llama.cpp's progress callback: every native tick (time, phase, value, thread), the tracker's percent every 100 ms and
/// the published updates are recorded; then a second load is cancelled after a few ticks and must stop through the callback. The summary is
/// written to the test output and appended as a JSON line to <c>CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS</c>. One mode per test process (the
/// native runtime is chosen once).
/// </summary>
public sealed class ChatLoadProgressRealTests
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_LOAD_PROGRESS") == "1";
    private static readonly string ModelId = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODEL") is { Length: > 0 } id ? id : "qwen3-1.7b-q8";
    private static readonly string? ModelsDirectory = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_REASONING_MODELS_DIR") is { Length: > 0 } path
                                                       && ChatModelCatalog.Find(ModelId) is { } model && File.Exists(Path.Combine(path, ModelId, model.FileName)) ? path : null;
    private static readonly string Mode = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_GPU_MODE") is { Length: > 0 } mode ? mode : "auto";

    private sealed class Store(string directory, ChatCatalogModel model) : IChatModelStore
    {
        public string ModelsDirectory => directory;

        public IReadOnlyList<InstalledChatModel> List() =>
        [
            new()
            {
                Id = model.Id, DisplayName = model.DisplayName, FileName = model.FileName, FilePath = Path.Combine(directory, model.Id, model.FileName), SizeBytes = model.SizeBytes,
                Source = ChatModelSources.Catalog, CatalogId = model.Id, Verified = true,
            },
        ];

        public InstalledChatModel? Find(string id) => List().FirstOrDefault(m => m.Id == id);
    }

    /// <summary>Records every phase and native tick (with the time and the thread), then forwards to the tracker.</summary>
    private sealed class TimedProgress(ModelLoadTracker inner, Stopwatch watch, Action<int>? onTick = null) : IModelLoadProgress
    {
        private string phase = ModelLoadPhases.Queued;
        private int ticks;
        public ConcurrentQueue<(double Ms, string Phase, double Value, int Thread)> Ticks { get; } = new();
        public ConcurrentQueue<(double Ms, string Phase)> Phases { get; } = new();
        public int Refused;
        public CancellationToken CancellationToken => inner.CancellationToken;

        public void Phase(string next)
        {
            phase = next;
            Phases.Enqueue((watch.Elapsed.TotalMilliseconds, next));
            inner.Phase(next);
        }

        public void ExpectSelfTest() => inner.ExpectSelfTest();

        public bool Report(double fraction)
        {
            Ticks.Enqueue((watch.Elapsed.TotalMilliseconds, phase, fraction, Environment.CurrentManagedThreadId));
            onTick?.Invoke(Interlocked.Increment(ref ticks));
            var go = inner.Report(fraction);
            if (!go) Interlocked.Increment(ref Refused);
            return go;
        }
    }

    private static ChatSettings Settings() => new()
    {
        Enabled = true, DefaultModel = "local:" + ModelId, ContextLength = 4096, Runtime = new ChatRuntimeSettings { EnergySaving = false },
        GpuAcceleration = Mode == "off" ? GpuAccelerationModes.Off : GpuAccelerationModes.Auto,
    };

    private static Dictionary<string, object?> Summary(TimedProgress timed)
    {
        var ticks = timed.Ticks.ToList();
        return ticks.GroupBy(t => t.Phase).ToDictionary(g => g.Key, object? (g) =>
        {
            var list = g.ToList();
            var gaps = list.Zip(list.Skip(1), (a, b) => b.Ms - a.Ms).ToList();
            return new Dictionary<string, object?>
            {
                ["ticks"] = list.Count, ["firstMs"] = Math.Round(list[0].Ms), ["lastMs"] = Math.Round(list[^1].Ms), ["min"] = Math.Round(list.Min(t => t.Value), 4),
                ["max"] = Math.Round(list.Max(t => t.Value), 4), ["monotonic"] = list.Zip(list.Skip(1), (a, b) => b.Value >= a.Value).All(x => x),
                ["maxGapMs"] = gaps.Count == 0 ? 0 : Math.Round(gaps.Max(), 1), ["medianGapMs"] = gaps.Count == 0 ? 0 : Math.Round(gaps.Order().ElementAt(gaps.Count / 2), 2),
                ["threads"] = list.Select(t => t.Thread).Distinct().Count(),
            };
        });
    }

    [Fact]
    public async Task The_native_progress_callback_reports_a_real_load_and_stops_a_cancelled_one()
    {
        Assert.SkipWhen(!Enabled || ModelsDirectory is null,
            "Set CONTEXTINDEX_TEST_LOAD_PROGRESS=1 and CONTEXTINDEX_TEST_REASONING_MODELS_DIR (optionally CONTEXTINDEX_TEST_REASONING_MODEL, CONTEXTINDEX_TEST_GPU_MODE).");
        var catalog = ChatModelCatalog.Find(ModelId)!;
        using var loggers = LoggerFactory.Create(b => b.AddSimpleConsole(o => o.SingleLine = true).SetMinimumLevel(LogLevel.Information));
        using var backend = new LlamaCppChatBackend(new Store(ModelsDirectory!, catalog), new ChatOptions(), loggers.CreateLogger<LlamaCppChatBackend>(), new LlamaNativeRuntime(),
            new VulkanGpuProbe(loggers.CreateLogger<VulkanGpuProbe>()), TimeProvider.System);
        var model = ChatModelRef.Parse("local:" + ModelId);
        var settings = Settings();

        // 1. A whole load: the ticks of llama.cpp's callback, the bar every 100 ms and the published updates.
        var watch = Stopwatch.StartNew();
        var published = 0;
        var tracker = new ModelLoadTracker(ModelInstances.Default, TimeProvider.System, null, CancellationToken.None, () => Interlocked.Increment(ref published));
        var timed = new TimedProgress(tracker, watch);
        var samples = new ConcurrentQueue<(double Ms, string Phase, int Percent, bool Estimated)>();
        using var stopSampling = new CancellationTokenSource();
        var sampler = Task.Run(async () =>
        {
            while (!stopSampling.IsCancellationRequested)
            {
                var now = tracker.Snapshot();
                samples.Enqueue((Math.Round(watch.Elapsed.TotalMilliseconds), now.Phase, now.Percent, now.Estimated));
                try { await Task.Delay(100, stopSampling.Token); }
                catch (OperationCanceledException) { }
            }
        });
        tracker.Begin();
        var placement = await backend.LoadInstanceAsync(new ModelInstanceLoad(model, ModelInstances.Default, settings, 1, InstanceTarget.Automatic) { Progress = timed }, CancellationToken.None);
        tracker.Complete();
        var loadMs = watch.Elapsed.TotalMilliseconds;
        await stopSampling.CancelAsync();
        await sampler;
        var timeline = samples.ToList();

        // 2. A cancelled load: cancelled at the fifth native tick; the callback must stop llama.cpp.
        await backend.UnloadModelAsync(model);
        using var cancel = new CancellationTokenSource();
        var cancelWatch = Stopwatch.StartNew();
        double cancelledAt = -1;
        var cancelTracker = new ModelLoadTracker(ModelInstances.Default, TimeProvider.System, null, cancel.Token);
        var cancelTimed = new TimedProgress(cancelTracker, cancelWatch, count =>
        {
            if (count != 5) return;
            cancelledAt = cancelWatch.Elapsed.TotalMilliseconds;
            cancel.Cancel();
        });
        Exception? cancelError = null;
        try
        {
            await backend.LoadInstanceAsync(new ModelInstanceLoad(model, ModelInstances.Default, settings, 1, InstanceTarget.Automatic) { Progress = cancelTimed }, cancel.Token);
        }
        catch (Exception ex)
        {
            cancelError = ex;
        }
        var abortedMs = cancelWatch.Elapsed.TotalMilliseconds;

        var line = new Dictionary<string, object?>
        {
            ["model"] = ModelId, ["mode"] = Mode, ["native"] = backend.GetStatus().NativeLibrary, ["placement"] = ChatModelRuntime.Describe(placement), ["loadMs"] = Math.Round(loadMs),
            ["phases"] = timed.Phases.Select(p => $"{Math.Round(p.Ms)} ms {p.Phase}").ToList(), ["ticksTotal"] = timed.Ticks.Count, ["byPhase"] = Summary(timed),
            ["published"] = published,
            ["percentTimeline"] = timeline.Where((s, i) => i == 0 || s.Percent != timeline[i - 1].Percent || s.Phase != timeline[i - 1].Phase)
                .Select(s => $"{s.Ms} ms {s.Percent}% {s.Phase}{(s.Estimated ? " (estimated)" : "")}").ToList(),
            ["cancel"] = new Dictionary<string, object?>
            {
                ["error"] = cancelError?.GetType().Name, ["message"] = cancelError?.Message, ["cancelledAtMs"] = Math.Round(cancelledAt), ["endedAtMs"] = Math.Round(abortedMs),
                ["ticksBeforeCancel"] = cancelTimed.Ticks.Count(t => t.Ms <= cancelledAt), ["ticksAfterCancel"] = cancelTimed.Ticks.Count(t => t.Ms > cancelledAt),
                ["refusedByCallback"] = cancelTimed.Refused, ["loadedAfterwards"] = backend.Placement(model) is not null,
            },
        };
        var json = JsonSerializer.Serialize(line, new JsonSerializerOptions { WriteIndented = true });
        TestContext.Current.SendDiagnosticMessage(json);
        Console.WriteLine("[load-progress] " + json);
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS") is { Length: > 0 } file)
            await File.AppendAllTextAsync(file, JsonSerializer.Serialize(line) + "\n");
        await backend.UnloadAsync();

        Assert.NotEmpty(timed.Ticks);
        Assert.Equal(100, tracker.Snapshot().Percent);
        Assert.True(timeline.Zip(timeline.Skip(1), (a, b) => b.Percent >= a.Percent).All(x => x), "the percent went back");
        Assert.All(timeline.Where(s => s.Phase != ModelLoadPhases.Ready), s => Assert.InRange(s.Percent, 0, 99));
        Assert.IsAssignableFrom<OperationCanceledException>(cancelError);
        Assert.True(cancelTimed.Refused >= 1, "the callback never returned false");
        Assert.Null(backend.Placement(model));
    }
}
