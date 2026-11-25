using System.Diagnostics;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Counts embeddings and times batches of a provider (contextindex.embeddings.*) and marks the profile as busy while a call runs
/// (<see cref="EmbeddingActivity"/>); everything else is passed through, including the token
/// count of the usage statistics (<see cref="EmbeddingTokenCount"/>: the inner provider's own count, else the estimate).
/// </summary>
internal sealed class MeteredEmbeddingProvider(IEmbeddingProvider inner, string? profileId = null, EmbeddingActivity? activity = null,
    Extensions.EmbeddingCacheGate? cache = null)
    : ITokenCountingEmbeddingProvider, IEmbeddingCapacity, IDisposable
{
    public IEmbeddingProvider Inner => inner;

    /// <summary>The provider behind the metrics decorator (code that needs the concrete provider type).</summary>
    public static IEmbeddingProvider? Unwrap(IEmbeddingProvider? provider) => provider is MeteredEmbeddingProvider metered ? metered.Inner : provider;
    public string ModelKey => inner.ModelKey;
    public int Dimensions => inner.Dimensions;
    public int PreferredBatchSize => inner.PreferredBatchSize;
    public int MaxConcurrentCalls => (inner as IEmbeddingCapacity)?.MaxConcurrentCalls ?? 1;
    public bool OnGpu => (inner as IEmbeddingCapacity)?.OnGpu ?? false;
    public int BatchTokens => (inner as IEmbeddingCapacity)?.BatchTokens ?? 0;

    public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => inner.CheckAvailabilityAsync(cancellationToken);

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
        Cached(purpose)
            ? (await EmbedCountingTokensAsync(inputs, purpose, cancellationToken)).Vectors
            : await MeasureAsync(inputs, purpose, () => inner.EmbedAsync(inputs, purpose, cancellationToken), cancellationToken);

    public Task<EmbeddingCallResult> EmbedCountingTokensAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
        Cached(purpose)
            // Passages through the embedding cache plugin (embedding-cache extension point): only the misses reach the model.
            ? cache!.EmbedAsync(inner.ModelKey, inner.Dimensions, inputs, misses =>
                MeasureAsync(misses, purpose, () => EmbeddingTokenCount.EmbedAsync(inner, misses, purpose, cancellationToken), cancellationToken), cancellationToken)
            : MeasureAsync(inputs, purpose, () => EmbeddingTokenCount.EmbedAsync(inner, inputs, purpose, cancellationToken), cancellationToken);

    private bool Cached(EmbeddingPurpose purpose) => purpose == EmbeddingPurpose.Passage && cache is { Active: true };

    private async Task<T> MeasureAsync<T>(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, Func<Task<T>> embed, CancellationToken cancellationToken)
    {
        // The live model cards: this profile is embedding now (a counter and a timestamp per call).
        using var running = profileId is not null ? activity?.Begin(profileId, purpose) : null;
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
