// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Reflection;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.IntegrationTests.Sqlite;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Indexing.Engine;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Indexing;

/// <summary>
/// The embedding stage on the dispatcher of ContextIndex Engine: what a stage promises when devices fail, pause, change or are cancelled. Every
/// rule is checked on the previous dispatcher too (<c>ContextIndex:Embeddings:EngineDispatcher</c> = <c>false</c>). The rules of device pools are in
/// <see cref="EmbeddingDevicePoolTests"/>, which also runs on both.
/// </summary>
public sealed class EngineDispatcherTests(SqliteTestDatabase database) : IClassFixture<SqliteTestDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Model = "test:dispatch@1";

    [Fact]
    public void The_engine_dispatches_unless_it_is_turned_off()
    {
        Assert.True(new EmbeddingOptions().EngineDispatcher);
        Assert.True(new IndexingOptions().EngineDispatcher);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task Every_text_gets_its_own_vector_whichever_device_computed_it(bool engine)
    {
        // Batches are split for the slow device, moved from the failing one and repeated at the end: no vector may end up with another text.
        var stage = await StageAsync(engine, texts: 500, [
            new Device("gpu:a", async (_, texts, token) => { await Task.Delay(2, token); return Vectors(texts); }),
            new Device("gpu:b", (call, texts, _) => call > 3 ? throw new EmbeddingDeviceFailedException("gpu:b", "device reset") : Task.FromResult(Vectors(texts))),
            new Device("cpu", async (_, texts, token) => { await Task.Delay(20, token); return Vectors(texts); }),
        ], new Scheduler { StealTail = true, BatchSizes = new() { ["cpu"] = 3 } });
        var result = await stage.RunAsync();

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(500, result.Embedded);
        Assert.Equal(500, stage.Stored.Count);
        Assert.All(stage.Stored, s => Assert.Equal(Vector(s.Key["h-".Length..]), s.Value));
        Assert.Equal(500 * 4, result.Tokens);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task A_batch_that_fails_once_is_tried_again_on_the_same_device(bool engine)
    {
        var scheduler = new Scheduler();
        var flaky = new Device("gpu:a", (call, texts, _) => call == 2 ? throw new HttpRequestException("connection reset") : Task.FromResult(Vectors(texts)));
        var cpu = new Device("cpu", async (_, texts, token) => { await Task.Delay(5, token); return Vectors(texts); });
        var stage = await StageAsync(engine, texts: 80, [flaky, cpu], scheduler);
        var result = await stage.RunAsync();

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(80, result.Embedded);
        Assert.All(result.PoolDevices!, d => Assert.Equal(EmbeddingPoolDeviceStates.Active, d.State));
        // The same texts again, on the same device; the scheduler hears of the batch once, as computed, with its characters and tokens.
        Assert.Equal(flaky.Calls[1], flaky.Calls[2]);
        await WaitUntilAsync(() => scheduler.Completions.Sum(c => c.Texts) >= 80);
        Assert.Equal(80, scheduler.Completions.Sum(c => c.Texts));
        Assert.All(scheduler.Completions, c => Assert.True(c.Succeeded, c.Error));
        Assert.Equal(80 * 4, scheduler.Completions.Sum(c => c.Tokens));
        Assert.Equal(flaky.Calls.Where((_, i) => i != 1).Concat(cpu.Calls).Sum(c => c.Sum(t => (long)t.Length)), scheduler.Completions.Sum(c => c.Characters));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task A_device_that_fails_twice_with_a_batch_leaves_the_stage_with_the_reason(bool engine)
    {
        var scheduler = new Scheduler();
        var broken = new Device("gpu:a", (call, texts, _) => call > 1 ? throw new IOException("the driver does not answer") : Task.FromResult(Vectors(texts)));
        var stage = await StageAsync(engine, texts: 80, [broken, new Device("cpu", async (_, texts, token) => { await Task.Delay(2, token); return Vectors(texts); })], scheduler);
        var result = await stage.RunAsync();

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(80, result.Embedded);
        Assert.Equal(3, broken.Calls.Count);
        var outcome = result.PoolDevices!.Single(d => d.DeviceId == "gpu:a");
        Assert.Equal((EmbeddingPoolDeviceStates.Failed, "the driver does not answer"), (outcome.State, outcome.Reason));
        await WaitUntilAsync(() => scheduler.Completions.Any(c => !c.Succeeded));
        var failed = Assert.Single(scheduler.Completions, c => !c.Succeeded);
        Assert.Equal(("gpu:a", 8, "the driver does not answer"), (failed.ExecutorId, failed.Texts, failed.Error));
        Assert.Equal(broken.Calls[1].Sum(t => (long)t.Length), failed.Characters);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task A_wrong_number_of_vectors_fails_the_stage_at_once(bool engine)
    {
        var wrong = new Device("gpu:a", (_, texts, _) => Task.FromResult(Vectors(texts.Skip(1).ToList())));
        var stage = await StageAsync(engine, texts: 80, [wrong, new Device("cpu", async (_, texts, token) => { await Task.Delay(100, token); return Vectors(texts); })]);
        var result = await stage.RunAsync();

        Assert.True(result.Degraded);
        Assert.Equal("Embedding provider returned an unexpected number of vectors.", result.Message);
        Assert.Single(wrong.Calls);
        Assert.Equal(80, result.Pending + result.Embedded);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task A_device_that_pauses_leaves_its_work_to_the_others(bool engine)
    {
        var stage = await StageAsync(engine, texts: 80, [
            new Device("gpu:a", (call, texts, _) => call > 1 ? throw new EmbeddingPausedException("the GPU is away") : Task.FromResult(Vectors(texts))),
            new Device("cpu", async (_, texts, token) => { await Task.Delay(2, token); return Vectors(texts); }),
        ]);
        var result = await stage.RunAsync();

        Assert.False(result.Degraded || result.Paused, result.Message);
        Assert.Equal(80, result.Embedded);
        var outcome = result.PoolDevices!.Single(d => d.DeviceId == "gpu:a");
        Assert.Equal((EmbeddingPoolDeviceStates.Paused, "the GPU is away"), (outcome.State, outcome.Reason));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task When_the_last_device_pauses_the_stage_pauses_and_keeps_what_is_computed(bool engine)
    {
        // The provider's own device, without a pool; the file stage never ends, so only the pause can end the stage.
        var own = new Device("own", (call, texts, _) => call > 3 ? throw new EmbeddingPausedException("the GPU is away") : Task.FromResult(Vectors(texts)));
        var stage = await StageAsync(engine, texts: 80, [], own: own);
        var context = new EmbeddingStageContext();
        var result = await stage.RunAsync(new EmbeddingWorkSignal(), context);

        Assert.True(result.Paused);
        Assert.False(result.Degraded, result.Message);
        Assert.Equal("the GPU is away", result.Message);
        Assert.Equal((24, 56L), (result.Embedded, result.Pending));
        Assert.Equal(24, stage.Stored.Count);
        Assert.Equal(4, own.Calls.Count);
        Assert.Equal(IndexStageStates.Paused, context.Embed.Snapshot().State);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task A_single_device_that_fails_ends_the_stage_with_its_own_message(bool engine)
    {
        var own = new Device("own", (call, texts, _) => call > 2 ? throw new IOException("the server is gone") : Task.FromResult(Vectors(texts)));
        var stage = await StageAsync(engine, texts: 80, [], own: own);
        var result = await stage.RunAsync(new EmbeddingWorkSignal());

        Assert.True(result.Degraded);
        Assert.Equal("Embedding failed: the server is gone", result.Message);
        // Two batches, and two tries of the third.
        Assert.Equal(4, own.Calls.Count);
        Assert.Equal(80, result.Pending + stage.Stored.Count);
    }

    [Fact]
    public async Task A_call_that_times_out_is_a_failure_and_not_a_lost_batch()
    {
        // The previous dispatcher took the time limit of a request for a cancelled stage: it reported success and left the texts without a vector.
        var own = new Device("own", (call, texts, _) => call > 2 ? throw new TaskCanceledException("The request timed out.") : Task.FromResult(Vectors(texts)));
        var stage = await StageAsync(engine: true, texts: 80, [], own: own);
        var result = await stage.RunAsync();

        Assert.True(result.Degraded);
        Assert.Equal("Embedding failed: The request timed out.", result.Message);
        Assert.Equal(80, result.Pending + stage.Stored.Count);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task A_cancelled_stage_ends_at_once_and_stores_what_is_computed(bool engine)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var computed = 0;
        var own = new Device("own", async (call, texts, token) =>
        {
            if (call > 5)
            {
                await cancel.CancelAsync();
                await Task.Delay(Timeout.Infinite, token);
            }
            Interlocked.Add(ref computed, texts.Count);
            return Vectors(texts);
        });
        var stage = await StageAsync(engine, texts: 200, [], own: own);
        // The database is slow: finished vectors wait for it when the stage is cancelled.
        stage.StoreDelay = TimeSpan.FromMilliseconds(100);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stage.RunAsync(cancellationToken: cancel.Token).WaitAsync(TimeSpan.FromSeconds(20), Ct));

        Assert.Equal(40, computed);
        Assert.Equal(40, stage.Stored.Count);
        Assert.Equal(160, await stage.Store.CountPendingEmbeddingsAsync(Model, [stage.Project], Ct));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task A_pool_that_joins_brings_its_batch_size_and_the_own_device_gets_no_more_work(bool engine)
    {
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var own = new Device("own", async (call, texts, token) =>
        {
            // The pool opens while the second batch runs.
            if (call == 2) opened.TrySetResult();
            await Task.Delay(call < 2 ? 1 : 300, token);
            return Vectors(texts);
        });
        var pool = new Device("gpu:b", async (_, texts, token) => { await Task.Delay(5, token); return Vectors(texts); });
        var stage = await StageAsync(engine, texts: 600, [pool], new Scheduler { PoolBatchSize = 32 }, own, "gpu:a", opened.Task);
        var result = await stage.RunAsync(options: Options() with { BatchSize = null });

        Assert.False(result.Degraded, result.Message);
        Assert.Equal(600, result.Embedded);
        Assert.All(own.Calls, c => Assert.InRange(c.Count, 1, 8));
        Assert.InRange(own.Calls.Count, 2, 4);
        Assert.Contains(pool.Calls, c => c.Count == 32);
        Assert.Equal(600 - own.Calls.Sum(c => c.Count), pool.Calls.Sum(c => c.Count));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task When_the_pool_and_then_the_own_device_fail_the_stage_names_every_reason(bool engine)
    {
        var opened = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var poolFailed = 0;
        var own = new Device("own", async (_, texts, token) =>
        {
            opened.TrySetResult();
            await Task.Delay(20, token);
            return Volatile.Read(ref poolFailed) == 1 ? throw new EmbeddingDeviceFailedException("gpu:a", "gpu:a was removed") : Vectors(texts);
        });
        var pool = new Device("gpu:b", (_, _, _) =>
        {
            Volatile.Write(ref poolFailed, 1);
            throw new EmbeddingDeviceFailedException("gpu:b", "gpu:b was reset");
        });
        var stage = await StageAsync(engine, texts: 2000, [pool], own: own, ownDevice: "gpu:a", open: opened.Task);
        var result = await stage.RunAsync();

        Assert.True(result.Degraded);
        Assert.StartsWith("Embedding failed: Every embedding device failed: ", result.Message, StringComparison.Ordinal);
        Assert.Contains("gpu:a was removed", result.Message, StringComparison.Ordinal);
        Assert.Contains("gpu:b was reset", result.Message, StringComparison.Ordinal);
        Assert.Equal(2000, result.Pending + stage.Stored.Count);
    }

    [Fact]
    public async Task Texts_the_file_stage_stores_one_by_one_do_not_wait_for_a_full_batch()
    {
        var own = new Device("own", (_, texts, _) => Task.FromResult(Vectors(texts)));
        var stage = await StageAsync(engine: true, texts: 3, [], own: own);
        var signal = new EmbeddingWorkSignal();
        var run = stage.RunAsync(signal);
        await WaitUntilAsync(() => stage.Stored.Count == 3);
        await stage.AddAsync("later", 2);
        signal.Pulse(2);
        await WaitUntilAsync(() => stage.Stored.Count == 5);
        signal.Complete();
        Assert.Equal(5, (await run).Embedded);
    }

    // ------------------------------------------------------------------ helpers

    private static EmbeddingStageOptions Options() => new() { BatchSize = 8, QueueDepth = 4, SchedulerId = Scheduler.SchedulerId, RetryDelay = TimeSpan.FromMilliseconds(1) };

    /// <summary>A vector that belongs to the text of the chunk (the last line: the model also gets the title of the document).</summary>
    private static float[] Vector(string text)
    {
        var hash = new HashCode();
        hash.Add(text[(text.LastIndexOf('\n') + 1)..].Trim(), StringComparer.Ordinal);
        var random = new Random(hash.ToHashCode());
        return Enumerable.Range(0, 8).Select(_ => (float)random.NextDouble() + 0.01f).ToArray();
    }

    private static EmbeddingCallResult Vectors(IReadOnlyList<string> texts) => new(texts.Select(Vector).ToList(), texts.Count * 4L, EmbeddingTokenSource.Tokenizer);

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) Assert.Fail("The condition was not met in time.");
            await Task.Delay(10, Ct);
        }
    }

    /// <summary>A stage over <paramref name="texts"/> stored texts. Without <paramref name="own"/> the pool is opened before the first batch.</summary>
    private async Task<Stage> StageAsync(bool engine, int texts, Device[] pool, Scheduler? scheduler = null, Device? own = null, string? ownDevice = null, Task? open = null)
    {
        var stage = new Stage(await database.CreateStoreAsync(), engine, new Provider(pool, own, ownDevice, open ?? Task.CompletedTask), scheduler ?? new Scheduler());
        await stage.AddAsync("text", texts);
        return stage;
    }

    private sealed class Stage
    {
        private readonly EmbeddingIndexer indexer;
        private readonly RecordingWriter writer;

        public Stage(IKnowledgeStore store, bool engine, Provider provider, Scheduler scheduler)
        {
            Store = store;
            var proxy = DispatchProxy.Create<IKnowledgeIndexWriter, RecordingWriter>();
            writer = (RecordingWriter)(object)proxy;
            writer.Inner = store;
            indexer = new EmbeddingIndexer(proxy, new FixedEmbeddingService(provider), NullLogger<EmbeddingIndexer>.Instance, engine: new EngineSource(scheduler),
                indexingOptions: new IndexingOptions { EngineDispatcher = engine });
        }

        public IKnowledgeStore Store { get; }
        public string Project { get; } = PipelineStore.NewProject();
        /// <summary>The stored vectors by the hash of their text.</summary>
        public ConcurrentDictionary<string, float[]> Stored => writer.Stored;
        public TimeSpan StoreDelay { set => writer.Delay = value; }

        public async Task AddAsync(string name, int count)
        {
            var texts = Enumerable.Range(0, count).Select(i => $"{Project} {name} {i} {new string('x', i % 17)}").ToList();
            await Store.UpsertDocumentsAsync(texts.Chunk(10).Select((t, i) => PipelineStore.Document(Project, Guid.NewGuid(), $"src/{name}{i:0000}.cs", t)).ToList(), Ct);
        }

        public Task<EmbeddingRunResult> RunAsync(EmbeddingWorkSignal? signal = null, EmbeddingStageContext? context = null, EmbeddingStageOptions? options = null,
            CancellationToken? cancellationToken = null) =>
            indexer.EmbedProjectAsync(Project, options ?? Options(), signal ?? EmbeddingWorkSignal.Finished(), context ?? new EmbeddingStageContext(), cancellationToken ?? Ct)
                .WaitAsync(TimeSpan.FromSeconds(60), Ct);
    }

    /// <summary>The real store, with the vectors it was given.</summary>
    public class RecordingWriter : DispatchProxy
    {
        public IKnowledgeIndexWriter Inner { get; set; } = null!;
        public TimeSpan Delay { get; set; }
        public ConcurrentDictionary<string, float[]> Stored { get; } = new(StringComparer.Ordinal);

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == nameof(IKnowledgeIndexWriter.StoreEmbeddingsAsync) ? StoreAsync(targetMethod, args!) : targetMethod.Invoke(Inner, args);

        private async Task StoreAsync(MethodInfo method, object?[] args)
        {
            if (Delay > TimeSpan.Zero) await Task.Delay(Delay);
            await (Task)method.Invoke(Inner, args)!;
            foreach (var (hash, vector) in (IReadOnlyList<(string TextHash, float[] Vector)>)args[3]!)
                Assert.True(Stored.TryAdd(hash, vector), $"{hash} was stored twice");
        }
    }

    private sealed class FixedEmbeddingService(IEmbeddingProvider provider) : IEmbeddingService
    {
        public Task<IEmbeddingProvider?> GetProviderForProjectAsync(string projectId, CancellationToken cancellationToken) => Task.FromResult<IEmbeddingProvider?>(provider);
        public Task<IEmbeddingProvider?> GetProviderAsync(string profileId, CancellationToken cancellationToken) => Task.FromResult<IEmbeddingProvider?>(provider);
        public Task<IReadOnlyCollection<string>> GetActiveModelKeysAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyCollection<string>>([provider.ModelKey]);
        public void Invalidate() { }
    }

    private sealed class EngineSource(Scheduler scheduler) : IIndexingEngineSource
    {
        public IReadOnlyList<EmbeddingSchedulerRegistration> Schedulers => [new("acme.dispatch", "Acme", scheduler, false, () => null)];
        public IReadOnlyList<ProgressObserverRegistration> Observers => [];
    }

    private sealed class Scheduler : IEmbeddingDevicePoolScheduler, IEmbeddingBatchObserver
    {
        public const string SchedulerId = "acme.dispatch/all";
        public string Id => SchedulerId;
        public string DisplayName => "Acme";
        public int ContractVersion => IndexingEngineApi.Version;
        public bool StealTail { get; init; }
        public int? PoolBatchSize { get; init; }
        public Dictionary<string, int>? BatchSizes { get; init; }
        public ConcurrentQueue<EmbeddingBatchCompletion> Completions { get; } = new();
        public EmbeddingDevicePoolPlan PlanDevices(EmbeddingDevicePoolRequest request) =>
            new() { Devices = request.Devices.Select(d => new EmbeddingPoolDeviceUse(d.Id)).ToList(), BatchSize = PoolBatchSize };
        public void PoolOpened(EmbeddingDevicePool pool) { }
        public EmbeddingSchedulePlan Plan(EmbeddingScheduleRequest request) => new() { StealTail = StealTail ? true : null, MaxBatchTexts = BatchSizes };
        public string? Route(EmbeddingBatchRoutingRequest request) => null;
        public void OnBatchCompleted(EmbeddingBatchCompletion completion) => Completions.Enqueue(completion);
    }

    /// <summary>A device with one session; <paramref name="embed"/> gets the number of the call, from 1.</summary>
    private sealed class Device(string id, Func<int, IReadOnlyList<string>, CancellationToken, Task<EmbeddingCallResult>> embed) : IEmbeddingDeviceExecutor
    {
        private readonly List<IReadOnlyList<string>> calls = [];
        public IReadOnlyList<IReadOnlyList<string>> Calls { get { lock (calls) return calls.ToList(); } }
        public string Id => id;
        public string DeviceId => id;
        public string PoolDeviceKind => id == "cpu" ? EmbeddingPoolDeviceKinds.Cpu : EmbeddingPoolDeviceKinds.Gpu;
        public EmbeddingExecutorCapacity Capacity => new(1, null, id == "cpu" ? EmbeddingDeviceKinds.Cpu : EmbeddingDeviceKinds.Gpu, id);

        public async Task<EmbeddingCallResult> EmbedPassagesAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
        {
            int call;
            lock (calls)
            {
                calls.Add(texts.ToList());
                call = calls.Count;
            }
            return await embed(call, texts, cancellationToken);
        }
    }

    private sealed class Provider(Device[] pool, Device? own, string? ownDevice, Task open) : ITokenCountingEmbeddingProvider, IEmbeddingCapacity, IEmbeddingDevicePoolSource
    {
        public string ModelKey => Model;
        public int Dimensions => 8;
        public int PreferredBatchSize => 8;
        public int MaxConcurrentCalls => 1;
        public bool OnGpu => true;
        public int BatchTokens => 512;
        public bool SupportsDevicePools => pool.Length > 0;
        public string? OwnPoolDeviceId => ownDevice;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
            (await EmbedCountingTokensAsync(inputs, purpose, cancellationToken)).Vectors;

        public Task<EmbeddingCallResult> EmbedCountingTokensAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
            purpose == EmbeddingPurpose.Query ? Task.FromResult(Vectors(inputs))
            : own?.EmbedPassagesAsync(inputs, cancellationToken) ?? throw new InvalidOperationException("The stage runs on the pool.");

        public Task<EmbeddingPoolCandidates> ListPoolDevicesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new EmbeddingPoolCandidates("fake", null, 0.999, pool.Select(d => new EmbeddingPoolDevice(d.Id, d.PoolDeviceKind, d.Id)).ToList()));

        public async Task<IEmbeddingDevicePool> OpenPoolAsync(IReadOnlyList<EmbeddingPoolDeviceUse> devices, CancellationToken cancellationToken)
        {
            await open.WaitAsync(cancellationToken);
            return new Pool(pool.Where(d => devices.Any(u => u.Id == d.Id)).ToList());
        }

        private sealed class Pool(IReadOnlyList<IEmbeddingDeviceExecutor> executors) : IEmbeddingDevicePool
        {
            public IReadOnlyList<IEmbeddingDeviceExecutor> Executors => executors;
            public IReadOnlyList<EmbeddingPoolDeviceRefusal> Refused => [];
            public void Dispose() { }
        }
    }
}
