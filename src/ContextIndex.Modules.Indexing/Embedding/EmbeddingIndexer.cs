// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading.Channels;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing.Coordination;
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
    /// <summary>The devices of the stage's device pool with what each did (null: no device pool).</summary>
    public IReadOnlyList<EmbeddingPoolDeviceOutcome>? PoolDevices { get; init; }
    /// <summary>The scheduler's note on the device pool (null: none).</summary>
    public string? PoolNote { get; init; }
    /// <summary>Batches a faster executor computed again at the end of the stage (work stealing; the first result was stored).</summary>
    public int Steals { get; init; }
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
    /// <summary>
    /// How long a stage that starts while the file stage still lists its files waits for the list before it plans a device pool (only with a
    /// device pool scheduler): the pool's size decision needs the texts the run will store (<see cref="EmbeddingDevicePoolRequest.PlannedTexts"/>),
    /// not the few stored when the stage starts. Listing is the first step of the file stage; after the wait the stage plans with what it knows.
    /// </summary>
    public TimeSpan PoolPlanWait { get; init; } = TimeSpan.FromSeconds(30);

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
        planned.TrySetResult();
        completed.TrySetResult();
        Volatile.Read(ref pulse).TrySetResult();
    }

    private readonly TaskCompletionSource planned = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long plannedChunks;

    /// <summary>
    /// The chunks the file stage expects to store in this run (an estimate from the sizes of the files it has still to read; see
    /// <see cref="EstimateChunks"/>), complete once <see cref="PlanCompletion"/> has finished.
    /// </summary>
    public long PlannedChunks => Interlocked.Read(ref plannedChunks);

    /// <summary>Finishes when every folder is listed (<see cref="PlanComplete"/>) or the file stage completed.</summary>
    public Task PlanCompletion => planned.Task;

    /// <summary>The file stage listed files it will read; <paramref name="chunks"/> is their estimated chunk count.</summary>
    public void AddPlanned(long chunks)
    {
        if (chunks > 0) Interlocked.Add(ref plannedChunks, chunks);
    }

    /// <summary>Every folder of the run is listed: <see cref="PlannedChunks"/> is complete.</summary>
    public void PlanComplete() => planned.TrySetResult();

    /// <summary>
    /// The chunks a file of this size is expected to give: its size over the chunk target (characters; at least one chunk per file). An
    /// estimate for planning only (binary, generated or empty files give fewer, dense code more); never used as a progress total.
    /// </summary>
    public static long EstimateChunks(long sizeBytes, int chunkTargetCharacters) =>
        sizeBytes <= 0 ? 0 : Math.Max(1, (sizeBytes + Math.Max(1, chunkTargetCharacters) - 1) / Math.Max(1, chunkTargetCharacters));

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
public sealed partial class EmbeddingIndexer(IKnowledgeIndexWriter writer, IEmbeddingService embeddingService, ILogger<EmbeddingIndexer> logger,
    IEnumerable<IEmbeddingExecutorFactory>? executorFactories = null, IIndexingEngineSource? engine = null, IEmbeddingDevicePoolSettings? poolSettings = null,
    IndexingOptions? indexingOptions = null)
{
    /// <summary>The dispatcher of ContextIndex Engine; false: the previous one (<see cref="IndexingOptions.EngineDispatcher"/>).</summary>
    private bool UsesEngineDispatcher => indexingOptions?.EngineDispatcher ?? true;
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
        var poolSource = PoolSource(provider, choice);
        // A pool kept from an earlier stage is freed once the configured scheduler no longer plans pools.
        if (poolSource is null && provider is IEmbeddingDevicePoolSource unused) ReleasePools(unused);
        // The device the provider's own sessions run on: the stage starts there at once and the pool's devices join when they are open.
        var ownDevice = poolSource is null ? null : OwnPoolDevice(poolSource.Value.Source);

        // A device pool scheduler decides by the stage's size: a stage that waits for its pool before embedding waits (bounded) until the
        // files are listed, so the plan sees the texts the run will store, not the few (often none) stored so far.
        if (poolSource is not null && ownDevice is null && !signal.IsCompleted) await WaitForPlanAsync(signal, options.PoolPlanWait, cancellationToken);
        var pending = await writer.CountPendingEmbeddingsAsync(provider.ModelKey, projects, cancellationToken);
        var keywordOnly = excluded is null ? 0 : await writer.CountExcludedPendingEmbeddingsAsync(provider.ModelKey, projects, excluded, cancellationToken);
        var toEmbed = Math.Max(0, pending - keywordOnly);
        var defaultBatch = Math.Clamp(executors[0].Capacity.PreferredBatchSize ?? provider.PreferredBatchSize, 1, IndexingEngineApi.MaxBatchSize);
        OpenedPool? pool = null;
        Task<OpenedPool?>? joining = null;
        // Cancelled when the stage ends: a pool still being planned or opened is no longer needed.
        var stageEnded = new CancellationTokenSource();
        if (poolSource is { } pooled && ownDevice is null)
        {
            // A device pool (the configured scheduler runs the stage on several devices at once): its executors replace the provider's.
            var planned = PlannedTexts(signal, toEmbed);
            pool = planned > 0 ? await OpenPoolAsync(provider, projectId, pooled.Scheduler, pooled.Source, toEmbed, planned, defaultBatch, cancellationToken) : null;
            if (pool is not null)
            {
                Announce(projectId, pooled.Scheduler, pool);
                executors = pool.Executors;
                if (pool.BatchSize is { } poolBatch) defaultBatch = Math.Clamp(poolBatch, 1, IndexingEngineApi.MaxBatchSize);
            }
        }
        else if (poolSource is { } background)
        {
            // Planned and opened in the background (the plan waits for the file list, each device loads its sessions) while the provider's own
            // executors embed; nothing waits for the slowest device before the first batch.
            var batchForPlan = defaultBatch;
            joining = Task.Run(() => PlanPoolInBackgroundAsync(provider, projectId, background.Scheduler, background.Source, signal, options, projects, excluded,
                batchForPlan, cancellationToken, stageEnded.Token), CancellationToken.None);
        }
        var plan = PlanStage(choice, projectId, provider, toEmbed, defaultBatch, executors);
        var batchSize = Math.Clamp(options.BatchSize ?? plan?.BatchSize ?? defaultBatch, 1, IndexingEngineApi.MaxBatchSize);
        var queueDepth = Math.Clamp(options.QueueDepth ?? plan?.QueueDepth ?? EmbeddingStageOptions.DefaultQueueDepth, 1, IndexingEngineApi.MaxQueueDepth);
        // The provider's own executors of a stage whose pool joins later: measured as the own device (merged with the pool's executor there).
        var ownMeter = ownDevice is null ? null
            : new DeviceMeter(ownDevice, executors[0].Capacity.DeviceName ?? ownDevice, PoolKindOf(executors[0].Capacity.DeviceKind), executors.Sum(e => e.Capacity.Sessions));
        IReadOnlyList<ExecutorState> states = CreateStates(executors, plan, batchSize, pool is null ? null : meter, ownMeter, ownDevice);
        if (pool is not null) ShowRefused(meter, pool);

        meter.SetTotal(toEmbed);
        meter.Start();
        context.OnPhase?.Invoke(IndexPhases.Embedding);
        context.OnProgress?.Invoke(0, (int)Math.Min(int.MaxValue, toEmbed));
        LogExecutors(projectId, toEmbed, batchSize, queueDepth, states, choice);

        var run = new StageRun(this, projectId, provider, options, signal, context, states, choice, batchSize, queueDepth, excluded, toEmbed, plan?.StealTail == true,
            joining is not null);
        if (joining is not null) _ = JoinPoolAsync(run, joining, projectId, provider, options, choice, poolSource!.Value.Scheduler, meter);
        EmbeddingRunResult outcome;
        // The stage ended before its pool was planned and opened (the background plan): its device set is not known.
        var undecided = false;
        try
        {
            outcome = await run.ExecuteAsync(cancellationToken);
        }
        finally
        {
            undecided = joining is { IsCompleted: false };
            // A pool that is still being planned or opened is no longer needed (one that opens anyway is freed by the join).
            run.Close();
            stageEnded.Cancel();
        }
        // The documents whose chunks all have a tokenizer count now (also those rewritten with unchanged chunks).
        await writer.UpdateDocumentTokenCountsAsync(projectId, provider.ModelKey, cancellationToken);
        pool ??= run.JoinedPool;
        states = run.States;
        var poolDevices = pool is null ? null : PoolOutcomes(states, pool);
        // The pool's sessions are freed (or kept by the provider for the next stage) before the vector index is built.
        pool?.Dispose();
        if (pool is not null && poolDevices is { Count: > 0 })
        {
            try { poolSettings?.Record(pool.Model, poolDevices); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Recording the device pool's outcome failed"); }
        }
        // One reading of the stage's clock: the recorded rate of the device set and the reported stage time are the same stage.
        var seconds = meter.Elapsed.TotalSeconds;
        if (poolSource is not null && !outcome.Paused && !outcome.Degraded
            && StageSet(pool, ownDevice, undecided || joining is { IsCompletedSuccessfully: true, Result: not null }) is { } set)
        {
            // The whole stage's throughput of its device set, kept across restarts: the scheduler compares the sets with it (P-26).
            var stage = new EmbeddingDeviceSetStage(set.Devices, set.Single, outcome.Embedded, seconds);
            if (stage.Counts)
            {
                logger.LogInformation("Embedding stage of {Project} on {Set}: {Texts} texts in {Seconds:0.0} s ({Rate:0} texts/s)", projectId, stage.SetKey,
                    stage.Texts, stage.Seconds, stage.TextsPerSecond);
                try { poolSettings?.RecordSetRate(provider.ModelKey, stage); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Recording the device set's throughput failed"); }
            }
        }
        var result = outcome with
        {
            PoolDevices = poolDevices,
            PoolNote = pool?.Note,
            Steals = run.Steals,
            KeywordOnly = keywordOnly,
            SchedulerFallback = choice.FallbackReason,
            SchedulerPluginId = choice.FallbackReason is null ? null : choice.PluginId,
            Device = DescribeDevices(states),
            DeviceKind = states.Where(s => Interlocked.Read(ref s.Completed) > 0).Select(s => s.Executor.Capacity.DeviceKind).FirstOrDefault(),
            Sessions = states.Count == 0 ? 0 : states.Max(s => s.Max),
            SessionsAutomatic = options.Sessions.SessionsPerDevice is null,
            Seconds = seconds,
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

    /// <summary>
    /// The device set a stage of a pool scheduler ran on, for its throughput: the pool's devices when a pool joined (the stretch on the
    /// provider's own sessions before it is part of the pool's stage), the provider's own placement when no pool was planned or opened. Null
    /// when the stage ended before its pool was decided or opened, or a pool opened too late to join: neither set ran the stage.
    /// </summary>
    internal static (IReadOnlyList<string> Devices, bool Single)? StageSet(IReadOnlyList<string>? poolDevices, string? ownDevice, bool poolMissed) =>
        poolDevices is { Count: > 0 } devices ? ([.. devices.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)], false)
        : poolMissed ? null
        : (ownDevice is null ? [] : [ownDevice], true);

    private static (IReadOnlyList<string> Devices, bool Single)? StageSet(OpenedPool? pool, string? ownDevice, bool poolMissed) =>
        StageSet(pool?.Executors.Select(e => (e as IEmbeddingDeviceExecutor)?.DeviceId ?? e.Id).ToList(), ownDevice, poolMissed);

    /// <summary>Waits until the file stage has listed every folder (or completed), at most <paramref name="wait"/>.</summary>
    internal static async Task WaitForPlanAsync(EmbeddingWorkSignal signal, TimeSpan wait, CancellationToken cancellationToken)
    {
        if (signal.PlanCompletion.IsCompleted || wait <= TimeSpan.Zero) return;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await Task.WhenAny(signal.PlanCompletion, Task.Delay(wait, stop.Token)).ConfigureAwait(false);
        await stop.CancelAsync();
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// The texts the stage expects to embed: the pending texts, plus (while the file stage still stores chunks) the chunks it planned and has
    /// not stored yet. Once the file stage completed, the pending texts are the whole work.
    /// </summary>
    internal static long PlannedTexts(EmbeddingWorkSignal signal, long pending) =>
        signal.IsCompleted ? pending : pending + Math.Max(0, signal.PlannedChunks - signal.ChunksWritten);

    /// <summary>
    /// Opens the device pool of a stage when the configured scheduler plans one (<see cref="IEmbeddingDevicePoolScheduler"/>, contract 2) and the
    /// provider can open one (<see cref="IEmbeddingDevicePoolSource"/>). Null keeps the provider's single placement: no pool scheduler, no pool
    /// support, a plan without valid devices, a failing or slow plugin, or no device that passed the consistency check.
    /// </summary>
    private async Task<OpenedPool?> OpenPoolAsync(IEmbeddingProvider provider, string projectId, IEmbeddingDevicePoolScheduler scheduler, IEmbeddingDevicePoolSource source,
        long toEmbed, long planned, int defaultBatch, CancellationToken cancellationToken)
    {
        EmbeddingPoolCandidates candidates;
        try
        {
            candidates = await source.ListPoolDevicesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The devices for an embedding device pool of {Project} could not be listed; the model's own placement is used", projectId);
            return null;
        }
        var preferences = EmbeddingDevicePoolPreferences.AllDevices;
        try { if (poolSettings is not null) preferences = await poolSettings.GetAsync(cancellationToken); }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException) { logger.LogWarning(ex, "Reading the device pool selection failed; all suitable devices are offered"); }
        var devices = candidates.Devices.Select(d => preferences.MeasuredOf(candidates.Model, d.Id) is { } measured ? d with { MeasuredTextsPerSecond = measured } : d).ToList();
        var selected = preferences.SelectedDevices is { Count: > 0 } chosen ? chosen.ToList() : null;
        var request = new EmbeddingDevicePoolRequest(projectId, provider.ModelKey, candidates.Model, toEmbed, devices)
        {
            Precision = candidates.Precision, SelectedDeviceIds = selected, ConsistencyThreshold = candidates.ConsistencyThreshold,
            LogicalProcessors = Environment.ProcessorCount, CpuBudgetThreads = IndexingCpuBudget.MaxThreads, DefaultBatchSize = defaultBatch,
            PlannedTexts = planned, MeasuredSetRates = preferences.SetRatesOf(provider.ModelKey),
        };
        logger.LogInformation("Planning the embedding device pool of {Project}: {Pending} pending texts, {Planned} planned", projectId, toEmbed, planned);
        var plan = PluginCall.InvokePlan(() => scheduler.PlanDevices(request), logger, "PlanDevices");
        if (plan is null) return null;
        var (uses, refused) = ValidatePoolPlan(plan, devices);
        if (uses.Count == 0)
        {
            KeepOneDevice(projectId, candidates.Model, devices, refused, Clip(plan.Note));
            return null;
        }
        IEmbeddingDevicePool opened;
        try
        {
            opened = await source.OpenPoolAsync(uses, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The embedding device pool of {Project} could not be opened; the model's own placement is used", projectId);
            return null;
        }
        if (opened.Executors.Count == 0)
        {
            logger.LogWarning("No device of the embedding device pool of {Project} could be used ({Reasons}); the model's own placement is used", projectId,
                string.Join("; ", opened.Refused.Select(r => $"{r.Id}: {r.Reason}")));
            opened.Dispose();
            return null;
        }
        return new OpenedPool(opened, candidates.Model, devices, [.. refused, .. opened.Refused], plan.BatchSize, Clip(plan.Note));
    }

    /// <summary>
    /// The scheduler planned no device of the pool (e.g. one device measured faster): the log has its note, and the devices it left out keep
    /// the reason in the per-device figures (the pool overview shows it).
    /// </summary>
    private void KeepOneDevice(string projectId, string model, IReadOnlyList<EmbeddingPoolDevice> devices, IReadOnlyList<EmbeddingPoolDeviceRefusal> refused, string? note)
    {
        if (refused.Count == 0 && note is null) return;
        logger.LogInformation("Embedding {Project} without a device pool: {Note}{Refused}", projectId, note ?? "the scheduler planned no device",
            refused.Count == 0 ? "" : "; left out: " + string.Join("; ", refused.Select(r => $"{r.Id} ({r.Reason})")));
        if (refused.Count == 0) return;
        var outcomes = refused.Select(r => devices.FirstOrDefault(d => d.Id == r.Id) is var device
            ? new EmbeddingPoolDeviceOutcome(r.Id, device?.Name ?? r.Id, device?.Kind ?? EmbeddingPoolDeviceKinds.Gpu, EmbeddingPoolDeviceStates.Refused, 0, 0, null, r.Reason)
            : null!).ToList();
        try { poolSettings?.Record(model, outcomes); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Recording the device pool's outcome failed"); }
    }

    /// <summary>The stage uses the pool: the scheduler hears of it (once per stage) and the log names its devices.</summary>
    private void Announce(string projectId, IEmbeddingDevicePoolScheduler scheduler, OpenedPool pool)
    {
        var infos = pool.Executors.Select(e => e.Capacity is var c
            ? new EmbeddingExecutorInfo(e.Id, c.DeviceKind, c.DeviceName, c.MaxConcurrentBatches, 0, null, c.FreeDeviceMemoryBytes)
            {
                DeviceId = (e as IEmbeddingDeviceExecutor)?.DeviceId,
            }
            : null!).ToList();
        PluginCall.Invoke<object>(() =>
        {
            scheduler.PoolOpened(new EmbeddingDevicePool(infos, pool.Refused));
            return null;
        }, logger, "PoolOpened");
        logger.LogInformation("Embedding {Project} on a device pool: {Devices}{Refused}", projectId,
            string.Join(", ", pool.Executors.Select(e => (e as IEmbeddingDeviceExecutor)?.DeviceId ?? e.Id)),
            pool.Refused.Count == 0 ? "" : "; refused: " + string.Join("; ", pool.Refused.Select(r => $"{r.Id} ({r.Reason})")));
    }

    /// <summary>The configured scheduler plans device pools (licensed, contract 2) and the provider can open them; null otherwise.</summary>
    private static (IEmbeddingDevicePoolScheduler Scheduler, IEmbeddingDevicePoolSource Source)? PoolSource(IEmbeddingProvider provider, EmbeddingSchedulerChoice choice)
    {
        if (choice.Plugin is not IEmbeddingDevicePoolScheduler scheduler || provider is not IEmbeddingDevicePoolSource { SupportsDevicePools: true } source) return null;
        try { return scheduler.ContractVersion >= IndexingEngineApi.DevicePoolsVersion ? (scheduler, source) : null; }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    private string? OwnPoolDevice(IEmbeddingDevicePoolSource source)
    {
        try { return source.OwnPoolDeviceId is { Length: > 0 } id ? id : null; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The embedding provider could not name the device of its own sessions");
            return null;
        }
    }

    private void ReleasePools(IEmbeddingDevicePoolSource source)
    {
        try { source.ReleasePools(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogDebug(ex, "Freeing the kept device pool failed"); }
    }

    /// <summary>
    /// Plans and opens the pool of a stage that already embeds on the provider's own executors: waits (bounded) for the file list, counts
    /// what the run will embed, asks the scheduler and opens the devices. Null: no pool (no plan, nothing to embed, every device refused, a
    /// failure, or the stage ended first).
    /// </summary>
    private async Task<OpenedPool?> PlanPoolInBackgroundAsync(IEmbeddingProvider provider, string projectId, IEmbeddingDevicePoolScheduler scheduler,
        IEmbeddingDevicePoolSource source, EmbeddingWorkSignal signal, EmbeddingStageOptions options, string[] projects, IReadOnlyCollection<string>? excluded,
        int defaultBatch, CancellationToken cancellationToken, CancellationToken stageEnded)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, stageEnded);
        try
        {
            if (!signal.IsCompleted) await WaitForPlanAsync(signal, options.PoolPlanWait, stop.Token);
            var pending = await writer.CountPendingEmbeddingsAsync(provider.ModelKey, projects, stop.Token);
            var keywordOnly = excluded is null ? 0 : await writer.CountExcludedPendingEmbeddingsAsync(provider.ModelKey, projects, excluded, stop.Token);
            var toEmbed = Math.Max(0, pending - keywordOnly);
            var planned = PlannedTexts(signal, toEmbed);
            return planned > 0 ? await OpenPoolAsync(provider, projectId, scheduler, source, toEmbed, planned, defaultBatch, stop.Token) : null;
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The embedding device pool of {Project} could not be planned; the model's own placement is used", projectId);
            return null;
        }
    }

    /// <summary>
    /// Adds the pool's executors to a running stage once the pool is open: the provider's own executors take no more batches (theirs in flight
    /// finish), the scheduler plans the stage again for the pool's executors. A pool that opens after the stage ended is freed (or kept).
    /// </summary>
    private async Task JoinPoolAsync(StageRun run, Task<OpenedPool?> joining, string projectId, IEmbeddingProvider provider, EmbeddingStageOptions options,
        EmbeddingSchedulerChoice choice, IEmbeddingDevicePoolScheduler scheduler, StageMeter meter)
    {
        OpenedPool? pool;
        try { pool = await joining; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The embedding device pool of {Project} could not be opened", projectId);
            return;
        }
        if (pool is null) return;
        try
        {
            var own = run.States;
            var defaultBatch = Math.Clamp(pool.BatchSize ?? run.BatchSize, 1, IndexingEngineApi.MaxBatchSize);
            var plan = PlanStage(choice, projectId, provider, Math.Max(0, (meter.Total ?? 0) - meter.Done), defaultBatch, pool.Executors);
            var batchSize = Math.Clamp(options.BatchSize ?? plan?.BatchSize ?? defaultBatch, 1, IndexingEngineApi.MaxBatchSize);
            var queueDepth = Math.Clamp(options.QueueDepth ?? plan?.QueueDepth ?? EmbeddingStageOptions.DefaultQueueDepth, 1, IndexingEngineApi.MaxQueueDepth);
            // The own executors' meter is the stage's own device now: the pool's executor on that device adds to it.
            foreach (var state in own) if (state.Device is { } device) meter.Attach(device);
            var states = CreateStates(pool.Executors, plan, batchSize, meter, null, null);
            if (!run.TryJoin(pool, states, batchSize, queueDepth, plan?.StealTail == true))
            {
                pool.Dispose();
                return;
            }
            ShowRefused(meter, pool);
            Announce(projectId, scheduler, pool);
            LogExecutors(projectId, Math.Max(0, (meter.Total ?? 0) - meter.Done), batchSize, queueDepth, states, choice);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogWarning(ex, "The embedding device pool of {Project} could not join the stage; the model's own placement is used", projectId);
            if (!run.Owns(pool)) pool.Dispose();
        }
    }

    private EmbeddingSchedulePlan? PlanStage(EmbeddingSchedulerChoice choice, string projectId, IEmbeddingProvider provider, long toEmbed, int defaultBatch,
        IReadOnlyList<IEmbeddingExecutor> executors) =>
        choice.Plugin is { } scheduler
            ? PluginCall.InvokePlan(() => scheduler.Plan(new EmbeddingScheduleRequest(projectId, provider.ModelKey, toEmbed, defaultBatch,
                Snapshot(executors.Select(e => new ExecutorState(e, e.Capacity.MaxConcurrentBatches)).ToList()))), logger, "Plan")
            : null;

    /// <summary>The executors' states with the plan's concurrency and batch sizes (<paramref name="poolMeter"/>: per-device figures of a pool).</summary>
    private static List<ExecutorState> CreateStates(IReadOnlyList<IEmbeddingExecutor> executors, EmbeddingSchedulePlan? plan, int batchSize, StageMeter? poolMeter,
        DeviceMeter? ownMeter, string? ownDevice) =>
        executors.Select(e => new ExecutorState(e, Math.Clamp(
            plan?.MaxConcurrentBatches is { } perExecutor && perExecutor.TryGetValue(e.Id, out var n) ? n : e.Capacity.MaxConcurrentBatches,
            1, IndexingEngineApi.MaxConcurrentBatchesPerExecutor), poolMeter,
            plan?.MaxBatchTexts is { } sizes && sizes.TryGetValue(e.Id, out var size) && size < batchSize ? Math.Max(1, size) : null, ownMeter, ownDevice)).ToList();

    private static void ShowRefused(StageMeter meter, OpenedPool pool)
    {
        foreach (var refused in pool.Refused)
        {
            var device = pool.Candidates.FirstOrDefault(d => d.Id == refused.Id);
            meter.Device(refused.Id, device?.Name ?? refused.Id, device?.Kind ?? EmbeddingPoolDeviceKinds.Gpu, 0).SetState(EmbeddingPoolDeviceStates.Refused, refused.Reason);
        }
    }

    private void LogExecutors(string projectId, long toEmbed, int batchSize, int queueDepth, IReadOnlyList<ExecutorState> states, EmbeddingSchedulerChoice choice) =>
        logger.LogInformation("Embedding {Project}: {Pending} pending texts, batches of {Batch}, prefetch {Depth}, {Executors} ({Scheduler})", projectId,
            toEmbed, batchSize, queueDepth, string.Join(", ", states.Select(s => $"{s.Executor.Id}: {s.Max} in flight on {s.Executor.Capacity.DeviceKind}")),
            choice.Id);

    /// <summary>The pool device kind of an executor's device kind (<see cref="EmbeddingDeviceKinds"/>).</summary>
    private static string PoolKindOf(string deviceKind) => deviceKind == EmbeddingDeviceKinds.Cpu ? EmbeddingPoolDeviceKinds.Cpu : EmbeddingPoolDeviceKinds.Gpu;

    /// <summary>
    /// The devices of a pool plan the host accepts: known, usable, not refused by the plan, each once, at most <see cref="IndexingEngineApi.MaxPoolDevices"/>,
    /// sessions and threads clamped. The others are refused with the reason.
    /// </summary>
    internal static (IReadOnlyList<EmbeddingPoolDeviceUse> Uses, IReadOnlyList<EmbeddingPoolDeviceRefusal> Refused) ValidatePoolPlan(EmbeddingDevicePoolPlan plan,
        IReadOnlyList<EmbeddingPoolDevice> devices)
    {
        var known = devices.ToDictionary(d => d.Id, StringComparer.Ordinal);
        var uses = new List<EmbeddingPoolDeviceUse>();
        var refused = new List<EmbeddingPoolDeviceRefusal>();
        foreach (var refusal in plan.Refused ?? [])
            if (refusal?.Id is { } id && known.ContainsKey(id) && refused.All(r => r.Id != id)) refused.Add(new EmbeddingPoolDeviceRefusal(id, Clip(refusal.Reason) ?? EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.LeftOut)));
        foreach (var use in plan.Devices ?? [])
        {
            if (use?.Id is not { } id || !known.TryGetValue(id, out var device) || uses.Any(u => u.Id == id) || refused.Any(r => r.Id == id)) continue;
            if (!device.Usable)
            {
                refused.Add(new EmbeddingPoolDeviceRefusal(id, device.UnusableReason ?? EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.CannotRunModel)));
                continue;
            }
            if (device.Consistent == false)
            {
                refused.Add(new EmbeddingPoolDeviceRefusal(id, EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.VectorsDiffer)));
                continue;
            }
            if (uses.Count >= IndexingEngineApi.MaxPoolDevices)
            {
                refused.Add(new EmbeddingPoolDeviceRefusal(id, EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.PoolFull, IndexingEngineApi.MaxPoolDevices)));
                continue;
            }
            uses.Add(new EmbeddingPoolDeviceUse(id, use.Sessions is { } sessions ? Math.Clamp(sessions, 1, IndexingEngineApi.MaxPoolSessionsPerDevice) : null,
                use.Threads is { } threads ? Math.Clamp(threads, 1, Math.Max(1, Environment.ProcessorCount)) : null));
        }
        return (uses, refused);
    }

    private static string? Clip(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= 300 ? line : line[..299] + "…";
    }

    /// <summary>What every device of the pool did (the executors, then the refused devices).</summary>
    /// <remarks>
    /// One outcome per device: the provider's own executors that started the stage before the pool joined count for the device they run on,
    /// together with the pool's executor there (one meter, so the busy time is not counted twice).
    /// </remarks>
    private static IReadOnlyList<EmbeddingPoolDeviceOutcome> PoolOutcomes(IReadOnlyList<ExecutorState> states, OpenedPool pool)
    {
        var total = states.Sum(s => Interlocked.Read(ref s.Completed));
        var outcomes = states.GroupBy(s => s.DeviceId, StringComparer.Ordinal).Select(group =>
        {
            var texts = group.Sum(s => Interlocked.Read(ref s.Completed));
            var busy = group.Select(s => s.Device).Where(d => d is not null).Distinct().Sum(d => d!.BusySeconds);
            // The pool's executor names the device (it joined last); the provider's own executors only when the pool has none there.
            var named = group.LastOrDefault(s => s.Executor is IEmbeddingDeviceExecutor) ?? group.Last();
            var capacity = named.Executor.Capacity;
            var candidate = pool.Candidates.FirstOrDefault(d => d.Id == group.Key);
            var kind = (named.Executor as IEmbeddingDeviceExecutor)?.PoolDeviceKind ?? candidate?.Kind ?? PoolKindOf(capacity.DeviceKind);
            var failed = group.Where(s => !s.Retired).ToList() is { Count: > 0 } working && working.All(s => s.Failure is not null) ? working[^1] : null;
            return new EmbeddingPoolDeviceOutcome(group.Key, capacity.DeviceName ?? candidate?.Name ?? group.Key, kind,
                failed is null ? EmbeddingPoolDeviceStates.Active : failed.FailureState, texts, Math.Round(busy, 2),
                busy >= 0.5 && texts > 0 ? Math.Round(texts / busy, 1) : null, failed?.Failure)
            {
                Share = total > 0 ? Math.Round((double)texts / total, 4) : 0,
            };
        }).ToList();
        foreach (var refused in pool.Refused)
        {
            var device = pool.Candidates.FirstOrDefault(d => d.Id == refused.Id);
            outcomes.Add(new EmbeddingPoolDeviceOutcome(refused.Id, device?.Name ?? refused.Id, device?.Kind ?? EmbeddingPoolDeviceKinds.Gpu, EmbeddingPoolDeviceStates.Refused,
                0, 0, null, refused.Reason));
        }
        return outcomes;
    }

    /// <summary>An open device pool with the plan's batch size and note, and every device it refused (the plan's and the consistency check's).</summary>
    private sealed class OpenedPool(IEmbeddingDevicePool pool, string model, IReadOnlyList<EmbeddingPoolDevice> candidates, IReadOnlyList<EmbeddingPoolDeviceRefusal> refused,
        int? batchSize, string? note) : IDisposable
    {
        private int disposed;
        public IReadOnlyList<IEmbeddingExecutor> Executors { get; } = pool.Executors;
        public string Model { get; } = model;
        public IReadOnlyList<EmbeddingPoolDevice> Candidates { get; } = candidates;
        public IReadOnlyList<EmbeddingPoolDeviceRefusal> Refused { get; } = refused;
        public int? BatchSize { get; } = batchSize;
        public string? Note { get; } = note;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) == 0) pool.Dispose();
        }
    }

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
        // One entry per device (the provider's own executors and a pool's executor on the same device are one).
        var used = states.Where(s => Interlocked.Read(ref s.Completed) > 0).GroupBy(s => s.DeviceId, StringComparer.Ordinal).Select(g => g.Last()).ToList();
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

    /// <summary>An executor with its slots and measured throughput (and, in a device pool, its device's meter and whether it still takes work).</summary>
    private sealed class ExecutorState(IEmbeddingExecutor executor, int max, StageMeter? pool = null, int? maxBatchTexts = null, DeviceMeter? own = null,
        string? ownDevice = null)
    {
        private int retired;

        /// <summary>The pool device the executor runs on (the provider's own executors: the device of its sessions; else its id).</summary>
        public string DeviceId { get; } = ownDevice ?? (executor as IEmbeddingDeviceExecutor)?.DeviceId ?? executor.Id;

        /// <summary>The provider's own executor handed the stage to the pool's executors: it takes no more batches (its batches in flight finish).</summary>
        public bool Retired => Volatile.Read(ref retired) == 1;

        public void Retire() => Volatile.Write(ref retired, 1);

        /// <summary>Takes batches again (every pool device left the stage).</summary>
        public bool Revive() => Interlocked.CompareExchange(ref retired, 0, 1) == 1;

        /// <summary>Texts per call at most on this executor (the plan's per-executor batch size; null: the stage's batch size).</summary>
        public int? MaxBatchTexts { get; } = maxBatchTexts;
        private readonly Lock gate = new();
        private double? rate;
        private int inFlight;
        private string? failure;
        private string failureState = EmbeddingPoolDeviceStates.Failed;
        public long Completed;
        public IEmbeddingExecutor Executor { get; } = executor;
        public int Max { get; } = Math.Max(1, max);
        public int InFlight => Volatile.Read(ref inFlight);
        private readonly ConcurrentQueue<int> freeSlots = new(Enumerable.Range(1, Math.Max(1, max)));
        public bool HasSlot => InFlight < Max;

        /// <summary>The device's meter in a device pool (null outside one).</summary>
        public DeviceMeter? Device { get; } = own ?? (pool is null ? null
            : pool.Device((executor as IEmbeddingDeviceExecutor)?.DeviceId ?? executor.Id, executor.Capacity.DeviceName ?? executor.Id,
                (executor as IEmbeddingDeviceExecutor)?.PoolDeviceKind ?? executor.Capacity.DeviceKind, executor.Capacity.Sessions));

        /// <summary>Why the executor takes no more work (null: it does, or it was retired).</summary>
        public string? Failure => Volatile.Read(ref failure);
        public string FailureState => Volatile.Read(ref failureState);
        public bool Alive => Failure is null && !Retired;

        /// <summary>Takes the executor out of the run (its batches in flight still finish); false when it was already out.</summary>
        public bool TakeOut(string state, string reason)
        {
            Volatile.Write(ref failureState, state);
            if (Interlocked.CompareExchange(ref failure, reason, null) is not null) return false;
            Device?.SetState(state, reason);
            return true;
        }

        /// <summary>Takes a session slot when one is free (its number names the worker's progress bar).</summary>
        public bool TryTake(out int slot)
        {
            while (true)
            {
                var current = Volatile.Read(ref inFlight);
                if (current >= Max)
                {
                    slot = 0;
                    return false;
                }
                if (Interlocked.CompareExchange(ref inFlight, current + 1, current) == current) break;
            }
            slot = freeSlots.TryDequeue(out var free) ? free : InFlight;
            Device?.Started();
            return true;
        }

        public void Return(int slot, long texts = 0)
        {
            freeSlots.Enqueue(slot);
            Interlocked.Decrement(ref inFlight);
            Device?.Ended(texts);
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
            return new EmbeddingExecutorInfo(Executor.Id, capacity.DeviceKind, capacity.DeviceName, Max, InFlight, Rate, capacity.FreeDeviceMemoryBytes)
            {
                // The provider's own executors are not pool executors for the scheduler (its measurements keep them apart).
                DeviceId = (Executor as IEmbeddingDeviceExecutor)?.DeviceId, CompletedTexts = Interlocked.Read(ref Completed),
            };
        }
    }

    private sealed record WorkBatch(IReadOnlyList<EmbeddingWorkPageItem> Items, long Characters);

    /// <summary>Every executor of the stage left the run (its device failed or paused).</summary>
    private sealed class NoExecutorLeftException(string message) : Exception(message);

    private sealed record BatchResult(WorkBatch Batch, EmbeddingCallResult Call);

    /// <summary>One execution of the stage: the fetcher, dispatcher and writer tasks and their shared state.</summary>
    private sealed partial class StageRun(EmbeddingIndexer owner, string projectId, IEmbeddingProvider provider, EmbeddingStageOptions options,
        EmbeddingWorkSignal signal, EmbeddingStageContext context, IReadOnlyList<ExecutorState> initialExecutors, EmbeddingSchedulerChoice choice,
        int initialBatchSize, int initialQueueDepth, IReadOnlyCollection<string>? excluded, long initialTotal, bool initialStealTail = false, bool poolMayJoin = false)
    {
        // A device pool may join the running stage (TryJoin): the executors, batch size, prefetch depth and tail stealing change then.
        private readonly Lock joinGate = new();
        private ExecutorState[] executorArray = [.. initialExecutors];
        private OpenedPool? joinedPool;
        private bool closed;
        private int batchSize = initialBatchSize;
        private int queueDepth = initialQueueDepth;
        private bool stealTail = initialStealTail;
        private TaskCompletionSource taken = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private IReadOnlyList<ExecutorState> executors => Volatile.Read(ref executorArray);

        /// <summary>Every executor of the stage (the provider's own ones first, then those of a pool that joined).</summary>
        public IReadOnlyList<ExecutorState> States => executors;
        public int BatchSize => Volatile.Read(ref batchSize);

        /// <summary>The pool that joined the stage (null: none).</summary>
        public OpenedPool? JoinedPool { get { lock (joinGate) return joinedPool; } }

        public bool Owns(OpenedPool pool) { lock (joinGate) return ReferenceEquals(joinedPool, pool); }

        /// <summary>No pool joins any more (the stage ended).</summary>
        public void Close() { lock (joinGate) closed = true; }

        /// <summary>
        /// Adds a pool's executors to the running stage; the executors there before (the provider's own) take no more batches. False when the
        /// stage has ended or is paused, or a pool joined already.
        /// </summary>
        public bool TryJoin(OpenedPool pool, IReadOnlyList<ExecutorState> added, int batch, int depth, bool steal)
        {
            ExecutorState[] before;
            lock (joinGate)
            {
                if (closed || joinedPool is not null || pausedReason is not null) return false;
                joinedPool = pool;
                before = executorArray;
                Volatile.Write(ref batchSize, batch);
                Volatile.Write(ref queueDepth, depth);
                Volatile.Write(ref stealTail, steal);
                Volatile.Write(ref executorArray, [.. before, .. added]);
                foreach (var state in before) state.Retire();
                engineDispatch?.UsePlan();
            }
            context.Embed.SetQueueDepth(depth);
            SlotFreed();
            Interlocked.Exchange(ref taken, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
            return true;
        }

        private readonly IKnowledgeIndexWriter writer = owner.Writer;
        private readonly ILogger logger = owner.Logger;
        private readonly ConcurrentDictionary<string, byte> inFlight = new(StringComparer.Ordinal);
        /// <summary>The text hashes stored while the fetcher reads a page (null: no page is being read; see <see cref="FetchPageAsync"/>).</summary>
        private ConcurrentDictionary<string, byte>? storedWhileReading;
        /// <summary>The batches being computed (and their attempts, for the work stealing at the tail).</summary>
        private readonly ConcurrentDictionary<WorkBatch, BatchRun> runs = new(ReferenceEqualityComparer.Instance);
        private int steals;

        /// <summary>Batches a faster executor computed again at the tail (work stealing).</summary>
        public int Steals => Volatile.Read(ref steals);
        // The fetcher keeps at most queueDepth batches prepared (a joining pool may raise it up to the channel's bound).
        private readonly Channel<WorkBatch> batches = Channel.CreateBounded<WorkBatch>(new BoundedChannelOptions(poolMayJoin ? IndexingEngineApi.MaxQueueDepth : initialQueueDepth)
        {
            SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait,
        });
        private readonly Channel<BatchResult> results = Channel.CreateBounded<BatchResult>(new BoundedChannelOptions(
            Math.Max(poolMayJoin ? 4 * IndexingEngineApi.MaxConcurrentBatchesPerExecutor : 2, initialExecutors.Sum(e => e.Max) * 2))
        {
            SingleReader = true, FullMode = BoundedChannelFullMode.Wait,
        });
        /// <summary>Completed (and replaced) whenever an executor frees a slot or leaves the run: the dispatcher waits on it.</summary>
        private TaskCompletionSource slotFreed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly CancellationTokenSource failed = new();
        /// <summary>Stops handing out work when the provider paused embedding (the vectors computed so far are still stored).</summary>
        private readonly CancellationTokenSource paused = new();
        private string? pausedReason;
        private TaskCompletionSource stored = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private Exception? failure;
        private long done;
        private long queuedTexts;
        private long tokens;
        /// <summary>Tokenizer counts of computed texts, on their way from a device of the engine dispatcher to the writer.</summary>
        private readonly ConcurrentDictionary<string, int> textTokens = new(StringComparer.Ordinal);
        private int dimensions;
        private bool bulkLoadStarted;

        public int Dimensions => Volatile.Read(ref dimensions);

        public async Task<EmbeddingRunResult> ExecuteAsync(CancellationToken cancellationToken)
        {
            using var work = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, failed.Token, paused.Token);
            using var fetching = CancellationTokenSource.CreateLinkedTokenSource(work.Token);
            var fetch = Task.Run(() => FetchAsync(work.Token), CancellationToken.None);
            var dispatch = Task.Run(() => owner.UsesEngineDispatcher ? EngineDispatchAsync(work.Token) : DispatchAsync(work.Token), CancellationToken.None);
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
        private string? QueueDevice => executors.Where(e => !e.Retired).Select(e => e.Executor.Capacity.DeviceKind).Distinct(StringComparer.Ordinal).ToList() is [var only]
            ? only : null;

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
                var fetchSize = Math.Clamp(BatchSize * 4, 64, 4096);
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
                    var (page, fresh) = await FetchPageAsync(cursor, fetchSize, token);
                    var advanced = page.NextAfterChunkId != cursor;
                    cursor = page.NextAfterChunkId;
                    if (fresh.Count > 0)
                    {
                        context.Embed.Resume();
                        var known = context.Embed.Total ?? 0;
                        var queued = Interlocked.Read(ref done) + inFlight.Count;
                        if (queued > known) context.Embed.SetTotal(queued);
                        // Length-sorted batches: texts of similar length share a batch (less padding on GPUs, even work per CPU worker).
                        foreach (var batch in fresh.OrderByDescending(i => i.Text.Length).ThenBy(i => i.ChunkId).Chunk(BatchSize))
                        {
                            while (poolMayJoin && batches.Reader.Count >= Volatile.Read(ref queueDepth))
                            {
                                var next = Volatile.Read(ref taken).Task;
                                if (batches.Reader.Count < Volatile.Read(ref queueDepth)) break;
                                await next.WaitAsync(token);
                            }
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

        /// <summary>
        /// The next page of pending work and its texts that are neither in flight nor stored. The page is a snapshot of the database: a vector
        /// committed while it is read is missing from it and has left <see cref="inFlight"/> by the time the page arrives, so a later chunk
        /// with the same text would be embedded (and counted) a second time. The writer therefore notes what it stores while a page is read.
        /// </summary>
        private async Task<(EmbeddingWorkPage Page, List<EmbeddingWorkPageItem> Fresh)> FetchPageAsync(long cursor, int fetchSize, CancellationToken token)
        {
            var meanwhile = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
            Interlocked.Exchange(ref storedWhileReading, meanwhile);
            try
            {
                var page = await writer.GetPendingEmbeddingsPageAsync(new EmbeddingWorkQuery(provider.ModelKey, [projectId], cursor, fetchSize, excluded), token);
                return (page, page.Items.Where(i => Claim(i.TextHash, meanwhile)).ToList());
            }
            finally
            {
                Volatile.Write(ref storedWhileReading, null);
            }
        }

        /// <summary>Takes a text into flight; false when it is in flight already, or was stored while its page was read.</summary>
        private bool Claim(string textHash, ConcurrentDictionary<string, byte> storedMeanwhile)
        {
            if (!inFlight.TryAdd(textHash, 0)) return false;
            // Checked after the claim: the writer notes a stored text before it takes it out of flight.
            if (!storedMeanwhile.ContainsKey(textHash)) return true;
            inFlight.TryRemove(textHash, out _);
            return false;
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
            // The rest of a batch that was split for an executor with a smaller batch size: dispatched before the next prepared batch.
            var rest = new Stack<WorkBatch>();
            try
            {
                while (true)
                {
                    if (!rest.TryPop(out var batch))
                    {
                        batch = await NextAsync(token);
                        if (batch is null) break;
                    }
                    ExecutorState executor;
                    int slot;
                    try
                    {
                        (executor, slot) = await AcquireAsync(batch, token);
                    }
                    catch (NoExecutorLeftException ex)
                    {
                        Release(batch);
                        while (rest.TryPop(out var left)) Release(left);
                        Fail(ex);
                        break;
                    }
                    // An executor with a smaller batch size (a slow device of a pool) takes the first texts; the rest is dispatched next.
                    if (executor.MaxBatchTexts is { } most && batch.Items.Count > most)
                    {
                        rest.Push(Slice(batch, most, batch.Items.Count - most));
                        batch = Slice(batch, 0, most);
                    }
                    running.Add(RunBatchAsync(batch, executor, slot, token));
                    running.RemoveAll(t => t.IsCompleted);
                }
                // Every batch is dispatched: free fast executors take over the slow ones' last batches.
                if (Volatile.Read(ref stealTail) && executors.Count(e => e.Alive) > 1 && !token.IsCancellationRequested) await StealTailAsync(running, token);
            }
            finally
            {
                await Task.WhenAll(running);
                // Split rests never dispatched (cancellation, failure) are no longer in flight.
                while (rest.TryPop(out var left)) Release(left);
                ReleasePrepared();
                results.Writer.TryComplete();
            }
        }

        /// <summary>Batches fetched but never dispatched (cancellation) are no longer in flight.</summary>
        private void ReleasePrepared()
        {
            while (batches.Reader.TryRead(out var left))
            {
                Interlocked.Add(ref queuedTexts, -left.Items.Count);
                Release(left);
            }
            ReportQueue();
        }

        /// <summary>The next prepared batch (null: the fetcher finished and every batch was read).</summary>
        private async ValueTask<WorkBatch?> NextAsync(CancellationToken token)
        {
            while (await batches.Reader.WaitToReadAsync(token))
            {
                if (!batches.Reader.TryRead(out var batch)) continue;
                if (poolMayJoin) Interlocked.Exchange(ref taken, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
                Interlocked.Add(ref queuedTexts, -batch.Items.Count);
                ReportQueue();
                return batch;
            }
            return null;
        }

        private static WorkBatch Slice(WorkBatch batch, int start, int count)
        {
            var items = batch.Items.Skip(start).Take(count).ToList();
            return new WorkBatch(items, items.Sum(i => (long)i.Text.Length));
        }

        private void SlotFreed() => Interlocked.Exchange(ref slotFreed, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();

        /// <summary>
        /// Waits for a free slot of an executor that still takes work and takes it: the scheduler's choice among the free ones, else the least
        /// loaded. A scheduler may hold the batch for a busy, faster executor (<see cref="IndexingEngineApi.HoldRoute"/>, at most
        /// <see cref="IndexingEngineApi.MaxHold"/>). Throws <see cref="NoExecutorLeftException"/> when every executor left the run.
        /// </summary>
        private async Task<(ExecutorState Executor, int Slot)> AcquireAsync(WorkBatch batch, CancellationToken token)
        {
            var holds = 0;
            long? holdUntil = null;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var signal = Volatile.Read(ref slotFreed).Task;
                var alive = executors.Where(e => e.Alive).ToList();
                if (alive.Count == 0)
                {
                    ReviveOwn();
                    if (executors.Any(e => e.Alive)) continue;
                    throw EveryDeviceFailed();
                }
                var free = alive.Where(e => e.HasSlot).ToList();
                if (free.Count == 0)
                {
                    await signal.WaitAsync(token);
                    continue;
                }
                var canHold = alive.Any(e => e.InFlight > 0) && (holdUntil is not { } until || Stopwatch.GetTimestamp() < until);
                var chosen = Choose(batch, free, alive, holds, canHold);
                if (chosen is null)
                {
                    holdUntil ??= Stopwatch.GetTimestamp() + (long)(IndexingEngineApi.MaxHold.TotalSeconds * Stopwatch.Frequency);
                    holds++;
                    var left = TimeSpan.FromSeconds(Math.Max(0.001, (holdUntil.Value - Stopwatch.GetTimestamp()) / (double)Stopwatch.Frequency));
                    await Task.WhenAny(signal, Task.Delay(left, token));
                    continue;
                }
                if (chosen.TryTake(out var slot)) return (chosen, slot);
            }
        }

        /// <summary>
        /// Every device of a pool that joined left the stage: the provider's own executors take over again (another batch may have revived them
        /// meanwhile).
        /// </summary>
        private void ReviveOwn()
        {
            if (executors.Where(e => e.Retired && e.Failure is null).Count(e => e.Revive()) > 0)
                logger.LogWarning("Embedding of {Project}: every device of the pool left the stage; the model's own placement takes over", projectId);
        }

        private NoExecutorLeftException EveryDeviceFailed() =>
            new("Every embedding device failed: " + string.Join("; ", executors.Select(e => $"{e.Executor.Id}: {e.Failure}")));

        /// <summary>The executor for a batch among the free ones (null: the scheduler holds it for a busy executor).</summary>
        private ExecutorState? Choose(WorkBatch batch, IReadOnlyList<ExecutorState> free, IReadOnlyList<ExecutorState> alive, int holds, bool canHold)
        {
            if (choice.Plugin is { } scheduler && (free.Count > 1 || alive.Count > 1))
            {
                var remaining = context.Embed.Total is { } total ? Math.Max(0, total - Interlocked.Read(ref done)) : (long?)null;
                var id = PluginCall.Invoke<string>(() => scheduler.Route(new EmbeddingBatchRoutingRequest(batch.Items.Count, batch.Characters,
                    free.Select(f => f.Info()).ToList())
                {
                    AllExecutors = alive.Select(a => a.Info()).ToList(), QueuedTexts = Math.Max(0, Interlocked.Read(ref queuedTexts)), RemainingTexts = remaining,
                    Holds = holds,
                }), logger, "Route");
                if (id == IndexingEngineApi.HoldRoute && canHold) return null;
                if (id is not null && free.FirstOrDefault(f => f.Executor.Id == id) is { } routed) return routed;
            }
            return free.OrderBy(e => (double)e.InFlight / e.Max).ThenByDescending(e => e.Rate ?? 0).ThenBy(e => e.Executor.Id, StringComparer.Ordinal).First();
        }

        /// <summary>Other executors still take work: a device that fails or pauses leaves the run and its batch goes to them.</summary>
        /// <remarks>The provider's own executors a pool replaced count too: they take over when every pool device left.</remarks>
        private bool OthersAlive(ExecutorState executor) => executors.Any(e => !ReferenceEquals(e, executor) && (e.Alive || e.Retired && e.Failure is null));

        private void TakeOut(ExecutorState executor, string state, Exception ex)
        {
            if (!executor.TakeOut(state, Clip(ex.Message) ?? ex.GetType().Name)) return;
            logger.LogWarning(ex, "Embedding of {Project}: {Executor} left the run ({State}); its batches go to the other devices", projectId, executor.Executor.Id, state);
            SlotFreed();
        }

        private void Observe(ExecutorState executor, WorkBatch batch, long batchTokens, TimeSpan elapsed, bool succeeded, string? error) =>
            Observe(executor, batch.Items.Count, batch.Characters, batchTokens, elapsed, succeeded, error);

        private void Observe(ExecutorState executor, int texts, long characters, long batchTokens, TimeSpan elapsed, bool succeeded, string? error)
        {
            if (choice.Plugin is not IEmbeddingBatchObserver observer) return;
            var completion = new EmbeddingBatchCompletion(executor.Executor.Id, texts, characters, batchTokens, elapsed, succeeded, error);
            _ = Task.Run(() =>
            {
                try { observer.OnBatchCompleted(completion); }
                catch (Exception ex) { logger.LogDebug(ex, "The embedding scheduler's batch observer failed"); }
            });
        }

        /// <summary>
        /// Runs a batch on its executor; when the executor's device fails or pauses while others still take work, the executor leaves the run
        /// and the batch is rerouted to another one (storing is idempotent, the batch's texts stay in flight meanwhile).
        /// </summary>
        private Task RunBatchAsync(WorkBatch batch, ExecutorState executor, int slot, CancellationToken token)
        {
            var run = new BatchRun(batch, executor, token);
            runs[batch] = run;
            return RunAttemptsAsync(run, executor, slot, token);
        }

        /// <summary>
        /// One attempt of a batch (its first run, or a faster executor's steal at the tail), rerouted while the batch is not stored and no other
        /// attempt of it still runs.
        /// </summary>
        private async Task RunAttemptsAsync(BatchRun run, ExecutorState executor, int slot, CancellationToken token)
        {
            await Task.Yield();
            try
            {
                while (!await RunOnAsync(run, executor, slot))
                {
                    try
                    {
                        (executor, slot) = await AcquireAsync(run.Batch, token);
                        run.Begin(executor);
                    }
                    catch (OperationCanceledException)
                    {
                        Release(run.Batch);
                        return;
                    }
                    catch (NoExecutorLeftException ex)
                    {
                        Release(run.Batch);
                        Fail(ex);
                        return;
                    }
                }
            }
            finally
            {
                if (run.Finished()) runs.TryRemove(run.Batch, out _);
            }
        }

        /// <summary>
        /// One attempt of a batch on one executor; false when the batch must be rerouted (the executor left the run and no other attempt of the
        /// batch still runs). The first attempt that computes the batch stores it and cancels the other one.
        /// </summary>
        private async Task<bool> RunOnAsync(BatchRun run, ExecutorState executor, int slot)
        {
            var batch = run.Batch;
            var texts = run.Texts;
            var token = run.Token;
            var meter = executor.Meter(context.Embed, slot);
            meter.Begin($"{texts.Count} texts");
            var embedded = 0;
            var started = Stopwatch.GetTimestamp();
            try
            {
                EmbeddingCallResult call;
                try
                {
                    call = await executor.Executor.EmbedPassagesAsync(texts, token);
                }
                catch (Exception ex) when (ex is not OperationCanceledException && ex is not InvalidDataException && ex is not EmbeddingPausedException
                                           && ex is not EmbeddingDeviceFailedException && !token.IsCancellationRequested)
                {
                    // One retry for transient failures (a server that dropped the connection, a busy device); storing is idempotent.
                    logger.LogWarning(ex, "Embedding a batch of {Count} texts on {Executor} failed; retrying once", texts.Count, executor.Executor.Id);
                    await Task.Delay(options.RetryDelay, token);
                    call = await executor.Executor.EmbedPassagesAsync(texts, token);
                }
                if (call.Vectors.Count != texts.Count) throw new InvalidDataException("Embedding provider returned an unexpected number of vectors.");
                var elapsed = Stopwatch.GetElapsedTime(started);
                // Another attempt stored the batch first: this one's vectors are not needed.
                if (!run.Complete())
                {
                    Observe(executor, batch, call.Tokens, elapsed, false, "another executor stored the batch first");
                    return true;
                }
                Observe(executor, batch, call.Tokens, elapsed, true, null);
                executor.Record(texts.Count, elapsed);
                embedded = texts.Count;
                await results.Writer.WriteAsync(new BatchResult(batch, call), failed.Token);
                return true;
            }
            catch (Exception) when (run.Completed)
            {
                // The other attempt stored the batch (this one was cancelled, or failed meanwhile): nothing to release, the device keeps working.
                run.Ended();
                return true;
            }
            catch (OperationCanceledException)
            {
                if (run.Ended() == 0) Release(batch);
                return true;
            }
            catch (EmbeddingPausedException ex) when (OthersAlive(executor))
            {
                Observe(executor, batch, 0, Stopwatch.GetElapsedTime(started), false, ex.Message);
                TakeOut(executor, EmbeddingPoolDeviceStates.Paused, ex);
                return run.Ended() > 0 || run.Completed;
            }
            catch (Exception ex) when (ex is not InvalidDataException and not EmbeddingPausedException && OthersAlive(executor))
            {
                // A device of a pool failed (after the retry): the others take its work (or the other attempt of the batch finishes it).
                Observe(executor, batch, 0, Stopwatch.GetElapsedTime(started), false, ex.Message);
                TakeOut(executor, EmbeddingPoolDeviceStates.Failed, ex);
                return run.Ended() > 0 || run.Completed;
            }
            catch (EmbeddingPausedException ex)
            {
                // Not a failure: the provider waits for its device; stop handing out work and keep what was computed.
                if (run.Ended() == 0) Release(batch);
                if (Interlocked.CompareExchange(ref pausedReason, ex.Message, null) is null)
                {
                    logger.LogInformation("Embedding of {Project} paused by the provider: {Reason}", projectId, ex.Message);
                    paused.Cancel();
                }
            }
            catch (Exception ex)
            {
                if (run.Ended() == 0) Release(batch);
                if (executors.Count > 1 && ex is not InvalidDataException)
                {
                    // The last device of a pool failed: the stage fails with every device's reason.
                    Observe(executor, batch, 0, Stopwatch.GetElapsedTime(started), false, ex.Message);
                    TakeOut(executor, EmbeddingPoolDeviceStates.Failed, ex);
                    Fail(EveryDeviceFailed());
                }
                else Fail(ex);
            }
            finally
            {
                meter.End(embedded);
                executor.Return(slot, embedded);
                SlotFreed();
            }
            return true;
        }

        /// <summary>
        /// Work stealing at the end of the stage (the scheduler's plan asks for it): no batch waits any more, but slow executors still compute
        /// their last batches. A free executor that finishes such a batch much sooner computes it as well; the first result is stored and the
        /// other attempt cancelled, so the stage ends with the fast devices instead of waiting for the slowest one.
        /// </summary>
        private async Task StealTailAsync(List<Task> running, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                var signal = Volatile.Read(ref slotFreed).Task;
                var open = runs.Values.Where(r => !r.Completed && r.Attempts == 1).ToList();
                if (open.Count == 0 && runs.IsEmpty) return;
                foreach (var thief in executors.Where(e => e.Alive && e.InFlight == 0 && e.Rate is > 0).OrderByDescending(e => e.Rate!.Value / e.Max))
                {
                    var perSlot = thief.Rate!.Value / thief.Max;
                    var victim = open.Where(r => !ReferenceEquals(r.Owner, thief) && r.Attempts == 1 && !r.Completed)
                        .Select(r => (Run: r, Left: r.SecondsLeft(), Mine: r.Texts.Count / perSlot))
                        // Worth it: the thief would finish well before the batch's owner (owner's speed unknown: it has run three times longer already).
                        .Where(c => c.Left is { } left ? left > 1.5 * c.Mine && c.Mine > 0 : c.Run.Elapsed > Math.Max(1, 3 * c.Mine))
                        .OrderByDescending(c => c.Left ?? c.Run.Elapsed).Select(c => c.Run).FirstOrDefault();
                    if (victim is null || !victim.Steal(thief)) continue;
                    if (!thief.TryTake(out var slot))
                    {
                        victim.Ended();
                        continue;
                    }
                    Interlocked.Increment(ref steals);
                    logger.LogDebug("Embedding of {Project}: {Thief} also computes a batch of {Count} texts that {Owner} is still computing", projectId,
                        thief.Executor.Id, victim.Texts.Count, victim.Owner.Executor.Id);
                    running.Add(RunAttemptsAsync(victim, thief, slot, token));
                    open.Remove(victim);
                }
                await Task.WhenAny(signal, Task.Delay(TimeSpan.FromMilliseconds(200), token));
            }
        }

        /// <summary>A batch with its attempts (the first run and at most one steal): the first that computes it stores it.</summary>
        private sealed class BatchRun
        {
            private readonly CancellationTokenSource cancel;
            private int completed;
            private int active = 1;
            private int attempts = 1;
            private long started = Stopwatch.GetTimestamp();

            public BatchRun(WorkBatch batch, ExecutorState owner, CancellationToken stage)
            {
                Batch = batch;
                Owner = owner;
                Texts = batch.Items.Select(i => i.Text).ToList();
                cancel = CancellationTokenSource.CreateLinkedTokenSource(stage);
            }

            public WorkBatch Batch { get; }
            public List<string> Texts { get; }
            public ExecutorState Owner { get; private set; }
            public CancellationToken Token => cancel.Token;
            public bool Completed => Volatile.Read(ref completed) == 1;
            public int Attempts => Volatile.Read(ref attempts);
            public double Elapsed => Stopwatch.GetElapsedTime(Volatile.Read(ref started)).TotalSeconds;

            /// <summary>Seconds the owner still needs (its per-slot speed against the time it ran; null: its speed is unknown).</summary>
            public double? SecondsLeft() => Owner.Rate is { } rate && rate > 0 ? Math.Max(0, Texts.Count / (rate / Owner.Max) - Elapsed) : null;

            /// <summary>A rerouted attempt on another executor.</summary>
            public void Begin(ExecutorState executor)
            {
                Owner = executor;
                Interlocked.Increment(ref active);
                Volatile.Write(ref started, Stopwatch.GetTimestamp());
            }

            /// <summary>A second attempt on <paramref name="thief"/> (once per batch).</summary>
            public bool Steal(ExecutorState thief)
            {
                if (Interlocked.CompareExchange(ref attempts, 2, 1) != 1 || Completed) return false;
                Interlocked.Increment(ref active);
                return true;
            }

            /// <summary>This attempt computed the batch first (true: store it, the other attempt is cancelled).</summary>
            public bool Complete()
            {
                if (Interlocked.CompareExchange(ref completed, 1, 0) != 0)
                {
                    Ended();
                    return false;
                }
                if (Attempts > 1) cancel.Cancel();
                Ended();
                return true;
            }

            /// <summary>An attempt ended without storing; the attempts still running.</summary>
            public int Ended() => Interlocked.Decrement(ref active);

            /// <summary>No attempt runs any more (the run can be forgotten).</summary>
            public bool Finished()
            {
                if (Volatile.Read(ref active) > 0) return false;
                cancel.Dispose();
                return true;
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
            var counts = new List<(string TextHash, int Tokens)>();
            long pendingTokens = 0;
            await foreach (var result in results.Reader.ReadAllAsync(token))
            {
                for (var i = 0; i < result.Batch.Items.Count; i++)
                {
                    pairs.Add((result.Batch.Items[i].TextHash, result.Call.Vectors[i]));
                    if (result.Call.TextTokens?[i] is { } counted) counts.Add((result.Batch.Items[i].TextHash, counted));
                }
                pendingTokens += result.Call.Tokens;
                // Batched transactions: write when enough vectors are collected or nothing else is waiting right now.
                if (pairs.Count < options.VectorWriteBatch && results.Reader.Count > 0) continue;
                await FlushAsync(pairs, counts, pendingTokens, token);
                pendingTokens = 0;
            }
            if (pairs.Count > 0) await FlushAsync(pairs, counts, pendingTokens, token);
        }

        private async Task FlushAsync(List<(string TextHash, float[] Vector)> pairs, List<(string TextHash, int Tokens)> counts, long batchTokens,
            CancellationToken token)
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
            if (counts.Count > 0) await writer.StoreEmbeddingTokenCountsAsync(projectId, provider.ModelKey, counts.ToList(), token);
            counts.Clear();
            var total = Interlocked.Add(ref done, pairs.Count);
            Interlocked.Add(ref tokens, batchTokens);
            context.Embed.Add(pairs.Count);
            // A page read before this commit still lists these texts: noted for it before they leave flight.
            var reading = Volatile.Read(ref storedWhileReading);
            foreach (var (hash, _) in pairs)
            {
                reading?.TryAdd(hash, 0);
                inFlight.TryRemove(hash, out _);
            }
            pairs.Clear();
            Interlocked.Exchange(ref stored, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
            var known = context.Embed.Total ?? total;
            if (total > known) context.Embed.SetTotal(total);
            context.OnProgress?.Invoke((int)Math.Min(int.MaxValue, total), (int)Math.Min(int.MaxValue, Math.Max(known, total)));
        }
    }
}
