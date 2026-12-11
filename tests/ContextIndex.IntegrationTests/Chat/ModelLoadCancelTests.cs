// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Cancelling a model load (owner report 2026-11-27: "when a model is loading, why can I not cancel the loading?"): an administrator's cancel
/// stops the load through llama.cpp's progress callback within a second, leaves the model not loaded with nothing held by the backend,
/// records the event; questions that waited for the load end with "load cancelled" and do not load it again; a load cancelled after its
/// weights were in is unloaded again; an eject of a loading model cancels it; a GPU self-test cancelled midway releases the GPU weights.
/// </summary>
public sealed class ModelLoadCancelTests
{
    private static readonly ChatModelRef Alpha = new(FakeResidentBackend.ProviderName, "alpha");
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    private readonly FakeResidentBackend backend = new();
    private readonly ChatModelRuntime runtime;

    public ModelLoadCancelTests() => runtime = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance);

    private static ChatSettings Settings(int parallel = 1) => new()
    {
        Enabled = true, DefaultModel = Alpha.ToString(), MaxConcurrentGenerations = 8, MaxQueueLength = 8,
        Runtime = new ChatRuntimeSettings { DefaultParallelChats = parallel },
    };

    private async Task<string> AskAsync(ChatSettings settings, CancellationToken cancellationToken = default)
    {
        var parts = new List<string>();
        await foreach (var token in runtime.GenerateAsync(new GenerationRequest
                       {
                           Model = Alpha, Settings = settings, Messages = [new ChatPromptMessage(ChatPromptMessage.User, "hello")],
                       }, new GenerationStats(), new GenerationProgress(), cancellationToken))
            parts.Add(token);
        return string.Concat(parts);
    }

    private static async Task UntilAsync(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow + Wait;
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("Timed out waiting for: " + what);
            await Task.Delay(5);
        }
    }

    /// <summary>
    /// A minute-long native load like llama.cpp's: the callback every few milliseconds; false aborts it (once <c>abort</c> is set, when
    /// given: until then the load is still loading after a cancel).
    /// </summary>
    private int NativeLoads;
    private int Stopped;

    private void LongNativeLoad(ManualResetEventSlim? abort = null) => backend.LoadScript = (load, _) =>
    {
        Interlocked.Increment(ref NativeLoads);
        load.Progress!.Phase(ModelLoadPhases.Offloading);
        return Task.Factory.StartNew(() =>
        {
            for (var i = 1; i <= 20_000; i++)
            {
                Thread.Sleep(3);
                if (!load.Progress.Report(i / 20_000.0))
                {
                    abort?.Wait();
                    Interlocked.Increment(ref Stopped);
                    throw new OperationCanceledException("The progress callback returned false.");
                }
            }
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
    };

    private ModelRuntimeStatus? Status(ChatSettings settings) => runtime.GetStatus(settings).Models.SingleOrDefault(m => m.Ref == Alpha.ToString());

    [Fact]
    public async Task An_administrator_cancels_a_running_load_within_a_second_and_the_model_is_left_not_loaded()
    {
        LongNativeLoad();
        var settings = Settings();
        var load = runtime.LoadAsync(Alpha, settings, "admin", "u1", CancellationToken.None);
        await UntilAsync(() => Status(settings)?.LoadProgress is { Percent: > 0 }, "the load reports progress");
        Assert.True(runtime.IsLoaded(Alpha));

        var watch = Stopwatch.StartNew();
        var result = await runtime.CancelLoadAsync(Alpha, "admin", "u1");
        watch.Stop();

        Assert.True(result.Stopped);
        Assert.InRange(result.StopMilliseconds!.Value, 0, 1000);
        Assert.InRange(watch.ElapsedMilliseconds, 0, 1500);
        Assert.Equal(ModelLoadPhases.Offloading, result.Phase);
        var failure = await Assert.ThrowsAsync<ChatModelLoadCancelledException>(() => load.WaitAsync(Wait));
        Assert.Equal(ServiceMessages.Format(ServiceMessages.ChatModelLoadCancelled, Alpha.ToString()), failure.Message);
        Assert.Equal(1, Volatile.Read(ref Stopped));
        Assert.Empty(backend.Loaded);
        Assert.Empty(backend.Loads);
        var status = Status(settings)!;
        Assert.Equal(ModelRuntimeStates.NotLoaded, status.State);
        Assert.Null(status.LoadProgress);
        Assert.False(status.LoadCancelling);
        Assert.Null(status.LastError);
        var cancelled = Assert.Single(status.Events, e => e.Kind == ModelRuntimeEventKinds.LoadCancelled);
        Assert.Equal("admin", cancelled.Actor);
        Assert.Contains("stopped", cancelled.Detail);
        Assert.False(runtime.IsLoaded(Alpha));

        // Nothing is left behind: the model loads again normally afterwards.
        backend.LoadScript = null;
        await runtime.LoadAsync(Alpha, settings, "admin", "u1", CancellationToken.None);
        Assert.Equal([Alpha.Name], backend.Loaded);
    }

    [Fact]
    public async Task Questions_that_waited_for_a_cancelled_load_end_with_load_cancelled_and_never_load_it_again()
    {
        LongNativeLoad();
        var settings = Settings(parallel: 1);
        // The first question loads the model; the second waits for a slot (parallel chats 1), the third arrives after the cancel.
        var first = AskAsync(settings);
        await UntilAsync(() => Status(settings)?.LoadProgress is { Percent: > 0 }, "the first question loads the model");
        var second = AskAsync(settings);
        await UntilAsync(() => Status(settings)?.Queued == 1, "the second question waits");

        var result = await runtime.CancelLoadAsync(Alpha, "admin", null);
        Assert.True(result.Stopped);
        await Assert.ThrowsAsync<ChatModelLoadCancelledException>(() => first.WaitAsync(Wait));
        await Assert.ThrowsAsync<ChatModelLoadCancelledException>(() => second.WaitAsync(Wait));
        Assert.Equal(1, Volatile.Read(ref NativeLoads));
        Assert.Empty(backend.Loaded);
        Assert.Equal(0, runtime.Load.Active);
        Assert.Equal(0, runtime.Load.Waiting);

        // A question asked after the cancel loads the model again (automatic loading is on).
        backend.LoadScript = null;
        Assert.NotEmpty(await AskAsync(settings).WaitAsync(Wait));
        Assert.Equal([Alpha.Name], backend.Loaded);
    }

    [Fact]
    public async Task A_load_cancelled_when_its_weights_are_already_in_is_unloaded_again()
    {
        // A backend step that does not observe the cancel (the native load returned already): the runtime unloads what it loaded.
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        backend.LoadScript = async (_, _) =>
        {
            entered.TrySetResult();
            await proceed.Task;
        };
        var settings = Settings();
        var load = runtime.LoadAsync(Alpha, settings, "admin", null, CancellationToken.None);
        await entered.Task.WaitAsync(Wait);
        var cancel = runtime.CancelLoadAsync(Alpha, "admin", null);
        await UntilAsync(() => Status(settings)?.LoadCancelling == true, "the cancel is pending");
        proceed.TrySetResult();
        var result = await cancel.WaitAsync(Wait);
        Assert.True(result.Stopped);
        await Assert.ThrowsAsync<ChatModelLoadCancelledException>(() => load.WaitAsync(Wait));
        Assert.Empty(backend.Loaded);
        Assert.Contains(Alpha.Name, backend.Unloads);
        Assert.Equal(ModelRuntimeStates.NotLoaded, Status(settings)!.State);
    }

    [Fact]
    public async Task Eject_of_a_model_that_is_loading_cancels_the_load_instead_of_waiting_for_it()
    {
        LongNativeLoad();
        var settings = Settings();
        var load = runtime.LoadAsync(Alpha, settings, "admin", null, CancellationToken.None);
        await UntilAsync(() => Status(settings)?.LoadProgress is { Percent: > 0 }, "the load reports progress");
        var watch = Stopwatch.StartNew();
        var ejected = await runtime.EjectAsync(Alpha, force: false, "admin", null);
        Assert.InRange(watch.ElapsedMilliseconds, 0, 1500);
        Assert.True(ejected.Unloaded);
        Assert.Equal(0, ejected.Waiting);
        await Assert.ThrowsAsync<ChatModelLoadCancelledException>(() => load.WaitAsync(Wait));
        Assert.Empty(backend.Loaded);
    }

    [Fact]
    public async Task A_model_that_is_not_loading_cannot_be_cancelled_and_a_second_cancel_joins_the_first()
    {
        var settings = Settings();
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.CancelLoadAsync(Alpha, "admin", null));
        await runtime.LoadAsync(Alpha, settings, "admin", null, CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() => runtime.CancelLoadAsync(Alpha, "admin", null));

        await runtime.EjectAsync(Alpha, force: false, "admin", null);
        // The load ends only after both cancels were made: on a busy runner the whole stop can run before the second call starts, and a load
        // that already ended is rightly refused as not loading.
        using var abort = new ManualResetEventSlim();
        LongNativeLoad(abort);
        var load = runtime.LoadAsync(Alpha, settings, "admin", null, CancellationToken.None);
        await UntilAsync(() => Status(settings)?.LoadProgress is { Percent: > 0 }, "the load reports progress");
        var first = runtime.CancelLoadAsync(Alpha, "admin", null);
        var second = runtime.CancelLoadAsync(Alpha, "other", null);
        abort.Set();
        var both = await Task.WhenAll(first, second);
        Assert.All(both, r => Assert.True(r.Stopped));
        await Assert.ThrowsAsync<ChatModelLoadCancelledException>(() => load.WaitAsync(Wait));
        Assert.Single(Status(settings)!.Events, e => e.Kind == ModelRuntimeEventKinds.LoadCancelled);
    }

    [Fact]
    public async Task A_load_waiting_for_another_models_load_is_cancelled_while_it_waits()
    {
        // The backend's queue: the load waits (phase queued) with the load's token, so the cancel ends the wait at once.
        backend.LoadScript = (load, cancellationToken) =>
        {
            load.Progress!.Phase(ModelLoadPhases.Queued);
            return Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        };
        var settings = Settings();
        var load = runtime.LoadAsync(Alpha, settings, "admin", null, CancellationToken.None);
        await UntilAsync(() => Status(settings)?.State == ModelRuntimeStates.Loading, "the load waits");
        var result = await runtime.CancelLoadAsync(Alpha, "admin", null);
        Assert.True(result.Stopped);
        Assert.InRange(result.StopMilliseconds!.Value, 0, 1000);
        await Assert.ThrowsAsync<ChatModelLoadCancelledException>(() => load.WaitAsync(Wait));
    }

    // ---- The llama.cpp backend: a cancel during the GPU self-test ----

    private static readonly ChatModelRef Local = new("local", FakeModelStore.Qwen.Id);
    private const long Gb = 1L << 30;

    [Fact]
    public async Task A_load_cancelled_during_the_gpu_self_test_releases_the_weights_on_the_gpu()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ci-cancel-" + Guid.NewGuid().ToString("N"));
        var native = new FakeLlamaRuntime { ProgressTicks = 20, CpuTokenDelay = TimeSpan.FromMilliseconds(200), GpuTokenDelay = TimeSpan.FromMilliseconds(200) };
        native.VulkanDevices.Add(new LlamaDevice("Vulkan0", "Discrete Test GPU", "gpu", 14 * Gb, 16 * Gb));
        var device = new GpuDevice
        {
            Index = 0, Name = "Discrete Test GPU", Kind = GpuDeviceKind.Discrete, MemoryBytes = 16 * Gb, FreeMemoryBytes = 14 * Gb, ApiVersion = "1.4.0", VendorId = 0x1234,
        };
        var probe = new FakeGpuProbe(new GpuProbeResult { LoaderFound = true, InstanceVersion = "1.4.0", Devices = [device] });
        try
        {
            using var llama = new LlamaCppChatBackend(new FakeModelStore(directory), new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, native, probe, native.Clock)
            {
                SystemMemoryProvider = () => new SystemMemory(32 * Gb, 20 * Gb),
            };
            using var stop = new CancellationTokenSource();
            var progress = new PhaseProgress(stop.Token);
            var settings = new ChatSettings { Enabled = true, DefaultModel = Local.ToString(), ContextLength = 8192 };
            var load = llama.LoadInstanceAsync(new ModelInstanceLoad(Local, ModelInstances.Default, settings, 1, InstanceTarget.Automatic) { Progress = progress }, stop.Token);
            await UntilAsync(() => progress.Has(ModelLoadPhases.SelfTest), "the self-test runs");
            await stop.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => load.WaitAsync(Wait));
            Assert.NotEmpty(native.Created);
            Assert.Equal(0, native.Undisposed);
            Assert.Null(llama.Placement(Local));
        }
        finally
        {
            try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
            catch (IOException) { }
        }
    }

    private sealed class PhaseProgress(CancellationToken cancellationToken) : IModelLoadProgress
    {
        private readonly Lock gate = new();
        private readonly List<string> phases = [];
        public CancellationToken CancellationToken => cancellationToken;

        public void Phase(string phase)
        {
            lock (gate) phases.Add(phase);
        }

        public bool Has(string phase)
        {
            lock (gate) return phases.Contains(phase);
        }

        public void ExpectSelfTest() { }
        public bool Report(double fraction) => !cancellationToken.IsCancellationRequested;
    }
}
