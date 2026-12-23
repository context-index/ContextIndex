// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Runtime.ExceptionServices;
using Microsoft.ML.OnnxRuntime;
using EngineEmbeddings = ContextIndex.Engine.Embeddings;
using EngineOnnx = ContextIndex.Engine.Embeddings.Onnx;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// A model on the CPU: a session of ContextIndex Engine, or the previous one of this product (<c>ContextIndex:Embeddings:EngineInference</c> =
/// <c>false</c>, and models the engine has no definition for). Both have the same options and compute the same vectors. Safe to use from
/// several threads.
/// </summary>
internal sealed class CpuEmbeddingSession : IDisposable
{
    private readonly EngineOnnx.OnnxEmbeddingSession? engine;

    public CpuEmbeddingSession(InferenceSession previous) => Previous = previous;

    private CpuEmbeddingSession(EngineOnnx.OnnxEmbeddingSession engine) => this.engine = engine;

    /// <summary>The previous session, which the provider runs itself; null for a session of the engine.</summary>
    public InferenceSession? Previous { get; }

    /// <summary>
    /// The engine needs the pooling and the vector size before it loads a model. Both are unknown for models copied by hand that the catalog
    /// does not know, and the size during the trial of some Hugging Face models.
    /// </summary>
    public static bool EngineSupports(CatalogModel? model) => model is { Dimensions: > 0, Pooling: not EmbeddingPooling.Auto };

    /// <summary>Loads the model with the engine. Blocks; <paramref name="cancellationToken"/> also stops a load that runs.</summary>
    /// <exception cref="InvalidDataException">
    /// The engine does not know the inputs or outputs of the model, or its vectors have another size than <paramref name="model"/> says.
    /// </exception>
    /// <exception cref="OnnxRuntimeException">ONNX Runtime cannot load the model.</exception>
    public static CpuEmbeddingSession OpenEngine(CatalogModel model, string modelDirectory, IEmbeddingTokenizer tokenizer, CancellationToken cancellationToken)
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
        CpuEmbeddingSession? session = null;
        try
        {
            using var folder = new EngineEmbeddings.ModelFolderLease(modelDirectory);
            session = new CpuEmbeddingSession(EngineOnnx.OnnxEmbeddingSession
                .OpenAsync(definition, folder, EngineOnnx.ExecutionProviders.Cpu, new Padding(tokenizer), cancellationToken).GetAwaiter().GetResult());
            // The size of the vectors is only known after an inference.
            session.Pooled(tokenizer.Encode("warm-up", 32), cancellationToken);
            var opened = session;
            session = null;
            return opened;
        }
        catch (EngineEmbeddings.EmbeddingException exception) when (exception.InnerException is { } cause)
        {
            ExceptionDispatchInfo.Throw(cause);
            throw;
        }
        catch (EngineEmbeddings.EmbeddingException exception)
        {
            throw new InvalidDataException(exception.Message, exception);
        }
        finally
        {
            session?.Dispose();
        }
    }

    /// <summary>
    /// The pooled vector of one text, with the full size of the model and not normalized (engine sessions only). A vector that cannot be used
    /// has no finite value, so that a trial inference still recognizes such a model.
    /// </summary>
    public float[] Pooled(int[] ids, CancellationToken cancellationToken)
    {
        try
        {
            if (ids.Length > 0 && engine!.Run([ids], ids.Length, cancellationToken)[0] is { } vector) return vector;
            var unusable = new float[engine!.Model.ModelDimensions];
            Array.Fill(unusable, float.NaN);
            return unusable;
        }
        catch (EngineEmbeddings.EmbeddingException exception) when (exception.InnerException is { } cause)
        {
            // The exception of ONNX Runtime, which the callers handle.
            ExceptionDispatchInfo.Throw(cause);
            throw;
        }
    }

    public void Dispose()
    {
        engine?.Dispose();
        Previous?.Dispose();
    }

    /// <summary>The tokenizer of the model as the engine asks for it; texts of one call are never padded here.</summary>
    private sealed class Padding(IEmbeddingTokenizer tokenizer) : EngineOnnx.IEmbeddingTokenizer
    {
        public int PadId => tokenizer.PadId;

        public int[] Encode(string text, int maxTokens) => tokenizer.Encode(text, maxTokens);
    }
}
