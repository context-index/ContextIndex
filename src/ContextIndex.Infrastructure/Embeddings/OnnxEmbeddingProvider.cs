// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Resources;
using System.Diagnostics;
using System.Globalization;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Npu;
using ContextIndex.Modules.Chat.Runtime;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Local, offline sentence-embedding inference with ONNX Runtime. Default model: multilingual-e5-small (int8-quantized,
/// 384 dimensions; German/English documentation, queries in many languages including French and Italian). No network access.
/// </summary>
/// <remarks>
/// <para>
/// CPU: every text is inferred on its own (batch size 1, no padding) and several texts run concurrently on one shared
/// session with single-threaded operators. Measured on CPU this is considerably faster than padded batches with
/// intra-operator threads: padding to the longest text of a batch wastes much of the work for chunks of very different
/// lengths, and the small matrices of one text do not parallelize well inside an operator. It also makes the vector of
/// a text independent of the other texts of a call (the int8 model quantizes activations dynamically per tensor, so with
/// padded batches the batch-mates influenced every vector) and reproducible across runs.
/// </para>
/// <para>
/// GPU (DirectML on Windows: the release archives and every Windows build unless made with <c>-p:ContextIndexDirectML=false</c>; CoreML on macOS
/// with Apple Silicon, not verified on real hardware yet): texts are sorted by length and run in padded batches of similar length on a pool of
/// sessions (<see cref="EmbeddingSessionPool"/>: 1-4 per GPU, <see cref="EmbeddingSessionPolicy"/>; several GPUs with an <c>embedding-placement</c>
/// plugin's replicas), so that the CPU prepares the next batch while the GPU computes. A device whose padded batches change a text's vector (int8
/// exports quantize activations per tensor; detected with the probe texts) gets one text per call. DirectML sessions load a graph adapted for
/// DirectML where needed (<see cref="OnnxGraphAdapter"/>). Where a model runs comes from <see cref="IEmbeddingDevicePlanner"/>: the administrators'
/// choice (automatic, the CPU or one GPU, by default or per profile) within the limits of <c>ContextIndex:Embeddings</c>. When DirectML is not part
/// of the build, no GPU is usable or the first inference fails, the provider falls back to the CPU and reports why in <see cref="Execution"/>.
/// When the planned placement changes, the next call loads the model on the new hardware; calls that still run finish on the old sessions,
/// which are disposed after them, and calls that wait for the model follow the newest placement (one load per change, never one per call).
/// </para>
/// <para>
/// Loading runs outside the provider's lock on the thread pool, one load at a time; the calls that need the model wait for it with their own
/// cancellation. An administrator's <see cref="CancelLoad"/> abandons the load at once: the waiting calls end with
/// <see cref="EmbeddingLoadCancelledException"/>, the load stops at its next step (ONNX Runtime cannot interrupt the creation of one
/// session), and whatever it created is disposed as soon as that returns, so its memory is released and the model stays not loaded.
/// </para>
/// <para>
/// Vector spaces: whenever the model loads, the vector-space guard (<see cref="EmbeddingVectorGuard"/>, from the planner) compares the device's
/// vectors of fixed probe texts with those of the device that made the profile's vectors. Devices with the same vectors (fp32 and fp16 models:
/// minimum cosine 0.99999 and better) embed seamlessly; for the others (4-bit and int8 models: 0.963 and 0.993) automatic keeps the original
/// device and a fallback follows the administrators' policy (<see cref="EmbeddingFallbackPolicies"/>): pause, continue and mark, or switch the
/// vector space. Passages refused by a pause throw <see cref="EmbeddingPausedException"/>; queries always run.
/// </para>
/// <para>
/// Model-specific behaviour comes from the catalog entry of the profile's model: the tokenizer type is read from
/// <c>tokenizer.json</c> (<see cref="EmbeddingTokenizer"/>), the pooling (mean, first token, last token or the model's own
/// <c>sentence_embedding</c> output) from <see cref="CatalogModel.Pooling"/>, followed by optional Matryoshka truncation and
/// L2 normalization (<see cref="EmbeddingPoolingMath"/>). Decoder exports with a key/value cache (Qwen3) get position ids and
/// empty past states; padded batches pad on the right, which leaves the real tokens of a causal model unchanged and keeps the
/// last real token at <c>length - 1</c>. Weights in external data files (<c>*.onnx_data</c>) next to <c>model.onnx</c> are loaded
/// by ONNX Runtime.
/// </para>
/// </remarks>
public sealed partial class OnnxEmbeddingProvider : ITokenCountingEmbeddingProvider, IResidentEmbeddingModel, IEmbeddingCapacity, IDisposable
{
    /// <summary>Padded tokens per GPU batch (texts × padded length).</summary>
    private const int GpuBatchTokens = 8192;
    private const int WebGpuBatchTokens = 2048;
    /// <summary>
    /// Smaller batches for integrated GPUs: one large batch can take longer than Windows' GPU timeout (TDR, 2 s) on them, which resets the
    /// device (measured on a Radeon 890M with the fp16 model).
    /// </summary>
    private const int IntegratedGpuBatchTokens = 2048;
    /// <summary>GPU batches are padded to a multiple of this length (fewer distinct shapes).</summary>
    private const int GpuLengthBucket = 16;
    /// <summary>Probe texts are cut to this many tokens (the same for every profile of a model, so probes compare).</summary>
    private const int ProbeTokens = 512;
    /// <summary>Passage calls with fewer texts are not measured (too short to tell the throughput).</summary>
    internal const int MinMeasuredInputs = 8;

    private readonly EmbeddingProfile profile;
    private readonly string modelDirectory;
    private readonly Lock loadLock = new();
    private readonly int parallelism;
    private readonly EmbeddingOptions options;
    private readonly IEmbeddingDevicePlanner planner;
    private readonly ILogger logger;
    /// <summary>The sessions of the current placement (null before loading and after a placement change).</summary>
    private LoadedSessions? current;
    /// <summary>The newest plan (with the planner version it was made for), read and replaced as one; null before the first call.</summary>
    private PlannedPlacement? planned;
    /// <summary>Orders the plan requests: a plan requested later replaces one requested earlier, never the other way round.</summary>
    private long planRequests;
    /// <summary>The GPU placement that failed during inference (device lost): the CPU is used for it until the planned placement changes.</summary>
    private string? lostPlacement;
    private string? lostDetail;
    private DateTimeOffset? lostAt;
    private readonly CatalogModel? catalogModel;
    private IEmbeddingTokenizer? tokenizer;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<InferenceSession, EmbeddingSessionMetadata> metadata = new();
    private string? loadError;
    private EmbeddingExecution execution = new();
    private bool loaded;
    private bool disposed;
    private readonly TimeProvider clock;
    /// <summary>When the last call began or ended, the placement the current sessions were loaded for, when, and the last unload (under the load lock).</summary>
    private DateTimeOffset? lastUsedAt;
    private DateTimeOffset? loadedAt;
    private EmbeddingDevicePlan? loadedPlan;
    private EmbeddingUnloadInfo? lastUnload;
    /// <summary>The load in progress (null when none; under the load lock).</summary>
    private PendingLoad? pending;
    /// <summary>A cancelled load whose session creation has not returned yet: released when it does (under the load lock).</summary>
    private PendingLoad? stopping;
    /// <summary>One load at a time (a load abandoned for another placement ends before the next one starts).</summary>
    private readonly SemaphoreSlim loadGate = new(1, 1);
    /// <summary>The cancellation of the load that runs now (read at its steps; loads never overlap).</summary>
    private readonly AsyncLocal<CancellationToken> loadToken = new();

    public OnnxEmbeddingProvider(EmbeddingProfile profile, string modelsDirectory) : this(profile, modelsDirectory, DefaultParallelism)
    {
    }

    /// <param name="profile">Embedding profile (model, prefixes, maximum input tokens).</param>
    /// <param name="modelsDirectory">Directory that contains one folder per installed model.</param>
    /// <param name="parallelism">Number of texts inferred concurrently on the CPU (each on one thread).</param>
    /// <param name="options">Hardware acceleration settings (default: <see cref="EmbeddingAcceleration.Auto"/>).</param>
    /// <param name="logger">Receives the chosen execution provider and fallback reasons.</param>
    /// <param name="planner">Where the model runs (default: <paramref name="options"/> alone, <see cref="ConfiguredEmbeddingDevicePlanner"/>).</param>
    /// <param name="time">The clock of the last use (the idle unload); default the system clock.</param>
    public OnnxEmbeddingProvider(EmbeddingProfile profile, string modelsDirectory, int parallelism, EmbeddingOptions? options = null, ILogger? logger = null,
        IEmbeddingDevicePlanner? planner = null, TimeProvider? time = null)
    {
        clock = time ?? TimeProvider.System;
        this.profile = profile;
        modelDirectory = Path.Combine(modelsDirectory, ModelCatalog.SafeDirectoryName(profile.Model));
        Dimensions = profile.Dimensions;
        // A model installed from Hugging Face is read from its manifest when another process installed it after this one started.
        catalogModel = ModelCatalog.Find(profile.Model) ?? HfEmbeddingManifest.TryRead(modelDirectory)?.ToCatalogModel();
        this.parallelism = Math.Max(1, parallelism);
        this.options = options ?? new EmbeddingOptions();
        this.planner = planner ?? new ConfiguredEmbeddingDevicePlanner(this.options);
        this.logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// One worker per physical core (assuming two hardware threads per core) is the measured optimum: more workers only
    /// add memory for concurrent activations without adding throughput.
    /// </summary>
    public static int DefaultParallelism => Math.Clamp(Environment.ProcessorCount / 2, 1, 16);

    public string ModelKey => profile.ModelKey;
    /// <summary>The profile's model id.</summary>
    public string Model => profile.Model;
    /// <summary>The profile the provider was made for.</summary>
    public EmbeddingProfile Profile => profile;
    public int Dimensions { get; private set; }
    public string ModelDirectory => modelDirectory;

    /// <summary>Where inference runs ("CPU (12 threads)", "DirectML (GPU 1: NVIDIA …)", or the CPU with the reason for a fallback).</summary>
    public string ExecutionStatus => Execution.Status;

    /// <summary>Where inference runs, with the reason of a fallback (structured; the hardware page shows it).</summary>
    public EmbeddingExecution Execution => Volatile.Read(ref execution);

    /// <summary>True when inference runs on the GPU.</summary>
    public bool UsesGpu => Volatile.Read(ref current)?.Pool is not null;

    /// <inheritdoc />
    public int MaxConcurrentCalls => Volatile.Read(ref current)?.Pool?.Count ?? 1;

    /// <inheritdoc />
    public bool OnGpu => UsesGpu;

    /// <inheritdoc />
    public int BatchTokens => Volatile.Read(ref current)?.Pool?.BatchTokens ?? 0;

    /// <summary>The vector-space state of the loaded sessions (null when not loaded or without a guard).</summary>
    public EmbeddingGuardState? GuardState => Volatile.Read(ref current)?.Guard;

    /// <summary>Enough texts per call to keep all workers (or the GPU) busy until the end of the call.</summary>
    public int PreferredBatchSize => Math.Clamp(parallelism * 16, 16, 256);

    public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        var required = catalogModel?.Files.Select(f => f.LocalName).ToArray() ?? [ModelCatalog.ModelFileName, ModelCatalog.TokenizerFileName];
        if (!required.All(f => File.Exists(Path.Combine(modelDirectory, f))))
        {
            return Task.FromResult(new EmbeddingAvailability(false,
                $"Model files for '{profile.Model}' are not installed. Download them under Administration › Embedding models " +
                $"or run 'contextindex models download {profile.Model}', or copy {string.Join(", ", required)} into {modelDirectory}."));
        }
        if (loadError is not null) return Task.FromResult(new EmbeddingAvailability(false, loadError));
        return Task.FromResult(new EmbeddingAvailability(true,
            !Volatile.Read(ref loaded) ? "Local ONNX model ready." : $"Local ONNX model ready ({ExecutionStatus})."));
    }

    /// <remarks>
    /// Thread-safe: concurrent calls (a search query while the indexer embeds passages) share the sessions and do not wait
    /// for each other on the CPU. Results are returned in input order.
    /// </remarks>
    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
        (await EmbedAllAsync(inputs, purpose, null, cancellationToken)).Vectors;

    /// <summary>
    /// <see cref="EmbedAsync"/> with the tokens the model received: the summed lengths of the token ids after truncation to the
    /// profile's maximum input tokens, special tokens included. The ids are computed for the inference anyway; nothing is tokenized twice.
    /// </summary>
    public async Task<EmbeddingCallResult> EmbedCountingTokensAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        var counts = purpose == EmbeddingPurpose.Passage ? new int?[inputs.Count] : null;
        var (vectors, tokens) = await EmbedAllAsync(inputs, purpose, counts, cancellationToken);
        return new EmbeddingCallResult(vectors, tokens, EmbeddingTokenSource.Tokenizer) { TextTokens = counts };
    }

    private async Task<(float[][] Vectors, long Tokens)> EmbedAllAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, int?[]? textTokens,
        CancellationToken cancellationToken)
    {
        if (inputs.Count == 0) return ([], 0);
        cancellationToken.ThrowIfCancellationRequested();
        using var query = purpose == EmbeddingPurpose.Query ? EmbeddingCalibrationActivity.BeginQuery() : null;
        var placement = await CurrentPlanAsync(cancellationToken);
        var sessions = await AcquireAsync(placement, cancellationToken);
        try
        {
            return await RunAsync(placement, sessions, inputs, purpose, textTokens, cancellationToken);
        }
        catch (OnnxRuntimeException ex) when (sessions.Pool is not null && !cancellationToken.IsCancellationRequested)
        {
            // The GPU failed during inference (driver reset, device removed, out of video memory): this call and the following ones use the CPU.
            GpuLost(sessions, ex.Message);
        }
        finally
        {
            Release(sessions);
        }
        var cpu = await AcquireAsync(placement, cancellationToken);
        try
        {
            return await RunAsync(placement, cpu, inputs, purpose, textTokens, cancellationToken);
        }
        finally
        {
            Release(cpu);
        }
    }

    /// <summary>
    /// <see cref="Run"/> for passages on a dedicated thread (<see cref="IndexingCpuBudget.RunDedicatedAsync{T}"/>): they wait for
    /// the indexing CPU budget per text and for their worker threads, which must never block a thread-pool thread (two processors: one budget
    /// thread, two pool threads to start with; blocked pool threads starve web requests and the asynchronous permit holders the call waits
    /// for). Queries (search, chat) are interactive, take no permit and run on the calling thread.
    /// </summary>
    private async Task<(float[][] Vectors, long Tokens)> RunAsync(EmbeddingDevicePlan placement, LoadedSessions sessions, IReadOnlyList<string> inputs,
        EmbeddingPurpose purpose, int?[]? textTokens, CancellationToken cancellationToken) =>
        purpose == EmbeddingPurpose.Passage
            ? await IndexingCpuBudget.RunDedicatedAsync(() => Run(placement, sessions, inputs, purpose, textTokens, cancellationToken), EmbeddingThreadName, cancellationToken)
            : Run(placement, sessions, inputs, purpose, textTokens, cancellationToken);

    internal const string EmbeddingThreadName = "ContextIndex embedding";

    /// <summary>
    /// One call on loaded sessions: passages are refused while the guard pauses them, and remembered for re-embedding when they are embedded on
    /// a fallback device under <see cref="EmbeddingFallbackPolicies.ContinueAndMark"/>.
    /// </summary>
    private (float[][] Vectors, long Tokens) Run(EmbeddingDevicePlan placement, LoadedSessions sessions, IReadOnlyList<string> inputs, EmbeddingPurpose purpose,
        int?[]? textTokens, CancellationToken cancellationToken)
    {
        if (purpose == EmbeddingPurpose.Passage && sessions.Guard is { Paused: true } paused) throw new EmbeddingPausedException(PausedMessage(paused));
        var started = Stopwatch.GetTimestamp();
        var result = EmbedAll(sessions, inputs, purpose, textTokens, cancellationToken);
        Measured(placement, sessions, purpose, inputs.Count, result.Tokens, started);
        if (sessions.CalibrationPlan is { } automatic) this.ScheduleCalibration(sessions, automatic, purpose, inputs);
        if (purpose == EmbeddingPurpose.Passage && sessions.Guard is { Action: EmbeddingGuardAction.ProceedAndMark })
            planner.Marks?.Add(profile.ModelKey, inputs.Select(EmbeddingText.Hash));
        return result;
    }

    private string PausedMessage(EmbeddingGuardState state) => state.Action == EmbeddingGuardAction.SwitchSpace
        ? EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.PausedSwitchingSpace, profile.Model, EmbeddingVectorSpaceService.Describe(state.Device, state.DeviceName))
        : state.Reason == EmbeddingGuardReasons.Drifted
        ? EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.PausedDrifted, EmbeddingVectorSpaceService.Describe(state.Device, state.DeviceName),
            EmbeddingVectorSpaceService.DescribeChange(state.Change), MinCosineText(state))
        : EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.PausedOtherVectors, EmbeddingVectorSpaceService.Describe(state.Device, state.DeviceName),
            EmbeddingVectorSpaceService.Describe(state.ReferenceDevice, state.ReferenceDeviceName), MinCosineText(state));

    private static string MinCosineText(EmbeddingGuardState state) =>
        state.MinCosine?.ToString("0.0000", CultureInfo.InvariantCulture) ?? EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NotMeasured);

    /// <summary>
    /// Reports the throughput of a passage call of at least <see cref="MinMeasuredInputs"/> texts (indexing) to the planner: one timestamp per
    /// call, nothing per text. Loading the model is not part of the time; queries (single texts, latency-bound) are not measured.
    /// </summary>
    private void Measured(EmbeddingDevicePlan placement, LoadedSessions sessions, EmbeddingPurpose purpose, int count, long tokens, long started)
    {
        if (purpose != EmbeddingPurpose.Passage || count < MinMeasuredInputs) return;
        var seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
        var gpu = sessions.Pool?.Replicas[0].Gpu;
        var threads = gpu is null ? Math.Min(parallelism, IndexingCpuBudget.MaxThreads) : 0;
        try
        {
            planner.Measured(profile, new EmbeddingSpeedSample(profile.Model, gpu, threads, count, tokens, seconds));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "The embedding speed of {Model} could not be recorded", profile.Model);
        }
    }

    private void GpuLost(LoadedSessions sessions, string detail)
    {
        lock (loadLock)
        {
            // A call on a retired generation may fail after a calibration switch or a new pin.
            // Its retry follows the current plan without marking the new generation as lost.
            if (!ReferenceEquals(this.current, sessions)) return;
            this.lostPlacement = sessions.Placement;
            this.lostDetail = detail;
            this.lostAt = this.clock.GetUtcNow();
            Retire(sessions);
            Volatile.Write(ref this.current, null);
            Volatile.Write(ref this.loaded, false);
        }
        logger.LogWarning("Embedding model {Model}: the GPU failed during embedding ({Reason}); using the CPU until the hardware choice changes.", profile.Model, detail);
    }

    /// <summary>The placement the sessions are loaded for: the planned one, or the CPU when that GPU was lost.</summary>
    private string EffectivePlacement(EmbeddingDevicePlan placement) =>
        placement.Gpu is not null && LoadIdentity(placement) == lostPlacement ? "cpu-after-" + lostPlacement : LoadIdentity(placement);

    private string LoadIdentity(EmbeddingDevicePlan placement) => placement.PlacementKey
        + (Calibrates(placement) ? "|auto:" + placement.Gpu!.StableId + ":" + placement.Gpu.DriverVersion : "");

    /// <summary>
    /// The placement for this call: planned again only when a choice or the detected hardware changed since the last plan. Plans only move
    /// forward: when a plan requested later was stored while this one was made (a slow request that read an older version), that newer plan is
    /// returned instead.
    /// </summary>
    private async ValueTask<EmbeddingDevicePlan> CurrentPlanAsync(CancellationToken cancellationToken)
    {
        var request = Interlocked.Increment(ref planRequests);
        var version = planner.Version;
        if (Volatile.Read(ref planned) is { } known && known.Version == version) return known.Plan;
        var next = await planner.PlanAsync(profile, cancellationToken);
        lock (loadLock)
        {
            if (planned is { } newer && newer.Request > request) return newer.Plan;
            // Another placement was chosen: a lost GPU may be tried again when it is chosen later.
            if (lostPlacement is not null && LoadIdentity(next) != lostPlacement) lostPlacement = lostDetail = null;
            Volatile.Write(ref planned, new PlannedPlacement(next, version, request));
        }
        return next;
    }

    /// <summary>A plan, the planner version it was made for, and the order of its request (<see cref="planRequests"/>).</summary>
    private sealed record PlannedPlacement(EmbeddingDevicePlan Plan, long Version, long Request);

    /// <summary>
    /// Moves a model whose passages are paused, or marked on a fallback device, back to the device of its vector space when that device is
    /// usable again: the planned placement is loaded on trial (a lost GPU after a minute, the chat models' memory admitted, a missing GPU
    /// detected again); when its passages may proceed, the current sessions are replaced. Returns true when it moved.
    /// </summary>
    public async Task<bool> TryResumeAsync(CancellationToken cancellationToken)
    {
        if (GuardState is not { Action: EmbeddingGuardAction.Pause or EmbeddingGuardAction.ProceedAndMark }) return false;
        var request = Interlocked.Increment(ref planRequests);
        var version = planner.Version;
        var placement = await planner.PlanAsync(profile, cancellationToken);
        lock (loadLock)
        {
            if (disposed || current is not { } sessions || sessions.Guard is not { Action: EmbeddingGuardAction.Pause or EmbeddingGuardAction.ProceedAndMark }) return false;
            if (sessions.Users > 0) return false;
            // A newer plan was made meanwhile: the next call follows that one.
            if (planned is { } newer && newer.Request > request) return false;
            // A GPU lost during inference is tried again after a minute.
            if (lostPlacement is not null && lostAt is { } at && clock.GetUtcNow() - at < TimeSpan.FromMinutes(1)) return false;
            var previousLost = (lostPlacement, lostDetail, lostAt);
            lostPlacement = lostDetail = null;
            LoadedSessions trial;
            try
            {
                trial = Load(placement);
            }
            catch (InvalidOperationException)
            {
                (lostPlacement, lostDetail, lostAt) = previousLost;
                return false;
            }
            if (trial.Guard is not { Action: EmbeddingGuardAction.Proceed })
            {
                trial.DisposeSessions();
                (lostPlacement, lostDetail, lostAt) = previousLost;
                // The state of the sessions in use stays as it was.
                Volatile.Write(ref execution, sessions.Execution);
                return false;
            }
            Retire(sessions);
            Volatile.Write(ref current, trial);
            Volatile.Write(ref loaded, true);
            loadedAt = clock.GetUtcNow();
            loadedPlan = placement;
            Volatile.Write(ref planned, new PlannedPlacement(placement, version, request));
            return true;
        }
    }

    /// <summary>
    /// The spot check of the loaded model (periodic, or an administrator's): the probe texts are embedded again on the device it runs on, with
    /// the sessions it uses, and compared with the vectors its space holds (<see cref="EmbeddingVectorGuard.SpotCheck"/>). Below the threshold
    /// the fallback policy applies to the current sessions (paused, marking or switching), and the planner audits and notifies. Null when the
    /// model is not loaded, has no guard, or the probe texts could not be embedded.
    /// </summary>
    public EmbeddingGuardVerdict? SpotCheck(string trigger = EmbeddingVectorCheckTriggers.SpotCheck)
    {
        if (planner.Guard is not { } guard) return null;
        LoadedSessions sessions;
        lock (loadLock)
        {
            if (disposed || current is not { } loadedSessions) return null;
            sessions = loadedSessions;
            sessions.Users++;
        }
        try
        {
            var device = sessions.Pool is { } pool ? EmbeddingDevices.Of(pool.Replicas[0].Gpu) : EmbeddingDevices.Cpu;
            var name = sessions.Pool?.Replicas[0].Gpu.Name;
            if (MeasureProbe(sessions, Path.Combine(modelDirectory, ModelCatalog.ModelFileName), device) is not { } probe) return null;
            var verdict = guard.SpotCheck(profile, probe, name, trigger);
            var state = sessions.Guard ?? new EmbeddingGuardState { Device = device, DeviceName = name, ReferenceDevice = verdict.ReferenceDevice };
            if (verdict.Action != EmbeddingGuardAction.Proceed)
            {
                lock (loadLock)
                {
                    sessions.Guard = state = state with
                    {
                        Action = verdict.Action, Reason = verdict.Reason, Policy = verdict.Policy, MinCosine = verdict.MinCosine, Since = clock.GetUtcNow(),
                        Change = verdict.Change,
                    };
                }
                logger.LogWarning("Embedding model {Model} ({Key}): the spot check on {Device} found other vectors than its space holds (min cosine {Cosine}): {Action}.",
                    profile.Model, profile.ModelKey, device, verdict.MinCosine?.ToString("0.000000", CultureInfo.InvariantCulture) ?? "-", verdict.Action);
            }
            var placement = Volatile.Read(ref planned)?.Plan ?? new EmbeddingDevicePlan { Choice = EmbeddingDeviceChoices.Auto };
            SafePlanner(() => planner.GuardDecided(profile, placement, verdict, state));
            return verdict;
        }
        finally
        {
            Release(sessions);
        }
    }

    /// <summary>Above the longest input (<see cref="EmbeddingText.MaxCharacters"/> characters and a prefix): counting is never truncated.</summary>
    private const int CountingLimit = 1 << 16;

    /// <summary>
    /// The tokens of the chunk text in <paramref name="input"/> alone: the ids of the whole input (already computed, unless the model's limit cut
    /// them) minus those of its title and heading line, so that prefix, header and special tokens cancel out. Null for an input that is not a
    /// composed chunk text.
    /// </summary>
    internal static int? ChunkTextTokens(IEmbeddingTokenizer tokenizer, string input, int[] ids, string prefix, int maxTokens)
    {
        if (EmbeddingText.HeaderOf(input) is not { } header) return null;
        var total = ids.Length < maxTokens ? ids.Length : tokenizer.Encode(prefix + input, CountingLimit).Length;
        return Math.Max(0, total - tokenizer.Encode(prefix + header, CountingLimit).Length);
    }

    private (float[][] Vectors, long Tokens) EmbedAll(LoadedSessions sessions, IReadOnlyList<string> inputs, EmbeddingPurpose purpose, int?[]? textTokens,
        CancellationToken cancellationToken)
    {
        var prefix = (purpose == EmbeddingPurpose.Query ? profile.QueryPrefix : profile.PassagePrefix) ?? "";
        var maxTokens = Math.Clamp(profile.MaxInputTokens, 16, catalogModel?.MaxTokens ?? 8192);
        if (sessions.Pool is { } pool) return EmbedOnGpu(pool, inputs, prefix, maxTokens, purpose, cancellationToken, textTokens: textTokens);
        return EmbedOnCpu(sessions.Cpu!, inputs, prefix, maxTokens, purpose, parallelism, cancellationToken, textTokens: textTokens);
    }

    /// <summary>
    /// The CPU path: one text per inference, <paramref name="threads"/> texts at once on one shared session (passages within the indexing CPU
    /// budget, one permit per text, at background priority).
    /// </summary>
    private (float[][] Vectors, long Tokens) EmbedOnCpu(LocalEmbeddingSession session, IReadOnlyList<string> inputs, string prefix, int maxTokens, EmbeddingPurpose purpose,
        int threads, CancellationToken cancellationToken, bool calibration = false, int?[]? textTokens = null)
    {
        var results = new float[inputs.Count][];
        long tokens = 0;
        if (inputs.Count == 1 || threads == 1)
        {
            for (var i = 0; i < inputs.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (purpose == EmbeddingPurpose.Passage)
                {
                    using (IndexingCpuBudget.Acquire(cancellationToken))
                    {
                        var ids = tokenizer!.Encode(prefix + inputs[i], maxTokens);
                        tokens += ids.Length;
                        if (textTokens is not null) textTokens[i] = ChunkTextTokens(tokenizer!, inputs[i], ids, prefix, maxTokens);
                        results[i] = EmbedOne(session, ids, stop: calibration ? cancellationToken : default);
                    }
                }
                else
                {
                    var ids = tokenizer!.Encode(prefix + inputs[i], maxTokens);
                    tokens += ids.Length;
                    results[i] = EmbedOne(session, ids, stop: calibration ? cancellationToken : default);
                }
            }
            return (results, tokens);
        }

        var encoded = new int[inputs.Count][];
        // Passages (indexing) share the process-wide indexing CPU budget; queries (search, chat) are interactive and unlimited.
        var passage = purpose == EmbeddingPurpose.Passage;
        // Passages: the indexing CPU budget (shared by all runs) and the Embedding CPU limit (with a project's override) both apply.
        var workers = passage ? ResourceLimits.CpuThreads(ResourceFeature.Embedding, Math.Min(threads, IndexingCpuBudget.MaxThreads), profile.Model) : threads;
        if (passage) IndexingCpuBudget.ParallelFor(inputs.Count, i =>
        {
            encoded[i] = tokenizer!.Encode(prefix + inputs[i], maxTokens);
            if (textTokens is not null) textTokens[i] = ChunkTextTokens(tokenizer!, inputs[i], encoded[i], prefix, maxTokens);
        }, cancellationToken, "ContextIndex tokenizer", workers);
        else RunParallel(() => Parallel.For(0, inputs.Count, new ParallelOptions { MaxDegreeOfParallelism = workers }, i => encoded[i] = tokenizer!.Encode(prefix + inputs[i], maxTokens)));
        foreach (var ids in encoded) tokens += ids.Length;
        // Longest texts first, so that the last texts of a call are short and all workers finish at about the same time.
        var order = Enumerable.Range(0, inputs.Count).OrderByDescending(i => encoded[i].Length).ToArray();
        var next = -1;
        var failed = 0;
        RunWorkers(Math.Min(workers, inputs.Count), lowPriority: passage, () =>
        {
            int position;
            try
            {
                while (!cancellationToken.IsCancellationRequested && Volatile.Read(ref failed) == 0 && (position = Interlocked.Increment(ref next)) < order.Length)
                {
                    var index = order[position];
                    if (passage)
                    {
                        // One permit per text: concurrent indexing runs together never exceed the budget.
                        using (IndexingCpuBudget.Acquire(cancellationToken)) results[index] = EmbedOne(session, encoded[index], stop: calibration ? cancellationToken : default);
                    }
                    else
                    {
                        results[index] = EmbedOne(session, encoded[index], stop: calibration ? cancellationToken : default);
                    }
                }
            }
            catch
            {
                Volatile.Write(ref failed, 1);
                throw;
            }
        });
        cancellationToken.ThrowIfCancellationRequested();
        return (results, tokens);
    }

    /// <summary>
    /// Length-sorted, padded batches over the session pool: each worker leases a free session per batch (concurrent calls share the pool, and a
    /// session never runs two batches at once). A batch-dependent device embeds its batches one text per call.
    /// </summary>
    /// <remarks>
    /// Resource limits: every batch is recorded as GPU work of the device (<see cref="GpuBudget"/>); passages (indexing, vector-space builds)
    /// wait before each batch until the device's busy share is within the Embedding GPU limit (with a project's override), and tokenize within
    /// the CPU budget at background priority. Queries (search) never wait.
    /// </remarks>
    private (float[][] Vectors, long Tokens) EmbedOnGpu(EmbeddingSessionPool pool, IReadOnlyList<string> inputs, string prefix, int maxTokens, EmbeddingPurpose purpose,
        CancellationToken cancellationToken, bool calibration = false, int?[]? textTokens = null)
    {
        var passage = purpose == EmbeddingPurpose.Passage;
        var encoded = new int[inputs.Count][];
        if (passage)
            IndexingCpuBudget.ParallelFor(inputs.Count, i =>
                {
                    encoded[i] = tokenizer!.Encode(prefix + inputs[i], maxTokens);
                    if (textTokens is not null) textTokens[i] = ChunkTextTokens(tokenizer!, inputs[i], encoded[i], prefix, maxTokens);
                }, cancellationToken, "ContextIndex tokenizer",
                ResourceLimits.CpuThreads(ResourceFeature.Embedding, parallelism, profile.Model));
        else
            RunParallel(() => Parallel.For(0, inputs.Count, new ParallelOptions { MaxDegreeOfParallelism = parallelism },
                i => encoded[i] = tokenizer!.Encode(prefix + inputs[i], maxTokens)));
        // One device for the whole pool (the usual case): wait for the limit before leasing a session, so a waiting batch never holds a session a
        // search query could use. Several devices: wait after the lease, for the leased session's device.
        var devices = pool.Replicas.Select(r => r.Gpu.DeviceRef).DistinctBy(d => d.Key).ToList();
        var single = devices.Count == 1 ? devices[0] : null;
        var budget = GpuBudget.Shared;
        var lengths = encoded.Select(e => e.Length).ToArray();
        // An NPU: calls of its compiled shapes (each text in the smallest shape that holds it).
        var batches = pool.Replicas[0].NpuShapes is { } shapes ? NpuShapes.Batches(lengths, shapes).Select(b => b.Indexes).ToList() : GpuBatches(lengths, pool.BatchTokens);
        var results = new float[inputs.Count][];
        var next = -1;
        // Passages wait for the GPU limit and for a free session: on dedicated threads (normal priority, the GPU is the bottleneck), never on
        // thread-pool threads.
        RunWorkers(Math.Min(pool.Count, batches.Count), lowPriority: calibration, () =>
        {
            int position;
            while (!cancellationToken.IsCancellationRequested && (position = Interlocked.Increment(ref next)) < batches.Count)
            {
                var batch = batches[position];
                if (passage && single is not null) budget.Wait(single, ResourceLimits.GpuPercent(ResourceFeature.Embedding, single, profile.Model), ResourceFeature.Embedding, cancellationToken);
                var lease = pool.Rent(cancellationToken);
                var device = single ?? lease.Replica.Gpu.DeviceRef;
                try
                {
                    if (passage && single is null) budget.Wait(device, ResourceLimits.GpuPercent(ResourceFeature.Embedding, device, profile.Model), ResourceFeature.Embedding, cancellationToken);
                    using var busy = budget.Busy(device, ResourceFeature.Embedding);
                    if (lease.Replica.BatchIndependent)
                    {
                        var vectors = EmbedOn(lease.Replica, lease.Session, batch.Select(i => encoded[i]).ToArray(), stop: calibration ? cancellationToken : default);
                        for (var k = 0; k < batch.Length; k++) results[batch[k]] = vectors[k];
                    }
                    else
                    {
                        foreach (var index in batch) results[index] = EmbedOn(lease.Replica, lease.Session, [encoded[index]], stop: calibration ? cancellationToken : default)[0];
                    }
                }
                finally
                {
                    pool.Return(lease);
                }
            }
        }, dedicated: passage);
        cancellationToken.ThrowIfCancellationRequested();
        // The real tokens of every text; the padding of a batch is masked and not counted.
        return (results, lengths.Sum(l => (long)l));
    }

    /// <summary>Groups text indexes (longest first) into batches of at most <paramref name="batchTokens"/> padded tokens.</summary>
    internal static List<int[]> GpuBatches(int[] lengths, int batchTokens = GpuBatchTokens)
    {
        var batches = new List<int[]>();
        var current = new List<int>();
        var padded = 0;
        foreach (var index in Enumerable.Range(0, lengths.Length).OrderByDescending(i => lengths[i]))
        {
            if (current.Count == 0) padded = PaddedLength(lengths[index]);
            else if ((current.Count + 1) * padded > batchTokens)
            {
                batches.Add([.. current]);
                current.Clear();
                padded = PaddedLength(lengths[index]);
            }
            current.Add(index);
        }
        if (current.Count > 0) batches.Add([.. current]);
        return batches;
    }

    private static int PaddedLength(int length) => (length + GpuLengthBucket - 1) / GpuLengthBucket * GpuLengthBucket;

    /// <summary>
    /// Runs <paramref name="count"/> CPU inference workers. Passage embedding (indexing) uses dedicated threads with
    /// below-normal priority: it still uses all idle CPU, but the operating system runs web requests, Blazor circuits and
    /// search queries first, and no thread-pool threads are blocked for minutes. Queries run on the thread pool at normal
    /// priority. <paramref name="dedicated"/> runs normal-priority workers on dedicated threads too (GPU passages, which wait for
    /// the GPU limit and a free session). The first failure is rethrown as itself.
    /// </summary>
    internal static void RunWorkers(int count, bool lowPriority, Action worker, bool dedicated = false)
    {
        if (!lowPriority && !dedicated)
        {
            RunParallel(() => Parallel.For(0, count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, count) }, _ => worker()));
            return;
        }
        Exception? failure = null;
        var threads = new Thread[count];
        for (var i = 0; i < count; i++)
        {
            threads[i] = new Thread(() =>
            {
                try { worker(); }
                catch (Exception ex) { Interlocked.CompareExchange(ref failure, ex, null); }
            })
            {
                IsBackground = true, Name = "ContextIndex embedding worker",
            };
            if (lowPriority) IndexingCpuBudget.TrySetBelowNormal(threads[i]);
            threads[i].Start();
        }
        foreach (var thread in threads) thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    /// <summary>Surfaces the first failure of a parallel loop as itself (callers report its message).</summary>
    internal static void RunParallel(Action loop)
    {
        try
        {
            loop();
        }
        catch (AggregateException ex) when (ex.InnerExceptions.Count > 0)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerExceptions[0]).Throw();
        }
    }

    /// <summary>
    /// Whether the GPU is tried for this model: never for <c>Cpu</c>, always for <c>DirectML</c>, and for <c>Auto</c> for every catalog model
    /// that runs well on a GPU (<see cref="EmbeddingModelTraits.AutomaticGpu"/>: all but int8 models).
    /// </summary>
    internal static bool ShouldTryGpu(EmbeddingAcceleration acceleration, string model) => acceleration switch
    {
        EmbeddingAcceleration.Cpu => false,
        EmbeddingAcceleration.DirectML => true,
        _ => EmbeddingHardwareResolver.TraitsOf(model)?.AutomaticGpu == true,
    };

    /// <summary>
    /// Adds the CoreML execution provider (macOS on Apple Silicon) to <paramref name="sessionOptions"/>: the ML Program format (fp16 and
    /// flexible input shapes) on all compute units (GPU, Neural Engine, CPU); operators CoreML cannot run stay on ONNX Runtime's CPU provider.
    /// Returns null on success, else the reason it is unavailable. Not verified on real hardware yet: every failure falls back to the CPU.
    /// </summary>
    internal static string? TryAddCoreMl(SessionOptions sessionOptions)
    {
        if (!OperatingSystem.IsMacOS()) return EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.CoreMlNeedsMacOs);
        try
        {
            sessionOptions.AppendExecutionProvider("CoreML", new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["ModelFormat"] = "MLProgram",
                ["MLComputeUnits"] = "ALL",
            });
            return null;
        }
        catch (EntryPointNotFoundException)
        {
            return EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.CoreMlMissing);
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or NotSupportedException or InvalidOperationException or ArgumentException)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// Adds the DirectML execution provider to <paramref name="sessionOptions"/>. Returns null on success, else the reason
    /// it is unavailable (not Windows, a build without DirectML, no usable adapter).
    /// </summary>
    internal static string? TryAddDirectML(SessionOptions sessionOptions, int deviceId)
    {
        if (!OperatingSystem.IsWindows()) return EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.DirectMlNeedsWindows);
        try
        {
            sessionOptions.AppendExecutionProvider_DML(deviceId);
            return null;
        }
        catch (EntryPointNotFoundException)
        {
            return EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.DirectMlMissing);
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or NotSupportedException or InvalidOperationException)
        {
            return ex.Message;
        }
    }

    /// <summary>
    /// The sessions of the newest placement, counted as in use until <see cref="Release"/>. When they are not loaded, one load runs on the
    /// thread pool (shared by every call that needs it) and this call waits for it with its own cancellation; a load an administrator
    /// cancelled ends the wait at once with <see cref="EmbeddingLoadCancelledException"/>.
    /// </summary>
    /// <remarks>
    /// Every call uses the newest plan (<see cref="planned"/>), not the one it was given (<paramref name="placement"/>, the newest when the call
    /// asked for it): a call planned before the placement changed joins the load of the new placement instead of abandoning it for the old one.
    /// Otherwise calls of two plans abandoned each other's loads in turn, and none completed while both waited. So a load is abandoned only
    /// when the placement changed after it started, and the calls make progress as soon as the plan stays for the time of one load. Sessions of
    /// an older placement are retired when the newer one is needed and disposed after the calls that run on them.
    /// </remarks>
    private async Task<LoadedSessions> AcquireAsync(EmbeddingDevicePlan placement, CancellationToken cancellationToken)
    {
        while (true)
        {
            PendingLoad load;
            PendingLoad? abandoned = null;
            lock (loadLock)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                if (planned is { } newest) placement = newest.Plan;
                var effective = EffectivePlacement(placement);
                if (current is { } existing && existing.Placement != effective)
                {
                    logger.LogInformation("Embedding model {Model}: the hardware changed ({From} → {To}); loading it again.", profile.Model, existing.Placement, effective);
                    Retire(existing);
                    Volatile.Write(ref current, null);
                    Volatile.Write(ref loaded, false);
                }
                if (current is { } ready)
                {
                    ready.Users++;
                    lastUsedAt = clock.GetUtcNow();
                    return ready;
                }
                if (pending is { } running && running.Placement != effective)
                {
                    // The plan changed while it loaded: that load is abandoned (released when it returns), this placement is loaded next.
                    abandoned = running;
                    pending = null;
                }
                if (pending is null)
                {
                    var next = new PendingLoad(effective, placement, clock.GetUtcNow(), Stopwatch.GetTimestamp());
                    pending = next;
                    next.Task = Task.Run(() => RunLoadAsync(next), CancellationToken.None);
                }
                load = pending;
            }
            if (abandoned is not null) TryCancel(abandoned.Cancel);
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, load.Cancel.Token);
            try
            {
                await load.Task!.WaitAsync(wait.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested && load.CancelledBy is { } by)
            {
                throw new EmbeddingLoadCancelledException(ServiceMessages.Format(ServiceMessages.EmbeddingLoadCancelled, profile.Model, by));
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // Abandoned for another placement: the next round waits for (or starts) that load.
            }
        }
    }

    /// <summary>
    /// The load itself, one at a time: the sessions become current unless the load was abandoned meanwhile (cancelled, another placement, the
    /// provider disposed); then everything it created is disposed at once, so its memory is released.
    /// </summary>
    private async Task<LoadedSessions> RunLoadAsync(PendingLoad load)
    {
        var token = load.Cancel.Token;
        try
        {
            await loadGate.WaitAsync(token);
        }
        catch (OperationCanceledException)
        {
            // Abandoned while an earlier load still ran: nothing was created.
            Released(load);
            throw;
        }
        try
        {
            token.ThrowIfCancellationRequested();
            LoadedSessions sessions;
            this.loadToken.Value = token;
            try
            {
                sessions = loadForTests is { } fake ? FakeLoad(fake, load) : Load(load.Plan);
            }
            finally
            {
                this.loadToken.Value = default;
            }
            var kept = false;
            lock (loadLock)
            {
                if (ReferenceEquals(pending, load) && !token.IsCancellationRequested && !disposed)
                {
                    Volatile.Write(ref current, sessions);
                    Volatile.Write(ref loaded, true);
                    loadedAt = clock.GetUtcNow();
                    loadedPlan = load.Plan;
                    pending = null;
                    kept = true;
                }
                else if (current is null) Volatile.Write(ref execution, new EmbeddingExecution());
            }
            if (kept) return sessions;
            sessions.DisposeSessions();
            throw new OperationCanceledException(token);
        }
        catch (OperationCanceledException)
        {
            Released(load);
            throw;
        }
        catch
        {
            lock (loadLock)
            {
                if (ReferenceEquals(pending, load)) pending = null;
            }
            throw;
        }
        finally
        {
            loadGate.Release();
        }
    }

    /// <summary>Replaces the ONNX Runtime part of a load in tests (null: the real load).</summary>
    private Action<EmbeddingDevicePlan, CancellationToken>? loadForTests;

    /// <summary>
    /// Test seam: loads run <paramref name="load"/> (with the load's cancellation) instead of creating ONNX Runtime sessions, so that the
    /// coordination of loads, placement changes and calls can be tested without a model. Such sessions cannot embed: use
    /// <see cref="AcquireForTestsAsync"/>.
    /// </summary>
    internal void LoadForTests(Action<EmbeddingDevicePlan, CancellationToken> load) => loadForTests = load;

    /// <summary>Test seam: plans and acquires the sessions like a call (without inference) and returns the placement they were loaded for.</summary>
    internal async Task<string> AcquireForTestsAsync(CancellationToken cancellationToken)
    {
        var sessions = await AcquireAsync(await CurrentPlanAsync(cancellationToken), cancellationToken);
        try
        {
            return sessions.Placement;
        }
        finally
        {
            Release(sessions);
        }
    }

    private LoadedSessions FakeLoad(Action<EmbeddingDevicePlan, CancellationToken> load, PendingLoad pendingLoad)
    {
        load(pendingLoad.Plan, this.loadToken.Value);
        return new LoadedSessions(pendingLoad.Placement);
    }

    /// <summary>An abandoned load has ended and released what it created.</summary>
    private void Released(PendingLoad load)
    {
        lock (loadLock)
        {
            if (ReferenceEquals(pending, load)) pending = null;
            if (ReferenceEquals(stopping, load)) stopping = null;
        }
        if (load.CancelledAt is { } at)
            logger.LogInformation("Embedding model {Model}: the cancelled load ended and released its memory {Ms} ms after the cancel.", profile.Model,
                (int)Stopwatch.GetElapsedTime(at).TotalMilliseconds);
    }

    private static void TryCancel(CancellationTokenSource source)
    {
        try { source.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    /// <summary>Throws when the load that runs now was abandoned (between the steps of a load; the creation of a GPU session cannot be stopped).</summary>
    private void LoadStep() => this.loadToken.Value.ThrowIfCancellationRequested();

    /// <summary>
    /// An administrator cancels the model's load in progress: the calls waiting for it end at once with
    /// <see cref="EmbeddingLoadCancelledException"/>, the load stops at its next step, and the sessions it created are disposed as soon as
    /// the running creation returns (<see cref="EmbeddingLoadCancel.Released"/> completes then). The next call loads the model again.
    /// Null when the model is not loading.
    /// </summary>
    public EmbeddingLoadCancel? CancelLoad(string actor)
    {
        PendingLoad? load;
        lock (loadLock)
        {
            load = pending;
            if (load is null) return null;
            load.CancelledBy = actor;
            load.CancelledAt = Stopwatch.GetTimestamp();
            pending = null;
            stopping = load;
        }
        TryCancel(load.Cancel);
        var task = load.Task ?? Task.CompletedTask;
        var released = task.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        logger.LogInformation("Embedding model {Model}: loading was cancelled by {Actor} after {Seconds:0.0} s.", profile.Model, actor,
            Stopwatch.GetElapsedTime(load.StartedTimestamp).TotalSeconds);
        return new EmbeddingLoadCancel(load.StartedAt, Stopwatch.GetElapsedTime(load.StartedTimestamp), released);
    }

    /// <summary>A load in progress: its placement, when it started, its cancellation, and who cancelled it.</summary>
    private sealed class PendingLoad(string placement, EmbeddingDevicePlan plan, DateTimeOffset startedAt, long startedTimestamp)
    {
        public string Placement { get; } = placement;
        public EmbeddingDevicePlan Plan { get; } = plan;
        public DateTimeOffset StartedAt { get; } = startedAt;
        public long StartedTimestamp { get; } = startedTimestamp;
        public CancellationTokenSource Cancel { get; } = new();
        public Task<LoadedSessions>? Task { get; set; }
        public string? CancelledBy { get; set; }
        public long? CancelledAt { get; set; }
    }

    private void Release(LoadedSessions sessions)
    {
        lock (loadLock)
        {
            if (ReferenceEquals(sessions, current)) lastUsedAt = clock.GetUtcNow();
            sessions.Users--;
            if (sessions.Retired && sessions.Users == 0) sessions.DisposeSessions();
        }
    }

    /// <summary>
    /// Sessions that are no longer current are disposed as soon as no call uses them. A device pool kept for the next indexing run on them is
    /// freed too (it would hold them).
    /// </summary>
    private void Retire(LoadedSessions sessions)
    {
        if (keptPool is { } kept && ReferenceEquals(kept.Own, sessions))
        {
            keptPool = null;
            _ = Task.Run(kept.Close);
        }
        sessions.Retired = true;
        sessions.CalibrationLifetime?.Cancel();
        if (sessions.Users == 0) sessions.DisposeSessions();
    }

    /// <summary>
    /// Loads the model for <paramref name="placement"/>: the GPU sessions (admitted next to the chat models), else the CPU session; then the
    /// vector-space guard decides about passages on that device (and automatic moves to the device of the vector space).
    /// </summary>
    private LoadedSessions Load(EmbeddingDevicePlan placement)
    {
        LoadedSessions? sessions = null;
        try
        {
            LoadStep();
            tokenizer = EmbeddingTokenizer.Load(Path.Join(modelDirectory, ModelCatalog.TokenizerFileName), options.EngineInference);
            var modelPath = Path.Combine(modelDirectory, ModelCatalog.ModelFileName);
            sessions = new LoadedSessions(EffectivePlacement(placement));
            var planned = placement;
            string? failure = null;
            var lost = placement.Gpu is not null && LoadIdentity(placement) == lostPlacement;
            var automatic = !lost && this.Calibrates(placement);
            var startOnCpu = automatic && !DefaultOnGpu(placement.Gpu!.Backend);
            // The GPU is shared with the chat models: when the ones loaded there need its memory, this model loads on the CPU (decided per load;
            // the sessions keep the planned key, so the next calls do not reload it until it is unloaded or the plan changes).
            if (placement.Gpu is not null && !lost && !startOnCpu)
            {
                var admitted = AdmitGpu(placement);
                if (admitted.Gpu is null)
                {
                    logger.LogInformation("Embedding model {Model}: {Reason} ({Detail}); loading it on the CPU.", profile.Model,
                        EmbeddingHardwareReasons.Describe(admitted.Reason), admitted.Detail);
                    failure = admitted.Detail;
                }
                placement = admitted;
            }
            LoadStep();
            var pool = placement.Gpu is not null && !lost && !startOnCpu ? TryLoadPool(modelPath, placement, out failure) : null;
            sessions.Pool = pool;
            if (pool is null) LoadCpu(sessions, modelPath);
            LoadStep();
            var reason = startOnCpu ? EmbeddingHardwareReasons.AutoCpu : Fallback(placement, lost, failure, pool is not null);
            var fallback = planned.Gpu is not null && pool is null && !startOnCpu;
            ApplyVectorGuard(sessions, modelPath, planned, fallback, ref reason);
            if (automatic && (startOnCpu || pool is not null) && sessions.Guard is not { Paused: true } &&
                reason != EmbeddingHardwareReasons.VectorSpace)
            {
                sessions.CalibrationPlan = placement;
            }
            LoadStep();
            var result = Describe(sessions, placement, reason, failure, lost) with
            {
                Calibration = sessions.CalibrationPlan is null ? null : EmbeddingCalibration.Pending(placement.Gpu!.Name),
            };
            sessions.Execution = result;
            Volatile.Write(ref execution, result);
            logger.LogInformation("Embedding model {Model} runs on {Execution}.", profile.Model, result.Status);
            planner.Loaded(profile, placement, result);
            loadError = null;
            return sessions;
        }
        catch (OperationCanceledException)
        {
            // Abandoned: whatever was created so far is released now.
            sessions?.DisposeSessions();
            throw;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            sessions?.DisposeSessions();
            loadError = $"Loading model '{profile.Model}' failed: {ex.Message}";
            throw new InvalidOperationException(loadError, ex);
        }
    }

    private bool ApplyVectorGuard(LoadedSessions sessions, string modelPath, EmbeddingDevicePlan planned, bool fallback, ref string? reason, bool trial = false)
    {
        var pool = sessions.Pool;
        if (planner.Guard is { } guard)
        {
            var device = pool is not null ? EmbeddingDevices.Of(pool.Replicas[0].Gpu) : EmbeddingDevices.Cpu;
            var name = pool?.Replicas[0].Gpu.Name;
            // The periodic spot check is due: the device's probe texts are embedded again now and compared with the space's vectors.
            var verdict = guard.Check(new EmbeddingGuardRequest(profile, planned, device, name, fallback, planner.AvailableDevices()),
                probeDevice => MeasureProbe(sessions, modelPath, probeDevice), remeasure: guard.SpotCheckDue(profile.ModelKey));
            if (trial && verdict.Action != EmbeddingGuardAction.Proceed) return false;
            if (verdict.Action == EmbeddingGuardAction.UseReference && SwitchToReference(sessions, modelPath, verdict) is { } moved)
            {
                device = moved.Device;
                name = moved.Name;
                reason = EmbeddingHardwareReasons.VectorSpace;
                verdict = verdict with { Action = EmbeddingGuardAction.Proceed };
            }
            else if (verdict.Action == EmbeddingGuardAction.UseReference)
            {
                // The reference device could not be loaded after all: a fallback the policy decides.
                verdict = guard.Check(new EmbeddingGuardRequest(profile, planned, device, name, true, planner.AvailableDevices()), probeDevice => MeasureProbe(sessions, modelPath, probeDevice));
            }
            if (sessions.Pool is { } loadedPool) DropInconsistentReplicas(guard, loadedPool, verdict, sessions, modelPath);
            if (sessions.Pool is { } measuredPool) RefreshBatchIndependence(guard, measuredPool, sessions);
            sessions.Guard = new EmbeddingGuardState
            {
                Action = verdict.Action, Reason = verdict.Reason, Policy = verdict.Policy, Device = device, DeviceName = name,
                ReferenceDevice = verdict.ReferenceDevice, ReferenceDeviceName = verdict.ReferenceDeviceName, MinCosine = verdict.MinCosine, Since = clock.GetUtcNow(),
                Driver = guard.Identities?.Driver(device), Change = verdict.Change,
            };
            if (verdict.Action != EmbeddingGuardAction.Proceed || verdict.Reason != EmbeddingGuardReasons.SameDevice)
                logger.Log(verdict.Action == EmbeddingGuardAction.Proceed ? LogLevel.Information : LogLevel.Warning,
                    "Embedding model {Model} ({Key}) on {Device}: vector space of {Reference}, {Reason}, min cosine {Cosine}: {Action}.", profile.Model, profile.ModelKey,
                    device, verdict.ReferenceDevice, verdict.Reason, verdict.MinCosine?.ToString("0.000000", CultureInfo.InvariantCulture) ?? "-", verdict.Action);
            SafePlanner(() => planner.GuardDecided(profile, planned, verdict, sessions.Guard));
        }
        return true;
    }

    private void LoadCpu(LoadedSessions sessions, string modelPath)
    {
        sessions.Pool?.Dispose();
        sessions.Pool = null;
        if (sessions.Cpu is not null) return;
        sessions.Cpu = CreateCpuSession(modelPath);
    }

    /// <summary>Why the model does not run on the planned GPU (null: it does, or the CPU was planned for a reason that is no fallback).</summary>
    private string? Fallback(EmbeddingDevicePlan placement, bool lost, string? failure, bool onGpu) =>
        onGpu ? placement.Reason
        : lost ? EmbeddingHardwareReasons.DeviceLost
        : placement.Reason == EmbeddingHardwareReasons.GpuChatMemory ? EmbeddingHardwareReasons.GpuChatMemory
        : failure is not null ? EmbeddingHardwareReasons.LoadFailed : placement.Reason;

    /// <summary>"CUDA", "TensorRT for RTX", "MIGraphX", "OpenVINO" for a pack's provider id.</summary>
    public static string ProviderLabel(string provider) => provider switch
    {
        "cuda" => "CUDA", "tensorrt-rtx" => "TensorRT for RTX", "tensorrt" => "TensorRT", "migraphx" => "MIGraphX", "openvino" => "OpenVINO", "rocm" => "ROCm",
        _ => provider,
    };

    private EmbeddingExecution Describe(LoadedSessions sessions, EmbeddingDevicePlan placement, string? reason, string? failure, bool lost)
    {
        var guardNote = sessions.Guard switch
        {
            { Action: EmbeddingGuardAction.Pause } => "; passages paused (vectors differ from the vector space's device)",
            { Action: EmbeddingGuardAction.SwitchSpace } => "; passages paused (switching the vector space)",
            { Action: EmbeddingGuardAction.ProceedAndMark } => "; passages marked for re-embedding on the vector space's device",
            _ => "",
        };
        if (sessions.Pool is { } pool)
        {
            var device = pool.Replicas[0].Gpu;
            var count = pool.Count;
            var extra = pool.Replicas.Count > 1 ? $" + {pool.Replicas.Count - 1} more GPU(s)" : "";
            return new EmbeddingExecution
            {
                Loaded = true, OnGpu = true, AdapterIndex = device.AdapterIndex, DeviceName = device.Name, Threads = parallelism, Reason = reason,
                Backend = pool.Replicas[0].Provider is null ? device.Backend : EmbeddingGpuBackend.ExecutionProvider,
                Provider = pool.Replicas[0].Provider, ProviderPack = pool.Replicas[0].Provider is null ? null : placement.ProviderPack, Sessions = count, BatchIndependent = pool.Replicas.All(r => r.BatchIndependent),
                Replicas = pool.Replicas.Skip(1).Select(r => r.Gpu.Name).ToList(),
                Status = (device.Backend == EmbeddingGpuBackend.CoreML ? $"CoreML ({device.Name})"
                          : device.Backend == EmbeddingGpuBackend.Npu ? $"NPU ({device.Name}; shapes {string.Join(", ", pool.Replicas[0].NpuShapes ?? [])})"
                          : pool.Replicas[0].Provider is { } provider ? $"{ProviderLabel(provider)} by {placement.ProviderPack ?? "an acceleration"} pack ({device.Name}{(device.AdapterIndex >= 0 ? $", GPU {device.AdapterIndex}" : "")})"
                          : $"{device.Backend} (GPU {device.AdapterIndex}: {device.Name})")
                         + $", {count} session{(count == 1 ? "" : "s")}{extra}"
                         + (pool.Replicas.Any(r => !r.BatchIndependent) ? ", one text per batch" : "")
                         + (reason is { } why ? "; " + EmbeddingHardwareReasons.Describe(why) : "") + guardNote,
            };
        }
        if (lost) failure = lostDetail;
        var status = $"CPU ({parallelism} threads)";
        // A GPU was wanted but cannot be used: the status says why (a chosen or automatic CPU is not a fallback).
        if (reason is EmbeddingHardwareReasons.LoadFailed or EmbeddingHardwareReasons.DeviceLost or EmbeddingHardwareReasons.UnsupportedOs
            or EmbeddingHardwareReasons.NoWebGpu or EmbeddingHardwareReasons.NoDirectMl or EmbeddingHardwareReasons.NoDevice or EmbeddingHardwareReasons.DirectMlOutdated
            or EmbeddingHardwareReasons.NoCoreMl or EmbeddingHardwareReasons.IntegratedFp16 or EmbeddingHardwareReasons.GpuChatMemory)
        {
            var why = failure ?? EmbeddingHardwareReasons.Describe(reason);
            status += $"; GPU unavailable: {why}";
            var requested = options.Acceleration == EmbeddingAcceleration.DirectML || EmbeddingDeviceChoices.DeviceIdOf(placement.Choice) is not null;
            logger.Log(requested ? LogLevel.Warning : LogLevel.Information,
                "Embedding model {Model}: the GPU is unavailable ({Reason}); using the CPU.", profile.Model, why);
        }
        else if (reason == EmbeddingHardwareReasons.VectorSpace) status += "; " + EmbeddingHardwareReasons.Describe(reason);
        return new EmbeddingExecution { Loaded = true, Threads = parallelism, Reason = reason, Detail = failure, Status = status + guardNote };
    }

    /// <summary>Automatic: loads the model on the device that made the vector space (the CPU, or that GPU when it is usable). Null when it cannot.</summary>
    private (string Device, string? Name)? SwitchToReference(LoadedSessions sessions, string modelPath, EmbeddingGuardVerdict verdict)
    {
        if (EmbeddingDevices.IsCpu(verdict.ReferenceDevice))
        {
            LoadCpu(sessions, modelPath);
            return (EmbeddingDevices.Cpu, null);
        }
        if (planner.FindGpu(verdict.ReferenceDevice) is not { } gpu) return null;
        var reference = new EmbeddingDevicePlan
        {
            Choice = EmbeddingDeviceChoices.Gpu(gpu), Gpu = gpu, Sessions = EmbeddingSessionPolicy.Sessions(gpu, catalogModel?.TotalBytes ?? 0, planner.SessionsPerGpu),
            GpuMemoryBytes = EmbeddingHardwareResolver.GpuMemoryNeeded(catalogModel?.TotalBytes ?? 0),
        };
        if (AdmitGpu(reference).Gpu is null || TryLoadPool(modelPath, reference, out _) is not { } pool) return null;
        sessions.Pool?.Dispose();
        sessions.Cpu?.Dispose();
        sessions.Cpu = null;
        sessions.Pool = pool;
        return (EmbeddingDevices.Of(gpu), gpu.Name);
    }

    /// <summary>Replicas (further GPUs of a plugin's plan) whose vectors differ from the vector space's get no work: their sessions are disposed.</summary>
    private void DropInconsistentReplicas(EmbeddingVectorGuard guard, EmbeddingSessionPool pool, EmbeddingGuardVerdict verdict, LoadedSessions sessions, string modelPath)
    {
        if (pool.Replicas.Count < 2) return;
        var threshold = planner.ConsistencyThreshold;
        var keep = new List<EmbeddingGpuReplica> { pool.Replicas[0] };
        foreach (var replica in pool.Replicas.Skip(1))
        {
            var device = EmbeddingDevices.Of(replica.Gpu);
            if (guard.Probe(profile.Model, device) is null && MeasureReplica(replica) is { } measured) guard.Record(measured);
            if (device == verdict.ReferenceDevice || guard.Compare(profile.Model, device, verdict.ReferenceDevice) is { } c && c.Min >= threshold) keep.Add(replica);
            else
            {
                logger.LogWarning("Embedding model {Model}: the replica on {Gpu} produces other vectors than the vector space's device; it gets no work.", profile.Model, replica.Gpu.Name);
                foreach (var session in replica.Sessions) session.Dispose();
            }
        }
        if (keep.Count == pool.Replicas.Count) return;
        sessions.Pool = new EmbeddingSessionPool(keep);
    }

    /// <summary>
    /// The batch independence the probes measured (the pool was built before the first probe of a device): a device whose padded batches change a
    /// text's vector gets one text per call from now on.
    /// </summary>
    private void RefreshBatchIndependence(EmbeddingVectorGuard guard, EmbeddingSessionPool pool, LoadedSessions sessions)
    {
        var replicas = pool.Replicas.Select(r => guard.Probe(profile.Model, EmbeddingDevices.Of(r.Gpu)) is { } probe && probe.BatchIndependent != r.BatchIndependent
            ? r with { BatchIndependent = probe.BatchIndependent } : r).ToList();
        if (replicas.SequenceEqual(pool.Replicas)) return;
        foreach (var replica in replicas.Where(r => !r.BatchIndependent))
            logger.LogInformation("Embedding model {Model}: padded batches change the vectors on {Gpu} (dynamic quantization); one text per call there.", profile.Model, replica.Gpu.Name);
        sessions.Pool = new EmbeddingSessionPool(replicas);
    }

    /// <summary>
    /// Embeds the probe texts on <paramref name="device"/>: the GPU at hand (one text per call, and once more as padded batches to see whether
    /// its vectors depend on the batch), or the CPU (with a temporary session when the model is loaded on a GPU). Null for another device or a
    /// failure (the guard then treats the device as not measured).
    /// </summary>
    private EmbeddingProbe? MeasureProbe(LoadedSessions sessions, string modelPath, string device)
    {
        try
        {
            if (EmbeddingDevices.IsCpu(device))
            {
                var temporary = sessions.Cpu is null;
                var cpu = sessions.Cpu ?? CreateCpuSession(modelPath);
                try
                {
                    return Probe(EmbeddingDevices.Cpu, null, CpuProbeVectors(cpu, Math.Min(parallelism, 8), this.loadToken.Value), null);
                }
                finally
                {
                    if (temporary) cpu.Dispose();
                }
            }
            if (sessions.Pool?.Replicas.FirstOrDefault(r => EmbeddingDevices.Of(r.Gpu) == device) is { } replica) return MeasureReplica(replica);
            return null;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or InvalidDataException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Embedding model {Model}: the probe texts could not be embedded on {Device}", profile.Model, device);
            return null;
        }
    }

    private EmbeddingProbe? MeasureReplica(EmbeddingGpuReplica replica)
    {
        try
        {
            var session = replica.Sessions[0];
            if (EngineChecks(session) && EngineDeviceCheck.AloneAndBatched(session, EmbeddingConsistency.ProbeTexts, MaxProbeTokens, replica.BatchTokens, this.loadToken.Value) is { } check)
                return Probe(EmbeddingDevices.Of(replica.Gpu), replica.Gpu.Name, check.Vectors, check.BatchMinCosine);
            var ids = ProbeIds();
            if (replica.NpuShapes is { } shapes) ids = ids.Select(i => i.Length > shapes[^1].Sequence ? i[..shapes[^1].Sequence] : i).ToArray();
            var single = ids.Select(i => EmbedOn(replica, session, [i], probe: true, stop: this.loadToken.Value)[0]).ToArray();
            var batched = new float[ids.Length][];
            var lengths = ids.Select(i => i.Length).ToArray();
            foreach (var batch in replica.NpuShapes is { } npu ? NpuShapes.Batches(lengths, npu).Select(b => b.Indexes).ToList() : GpuBatches(lengths, replica.BatchTokens))
            {
                var vectors = EmbedOn(replica, session, batch.Select(i => ids[i]).ToArray(), probe: true, stop: this.loadToken.Value);
                for (var k = 0; k < batch.Length; k++) batched[batch[k]] = vectors[k];
            }
            var batchMin = EmbeddingConsistency.Compare(single, batched)?.Min;
            return Probe(EmbeddingDevices.Of(replica.Gpu), replica.Gpu.Name, single, batchMin);
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or InvalidDataException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Embedding model {Model}: the probe texts could not be embedded on {Gpu}", profile.Model, replica.Gpu.Name);
            return null;
        }
    }

    /// <summary>The probe texts on a CPU session, one text per call, <paramref name="degree"/> at the same time.</summary>
    private float[][] CpuProbeVectors(LocalEmbeddingSession cpu, int degree, CancellationToken stop)
    {
        if (EngineChecks(cpu) && EngineDeviceCheck.Alone(cpu, EmbeddingConsistency.ProbeTexts, MaxProbeTokens, degree, stop) is { } checkedVectors) return checkedVectors;
        var ids = ProbeIds();
        var vectors = new float[ids.Length][];
        RunParallel(() => Parallel.For(0, ids.Length, new ParallelOptions { MaxDegreeOfParallelism = degree },
            i => vectors[i] = EmbedOne(cpu, ids[i], probe: true, stop: stop)));
        return vectors;
    }

    /// <summary>
    /// Whether ContextIndex Engine measures the probe texts on this session (<see cref="EmbeddingOptions.EngineDeviceCheck"/>). Sessions of this
    /// product (WebGPU, CoreML, NPUs, acceleration packs) are measured here.
    /// </summary>
    private bool EngineChecks(LocalEmbeddingSession session) => options.EngineDeviceCheck && session.Previous is null;

    private int MaxProbeTokens => Math.Min(ProbeTokens, catalogModel?.MaxTokens ?? ProbeTokens);

    private int[][] ProbeIds() => EmbeddingConsistency.ProbeTexts.Select(t => tokenizer!.Encode(t, MaxProbeTokens)).ToArray();

    private EmbeddingProbe Probe(string device, string? name, float[][] vectors, double? batchMin) => new()
    {
        Model = profile.Model, Device = device, DeviceName = name, MeasuredAt = clock.GetUtcNow(), Dimensions = vectors.Length == 0 ? 0 : vectors[0].Length,
        Vectors = EmbeddingProbe.Encode(vectors), BatchMinCosine = batchMin,
    };

    private void SafePlanner(Action call)
    {
        try { call(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { logger.LogWarning(ex, "Reporting the vector-space decision of {Model} failed", profile.Model); }
    }

    /// <summary>
    /// The CPU session: the one of ContextIndex Engine, or the previous one when that is configured or the engine cannot describe the model.
    /// </summary>
    private LocalEmbeddingSession CreateCpuSession(string modelPath)
    {
        if (options.EngineInference && LocalEmbeddingSession.EngineSupports(catalogModel))
        {
            try
            {
                return LocalEmbeddingSession.OpenCpu(catalogModel!, modelDirectory, tokenizer!, this.loadToken.Value);
            }
            catch (InvalidDataException ex)
            {
                // For example an output with an unusual name, or another vector size than the catalog says. When the model itself is wrong, the
                // previous session says so, with the details.
                logger.LogInformation("Embedding model {Model}: the engine cannot use this model ({Reason}); using the previous CPU session.", profile.Model, ex.Message);
            }
        }
        var previous = CreatePreviousCpuSession(modelPath);
        try
        {
            this.metadata.GetValue(previous, this.ReadMetadata);
            return new LocalEmbeddingSession(previous);
        }
        catch
        {
            previous.Dispose();
            throw;
        }
    }

    /// <summary>One text on the CPU: the pooled, L2-normalized vector. <paramref name="probe"/> keeps the model's full vector size.</summary>
    private float[] EmbedOne(LocalEmbeddingSession session, int[] ids, bool probe = false, CancellationToken stop = default) =>
        Embed(session, [ids], probe, stop: stop)[0];

    /// <summary>
    /// CPU session with all graph optimizations. Some ONNX Runtime versions fail to apply the layer-norm fusions to fp16
    /// graphs on the CPU (DirectML build 1.24); such models are loaded with basic optimizations instead.
    /// </summary>
    private InferenceSession CreatePreviousCpuSession(string modelPath)
    {
        foreach (var level in new[] { GraphOptimizationLevel.ORT_ENABLE_ALL, GraphOptimizationLevel.ORT_ENABLE_BASIC })
        {
            using var cpuOptions = new SessionOptions
            {
                GraphOptimizationLevel = level,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                // Parallelism comes from concurrent runs (one text each), not from splitting the small operators of one text.
                IntraOpNumThreads = 1,
                InterOpNumThreads = 1,
            };
            try
            {
                OnnxTelemetry.DisableEvents();
                return new InferenceSession(modelPath, cpuOptions);
            }
            catch (OnnxRuntimeException ex) when (level == GraphOptimizationLevel.ORT_ENABLE_ALL)
            {
                logger.LogInformation("Embedding model {Model}: full graph optimization failed ({Reason}); using basic optimization.", profile.Model, ex.Message);
            }
        }
        throw new UnreachableException();
    }

    private EmbeddingSessionMetadata ReadMetadata(InferenceSession loadedSession)
    {
        var names = loadedSession.InputMetadata.Keys.ToArray();
        var unsupported = names.FirstOrDefault(n => n is not ("input_ids" or "attention_mask" or "token_type_ids" or "position_ids")
                                                    && !n.StartsWith("past_key_values.", StringComparison.Ordinal));
        if (unsupported is not null)
        {
            throw new InvalidDataException($"Unsupported model input '{unsupported}'.");
        }
        var pastInputs = loadedSession.InputMetadata.Where(i => i.Key.StartsWith("past_key_values.", StringComparison.Ordinal))
            .ToDictionary(i => i.Key, i => (i.Value.ElementDataType, i.Value.Dimensions), StringComparer.Ordinal);
        var (pooling, outputName) = SelectOutput(catalogModel?.Pooling ?? EmbeddingPooling.Auto, loadedSession.OutputMetadata.Keys.ToList());
        return new EmbeddingSessionMetadata(names, outputName, pooling, pastInputs);
    }

    /// <summary>
    /// Pooling and output for the configured strategy: the <c>sentence_embedding</c> output for
    /// <see cref="EmbeddingPooling.SentenceEmbedding"/> (and for <see cref="EmbeddingPooling.Auto"/> when the model has one),
    /// otherwise the token states (<c>last_hidden_state</c> or <c>token_embeddings</c>).
    /// </summary>
    internal static (EmbeddingPooling Pooling, string Output) SelectOutput(EmbeddingPooling configured, IReadOnlyCollection<string> outputs)
    {
        const string sentence = "sentence_embedding";
        if (configured == EmbeddingPooling.SentenceEmbedding || (configured == EmbeddingPooling.Auto && outputs.Contains(sentence)))
        {
            if (!outputs.Contains(sentence)) throw new InvalidDataException($"The model has no '{sentence}' output.");
            return (EmbeddingPooling.SentenceEmbedding, sentence);
        }
        var tokens = outputs.Contains("last_hidden_state") ? "last_hidden_state"
            : outputs.Contains("token_embeddings") ? "token_embeddings"
            : outputs.First();
        return (configured == EmbeddingPooling.Auto ? EmbeddingPooling.Mean : configured, tokens);
    }

    /// <summary>
    /// Vector size after pooling: the model's size, or a smaller Matryoshka size of the catalog model that the profile asks for.
    /// </summary>
    private int TargetDimensions(int modelDimensions)
    {
        var expected = Dimensions;
        if (expected == 0) Dimensions = expected = modelDimensions;
        if (expected == modelDimensions) return modelDimensions;
        if (expected < modelDimensions && catalogModel?.MatryoshkaDimensions.Contains(expected) == true) return expected;
        throw new InvalidDataException($"Model returned {modelDimensions} dimensions, profile expects {expected}.");
    }

    /// <summary>
    /// Creates the GPU sessions of the plan (its GPU and the replicas, each with its session count; DirectML loads the graph adapted for it) and
    /// verifies each with one inference; null (with the reason) when the plan's GPU fails. A replica that fails is left out.
    /// </summary>
    private EmbeddingSessionPool? TryLoadPool(string modelPath, EmbeddingDevicePlan placement, out string? reason)
    {
        var replicas = new List<EmbeddingGpuReplica>();
        try
        {
            return TryLoadPool(modelPath, placement, replicas, out reason);
        }
        catch (OperationCanceledException)
        {
            // The load was abandoned between two devices or sessions: the replicas created so far are released.
            foreach (var replica in replicas)
                foreach (var session in replica.Sessions) session.Dispose();
            throw;
        }
    }

    private EmbeddingSessionPool? TryLoadPool(string modelPath, EmbeddingDevicePlan placement, List<EmbeddingGpuReplica> replicas, out string? reason)
    {
        var devices = new List<(EmbeddingGpu Gpu, int Sessions)> { (placement.Gpu!, Math.Max(1, placement.Sessions)) };
        devices.AddRange(placement.Replicas.Select(r => (r.Gpu, Math.Max(1, r.Sessions))));
        reason = null;
        foreach (var (gpu, count) in devices)
        {
            LoadStep();
            if (gpu.Backend == EmbeddingGpuBackend.Npu)
            {
                if (TryLoadNpu(modelPath, gpu, out var npuFailure) is { } npuReplica) replicas.Add(npuReplica);
                else if (replicas.Count == 0)
                {
                    reason = npuFailure;
                    return null;
                }
                continue;
            }
            var sessions = TryLoadGpu(modelPath, gpu, count, out var failure, out var packProvider);
            if (sessions is null)
            {
                if (replicas.Count == 0)
                {
                    reason = failure;
                    return null;
                }
                logger.LogWarning("Embedding model {Model}: the replica on {Gpu} could not be loaded ({Reason}); it is left out.", profile.Model, gpu.Name, failure);
                continue;
            }
            var batchTokens = gpu.Kind == GpuDeviceKind.Integrated ? IntegratedGpuBatchTokens : GpuBatchTokens;
            // More, smaller dispatches keep both Vulkan sessions busy on typical indexing chunks.
            if (gpu.Backend == EmbeddingGpuBackend.WebGPU && packProvider is null) batchTokens = Math.Min(batchTokens, WebGpuBatchTokens);
            // Batch independence comes from the probe of this model on this device (measured at the guard's check; until then: independent
            // unless the precision quantizes activations dynamically).
            var probe = planner.Guard?.Probe(profile.Model, EmbeddingDevices.Of(gpu));
            var independent = probe?.BatchIndependent ?? catalogModel?.Precision != EmbeddingPrecisions.Int8;
            replicas.Add(new EmbeddingGpuReplica(gpu, sessions, batchTokens, independent) { Provider = packProvider });
        }
        // The guard's probe may say otherwise for a device measured for the first time: RefreshBatchIndependence rebuilds the pool then.
        return new EmbeddingSessionPool(replicas);
    }

    private static string? TryAddBuiltIn(SessionOptions options, EmbeddingGpu gpu) => gpu.Backend switch
    {
        EmbeddingGpuBackend.CoreML => TryAddCoreMl(options),
        EmbeddingGpuBackend.WebGPU => WebGpuRuntime.TryAppend(options, gpu),
        EmbeddingGpuBackend.ExecutionProvider => EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NoPackSession),
        _ => TryAddDirectML(options, gpu.AdapterIndex),
    };

    /// <summary>
    /// Creates <paramref name="count"/> sessions on one GPU and verifies them with one inference; null (with the reason) when that fails. DirectML
    /// sessions are those of ContextIndex Engine (<see cref="EmbeddingOptions.EngineGpuInference"/>); the packs' providers and the other built-in
    /// ones use sessions of this product.
    /// </summary>
    private LocalEmbeddingSession[]? TryLoadGpu(string modelPath, EmbeddingGpu gpu, int count, out string? reason, out string? packProvider)
    {
        var directMl = gpu.Backend == EmbeddingGpuBackend.DirectML;
        var engine = directMl && options.EngineGpuInference && LocalEmbeddingSession.EngineSupports(catalogModel);
        string? directMlPath = null;

        packProvider = null;
        var created = new List<LocalEmbeddingSession>();
        try
        {
            for (var i = 0; i < count; i++)
            {
                LoadStep();
                using var gpuOptions = GpuOptions();
                // An execution provider pack (execution-providers extension point, e.g. CUDA) first; the built-in provider otherwise. A GPU only
                // a pack can use (Linux) has no built-in fallback on the GPU.
                var pack = OnnxExecutionProviderHook.TryConfigure(gpuOptions, gpu, profile.Model);
                packProvider ??= pack;
                if (pack is null)
                {
                    created.Add(OpenBuiltIn());
                    continue;
                }
                try
                {
                    // A pack's provider gets the model as it is, not the graph adapted for DirectML.
                    created.Add(Verified(OpenSession(modelPath, gpuOptions, useBuiltIn: false)));
                }
                // A GPU only a pack serves has no built-in provider to fall back to: the failure is reported against the pack (audited; the pack is not
                // asked for this GPU again in this process; the status says why) and the model loads on the CPU.
                catch (Exception ex) when (gpu.Backend == EmbeddingGpuBackend.ExecutionProvider && ex is not (OutOfMemoryException or OperationCanceledException)
                                           && !this.loadToken.Value.IsCancellationRequested)
                {
                    OnnxExecutionProviderHook.ReportFailure(gpu, pack, ex.Message);
                    logger.LogWarning("Embedding model {Model}: {Provider} could not run on {Gpu} ({Reason}); the model runs on the CPU.", profile.Model, pack, gpu.Name, ex.Message);
                    throw;
                }
                // Any failure of a plugin's provider (native faults surface as other exceptions, e.g. a division by zero) leaves the built-in one.
                catch (Exception ex) when (gpu.Backend != EmbeddingGpuBackend.ExecutionProvider && ex is not (OutOfMemoryException or OperationCanceledException) && !this.loadToken.Value.IsCancellationRequested)
                {
                    // The pack's provider was added but cannot run the model on this GPU (a vendor runtime that finds no device, an unsupported
                    // operator): reported once (the pack is not asked again for this GPU in this process) and the built-in provider is used.
                    OnnxExecutionProviderHook.ReportFailure(gpu, pack, ex.Message);
                    logger.LogWarning("Embedding model {Model}: {Provider} could not run on {Gpu} ({Reason}); the built-in provider is used.", profile.Model, pack, gpu.Name, ex.Message);
                    if (packProvider == pack && created.Count == 0) packProvider = null;
                    created.Add(OpenBuiltIn());
                }
            }
            reason = null;
            var result = created.ToArray();
            created.Clear();
            return result;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or InvalidDataException or NotSupportedException
                                       or IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or ArithmeticException)
        {
            reason = ex.Message;
            return null;
        }
        finally
        {
            foreach (var s in created) s.Dispose();
        }

        static SessionOptions GpuOptions() => new()
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            // Required by the DirectML execution provider.
            EnableMemoryPattern = false,
        };

        // A verified session on the built-in provider. An exception carries the reason why there is none.
        LocalEmbeddingSession OpenBuiltIn()
        {
            var path = directMl ? directMlPath ??= OnnxGraphAdapter.PathForDirectMl(modelPath) : modelPath;
            if (engine)
            {
                try
                {
                    return LocalEmbeddingSession.OpenDirectMl(catalogModel!, modelDirectory, tokenizer!, gpu.AdapterIndex, path == modelPath ? null : path, this.loadToken.Value);
                }
                catch (InvalidDataException ex)
                {
                    // The model, not the device: see CreateCpuSession.
                    engine = false;
                    logger.LogInformation("Embedding model {Model}: the engine cannot use this model ({Reason}); using the previous GPU session.", profile.Model, ex.Message);
                }
            }
            using var builtIn = GpuOptions();
            if (TryAddBuiltIn(builtIn, gpu) is { } refused) throw new NotSupportedException(refused);
            return Verified(OpenSession(path, builtIn, useBuiltIn: true));
        }

        InferenceSession OpenSession(string path, SessionOptions sessionOptions, bool useBuiltIn)
        {
            OnnxTelemetry.DisableEvents();
            return useBuiltIn && gpu.Backend == EmbeddingGpuBackend.WebGPU && profile.Model == ModelCatalog.Fp16ModelId
                ? WebGpuRuntime.OpenE5Session(path, sessionOptions) : new InferenceSession(path, sessionOptions);
        }

        LocalEmbeddingSession Verified(InferenceSession opened)
        {
            var session = new LocalEmbeddingSession(opened);
            try
            {
                LoadStep();
                Embed(session, [tokenizer!.Encode("warm-up", 32)], stop: this.loadToken.Value);
                return session;
            }
            catch
            {
                session.Dispose();
                throw;
            }
        }
    }

    /// <summary>Whether every session of the loaded model is one of ContextIndex Engine (false: not loaded, or a session of this product).</summary>
    internal bool OnEngineSessions => Volatile.Read(ref current) is { } sessions
        && (sessions.Pool is { } pool ? pool.Replicas.All(r => r.Sessions.All(s => s.Previous is null)) : sessions.Cpu is { Previous: null });

    /// <summary>
    /// Creates the sessions of a model prepared for an NPU (one per compiled shape, loaded from the provider's cache: seconds) and checks
    /// them with one call each; null with the reason when the model may not or cannot run there now.
    /// </summary>
    private EmbeddingGpuReplica? TryLoadNpu(string modelPath, EmbeddingGpu gpu, out string? reason)
    {
        var maxTokens = Math.Clamp(profile.MaxInputTokens, 16, catalogModel?.MaxTokens ?? 8192);
        if (NpuModelPreparationService.Shared is not { } npu)
        {
            reason = EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuNoSupport);
            return null;
        }
        if (npu.SessionPlan(profile.Model, maxTokens, out reason) is not { } plan)
        {
            reason ??= EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuNotEnabled);
            return null;
        }
        if (plan.Device.Id != gpu.StableId)
        {
            reason = EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuOther, plan.Device.Name);
            return null;
        }
        var created = new List<LocalEmbeddingSession>();
        try
        {
            var dimensions = (plan.Preparation.BatchDimension, plan.Preparation.SequenceDimension);
            for (var i = 0; i < plan.Shapes.Count; i++)
            {
                var description = npu.Providers.Describe(plan.Device, profile.Model, plan.Shapes[i], plan.CacheKeys[i]);
                created.Add(new LocalEmbeddingSession(NpuSessions.Create(o => npu.Providers.Apply(o, plan.Device, description), modelPath, dimensions, plan.Shapes[i], description.CompiledModelPath)));
            }
            var replica = new EmbeddingGpuReplica(gpu, [.. created], plan.Shapes.Max(s => s.Batch * s.Sequence), BatchIndependent: true, NpuShapes: plan.Shapes);
            foreach (var shape in plan.Shapes) EmbedOn(replica, replica.SessionOf(shape), [tokenizer!.Encode("warm-up", Math.Min(32, shape.Sequence))]);
            created.Clear();
            reason = null;
            npu.Count("npu.embedding.loaded");
            return replica;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or InvalidDataException or NotSupportedException
                                       or ArgumentException or InvalidOperationException or PluginWorkRefusedException)
        {
            reason = EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.NpuLoadFailed, ex.Message);
            npu.Count("npu.embedding.fell-back");
            return null;
        }
        finally
        {
            foreach (var s in created) s.Dispose();
        }
    }

    /// <summary>
    /// Embeds texts on a replica: on an NPU in the compiled shape that holds the longest of them (padded to its length, filled up to its batch
    /// with copies whose vectors are discarded), elsewhere on the leased session as they are.
    /// </summary>
    private float[][] EmbedOn(EmbeddingGpuReplica replica, LocalEmbeddingSession session, int[][] texts, bool probe = false, CancellationToken stop = default)
    {
        if (replica.NpuShapes is not { } shapes) return Embed(session, texts, probe, stop: stop);
        var shape = NpuShapes.Pick(shapes, texts.Max(t => t.Length));
        var vectors = new List<float[]>(texts.Length);
        foreach (var chunk in texts.Chunk(shape.Batch))
            vectors.AddRange(Embed(replica.SessionOf(shape), NpuSessions.Fill(chunk, shape), probe, shape.Sequence, stop).Take(chunk.Length));
        return [.. vectors];
    }

    /// <summary>
    /// Runs the model on tokenized texts (one unpadded text, or a padded batch) and returns pooled, L2-normalized vectors in
    /// input order. <paramref name="probe"/> keeps the model's full vector size (probes compare across profiles).
    /// </summary>
    private float[][] Embed(LocalEmbeddingSession session, int[][] batch, bool probe = false, int? fixedLength = null, CancellationToken stop = default)
    {
        var length = fixedLength ?? (batch.Length == 1 ? batch[0].Length : PaddedLength(batch.Max(b => b.Length)));
        return session.Previous is { } previous ? EmbedPrevious(previous, batch, probe, length, stop)
            : Array.ConvertAll(session.Pooled(batch, length, stop), v => EmbeddingPoolingMath.Finish(v, probe ? v.Length : TargetDimensions(v.Length)));
    }

    /// <summary><see cref="Embed"/> on a session of this product, with the texts padded to <paramref name="length"/>.</summary>
    private float[][] EmbedPrevious(InferenceSession target, int[][] batch, bool probe, int length, CancellationToken stop)
    {
        var count = batch.Length;
        var inputIds = new long[count * length];
        var mask = new long[count * length];
        var types = new long[count * length];
        var positions = new long[count * length];
        var pad = tokenizer!.PadId;
        for (var b = 0; b < count; b++)
        {
            var ids = batch[b];
            for (var i = 0; i < length; i++)
            {
                var index = b * length + i;
                positions[index] = i;
                if (i < ids.Length)
                {
                    inputIds[index] = ids[i];
                    mask[index] = 1;
                }
                else inputIds[index] = pad;
            }
        }
        long[] shape = [count, length];
        // These arrays are ordinary CPU memory. The managed convenience overload labels them CPUOutput (-1),
        // which the native WebGPU transfer path rejects when a graph copies inputs between CPU and GPU.
        using var cpuMemory = new OrtMemoryInfo("Cpu", OrtAllocatorType.DeviceAllocator, 0, OrtMemType.Default);
        using var idsValue = OrtValue.CreateTensorValueFromMemory(cpuMemory, inputIds.AsMemory(), shape);
        using var maskValue = OrtValue.CreateTensorValueFromMemory(cpuMemory, mask.AsMemory(), shape);
        using var typesValue = OrtValue.CreateTensorValueFromMemory(cpuMemory, types.AsMemory(), shape);
        using var positionsValue = OrtValue.CreateTensorValueFromMemory(cpuMemory, positions.AsMemory(), shape);
        var schema = this.metadata.GetValue(target, this.ReadMetadata);
        var names = schema.InputNames;
        var values = new OrtValue[names.Length];
        var pastValues = new List<OrtValue>();
        try
        {
            for (var i = 0; i < values.Length; i++)
            {
                values[i] = names[i] switch
                {
                    "input_ids" => idsValue,
                    "attention_mask" => maskValue,
                    "position_ids" => positionsValue,
                    "token_type_ids" => typesValue,
                    var past => EmptyPast(pastValues, schema.PastInputs[past], count),
                };
            }
            using var runOptions = new RunOptions();
            using var registration = stop.Register(static options => ((RunOptions)options!).Terminate = true, runOptions);
            stop.ThrowIfCancellationRequested();
            using var outputs = target.Run(runOptions, names, values, [schema.OutputName]);
            var info = outputs[0].GetTensorTypeAndShape();
            var dims = (int)info.Shape[^1];
            var targetDimensions = probe ? dims : TargetDimensions(dims);
            float[]? converted = null;
            if (info.ElementDataType == TensorElementType.Float16)
            {
                var half = outputs[0].GetTensorDataAsSpan<Float16>();
                converted = new float[half.Length];
                for (var i = 0; i < half.Length; i++) converted[i] = (float)half[i];
            }
            ReadOnlySpan<float> output = converted is not null ? converted : outputs[0].GetTensorDataAsSpan<float>();

            // Pooling over the real tokens of each text (padding is masked), optional Matryoshka truncation, L2 normalization.
            var vectors = new float[count][];
            for (var b = 0; b < count; b++)
            {
                var vector = schema.Pooling == EmbeddingPooling.SentenceEmbedding
                    ? output.Slice(b * dims, dims).ToArray()
                    : EmbeddingPoolingMath.Pool(schema.Pooling, output, b, length, batch[b].Length, dims);
                vectors[b] = EmbeddingPoolingMath.Finish(vector, targetDimensions);
            }
            return vectors;
        }
        finally
        {
            foreach (var value in pastValues) value.Dispose();
        }
    }

    /// <summary>An empty key/value cache (past length 0) for <paramref name="batchSize"/> texts; disposed by the caller.</summary>
    private static OrtValue EmptyPast(List<OrtValue> created, (TensorElementType Type, int[] Dimensions) input, int batchSize)
    {
        var shape = input.Dimensions.Select((d, i) => d > 0 ? d : i == 0 ? batchSize : 0L).ToArray();
        var value = OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance, input.Type, shape);
        created.Add(value);
        return value;
    }

    /// <summary>The planner's verdict on a GPU placement at load time (the chat models on that GPU); a failing planner never blocks a load.</summary>
    private EmbeddingDevicePlan AdmitGpu(EmbeddingDevicePlan placement)
    {
        try { return planner.Admit(profile, placement); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            logger.LogDebug(ex, "Checking the GPU memory of the chat models for {Model} failed", profile.Model);
            return placement;
        }
    }

    /// <summary>
    /// Unloads the model to free its memory: the current sessions are retired (calls that run on them finish, and the sessions are disposed
    /// after the last one), and the next call loads the model again where it is planned. Returns false when it was not loaded.
    /// </summary>
    public bool Unload() => TryUnload(new EmbeddingUnloadRequest(new EmbeddingUnloadInfo { Kind = EmbeddingUnloadKinds.Manual, At = clock.GetUtcNow() }, OnlyIdle: false)) is not null;

    /// <summary>The model's state now (one snapshot under the load lock).</summary>
    public EmbeddingResidency Residency
    {
        get
        {
            lock (loadLock)
            {
                var sessions = current;
                return new EmbeddingResidency(sessions is not null && !disposed, sessions is not null && ActiveUsers(sessions) > 0, lastUsedAt, sessions is null ? null : loadedAt,
                    sessions is null ? null : loadedPlan, Volatile.Read(ref execution), lastUnload)
                {
                    LoadingSince = pending?.StartedAt, Cancelling = stopping is not null,
                };
            }
        }
    }

    /// <summary>
    /// Unloads the model when <paramref name="request"/> allows it, decided under the load lock that every call takes to start: an idle-only
    /// request never unloads a model a call runs on, nor one used after <see cref="EmbeddingUnloadRequest.NotUsedSince"/>, nor one that is not
    /// on <see cref="EmbeddingUnloadRequest.OnGpu"/>. A call that starts afterwards loads the model again. Returns the unload (with where it
    /// ran), or null when nothing was unloaded.
    /// </summary>
    public EmbeddingUnloadInfo? TryUnload(EmbeddingUnloadRequest request)
    {
        EmbeddingUnloadInfo info;
        lock (loadLock)
        {
            if (disposed || current is not { } sessions) return null;
            if (request.OnlyIdle && ActiveUsers(sessions) > 0) return null;
            if (request.NotUsedSince is { } since && lastUsedAt is { } used && used > since) return null;
            var was = Volatile.Read(ref execution);
            if (request.OnGpu is { } gpu && !(was.OnGpu && loadedPlan?.Gpu?.StableId == gpu)) return null;
            info = request.Reason with { Was = was.Status };
            Retire(sessions);
            Volatile.Write(ref current, null);
            Volatile.Write(ref loaded, false);
            Volatile.Write(ref execution, new EmbeddingExecution());
            loadedPlan = null;
            loadedAt = null;
            lastUnload = info;
        }
        logger.LogInformation("Embedding model {Model} was unloaded ({Reason}); it is loaded again at its next use.", profile.Model, LogText.OneLine(info.Describe()));
        return info;
    }

    /// <remarks>Sessions still used by a running call are disposed when that call ends.</remarks>
    public void Dispose()
    {
        PendingLoad? load;
        lock (loadLock)
        {
            disposed = true;
            if (current is { } sessions) Retire(sessions);
            if (TakeKeptPool() is { } kept) _ = Task.Run(kept.Close);
            Volatile.Write(ref current, null);
            Volatile.Write(ref loaded, false);
            load = pending;
            pending = null;
        }
        // A load in progress is abandoned; it disposes what it created when it returns.
        if (load is not null) TryCancel(load.Cancel);
    }

    /// <summary>The ONNX Runtime sessions of one placement and the calls that use them.</summary>
    private sealed class LoadedSessions(string placement)
    {
        public string Placement { get; } = placement;
        public LocalEmbeddingSession? Cpu { get; set; }
        /// <summary>The GPU sessions (null on the CPU).</summary>
        public EmbeddingSessionPool? Pool { get; set; }
        /// <summary>The vector-space guard's decision for these sessions (null without a guard).</summary>
        public EmbeddingGuardState? Guard { get; set; }
        /// <summary>Where these sessions run (restored when a resume attempt fails).</summary>
        public EmbeddingExecution Execution { get; set; } = new();
        /// <summary>Calls running on these sessions (changed under the provider's load lock).</summary>
        public int Users { get; set; }
        public bool Retired { get; set; }
        public EmbeddingDevicePlan? CalibrationPlan { get; set; }
        public CancellationTokenSource? CalibrationLifetime { get; set; }

        public void DisposeSessions()
        {
            this.CalibrationLifetime?.Dispose();
            Cpu?.Dispose();
            Cpu = null;
            Pool?.Dispose();
            Pool = null;
        }
    }
}
