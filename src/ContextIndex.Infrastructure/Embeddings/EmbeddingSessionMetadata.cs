using Microsoft.ML.OnnxRuntime.Tensors;

namespace ContextIndex.Infrastructure.Embeddings;

internal sealed record EmbeddingSessionMetadata(string[] InputNames, string OutputName, EmbeddingPooling Pooling,
    Dictionary<string, (TensorElementType Type, int[] Dimensions)> PastInputs);
