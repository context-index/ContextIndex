// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;

namespace ContextIndex.E2ETests.Infrastructure;

/// <summary>
/// Deterministic bag-of-words hashing embeddings (tests only, not a semantic model): texts sharing words get similar
/// vectors, which is enough to exercise semantic and hybrid search end to end without model files.
/// </summary>
public sealed class HashEmbeddingProviderFactory : IEmbeddingProviderFactory
{
    public const string Id = "hash-test";
    public string ProviderId => Id;
    public string DisplayName => "Hash embeddings (tests)";
    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => new Provider(profile, this);

    /// <summary>
    /// Blocks every query embedding synchronously for up to this long, like a long synchronous step (a local ONNX model, a
    /// SQLite statement); it ends early, with <see cref="OperationCanceledException"/>, when the search is cancelled (an
    /// interrupted statement). Tests of a slow search; zero by default.
    /// </summary>
    public TimeSpan QueryDelay { get; set; }

    /// <summary>Slows every indexing (passage) call by this long, so a run stays observable (live views); zero by default.</summary>
    public TimeSpan PassageDelay { get; set; }

    /// <summary>Completed when a delayed query embedding observed its cancellation (replace it before each test).</summary>
    public TaskCompletionSource QueryCancelled { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Completed when a delayed query embedding started (replace it before each test).</summary>
    public TaskCompletionSource QueryStarted { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed class Provider(EmbeddingProfile profile, HashEmbeddingProviderFactory factory) : IEmbeddingProvider
    {
        public string ModelKey => profile.ModelKey;
        public int Dimensions => 64;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            if (purpose == EmbeddingPurpose.Query && factory.QueryDelay > TimeSpan.Zero)
            {
                factory.QueryStarted.TrySetResult();
                if (cancellationToken.WaitHandle.WaitOne(factory.QueryDelay))
                {
                    factory.QueryCancelled.TrySetResult();
                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
            if (purpose == EmbeddingPurpose.Passage && factory.PassageDelay is { } passageDelay && passageDelay > TimeSpan.Zero
                && cancellationToken.WaitHandle.WaitOne(passageDelay))
                cancellationToken.ThrowIfCancellationRequested();
            var result = inputs.Select(text =>
            {
                var vector = new float[64];
                foreach (var word in text.ToLowerInvariant().Split([' ', '\n', '.', ',', '(', ')', ':', ';'], StringSplitOptions.RemoveEmptyEntries))
                {
                    var hash = SHA256.HashData(Encoding.UTF8.GetBytes(word));
                    vector[hash[0] % 64] += 1;
                }
                var norm = MathF.Sqrt(vector.Sum(v => v * v));
                if (norm > 0) for (var i = 0; i < vector.Length; i++) vector[i] /= norm;
                return vector;
            }).ToList();
            return Task.FromResult<IReadOnlyList<float[]>>(result);
        }
    }
}
