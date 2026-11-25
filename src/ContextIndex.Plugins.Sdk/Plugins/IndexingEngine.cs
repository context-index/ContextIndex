using System.Text.RegularExpressions;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// Version and limits of the <c>indexing-engine</c> extension point (docs/PLUGIN-SDK.md, "Indexing engine"). A contribution declares the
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
    /// <summary>Version of the indexing-engine contract this SDK defines.</summary>
    public const int Version = 1;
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
    long? FreeDeviceMemoryBytes);

/// <param name="PendingTexts">Texts known to be pending when the stage started (more may come while files are still being stored).</param>
public sealed record EmbeddingScheduleRequest(string ProjectId, string ModelKey, long PendingTexts, int DefaultBatchSize, IndexingResourceSnapshot Resources);

/// <summary>A scheduler's plan for one embedding stage; null values keep the host's automatic choice. Values are clamped to the API limits.</summary>
public sealed record EmbeddingSchedulePlan
{
    public int? BatchSize { get; init; }
    public int? QueueDepth { get; init; }
    /// <summary>Batches in flight per executor id (missing ids keep their capacity).</summary>
    public IReadOnlyDictionary<string, int>? MaxConcurrentBatches { get; init; }

    public static EmbeddingSchedulePlan Automatic { get; } = new();
}

/// <param name="Texts">Texts in the batch.</param>
/// <param name="Characters">Characters of the batch (a cost estimate: batches are sorted by length).</param>
/// <param name="Executors">Executors with a free slot now (route to one of them).</param>
public sealed record EmbeddingBatchRoutingRequest(int Texts, long Characters, IReadOnlyList<EmbeddingExecutorInfo> Executors);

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
