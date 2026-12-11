// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Collections.Concurrent;
using System.Reflection;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.LiveUsage;
using ContextIndex.IntegrationTests.Sqlite;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Indexing.Pipeline;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>A clock whose timestamps the test advances (the stage meters measure rates with <see cref="TimeProvider.GetTimestamp"/>).</summary>
internal sealed class SteppedClock : TimeProvider
{
    private long ticks = 1;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Interlocked.Read(ref ticks);
    public void Advance(TimeSpan by) => Interlocked.Add(ref ticks, by.Ticks);
}

/// <summary>
/// The embedding stage's progress is the real work: its total is the number of distinct texts without a vector (not the texts fetched so far
/// by the prefetch window), it follows chunks the file stage stores meanwhile, the ETA comes from a rate smoothed over minutes (estimating until
/// stable), every stage bar shows done / real total, the whole run is weighted by each stage's real duration, and "All running indexing" weights
/// each run by its real work.
/// </summary>
public sealed class EmbeddingProgressTests(SqliteTestDatabase database) : IClassFixture<SqliteTestDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// A GPU that needs <paramref name="delay"/> per batch and holds every batch after the first <paramref name="holdAfter"/> texts until
    /// <see cref="Release"/>. A loaded machine slows the database count (and so the recount) but not a timer: without the hold, the stage
    /// could race to its end before the recount, and where the stage stands would depend on the machine instead of on the test.
    /// </summary>
    private sealed class SlowGpuProvider(string modelKey, TimeSpan delay, long holdAfter = long.MaxValue) : IEmbeddingProvider, IEmbeddingCapacity
    {
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private long served;
        private long passed;
        private int holding;
        public string ModelKey => modelKey;
        /// <summary>A batch waits for <see cref="Release"/> (the GPU computes nothing else meanwhile: one call at a time).</summary>
        public bool Holding => Volatile.Read(ref holding) == 1;
        /// <summary>Texts whose vectors were returned.</summary>
        public long Passed => Interlocked.Read(ref passed);
        public int Dimensions => 8;
        public int PreferredBatchSize => 8;
        public int MaxConcurrentCalls => 1;
        public bool OnGpu => true;
        public int BatchTokens => 512;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public void Release() => released.TrySetResult();

        public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            if (purpose == EmbeddingPurpose.Passage)
            {
                await Task.Delay(delay, cancellationToken);
                if (Interlocked.Add(ref served, inputs.Count) > holdAfter)
                {
                    Volatile.Write(ref holding, 1);
                    await released.Task.WaitAsync(cancellationToken);
                }
                Interlocked.Add(ref passed, inputs.Count);
            }
            return inputs.Select((_, i) => PipelineStore.Vector(i)).ToList();
        }
    }

    private sealed class FixedEmbeddingService(IEmbeddingProvider provider) : IEmbeddingService
    {
        public Task<IEmbeddingProvider?> GetProviderForProjectAsync(string projectId, CancellationToken cancellationToken) => Task.FromResult<IEmbeddingProvider?>(provider);
        public Task<IEmbeddingProvider?> GetProviderAsync(string profileId, CancellationToken cancellationToken) => Task.FromResult<IEmbeddingProvider?>(provider);
        public Task<IReadOnlyCollection<string>> GetActiveModelKeysAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<string>>([provider.ModelKey]);
        public void Invalidate() { }
    }

    private static IReadOnlyList<DocumentWrite> Documents(string project, Guid source, int from, int count, int textsPerDocument) =>
        Enumerable.Range(from, count).Select(d => PipelineStore.Document(project, source, $"src/file{d:00000}.cs",
            Enumerable.Range(0, textsPerDocument).Select(t => $"text {d}-{t}").ToList())).ToList();

    [Fact]
    public async Task The_embedding_total_is_every_text_without_a_vector_not_the_prefetch_window_and_follows_the_file_stage()
    {
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        const string model = "test:progress@1";
        // The file stage has stored the first 50 files (500 texts) when the embedding stage starts; 950 more files (9,500 texts) follow.
        await store.UpsertDocumentsAsync(Documents(project, source, 0, 50, 10), Ct);
        // Texts embedded by an earlier run are not part of this run's work.
        await store.StoreEmbeddingsAsync(project, model, 8, Enumerable.Range(0, 10).Select(d => ($"h-text {d}-0", PipelineStore.Vector(d))).ToList(), Ct);

        // The GPU stops after 2,000 texts until the test has seen the total: the fetcher alone never knows more than what is stored plus
        // its prefetch window (a page of 64 and a queued batch of 16), so a total of every stored text can only come from the recount.
        var provider = new SlowGpuProvider(model, TimeSpan.FromMilliseconds(15), holdAfter: Held);
        var indexer = new EmbeddingIndexer(store, new FixedEmbeddingService(provider), NullLogger<EmbeddingIndexer>.Instance);
        var signal = new EmbeddingWorkSignal();
        var context = new EmbeddingStageContext();
        // A small prefetch window: one queued batch of 16 texts, pages of 64.
        var options = new EmbeddingStageOptions { BatchSize = 16, QueueDepth = 1, RecountInterval = TimeSpan.FromMilliseconds(100) };
        var stage = Task.Run(() => indexer.EmbedProjectAsync(project, options, signal, context, Ct), Ct);
        try
        {
            var snapshots = new ConcurrentQueue<IndexStageProgress>();
            await WaitAsync(() => context.Embed.Done > 0, "the first vectors");
            var first = context.Embed.Snapshot();
            Assert.Equal(490, first.Total); // 500 texts, 10 already embedded: the count at the stage start, not the 64 texts fetched so far

            // The file stage stores the rest while the GPU works.
            for (var batch = 0; batch < 19; batch++)
            {
                await store.UpsertDocumentsAsync(Documents(project, source, 50 + batch * 50, 50, 10), Ct);
                signal.Pulse(500);
                snapshots.Enqueue(context.Embed.Snapshot());
            }
            // The file stage is still running (not completed): the timed recount follows it.
            await WaitAsync(() => context.Embed.Total == All, "the recount to see every stored text");
            var midway = context.Embed.Snapshot();
            Assert.Equal(All, midway.Total);
            Assert.InRange(midway.Done, 1, Held);
            Assert.True(midway.Done < All / 2, $"the total is known long before the stage nears its end ({midway.Done} of {All} done)");
            // The bar's fill and percent are done / real total.
            Assert.InRange(midway.Percent!.Value, 0, 50);
            Assert.Equal(Math.Round(100.0 * midway.Done / All, 1), midway.Percent!.Value);
            // The prepared batches say what they hold and what they wait for.
            Assert.Equal(EmbeddingDeviceKinds.Gpu, midway.QueueDevice);
            Assert.InRange(midway.QueueDepth, 0, 1);
            Assert.InRange(midway.QueuedItems, 0, (midway.QueueDepth + 1) * 16L);
            // The total never shrinks below what was stored and fetched, and never counts a text twice.
            Assert.All(snapshots, s => Assert.InRange(s.Total!.Value, s.Done, All));
        }
        finally
        {
            provider.Release();
        }

        signal.Complete();
        await AssertCompletedAsync(stage, context, store, model, project);
    }

    [Fact]
    public async Task The_embedding_total_is_final_as_soon_as_the_file_stage_completes_even_when_the_recount_waits_long()
    {
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        const string model = "test:progress-final@1";
        await store.UpsertDocumentsAsync(Documents(project, source, 0, 50, 10), Ct);
        await store.StoreEmbeddingsAsync(project, model, 8, Enumerable.Range(0, 10).Select(d => ($"h-text {d}-0", PipelineStore.Vector(d))).ToList(), Ct);

        var provider = new SlowGpuProvider(model, TimeSpan.FromMilliseconds(15), holdAfter: Held);
        var indexer = new EmbeddingIndexer(store, new FixedEmbeddingService(provider), NullLogger<EmbeddingIndexer>.Instance);
        var signal = new EmbeddingWorkSignal();
        var context = new EmbeddingStageContext();
        // A pause between recounts far longer than the test (what a slow count on a large project or a loaded machine stretches it to).
        var options = new EmbeddingStageOptions { BatchSize = 16, QueueDepth = 1, RecountInterval = TimeSpan.FromHours(1) };
        var stage = Task.Run(() => indexer.EmbedProjectAsync(project, options, signal, context, Ct), Ct);
        try
        {
            await WaitAsync(() => context.Embed.Done > 0, "the first vectors");
            for (var batch = 0; batch < 19; batch++)
            {
                await store.UpsertDocumentsAsync(Documents(project, source, 50 + batch * 50, 50, 10), Ct);
                signal.Pulse(500);
            }
            // A count taken while vectors are stored is a lower bound (a vector committed during the count is in neither number) that the
            // next recount corrects: count while the GPU holds and every vector it returned is stored, so this one count is exact.
            await WaitAsync(() => provider.Holding && context.Embed.Done == provider.Passed, "the GPU to hold with its vectors stored");
            // No more chunks come: the stage counts the final total at once instead of after the pause.
            signal.Complete();
            await WaitAsync(() => context.Embed.Total == All, "the count after the file stage completed");
            var final = context.Embed.Snapshot();
            Assert.InRange(final.Done, 1, Held);
            Assert.Equal(Math.Round(100.0 * final.Done / All, 1), final.Percent!.Value);
        }
        finally
        {
            provider.Release();
        }
        await AssertCompletedAsync(stage, context, store, model, project);
    }

    /// <summary>Texts of the two tests above that need a vector: 1,000 files of 10 texts, 10 of them embedded by an earlier run.</summary>
    private const long All = 10_000 - 10;
    /// <summary>Texts the GPU embeds before it holds (well below half of <see cref="All"/>).</summary>
    private const long Held = 2_000;

    private static async Task AssertCompletedAsync(Task<EmbeddingRunResult> stage, EmbeddingStageContext context, IKnowledgeIndexWriter store, string model, string project)
    {
        var result = await stage;
        Assert.False(result.Degraded, result.Message);
        Assert.Equal((int)All, result.Embedded);
        var end = context.Embed.Snapshot();
        Assert.Equal(IndexStageStates.Done, end.State);
        Assert.Equal(All, end.Total);
        Assert.Equal(All, end.Done);
        Assert.Equal(0, await store.CountPendingEmbeddingsAsync(model, [project], Ct));
    }

    /// <summary>
    /// A page of pending work is a snapshot: a vector stored while it is read is missing from it. A later chunk with the same text as one in
    /// flight then shows up as pending, and must not be embedded (and counted) a second time.
    /// </summary>
    [Fact]
    public async Task A_text_stored_while_the_next_page_is_read_is_not_embedded_or_counted_again()
    {
        var store = await database.CreateStoreAsync();
        var project = PipelineStore.NewProject();
        var source = Guid.NewGuid();
        const string model = "test:progress-twice@1";
        // The first page of the fetcher (64 chunks) is one file; the next file repeats four of its texts.
        var first = Enumerable.Range(0, 64).Select(t => $"first {t}").ToList();
        var second = Enumerable.Range(0, 60).Select(t => $"second {t}").Concat(first.Take(4)).ToList();
        await store.UpsertDocumentsAsync([PipelineStore.Document(project, source, "src/a.cs", first), PipelineStore.Document(project, source, "src/b.cs", second)], Ct);
        const int distinct = 124;

        var writer = DispatchProxy.Create<IKnowledgeIndexWriter, SlowPageWriter>();
        var pages = (SlowPageWriter)(object)writer;
        pages.Inner = store;
        var provider = new GatedGpuProvider(model, pages.SecondPageRead);
        var indexer = new EmbeddingIndexer(writer, new FixedEmbeddingService(provider), NullLogger<EmbeddingIndexer>.Instance);
        // The second page is returned only once every vector of the first one is stored and reported.
        var context = new EmbeddingStageContext { OnProgress = (done, _) => { if (done >= 64) pages.FirstPageStored(); } };
        var options = new EmbeddingStageOptions { BatchSize = 8, QueueDepth = 16, RecountInterval = TimeSpan.FromHours(1) };

        var result = await indexer.EmbedProjectAsync(project, options, EmbeddingWorkSignal.Finished(), context, Ct).WaitAsync(TimeSpan.FromSeconds(60), Ct);

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(distinct, provider.Texts.Count);
        Assert.Equal(distinct, provider.Texts.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(distinct, result.Embedded);
        Assert.Equal((distinct, (long?)distinct), (context.Embed.Snapshot().Done, context.Embed.Snapshot().Total));
        Assert.Equal(0, await store.CountPendingEmbeddingsAsync(model, [project], Ct));
    }

    /// <summary>The real store, with the second page of pending work handed out only after the first page's vectors were stored.</summary>
    public class SlowPageWriter : DispatchProxy
    {
        private readonly TaskCompletionSource read = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource stored = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int calls;
        public IKnowledgeIndexWriter Inner { get; set; } = null!;
        /// <summary>The second page was read from the database (nothing of the first one is stored yet).</summary>
        public Task SecondPageRead => read.Task;
        public void FirstPageStored() => stored.TrySetResult();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            var result = targetMethod!.Invoke(Inner, args);
            return targetMethod.Name == nameof(IKnowledgeIndexWriter.GetPendingEmbeddingsPageAsync) && Interlocked.Increment(ref calls) == 2
                ? HoldAsync((Task<EmbeddingWorkPage>)result!)
                : result;
        }

        private async Task<EmbeddingWorkPage> HoldAsync(Task<EmbeddingWorkPage> query)
        {
            var page = await query;
            read.TrySetResult();
            await stored.Task;
            return page;
        }
    }

    /// <summary>A GPU that computes nothing before <paramref name="open"/> and records every text it is sent.</summary>
    private sealed class GatedGpuProvider(string modelKey, Task open) : IEmbeddingProvider
    {
        public ConcurrentQueue<string> Texts { get; } = new();
        public string ModelKey => modelKey;
        public int Dimensions => 8;
        public int PreferredBatchSize => 8;
        public int MaxConcurrentCalls => 1;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            await open.WaitAsync(cancellationToken);
            foreach (var input in inputs) Texts.Enqueue(input);
            return inputs.Select((_, i) => PipelineStore.Vector(i)).ToList();
        }
    }

    [Fact]
    public void The_eta_uses_a_rate_smoothed_over_minutes_and_is_estimating_until_it_is_stable()
    {
        var clock = new SteppedClock();
        var meter = new StageMeter(IndexStages.Embed, "texts", clock);
        meter.SetTotal(490_540);
        meter.SetDone(25_183);
        meter.Start();
        var before = meter.Snapshot();
        Assert.Null(before.EtaSeconds);
        Assert.True(before.Estimating);

        // Batches of 192 texts arrive every 10 s (19.2 texts/s), with some jitter between batches.
        var etas = new List<double>();
        for (var step = 1; step <= 120; step++)
        {
            clock.Advance(TimeSpan.FromSeconds(step % 2 == 0 ? 8 : 12));
            meter.Add(192);
            var snapshot = meter.Snapshot();
            if (step * 10 < StageMeter.WarmUp.TotalSeconds - 10) Assert.True(snapshot.Estimating, $"still estimating after {step * 10} s");
            if (snapshot.EtaSeconds is { } eta) etas.Add(eta);
        }
        var last = meter.Snapshot();
        Assert.False(last.Estimating);
        var remaining = 490_540 - last.Done;
        // Remaining texts at 19.2 texts/s: hours, not "about a minute" (within 10 %).
        Assert.InRange(last.EtaSeconds!.Value, remaining / 19.2 * 0.9, remaining / 19.2 * 1.1);
        Assert.InRange(last.PerSecond!.Value, 17, 21.5);
        // Steady: after the warm-up the estimate only moves by the jitter, never by orders of magnitude.
        Assert.All(etas.Zip(etas.Skip(1)), pair => Assert.InRange(pair.Second / pair.First, 0.9, 1.1));

        // Waiting for the file stage does not drag the smoothed rate down.
        meter.Wait();
        clock.Advance(TimeSpan.FromMinutes(5));
        meter.Snapshot();
        meter.Resume();
        clock.Advance(TimeSpan.FromSeconds(10));
        meter.Add(192);
        Assert.InRange(meter.Snapshot().PerSecond!.Value, 17, 21.5);
    }

    private static IndexStageProgress Stage(string stage, string state, long done, long? total, double elapsed, double? eta) =>
        new(stage, state, done, total, null, eta, 0, stage == IndexStages.Embed ? "texts" : "items") { ElapsedSeconds = elapsed };

    /// <summary>The owner's run: the file stage is done, the embedding stage has 25,183 of 490,540 texts after 22 minutes at 19.2 texts/s.</summary>
    private static IReadOnlyList<IndexStageProgress> LongEmbeddingRun(long embedded, double embedElapsed) =>
    [
        Stage(IndexStages.Scan, IndexStageStates.Done, 1, 1, 12, null),
        Stage(IndexStages.Parse, IndexStageStates.Done, 37_000, 37_000, 900, null),
        Stage(IndexStages.Write, IndexStageStates.Done, 37_000, 37_000, 920, null),
        Stage(IndexStages.Corpus, IndexStageStates.Done, 3, 3, 240, null),
        Stage(IndexStages.Link, IndexStageStates.Done, 1, 1, 180, null),
        Stage(IndexStages.Embed, IndexStageStates.Running, embedded, 490_540, embedElapsed, (490_540 - embedded) / 19.2),
        Stage(IndexStages.VectorIndex, IndexStageStates.Pending, 0, null, 0, null),
    ];

    [Fact]
    public void The_whole_run_is_weighted_by_the_real_work_of_its_stages()
    {
        var stages = LongEmbeddingRun(25_183, 1_320);
        var overall = IndexStageWeights.Overall(stages)!.Value;
        // Not 95 %: the hours of embedding left dominate the run.
        Assert.InRange(overall, 5, 20);
        Assert.Equal(Math.Round((490_540 - 25_183) / 19.2), Math.Round(IndexStageWeights.Eta(stages)!.Value));
        Assert.InRange(stages.Single(s => s.Stage == IndexStages.Embed).Percent!.Value, 5.1, 5.2);
        // Nearly done only when the embedding is nearly done.
        Assert.InRange(IndexStageWeights.Overall(LongEmbeddingRun(485_000, 25_000))!.Value, 95, 99.5);
        // Without measured durations (stages that have not run long enough) the typical shares apply.
        var unmeasured = new[] { new IndexStageProgress(IndexStages.Parse, IndexStageStates.Running, 50, 100, null, null), new IndexStageProgress(IndexStages.Embed, IndexStageStates.Running, 0, 1000, null, null) };
        Assert.Equal(Math.Round(100 * 0.2 * 0.5 / 0.75, 1), IndexStageWeights.Overall(unmeasured));

        var text = IndexProgressText.Format(new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "dotnet-runtime", Phase = IndexPhases.Embedding, OverallPercent = overall, EtaSeconds = IndexStageWeights.Eta(stages),
            Stages = stages.Select(s => s.Stage == IndexStages.Embed ? s with { QueueDepth = 4, QueuedItems = 768, QueueDevice = EmbeddingDeviceKinds.Gpu } : s).ToList(),
        });
        Assert.Contains("25183/490540 texts (5.1 %)", text, StringComparison.Ordinal);
        Assert.Contains("4 batches (~768 texts) ready for the GPU", text, StringComparison.Ordinal);
        Assert.Contains("6h 43m", text, StringComparison.Ordinal);
        Assert.DoesNotContain("queue 4", text, StringComparison.Ordinal);
    }

    [Fact]
    public void All_running_indexing_weights_each_run_by_its_real_work_and_moves_steadily_through_a_long_embedding_phase()
    {
        var now = DateTimeOffset.Parse("2026-11-25T12:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        IndexProgress Long(double minutes)
        {
            var embedded = (long)(25_183 + minutes * 60 * 19.2);
            var stages = LongEmbeddingRun(embedded, 1_320 + minutes * 60);
            return new IndexProgress
            {
                RunId = Guid.Empty, ProjectId = "dotnet-runtime", Phase = IndexPhases.Embedding, StartedAt = now.AddSeconds(-(3_600 + minutes * 60)),
                FilesProcessed = 37_000, FilesTotal = 37_000, EmbeddingsDone = (int)embedded, EmbeddingsTotal = 490_540,
                Stages = stages, OverallPercent = IndexStageWeights.Overall(stages), EtaSeconds = IndexStageWeights.Eta(stages),
            };
        }
        // A small run that is nearly done does not lift the combined bar: runs count with their work, not one each.
        var small = new IndexProgress
        {
            RunId = Guid.NewGuid(), ProjectId = "docs", Phase = IndexPhases.Embedding, StartedAt = now.AddSeconds(-60), FilesProcessed = 40, FilesTotal = 40,
            EmbeddingsDone = 190, EmbeddingsTotal = 200, OverallPercent = 98, EtaSeconds = 3,
            Stages = [Stage(IndexStages.Embed, IndexStageStates.Running, 190, 200, 50, 3)],
        };
        var combined = LiveIndexing.Of([Long(0), small], now);
        Assert.Equal(2, combined.Runs);
        Assert.InRange(combined.Percent, Long(0).OverallPercent!.Value - 1, Long(0).OverallPercent!.Value + 1);
        Assert.Equal(TimeSpan.FromSeconds(Math.Ceiling(Long(0).EtaSeconds!.Value)), combined.Remaining);

        // Over an hour of embedding the combined bar rises steadily and the time left falls by the time that passed.
        double? previousPercent = null;
        TimeSpan? previousRemaining = null;
        for (var minutes = 0; minutes <= 60; minutes += 5)
        {
            var at = now.AddMinutes(minutes);
            var run = Long(minutes) with { StartedAt = now.AddSeconds(-3_600) };
            var live = LiveIndexing.Of([run], at);
            if (previousPercent is { } p) Assert.InRange(live.Percent - p, 0.2, 3);
            if (previousRemaining is { } r) Assert.InRange((r - live.Remaining!.Value).TotalMinutes, 4.5, 5.5);
            Assert.True(live.Percent < 40, $"{live.Percent} % after {minutes} min");
            previousPercent = live.Percent;
            previousRemaining = live.Remaining;
        }

        // A run still estimating its time left keeps the combined time unknown, but its percent counts by its work.
        var estimating = Long(0) with { EtaSeconds = null };
        Assert.Null(LiveIndexing.Of([estimating, small], now).Remaining);
        Assert.InRange(LiveIndexing.Of([estimating, small], now).Percent, estimating.OverallPercent!.Value - 1, estimating.OverallPercent!.Value + 1);
    }

    private static async Task WaitAsync(Func<bool> condition, string what)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        while (!condition())
        {
            try { await Task.Delay(20, timeout.Token); }
            catch (OperationCanceledException) when (!Ct.IsCancellationRequested) { Assert.Fail("Timed out waiting for " + what); }
        }
    }
}
