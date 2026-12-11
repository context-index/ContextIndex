// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;

namespace ContextIndex.Showcase;

/// <summary>
/// Offline fallback (<c>--hash-embeddings</c>): deterministic bag-of-words vectors instead of the real embedding model, like the E2E tests.
/// Not semantic; the dashboard then names the profile "hash".
/// </summary>
public sealed class HashEmbeddingProviderFactory : IEmbeddingProviderFactory
{
    public const string Id = "hash-showcase";
    public string ProviderId => Id;
    public string DisplayName => "Hash embeddings (showcase fallback)";
    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => new Provider(profile);

    private sealed class Provider(EmbeddingProfile profile) : IEmbeddingProvider
    {
        public string ModelKey => profile.ModelKey;
        public int Dimensions => 64;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(true, "ok"));

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken)
        {
            IReadOnlyList<float[]> result = inputs.Select(text =>
            {
                var vector = new float[64];
                foreach (var word in text.ToLowerInvariant().Split([' ', '\n', '.', ',', '(', ')', ':', ';'], StringSplitOptions.RemoveEmptyEntries))
                    vector[SHA256.HashData(Encoding.UTF8.GetBytes(word))[0] % 64] += 1;
                var norm = MathF.Sqrt(vector.Sum(v => v * v));
                if (norm > 0) for (var i = 0; i < vector.Length; i++) vector[i] /= norm;
                return vector;
            }).ToList();
            return Task.FromResult(result);
        }
    }
}
