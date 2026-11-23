using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Storage;
using ContextIndex.Core.Text;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Modules.Indexing.Embedding;

/// <param name="Tokens">Tokens sent to the embedding model for the stored vectors (see <see cref="EmbeddingIndexer.EmbedBatchAsync"/>).</param>
public sealed record EmbeddingRunResult(int Embedded, long Pending, string? Message, bool Degraded, long Tokens = 0);

/// <summary>
/// Computes missing vectors for a project's chunks. Vectors are cached by (model, text hash), so unchanged
/// content is never embedded twice and switching models never mixes vector spaces.
/// </summary>
public sealed class EmbeddingIndexer(IKnowledgeIndexWriter writer, IEmbeddingService embeddingService, ILogger<EmbeddingIndexer> logger)
{
    private const int FetchSize = 256;

    public async Task<EmbeddingRunResult> EmbedProjectAsync(string projectId, Action<int, int>? progress, CancellationToken cancellationToken)
    {
        var provider = await embeddingService.GetProviderForProjectAsync(projectId, cancellationToken);
        if (provider is null) return new EmbeddingRunResult(0, 0, "Semantic search is disabled for this project (no embedding profile).", false);

        var availability = await provider.CheckAvailabilityAsync(cancellationToken);
        var projects = new[] { projectId };
        if (!availability.Available)
        {
            var waiting = await writer.CountPendingEmbeddingsAsync(provider.ModelKey, projects, cancellationToken);
            return new EmbeddingRunResult(0, waiting, $"Embedding model unavailable: {availability.Message}", true);
        }

        var total = (int)Math.Min(int.MaxValue, await writer.CountPendingEmbeddingsAsync(provider.ModelKey, projects, cancellationToken));
        var done = 0;
        long tokens = 0;
        // Local providers that parallelize internally (ONNX) take larger calls; remote servers keep small requests.
        var batchSize = Math.Clamp(provider.PreferredBatchSize, 1, FetchSize);
        var fetchSize = FetchSize - FetchSize % batchSize;
        progress?.Invoke(0, total);
        while (!cancellationToken.IsCancellationRequested)
        {
            var work = await writer.GetPendingEmbeddingsAsync(provider.ModelKey, projects, fetchSize, cancellationToken);
            if (work.Count == 0) break;
            var before = done;
            foreach (var batch in work.Chunk(batchSize))
            {
                EmbeddingCallResult call;
                try
                {
                    call = await EmbedBatchAsync(provider, batch.Select(w => w.Text).ToList(), cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Embedding failed for project {Project}", projectId);
                    var remaining = await writer.CountPendingEmbeddingsAsync(provider.ModelKey, projects, cancellationToken);
                    return new EmbeddingRunResult(done, remaining, $"Embedding failed: {ex.Message}", true, tokens);
                }
                var vectors = call.Vectors;
                if (vectors.Count != batch.Length)
                    return new EmbeddingRunResult(done, total - done, "Embedding provider returned an unexpected number of vectors.", true, tokens);
                var pairs = batch.Zip(vectors, (w, v) => (w.TextHash, v)).ToList();
                await writer.StoreEmbeddingsAsync(projectId, provider.ModelKey, provider.Dimensions, pairs, cancellationToken);
                done += batch.Length;
                tokens += call.Tokens;
                progress?.Invoke(done, Math.Max(total, done));
            }
            if (done == before) break; // no progress guard
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new EmbeddingRunResult(done, 0, null, false, tokens);
    }

    /// <summary>
    /// Embeds one batch with the tokens sent to the model: the count of the built-in providers (<see cref="ITokenCountingEmbeddingProvider"/>:
    /// the local tokenizer's ids, or the server's usage field, else an estimate), for other providers (plugins)
    /// <see cref="EmbeddingText.EstimateTokens"/> of the texts.
    /// </summary>
    internal static async Task<EmbeddingCallResult> EmbedBatchAsync(IEmbeddingProvider provider, IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        if (provider is ITokenCountingEmbeddingProvider counting)
            return await counting.EmbedCountingTokensAsync(texts, EmbeddingPurpose.Passage, cancellationToken);
        var vectors = await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, cancellationToken);
        return new EmbeddingCallResult(vectors, texts.Sum(t => (long)EmbeddingText.EstimateTokens(t)), EmbeddingTokenSource.Estimate);
    }
}
