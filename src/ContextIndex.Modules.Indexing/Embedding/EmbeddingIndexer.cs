using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing.Engine;
using ContextIndex.Modules.Indexing.Pipeline;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Embedding;

/// <param name="Tokens">Tokens sent to the embedding model for the stored vectors (see <see cref="EmbeddingIndexer.EmbedBatchAsync"/>).</param>
public sealed record EmbeddingRunResult(int Embedded, long Pending, string? Message, bool Degraded, long Tokens = 0)
{
    /// <summary>Pending texts the opt-in embedding scope leaves keyword-only (test and generated folders of huge projects).</summary>
    public long KeywordOnly { get; init; }
    /// <summary>Why the configured scheduler was not used (null: it was, or the built-in one was configured).</summary>
    public string? SchedulerFallback { get; init; }
    /// <summary>The plugin whose scheduler was configured but not used.</summary>
    public string? SchedulerPluginId { get; init; }
    /// <summary>The vector index after the stage (PostgreSQL; null elsewhere).</summary>
    public VectorIndexStatus? VectorIndex { get; init; }
    /// <summary>Where the vectors were computed ("gpu: NVIDIA …", "cpu", ...; null when nothing was embedded).</summary>
    public string? Device { get; init; }
    /// <summary>
    /// The provider paused embedding (<see cref="EmbeddingPausedException"/>: the device at hand would produce other vectors than the profile's
    /// vector space): the stage stopped without a failure, the remaining chunks stay pending and are embedded when the device is back (the
    /// provider queues an indexing run then). The reason is in <see cref="EmbeddingRunResult.Message"/>.
    /// </summary>
    public bool Paused { get; init; }
    /// <summary>Device kind of the executors that computed vectors (<see cref="EmbeddingDeviceKinds"/>; null when nothing was embedded).</summary>
    public string? DeviceKind { get; init; }
    /// <summary>Sessions (batches in flight) per executor the stage used, and whether the number was chosen automatically.</summary>
    public int Sessions { get; init; }
    public bool SessionsAutomatic { get; init; } = true;
    /// <summary>Seconds the stage computed (for the throughput).</summary>
    public double Seconds { get; init; }
}

/// <summary>Resolved knobs of one embedding stage (settings with their automatic defaults; see <see cref="SystemSettings"/>).</summary>
public sealed record EmbeddingStageOptions
{
    /// <summary>Texts per call (null: the executor's or provider's preferred size).</summary>
    public int? BatchSize { get; init; }
    /// <summary>Batches prepared ahead of the model (null: 4).</summary>
    public int? QueueDepth { get; init; }
    public EmbeddingSessionPoolOptions Sessions { get; init; } = new();
    /// <summary>Folder names whose chunks stay keyword-only (null or empty: embed everything).</summary>
    public IReadOnlyCollection<string>? ExcludedFolders { get; init; }
    public string SchedulerId { get; init; } = IndexingEngineApi.DefaultSchedulerId;
    public VectorIndexOptions VectorIndex { get; init; } = new();
    /// <summary>Vectors per write transaction.</summary>
    public int VectorWriteBatch { get; init; } = 512;
    /// <summary>Delay before a failed batch is retried once.</summary>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);
    /// <summary>
    /// Shortest pause between two recounts of the texts that need a vector while the stage runs (the stage's total). The pause is at least
    /// <see cref="RecountCostFactor"/> times the last count's duration, so counting stays a small share of one database connection.
    /// </summary>
    public TimeSpan RecountInterval { get; init; } = TimeSpan.FromSeconds(10);
    internal const int RecountCostFactor = 20;

    internal const int DefaultQueueDepth = 4;

    /// <summary>The options of a run from the settings (0 = automatic) and the project's chunk count (the embedding scope's threshold).</summary>
    public static EmbeddingStageOptions From(SystemSettings settings, long projectChunks) => new()
    {
        BatchSize = settings.EmbeddingBatchSize > 0 ? settings.EmbeddingBatchSize : null,
        QueueDepth = settings.EmbeddingQueueDepth > 0 ? settings.EmbeddingQueueDepth : null,
        Sessions = new EmbeddingSessionPoolOptions(settings.EmbeddingSessionsPerDevice > 0 ? settings.EmbeddingSessionsPerDevice : null,
            settings.EmbeddingSessionsMin, settings.EmbeddingSessionsMax),
        ExcludedFolders = settings.EmbeddingSkipTestAndGeneratedFolders && projectChunks >= settings.EmbeddingSkipMinChunks && settings.EmbeddingSkipFolders.Count > 0
            ? settings.EmbeddingSkipFolders.Distinct(StringComparer.Ordinal).ToList()
            : null,
        SchedulerId = string.IsNullOrEmpty(settings.EmbeddingScheduler) ? IndexingEngineApi.DefaultSchedulerId : settings.EmbeddingScheduler,
        VectorIndex = new VectorIndexOptions(settings.VectorIndexDeferredBuild, settings.VectorIndexDeferMinVectors, settings.VectorIndexBuildMemoryMb),
    };
}

/// <summary>
/// What the file stage tells the embedding stage: new chunks were stored (<see cref="Pulse"/>), and no more will come (<see cref="Complete"/>).
/// The embedding stage starts with the first stored chunks and finishes once the file stage completed and every stored chunk has a vector.
/// </summary>
public sealed class EmbeddingWorkSignal
{
    private readonly TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource pulse = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long chunksWritten;

    /// <summary>A signal whose producer has already finished (embedding after the file stage, incremental runs, tools).</summary>
    public static EmbeddingWorkSignal Finished()
    {
        var signal = new EmbeddingWorkSignal();
        signal.Complete();
        return signal;
    }

    public bool IsCompleted => completed.Task.IsCompleted;
    public Task Completion => completed.Task;
    public long ChunksWritten => Interlocked.Read(ref chunksWritten);

    /// <summary>New chunks were stored.</summary>
    public void Pulse(int chunks)
    {
        Interlocked.Add(ref chunksWritten, chunks);
        Interlocked.Exchange(ref pulse, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
    }

    /// <summary>The file stage finished (or failed, or was cancelled): no more chunks come.</summary>
    public void Complete()
    {
        completed.TrySetResult();
        Volatile.Read(ref pulse).TrySetResult();
    }

    /// <summary>Waits until new chunks were stored, the producer completed, or the timeout passed.</summary>
    public async Task WaitAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (IsCompleted) return;
        var next = Volatile.Read(ref pulse).Task;
        await Task.WhenAny(next, completed.Task, Task.Delay(timeout, cancellationToken)).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
    }
}

/// <summary>Progress sinks of an embedding stage.</summary>
public sealed class EmbeddingStageContext
{
    public StageMeter Embed { get; init; } = new(IndexStages.Embed, "texts") { WorkersRunAhead = true };
    public StageMeter VectorIndex { get; init; } = new(IndexStages.VectorIndex, "indexes");
    /// <summary>Called when the stage changes the run's visible phase (embedding, building the vector index).</summary>
    public Action<string>? OnPhase { get; init; }
    /// <summary>(done, total) after every stored write batch (the legacy progress callback).</summary>
    public Action<int, int>? OnProgress { get; init; }
}

/// <summary>
/// Computes the missing vectors of a project's chunks in a pipeline: a keyset fetcher (pending chunks after the last chunk id, each page O(page),
/// length-sorted into batches) → a bounded queue (prefetch) → a dispatcher that keeps every executor's sessions busy (the configured scheduler
/// decides which executor takes a batch) → a single vector writer (batched transactions). Vectors are cached by (model, text hash), so unchanged
/// content is never embedded twice and switching models never mixes vector spaces. The stage may start while the file stage still stores
/// chunks (<see cref="EmbeddingWorkSignal"/>): it follows new chunks by id and ends with a verification pass once no more chunks come.
/// The stage's total is the number of texts that need a vector (distinct text hashes without a vector of the model, an index-only count),
/// counted when the stage starts and recounted while it runs (the file stage keeps storing chunks), never only the texts fetched so far.
/// </summary>
public sealed class EmbeddingIndexer(IKnowledgeIndexWriter writer, IEmbeddingService embeddingService, ILogger<EmbeddingIndexer> logger,
    IEnumerable<IEmbeddingExecutorFactory>? executorFactories = null, IIndexingEngineSource? engine = null)
{
    private static readonly ProviderEmbeddingExecutorFactory DefaultFactory = new();
    private IKnowledgeIndexWriter Writer => writer;
    private ILogger Logger => logger;
    /// <summary>Pause between polls while the stage waits for the file stage's next chunks.</summary>
    private static readonly TimeSpan IdlePoll = TimeSpan.FromSeconds(2);

    /// <summary>Embeds everything pending now (the file stage has finished): the legacy entry point.</summary>
    public Task<EmbeddingRunResult> EmbedProjectAsync(string projectId, Action<int, int>? progress, CancellationToken cancellationToken) =>
        EmbedProjectAsync(projectId, new EmbeddingStageOptions(), EmbeddingWorkSignal.Finished(), new EmbeddingStageContext { OnProgress = progress },
            cancellationToken);

    /// <summary>
    /// Where the project's model computes (<see cref="EmbeddingDeviceKinds"/>), as far as the provider reports it (<see cref="IEmbeddingDeviceInfo"/>);
    /// <see cref="EmbeddingDeviceKinds.Unknown"/> otherwise, and when semantic search is off.
    /// </summary>
    public async Task<string> DeviceKindAsync(string projectId, CancellationToken cancellationToken)
    {
        try
        {
            var provider = await embeddingService.GetProviderForProjectAsync(projectId, cancellationToken);
            if (provider is IEmbeddingDeviceInfo device) return device.DeviceKind;
            if (provider is not IEmbeddingCapacity capacity) return EmbeddingDeviceKinds.Unknown;
            if ((await provider.CheckAvailabilityAsync(cancellationToken)).Available) await LoadAsync(provider, projectId, cancellationToken);
            return capacity.OnGpu ? EmbeddingDeviceKinds.Gpu : EmbeddingDeviceKinds.Cpu;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "Could not determine the embedding device of {Project}", projectId);
            return EmbeddingDeviceKinds.Unknown;
        }
    }

    /// <summary>
    /// Loads a local model that reports its capacity (<see cref="IEmbeddingCapacity"/>) before its device and session pool are read: it loads
    /// on its first call, and before that it reports the CPU and one call at a time. One short query does it (queries are never paused and are
    /// not indexing work); a model already on a GPU is not called.
    /// </summary>
    private async Task LoadAsync(IEmbeddingProvider provider, string projectId, CancellationToken cancellationToken)
    {
        if (provider is not IEmbeddingCapacity { OnGpu: false }) return;
        try { await provider.EmbedAsync(["device probe"], EmbeddingPurpose.Query, cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(ex, "The embedding model of {Project} could not be loaded ahead of the embedding stage", projectId);
        }
    }

    public async Task<EmbeddingRunResult> EmbedProjectAsync(string projectId, EmbeddingStageOptions options, EmbeddingWorkSignal signal,
        EmbeddingStageContext context, CancellationToken cancellationToken)
    {
        var meter = context.Embed;
        var provider = await embeddingService.GetProviderForProjectAsync(projectId, cancellationToken);
        if (provider is null)
        {
            meter.Finish(IndexStageStates.Skipped);
            context.VectorIndex.Finish(IndexStageStates.Skipped);
            return new EmbeddingRunResult(0, 0, "Semantic search is disabled for this project (no embedding profile).", false);
        }

        var projects = new[] { projectId };
        var excluded = options.ExcludedFolders is { Count: > 0 } folders ? folders : null;
        var availability = await provider.CheckAvailabilityAsync(cancellationToken);
        if (!availability.Available)
        {
            // Nothing can be embedded: report what waits once the file stage has stored everything.
            await signal.Completion.WaitAsync(cancellationToken);
            var waiting = await writer.CountPendingEmbeddingsAsync(provider.ModelKey, projects, cancellationToken);
            meter.Finish(IndexStageStates.Failed);
            context.VectorIndex.Finish(IndexStageStates.Skipped);
            return new EmbeddingRunResult(0, waiting, $"Embedding model unavailable: {availability.Message}", true);
        }

        await LoadAsync(provider, projectId, cancellationToken);
        var executors = CreateExecutors(provider, options.Sessions);
        var choice = EmbeddingSchedulerResolver.Resolve(options.SchedulerId, engine ?? new EmptyIndexingEngineSource());
        if (choice.FallbackReason is not null) logger.LogWarning("{Reason}", choice.FallbackReason);

        var pending = await writer.CountPendingEmbeddingsAsync(provider.ModelKey, projects, cancellationToken);
        var keywordOnly = excluded is null ? 0 : await writer.CountExcludedPendingEmbeddingsAsync(provider.ModelKey, projects, excluded, cancellationToken);
        var toEmbed = Math.Max(0, pending - keywordOnly);
        var defaultBatch = Math.Clamp(executors[0].Capacity.PreferredBatchSize ?? provider.PreferredBatchSize, 1, IndexingEngineApi.MaxBatchSize);
        var plan = choice.Plugin is { } scheduler
            ? PluginCall.Invoke(() => scheduler.Plan(new EmbeddingScheduleRequest(projectId, provider.ModelKey, toEmbed, defaultBatch,
                Snapshot(executors.Select(e => new ExecutorState(e, e.Capacity.MaxConcurrentBatches)).ToList()))), logger, "Plan")
            : null;
        var batchSize = Math.Clamp(options.BatchSize ?? plan?.BatchSize ?? defaultBatch, 1, IndexingEngineApi.MaxBatchSize);
        var queueDepth = Math.Clamp(options.QueueDepth ?? plan?.QueueDepth ?? EmbeddingStageOptions.DefaultQueueDepth, 1, IndexingEngineApi.MaxQueueDepth);
        var states = executors.Select(e => new ExecutorState(e, Math.Clamp(
            plan?.MaxConcurrentBatches is { } perExecutor && perExecutor.TryGetValue(e.Id, out var n) ? n : e.Capacity.MaxConcurrentBatches,
            1, IndexingEngineApi.MaxConcurrentBatchesPerExecutor))).ToList();

        meter.SetTotal(toEmbed);
        meter.Start();
        context.OnPhase?.Invoke(IndexPhases.Embedding);
        context.OnProgress?.Invoke(0, (int)Math.Min(int.MaxValue, toEmbed));
        logger.LogInformation("Embedding {Project}: {Pending} pending texts, batches of {Batch}, prefetch {Depth}, {Executors} ({Scheduler})", projectId,
            toEmbed, batchSize, queueDepth, string.Join(", ", states.Select(s => $"{s.Executor.Id}: {s.Max} in flight on {s.Executor.Capacity.DeviceKind}")),
            choice.Id);

        var run = new StageRun(this, projectId, provider, options, signal, context, states, choice, batchSize, queueDepth, excluded, toEmbed);
        var outcome = await run.ExecuteAsync(cancellationToken);
        var result = outcome with
        {
            KeywordOnly = keywordOnly,
            SchedulerFallback = choice.FallbackReason,
            SchedulerPluginId = choice.FallbackReason is null ? null : choice.PluginId,
            Device = DescribeDevices(states),
            DeviceKind = states.Where(s => Interlocked.Read(ref s.Completed) > 0).Select(s => s.Executor.Capacity.DeviceKind).FirstOrDefault(),
            Sessions = states.Count == 0 ? 0 : states.Max(s => s.Max),
            SessionsAutomatic = options.Sessions.SessionsPerDevice is null,
            Seconds = meter.Elapsed.TotalSeconds,
        };
        if (result.Paused)
        {
            meter.SetNote(result.Message);
            meter.Finish(IndexStageStates.Paused);
            context.VectorIndex.Finish(IndexStageStates.Skipped);
            return result;
        }
        if (result.Degraded)
        {
            meter.Finish(IndexStageStates.Failed);
            context.VectorIndex.Finish(IndexStageStates.Skipped);
            return result;
        }
        meter.Finish();

        // The approximate vector index (PostgreSQL) is built after the load; searches stay exact until it is valid.
        if (writer is IVectorIndexMaintenance maintenance && (run.Dimensions > 0 ? run.Dimensions : provider.Dimensions) is var dimensions and > 0)
        {
            var vectorMeter = context.VectorIndex;
            // One index build without intermediate progress: no total while it works (a calm bar without rate or time left, never "0 / 1").
            vectorMeter.SetStep(IndexStageSteps.BuildingIndex);
            vectorMeter.Start();
            context.OnPhase?.Invoke(IndexPhases.BuildingVectorIndex);
            try
            {
                var status = await maintenance.CompleteVectorBulkLoadAsync(projectId, provider.ModelKey, dimensions, options.VectorIndex, cancellationToken);
                vectorMeter.SetDone(1);
                vectorMeter.SetTotal(1);
                vectorMeter.Finish(status.State == VectorIndexStates.Ready ? IndexStageStates.Done : IndexStageStates.Skipped);
                result = result with { VectorIndex = status };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                vectorMeter.Finish(IndexStageStates.Stopped);
                throw;
            }
            catch (Exception ex)
            {
                // Exact search keeps working; the next run tries again.
                logger.LogWarning(ex, "Building the vector index of {Project} failed", projectId);
                vectorMeter.Finish(IndexStageStates.Failed);
                result = result with
                {
                    Message = Join(result.Message, $"The approximate vector index could not be built ({ex.Message}); searches stay exact until the next run builds it."),
                };
            }
        }
        else
        {
            context.VectorIndex.Finish(IndexStageStates.Skipped);
        }
        if (keywordOnly > 0)
        {
            result = result with
            {
                Message = Join(result.Message, $"{keywordOnly} texts in test and generated folders are keyword-only (embedding scope for huge projects); they stay " +
                                               "indexed and keyword-searchable."),
            };
        }
        return result;
    }

    private static string Join(string? first, string second) => string.IsNullOrEmpty(first) ? second : first + " " + second;

    private IReadOnlyList<IEmbeddingExecutor> CreateExecutors(IEmbeddingProvider provider, EmbeddingSessionPoolOptions sessions)
    {
        foreach (var factory in (executorFactories ?? []).OrderByDescending(f => f.Priority))
        {
            try
            {
                if (factory.TryCreate(provider, sessions) is { Count: > 0 } created) return created;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Embedding executor factory {Factory} failed; trying the next one", factory.GetType().Name);
            }
        }
        return DefaultFactory.TryCreate(provider, sessions)!;
    }

    private static string? DescribeDevices(IReadOnlyList<ExecutorState> states)
    {
        var used = states.Where(s => Interlocked.Read(ref s.Completed) > 0).ToList();
        if (used.Count == 0) return null;
        return string.Join("; ", used.Select(s => s.Executor.Capacity is var c && c.DeviceName is { } name ? $"{c.DeviceKind}: {name}" : c.DeviceKind));
    }

    private static IndexingResourceSnapshot Snapshot(IReadOnlyList<ExecutorState> states) => new(Environment.ProcessorCount, IndexingCpuBudget.MaxThreads,
        IndexingCpuBudget.Percent, ProviderEmbeddingExecutorFactory.AvailableMemoryBytes(), states.Select(s => s.Info()).ToList());

    /// <summary>
    /// Embeds one batch with the tokens sent to the model: the count of the built-in providers (<see cref="ITokenCountingEmbeddingProvider"/>:
    /// the local tokenizer's ids, or the server's usage field, else an estimate), for other providers (plugins)
    /// <see cref="EmbeddingText.EstimateTokens"/> of the texts.
    /// </summary>
    internal static Task<EmbeddingCallResult> EmbedBatchAsync(IEmbeddingProvider provider, IReadOnlyList<string> texts, CancellationToken cancellationToken) =>
        EmbeddingTokenCount.EmbedAsync(provider, texts, EmbeddingPurpose.Passage, cancellationToken);

    /// <summary>An executor with its slots and measured throughput.</summary>
    private sealed class ExecutorState(IEmbeddingExecutor executor, int max)
    {
        private readonly Lock gate = new();
        private double? rate;
        private int inFlight;
        public long Completed;
        public IEmbeddingExecutor Executor { get; } = executor;
        public int Max { get; } = Math.Max(1, max);
        public int InFlight => Volatile.Read(ref inFlight);
        private readonly ConcurrentQueue<int> freeSlots = new(Enumerable.Range(1, Math.Max(1, max)));
        public bool HasSlot => InFlight < Max;

        /// <summary>Takes a session slot (its number names the worker's progress bar).</summary>
        public int Take()
        {
            Interlocked.Increment(ref inFlight);
            return freeSlots.TryDequeue(out var slot) ? slot : InFlight;
        }

        public void Return(int slot)
        {
            freeSlots.Enqueue(slot);
            Interlocked.Decrement(ref inFlight);
        }

        /// <summary>The progress meter of one session of this executor.</summary>
        public WorkerMeter Meter(StageMeter stage, int slot)
        {
            var capacity = Executor.Capacity;
            var device = capacity.DeviceName is { } name ? $"{capacity.DeviceKind}: {name}" : capacity.DeviceKind;
            return stage.Worker($"{Executor.Id}#{slot}", $"{Executor.Id} · session {slot}", device);
        }

        public double? Rate { get { lock (gate) return rate; } }

        /// <summary>Exponentially weighted texts per second the executor sustains (one call's rate times its slots).</summary>
        public void Record(int texts, TimeSpan elapsed)
        {
            Interlocked.Add(ref Completed, texts);
            if (elapsed.TotalSeconds <= 0) return;
            var sample = texts / elapsed.TotalSeconds * Max;
            lock (gate) rate = rate is { } r ? 0.7 * r + 0.3 * sample : sample;
        }

        public EmbeddingExecutorInfo Info()
        {
            var capacity = Executor.Capacity;
            return new EmbeddingExecutorInfo(Executor.Id, capacity.DeviceKind, capacity.DeviceName, Max, InFlight, Rate, capacity.FreeDeviceMemoryBytes);
        }
    }

    private sealed record WorkBatch(IReadOnlyList<EmbeddingWorkPageItem> Items, long Characters);

    private sealed record BatchResult(WorkBatch Batch, EmbeddingCallResult Call);

    /// <summary>One execution of the stage: the fetcher, dispatcher and writer tasks and their shared state.</summary>
    private sealed class StageRun(EmbeddingIndexer owner, string projectId, IEmbeddingProvider provider, EmbeddingStageOptions options,
        EmbeddingWorkSignal signal, EmbeddingStageContext context, IReadOnlyList<ExecutorState> executors, EmbeddingSchedulerChoice choice,
        int batchSize, int queueDepth, IReadOnlyCollection<string>? excluded, long initialTotal)
    {
        private readonly IKnowledgeIndexWriter writer = owner.Writer;
        private readonly ILogger logger = owner.Logger;
        private readonly ConcurrentDictionary<string, byte> inFlight = new(StringComparer.Ordinal);
        private readonly Channel<WorkBatch> batches = Channel.CreateBounded<WorkBatch>(new BoundedChannelOptions(queueDepth)
        {
            SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait,
        });
        private readonly Channel<BatchResult> results = Channel.CreateBounded<BatchResult>(new BoundedChannelOptions(Math.Max(2, executors.Sum(e => e.Max) * 2))
        {
            SingleReader = true, FullMode = BoundedChannelFullMode.Wait,
        });
        private readonly SemaphoreSlim slots = new(executors.Sum(e => e.Max));
        private readonly CancellationTokenSource failed = new();
        /// <summary>Stops handing out work when the provider paused embedding (the vectors computed so far are still stored).</summary>
        private readonly CancellationTokenSource paused = new();
        private string? pausedReason;
        private TaskCompletionSource stored = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Exception? failure;
        private long done;
        private long queuedTexts;
        private long tokens;
        private int dimensions;
        private bool bulkLoadStarted;

        public int Dimensions => Volatile.Read(ref dimensions);

        public async Task<EmbeddingRunResult> ExecuteAsync(CancellationToken cancellationToken)
        {
            using var work = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, failed.Token, paused.Token);
            using var fetching = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
            var fetch = Task.Run(() => FetchAsync(work.Token), CancellationToken.None);
            var dispatch = Task.Run(() => DispatchAsync(work.Token), CancellationToken.None);
            // The writer stores every computed vector even after a cancellation (a pause keeps the in-flight work); only a failure stops it.
            var store = Task.Run(() => StoreAsync(failed.Token), CancellationToken.None);
            // The total follows the database while the fetcher still finds work (it stops recounting once everything is fetched).
            var recount = Task.Run(() => RecountLoopAsync(fetching.Token), CancellationToken.None);
            await Observe(fetch);
            await fetching.CancelAsync();
            await Task.WhenAll(Observe(dispatch), Observe(store), ObserveQuietly(recount));
            if (failure is not null)
            {
                var remaining = await writer.CountPendingEmbeddingsAsync(provider.ModelKey, [projectId], CancellationToken.None);
                var message = failure is InvalidDataException ? failure.Message : $"Embedding failed: {failure.Message}";
                return new EmbeddingRunResult((int)Math.Min(int.MaxValue, done), remaining, message, true, tokens);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (Volatile.Read(ref pausedReason) is { } reason)
            {
                var waiting = await writer.CountPendingEmbeddingsAsync(provider.ModelKey, [projectId], CancellationToken.None);
                return new EmbeddingRunResult((int)Math.Min(int.MaxValue, done), waiting, reason, false, tokens) { Paused = true };
            }
            // Everything that needed a vector has one: the total is what was stored.
            context.Embed.SetTotal(Interlocked.Read(ref done));
            return new EmbeddingRunResult((int)Math.Min(int.MaxValue, done), 0, null, false, tokens);
        }

        private async Task Observe(Task task)
        {
            try { await task; }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Fail(ex); }
        }

        /// <summary>A failing recount only costs the total's accuracy, never the stage.</summary>
        private async Task ObserveQuietly(Task task)
        {
            try { await task; }
            catch (OperationCanceledException) { }
            catch (Exception ex) { logger.LogDebug(ex, "Recounting the pending embeddings of {Project} failed", projectId); }
        }

        // ------------------------------------------------------------------ total

        /// <summary>
        /// Recounts the texts that need a vector at a low, measured cost until the fetcher has found all work. The completion of the file
        /// stage wakes the loop at once: no more chunks come, so that count is the final total (up to vectors stored while it ran, which the
        /// next recount adds), and a slow count (a large project, a loaded machine) whose cost stretched the pause does not leave the total
        /// behind for that long.
        /// </summary>
        private async Task RecountLoopAsync(CancellationToken token)
        {
            var pause = options.RecountInterval;
            var completionCounted = signal.IsCompleted;
            while (!token.IsCancellationRequested)
            {
                if (completionCounted) await Task.Delay(pause, token);
                else
                {
                    using var wake = CancellationTokenSource.CreateLinkedTokenSource(token);
                    var delay = Task.Delay(pause, wake.Token);
                    if (await Task.WhenAny(delay, signal.Completion) != delay) await wake.CancelAsync();
                    token.ThrowIfCancellationRequested();
                    completionCounted = signal.IsCompleted;
                }
                var started = Stopwatch.GetTimestamp();
                try
                {
                    await RecountAsync(token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogDebug(ex, "Recounting the pending embeddings of {Project} failed; retrying later", projectId);
                }
                var took = Stopwatch.GetElapsedTime(started);
                pause = TimeSpan.FromTicks(Math.Max(options.RecountInterval.Ticks, took.Ticks * EmbeddingStageOptions.RecountCostFactor));
            }
        }

        /// <summary>
        /// The stage's total from the database: the vectors stored so far in this run plus the distinct texts still without a vector (in flight
        /// or not fetched yet), minus those the embedding scope leaves keyword-only. Never below what was stored and fetched already.
        /// </summary>
        private async Task RecountAsync(CancellationToken token)
        {
            // Vectors stored while the count runs are in neither number when the count is taken before they commit: read what was stored
            // before counting (never counting a text twice), and keep at least what is stored and fetched after it.
            var storedBefore = Interlocked.Read(ref done);
            var pending = await writer.CountPendingEmbeddingsAsync(provider.ModelKey, [projectId], token);
            var keywordOnly = excluded is null ? 0 : await writer.CountExcludedPendingEmbeddingsAsync(provider.ModelKey, [projectId], excluded, token);
            var stored = Interlocked.Read(ref done);
            var total = Math.Max(storedBefore + Math.Max(0, pending - keywordOnly), stored + inFlight.Count);
            context.Embed.SetTotal(total);
            context.OnProgress?.Invoke((int)Math.Min(int.MaxValue, stored), (int)Math.Min(int.MaxValue, total));
        }

        private void ReportQueue() =>
            context.Embed.SetQueue(batches.Reader.Count, Math.Max(0, Interlocked.Read(ref queuedTexts)), QueueDevice);

        /// <summary>The device kind the prepared batches wait for: the executors' common kind (null when they differ).</summary>
        private string? QueueDevice => executors.Select(e => e.Executor.Capacity.DeviceKind).Distinct(StringComparer.Ordinal).ToList() is [var only] ? only : null;

        private void Fail(Exception ex)
        {
            if (Interlocked.CompareExchange(ref failure, ex, null) is null)
            {
                logger.LogWarning(ex, "Embedding failed for project {Project}", projectId);
                failed.Cancel();
            }
        }

        // ------------------------------------------------------------------ fetcher

        private async Task FetchAsync(CancellationToken token)
        {
            try
            {
                var fetchSize = Math.Clamp(batchSize * 4, 64, 4096);
                // A pass that starts after the file stage has finished sees every chunk; a pass that started before may have missed a chunk
                // committed with a lower id than the cursor (impossible with the single writer, but cheap to rule out): it is verified then.
                var completePass = signal.IsCompleted;
                var recounted = signal.IsCompleted;
                // Start at the first pending chunk (found through the hash index), not at id 0: chunks embedded before are never walked.
                var start = await writer.GetPendingEmbeddingsStartAsync(new EmbeddingWorkQuery(provider.ModelKey, [projectId], 0, 1, excluded), token);
                if (start.FirstPendingChunkId is null && signal.IsCompleted) return;
                long cursor = start.FirstPendingChunkId is { } first ? Math.Max(0, first - 1) : start.MaxChunkId;
                while (!token.IsCancellationRequested)
                {
                    var page = await writer.GetPendingEmbeddingsPageAsync(new EmbeddingWorkQuery(provider.ModelKey, [projectId], cursor, fetchSize, excluded), token);
                    var fresh = page.Items.Where(i => inFlight.TryAdd(i.TextHash, 0)).ToList();
                    var advanced = page.NextAfterChunkId != cursor;
                    cursor = page.NextAfterChunkId;
                    if (fresh.Count > 0)
                    {
                        context.Embed.Resume();
                        var known = context.Embed.Total ?? 0;
                        var queued = Interlocked.Read(ref done) + inFlight.Count;
                        if (queued > known) context.Embed.SetTotal(queued);
                        // Length-sorted batches: texts of similar length share a batch (less padding on GPUs, even work per CPU worker).
                        foreach (var batch in fresh.OrderByDescending(i => i.Text.Length).ThenBy(i => i.ChunkId).Chunk(batchSize))
                        {
                            // Counted before it is queued: the dispatcher may take it before this line returns.
                            Interlocked.Add(ref queuedTexts, batch.Length);
                            await batches.Writer.WriteAsync(new WorkBatch(batch, batch.Sum(i => (long)i.Text.Length)), token);
                            ReportQueue();
                        }
                        continue;
                    }
                    if (!page.Exhausted)
                    {
                        // Everything on this page is in flight (stores without a keyset cursor return the same page): wait for stored vectors.
                        if (!advanced) await WaitStoredAsync(TimeSpan.FromSeconds(1), token);
                        continue;
                    }
                    if (signal.IsCompleted)
                    {
                        if (!recounted)
                        {
                            recounted = true;
                            await RecountAsync(token);
                        }
                        if (completePass) break;
                        // Verification: once the vectors in flight are stored, the hash index says whether any chunk is still pending.
                        completePass = true;
                        while (!inFlight.IsEmpty && !token.IsCancellationRequested) await WaitStoredAsync(TimeSpan.FromSeconds(1), token);
                        var again = await writer.GetPendingEmbeddingsStartAsync(new EmbeddingWorkQuery(provider.ModelKey, [projectId], 0, 1, excluded), token);
                        if (again.FirstPendingChunkId is not { } missed) break;
                        cursor = Math.Max(0, missed - 1);
                        continue;
                    }
                    // The file stage still stores chunks: wait for the next ones (the recount keeps the total current meanwhile).
                    context.Embed.Wait();
                    await signal.WaitAsync(IdlePoll, token);
                }
            }
            finally
            {
                batches.Writer.TryComplete();
            }
        }

        private async Task WaitStoredAsync(TimeSpan timeout, CancellationToken token)
        {
            var next = Volatile.Read(ref stored).Task;
            await Task.WhenAny(next, Task.Delay(timeout, token));
            token.ThrowIfCancellationRequested();
        }

        // ------------------------------------------------------------------ dispatcher

        private async Task DispatchAsync(CancellationToken token)
        {
            var running = new List<Task>();
            try
            {
                await foreach (var batch in batches.Reader.ReadAllAsync(token))
                {
                    Interlocked.Add(ref queuedTexts, -batch.Items.Count);
                    ReportQueue();
                    await slots.WaitAsync(token);
                    var executor = Choose(batch);
                    var slot = executor.Take();
                    running.Add(RunBatchAsync(batch, executor, slot, token));
                    running.RemoveAll(t => t.IsCompleted);
                }
            }
            finally
            {
                await Task.WhenAll(running);
                // Batches fetched but never dispatched (cancellation) are no longer in flight.
                while (batches.Reader.TryRead(out var left))
                {
                    Interlocked.Add(ref queuedTexts, -left.Items.Count);
                    Release(left);
                }
                ReportQueue();
                results.Writer.TryComplete();
            }
        }

        private ExecutorState Choose(WorkBatch batch)
        {
            var free = executors.Where(e => e.HasSlot).ToList();
            if (free.Count == 0) free = executors.ToList(); // the slot semaphore guarantees a free slot; defensive
            if (choice.Plugin is { } scheduler && free.Count > 1)
            {
                var id = PluginCall.Invoke<string>(() => scheduler.Route(new EmbeddingBatchRoutingRequest(batch.Items.Count, batch.Characters,
                    free.Select(f => f.Info()).ToList())), logger, "Route");
                if (id is not null && free.FirstOrDefault(f => f.Executor.Id == id) is { } routed) return routed;
            }
            return free.OrderBy(e => (double)e.InFlight / e.Max).ThenByDescending(e => e.Rate ?? 0).ThenBy(e => e.Executor.Id, StringComparer.Ordinal).First();
        }

        private async Task RunBatchAsync(WorkBatch batch, ExecutorState executor, int slot, CancellationToken token)
        {
            await Task.Yield();
            var texts = batch.Items.Select(i => i.Text).ToList();
            var meter = executor.Meter(context.Embed, slot);
            meter.Begin($"{texts.Count} texts");
            var embedded = 0;
            try
            {
                var started = Stopwatch.GetTimestamp();
                EmbeddingCallResult call;
                try
                {
                    call = await executor.Executor.EmbedPassagesAsync(texts, token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException && ex is not InvalidDataException && ex is not EmbeddingPausedException
                                           && !token.IsCancellationRequested)
                {
                    // One retry for transient failures (a server that dropped the connection, a busy device); storing is idempotent.
                    logger.LogWarning(ex, "Embedding a batch of {Count} texts on {Executor} failed; retrying once", texts.Count, executor.Executor.Id);
                    await Task.Delay(options.RetryDelay, token);
                    call = await executor.Executor.EmbedPassagesAsync(texts, token);
                }
                if (call.Vectors.Count != texts.Count) throw new InvalidDataException("Embedding provider returned an unexpected number of vectors.");
                executor.Record(texts.Count, Stopwatch.GetElapsedTime(started));
                embedded = texts.Count;
                await results.Writer.WriteAsync(new BatchResult(batch, call), failed.Token);
            }
            catch (OperationCanceledException)
            {
                Release(batch);
            }
            catch (EmbeddingPausedException ex)
            {
                // Not a failure: the provider waits for its device; stop handing out work and keep what was computed.
                Release(batch);
                if (Interlocked.CompareExchange(ref pausedReason, ex.Message, null) is null)
                {
                    logger.LogInformation("Embedding of {Project} paused by the provider: {Reason}", projectId, ex.Message);
                    paused.Cancel();
                }
            }
            catch (Exception ex)
            {
                Release(batch);
                Fail(ex);
            }
            finally
            {
                meter.End(embedded);
                executor.Return(slot);
                slots.Release();
            }
        }

        private void Release(WorkBatch batch)
        {
            foreach (var item in batch.Items) inFlight.TryRemove(item.TextHash, out _);
        }

        // ------------------------------------------------------------------ writer

        private async Task StoreAsync(CancellationToken token)
        {
            var pairs = new List<(string TextHash, float[] Vector)>();
            long pendingTokens = 0;
            await foreach (var result in results.Reader.ReadAllAsync(token))
            {
                for (var i = 0; i < result.Batch.Items.Count; i++) pairs.Add((result.Batch.Items[i].TextHash, result.Call.Vectors[i]));
                pendingTokens += result.Call.Tokens;
                // Batched transactions: write when enough vectors are collected or nothing else is waiting right now.
                if (pairs.Count < options.VectorWriteBatch && results.Reader.Count > 0) continue;
                await FlushAsync(pairs, pendingTokens, token);
                pendingTokens = 0;
            }
            if (pairs.Count > 0) await FlushAsync(pairs, pendingTokens, token);
        }

        private async Task FlushAsync(List<(string TextHash, float[] Vector)> pairs, long batchTokens, CancellationToken token)
        {
            if (pairs.Count == 0) return;
            if (!bulkLoadStarted)
            {
                bulkLoadStarted = true;
                Volatile.Write(ref dimensions, pairs[0].Vector.Length);
                if (writer is IVectorIndexMaintenance maintenance)
                {
                    try
                    {
                        await maintenance.BeginVectorBulkLoadAsync(projectId, provider.ModelKey, pairs[0].Vector.Length,
                            Math.Max(initialTotal, context.Embed.Total ?? 0), options.VectorIndex, token);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogWarning(ex, "Could not prepare the vector index of {Project} for a bulk load; it is maintained per insert", projectId);
                    }
                }
            }
            await writer.StoreEmbeddingsAsync(projectId, provider.ModelKey, provider.Dimensions, pairs.ToList(), token);
            var total = Interlocked.Add(ref done, pairs.Count);
            Interlocked.Add(ref tokens, batchTokens);
            context.Embed.Add(pairs.Count);
            foreach (var (hash, _) in pairs) inFlight.TryRemove(hash, out _);
            pairs.Clear();
            Interlocked.Exchange(ref stored, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
            var known = context.Embed.Total ?? total;
            if (total > known) context.Embed.SetTotal(total);
            context.OnProgress?.Invoke((int)Math.Min(int.MaxValue, total), (int)Math.Min(int.MaxValue, Math.Max(known, total)));
        }
    }
}
