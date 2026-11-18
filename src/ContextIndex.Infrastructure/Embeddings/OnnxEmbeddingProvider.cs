using System.Numerics.Tensors;
using ContextIndex.Core.Plugins;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Local, offline sentence-embedding inference with ONNX Runtime (CPU). Default model: multilingual-e5-small
/// (int8-quantized, 384 dimensions; German/English documentation, queries in many languages including French
/// and Italian). Mean pooling + L2 normalization. No network access.
/// </summary>
public sealed class OnnxEmbeddingProvider : IEmbeddingProvider, IDisposable
{
    private readonly EmbeddingProfile profile;
    private readonly string modelDirectory;
    private readonly SemaphoreSlim gate = new(1, 1);
    private InferenceSession? session;
    private UnigramTokenizer? tokenizer;
    private string? loadError;

    public OnnxEmbeddingProvider(EmbeddingProfile profile, string modelsDirectory)
    {
        this.profile = profile;
        modelDirectory = Path.Combine(modelsDirectory, ModelCatalog.SafeDirectoryName(profile.Model));
        Dimensions = profile.Dimensions;
    }

    public string ModelKey => profile.ModelKey;
    public int Dimensions { get; private set; }
    public string ModelDirectory => modelDirectory;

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
        return Task.FromResult(new EmbeddingAvailability(true, "Local ONNX model ready."));
    }

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
    {
        if (inputs.Count == 0) return [];
        await gate.WaitAsync(cancellationToken);
        try
        {
            EnsureLoaded();
            var prefix = purpose == EmbeddingPurpose.Query ? profile.QueryPrefix : profile.PassagePrefix;
            var results = new List<float[]>(inputs.Count);
            var batchSize = Math.Clamp(profile.BatchSize, 1, 64);
            for (var offset = 0; offset < inputs.Count; offset += batchSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var batch = inputs.Skip(offset).Take(batchSize).Select(t => (prefix ?? "") + t).ToList();
                results.AddRange(Run(batch));
            }
            return results;
        }
        finally
        {
            gate.Release();
        }
    }

    private void EnsureLoaded()
    {
        if (session is not null && tokenizer is not null) return;
        try
        {
            tokenizer = UnigramTokenizer.Load(Path.Combine(modelDirectory, ModelCatalog.TokenizerFileName));
            var options = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
                IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8),
                InterOpNumThreads = 1,
            };
            session = new InferenceSession(Path.Combine(modelDirectory, ModelCatalog.ModelFileName), options);
            loadError = null;
        }
        catch (Exception ex) when (ex is OnnxRuntimeException or IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            loadError = $"Loading model '{profile.Model}' failed: {ex.Message}";
            throw new InvalidOperationException(loadError, ex);
        }
    }

    private List<float[]> Run(List<string> texts)
    {
        var maxTokens = Math.Clamp(profile.MaxInputTokens, 16, 512);
        var encoded = texts.Select(t => tokenizer!.Encode(t, maxTokens)).ToList();
        var batch = encoded.Count;
        var length = encoded.Max(e => e.Length);
        var inputIds = new long[batch * length];
        var mask = new long[batch * length];
        var types = new long[batch * length];
        for (var b = 0; b < batch; b++)
        {
            var ids = encoded[b];
            for (var i = 0; i < length; i++)
            {
                var index = b * length + i;
                if (i < ids.Length) { inputIds[index] = ids[i]; mask[index] = 1; }
                else inputIds[index] = tokenizer!.PadId;
            }
        }
        long[] shape = [batch, length];
        using var idsValue = OrtValue.CreateTensorValueFromMemory(inputIds, shape);
        using var maskValue = OrtValue.CreateTensorValueFromMemory(mask, shape);
        using var typesValue = OrtValue.CreateTensorValueFromMemory(types, shape);
        var inputNames = session!.InputMetadata.Keys.ToList();
        var values = new List<OrtValue>();
        foreach (var name in inputNames)
        {
            values.Add(name switch
            {
                "input_ids" => idsValue,
                "attention_mask" => maskValue,
                "token_type_ids" => typesValue,
                _ => throw new InvalidDataException($"Unsupported model input '{name}'."),
            });
        }
        using var runOptions = new RunOptions();
        var outputName = session.OutputMetadata.Keys.Contains("last_hidden_state") ? "last_hidden_state" : session.OutputMetadata.Keys.First();
        using var outputs = session.Run(runOptions, inputNames, values, [outputName]);
        var hidden = outputs[0].GetTensorDataAsSpan<float>();
        var outShape = outputs[0].GetTensorTypeAndShape().Shape;
        var dims = (int)outShape[^1];
        if (Dimensions == 0) Dimensions = dims;
        else if (Dimensions != dims) throw new InvalidDataException($"Model returned {dims} dimensions, profile expects {Dimensions}.");

        var vectors = new List<float[]>(batch);
        for (var b = 0; b < batch; b++)
        {
            var vector = new float[dims];
            var count = 0;
            for (var t = 0; t < length; t++)
            {
                if (mask[b * length + t] == 0) continue;
                TensorPrimitives.Add(vector, hidden.Slice((b * length + t) * dims, dims), vector);
                count++;
            }
            if (count > 0) TensorPrimitives.Divide(vector, count, vector);
            var norm = TensorPrimitives.Norm(vector);
            if (norm > 0) TensorPrimitives.Divide(vector, norm, vector);
            vectors.Add(vector);
        }
        return vectors;
    }

    public void Dispose()
    {
        session?.Dispose();
        gate.Dispose();
    }
}
