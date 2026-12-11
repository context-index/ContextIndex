// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.LlamaCpp;
using ContextIndex.Modules.Chat;
using ContextIndex.Modules.Chat.Models;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Chat;

/// <summary>
/// Measures cancelling real loads on this machine (explicit: set CONTEXTINDEX_TEST_CANCEL_CHAT_DIR to a folder with the Gemma 3 4B catalog
/// file, read only, and CONTEXTINDEX_TEST_CANCEL_EMBEDDING_DIR to a folder with an ONNX model; markers are written to a temporary folder):
/// a chat model is cancelled 2 s into its load on the GPU and on the CPU, an embedding model while it loads; the time to stop and the
/// process memory and the GPU's free memory before, while loading and after are written to the test output.
/// </summary>
public sealed class ModelLoadCancelRealTests
{
    private static readonly ChatCatalogModel Gemma = ChatModelCatalog.Find("gemma-3-4b-it-q4km")!;

    private sealed class Store(string models, string markers) : IChatModelStore
    {
        public string ModelsDirectory => markers;

        public IReadOnlyList<InstalledChatModel> List() =>
            File.Exists(Path.Combine(models, Gemma.Id, Gemma.FileName))
                ? [new InstalledChatModel
                {
                    Id = Gemma.Id, DisplayName = Gemma.DisplayName, FileName = Gemma.FileName, FilePath = Path.Combine(models, Gemma.Id, Gemma.FileName), SizeBytes = Gemma.SizeBytes,
                    Source = ChatModelSources.Catalog, CatalogId = Gemma.Id, Verified = true,
                }]
                : [];

        public InstalledChatModel? Find(string id) => List().FirstOrDefault(m => m.Id == id);
    }

    private static string Mb(long bytes) => $"{bytes / 1048576.0:0} MB";

    private static (long Private, long WorkingSet) Memory()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        using var process = Process.GetCurrentProcess();
        return (process.PrivateMemorySize64, process.WorkingSet64);
    }

    [Fact(Explicit = true)]
    public async Task A_real_chat_model_load_is_cancelled_within_a_second_and_its_memory_is_released()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_CANCEL_CHAT_DIR") ?? "";
        Assert.SkipWhen(!File.Exists(Path.Combine(dir, Gemma.Id, Gemma.FileName)), "Set CONTEXTINDEX_TEST_CANCEL_CHAT_DIR to a folder with the Gemma 3 4B catalog file.");
        var output = TestContext.Current.TestOutputHelper!;
        // The backend's markers (GPU self-test results): CONTEXTINDEX_TEST_CANCEL_MARKERS keeps them between runs, else a temporary folder.
        var keep = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_CANCEL_MARKERS") is { Length: > 0 };
        var markers = keep ? Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_CANCEL_MARKERS")! : Path.Combine(Path.GetTempPath(), "ci-cancel-real-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(markers);
        var native = new LlamaNativeRuntime();
        using var backend = new LlamaCppChatBackend(new Store(dir, markers), new ChatOptions(), NullLogger<LlamaCppChatBackend>.Instance, native,
            new VulkanGpuProbe(NullLogger<VulkanGpuProbe>.Instance));
        var runtime = new ChatModelRuntime([backend], NullLogger<ChatModelRuntime>.Instance);
        var model = new ChatModelRef("local", Gemma.Id);
        foreach (var mode in new[] { GpuAccelerationModes.Auto, GpuAccelerationModes.Off })
        {
            var settings = new ChatSettings
            {
                Enabled = true, ContextLength = 4096, GpuAcceleration = mode, Runtime = new ChatRuntimeSettings { EnergySaving = false },
            };
            // A full load first (the native runtime and the GPU are initialized, the self-test is done, the file is in the cache): its duration.
            var fullWatch = Stopwatch.StartNew();
            await runtime.LoadAsync(model, settings, "measure", null, CancellationToken.None);
            var full = fullWatch.Elapsed;
            output.WriteLine($"{mode}: full load {full.TotalMilliseconds:0} ms ({ChatModelRuntime.Describe(backend.Placement(model)!)})");
            await runtime.EjectAsync(model, force: true, "measure", null);
            var before = Memory();
            var gpuBefore = native.Devices().Where(d => d.IsVulkan).Select(d => d.FreeBytes).FirstOrDefault();
            // Cancelled 2 s into the load, or halfway when the whole load takes less.
            var delay = TimeSpan.FromMilliseconds(Math.Min(2000, full.TotalMilliseconds / 2));
            var watch = Stopwatch.StartNew();
            var load = runtime.LoadAsync(model, settings, "measure", null, CancellationToken.None);
            await Task.WhenAny(load, Task.Delay(delay));
            await CancelMeasuredAsync(runtime, backend, native, model, settings, load, watch, before, gpuBefore, $"{mode}, {delay.TotalMilliseconds:0} ms in");

            // Once llama.cpp reports progress (its tensors are read: the callback is consulted for every batch).
            before = Memory();
            watch.Restart();
            load = runtime.LoadAsync(model, settings, "measure", null, CancellationToken.None);
            while (!load.IsCompleted && runtime.GetStatus(settings).Models.Single(m => m.Ref == model.ToString()).LoadProgress is not { Percent: >= 10 }) await Task.Delay(5);
            await CancelMeasuredAsync(runtime, backend, native, model, settings, load, watch, before, gpuBefore, $"{mode}, at 10 %");
        }
        try { if (!keep) Directory.Delete(markers, recursive: true); }
        catch (IOException) { }
    }

    private static async Task CancelMeasuredAsync(ChatModelRuntime runtime, LlamaCppChatBackend backend, LlamaNativeRuntime native, ChatModelRef model, ChatSettings settings,
        Task load, Stopwatch watch, (long Private, long WorkingSet) before, long gpuBefore, string mode)
    {
        var output = TestContext.Current.TestOutputHelper!;
        {
            if (load.IsCompleted)
            {
                output.WriteLine($"{mode}: the load finished before the cancel ({watch.ElapsedMilliseconds} ms) - nothing to cancel");
                await runtime.EjectAsync(model, force: true, "measure", null);
                return;
            }
            var progress = runtime.GetStatus(settings).Models.Single(m => m.Ref == model.ToString()).LoadProgress;
            using (var process = Process.GetCurrentProcess())
                output.WriteLine($"{mode}: at the cancel ({watch.ElapsedMilliseconds} ms): phase {progress?.Phase} {progress?.Percent} %, private {Mb(process.PrivateMemorySize64)}, " +
                                 $"working set {Mb(process.WorkingSet64)}, GPU free {Mb(native.Devices().Where(d => d.IsVulkan).Select(d => d.FreeBytes).FirstOrDefault())}");
            var cancelWatch = Stopwatch.StartNew();
            var result = await runtime.CancelLoadAsync(model, "measure", null);
            cancelWatch.Stop();
            await Assert.ThrowsAsync<ChatModelLoadCancelledException>(() => load.WaitAsync(TimeSpan.FromSeconds(30)));
            var after = Memory();
            var gpuAfter = native.Devices().Where(d => d.IsVulkan).Select(d => d.FreeBytes).FirstOrDefault();
            output.WriteLine($"{mode}: stopped {result.StopMilliseconds} ms after the cancel (call returned in {cancelWatch.ElapsedMilliseconds} ms); " +
                             $"private {Mb(before.Private)} before → {Mb(after.Private)} after, working set {Mb(before.WorkingSet)} → {Mb(after.WorkingSet)}, " +
                             $"GPU free {Mb(gpuBefore)} → {Mb(gpuAfter)}");
            Assert.True(result.Stopped);
            // Before llama.cpp's first progress callback (it allocates the buffers) the native load cannot be interrupted; from then on it stops at once.
            Assert.InRange(result.StopMilliseconds!.Value, 0, 3000);
            Assert.Null(backend.Placement(model));
            Assert.Equal(ModelRuntimeStates.NotLoaded, runtime.GetStatus(settings).Models.Single(m => m.Ref == model.ToString()).State);
        }
    }

    private sealed class CpuPlanner : IEmbeddingDevicePlanner
    {
        public long Version => 1;

        public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Cpu, Reason = EmbeddingHardwareReasons.ChosenCpu });
    }

    [Fact(Explicit = true)]
    public async Task A_real_embedding_model_load_is_abandoned_at_once_and_its_sessions_released_when_onnx_runtime_returns()
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_CANCEL_EMBEDDING_DIR") ?? "";
        Assert.SkipWhen(!File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_CANCEL_EMBEDDING_DIR to a folder with model.onnx and tokenizer.json.");
        var output = TestContext.Current.TestOutputHelper!;
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        profile.Dimensions = 0;
        string[] text = ["Bestellungen werden nachts archiviert."];

        // The full load once (its duration), then the load cancelled halfway (at most 2 s in).
        TimeSpan full;
        using (var warm = new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, 2, new EmbeddingOptions(), planner: new CpuPlanner()))
        {
            var watch = Stopwatch.StartNew();
            await warm.EmbedAsync(text, EmbeddingPurpose.Query, CancellationToken.None);
            full = watch.Elapsed;
        }
        var before = Memory();
        using var provider = new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, 2, new EmbeddingOptions(), planner: new CpuPlanner());
        var call = Task.Run(() => provider.EmbedAsync(text, EmbeddingPurpose.Query, CancellationToken.None));
        var delay = TimeSpan.FromMilliseconds(Math.Min(2000, full.TotalMilliseconds / 2));
        await Task.Delay(delay);
        var during = Memory();
        var watchCancel = Stopwatch.StartNew();
        var cancel = provider.CancelLoad("measure");
        Assert.NotNull(cancel);
        await Assert.ThrowsAsync<EmbeddingLoadCancelledException>(() => call.WaitAsync(TimeSpan.FromSeconds(30)));
        var returned = watchCancel.ElapsedMilliseconds;
        await cancel!.Released.WaitAsync(TimeSpan.FromSeconds(120));
        var released = watchCancel.ElapsedMilliseconds;
        var after = Memory();
        output.WriteLine($"{profile.Model}: full load {full.TotalMilliseconds:0} ms on the CPU; cancelled {delay.TotalMilliseconds:0} ms in: the call ended {returned} ms after the cancel, " +
                         $"the sessions were released {released} ms after it; private {Mb(before.Private)} before → {Mb(during.Private)} while loading → {Mb(after.Private)} after, " +
                         $"working set {Mb(before.WorkingSet)} → {Mb(during.WorkingSet)} → {Mb(after.WorkingSet)}");
        Assert.InRange(returned, 0, 500);
        Assert.False(provider.Residency.Loaded);
    }
}
