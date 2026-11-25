using ContextIndex.Core.Indexing;
using System.Diagnostics;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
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
/// GPU (DirectML on Windows: the release archives and every Windows build unless made with <c>-p:ContextIndexDirectML=false</c>; CoreML on macOS with Apple
/// Silicon, not verified on real hardware yet): texts are sorted by length and run in padded
/// batches of similar length on two sessions, so that the CPU prepares the next batch while the GPU computes. Where a model
/// runs comes from <see cref="IEmbeddingDevicePlanner"/>: the administrators' choice (automatic, the CPU or one GPU, by
/// default or per profile) within the limits of <c>ContextIndex:Embeddings</c>; automatically only catalog models marked for
/// the GPU (the fp16 model) use it. When DirectML is not part of the build, no GPU is usable or the first inference fails,
/// the provider falls back to the CPU and reports why in <see cref="Execution"/>. When the planned placement changes, the
/// next call loads the model on the new hardware; calls that still run finish on the old sessions, which are disposed after
/// them. The fp16 model produces the same vectors on the GPU and on the CPU (measured minimum cosine 0.99999), so the model
/// key does not depend on the hardware.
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
public sealed class OnnxEmbeddingProvider : ITokenCountingEmbeddingProvider, IResidentEmbeddingModel, IDisposable
{
    /// <summary>Padded tokens per GPU batch (texts × padded length).</summary>
    private const int GpuBatchTokens = 8192;
    /// <summary>
    /// Smaller batches for integrated GPUs: one large batch can take longer than Windows' GPU timeout (TDR, 2 s) on them, which resets the
    /// device (measured on a Radeon 890M with the fp16 model).
    /// </summary>
    private const int IntegratedGpuBatchTokens = 2048;
    /// <summary>GPU batches are padded to a multiple of this length (fewer distinct shapes).</summary>
    private const int GpuLengthBucket = 16;
    /// <summary>Concurrent GPU sessions: one computes while the CPU prepares and pools the other.</summary>
    private const int GpuSessions = 2;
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
    private EmbeddingDevicePlan? plan;
    private long planVersion = long.MinValue;
    /// <summary>The GPU placement that failed during inference (device lost): the CPU is used for it until the planned placement changes.</summary>
    private string? lostPlacement;
    private string? lostDetail;
    private readonly CatalogModel? catalogModel;
    private IEmbeddingTokenizer? tokenizer;
    private string[]? inputNames;
    private string? outputName;
    private EmbeddingPooling pooling;
    /// <summary>Key/value cache inputs of decoder exports: element type and dimensions (fixed sizes; 0 for symbolic ones).</summary>
    private Dictionary<string, (TensorElementType Type, int[] Dimensions)>? pastInputs;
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
    public int Dimensions { get; private set; }
    public string ModelDirectory => modelDirectory;

    /// <summary>Where inference runs ("CPU (12 threads)", "DirectML (GPU 1: NVIDIA …)", or the CPU with the reason for a fallback).</summary>
    public string ExecutionStatus => Execution.Status;

    /// <summary>Where inference runs, with the reason of a fallback (structured; the hardware page shows it).</summary>
    public EmbeddingExecution Execution => Volatile.Read(ref execution);

    /// <summary>True when inference runs on the GPU.</summary>
    public bool UsesGpu => Volatile.Read(ref current)?.Gpu is not null;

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
        (await EmbedAllAsync(inputs, purpose, cancellationToken)).Vectors;

    /// <summary>
    /// <see cref="EmbedAsync"/> with the tokens the model received: the summed lengths of the token ids after truncation to the
    /// profile's maximum input tokens, special tokens included. The ids are computed for the inference anyway; nothing is tokenized twice.
    /// </summary>
    public async Task<EmbeddingCallResult> EmbedCountingTokensAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        var (vectors, tokens) = await EmbedAllAsync(inputs, purpose, cancellationToken);
        return new EmbeddingCallResult(vectors, tokens, EmbeddingTokenSource.Tokenizer);
    }

    private async Task<(float[][] Vectors, long Tokens)> EmbedAllAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        if (inputs.Count == 0) return ([], 0);
        cancellationToken.ThrowIfCancellationRequested();
        var placement = await CurrentPlanAsync(cancellationToken);
        var sessions = Acquire(placement);
        try
        {
            var started = Stopwatch.GetTimestamp();
            var result = EmbedAll(sessions, inputs, purpose, cancellationToken);
            Measured(placement, sessions, purpose, inputs.Count, result.Tokens, started);
            return result;
        }
        catch (OnnxRuntimeException ex) when (sessions.Gpu is not null && !cancellationToken.IsCancellationRequested)
        {
            // The GPU failed during inference (driver reset, device removed, out of video memory): this call and the following ones use the CPU.
            GpuLost(sessions, ex.Message);
        }
        finally
        {
            Release(sessions);
        }
        var cpu = Acquire(placement);
        try
        {
            var started = Stopwatch.GetTimestamp();
            var result = EmbedAll(cpu, inputs, purpose, cancellationToken);
            Measured(placement, cpu, purpose, inputs.Count, result.Tokens, started);
            return result;
        }
        finally
        {
            Release(cpu);
        }
    }

    /// <summary>
    /// Reports the throughput of a passage call of at least <see cref="MinMeasuredInputs"/> texts (indexing) to the planner: one timestamp per
    /// call, nothing per text. Loading the model is not part of the time; queries (single texts, latency-bound) are not measured.
    /// </summary>
    private void Measured(EmbeddingDevicePlan placement, LoadedSessions sessions, EmbeddingPurpose purpose, int count, long tokens, long started)
    {
        if (purpose != EmbeddingPurpose.Passage || count < MinMeasuredInputs) return;
        var seconds = Stopwatch.GetElapsedTime(started).TotalSeconds;
        var gpu = sessions.Gpu is not null ? placement.Gpu : null;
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
            lostPlacement = sessions.Placement;
            lostDetail = detail;
            if (ReferenceEquals(current, sessions))
            {
                Retire(sessions);
                Volatile.Write(ref current, null);
                Volatile.Write(ref loaded, false);
            }
        }
        logger.LogWarning("Embedding model {Model}: the GPU failed during embedding ({Reason}); using the CPU until the hardware choice changes.", profile.Model, detail);
    }

    /// <summary>The placement the sessions are loaded for: the planned one, or the CPU when that GPU was lost.</summary>
    private string EffectivePlacement(EmbeddingDevicePlan placement) =>
        placement.Gpu is not null && placement.PlacementKey == lostPlacement ? "cpu-after-" + placement.PlacementKey : placement.PlacementKey;

    /// <summary>The placement for this call: planned again only when a choice or the detected hardware changed since the last plan.</summary>
    private async ValueTask<EmbeddingDevicePlan> CurrentPlanAsync(CancellationToken cancellationToken)
    {
        var version = planner.Version;
        if (Volatile.Read(ref plan) is { } known && Interlocked.Read(ref planVersion) == version) return known;
        var next = await planner.PlanAsync(profile, cancellationToken);
        // Another placement was chosen: a lost GPU may be tried again when it is chosen later.
        lock (loadLock)
        {
            if (lostPlacement is not null && next.PlacementKey != lostPlacement) lostPlacement = lostDetail = null;
        }
        Volatile.Write(ref plan, next);
        Interlocked.Exchange(ref planVersion, version);
        return next;
    }

    private (float[][] Vectors, long Tokens) EmbedAll(LoadedSessions sessions, IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        var prefix = (purpose == EmbeddingPurpose.Query ? profile.QueryPrefix : profile.PassagePrefix) ?? "";
        var maxTokens = Math.Clamp(profile.MaxInputTokens, 16, catalogModel?.MaxTokens ?? 8192);
        var results = new float[inputs.Count][];
        if (sessions.Gpu is { } gpu) return EmbedOnGpu(gpu, sessions.GpuBatchTokens, inputs, prefix, maxTokens, cancellationToken);
        var session = sessions.Cpu!;
        long tokens = 0;
        if (inputs.Count == 1 || parallelism == 1)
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
                        results[i] = Embed(session, [ids])[0];
                    }
                }
                else
                {
                    var ids = tokenizer!.Encode(prefix + inputs[i], maxTokens);
                    tokens += ids.Length;
                    results[i] = Embed(session, [ids])[0];
                }
            }
            return (results, tokens);
        }

        var encoded = new int[inputs.Count][];
        // Passages (indexing) share the process-wide indexing CPU budget; queries (search, chat) are interactive and unlimited.
        var passage = purpose == EmbeddingPurpose.Passage;
        var workers = passage ? Math.Min(parallelism, IndexingCpuBudget.MaxThreads) : parallelism;
        if (passage) IndexingCpuBudget.ParallelFor(inputs.Count, i => encoded[i] = tokenizer!.Encode(prefix + inputs[i], maxTokens), cancellationToken, "ContextIndex tokenizer", workers);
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
                        using (IndexingCpuBudget.Acquire(cancellationToken)) results[index] = Embed(session, [encoded[index]])[0];
                    }
                    else
                    {
                        results[index] = Embed(session, [encoded[index]])[0];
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

    /// <summary>Length-sorted, padded batches; each GPU session is used by one thread at a time.</summary>
    private (float[][] Vectors, long Tokens) EmbedOnGpu(InferenceSession[] sessions, int batchTokens, IReadOnlyList<string> inputs, string prefix, int maxTokens, CancellationToken cancellationToken)
    {
        var encoded = new int[inputs.Count][];
        RunParallel(() => Parallel.For(0, inputs.Count, new ParallelOptions { MaxDegreeOfParallelism = parallelism },
            i => encoded[i] = tokenizer!.Encode(prefix + inputs[i], maxTokens)));
        var lengths = encoded.Select(e => e.Length).ToArray();
        var batches = GpuBatches(lengths, batchTokens);
        var results = new float[inputs.Count][];
        var next = -1;
        RunParallel(() => Parallel.For(0, Math.Min(sessions.Length, batches.Count), new ParallelOptions { MaxDegreeOfParallelism = sessions.Length }, worker =>
        {
            int position;
            while (!cancellationToken.IsCancellationRequested && (position = Interlocked.Increment(ref next)) < batches.Count)
            {
                var batch = batches[position];
                var vectors = Embed(sessions[worker], batch.Select(i => encoded[i]).ToArray());
                for (var k = 0; k < batch.Length; k++) results[batch[k]] = vectors[k];
            }
        }));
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
    /// priority. The first failure is rethrown as itself.
    /// </summary>
    internal static void RunWorkers(int count, bool lowPriority, Action worker)
    {
        if (!lowPriority)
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
            IndexingCpuBudget.TrySetBelowNormal(threads[i]);
            threads[i].Start();
        }
        foreach (var thread in threads) thread.Join();
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    /// <summary>Surfaces the first failure of a parallel loop as itself (callers report its message).</summary>
    private static void RunParallel(Action loop)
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

    /// <summary>Whether the GPU is tried for this model: never for <c>Cpu</c>, always for <c>DirectML</c>, and for <c>Auto</c> only for catalog models marked for the GPU.</summary>
    internal static bool ShouldTryGpu(EmbeddingAcceleration acceleration, string model) => acceleration switch
    {
        EmbeddingAcceleration.Cpu => false,
        EmbeddingAcceleration.DirectML => true,
        _ => ModelCatalog.Find(model)?.PreferGpu == true,
    };

    /// <summary>
    /// Adds the CoreML execution provider (macOS on Apple Silicon) to <paramref name="sessionOptions"/>: the ML Program format (fp16 and
    /// flexible input shapes) on all compute units (GPU, Neural Engine, CPU); operators CoreML cannot run stay on ONNX Runtime's CPU provider.
    /// Returns null on success, else the reason it is unavailable. Not verified on real hardware yet: every failure falls back to the CPU.
    /// </summary>
    internal static string? TryAddCoreMl(SessionOptions sessionOptions)
    {
        if (!OperatingSystem.IsMacOS()) return "CoreML is only available on macOS";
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
            return "this build's ONNX Runtime has no CoreML execution provider";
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
        if (!OperatingSystem.IsWindows()) return "DirectML is only available on Windows";
        try
        {
            sessionOptions.AppendExecutionProvider_DML(deviceId);
            return null;
        }
        catch (EntryPointNotFoundException)
        {
            return "this build does not include DirectML (it was built with -p:ContextIndexDirectML=false)";
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or NotSupportedException or InvalidOperationException)
        {
            return ex.Message;
        }
    }

    /// <summary>The sessions for <paramref name="placement"/> (loaded when needed), counted as in use until <see cref="Release"/>.</summary>
    private LoadedSessions Acquire(EmbeddingDevicePlan placement)
    {
        lock (loadLock)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var effective = EffectivePlacement(placement);
            if (current is { } existing && existing.Placement != effective)
            {
                logger.LogInformation("Embedding model {Model}: the hardware changed ({From} → {To}); loading it again.", profile.Model, existing.Placement, effective);
                Retire(existing);
                Volatile.Write(ref current, null);
                Volatile.Write(ref loaded, false);
            }
            if (current is null)
            {
                Volatile.Write(ref current, Load(placement));
                Volatile.Write(ref loaded, true);
                loadedAt = clock.GetUtcNow();
                loadedPlan = placement;
            }
            current!.Users++;
            lastUsedAt = clock.GetUtcNow();
            return current;
        }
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

    /// <summary>Sessions that are no longer current are disposed as soon as no call uses them.</summary>
    private static void Retire(LoadedSessions sessions)
    {
        sessions.Retired = true;
        if (sessions.Users == 0) sessions.DisposeSessions();
    }

    private LoadedSessions Load(EmbeddingDevicePlan placement)
    {
        try
        {
            tokenizer = EmbeddingTokenizer.Load(Path.Combine(modelDirectory, ModelCatalog.TokenizerFileName));
            var modelPath = Path.Combine(modelDirectory, ModelCatalog.ModelFileName);
            var sessions = new LoadedSessions(EffectivePlacement(placement));
            EmbeddingExecution result;
            string? failure = null;
            var lost = placement.Gpu is not null && sessions.Placement != placement.PlacementKey;
            // The GPU is shared with the chat models: when the ones loaded there need its memory, this model loads on the CPU (decided per load;
            // the sessions keep the planned key, so the next calls do not reload it until it is unloaded or the plan changes).
            if (placement.Gpu is not null && !lost)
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
            var gpu = placement.Gpu is { } target && !lost ? TryLoadGpu(modelPath, target, out failure) : null;
            if (gpu is not null)
            {
                sessions.Gpu = gpu;
                sessions.GpuBatchTokens = placement.Gpu!.Kind == GpuDeviceKind.Integrated ? IntegratedGpuBatchTokens : GpuBatchTokens;
                var device = placement.Gpu!;
                result = new EmbeddingExecution
                {
                    Loaded = true, OnGpu = true, AdapterIndex = device.AdapterIndex, DeviceName = device.Name, Threads = parallelism, Reason = placement.Reason,
                    Backend = device.Backend,
                    Status = (device.Backend == EmbeddingGpuBackend.CoreML ? $"CoreML ({device.Name})" : $"DirectML (GPU {device.AdapterIndex}: {device.Name})")
                             + (placement.Reason is { } why ? "; " + EmbeddingHardwareReasons.Describe(why) : ""),
                };
            }
            else
            {
                var cpu = CreateCpuSession(modelPath);
                ReadMetadata(cpu);
                sessions.Cpu = cpu;
                var reason = lost ? EmbeddingHardwareReasons.DeviceLost
                    : placement.Reason == EmbeddingHardwareReasons.GpuChatMemory ? EmbeddingHardwareReasons.GpuChatMemory
                    : failure is not null ? EmbeddingHardwareReasons.LoadFailed : placement.Reason;
                if (lost) failure = lostDetail;
                var status = $"CPU ({parallelism} threads)";
                // A GPU was wanted but cannot be used: the status says why (a chosen or automatic CPU is not a fallback).
                if (reason is EmbeddingHardwareReasons.LoadFailed or EmbeddingHardwareReasons.DeviceLost or EmbeddingHardwareReasons.UnsupportedOs
                    or EmbeddingHardwareReasons.NoDirectMl or EmbeddingHardwareReasons.NoDevice or EmbeddingHardwareReasons.DirectMlOutdated
                    or EmbeddingHardwareReasons.NoCoreMl or EmbeddingHardwareReasons.IntegratedFp16 or EmbeddingHardwareReasons.GpuChatMemory)
                {
                    var why = failure ?? EmbeddingHardwareReasons.Describe(reason);
                    status += $"; GPU unavailable: {why}";
                    var requested = options.Acceleration == EmbeddingAcceleration.DirectML || EmbeddingDeviceChoices.DeviceIdOf(placement.Choice) is not null;
                    logger.Log(requested ? LogLevel.Warning : LogLevel.Information,
                        "Embedding model {Model}: the GPU is unavailable ({Reason}); using the CPU.", profile.Model, why);
                }
                result = new EmbeddingExecution { Loaded = true, Threads = parallelism, Reason = reason, Detail = failure, Status = status };
            }
            Volatile.Write(ref execution, result);
            logger.LogInformation("Embedding model {Model} runs on {Execution}.", profile.Model, result.Status);
            planner.Loaded(profile, placement, result);
            loadError = null;
            return sessions;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            loadError = $"Loading model '{profile.Model}' failed: {ex.Message}";
            throw new InvalidOperationException(loadError, ex);
        }
    }

    /// <summary>
    /// CPU session with all graph optimizations. Some ONNX Runtime versions fail to apply the layer-norm fusions to fp16
    /// graphs on the CPU (DirectML build 1.24); such models are loaded with basic optimizations instead.
    /// </summary>
    private InferenceSession CreateCpuSession(string modelPath)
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
                return new InferenceSession(modelPath, cpuOptions);
            }
            catch (OnnxRuntimeException ex) when (level == GraphOptimizationLevel.ORT_ENABLE_ALL)
            {
                logger.LogInformation("Embedding model {Model}: full graph optimization failed ({Reason}); using basic optimization.", profile.Model, ex.Message);
            }
        }
        throw new UnreachableException();
    }

    private void ReadMetadata(InferenceSession loadedSession)
    {
        var names = loadedSession.InputMetadata.Keys.ToArray();
        var unsupported = names.FirstOrDefault(n => n is not ("input_ids" or "attention_mask" or "token_type_ids" or "position_ids")
                                                    && !n.StartsWith("past_key_values.", StringComparison.Ordinal));
        if (unsupported is not null)
        {
            loadedSession.Dispose();
            throw new InvalidDataException($"Unsupported model input '{unsupported}'.");
        }
        inputNames = names;
        pastInputs = loadedSession.InputMetadata.Where(i => i.Key.StartsWith("past_key_values.", StringComparison.Ordinal))
            .ToDictionary(i => i.Key, i => (i.Value.ElementDataType, i.Value.Dimensions), StringComparer.Ordinal);
        (pooling, outputName) = SelectOutput(catalogModel?.Pooling ?? EmbeddingPooling.Auto, loadedSession.OutputMetadata.Keys.ToList());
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

    /// <summary>Creates the GPU sessions (DirectML or CoreML) and verifies them with one inference; null (with the reason) when that fails.</summary>
    private InferenceSession[]? TryLoadGpu(string modelPath, EmbeddingGpu gpu, out string? reason)
    {
        var created = new List<InferenceSession>();
        try
        {
            for (var i = 0; i < GpuSessions; i++)
            {
                using var gpuOptions = new SessionOptions
                {
                    GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                    ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                    // Required by the DirectML execution provider.
                    EnableMemoryPattern = false,
                };
                reason = gpu.Backend == EmbeddingGpuBackend.CoreML ? TryAddCoreMl(gpuOptions) : TryAddDirectML(gpuOptions, gpu.AdapterIndex);
                if (reason is not null) return null;
                created.Add(new InferenceSession(modelPath, gpuOptions));
                if (i == 0) ReadMetadata(created[0]);
                Embed(created[^1], [tokenizer!.Encode("warm-up", 32)]);
            }
            reason = null;
            var result = created.ToArray();
            created.Clear();
            return result;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or InvalidDataException or NotSupportedException
                                       or ArgumentException or InvalidOperationException)
        {
            reason = ex.Message;
            return null;
        }
        finally
        {
            foreach (var s in created) s.Dispose();
        }
    }

    /// <summary>
    /// Runs the model on tokenized texts (one unpadded text, or a padded batch) and returns pooled, L2-normalized vectors in
    /// input order.
    /// </summary>
    private float[][] Embed(InferenceSession target, int[][] batch)
    {
        var count = batch.Length;
        var length = count == 1 ? batch[0].Length : PaddedLength(batch.Max(b => b.Length));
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
        using var idsValue = OrtValue.CreateTensorValueFromMemory(inputIds, shape);
        using var maskValue = OrtValue.CreateTensorValueFromMemory(mask, shape);
        using var typesValue = OrtValue.CreateTensorValueFromMemory(types, shape);
        using var positionsValue = OrtValue.CreateTensorValueFromMemory(positions, shape);
        var names = inputNames!;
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
                    var past => EmptyPast(pastValues, pastInputs![past], count),
                };
            }
            using var runOptions = new RunOptions();
            using var outputs = target.Run(runOptions, names, values, [outputName!]);
            var info = outputs[0].GetTensorTypeAndShape();
            var dims = (int)info.Shape[^1];
            var targetDimensions = TargetDimensions(dims);
            ReadOnlySpan<float> output = info.ElementDataType == TensorElementType.Float16
                ? outputs[0].GetTensorDataAsSpan<Float16>().ToArray().Select(h => (float)h).ToArray()
                : outputs[0].GetTensorDataAsSpan<float>();

            // Pooling over the real tokens of each text (padding is masked), optional Matryoshka truncation, L2 normalization.
            var vectors = new float[count][];
            for (var b = 0; b < count; b++)
            {
                var vector = pooling == EmbeddingPooling.SentenceEmbedding
                    ? output.Slice(b * dims, dims).ToArray()
                    : EmbeddingPoolingMath.Pool(pooling, output, b, length, batch[b].Length, dims);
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
                return new EmbeddingResidency(sessions is not null && !disposed, sessions is { Users: > 0 }, lastUsedAt, sessions is null ? null : loadedAt,
                    sessions is null ? null : loadedPlan, Volatile.Read(ref execution), lastUnload);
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
            if (request.OnlyIdle && sessions.Users > 0) return null;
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
        logger.LogInformation("Embedding model {Model} was unloaded ({Reason}); it is loaded again at its next use.", profile.Model, info.Describe());
        return info;
    }

    /// <remarks>Sessions still used by a running call are disposed when that call ends.</remarks>
    public void Dispose()
    {
        lock (loadLock)
        {
            disposed = true;
            if (current is { } sessions) Retire(sessions);
            Volatile.Write(ref current, null);
            Volatile.Write(ref loaded, false);
        }
    }

    /// <summary>The ONNX Runtime sessions of one placement and the calls that use them.</summary>
    private sealed class LoadedSessions(string placement)
    {
        public string Placement { get; } = placement;
        public InferenceSession? Cpu { get; set; }
        public InferenceSession[]? Gpu { get; set; }
        public int GpuBatchTokens { get; set; } = OnnxEmbeddingProvider.GpuBatchTokens;
        /// <summary>Calls running on these sessions (changed under the provider's load lock).</summary>
        public int Users { get; set; }
        public bool Retired { get; set; }

        public void DisposeSessions()
        {
            Cpu?.Dispose();
            Cpu = null;
            foreach (var session in Gpu ?? []) session.Dispose();
            Gpu = null;
        }
    }
}
