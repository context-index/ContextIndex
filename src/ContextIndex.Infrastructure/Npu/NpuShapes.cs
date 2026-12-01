// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Infrastructure.Npu;

/// <summary>Cache keys of compiled NPU shapes.</summary>
public static class NpuCache
{
    /// <summary>
    /// The cache key of a model file on a provider for one shape: the model id, a hash of the file identity (catalog SHA-256, else size and
    /// time), the provider version and the shape. A new model file, provider or driver version compiles again.
    /// </summary>
    public static string CacheKey(string model, string fileIdentity, string? providerVersion, NpuShape shape)
    {
        var safe = new string(model.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? char.ToLowerInvariant(c) : '-').ToArray()).Trim('-');
        if (safe.Length > 60) safe = safe[..60];
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fileIdentity + "|" + (providerVersion ?? ""))))[..12];
        return string.Create(CultureInfo.InvariantCulture, $"{safe}-{hash}-{shape.Batch}x{shape.Sequence}");
    }
}

/// <summary>One fixed input shape an NPU session is compiled for: texts per call and tokens per text (shorter texts are padded).</summary>
public sealed record NpuShape(int Batch, int Sequence)
{
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Batch}x{Sequence}");
}

/// <summary>
/// The fixed shapes ("buckets") of an embedding model on an NPU. NPUs run compiled graphs of static shapes, so every text is padded to the
/// smallest bucket that holds it (the padding is masked and does not change the pooled vector) and every call is filled up to the bucket's
/// batch with copies of its last text (discarded). Measured on an AMD Ryzen AI 9 HX 370 NPU (VitisAI, multilingual-e5-small fp32 compiled to
/// BF16): 128 tokens 93 / 156 / 190 texts/s with 1 / 4 / 8 texts per call; 256 tokens 58 texts/s with 1. Each bucket compiles once (about
/// 2-3 minutes there) and is cached.
/// </summary>
public static class NpuShapes
{
    /// <summary>The bucket lengths (tokens); a model's maximum is added when it is between them.</summary>
    public static readonly IReadOnlyList<int> Lengths = [128, 256, 512];

    /// <summary>Inputs longer than this are not compiled for an NPU (the graph and its compilation grow with the square of the length).</summary>
    public const int MaxTokens = 512;

    /// <summary>Padded tokens per call (texts × length): 8 texts of 128 tokens, 4 of 256, 2 of 512.</summary>
    public const int TokensPerCall = 1024;

    /// <summary>The buckets for a model that embeds at most <paramref name="maxTokens"/> tokens per text; empty when it needs more than <see cref="MaxTokens"/>.</summary>
    public static IReadOnlyList<NpuShape> For(int maxTokens)
    {
        if (maxTokens > MaxTokens || maxTokens < 1) return [];
        var lengths = Lengths.Where(l => l < maxTokens).Append(maxTokens).Distinct().Order().ToList();
        return lengths.Select(l => new NpuShape(Math.Clamp(TokensPerCall / l, 1, 8), l)).ToList();
    }

    /// <summary>The smallest bucket that holds <paramref name="length"/> tokens, else the largest (the text was truncated to it already).</summary>
    public static NpuShape Pick(IReadOnlyList<NpuShape> buckets, int length) => buckets.FirstOrDefault(b => b.Sequence >= length) ?? buckets[^1];

    /// <summary>Groups text indexes (longest first) into calls: each call holds texts of one bucket, at most its batch.</summary>
    public static List<(NpuShape Shape, int[] Indexes)> Batches(int[] lengths, IReadOnlyList<NpuShape> buckets)
    {
        var calls = new List<(NpuShape, int[])>();
        foreach (var group in Enumerable.Range(0, lengths.Length).OrderByDescending(i => lengths[i]).GroupBy(i => Pick(buckets, lengths[i])))
            foreach (var chunk in group.Chunk(group.Key.Batch)) calls.Add((group.Key, chunk));
        return calls;
    }
}
