using ContextIndex.Core.Plugins;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Local, offline sentence-embedding inference with ONNX Runtime (CPU). Default model: multilingual-e5-small
/// (int8-quantized, 384 dimensions; German/English documentation, queries in many languages including French
/// and Italian). No network access.
/// </summary>
/// <remarks>
/// Every text is inferred on its own (batch size 1, no padding) and several texts run concurrently on one shared
/// session with single-threaded operators. Measured on CPU this is considerably faster than padded batches with
/// intra-operator threads: padding to the longest text of a batch wastes much of the work for chunks of very different
/// lengths, and the small matrices of one text do not parallelize well inside an operator. It also makes the vector of
/// a text independent of the other texts of a call (the int8 model quantizes activations dynamically per tensor, so with
/// padded batches the batch-mates influenced every vector) and reproducible across runs.
/// <para>
/// Model-specific behaviour comes from the catalog entry of the profile's model: the tokenizer type is read from
/// <c>tokenizer.json</c> (<see cref="EmbeddingTokenizer"/>), the pooling (mean, first token, last token or the model's own
/// <c>sentence_embedding</c> output) from <see cref="CatalogModel.Pooling"/>, followed by optional Matryoshka truncation and
/// L2 normalization (<see cref="EmbeddingPoolingMath"/>). Decoder exports with a key/value cache (Qwen3) get position ids and
/// empty past states. Weights in external data files (<c>*.onnx_data</c>) next to <c>model.onnx</c> are loaded by ONNX Runtime.
/// </para>
/// </remarks>
public sealed class OnnxEmbeddingProvider : IEmbeddingProvider, IDisposable
{
    private readonly EmbeddingProfile profile;
    private readonly string modelDirectory;
    private readonly Lock loadLock = new();
    private readonly int parallelism;
    private readonly CatalogModel? catalogModel;
    private InferenceSession? session;
    private IEmbeddingTokenizer? tokenizer;
    private string[]? inputNames;
    private string? outputName;
    private EmbeddingPooling pooling;
    /// <summary>Empty key/value cache inputs of decoder exports: element type and dimensions (past length 0).</summary>
    private Dictionary<string, (TensorElementType Type, long[] Shape)>? pastInputs;
    private string? loadError;
    private bool disposed;

    public OnnxEmbeddingProvider(EmbeddingProfile profile, string modelsDirectory) : this(profile, modelsDirectory, DefaultParallelism)
    {
    }

    /// <param name="profile">Embedding profile (model, prefixes, maximum input tokens).</param>
    /// <param name="modelsDirectory">Directory that contains one folder per installed model.</param>
    /// <param name="parallelism">Number of texts inferred concurrently (each on one thread).</param>
    public OnnxEmbeddingProvider(EmbeddingProfile profile, string modelsDirectory, int parallelism)
    {
        this.profile = profile;
        modelDirectory = Path.Combine(modelsDirectory, ModelCatalog.SafeDirectoryName(profile.Model));
        Dimensions = profile.Dimensions;
        catalogModel = ModelCatalog.Find(profile.Model);
        this.parallelism = Math.Max(1, parallelism);
    }

    /// <summary>
    /// One worker per physical core (assuming two hardware threads per core) is the measured optimum: more workers only
    /// add memory for concurrent activations without adding throughput.
    /// </summary>
    public static int DefaultParallelism => Math.Clamp(Environment.ProcessorCount / 2, 1, 16);

    public string ModelKey => profile.ModelKey;
    public int Dimensions { get; private set; }
    public string ModelDirectory => modelDirectory;

    /// <summary>Enough texts per call to keep all workers busy until the end of the call.</summary>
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
        return Task.FromResult(new EmbeddingAvailability(true, "Local ONNX model ready."));
    }

    /// <remarks>
    /// Thread-safe: concurrent calls (a search query while the indexer embeds passages) share the session and do not wait
    /// for each other. Results are returned in input order.
    /// </remarks>
    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        if (inputs.Count == 0) return Task.FromResult<IReadOnlyList<float[]>>([]);
        cancellationToken.ThrowIfCancellationRequested();
        EnsureLoaded();
        var prefix = (purpose == EmbeddingPurpose.Query ? profile.QueryPrefix : profile.PassagePrefix) ?? "";
        var maxTokens = Math.Clamp(profile.MaxInputTokens, 16, catalogModel?.MaxTokens ?? 8192);
        var results = new float[inputs.Count][];
        if (inputs.Count == 1 || parallelism == 1)
        {
            for (var i = 0; i < inputs.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                results[i] = Embed(tokenizer!.Encode(prefix + inputs[i], maxTokens));
            }
            return Task.FromResult<IReadOnlyList<float[]>>(results);
        }

        var encoded = new int[inputs.Count][];
        var options = new ParallelOptions { MaxDegreeOfParallelism = parallelism };
        RunParallel(() => Parallel.For(0, inputs.Count, options, i => encoded[i] = tokenizer!.Encode(prefix + inputs[i], maxTokens)));
        // Longest texts first, so that the last texts of a call are short and all workers finish at about the same time.
        var order = Enumerable.Range(0, inputs.Count).OrderByDescending(i => encoded[i].Length).ToArray();
        var next = -1;
        RunParallel(() => Parallel.For(0, Math.Min(parallelism, inputs.Count), options, _ =>
        {
            int position;
            while (!cancellationToken.IsCancellationRequested && (position = Interlocked.Increment(ref next)) < order.Length)
            {
                var index = order[position];
                results[index] = Embed(encoded[index]);
            }
        }));
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<float[]>>(results);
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

    private void EnsureLoaded()
    {
        if (Volatile.Read(ref session) is not null) return;
        lock (loadLock)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (session is not null) return;
            try
            {
                var loadedTokenizer = EmbeddingTokenizer.Load(Path.Combine(modelDirectory, ModelCatalog.TokenizerFileName));
                using var options = new SessionOptions
                {
                    GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                    ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                    // Parallelism comes from concurrent runs (one text each), not from splitting the small operators of one text.
                    IntraOpNumThreads = 1,
                    InterOpNumThreads = 1,
                };
                var loaded = new InferenceSession(Path.Combine(modelDirectory, ModelCatalog.ModelFileName), options);
                var names = loaded.InputMetadata.Keys.ToArray();
                var unsupported = names.FirstOrDefault(n => n is not ("input_ids" or "attention_mask" or "token_type_ids" or "position_ids")
                                                            && !n.StartsWith("past_key_values.", StringComparison.Ordinal));
                if (unsupported is not null)
                {
                    loaded.Dispose();
                    throw new InvalidDataException($"Unsupported model input '{unsupported}'.");
                }
                inputNames = names;
                pastInputs = loaded.InputMetadata.Where(i => i.Key.StartsWith("past_key_values.", StringComparison.Ordinal))
                    .ToDictionary(i => i.Key, i => (i.Value.ElementDataType, PastShape(i.Value.Dimensions)), StringComparer.Ordinal);
                (pooling, outputName) = SelectOutput(catalogModel?.Pooling ?? EmbeddingPooling.Auto, loaded.OutputMetadata.Keys.ToList());
                tokenizer = loadedTokenizer;
                loadError = null;
                Volatile.Write(ref session, loaded);
            }
            catch (Exception ex) when (ex is OnnxRuntimeException or IOException or InvalidDataException or System.Text.Json.JsonException)
            {
                loadError = $"Loading model '{profile.Model}' failed: {ex.Message}";
                throw new InvalidOperationException(loadError, ex);
            }
        }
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

    /// <summary>Key/value cache dimensions with a past length of 0 (batch size 1; the other symbolic size is the past length).</summary>
    private static long[] PastShape(int[] dimensions) =>
        dimensions.Select((d, i) => d > 0 ? d : i == 0 ? 1L : 0L).ToArray();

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

    /// <summary>Runs the model on one tokenized text and returns the pooled, L2-normalized vector.</summary>
    private float[] Embed(int[] ids)
    {
        var length = ids.Length;
        var inputIds = new long[length];
        var mask = new long[length];
        var types = new long[length];
        var positions = new long[length];
        for (var i = 0; i < length; i++)
        {
            inputIds[i] = ids[i];
            mask[i] = 1;
            positions[i] = i;
        }
        long[] shape = [1, length];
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
                    var past => EmptyPast(pastValues, pastInputs![past]),
                };
            }
            using var runOptions = new RunOptions();
            using var outputs = session!.Run(runOptions, names, values, [outputName!]);
            var dims = (int)outputs[0].GetTensorTypeAndShape().Shape[^1];
            var target = TargetDimensions(dims);
            var data = outputs[0].GetTensorDataAsSpan<float>();
            var vector = pooling == EmbeddingPooling.SentenceEmbedding
                ? data[..dims].ToArray()
                : EmbeddingPoolingMath.Pool(pooling, data, 0, length, length, dims);
            return EmbeddingPoolingMath.Finish(vector, target);
        }
        finally
        {
            foreach (var value in pastValues) value.Dispose();
        }
    }

    /// <summary>An empty (past length 0) key/value cache tensor; disposed by the caller.</summary>
    private static OrtValue EmptyPast(List<OrtValue> created, (TensorElementType Type, long[] Shape) input)
    {
        var value = OrtValue.CreateAllocatedTensorValue(OrtAllocator.DefaultInstance, input.Type, input.Shape);
        created.Add(value);
        return value;
    }

    public void Dispose()
    {
        lock (loadLock)
        {
            disposed = true;
            session?.Dispose();
            session = null;
        }
    }
}
