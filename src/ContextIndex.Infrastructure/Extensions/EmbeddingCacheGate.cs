// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Extensions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Extensions;

/// <summary>
/// The <c>embedding-cache</c> extension point in the embedding path: before passages are embedded, the selected cache plugin is asked for
/// their vectors by model and text hash; only the misses are embedded, and the new vectors are offered to the cache. Without a selected,
/// licensed cache (or when it is slow or fails) every passage is embedded as before. Queries never pass the cache.
/// </summary>
public sealed class EmbeddingCacheGate(IExtensionPointResolver resolver, ILogger<EmbeddingCacheGate> logger, ExtensionUsageMeter? meter = null)
{
    /// <summary>How long a lookup may take before the batch is embedded without the cache.</summary>
    public static readonly TimeSpan LookupTimeout = TimeSpan.FromSeconds(2);

    /// <summary>True when a cache is in use (cheap; callers skip the cache path otherwise).</summary>
    public bool Active => resolver.Resolve<IEmbeddingCacheProvider>(PluginExtensionPoints.EmbeddingCache) is not null;

    /// <summary>Embeds <paramref name="inputs"/> through the cache: hits from the cache, misses through <paramref name="embed"/>.</summary>
    public async Task<EmbeddingCallResult> EmbedAsync(string modelKey, int dimensions, IReadOnlyList<string> inputs,
        Func<IReadOnlyList<string>, Task<EmbeddingCallResult>> embed, CancellationToken cancellationToken)
    {
        var cache = resolver.Resolve<IEmbeddingCacheProvider>(PluginExtensionPoints.EmbeddingCache);
        if (cache is null || inputs.Count == 0) return await embed(inputs);
        var hashes = inputs.Select(EmbeddingText.Hash).ToList();
        var key = new EmbeddingCacheKey(modelKey, dimensions);
        IReadOnlyList<float[]?>? found;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(LookupTimeout);
            found = await Task.Run(() => cache.Extension.LookupAsync(key, hashes, timeout.Token), timeout.Token).WaitAsync(timeout.Token);
            if (found is null || found.Count != inputs.Count) throw new InvalidDataException("The cache returned a list of another length.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            resolver.ReportFallback(PluginExtensionPoints.EmbeddingCache, cache.Key, ex is OperationCanceledException or TimeoutException
                ? "The lookup did not answer in time." : "The lookup failed: " + ex.GetType().Name);
            found = null;
        }
        var vectors = new float[]?[inputs.Count];
        var misses = new List<int>();
        for (var i = 0; i < inputs.Count; i++)
        {
            var vector = found?[i];
            // A vector of other dimensions, or one that is not finite, is never used (another vector space or a broken cache entry).
            if (vector is not null && vector.Length > 0 && (dimensions <= 0 || vector.Length == dimensions) && vector.All(float.IsFinite)) vectors[i] = vector;
            else misses.Add(i);
        }
        meter?.EmbeddingCache(inputs.Count - misses.Count, inputs.Count);
        long tokens = 0;
        var source = EmbeddingTokenSource.Estimate;
        // Vectors from the cache were not tokenized: their count stays unknown.
        var textTokens = new int?[inputs.Count];
        if (misses.Count > 0)
        {
            var computed = await embed(misses.Select(i => inputs[i]).ToList());
            tokens = computed.Tokens;
            source = computed.TokenSource;
            for (var m = 0; m < misses.Count; m++) vectors[misses[m]] = computed.Vectors[m];
            if (computed.TextTokens is { } counted)
                for (var m = 0; m < misses.Count; m++) textTokens[misses[m]] = counted[m];
            var entries = misses.Select((index, m) => new EmbeddingCacheEntry(hashes[index], computed.Vectors[m])).ToList();
            var storeKey = dimensions > 0 ? key : key with { Dimensions = computed.Vectors.FirstOrDefault()?.Length ?? 0 };
            _ = Task.Run(async () =>
            {
                var started = Stopwatch.GetTimestamp();
                try { await cache.Extension.StoreAsync(storeKey, entries, CancellationToken.None); }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "The embedding cache {Cache} did not store {Count} vectors ({Ms:0} ms)", cache.Key, entries.Count,
                        Stopwatch.GetElapsedTime(started).TotalMilliseconds);
                }
            }, CancellationToken.None);
        }
        return new EmbeddingCallResult(vectors.Select(v => v!).ToList(), tokens, source) { TextTokens = textTokens };
    }
}
