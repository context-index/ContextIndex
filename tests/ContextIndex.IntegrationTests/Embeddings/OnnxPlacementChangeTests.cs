// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// Placement changes while calls wait for the model (no model needed: the loads are simulated, <see cref="OnnxEmbeddingProvider.LoadForTests"/>).
/// Calls planned for different placements must not cancel each other's loads in turn: the newest placement wins, the calls of an older plan
/// join its load, and every call completes. Before the fix, two groups of waiting calls abandoned each other's loads forever
/// (<c>OnnxAccelerationTests.Calls_running_during_a_placement_change_complete</c> hung on CI).
/// </summary>
public sealed class OnnxPlacementChangeTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The calls must complete well within this (a load takes 20 ms).</summary>
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(30);

    private static readonly EmbeddingDevicePlan Cpu = new() { Choice = EmbeddingDeviceChoices.Cpu, Reason = EmbeddingHardwareReasons.ChosenCpu };

    private static readonly EmbeddingDevicePlan Gpu = new()
    {
        Choice = "gpu:uuid:aa", Gpu = new EmbeddingGpu { StableId = "uuid:aa", Name = "Test GPU", AdapterIndex = 7 },
    };

    /// <summary>
    /// The first <c>calls</c> plan requests see another version each and get the other placement (CPU, GPU, CPU, ...); they are held until all of
    /// them were made, so the calls of both placements wait for the model at the same time. Later requests are answered at once (the version
    /// then stays).
    /// </summary>
    private sealed class FlippingPlanner(int calls) : IEmbeddingDevicePlanner
    {
        private readonly TaskCompletionSource all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private long version;
        private int requests;

        public long Version => Interlocked.Read(ref version);

        public EmbeddingDevicePlan? Last { get; private set; }

        public async ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken)
        {
            var request = Interlocked.Increment(ref requests);
            var plan = request % 2 == 0 ? Gpu : Cpu;
            Last = plan;
            if (request > calls) return plan;
            Interlocked.Increment(ref version);
            if (request == calls) all.TrySetResult();
            await all.Task.WaitAsync(cancellationToken);
            return plan;
        }
    }

    /// <summary>A planner whose plan the test sets; each change is a new version.</summary>
    private sealed class SettablePlanner : IEmbeddingDevicePlanner
    {
        private long version;
        public EmbeddingDevicePlan Plan { get; private set; } = Cpu;
        public long Version => Interlocked.Read(ref version);
        /// <summary>Holds the next plan request until released (null: answered at once).</summary>
        public TaskCompletionSource? HoldNext { get; set; }
        public TaskCompletionSource HeldEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Set(EmbeddingDevicePlan plan)
        {
            Plan = plan;
            Interlocked.Increment(ref version);
        }

        public async ValueTask<EmbeddingDevicePlan> PlanAsync(EmbeddingProfile profile, CancellationToken cancellationToken)
        {
            var plan = Plan;
            if (HoldNext is { } hold)
            {
                HoldNext = null;
                HeldEntered.TrySetResult();
                await hold.Task.WaitAsync(cancellationToken);
            }
            return plan;
        }
    }

    private sealed class Loads
    {
        private readonly Lock gate = new();
        public List<string> Started { get; } = [];
        public int Completed;
        public int Running;
        public int MaxRunning;
        /// <summary>Holds every load until set (default: open).</summary>
        public ManualResetEventSlim Open { get; } = new(true);

        public void Load(EmbeddingDevicePlan plan, CancellationToken cancellation)
        {
            lock (gate)
            {
                Started.Add(plan.PlacementKey);
                MaxRunning = Math.Max(MaxRunning, ++Running);
            }
            try
            {
                // A real load runs session creations that cannot be interrupted, with cancellation checks between them.
                Open.Wait(Watchdog);
                Thread.Sleep(10);
                cancellation.ThrowIfCancellationRequested();
                Thread.Sleep(10);
                cancellation.ThrowIfCancellationRequested();
                Interlocked.Increment(ref Completed);
            }
            finally
            {
                lock (gate) Running--;
            }
        }

        public int StartedCount
        {
            get { lock (gate) return Started.Count; }
        }
    }

    private static OnnxEmbeddingProvider Provider(IEmbeddingDevicePlanner planner, Loads loads)
    {
        var profile = ModelCatalog.CreateDefaultProfile();
        var provider = new OnnxEmbeddingProvider(profile, Path.Combine(Path.GetTempPath(), "contextindex-no-models"), 2, new EmbeddingOptions(), planner: planner);
        provider.LoadForTests(loads.Load);
        return provider;
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + Watchdog;
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "The expected load did not start.");
            await Task.Delay(5, Ct);
        }
    }

    [Fact]
    public async Task Concurrent_calls_planned_for_alternating_placements_all_complete_on_the_newest_placement()
    {
        const int calls = 16;
        for (var round = 0; round < 5; round++)
        {
            var planner = new FlippingPlanner(calls);
            var loads = new Loads();
            using var provider = Provider(planner, loads);
            var running = Enumerable.Range(0, calls).Select(_ => Task.Run(() => provider.AcquireForTestsAsync(Ct), Ct)).ToList();
            var all = Task.WhenAll(running);
            var finished = await Task.WhenAny(all, Task.Delay(Watchdog, Ct));
            Assert.True(ReferenceEquals(finished, all),
                $"Round {round}: the calls did not complete within {Watchdog.TotalSeconds:0} s; {loads.StartedCount} loads started, {Volatile.Read(ref loads.Completed)} completed " +
                "(calls of different placements abandon each other's loads).");
            await all;
            // The plans stop changing once every call was planned: the loads converge to the newest placement instead of alternating.
            Assert.InRange(loads.StartedCount, 1, calls + 1);
            Assert.Equal(1, loads.MaxRunning);
            // The next call (planned again: the version changed with the last request) runs where it is planned now.
            var next = await provider.AcquireForTestsAsync(Ct).WaitAsync(Watchdog, Ct);
            Assert.Equal(planner.Last!.PlacementKey, next);
            Assert.Equal(next, provider.Residency.Plan?.PlacementKey);
        }
    }

    [Fact]
    public async Task Repeated_placement_changes_during_calls_never_stall_them()
    {
        var planner = new SettablePlanner();
        var loads = new Loads();
        using var provider = Provider(planner, loads);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var flipping = Task.Run(async () =>
        {
            for (var i = 0; i < 40 && !stop.IsCancellationRequested; i++)
            {
                planner.Set(i % 2 == 0 ? Gpu : Cpu);
                await Task.Delay(3, Ct);
            }
        }, Ct);
        var callers = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            for (var i = 0; i < 25; i++) await provider.AcquireForTestsAsync(Ct);
        }, Ct)).ToList();
        var all = Task.WhenAll(callers.Append(flipping));
        var finished = await Task.WhenAny(all, Task.Delay(Watchdog * 2, Ct));
        Assert.True(ReferenceEquals(finished, all), $"The calls stalled: {loads.StartedCount} loads started, {Volatile.Read(ref loads.Completed)} completed.");
        await all;
        Assert.Equal(1, loads.MaxRunning);
        // Once the placement stays, the next call runs where it is planned now.
        Assert.Equal(planner.Plan.PlacementKey, await provider.AcquireForTestsAsync(Ct).WaitAsync(Watchdog, Ct));
    }

    [Fact]
    public async Task A_call_planned_before_a_change_joins_the_newer_load_instead_of_abandoning_it()
    {
        var planner = new SettablePlanner();
        var loads = new Loads();
        using var provider = Provider(planner, loads);
        Assert.Equal(Cpu.PlacementKey, await provider.AcquireForTestsAsync(Ct).WaitAsync(Watchdog, Ct));

        // The old call asks for its plan (the CPU), and is held there while the placement changes to the GPU and the GPU load starts.
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        planner.Set(Cpu);
        planner.HoldNext = release;
        var old = Task.Run(() => provider.AcquireForTestsAsync(Ct), Ct);
        await planner.HeldEntered.Task.WaitAsync(Watchdog, Ct);
        loads.Open.Reset();
        planner.Set(Gpu);
        var newer = Task.Run(() => provider.AcquireForTestsAsync(Ct), Ct);
        await WaitUntil(() => loads.StartedCount >= 2);

        // The old plan arrives: the call follows the GPU load instead of abandoning it for the CPU.
        release.SetResult();
        await Task.Delay(100, Ct);
        loads.Open.Set();
        Assert.Equal(Gpu.PlacementKey, await old.WaitAsync(Watchdog, Ct));
        Assert.Equal(Gpu.PlacementKey, await newer.WaitAsync(Watchdog, Ct));
        Assert.Equal([Cpu.PlacementKey, Gpu.PlacementKey], loads.Started);
        Assert.Equal(2, Volatile.Read(ref loads.Completed));
    }

    [Fact]
    public async Task A_call_cancelled_by_its_caller_while_the_placement_changes_ends_and_the_others_complete()
    {
        var planner = new SettablePlanner();
        var loads = new Loads();
        using var provider = Provider(planner, loads);
        loads.Open.Reset();
        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var cancelled = Task.Run(() => provider.AcquireForTestsAsync(stopped.Token), Ct);
        await WaitUntil(() => loads.StartedCount >= 1);
        planner.Set(Gpu);
        var other = Task.Run(() => provider.AcquireForTestsAsync(Ct), Ct);
        await Task.Delay(50, Ct);
        await stopped.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.WaitAsync(Watchdog, Ct));
        loads.Open.Set();
        Assert.Equal(Gpu.PlacementKey, await other.WaitAsync(Watchdog, Ct));
        Assert.True(provider.Residency.Loaded);
    }
}
