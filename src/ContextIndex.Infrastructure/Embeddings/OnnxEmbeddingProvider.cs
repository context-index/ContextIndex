using System.Diagnostics;
using System.Numerics.Tensors;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Local, offline sentence-embedding inference with ONNX Runtime. Default model: multilingual-e5-small (int8-quantized,
/// 384 dimensions; German/English documentation, queries in many languages including French and Italian). Mean pooling +
/// L2 normalization. No network access.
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
/// GPU (DirectML, Windows builds with <c>-p:ContextIndexDirectML=true</c>): texts are sorted by length and run in padded
/// batches of similar length on two sessions, so that the CPU prepares the next batch while the GPU computes. Used for
/// catalog models marked for the GPU (the fp16 model) with <see cref="EmbeddingAcceleration.Auto"/>, or for every model
/// with <see cref="EmbeddingAcceleration.DirectML"/>. When DirectML is not part of the build, no GPU is usable or the first
/// inference fails, the provider falls back to the CPU and reports why in <see cref="ExecutionStatus"/>. The fp16 model
/// produces the same vectors on the GPU and on the CPU (measured minimum cosine 0.99999), so the model key does not depend
/// on the hardware.
/// </para>
/// </remarks>
public sealed class OnnxEmbeddingProvider : IEmbeddingProvider, IDisposable
{
    /// <summary>Padded tokens per GPU batch (texts × padded length).</summary>
    private const int GpuBatchTokens = 8192;
    /// <summary>GPU batches are padded to a multiple of this length (fewer distinct shapes).</summary>
    private const int GpuLengthBucket = 16;
    /// <summary>Concurrent GPU sessions: one computes while the CPU prepares and pools the other.</summary>
    private const int GpuSessions = 2;

    private readonly EmbeddingProfile profile;
    private readonly string modelDirectory;
    private readonly Lock loadLock = new();
    private readonly int parallelism;
    private readonly EmbeddingOptions options;
    private readonly ILogger logger;
    private InferenceSession? session;
    private InferenceSession[]? gpuSessions;
    private UnigramTokenizer? tokenizer;
    private string[]? inputNames;
    private string? outputName;
    private string? loadError;
    private string executionStatus = "not loaded";
    private bool loaded;
    private bool disposed;

    public OnnxEmbeddingProvider(EmbeddingProfile profile, string modelsDirectory) : this(profile, modelsDirectory, DefaultParallelism)
    {
    }

    /// <param name="profile">Embedding profile (model, prefixes, maximum input tokens).</param>
    /// <param name="modelsDirectory">Directory that contains one folder per installed model.</param>
    /// <param name="parallelism">Number of texts inferred concurrently on the CPU (each on one thread).</param>
    /// <param name="options">Hardware acceleration settings (default: <see cref="EmbeddingAcceleration.Auto"/>).</param>
    /// <param name="logger">Receives the chosen execution provider and fallback reasons.</param>
    public OnnxEmbeddingProvider(EmbeddingProfile profile, string modelsDirectory, int parallelism, EmbeddingOptions? options = null, ILogger? logger = null)
    {
        this.profile = profile;
        modelDirectory = Path.Combine(modelsDirectory, ModelCatalog.SafeDirectoryName(profile.Model));
        Dimensions = profile.Dimensions;
        this.parallelism = Math.Max(1, parallelism);
        this.options = options ?? new EmbeddingOptions();
        this.logger = logger ?? NullLogger.Instance;
    }

    /// <summary>
    /// One worker per physical core (assuming two hardware threads per core) is the measured optimum: more workers only
    /// add memory for concurrent activations without adding throughput.
    /// </summary>
    public static int DefaultParallelism => Math.Clamp(Environment.ProcessorCount / 2, 1, 16);

    public string ModelKey => profile.ModelKey;
    public int Dimensions { get; private set; }
    public string ModelDirectory => modelDirectory;

    /// <summary>Where inference runs ("CPU (12 threads)", "DirectML (GPU 0)", or the CPU with the reason for a fallback).</summary>
    public string ExecutionStatus => Volatile.Read(ref executionStatus);

    /// <summary>True when inference runs on the GPU.</summary>
    public bool UsesGpu => Volatile.Read(ref gpuSessions) is not null;

    /// <summary>Enough texts per call to keep all workers (or the GPU) busy until the end of the call.</summary>
    public int PreferredBatchSize => Math.Clamp(parallelism * 16, 16, 256);

    public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken)
    {
        var model = Path.Combine(modelDirectory, ModelCatalog.ModelFileName);
        var tokenizerFile = Path.Combine(modelDirectory, ModelCatalog.TokenizerFileName);
        if (!File.Exists(model) || !File.Exists(tokenizerFile))
        {
            return Task.FromResult(new EmbeddingAvailability(false,
                $"Model files for '{profile.Model}' are not installed. Download them under Administration › Embedding models " +
                $"or run 'contextindex models download {profile.Model}', or copy {ModelCatalog.ModelFileName} and {ModelCatalog.TokenizerFileName} into {modelDirectory}."));
        }
        if (loadError is not null) return Task.FromResult(new EmbeddingAvailability(false, loadError));
        return Task.FromResult(new EmbeddingAvailability(true,
            !Volatile.Read(ref loaded) ? "Local ONNX model ready." : $"Local ONNX model ready ({ExecutionStatus})."));
    }

    /// <remarks>
    /// Thread-safe: concurrent calls (a search query while the indexer embeds passages) share the sessions and do not wait
    /// for each other on the CPU. Results are returned in input order.
    /// </remarks>
    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        if (inputs.Count == 0) return Task.FromResult<IReadOnlyList<float[]>>([]);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureLoaded();
        var prefix = (purpose == EmbeddingPurpose.Query ? profile.QueryPrefix : profile.PassagePrefix) ?? "";
        var maxTokens = Math.Clamp(profile.MaxInputTokens, 16, 512);
        var results = new float[inputs.Count][];
        if (gpuSessions is { } gpu) return Task.FromResult<IReadOnlyList<float[]>>(EmbedOnGpu(gpu, inputs, prefix, maxTokens, cancellationToken));
        if (inputs.Count == 1 || parallelism == 1)
        {
            for (var i = 0; i < inputs.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results[i] = Embed(session!, [tokenizer!.Encode(prefix + inputs[i], maxTokens)])[0];
            }
            return Task.FromResult<IReadOnlyList<float[]>>(results);
        }

        var encoded = new int[inputs.Count][];
        var parallelOptions = new ParallelOptions { MaxDegreeOfParallelism = parallelism };
        RunParallel(() => Parallel.For(0, inputs.Count, parallelOptions, i => encoded[i] = tokenizer!.Encode(prefix + inputs[i], maxTokens)));
        // Longest texts first, so that the last texts of a call are short and all workers finish at about the same time.
        var order = Enumerable.Range(0, inputs.Count).OrderByDescending(i => encoded[i].Length).ToArray();
        var next = -1;
        RunParallel(() => Parallel.For(0, Math.Min(parallelism, inputs.Count), parallelOptions, _ =>
        {
            int position;
            while (!cancellationToken.IsCancellationRequested && (position = Interlocked.Increment(ref next)) < order.Length)
            {
                var index = order[position];
                results[index] = Embed(session!, [encoded[index]])[0];
            }
        }));
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<float[]>>(results);
    }

    /// <summary>Length-sorted, padded batches; each GPU session is used by one thread at a time.</summary>
    private float[][] EmbedOnGpu(InferenceSession[] sessions, IReadOnlyList<string> inputs, string prefix, int maxTokens, CancellationToken cancellationToken)
    {
        var encoded = new int[inputs.Count][];
        RunParallel(() => Parallel.For(0, inputs.Count, new ParallelOptions { MaxDegreeOfParallelism = parallelism },
            i => encoded[i] = tokenizer!.Encode(prefix + inputs[i], maxTokens)));
        var batches = GpuBatches(encoded.Select(e => e.Length).ToArray());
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
        return results;
    }

    /// <summary>Groups text indexes (longest first) into batches of at most <see cref="GpuBatchTokens"/> padded tokens.</summary>
    internal static List<int[]> GpuBatches(int[] lengths)
    {
        var batches = new List<int[]>();
        var current = new List<int>();
        var padded = 0;
        foreach (var index in Enumerable.Range(0, lengths.Length).OrderByDescending(i => lengths[i]))
        {
            if (current.Count == 0) padded = PaddedLength(lengths[index]);
            else if ((current.Count + 1) * padded > GpuBatchTokens)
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
            return "this build does not include DirectML (build with -p:ContextIndexDirectML=true)";
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or NotSupportedException or InvalidOperationException)
        {
            return ex.Message;
        }
    }

    private void EnsureLoaded()
    {
        if (Volatile.Read(ref loaded)) return;
        lock (loadLock)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (loaded) return;
            try
            {
                tokenizer = UnigramTokenizer.Load(Path.Combine(modelDirectory, ModelCatalog.TokenizerFileName));
                var modelPath = Path.Combine(modelDirectory, ModelCatalog.ModelFileName);
                string status;
                string? gpuUnavailable = null;
                var gpu = ShouldTryGpu(options.Acceleration, profile.Model) ? TryLoadGpu(modelPath, out gpuUnavailable) : null;
                if (gpu is not null)
                {
                    Volatile.Write(ref gpuSessions, gpu);
                    status = $"DirectML (GPU {options.DeviceId})";
                }
                else
                {
                    var cpu = CreateCpuSession(modelPath);
                    ReadMetadata(cpu);
                    session = cpu;
                    status = $"CPU ({parallelism} threads)";
                    if (gpuUnavailable is not null)
                    {
                        status += $"; GPU unavailable: {gpuUnavailable}";
                        logger.Log(options.Acceleration == EmbeddingAcceleration.DirectML ? LogLevel.Warning : LogLevel.Information,
                            "Embedding model {Model}: DirectML is unavailable ({Reason}); using the CPU.", profile.Model, gpuUnavailable);
                    }
                }
                Volatile.Write(ref executionStatus, status);
                logger.LogInformation("Embedding model {Model} runs on {Execution}.", profile.Model, status);
                loadError = null;
                Volatile.Write(ref loaded, true);
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                loadError = $"Loading model '{profile.Model}' failed: {ex.Message}";
                throw new InvalidOperationException(loadError, ex);
            }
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
        var unsupported = names.FirstOrDefault(n => n is not ("input_ids" or "attention_mask" or "token_type_ids"));
        if (unsupported is not null)
        {
            loadedSession.Dispose();
            throw new InvalidDataException($"Unsupported model input '{unsupported}'.");
        }
        inputNames = names;
        outputName = loadedSession.OutputMetadata.ContainsKey("last_hidden_state") ? "last_hidden_state" : loadedSession.OutputMetadata.Keys.First();
    }

    /// <summary>Creates the GPU sessions and verifies them with one inference; null (with the reason) when that fails.</summary>
    private InferenceSession[]? TryLoadGpu(string modelPath, out string? reason)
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
                reason = TryAddDirectML(gpuOptions, options.DeviceId);
                if (reason is not null) return null;
                created.Add(new InferenceSession(modelPath, gpuOptions));
                if (i == 0) ReadMetadata(created[0]);
                Embed(created[^1], [tokenizer!.Encode("passage: warm-up", 32)]);
            }
            reason = null;
            var result = created.ToArray();
            created.Clear();
            return result;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or DllNotFoundException or EntryPointNotFoundException or InvalidDataException or NotSupportedException)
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
    /// Runs the model on tokenized texts (one unpadded text, or a padded batch) and returns mean-pooled, L2-normalized
    /// vectors in input order.
    /// </summary>
    private float[][] Embed(InferenceSession target, int[][] batch)
    {
        var count = batch.Length;
        var length = count == 1 ? batch[0].Length : PaddedLength(batch.Max(b => b.Length));
        var inputIds = new long[count * length];
        var mask = new long[count * length];
        var types = new long[count * length];
        var pad = tokenizer!.PadId;
        for (var b = 0; b < count; b++)
        {
            var ids = batch[b];
            for (var i = 0; i < length; i++)
            {
                var index = b * length + i;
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
        var names = inputNames!;
        var values = new OrtValue[names.Length];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = names[i] switch
            {
                "input_ids" => idsValue,
                "attention_mask" => maskValue,
                _ => typesValue,
            };
        }
        using var runOptions = new RunOptions();
        using var outputs = target.Run(runOptions, names, values, [outputName!]);
        var info = outputs[0].GetTensorTypeAndShape();
        var dims = (int)info.Shape[^1];
        if (Dimensions == 0) Dimensions = dims;
        else if (Dimensions != dims) throw new InvalidDataException($"Model returned {dims} dimensions, profile expects {Dimensions}.");
        ReadOnlySpan<float> hidden = info.ElementDataType == TensorElementType.Float16
            ? outputs[0].GetTensorDataAsSpan<Float16>().ToArray().Select(h => (float)h).ToArray()
            : outputs[0].GetTensorDataAsSpan<float>();

        // Mean pooling over the real tokens of each text (padding is masked), then L2 normalization.
        var vectors = new float[count][];
        for (var b = 0; b < count; b++)
        {
            var vector = new float[dims];
            var tokens = batch[b].Length;
            for (var t = 0; t < tokens; t++) TensorPrimitives.Add(vector, hidden.Slice((b * length + t) * dims, dims), vector);
            TensorPrimitives.Divide(vector, tokens, vector);
            var norm = TensorPrimitives.Norm(vector);
            if (norm > 0) TensorPrimitives.Divide(vector, norm, vector);
            vectors[b] = vector;
        }
        return vectors;
    }

    public void Dispose()
    {
        lock (loadLock)
        {
            disposed = true;
            session?.Dispose();
            session = null;
            foreach (var s in gpuSessions ?? []) s.Dispose();
            gpuSessions = null;
            loaded = false;
        }
    }
}
