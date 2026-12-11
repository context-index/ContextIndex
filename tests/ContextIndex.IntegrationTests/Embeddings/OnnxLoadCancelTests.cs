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

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Cancelling the load of a local ONNX embedding model (needs CONTEXTINDEX_TEST_MODEL_DIR with multilingual-e5-small): the load runs outside
/// the provider's lock, so the residency is readable while it loads and says so; an administrator's cancel ends the waiting call at once
/// (ONNX Runtime cannot interrupt a session's creation, the load is abandoned), the sessions are disposed as soon as the load returns, the
/// model stays not loaded, and the next call loads it again.
/// </summary>
public sealed class OnnxLoadCancelTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Holds the load at its end (after the sessions were created: the slow step of a real load) until <see cref="Release"/>.</summary>
    private sealed class HoldingLoadPlanner : IEmbeddingDevicePlanner
    {
        private readonly ManualResetEventSlim release = new(true);
        public ManualResetEventSlim Entered { get; } = new(false);
        public int Loads;
        public long Version => 1;

        public void Hold() => release.Reset();
        public void Release() => release.Set();

        public ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken) =>
            ValueTask.FromResult(new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Cpu, Reason = EmbeddingHardwareReasons.ChosenCpu });

        public void Loaded(EmbeddingProfile profile, EmbeddingDevicePlan plan, EmbeddingExecution execution)
        {
            Interlocked.Increment(ref Loads);
            Entered.Set();
            release.Wait(TimeSpan.FromMinutes(1));
        }
    }

    private static OnnxEmbeddingProvider Provider(IEmbeddingDevicePlanner planner)
    {
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR") ?? "";
        Assert.SkipWhen(dir.Length == 0 || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        return new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, 2, new EmbeddingOptions(), planner: planner);
    }

    [Fact]
    public async Task A_cancelled_load_releases_the_waiting_call_at_once_and_its_sessions_when_it_returns()
    {
        var planner = new HoldingLoadPlanner();
        using var provider = Provider(planner);
        Assert.Null(provider.CancelLoad("admin"));

        planner.Hold();
        var call = Task.Run(() => provider.EmbedAsync(["Bestellungen werden nachts archiviert."], EmbeddingPurpose.Query, Ct), Ct);
        Assert.True(planner.Entered.Wait(TimeSpan.FromMinutes(1)), "The load did not start.");
        // The residency is readable while the model loads (the load holds no lock) and says that it loads.
        var loading = provider.Residency;
        Assert.False(loading.Loaded);
        Assert.NotNull(loading.LoadingSince);

        var watch = Stopwatch.StartNew();
        var cancel = provider.CancelLoad("admin");
        Assert.NotNull(cancel);
        var failure = await Assert.ThrowsAsync<EmbeddingLoadCancelledException>(() => call.WaitAsync(TimeSpan.FromSeconds(30), Ct));
        watch.Stop();
        Assert.InRange(watch.ElapsedMilliseconds, 0, 500);
        Assert.Contains("admin", failure.Message);
        // The load still runs (held): it is cancelling, nothing is loaded, and a second cancel has nothing to do.
        Assert.True(provider.Residency is { Loaded: false, Cancelling: true, LoadingSince: null });
        Assert.False(cancel!.Released.IsCompleted);
        Assert.Null(provider.CancelLoad("admin"));

        planner.Release();
        await cancel.Released.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.True(provider.Residency is { Loaded: false, Cancelling: false, LoadingSince: null });
        Assert.False(provider.Execution.Loaded);

        // The next call loads the model again.
        var vectors = await provider.EmbedAsync(["Bestellungen werden nachts archiviert."], EmbeddingPurpose.Query, Ct);
        Assert.Single(vectors);
        Assert.True(provider.Residency.Loaded);
        Assert.Equal(2, Volatile.Read(ref planner.Loads));
    }

    [Fact]
    public async Task Calls_waiting_for_the_same_load_share_it_and_a_call_cancelled_by_its_caller_leaves_the_load_running()
    {
        var planner = new HoldingLoadPlanner();
        using var provider = Provider(planner);
        planner.Hold();
        using var stop = new CancellationTokenSource();
        var stopped = Task.Run(() => provider.EmbedAsync(["eins"], EmbeddingPurpose.Query, stop.Token), Ct);
        Assert.True(planner.Entered.Wait(TimeSpan.FromMinutes(1)), "The load did not start.");
        var other = Task.Run(() => provider.EmbedAsync(["zwei"], EmbeddingPurpose.Query, Ct), Ct);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stopped.WaitAsync(TimeSpan.FromSeconds(30), Ct));
        planner.Release();
        Assert.Single(await other.WaitAsync(TimeSpan.FromSeconds(60), Ct));
        Assert.Equal(1, Volatile.Read(ref planner.Loads));
        Assert.True(provider.Residency.Loaded);
    }
}
