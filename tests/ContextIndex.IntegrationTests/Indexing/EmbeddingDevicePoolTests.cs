// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.IntegrationTests.Sqlite;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Indexing.Engine;
using ContextIndex.Modules.Indexing.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// Embedding device pools (indexing-engine contract 2) with fake devices and fake schedulers: the host opens one executor per planned device,
/// spreads the stage over all of them, stores every vector once, refuses devices that cannot run the model or whose vectors differ, takes a
/// failing device out and reroutes its batches, holds a batch for a faster busy device when the scheduler asks, reports every device's
/// throughput and share, and keeps the provider's own placement without a (licensed, contract 2) pool scheduler.
/// </summary>
public class EmbeddingDevicePoolTests(SqliteTestDatabase database) : IClassFixture<SqliteTestDatabase>
{
    /// <summary>The dispatcher of ContextIndex Engine, or the previous one (<see cref="PreviousDispatcherDevicePoolTests"/>).</summary>
    protected virtual bool EngineDispatcher => true;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Model = "test:pool@1";

    [Fact]
    public async Task A_pool_scheduler_spreads_the_stage_over_every_device_and_stores_every_vector_once()
    {
        var (store, project) = await ProjectAsync(texts: 600);
        var provider = new PoolProvider(new FakeDevice("gpu:fast", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(0.2), slots: 2),
            new FakeDevice("gpu:npu", EmbeddingPoolDeviceKinds.Npu, TimeSpan.FromMilliseconds(1)), new FakeDevice("cpu", EmbeddingPoolDeviceKinds.Cpu, TimeSpan.FromMilliseconds(2)));
        var scheduler = new PoolScheduler();
        var settings = new PoolSettings { Selected = null };
        var context = new EmbeddingStageContext();
        var result = await Indexer(store, provider, scheduler, settings).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), context, Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(600, result.Embedded);
        Assert.Equal(0, await store.CountPendingEmbeddingsAsync(Model, [project], Ct));
        // Every text once, on exactly one device; the provider's own sessions computed no passage.
        Assert.Equal(600, provider.Devices.Sum(d => d.Texts.Count));
        Assert.Equal(600, provider.Devices.SelectMany(d => d.Texts).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(0, provider.OwnPassages);
        Assert.All(provider.Devices, d => Assert.True(d.Texts.Count > 0, $"{d.Id} got no work"));
        Assert.True(provider.Device("gpu:fast").Texts.Count > provider.Device("cpu").Texts.Count, "the fast device takes more of the work");
        Assert.True(provider.PoolDisposed, "the pool's sessions are freed after the stage");

        // The plan saw every candidate; the outcome names every device with its share; the measurements are recorded.
        Assert.Equal(["gpu:fast", "gpu:npu", "cpu"], scheduler.Requests.Single().Devices.Select(d => d.Id));
        Assert.Equal(3, result.PoolDevices!.Count);
        Assert.All(result.PoolDevices!, d => Assert.Equal(EmbeddingPoolDeviceStates.Active, d.State));
        Assert.Equal(1.0, result.PoolDevices!.Sum(d => d.Share), 2);
        Assert.Equal(EmbeddingPoolDeviceKinds.Npu, result.PoolDevices!.Single(d => d.DeviceId == "gpu:npu").Kind);
        Assert.Same(result.PoolDevices, settings.Recorded.Single().Outcomes);
        // The batch observer saw every batch (it is called off the pipeline's threads: the last calls may come after the stage returned); the pool
        // was announced with its executors.
        await WaitUntilAsync(() => scheduler.Completions.Where(c => c.Succeeded).Sum(c => c.Texts) >= 600);
        Assert.Equal(600, scheduler.Completions.Where(c => c.Succeeded).Sum(c => c.Texts));
        Assert.Equal(3, scheduler.Opened!.Executors.Count);
        Assert.All(scheduler.Opened.Executors, e => Assert.NotNull(e.DeviceId));

        // The stage's progress lists the devices with their texts and shares.
        var devices = context.Embed.Snapshot().Devices;
        Assert.Equal(3, devices.Count);
        Assert.Equal(600, devices.Sum(d => d.Done));
        Assert.Equal(1.0, devices.Sum(d => d.Share), 2);
    }

    [Fact]
    public async Task A_failing_device_leaves_the_pool_and_its_batches_go_to_the_other_devices()
    {
        var (store, project) = await ProjectAsync(texts: 400);
        var provider = new PoolProvider(new FakeDevice("gpu:flaky", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(0.2)) { FailAfterBatches = 2 },
            new FakeDevice("cpu", EmbeddingPoolDeviceKinds.Cpu, TimeSpan.FromMilliseconds(0.5)));
        var context = new EmbeddingStageContext();
        var result = await Indexer(store, provider, new PoolScheduler()).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), context, Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(400, result.Embedded);
        Assert.Equal(0, await store.CountPendingEmbeddingsAsync(Model, [project], Ct));
        var flaky = result.PoolDevices!.Single(d => d.DeviceId == "gpu:flaky");
        Assert.Equal(EmbeddingPoolDeviceStates.Failed, flaky.State);
        Assert.Contains("device reset", flaky.Reason, StringComparison.Ordinal);
        Assert.Equal(EmbeddingPoolDeviceStates.Active, result.PoolDevices!.Single(d => d.DeviceId == "cpu").State);
        Assert.Equal(EmbeddingPoolDeviceStates.Failed, context.Embed.Snapshot().Devices.Single(d => d.Id == "gpu:flaky").State);
        // The failed batch was not stored twice and not lost: every text has exactly one vector.
        Assert.Equal(400, provider.Devices.SelectMany(d => d.Texts).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task The_stage_fails_only_when_every_device_of_the_pool_failed()
    {
        var (store, project) = await ProjectAsync(texts: 200);
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero) { FailAfterBatches = 1 },
            new FakeDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero) { FailAfterBatches = 1 });
        var result = await Indexer(store, provider, new PoolScheduler()).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);

        Assert.True(result.Degraded);
        Assert.Contains("Every embedding device failed", result.Message, StringComparison.Ordinal);
        Assert.True(result.Pending > 0);
        Assert.All(result.PoolDevices!, d => Assert.Equal(EmbeddingPoolDeviceStates.Failed, d.State));
    }

    [Fact]
    public async Task Devices_that_cannot_run_the_model_or_make_other_vectors_are_refused_with_the_reason()
    {
        var (store, project) = await ProjectAsync(texts: 120);
        var provider = new PoolProvider(new FakeDevice("gpu:good", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero),
            new FakeDevice("gpu:drift", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero) { Consistent = false, MinCosine = 0.97 },
            new FakeDevice("gpu:probe", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero) { FailsProbe = true },
            new FakeDevice("gpu:npu", EmbeddingPoolDeviceKinds.Npu, TimeSpan.Zero) { Usable = false, UnusableReason = "the model is not prepared for this NPU" },
            new FakeDevice("cpu", EmbeddingPoolDeviceKinds.Cpu, TimeSpan.Zero));
        // A plan that asks for everything, and leaves the CPU out itself.
        var scheduler = new PoolScheduler { Refuse = ["cpu"] };
        var context = new EmbeddingStageContext();
        var result = await Indexer(store, provider, scheduler).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), context, Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(120, result.Embedded);
        Assert.Equal(120, provider.Device("gpu:good").Texts.Count);
        var states = result.PoolDevices!.ToDictionary(d => d.DeviceId);
        Assert.Equal(EmbeddingPoolDeviceStates.Active, states["gpu:good"].State);
        Assert.Contains("vectors differ", states["gpu:drift"].Reason, StringComparison.Ordinal);
        Assert.Contains("probe", states["gpu:probe"].Reason, StringComparison.Ordinal);
        Assert.Equal("the model is not prepared for this NPU", states["gpu:npu"].Reason);
        Assert.Equal("left out by the test scheduler", states["cpu"].Reason);
        Assert.All(new[] { "gpu:drift", "gpu:probe", "gpu:npu", "cpu" }, id => Assert.Equal(EmbeddingPoolDeviceStates.Refused, states[id].State));
        // A device the host refuses before opening is never opened.
        Assert.DoesNotContain("gpu:drift", provider.OpenedIds);
        Assert.DoesNotContain("gpu:npu", provider.OpenedIds);
        Assert.Equal(4, context.Embed.Snapshot().Devices.Count(d => d.State == EmbeddingPoolDeviceStates.Refused));
    }

    [Fact]
    public async Task Without_a_licensed_contract_2_pool_scheduler_the_stage_runs_on_the_providers_own_placement()
    {
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero));
        // The built-in scheduler, a contract 1 scheduler, and an unlicensed pool plugin (trial ended: the selection is kept, one device runs).
        foreach (var (scheduler, licensed) in new (IEmbeddingWorkScheduler?, bool)[] { (null, true), (new VersionOneScheduler(), true), (new PoolScheduler(), false) })
        {
            var (s, p) = await ProjectAsync(texts: 64);
            var indexer = scheduler is null
                ? new EmbeddingIndexer(s, new FixedEmbeddingService(provider), NullLogger<EmbeddingIndexer>.Instance, indexingOptions: Dispatcher)
                : new EmbeddingIndexer(s, new FixedEmbeddingService(provider), NullLogger<EmbeddingIndexer>.Instance, engine: new EngineSource(scheduler, licensed),
                    poolSettings: new PoolSettings(), indexingOptions: Dispatcher);
            var options = Options() with { SchedulerId = scheduler?.Id ?? IndexingEngineApi.DefaultSchedulerId };
            var result = await indexer.EmbedProjectAsync(p, options, EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);
            Assert.False(result.Degraded, result.Message);
            Assert.Null(result.PoolDevices);
            Assert.Equal(licensed ? null : "acme.pool", result.SchedulerPluginId);
        }
        Assert.Equal(0, provider.Listed);
        Assert.Equal(3 * 64, provider.OwnPassages);
        // A pool the provider kept from an earlier stage is freed once no pool is planned.
        Assert.Equal(3, provider.PoolsReleased);
    }

    [Fact]
    public async Task A_scheduler_can_hold_a_batch_for_a_faster_busy_device()
    {
        var (store, project) = await ProjectAsync(texts: 160);
        var provider = new PoolProvider(new FakeDevice("gpu:fast", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(0.3)),
            new FakeDevice("cpu", EmbeddingPoolDeviceKinds.Cpu, TimeSpan.FromMilliseconds(5)));
        // Never the CPU while the GPU is busy: the host waits for the GPU's next free slot instead.
        var scheduler = new PoolScheduler { Router = r => r.Executors.Any(e => e.Id == "gpu:fast") ? "gpu:fast" : IndexingEngineApi.HoldRoute };
        var result = await Indexer(store, provider, scheduler).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(160, result.Embedded);
        Assert.Equal(160, provider.Device("gpu:fast").Texts.Count);
        Assert.Empty(provider.Device("cpu").Texts);
        Assert.True(scheduler.Holds > 0, "the host asked again after holding");
        Assert.All(scheduler.Routes.Where(r => r.Holds > 0), r => Assert.Contains(r.AllExecutors, e => e.Id == "gpu:fast"));
    }

    [Fact]
    public async Task At_the_tail_a_free_fast_device_steals_the_batch_a_slow_device_is_still_computing()
    {
        var (store, project) = await ProjectAsync(texts: 64);
        // The slow device needs 2.4 s for one batch of 8; the fast one computes all the others in milliseconds and then takes over.
        var provider = new PoolProvider(new FakeDevice("gpu:fast", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(0.1)),
            new FakeDevice("cpu", EmbeddingPoolDeviceKinds.Cpu, TimeSpan.FromMilliseconds(300)));
        var result = await Indexer(store, provider, new PoolScheduler { StealTail = true })
            .EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(64, result.Embedded);
        Assert.Equal(0, await store.CountPendingEmbeddingsAsync(Model, [project], Ct));
        Assert.True(result.Steals >= 1, "the fast device computed the slow device's last batch");
        // The slow device's attempt was cancelled: its batch was stored once, by the fast device.
        Assert.Empty(provider.Device("cpu").Texts);
        Assert.Equal(64, provider.Device("gpu:fast").Texts.Count);
        Assert.Equal(64, result.PoolDevices!.Single(d => d.DeviceId == "gpu:fast").Texts);
        Assert.Equal(EmbeddingPoolDeviceStates.Active, result.PoolDevices!.Single(d => d.DeviceId == "cpu").State);
    }

    [Fact]
    public async Task A_slow_device_gets_smaller_batches_and_the_rest_of_a_split_batch_goes_on()
    {
        var (store, project) = await ProjectAsync(texts: 200);
        var provider = new PoolProvider(new FakeDevice("gpu:fast", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(0.2)),
            new FakeDevice("cpu", EmbeddingPoolDeviceKinds.Cpu, TimeSpan.FromMilliseconds(1)));
        // Give the GPU a whole batch, then exercise the CPU split while its slot is free.
        // The default router's choice depends on when previous batches complete.
        var routes = 0;
        var scheduler = new PoolScheduler
        {
            Router = _ => Interlocked.Increment(ref routes) == 1 ? "gpu:fast" : "cpu",
            BatchSizes = new() { ["cpu"] = 3, ["gpu:fast"] = 100 },
        };
        var result = await Indexer(store, provider, scheduler)
            .EmbedProjectAsync(project, Options() with { BatchSize = 16 }, EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(200, result.Embedded);
        Assert.Equal(200, provider.Devices.SelectMany(d => d.Texts).Distinct(StringComparer.Ordinal).Count());
        Assert.NotEmpty(provider.Device("cpu").Calls);
        Assert.All(provider.Device("cpu").Calls, n => Assert.InRange(n, 1, 3));
        // A size at or above the stage's batch has no effect: the fast device computes whole batches.
        Assert.Contains(16, provider.Device("gpu:fast").Calls);
    }

    [Fact]
    public async Task The_administrators_selection_and_earlier_measurements_reach_the_scheduler()
    {
        var (store, project) = await ProjectAsync(texts: 32);
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero), new FakeDevice("cpu", EmbeddingPoolDeviceKinds.Cpu, TimeSpan.Zero));
        var settings = new PoolSettings { Selected = ["gpu:a"], Measured = { [("fake-model", "gpu:a")] = 1234 } };
        var scheduler = new PoolScheduler();
        await Indexer(store, provider, scheduler, settings).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);

        var request = scheduler.Requests.Single();
        Assert.Equal(["gpu:a"], request.SelectedDeviceIds);
        Assert.Equal(1234, request.Devices.Single(d => d.Id == "gpu:a").MeasuredTextsPerSecond);
        Assert.Null(request.Devices.Single(d => d.Id == "cpu").MeasuredTextsPerSecond);
        Assert.Equal(32, request.PendingTexts);
        // The file stage had finished: the pending texts are the whole work.
        Assert.Equal(32, request.PlannedTexts);
        Assert.Equal("fake-model", request.Model);
    }

    [Fact]
    public async Task A_stage_that_starts_with_the_file_stage_plans_its_pool_by_the_texts_the_run_will_store()
    {
        // A full index of a new project: nothing is stored when the embedding stage starts (P-24: the pool saw 0 pending texts).
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero), new FakeDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero));
        var scheduler = new PoolScheduler();
        var signal = new EmbeddingWorkSignal();
        var stage = Indexer(store, provider, scheduler).EmbedProjectAsync(project, Options(), signal, new EmbeddingStageContext(), Ct);

        // The stage waits for the file list before it plans the pool.
        await Task.Delay(200, Ct);
        Assert.Empty(scheduler.Requests);
        signal.AddPlanned(3000);
        signal.PlanComplete();
        await WaitUntilAsync(() => !scheduler.Requests.IsEmpty);
        var request = scheduler.Requests.Single();
        Assert.Equal(0, request.PendingTexts);
        Assert.Equal(3000, request.PlannedTexts);

        // The file stage stores its chunks; the pool embeds them.
        var source = Guid.NewGuid();
        await store.UpsertDocumentsAsync(Enumerable.Range(0, 5).Select(d => PipelineStore.Document(project, source, $"src/late{d}.cs",
            Enumerable.Range(0, 10).Select(t => $"{project} late {d}-{t}").ToList())).ToList(), Ct);
        signal.Pulse(50);
        signal.Complete();
        var result = await stage;
        Assert.False(result.Degraded, result.Message);
        Assert.Equal(50, result.Embedded);
        Assert.Equal(0, provider.OwnPassages);
        Assert.Equal(50, provider.Devices.Sum(d => d.Texts.Count));
        Assert.Equal(2, result.PoolDevices!.Count);
    }

    [Fact]
    public async Task The_wait_for_the_file_list_is_bounded_and_the_planned_texts_count_what_is_known()
    {
        var (store, project) = await ProjectAsync(texts: 20);
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero), new FakeDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero));
        var scheduler = new PoolScheduler();
        var signal = new EmbeddingWorkSignal();
        // One folder of two is listed (its estimate 500 chunks, 20 of them stored already); the second never finishes listing in time.
        signal.AddPlanned(500);
        signal.Pulse(20);
        var stage = Indexer(store, provider, scheduler).EmbedProjectAsync(project, Options() with { PoolPlanWait = TimeSpan.FromMilliseconds(100) }, signal,
            new EmbeddingStageContext(), Ct);
        await WaitUntilAsync(() => !scheduler.Requests.IsEmpty);
        var request = scheduler.Requests.Single();
        Assert.Equal(20, request.PendingTexts);
        Assert.Equal(20 + 480, request.PlannedTexts);
        signal.Complete();
        Assert.Equal(20, (await stage).Embedded);
    }

    [Fact]
    public async Task A_full_index_embeds_on_the_providers_own_device_while_the_pool_opens_and_counts_it_for_that_device()
    {
        // P-25, scaled down: the file stage stores 20 x 40 chunks over 2 s (listed at once); the provider's own sessions are loaded on gpu:a
        // (shared with the pool), gpu:b needs 1.5 s for its sessions and its probe. Before, nothing was embedded until gpu:b was open.
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(5), slots: 2),
            new FakeDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(5), slots: 2) { OpenDelay = TimeSpan.FromMilliseconds(1500) })
        {
            OwnDevice = "gpu:a", Clock = clock, OwnPerText = TimeSpan.FromMilliseconds(5),
        };
        var scheduler = new PoolScheduler();
        var context = new EmbeddingStageContext();
        var signal = new EmbeddingWorkSignal();
        signal.AddPlanned(800);
        signal.PlanComplete();
        var stage = Indexer(store, provider, scheduler).EmbedProjectAsync(project, Options() with { BatchSize = 16 }, signal, context, Ct);
        var source = Guid.NewGuid();
        for (var step = 0; step < 20; step++)
        {
            await store.UpsertDocumentsAsync(Enumerable.Range(0, 4).Select(d => PipelineStore.Document(project, source, $"src/f{step}-{d}.cs",
                Enumerable.Range(0, 10).Select(t => $"{project} t {step}-{d}-{t}").ToList())).ToList(), Ct);
            signal.Pulse(40);
            await Task.Delay(100, Ct);
        }
        provider.Mark("files-done");
        signal.Complete();
        var result = await stage;
        provider.Mark("stage-done");
        foreach (var (ms, what) in provider.Timeline.OrderBy(t => t.Ms)) TestContext.Current.TestOutputHelper?.WriteLine($"{ms,8:0} ms  {what}");

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(800, result.Embedded);
        Assert.Equal(0, await store.CountPendingEmbeddingsAsync(Model, [project], Ct));
        double At(string what) => provider.Timeline.Single(t => t.What == what).Ms;
        // The own sessions embedded before the pool was open; the pool's devices joined and took work.
        Assert.True(At("first batch on the provider's own sessions") < At("pool open ends"), "the stage starts before the pool is open");
        Assert.True(provider.OwnPassages > 0);
        Assert.All(provider.Devices, d => Assert.True(d.Texts.Count > 0, $"{d.Id} got no work"));
        Assert.Equal(800, provider.OwnPassages + provider.Devices.Sum(d => d.Texts.Count));
        // One outcome per device: the own sessions' texts count for gpu:a, the shares add up, the pool was announced once.
        Assert.Equal(["gpu:a", "gpu:b"], result.PoolDevices!.Select(d => d.DeviceId));
        Assert.Equal(provider.OwnPassages + provider.Device("gpu:a").Texts.Count, result.PoolDevices!.Single(d => d.DeviceId == "gpu:a").Texts);
        Assert.All(result.PoolDevices!, d => Assert.Equal(EmbeddingPoolDeviceStates.Active, d.State));
        Assert.Equal(1.0, result.PoolDevices!.Sum(d => d.Share), 2);
        Assert.Equal(2, scheduler.Opened!.Executors.Count);
        Assert.Equal(800, scheduler.Requests.Single().PlannedTexts);
        var devices = context.Embed.Snapshot().Devices;
        Assert.Equal(["gpu:a", "gpu:b"], devices.Select(d => d.Id));
        Assert.Equal(800, devices.Sum(d => d.Done));
        Assert.True(provider.PoolDisposed);
    }

    [Fact]
    public async Task A_pool_that_opens_after_the_stage_ended_is_not_used_and_is_freed()
    {
        var (store, project) = await ProjectAsync(texts: 24);
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero),
            new FakeDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero) { OpenDelay = TimeSpan.FromMilliseconds(800) }) { OwnDevice = "gpu:a" };
        var scheduler = new PoolScheduler();
        var context = new EmbeddingStageContext();
        var result = await Indexer(store, provider, scheduler).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), context, Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(24, result.Embedded);
        Assert.Equal(24, provider.OwnPassages);
        Assert.Null(result.PoolDevices);
        Assert.Empty(context.Embed.Snapshot().Devices);
        Assert.Null(scheduler.Opened);
        // The stage ended while gpu:b still opened: the open is cancelled or its pool freed.
        await WaitUntilAsync(() => provider.PoolDisposed || provider.OpenCancelled);
    }

    [Fact]
    public async Task When_every_device_of_a_joined_pool_fails_the_providers_own_sessions_take_over()
    {
        var (store, project) = await ProjectAsync(texts: 200);
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(1)) { FailAfterBatches = 1 },
            new FakeDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(1)) { FailAfterBatches = 1 })
        {
            OwnDevice = "gpu:a", OwnPerText = TimeSpan.FromMilliseconds(2),
        };
        var result = await Indexer(store, provider, new PoolScheduler()).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(200, result.Embedded);
        Assert.Equal(0, await store.CountPendingEmbeddingsAsync(Model, [project], Ct));
        Assert.True(provider.OwnPassages > 0);
        // gpu:a's own sessions kept working: the device stays active; gpu:b failed.
        Assert.Equal(EmbeddingPoolDeviceStates.Active, result.PoolDevices!.Single(d => d.DeviceId == "gpu:a").State);
        Assert.Equal(EmbeddingPoolDeviceStates.Failed, result.PoolDevices!.Single(d => d.DeviceId == "gpu:b").State);
    }

    [Fact]
    public async Task A_pool_stage_records_the_whole_stage_s_rate_of_its_device_set()
    {
        // P-26: 1,200 texts on two devices (about 2.4 s): enough to count.
        var (store, project) = await ProjectAsync(texts: 1200);
        var provider = new PoolProvider(new FakeDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(4)),
            new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.FromMilliseconds(4)));
        var rate = new EmbeddingDeviceSetRate(["gpu:a"], 260) { Single = true, MeasuredAt = DateTimeOffset.UtcNow };
        var settings = new PoolSettings { SetRates = [(Model, rate), ("other:model@1", rate with { TextsPerSecond = 1 })] };
        var scheduler = new PoolScheduler();
        var result = await Indexer(store, provider, scheduler, settings).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(1200, result.Embedded);
        // The request carried the model's rates (and only the model's).
        Assert.Same(rate, Assert.Single(scheduler.Requests.Single().MeasuredSetRates!));
        var (modelKey, stage) = Assert.Single(settings.RecordedRates);
        Assert.Equal(Model, modelKey);
        Assert.Equal(("gpu:a+gpu:b", false, 1200L), (string.Join("+", stage.DeviceIds), stage.Single, stage.Texts));
        Assert.InRange(stage.Seconds, EmbeddingDeviceSetStage.MinSeconds, 60);
        Assert.Equal(result.Seconds, stage.Seconds);
    }

    [Fact]
    public async Task A_stage_the_scheduler_keeps_on_one_device_records_that_device_alone_and_the_reason_for_the_others()
    {
        // The provider's own sessions on gpu:a; the scheduler measured one device faster and plans no pool.
        var (store, project) = await ProjectAsync(texts: 1000);
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero), new FakeDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero))
        {
            OwnDevice = "gpu:a", OwnPerText = TimeSpan.FromMilliseconds(3),
        };
        var settings = new PoolSettings();
        var scheduler = new PoolScheduler { KeepOne = "gpu:a" };
        var result = await Indexer(store, provider, scheduler, settings).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(1000, provider.OwnPassages);
        Assert.Null(result.PoolDevices);
        Assert.Null(scheduler.Requests.Single().MeasuredSetRates);
        var (_, stage) = Assert.Single(settings.RecordedRates);
        Assert.Equal(("gpu:a", true, 1000L), (string.Join("+", stage.DeviceIds), stage.Single, stage.Texts));
        // The device left out keeps the scheduler's reason in the per-device figures (the pool overview shows it).
        var (model, outcomes) = Assert.Single(settings.Recorded);
        Assert.Equal("fake-model", model);
        var refused = Assert.Single(outcomes);
        Assert.Equal(("gpu:b", EmbeddingPoolDeviceStates.Refused, "the pool without it was faster"), (refused.DeviceId, refused.State, refused.Reason));
    }

    [Fact]
    public async Task A_small_stage_records_no_rate()
    {
        var (store, project) = await ProjectAsync(texts: 200);
        var provider = new PoolProvider(new FakeDevice("gpu:a", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero), new FakeDevice("gpu:b", EmbeddingPoolDeviceKinds.Gpu, TimeSpan.Zero));
        var settings = new PoolSettings();
        await Indexer(store, provider, new PoolScheduler(), settings).EmbedProjectAsync(project, Options(), EmbeddingWorkSignal.Finished(), new EmbeddingStageContext(), Ct);
        Assert.Empty(settings.RecordedRates);
    }

    [Fact]
    public void The_planned_texts_of_a_file_follow_its_size_and_the_chunk_target()
    {
        Assert.Equal(0, EmbeddingWorkSignal.EstimateChunks(0, 1200));
        Assert.Equal(1, EmbeddingWorkSignal.EstimateChunks(10, 1200));
        Assert.Equal(1, EmbeddingWorkSignal.EstimateChunks(1200, 1200));
        Assert.Equal(2, EmbeddingWorkSignal.EstimateChunks(1201, 1200));
        Assert.Equal(84, EmbeddingWorkSignal.EstimateChunks(100_000, 1200));
        // A finished signal: the plan is complete, and the pending texts are the whole work.
        var finished = EmbeddingWorkSignal.Finished();
        Assert.True(finished.PlanCompletion.IsCompleted);
        Assert.Equal(7, EmbeddingIndexer.PlannedTexts(finished, 7));
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("The condition was not met in time.");
            await Task.Delay(10, Ct);
        }
    }

    [Fact]
    public async Task A_device_meter_reports_texts_busy_time_and_state()
    {
        var stage = new StageMeter(IndexStages.Embed, "texts");
        stage.Start();
        var device = stage.Device("gpu:a", "GPU A", EmbeddingPoolDeviceKinds.Gpu, 4);
        Assert.Same(device, stage.Device("gpu:a", "other", "cpu", 1));
        device.Started();
        device.Started();
        await Task.Delay(50, Ct);
        device.Ended(10);
        device.Ended(6);
        var busy = device.BusySeconds;
        Assert.InRange(busy, 0.03, 5);
        await Task.Delay(20, Ct);
        Assert.Equal(busy, device.BusySeconds, 6);
        stage.Device("cpu", "CPU", EmbeddingPoolDeviceKinds.Cpu, 0).SetState(EmbeddingPoolDeviceStates.Refused, "too slow");
        var snapshot = stage.Snapshot().Devices;
        Assert.Equal(["gpu:a", "cpu"], snapshot.Select(d => d.Id));
        Assert.Equal((16L, 4, 1.0), (snapshot[0].Done, snapshot[0].Sessions, snapshot[0].Share));
        Assert.Equal((EmbeddingPoolDeviceStates.Refused, "too slow"), (snapshot[1].State, snapshot[1].Note));
    }

    [Fact]
    public void A_pool_plan_is_validated_against_the_candidates()
    {
        EmbeddingPoolDevice[] devices =
        [
            new("cpu", EmbeddingPoolDeviceKinds.Cpu, "CPU"), new("gpu:a", EmbeddingPoolDeviceKinds.Gpu, "A"),
            new("gpu:b", EmbeddingPoolDeviceKinds.Gpu, "B") { Usable = false, UnusableReason = "too little memory" },
            new("gpu:c", EmbeddingPoolDeviceKinds.Gpu, "C") { Consistent = false },
        ];
        var plan = new EmbeddingDevicePoolPlan
        {
            Devices = [new("gpu:a", 99), new("gpu:a"), new("unknown"), new("gpu:b"), new("gpu:c"), new("cpu", null, 100_000), null!],
            Refused = [new("cpu", "not wanted"), new("nope", "ignored")],
        };
        var (uses, refused) = EmbeddingIndexer.ValidatePoolPlan(plan, devices);
        var use = Assert.Single(uses);
        Assert.Equal(("gpu:a", IndexingEngineApi.MaxPoolSessionsPerDevice), (use.Id, use.Sessions));
        Assert.Equal(["cpu", "gpu:b", "gpu:c"], refused.Select(r => r.Id));
        Assert.Equal("too little memory", refused.Single(r => r.Id == "gpu:b").Reason);
    }

    // ------------------------------------------------------------------ helpers

    private static EmbeddingStageOptions Options() => new() { BatchSize = 8, QueueDepth = 4, SchedulerId = PoolScheduler.SchedulerId, RetryDelay = TimeSpan.FromMilliseconds(1) };

    private IndexingOptions Dispatcher => new() { EngineDispatcher = EngineDispatcher };

    private EmbeddingIndexer Indexer(IKnowledgeIndexWriter store, PoolProvider provider, IEmbeddingWorkScheduler scheduler, PoolSettings? settings = null) =>
        new(store, new FixedEmbeddingService(provider), NullLogger<EmbeddingIndexer>.Instance, engine: new EngineSource(scheduler, true), poolSettings: settings ?? new PoolSettings(),
            indexingOptions: Dispatcher);

    private async Task<(IKnowledgeStore Store, string Project)> ProjectAsync(int texts)
    {
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        var documents = Enumerable.Range(0, (texts + 9) / 10).Select(d => PipelineStore.Document(project, source, $"src/file{d:0000}.cs",
            Enumerable.Range(0, Math.Min(10, texts - d * 10)).Select(t => $"{project} text {d}-{t}").ToList())).ToList();
        await store.UpsertDocumentsAsync(documents, Ct);
        return (store, project);
    }

    private sealed class FixedEmbeddingService(IEmbeddingProvider provider) : IEmbeddingService
    {
        public Task<IEmbeddingProvider?> GetProviderForProjectAsync(string projectId, CancellationToken cancellationToken) => Task.FromResult<IEmbeddingProvider?>(provider);
        public Task<IEmbeddingProvider?> GetProviderAsync(string profileId, CancellationToken cancellationToken) => Task.FromResult<IEmbeddingProvider?>(provider);
        public Task<IReadOnlyCollection<string>> GetActiveModelKeysAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<string>>([provider.ModelKey]);
        public void Invalidate() { }
    }

    private sealed class EngineSource(IEmbeddingWorkScheduler scheduler, bool licensed) : IIndexingEngineSource
    {
        public IReadOnlyList<EmbeddingSchedulerRegistration> Schedulers =>
            [new("acme.pool", "Acme pool plugin", scheduler, true, () => new PluginLicenseStatus(licensed ? "valid" : "trial-ended", licensed ? "ok" : "trial ended", DateTimeOffset.UtcNow))];
        public IReadOnlyList<ProgressObserverRegistration> Observers => [];
    }

    private sealed class PoolSettings : IEmbeddingDevicePoolSettings
    {
        public IReadOnlyList<string>? Selected { get; init; }
        public Dictionary<(string, string), double> Measured { get; } = [];
        public ConcurrentQueue<(string Model, IReadOnlyList<EmbeddingPoolDeviceOutcome> Outcomes)> Recorded { get; } = new();
        public List<(string ModelKey, EmbeddingDeviceSetRate Rate)>? SetRates { get; init; }
        public ConcurrentQueue<(string ModelKey, EmbeddingDeviceSetStage Stage)> RecordedRates { get; } = new();

        public ValueTask<EmbeddingDevicePoolPreferences> GetAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(new EmbeddingDevicePoolPreferences(Selected, Measured) { SetRates = SetRates });

        public void Record(string model, IReadOnlyList<EmbeddingPoolDeviceOutcome> outcomes) => Recorded.Enqueue((model, outcomes));

        public void RecordSetRate(string modelKey, EmbeddingDeviceSetStage stage) => RecordedRates.Enqueue((modelKey, stage));
    }

    private sealed class VersionOneScheduler : IEmbeddingWorkScheduler
    {
        public string Id => "acme.v1";
        public string DisplayName => "Contract 1";
        public int ContractVersion => 1;
        public EmbeddingSchedulePlan Plan(EmbeddingScheduleRequest request) => EmbeddingSchedulePlan.Automatic;
        public string? Route(EmbeddingBatchRoutingRequest request) => null;
    }

    /// <summary>A pool scheduler that uses every candidate (minus <see cref="Refuse"/>) and records what the host gave it.</summary>
    private sealed class PoolScheduler : IEmbeddingDevicePoolScheduler, IEmbeddingBatchObserver
    {
        public const string SchedulerId = "acme.pool/all";
        public string Id => SchedulerId;
        public string DisplayName => "Acme pool";
        public int ContractVersion => IndexingEngineApi.Version;
        public string[] Refuse { get; init; } = [];
        public Func<EmbeddingBatchRoutingRequest, string?>? Router { get; init; }
        public ConcurrentQueue<EmbeddingDevicePoolRequest> Requests { get; } = new();
        public ConcurrentQueue<EmbeddingBatchCompletion> Completions { get; } = new();
        public ConcurrentQueue<EmbeddingBatchRoutingRequest> Routes { get; } = new();
        public EmbeddingDevicePool? Opened { get; private set; }
        public int Holds;

        /// <summary>Plans no device and leaves out every device but this one, with a note (one device measured faster).</summary>
        public string? KeepOne { get; init; }

        public EmbeddingDevicePoolPlan PlanDevices(EmbeddingDevicePoolRequest request)
        {
            Requests.Enqueue(request);
            if (KeepOne is { } kept)
            {
                return new EmbeddingDevicePoolPlan
                {
                    Refused = request.Devices.Where(d => d.Id != kept).Select(d => new EmbeddingPoolDeviceRefusal(d.Id, "the pool without it was faster")).ToList(),
                    Note = "1 of 2 devices measured fastest",
                };
            }
            return new EmbeddingDevicePoolPlan
            {
                Devices = request.Devices.Where(d => !Refuse.Contains(d.Id)).Select(d => new EmbeddingPoolDeviceUse(d.Id)).ToList(),
                Refused = Refuse.Select(id => new EmbeddingPoolDeviceRefusal(id, "left out by the test scheduler")).ToList(),
            };
        }

        public void PoolOpened(EmbeddingDevicePool pool) => Opened = pool;

        public bool StealTail { get; init; }
        public Dictionary<string, int>? BatchSizes { get; init; }

        public EmbeddingSchedulePlan Plan(EmbeddingScheduleRequest request) => new() { StealTail = StealTail ? true : null, MaxBatchTexts = BatchSizes };

        public string? Route(EmbeddingBatchRoutingRequest request)
        {
            Routes.Enqueue(request);
            var routed = Router?.Invoke(request);
            if (routed == IndexingEngineApi.HoldRoute) Interlocked.Increment(ref Holds);
            return routed;
        }

        public void OnBatchCompleted(EmbeddingBatchCompletion completion) => Completions.Enqueue(completion);
    }

    /// <summary>A fake device: a fixed time per text, a slot count, failures on demand.</summary>
    private sealed class FakeDevice(string id, string kind, TimeSpan perText, int slots = 1)
    {
        private int batches;
        public string Id { get; } = id;
        public string Kind { get; } = kind;
        public TimeSpan PerText { get; } = perText;
        public int Slots { get; } = slots;
        public int? FailAfterBatches { get; init; }
        public bool Consistent { get; init; } = true;
        public double? MinCosine { get; init; }
        public bool FailsProbe { get; init; }
        public bool Usable { get; init; } = true;
        public string? UnusableReason { get; init; }
        public ConcurrentBag<string> Texts { get; } = [];
        public ConcurrentBag<int> Calls { get; } = [];
        /// <summary>Time the device needs to open its sessions and run its probe (not for the provider's own device: its sessions are shared).</summary>
        public TimeSpan OpenDelay { get; init; }
        public Action<string>? OnFirstCall { get; set; }
        private int called;

        public async Task<EmbeddingCallResult> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
        {
            if (Interlocked.Exchange(ref called, 1) == 0) OnFirstCall?.Invoke(Id);
            if (FailAfterBatches is { } limit && Interlocked.Increment(ref batches) > limit)
                throw new EmbeddingDeviceFailedException(Id, $"{Id} failed: device reset (DXGI_ERROR_DEVICE_HUNG)");
            Calls.Add(texts.Count);
            if (PerText > TimeSpan.Zero) await Task.Delay(PerText * texts.Count, cancellationToken);
            foreach (var text in texts) Texts.Add(text);
            return new EmbeddingCallResult(texts.Select((_, i) => PipelineStore.Vector(i)).ToList(), texts.Count * 4L, EmbeddingTokenSource.Tokenizer);
        }
    }

    private sealed class PoolProvider(params FakeDevice[] devices) : IEmbeddingProvider, IEmbeddingCapacity, IEmbeddingDevicePoolSource
    {
        private int ownPassages;
        private int listed;
        public IReadOnlyList<FakeDevice> Devices { get; } = devices;
        public ConcurrentBag<string> OpenedIds { get; } = [];
        public bool PoolDisposed { get; private set; }
        public volatile bool OpenCancelled;
        public int OwnPassages => Volatile.Read(ref ownPassages);
        public int Listed => Volatile.Read(ref listed);
        public FakeDevice Device(string id) => Devices.Single(d => d.Id == id);
        /// <summary>The pool device the provider's own sessions are loaded on (null: unknown).</summary>
        public string? OwnDevice { get; init; }
        public string? OwnPoolDeviceId => OwnDevice;
        public int PoolsReleased;
        public void ReleasePools() => Interlocked.Increment(ref PoolsReleased);
        public TimeSpan OwnPerText { get; init; }
        public System.Diagnostics.Stopwatch? Clock { get; init; }
        public ConcurrentQueue<(double Ms, string What)> Timeline { get; } = new();
        private int ownCalled;
        public void Mark(string what) { if (Clock is { } c) Timeline.Enqueue((c.Elapsed.TotalMilliseconds, what)); }
        public string ModelKey => Model;
        public int Dimensions => 8;
        public int PreferredBatchSize => 8;
        public int MaxConcurrentCalls => 1;
        public bool OnGpu => true;
        public int BatchTokens => 512;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            if (purpose == EmbeddingPurpose.Passage)
            {
                if (Interlocked.Exchange(ref ownCalled, 1) == 0) Mark("first batch on the provider's own sessions");
                Interlocked.Add(ref ownPassages, inputs.Count);
                if (OwnPerText > TimeSpan.Zero) await Task.Delay(OwnPerText * inputs.Count, cancellationToken);
            }
            return inputs.Select((_, i) => PipelineStore.Vector(i)).ToList();
        }

        public Task<EmbeddingPoolCandidates> ListPoolDevicesAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref listed);
            return Task.FromResult(new EmbeddingPoolCandidates("fake-model", "fp16", 0.999, Devices.Select(d => new EmbeddingPoolDevice(d.Id, d.Kind, "Fake " + d.Id)
            {
                Usable = d.Usable, UnusableReason = d.UnusableReason, Consistent = d.Consistent ? null : false, MinCosine = d.MinCosine, DefaultSessions = d.Slots,
            }).ToList()));
        }

        public async Task<IEmbeddingDevicePool> OpenPoolAsync(IReadOnlyList<EmbeddingPoolDeviceUse> uses, CancellationToken cancellationToken)
        {
            var executors = new List<IEmbeddingDeviceExecutor>();
            var refused = new List<EmbeddingPoolDeviceRefusal>();
            Mark("pool open starts");
            foreach (var use in uses)
            {
                OpenedIds.Add(use.Id);
                var device = Device(use.Id);
                device.OnFirstCall = id => Mark("first batch on pool device " + id);
                if (device.OpenDelay > TimeSpan.Zero && use.Id != OwnDevice)
                {
                    try { await Task.Delay(device.OpenDelay, cancellationToken); }
                    catch (OperationCanceledException)
                    {
                        OpenCancelled = true;
                        throw;
                    }
                }
                if (device.FailsProbe) refused.Add(new EmbeddingPoolDeviceRefusal(use.Id, "the probe texts could not be embedded on the device"));
                else executors.Add(new Executor(device));
            }
            Mark("pool open ends");
            return new Pool(this, executors, refused);
        }

        private sealed class Pool(PoolProvider owner, IReadOnlyList<IEmbeddingDeviceExecutor> executors, IReadOnlyList<EmbeddingPoolDeviceRefusal> refused) : IEmbeddingDevicePool
        {
            public IReadOnlyList<IEmbeddingDeviceExecutor> Executors => executors;
            public IReadOnlyList<EmbeddingPoolDeviceRefusal> Refused => refused;
            public void Dispose() => owner.PoolDisposed = true;
        }

        private sealed class Executor(FakeDevice device) : IEmbeddingDeviceExecutor
        {
            public string Id => device.Id;
            public string DeviceId => device.Id;
            public string PoolDeviceKind => device.Kind;
            public EmbeddingExecutorCapacity Capacity => new(device.Slots, null, device.Kind == EmbeddingPoolDeviceKinds.Cpu ? EmbeddingDeviceKinds.Cpu : EmbeddingDeviceKinds.Gpu,
                "Fake " + device.Id, device.Slots);
            public Task<EmbeddingCallResult> EmbedPassagesAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken) => device.EmbedAsync(texts, cancellationToken);
        }
    }
}

/// <summary>The same rules with the previous dispatcher (<c>ContextIndex:Embeddings:EngineDispatcher</c> = <c>false</c>), as long as it is there.</summary>
public sealed class PreviousDispatcherDevicePoolTests(SqliteTestDatabase database) : EmbeddingDevicePoolTests(database)
{
    protected override bool EngineDispatcher => false;
}
