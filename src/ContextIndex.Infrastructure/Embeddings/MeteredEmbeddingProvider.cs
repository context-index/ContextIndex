using System.Diagnostics;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Counts embeddings and times batches of a provider (contextindex.embeddings.*); everything else is passed through, including the token
/// count of the usage statistics (<see cref="EmbeddingTokenCount"/>: the inner provider's own count, else the estimate).
/// </summary>
internal sealed class MeteredEmbeddingProvider(IEmbeddingProvider inner) : ITokenCountingEmbeddingProvider, IDisposable
{
    public IEmbeddingProvider Inner => inner;

    /// <summary>The provider behind the metrics decorator (code that needs the concrete provider type).</summary>
    public static IEmbeddingProvider? Unwrap(IEmbeddingProvider? provider) => provider is MeteredEmbeddingProvider metered ? metered.Inner : provider;
    public string ModelKey => inner.ModelKey;
    public int Dimensions => inner.Dimensions;
    public int PreferredBatchSize => inner.PreferredBatchSize;

    public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => inner.CheckAvailabilityAsync(cancellationToken);

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
        MeasureAsync(inputs, purpose, () => inner.EmbedAsync(inputs, purpose, cancellationToken), cancellationToken);

    public Task<EmbeddingCallResult> EmbedCountingTokensAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
        MeasureAsync(inputs, purpose, () => EmbeddingTokenCount.EmbedAsync(inner, inputs, purpose, cancellationToken), cancellationToken);

    private async Task<T> MeasureAsync<T>(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, Func<Task<T>> embed, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var success = false;
        try
        {
            var result = await embed();
            success = true;
            return result;
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested || success)
                ProductMetrics.EmbeddingBatch(inner.ModelKey, purpose == EmbeddingPurpose.Query ? "query" : "passage", inputs.Count,
                    Stopwatch.GetElapsedTime(started).TotalSeconds, success);
        }
    }

    public void Dispose() => (inner as IDisposable)?.Dispose();
}
