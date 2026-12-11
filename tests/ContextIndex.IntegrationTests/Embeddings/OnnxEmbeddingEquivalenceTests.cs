// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Numerics.Tensors;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Embeddings;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The ONNX provider infers every text on its own (no padding) and in parallel. Its vectors must be independent of how
/// texts are grouped into calls and stay equivalent to the vectors stored by the previous implementation (padded batches
/// of 16 with intra-operator threads), so existing embeddings remain valid without re-embedding.
/// Needs the real model: set CONTEXTINDEX_TEST_MODEL_DIR.
/// </summary>
public sealed class OnnxEmbeddingEquivalenceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string? ModelDirectory => Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");

    private static string RequireModel()
    {
        var dir = ModelDirectory;
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with model.onnx and tokenizer.json.");
        return dir!;
    }

    private static OnnxEmbeddingProvider Provider(string dir, int? parallelism = null)
    {
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir);
        var models = Path.GetDirectoryName(dir)!;
        return parallelism is { } p ? new OnnxEmbeddingProvider(profile, models, p) : new OnnxEmbeddingProvider(profile, models);
    }

    /// <summary>Realistic passages: chunks of this repository's sources and documentation of very different lengths.</summary>
    internal static List<string> Passages()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources not found.");
        var files = Directory.EnumerateFiles(Path.Combine(root!, "docs"), "*.md")
            .Concat(Directory.EnumerateFiles(Path.Combine(root!, "src", "ContextIndex.Analyzers", "CSharp"), "*.cs"))
            .Order(StringComparer.Ordinal).ToList();
        var passages = new List<string> { "Orders", "Die Tabelle Bestellungen speichert alle Kundenaufträge." };
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            for (var offset = 0; offset < text.Length && passages.Count < 48; offset += 2400)
            {
                var length = Math.Min(text.Length - offset, 150 + (passages.Count * 397 % 2250));
                passages.Add(EmbeddingText.Compose(Path.GetFileName(file), null, text.Substring(offset, length)));
            }
        }
        return passages;
    }

    [Fact]
    public async Task Vectors_do_not_depend_on_call_grouping_order_or_parallelism()
    {
        var dir = RequireModel();
        var passages = Passages();
        using var parallel = Provider(dir);
        using var sequential = Provider(dir, parallelism: 1);
        var together = await parallel.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct);
        Assert.Equal(passages.Count, together.Count);

        var reversed = await parallel.EmbedAsync(Enumerable.Reverse(passages).ToList(), EmbeddingPurpose.Passage, Ct);
        var single = new List<float[]>();
        foreach (var passage in passages.Take(12)) single.AddRange(await sequential.EmbedAsync([passage], EmbeddingPurpose.Passage, Ct));
        for (var i = 0; i < passages.Count; i++)
        {
            Assert.Equal(384, together[i].Length);
            Assert.InRange(TensorPrimitives.Norm(together[i]), 0.999f, 1.001f);
            Assert.True(MaxDifference(together[i], reversed[passages.Count - 1 - i]) < 1e-5f, $"passage {i} depends on its position in the call");
            if (i < single.Count) Assert.True(MaxDifference(together[i], single[i]) < 1e-5f, $"passage {i} depends on its batch");
        }
    }

    [Fact]
    public async Task Vectors_match_the_previous_padded_batch_implementation()
    {
        var dir = RequireModel();
        var passages = Passages();
        using var provider = Provider(dir);
        var current = await provider.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct);
        var previous = PreviousImplementation(dir, passages.Select(p => "passage: " + p).ToList());

        // The int8 model quantizes activations per tensor, so with padded batches every vector also depended on its
        // batch-mates: the previous implementation itself varied by this much between batch compositions (measured on 5,000
        // chunks of dotnet/efcore: mean cosine 0.9980, minimum 0.9948). The unpadded vectors stay within that envelope.
        var cosines = current.Zip(previous, (a, b) => TensorPrimitives.CosineSimilarity(a, b)).ToList();
        Assert.True(cosines.Min() > 0.985f, $"minimum cosine {cosines.Min():F5}");
        Assert.True(cosines.Average() > 0.995f, $"mean cosine {cosines.Average():F5}");
        // Rankings are preserved: every passage's nearest neighbour among the previous vectors is its own previous vector.
        for (var i = 0; i < current.Count; i++)
        {
            var best = Enumerable.Range(0, previous.Count).MaxBy(j => TensorPrimitives.Dot(current[i], previous[j]));
            Assert.True(best == i || MaxDifference(previous[best], previous[i]) < 1e-3f, $"passage {i} is closest to previous vector {best}");
        }
    }

    [Fact]
    public async Task Concurrent_calls_share_the_session()
    {
        var dir = RequireModel();
        var passages = Passages().Take(16).ToList();
        using var provider = Provider(dir);
        var expected = await provider.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct);
        var calls = Enumerable.Range(0, 4).Select(_ => Task.Run(() => provider.EmbedAsync(passages, EmbeddingPurpose.Passage, Ct), Ct)).ToList();
        var query = await provider.EmbedAsync(["which tables does the order service write to"], EmbeddingPurpose.Query, Ct);
        Assert.Single(query);
        foreach (var result in await Task.WhenAll(calls))
            for (var i = 0; i < passages.Count; i++) Assert.True(MaxDifference(expected[i], result[i]) < 1e-5f);
    }

    private static float MaxDifference(float[] a, float[] b)
    {
        var max = 0f;
        for (var i = 0; i < a.Length; i++) max = Math.Max(max, Math.Abs(a[i] - b[i]));
        return max;
    }

    /// <summary>The provider as it was before: padded batches of 16 on one session with intra-operator threads.</summary>
    private static List<float[]> PreviousImplementation(string dir, List<string> texts)
    {
        var tokenizer = UnigramTokenizer.Load(Path.Combine(dir, "tokenizer.json"));
        using var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            ExecutionMode = ExecutionMode.ORT_SEQUENTIAL,
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 8),
            InterOpNumThreads = 1,
        };
        using var session = new InferenceSession(Path.Combine(dir, "model.onnx"), options);
        var vectors = new List<float[]>();
        foreach (var batch in texts.Chunk(16))
        {
            var encoded = batch.Select(t => tokenizer.Encode(t, 512)).ToList();
            var length = encoded.Max(e => e.Length);
            var ids = new long[batch.Length * length];
            var mask = new long[batch.Length * length];
            var types = new long[batch.Length * length];
            for (var b = 0; b < batch.Length; b++)
            {
                for (var i = 0; i < length; i++)
                {
                    var index = b * length + i;
                    if (i < encoded[b].Length) { ids[index] = encoded[b][i]; mask[index] = 1; }
                    else ids[index] = tokenizer.PadId;
                }
            }
            long[] shape = [batch.Length, length];
            using var idsValue = OrtValue.CreateTensorValueFromMemory(ids, shape);
            using var maskValue = OrtValue.CreateTensorValueFromMemory(mask, shape);
            using var typesValue = OrtValue.CreateTensorValueFromMemory(types, shape);
            var names = session.InputMetadata.Keys.ToList();
            var values = names.Select(n => n switch { "input_ids" => idsValue, "attention_mask" => maskValue, _ => typesValue }).ToList();
            using var runOptions = new RunOptions();
            using var outputs = session.Run(runOptions, names, values, ["last_hidden_state"]);
            var hidden = outputs[0].GetTensorDataAsSpan<float>();
            const int dims = 384;
            for (var b = 0; b < batch.Length; b++)
            {
                var vector = new float[dims];
                var count = 0;
                for (var t = 0; t < length; t++)
                {
                    if (mask[b * length + t] == 0) continue;
                    TensorPrimitives.Add(vector, hidden.Slice((b * length + t) * dims, dims), vector);
                    count++;
                }
                TensorPrimitives.Divide(vector, count, vector);
                TensorPrimitives.Divide(vector, TensorPrimitives.Norm(vector), vector);
                vectors.Add(vector);
            }
        }
        return vectors;
    }
}
