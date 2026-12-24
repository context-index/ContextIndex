// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.ExceptionServices;
using ContextIndex.Core.Indexing;
using Microsoft.ML.OnnxRuntime;
using EngineEmbeddings = ContextIndex.Engine.Embeddings;
using EngineMessageCodes = ContextIndex.Engine.EngineMessageCodes;
using EngineOnnx = ContextIndex.Engine.Embeddings.Onnx;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// A model on one device: a session of ContextIndex Engine (the CPU and DirectML), or one of this product, which the provider runs itself
/// (<see cref="Previous"/>: other devices, <c>ContextIndex:Embeddings:EngineInference</c> or <c>EngineGpuInference</c> = <c>false</c>, and models
/// the engine has no definition for). Both have the same options and compute the same vectors.
/// </summary>
/// <remarks>Safe to use from several threads. A DirectML session runs one inference at a time; the others wait.</remarks>
public sealed class LocalEmbeddingSession : IDisposable
{
    private readonly EngineOnnx.OnnxEmbeddingSession? engine;

    internal LocalEmbeddingSession(InferenceSession previous) => Previous = previous;

    private LocalEmbeddingSession(EngineOnnx.OnnxEmbeddingSession engine) => this.engine = engine;

    /// <summary>The session of this product; null for a session of the engine.</summary>
    internal InferenceSession? Previous { get; }

    /// <summary>
    /// The engine needs the pooling and the vector size before it loads a model. Both are unknown for models copied by hand that the catalog
    /// does not know, and the size during the trial of some Hugging Face models.
    /// </summary>
    internal static bool EngineSupports(CatalogModel? model) => model is { Dimensions: > 0, Pooling: not EmbeddingPooling.Auto };

    /// <summary>Loads the model on the CPU with the engine. Blocks; <paramref name="cancellationToken"/> also stops a load that runs.</summary>
    /// <exception cref="InvalidDataException">
    /// The engine does not know the inputs or outputs of the model, or its vectors have another size than <paramref name="model"/> says.
    /// </exception>
    /// <exception cref="OnnxRuntimeException">ONNX Runtime cannot load the model.</exception>
    internal static LocalEmbeddingSession OpenCpu(CatalogModel model, string modelDirectory, IEmbeddingTokenizer tokenizer, CancellationToken cancellationToken) =>
        Open(model, modelDirectory, tokenizer, EngineOnnx.ExecutionProviders.Cpu, null, cancellationToken);

    /// <summary>
    /// Loads the model with the engine on the DirectML adapter at <paramref name="adapterIndex"/>, from <paramref name="graphPath"/> (the graph
    /// adapted for DirectML; null: the model's own).
    /// </summary>
    /// <exception cref="InvalidDataException">As for <see cref="OpenCpu"/>: the model, not the device.</exception>
    /// <exception cref="NotSupportedException">DirectML cannot be used here; the message is the reason.</exception>
    /// <exception cref="OnnxRuntimeException">The adapter refuses the model; the message is the reason.</exception>
    internal static LocalEmbeddingSession OpenDirectMl(CatalogModel model, string modelDirectory, IEmbeddingTokenizer tokenizer, int adapterIndex,
        string? graphPath, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsWindows()) throw new NotSupportedException(EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.DirectMlNeedsWindows));
        try
        {
            return Open(model, modelDirectory, tokenizer, new DirectMlDevice(adapterIndex), graphPath is null ? null : new GraphFile(graphPath), cancellationToken);
        }
        catch (EntryPointNotFoundException exception)
        {
            throw new NotSupportedException(EmbeddingPoolReasons.Describe(EmbeddingPoolReasons.DirectMlMissing), exception);
        }
    }

    private static LocalEmbeddingSession Open(CatalogModel model, string modelDirectory, IEmbeddingTokenizer tokenizer, EngineOnnx.IExecutionProviderModule device,
        EngineOnnx.IModelGraphSource? graphs, CancellationToken cancellationToken)
    {
        // First, as everywhere in this product: the native library is then found the same way whoever opens the first session.
        OnnxTelemetry.DisableEvents();
        var definition = new EngineOnnx.OnnxEmbeddingModel
        {
            Id = ModelCatalog.SafeDirectoryName(model.Id),
            Revision = string.IsNullOrWhiteSpace(model.Revision) ? "local" : model.Revision,
            ModelDimensions = model.Dimensions,
            Pooling = EmbeddingPoolingMath.ToEngine(model.Pooling),
            // The provider cuts and normalizes: probe texts keep the full size, whatever the profile asks for.
            Normalization = EngineEmbeddings.EmbeddingNormalization.None,
            ModelFile = ModelCatalog.ModelFileName,
            TokenizerFile = ModelCatalog.TokenizerFileName,
        };
        try
        {
            using var folder = new EngineEmbeddings.ModelFolderLease(modelDirectory);
            var session = new LocalEmbeddingSession(EngineOnnx.OnnxEmbeddingSession
                .OpenAsync(definition, folder, device, new Padding(tokenizer), graphs, cancellationToken).GetAwaiter().GetResult());
            try
            {
                // The size of the vectors, and whether a GPU can run the model at all, is only known after an inference.
                session.Pooled(tokenizer.Encode("warm-up", 32), cancellationToken);
                return session;
            }
            catch
            {
                session.Dispose();
                throw;
            }
        }
        catch (EngineEmbeddings.EmbeddingException exception) when (exception.InnerException is { } cause)
        {
            ExceptionDispatchInfo.Throw(cause);
            throw;
        }
        catch (EngineEmbeddings.EmbeddingException exception) when (exception.ErrorCode == EngineMessageCodes.EmbeddingDirectMlTooOld)
        {
            throw new NotSupportedException(EmbeddingHardwareReasons.Describe(EmbeddingHardwareReasons.DirectMlOutdated), exception);
        }
        catch (EngineEmbeddings.EmbeddingException exception)
        {
            throw new InvalidDataException(exception.Message, exception);
        }
    }

    /// <summary>One text without padding: see <see cref="Pooled(int[][], int, CancellationToken)"/>.</summary>
    internal float[] Pooled(int[] ids, CancellationToken cancellationToken) => Pooled([ids], ids.Length, cancellationToken)[0];

    /// <summary>
    /// The pooled vectors of one inference over <paramref name="texts"/> padded to <paramref name="paddedLength"/>, with the full size of the
    /// model and not normalized (engine sessions only). A vector that cannot be used has no finite value, so that a trial inference still
    /// recognizes such a model.
    /// </summary>
    internal float[][] Pooled(int[][] texts, int paddedLength, CancellationToken cancellationToken)
    {
        // The engine refuses texts without a token; they have no usable vector.
        var filled = texts.Where(ids => ids.Length > 0).ToArray();
        float[]?[] computed;
        try
        {
            computed = filled.Length == 0 ? [] : engine!.Run(filled, paddedLength, cancellationToken);
        }
        catch (EngineEmbeddings.EmbeddingException exception) when (exception.InnerException is { } cause)
        {
            // The exception of ONNX Runtime, which the callers handle.
            ExceptionDispatchInfo.Throw(cause);
            throw;
        }
        var next = 0;
        return Array.ConvertAll(texts, ids => (ids.Length > 0 ? computed[next++] : null) ?? Unusable());
    }

    /// <summary>
    /// Embeds <paramref name="texts"/> alone and, when <paramref name="maxBatchTokens"/> is above 1, again in padded batches (engine sessions only).
    /// Nothing is compared with stored vectors: the vector-space guard does that with the probes it keeps.
    /// </summary>
    /// <exception cref="OnnxRuntimeException">An inference failed.</exception>
    /// <exception cref="InvalidDataException">The tokenizer is damaged.</exception>
    internal EngineOnnx.EmbeddingDeviceCheck CheckDevice(IReadOnlyList<string> texts, int maxTokens, int maxBatchTokens, CancellationToken cancellationToken)
    {
        try
        {
            return engine!.CheckDevice(texts, stored: null, new EngineOnnx.EmbeddingDeviceCheckOptions { MaxTokens = maxTokens, MaxBatchTokens = maxBatchTokens },
                cancellationToken);
        }
        catch (EngineEmbeddings.EmbeddingException exception) when (exception.InnerException is OnnxRuntimeException cause)
        {
            ExceptionDispatchInfo.Throw(cause);
            throw;
        }
        catch (EngineEmbeddings.EmbeddingException exception)
        {
            throw new InvalidDataException(exception.Message, exception);
        }
    }

    private float[] Unusable()
    {
        var vector = new float[engine!.Model.ModelDimensions];
        Array.Fill(vector, float.NaN);
        return vector;
    }

    public void Dispose()
    {
        engine?.Dispose();
        Previous?.Dispose();
    }

    /// <summary>The tokenizer of the model as the engine asks for it; here it only names the id for the padding.</summary>
    private sealed class Padding(IEmbeddingTokenizer tokenizer) : EngineOnnx.IEmbeddingTokenizer
    {
        public int PadId => tokenizer.PadId;

        public int[] Encode(string text, int maxTokens) => tokenizer.Encode(text, maxTokens);
    }

    /// <summary>The engine's DirectML device with the threads this product has always used.</summary>
    private sealed class DirectMlDevice(int adapterIndex) : EngineOnnx.IExecutionProviderModule
    {
        private readonly EngineOnnx.IExecutionProviderModule device = EngineOnnx.ExecutionProviders.DirectMl(adapterIndex);

        public string DeviceId => device.DeviceId;

        public EngineEmbeddings.EmbeddingDeviceInfo Info => device.Info;

        public bool UsesBatches => device.UsesBatches;

        public bool AllowsConcurrentRuns => device.AllowsConcurrentRuns;

        public void Configure(SessionOptions options)
        {
            device.Configure(options);
            // The engine sets one thread. Operators without a DirectML kernel run on the CPU: 0 lets ONNX Runtime use all cores for them.
            options.IntraOpNumThreads = 0;
            options.InterOpNumThreads = 0;
        }
    }

    /// <summary>The graph this product adapted for DirectML (<see cref="OnnxGraphAdapter"/>), next to the model and its weights.</summary>
    private sealed class GraphFile(string path) : EngineOnnx.IModelGraphSource
    {
        public ValueTask<EngineOnnx.ModelGraphLease?> OpenGraphAsync(EngineOnnx.OnnxEmbeddingModel model, EngineEmbeddings.ModelFolderLease folder,
            string deviceId, CancellationToken cancellationToken = default) => ValueTask.FromResult<EngineOnnx.ModelGraphLease?>(new(Path.GetFullPath(path)));
    }
}
