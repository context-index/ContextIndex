// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// Version and limits of the <c>indexing-engine</c> extension point (docs/PLUGINS.md, "Indexing engine"). A contribution declares the
/// contract version it was built for (<see cref="IEmbeddingWorkScheduler.ContractVersion"/>, <see cref="IIndexingProgressObserver.ContractVersion"/>);
/// the host accepts 1 up to <see cref="Version"/>. The contract only grows by new optional members within a version.
/// </summary>
/// <remarks>
/// ContextIndex keeps the indexing runtime: the pipeline, the single writer per project database, the vectors' consistency, checkpoints and
/// the audit stay in the host. A plugin decides how embedding work is distributed over the executors the host created (devices, replicas,
/// sessions) and observes progress; it never writes to the index. Placement of embedding models on devices is a separate extension point.
/// </remarks>
public static class IndexingEngineApi
{
    /// <summary>
    /// Version of the indexing-engine contract this SDK defines. 2: device pools (<see cref="IEmbeddingDevicePoolScheduler"/>), batch outcomes
    /// (<see cref="IEmbeddingBatchObserver"/>), holding a batch for a faster executor (<see cref="HoldRoute"/>) and the richer routing request.
    /// </summary>
    public const int Version = 2;
    /// <summary>The contract version that added device pools.</summary>
    public const int DevicePoolsVersion = 2;
    /// <summary>Devices one embedding device pool may use.</summary>
    public const int MaxPoolDevices = 8;
    /// <summary>Sessions per device a device pool plan may ask for.</summary>
    public const int MaxPoolSessionsPerDevice = 8;
    /// <summary>
    /// A <see cref="IEmbeddingWorkScheduler.Route"/> result (contract 2): start the batch on none of the free executors now; the host waits
    /// until a busy executor frees a slot (at most <see cref="MaxHold"/>) and asks again. Without a busy executor the host ignores it.
    /// </summary>
    public const string HoldRoute = "@hold";
    /// <summary>How long the host holds one batch at most before it starts it on a free executor of its own choice.</summary>
    public static readonly TimeSpan MaxHold = TimeSpan.FromSeconds(2);
    /// <summary>How long <see cref="IEmbeddingWorkScheduler.Plan"/> or a routing or observer call may take before the host ignores it.</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromMilliseconds(250);
    /// <summary>Upper bound of the batch size and queue depth a plan may ask for.</summary>
    public const int MaxBatchSize = 1024;
    public const int MaxQueueDepth = 64;
    /// <summary>Upper bound of the batches one executor may have in flight.</summary>
    public const int MaxConcurrentBatchesPerExecutor = 16;
    /// <summary>The id of the built-in scheduler (one queue, least-loaded executor first).</summary>
    public const string DefaultSchedulerId = "core.default";

    /// <summary>A scheduler id: 1-80 lower-case letters and digits separated by '.', '-' or '/', e.g. <c>acme.indexing/multi-gpu</c>.</summary>
    public static bool IsValidSchedulerId(string? id) => id is { Length: >= 1 and <= 80 } && IdPattern.IsMatch(id);

    private static readonly Regex IdPattern = new("^[a-z0-9]+([./-][a-z0-9]+)*$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
}

/// <summary>
/// Distributes the embedding batches of an indexing run over the host's executors (a plugin's scheduler: several GPUs,
/// replicas, weighted by measured speed). Registered with the <c>indexing-engine</c> capability
/// (<see cref="IPluginRegistration.AddEmbeddingWorkScheduler"/>) and selected by an administrator (setting EmbeddingScheduler). The host calls
/// <see cref="Plan"/> once per embedding stage and <see cref="Route"/> for every batch, each with <see cref="IndexingEngineApi.CallTimeout"/>;
/// a missing, unlicensed (licence check registered and status not usable), slow or failing scheduler falls back to the built-in queue (audited).
/// Implementations must be thread-safe, side-effect free and must not keep the request objects. Throw <see cref="PluginWorkRefusedException"/>
/// without a valid licence.
/// </summary>
public interface IEmbeddingWorkScheduler
{
    /// <summary>Stable id (<see cref="IndexingEngineApi.IsValidSchedulerId"/>), stored in the settings.</summary>
    string Id { get; }

    /// <summary>Name shown in the settings.</summary>
    string DisplayName { get; }

    /// <summary>The <see cref="IndexingEngineApi.Version"/> the scheduler was built with (return the constant).</summary>
    int ContractVersion { get; }

    /// <summary>Batch size, prefetch depth and per-executor concurrency for one embedding stage (null fields: the host's automatic values).</summary>
    EmbeddingSchedulePlan Plan(EmbeddingScheduleRequest request);

    /// <summary>The executor (<see cref="EmbeddingExecutorInfo.Id"/>) for the next batch, or null for the host's choice (the least loaded one).</summary>
    string? Route(EmbeddingBatchRoutingRequest request);
}

/// <summary>
/// Optional (indexing-engine contract 2): a scheduler that runs the embedding stage on several devices at once - any combination of the CPU,
/// GPUs and NPUs the host discovered. When it is the configured scheduler (and its plugin is licensed) and the embedding provider can open a
/// device pool (the local ONNX runtime), the host calls <see cref="PlanDevices"/> once per embedding stage with the candidate devices, opens
/// one executor per chosen device (with its own sessions), and routes the stage's batches over them with <see cref="IEmbeddingWorkScheduler.Route"/>.
/// <para>
/// The host keeps the vector space: before a device gets work its probe vectors are compared with those of the vector space's reference
/// device; a device below the consistency threshold is refused whatever the plan says (<see cref="EmbeddingDevicePool.Refused"/>). A device
/// that fails while it works is taken out of the pool and its batch rerouted to the others; the stage fails only when no device is left.
/// Return null (or a plan without devices) to keep the host's single placement. Called with <see cref="IndexingEngineApi.CallTimeout"/>.
/// </para>
/// </summary>
public interface IEmbeddingDevicePoolScheduler : IEmbeddingWorkScheduler
{
    /// <summary>The devices of one embedding stage (null or none: the host's single placement). Throw <see cref="PluginWorkRefusedException"/> without a licence.</summary>
    EmbeddingDevicePoolPlan? PlanDevices(EmbeddingDevicePoolRequest request);

    /// <summary>The host opened the pool: the executors it created per device and the devices it refused (once per stage, time-limited).</summary>
    void PoolOpened(EmbeddingDevicePool pool)
    {
    }
}

/// <summary>Optional (indexing-engine contract 2): the outcome of every embedding batch, for schedulers that adapt to the measured speed.</summary>
public interface IEmbeddingBatchObserver
{
    /// <summary>A batch finished (or failed) on an executor. Called off the pipeline's threads; must be fast and thread-safe.</summary>
    void OnBatchCompleted(EmbeddingBatchCompletion completion);
}

/// <summary>Device kinds of <see cref="EmbeddingPoolDevice.Kind"/>.</summary>
public static class EmbeddingPoolDeviceKinds
{
    public const string Cpu = "cpu";
    public const string Gpu = "gpu";
    public const string Npu = "npu";
}

/// <summary>A device the host can open for a device pool.</summary>
/// <param name="Id">Stable device id (the vector-space device id): <c>cpu</c>, or <c>gpu:</c> and the device's stable id (GPUs and NPUs).</param>
/// <param name="Kind"><see cref="EmbeddingPoolDeviceKinds"/>.</param>
public sealed record EmbeddingPoolDevice(string Id, string Kind, string Name)
{
    /// <summary>NVIDIA, AMD, Intel, Apple, Qualcomm (null: unknown, or the CPU).</summary>
    public string? Vendor { get; init; }
    /// <summary>An integrated GPU (it shares the system memory and takes small batches).</summary>
    public bool Integrated { get; init; }
    /// <summary>Memory the model may use on the device (null: unknown).</summary>
    public long? MemoryBytes { get; init; }
    /// <summary>The model can run there now (false: <see cref="UnusableReason"/> says why).</summary>
    public bool Usable { get; init; } = true;
    public string? UnusableReason { get; init; }
    /// <summary>A risk of using the device (English; e.g. an integrated GPU's timeout), shown next to it; the device stays usable.</summary>
    public string? Warning { get; init; }
    /// <summary>Sessions the host would open on the device (sized by its memory; the CPU shares one session between its threads).</summary>
    public int DefaultSessions { get; init; } = 1;
    /// <summary>The CPU: the worker threads the host would use (null for other devices).</summary>
    public int? DefaultThreads { get; init; }
    /// <summary>The device made the vector space (its vectors are the reference).</summary>
    public bool Reference { get; init; }
    /// <summary>Minimum cosine of the device's probe vectors against the reference device's (null: not measured yet; measured when the pool opens).</summary>
    public double? MinCosine { get; init; }
    /// <summary>Whether the device's vectors match the vector space (null: not measured yet).</summary>
    public bool? Consistent { get; init; }
    /// <summary>Texts per second the model reached on the device before (null: never measured).</summary>
    public double? MeasuredTextsPerSecond { get; init; }
}

/// <summary>The input of <see cref="IEmbeddingDevicePoolScheduler.PlanDevices"/>.</summary>
public sealed record EmbeddingDevicePoolRequest(string ProjectId, string ModelKey, string Model, long PendingTexts, IReadOnlyList<EmbeddingPoolDevice> Devices)
{
    /// <summary>The model's precision (fp32, fp16, int8, q4; null: unknown).</summary>
    public string? Precision { get; init; }
    /// <summary>The administrators' device selection (null: all suitable devices).</summary>
    public IReadOnlyList<string>? SelectedDeviceIds { get; init; }
    /// <summary>The minimum cosine a device needs to share the vector space.</summary>
    public double ConsistencyThreshold { get; init; } = 0.999;
    public int LogicalProcessors { get; init; } = Environment.ProcessorCount;
    /// <summary>Indexing threads that may be busy at once (the CPU budget).</summary>
    public int CpuBudgetThreads { get; init; } = Environment.ProcessorCount;
    /// <summary>The batch size the host would use.</summary>
    public int DefaultBatchSize { get; init; }
    /// <summary>
    /// The texts the stage expects to embed in total (null: unknown; hosts before this member always leave it null). <see cref="PendingTexts"/>
    /// counts only the texts already stored when the stage starts; while the run's file stage still stores chunks (a full index embeds while
    /// it reads the files) that is a fraction of the work, often none. This adds the texts of the files the run has still to store, estimated
    /// from their sizes once the files are listed. Decide on the size of the stage with <c>PlannedTexts ?? PendingTexts</c>.
    /// </summary>
    public long? PlannedTexts { get; init; }
    /// <summary>
    /// The whole embedding stage's throughput the host measured for this model (<see cref="ModelKey"/>) per device set in earlier stages, kept
    /// across restarts: the provider's own placement alone (<see cref="EmbeddingDeviceSetRate.Single"/>) and every pool set it ran (null: the
    /// host does not measure them; hosts before this member always leave it null). A scheduler compares the sets with it instead of measuring
    /// them again in every new process.
    /// </summary>
    public IReadOnlyList<EmbeddingDeviceSetRate>? MeasuredSetRates { get; init; }
}

/// <summary>The measured throughput of a whole embedding stage on a device set (<see cref="EmbeddingDevicePoolRequest.MeasuredSetRates"/>).</summary>
/// <param name="DeviceIds">The set's devices (<see cref="EmbeddingPoolDevice.Id"/>, sorted ordinally); for <see cref="Single"/> the device of the
/// provider's own sessions when the host knows it, else empty.</param>
/// <param name="TextsPerSecond">Texts embedded over the stage's embedding time (moving average of the set's recent stages).</param>
public sealed record EmbeddingDeviceSetRate(IReadOnlyList<string> DeviceIds, double TextsPerSecond)
{
    /// <summary>The provider's own placement without a device pool (one device).</summary>
    public bool Single { get; init; }
    /// <summary>Stages the rate is averaged over.</summary>
    public int Stages { get; init; } = 1;
    /// <summary>Texts of the last measured stage.</summary>
    public long Texts { get; init; }
    /// <summary>When the last stage of the set was measured.</summary>
    public DateTimeOffset MeasuredAt { get; init; }
}

/// <summary>A scheduler's device pool for one embedding stage. Values are clamped to the API limits.</summary>
public sealed record EmbeddingDevicePoolPlan
{
    /// <summary>The devices to open (ids of the request's devices; at most <see cref="IndexingEngineApi.MaxPoolDevices"/>).</summary>
    public IReadOnlyList<EmbeddingPoolDeviceUse> Devices { get; init; } = [];
    /// <summary>Devices the scheduler leaves out, with the reason (shown to administrators).</summary>
    public IReadOnlyList<EmbeddingPoolDeviceRefusal> Refused { get; init; } = [];
    /// <summary>Batch size of the stage (null: the host's).</summary>
    public int? BatchSize { get; init; }
    /// <summary>A short note for administrators (at most 300 characters).</summary>
    public string? Note { get; init; }
}

/// <summary>One device of a pool plan.</summary>
/// <param name="Sessions">Sessions on the device (null: <see cref="EmbeddingPoolDevice.DefaultSessions"/>; an NPU runs one call at a time).</param>
/// <param name="Threads">The CPU: worker threads (null: the default).</param>
public sealed record EmbeddingPoolDeviceUse(string Id, int? Sessions = null, int? Threads = null);

/// <summary>A device left out of a pool, with the reason (English).</summary>
public sealed record EmbeddingPoolDeviceRefusal(string Id, string Reason);

/// <summary>The device pool the host opened: one executor per device that passed the consistency check, and the devices it refused.</summary>
public sealed record EmbeddingDevicePool(IReadOnlyList<EmbeddingExecutorInfo> Executors, IReadOnlyList<EmbeddingPoolDeviceRefusal> Refused);

/// <summary>The outcome of one batch (<see cref="IEmbeddingBatchObserver"/>).</summary>
/// <param name="Elapsed">Time the executor took for it (tokenizing and inference; not the wait in the queue).</param>
public sealed record EmbeddingBatchCompletion(string ExecutorId, int Texts, long Characters, long Tokens, TimeSpan Elapsed, bool Succeeded, string? Error = null);

/// <summary>Receives the progress of indexing runs (at most about once per second per run; called with <see cref="IndexingEngineApi.CallTimeout"/>).</summary>
public interface IIndexingProgressObserver
{
    /// <summary>The <see cref="IndexingEngineApi.Version"/> the observer was built with.</summary>
    int ContractVersion { get; }

    void OnProgress(IndexingProgressSnapshot snapshot);
}

/// <summary>A read-only snapshot of the resources the indexing run may use (the host's CPU budget and memory, and its embedding executors).</summary>
/// <param name="LogicalProcessors">Logical processors of the machine.</param>
/// <param name="CpuBudgetThreads">Indexing threads that may be busy at once (setting IndexingMaxCpuPercent).</param>
/// <param name="CpuBudgetPercent">The configured share in percent.</param>
/// <param name="AvailableMemoryBytes">Memory the process may still use (GC's view of the physical memory or container limit).</param>
/// <param name="Executors">The embedding executors of the stage.</param>
public sealed record IndexingResourceSnapshot(int LogicalProcessors, int CpuBudgetThreads, int CpuBudgetPercent, long AvailableMemoryBytes,
    IReadOnlyList<EmbeddingExecutorInfo> Executors);

/// <summary>An embedding executor as a scheduler sees it.</summary>
/// <param name="Id">Executor id (route by it).</param>
/// <param name="DeviceKind">cpu, gpu, remote or unknown.</param>
/// <param name="MaxConcurrentBatches">Batches it may have in flight.</param>
/// <param name="InFlight">Batches it computes now.</param>
/// <param name="TextsPerSecond">Measured throughput in this stage (null until measured).</param>
/// <param name="FreeDeviceMemoryBytes">Free device memory (null: unknown).</param>
public sealed record EmbeddingExecutorInfo(string Id, string DeviceKind, string? DeviceName, int MaxConcurrentBatches, int InFlight, double? TextsPerSecond,
    long? FreeDeviceMemoryBytes)
{
    /// <summary>The pool device the executor runs on (<see cref="EmbeddingPoolDevice.Id"/>; null outside a device pool).</summary>
    public string? DeviceId { get; init; }
    /// <summary>Texts the executor finished in this stage.</summary>
    public long CompletedTexts { get; init; }
}

/// <param name="PendingTexts">Texts known to be pending when the stage started (more may come while files are still being stored).</param>
public sealed record EmbeddingScheduleRequest(string ProjectId, string ModelKey, long PendingTexts, int DefaultBatchSize, IndexingResourceSnapshot Resources);

/// <summary>A scheduler's plan for one embedding stage; null values keep the host's automatic choice. Values are clamped to the API limits.</summary>
public sealed record EmbeddingSchedulePlan
{
    public int? BatchSize { get; init; }
    public int? QueueDepth { get; init; }
    /// <summary>Batches in flight per executor id (missing ids keep their capacity).</summary>
    public IReadOnlyDictionary<string, int>? MaxConcurrentBatches { get; init; }
    /// <summary>
    /// Contract 2: work stealing at the end of the stage. Once no batch waits any more, a free executor that is much faster computes a batch a
    /// slower executor is still computing; the first result is stored and the other attempt cancelled (storing is idempotent).
    /// </summary>
    public bool? StealTail { get; init; }
    /// <summary>
    /// Contract 2: texts per call at most per executor id (a slow device of a pool gets smaller batches than the stage's; a larger batch routed
    /// to it is split and its rest dispatched next). Values at or above the stage's batch size have no effect.
    /// </summary>
    public IReadOnlyDictionary<string, int>? MaxBatchTexts { get; init; }

    public static EmbeddingSchedulePlan Automatic { get; } = new();
}

/// <param name="Texts">Texts in the batch.</param>
/// <param name="Characters">Characters of the batch (a cost estimate: batches are sorted by length).</param>
/// <param name="Executors">Executors with a free slot now (route to one of them).</param>
public sealed record EmbeddingBatchRoutingRequest(int Texts, long Characters, IReadOnlyList<EmbeddingExecutorInfo> Executors)
{
    /// <summary>Every executor of the stage that still takes work, busy ones included (contract 2).</summary>
    public IReadOnlyList<EmbeddingExecutorInfo> AllExecutors { get; init; } = [];
    /// <summary>Texts waiting in the prepared batches behind this one (contract 2).</summary>
    public long QueuedTexts { get; init; }
    /// <summary>Texts of the stage not stored yet, this batch included (contract 2; null: unknown).</summary>
    public long? RemainingTexts { get; init; }
    /// <summary>How often the host held this batch already (<see cref="IndexingEngineApi.HoldRoute"/>; contract 2).</summary>
    public int Holds { get; init; }
}

/// <summary>Progress of a run for observers.</summary>
public sealed record IndexingProgressSnapshot(Guid RunId, string ProjectId, string Phase, DateTimeOffset StartedAt, IReadOnlyList<IndexingStageSnapshot> Stages);

/// <summary>One stage of <see cref="IndexingProgressSnapshot"/> (stage names: scan, parse, write, corpus, link, embed, vector-index).</summary>
public sealed record IndexingStageSnapshot(string Stage, string State, long Done, long? Total, double? PerSecond, double? EtaSeconds)
{
    /// <summary>The stage's workers with their own progress (parse workers; one per embedding executor session, including the executors a plugin's plan adds).</summary>
    public IReadOnlyList<IndexingWorkerSnapshot> Workers { get; init; } = [];
}

/// <summary>One worker of a stage (see <see cref="IndexingStageSnapshot.Workers"/>).</summary>
public sealed record IndexingWorkerSnapshot(string Id, string Label, string State, long Done, double? PerSecond, string? Current, string? Device);
