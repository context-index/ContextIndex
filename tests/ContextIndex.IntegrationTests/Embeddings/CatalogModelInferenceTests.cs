// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The built-in ONNX provider runs every catalog model (tokenizer, model inputs such as position ids and an empty key/value
/// cache, external weight files, pooling) and reproduces the vectors of a reference pipeline (Hugging Face <c>tokenizers</c> +
/// ONNX Runtime for Python with the pooling of the model card; <c>TestData/embeddings-reference</c>). Needs the models: set
/// CONTEXTINDEX_TEST_MODELS_ROOT to a folder with one sub-folder per catalog model id. Models that are not present are skipped.
/// </summary>
public sealed class CatalogModelInferenceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Models => new(ModelCatalog.EmbeddingGemmaId, ModelCatalog.Qwen3EmbeddingId, ModelCatalog.ArcticEmbedId, ModelCatalog.BgeM3Id);

    private static (string Root, CatalogModel Model) Require(string id)
    {
        var root = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT");
        var model = ModelCatalog.Find(id)!;
        Assert.SkipWhen(root is null || !model.Files.All(f => File.Exists(Path.Combine(root, id, f.LocalName))),
            $"Set CONTEXTINDEX_TEST_MODELS_ROOT to a folder with the files of {id} ({string.Join(", ", model.Files.Select(f => f.LocalName))}).");
        return (root!, model);
    }

    [Theory]
    [MemberData(nameof(Models))]
    public async Task Vectors_match_the_reference_pipeline(string id)
    {
        var (root, model) = Require(id);
        var references = JsonSerializer.Deserialize<List<Reference>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "embeddings-reference", id + ".json")),
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        using var provider = new OnnxEmbeddingProvider(ModelCatalog.CreateProfile(model, "test", id), root, 2);
        Assert.True((await provider.CheckAvailabilityAsync(Ct)).Available);
        foreach (var reference in references)
        {
            var purpose = reference.Purpose == "query" ? EmbeddingPurpose.Query : EmbeddingPurpose.Passage;
            var vector = (await provider.EmbedAsync([reference.Text], purpose, Ct))[0];
            Assert.Equal(model.Dimensions, vector.Length);
            Assert.InRange(MathF.Sqrt(vector.Sum(x => x * x)), 0.999f, 1.001f);
            var cosine = vector.Zip(reference.Vector, (a, b) => (double)a * b).Sum();
            Assert.True(cosine > 0.998, $"{id} {reference.Purpose}: cosine to the reference vector is {cosine:0.00000}.");
        }
    }

    [Theory]
    [MemberData(nameof(Models))]
    public async Task Cross_lingual_paraphrases_are_closer_than_unrelated_text(string id)
    {
        var (root, model) = Require(id);
        using var provider = new OnnxEmbeddingProvider(ModelCatalog.CreateProfile(model, "test", id), root, 4);
        var query = (await provider.EmbedAsync(["Wie storniere ich eine Bestellung?"], EmbeddingPurpose.Query, Ct))[0];
        var passages = await provider.EmbedAsync(
        [
            "To cancel an order, call OrderService.Cancel(orderId); the payment is refunded automatically.",
            "Der Wetterbericht für morgen meldet Regen in Berlin.",
        ], EmbeddingPurpose.Passage, Ct);
        static double Dot(float[] a, float[] b) => a.Zip(b, (x, y) => (double)x * y).Sum();
        Assert.True(Dot(query, passages[0]) > Dot(query, passages[1]) + 0.05, $"{id}: {Dot(query, passages[0]):0.000} vs {Dot(query, passages[1]):0.000}");
    }

    [Fact]
    public async Task Matryoshka_dimensions_truncate_and_renormalize_the_full_vector()
    {
        var (root, model) = Require(ModelCatalog.EmbeddingGemmaId);
        using var full = new OnnxEmbeddingProvider(ModelCatalog.CreateProfile(model, "full", "full"), root, 1);
        var smallProfile = ModelCatalog.CreateProfile(model, "small", "small", 256);
        Assert.Equal(256, smallProfile.Dimensions);
        Assert.NotEqual(ModelCatalog.CreateProfile(model, "full", "full").ModelKey, smallProfile.ModelKey);
        using var small = new OnnxEmbeddingProvider(smallProfile, root, 1);
        const string text = "Die Tabelle Bestellungen speichert alle Kundenaufträge.";
        var a = (await full.EmbedAsync([text], EmbeddingPurpose.Passage, Ct))[0];
        var b = (await small.EmbedAsync([text], EmbeddingPurpose.Passage, Ct))[0];
        Assert.Equal(256, b.Length);
        var expected = EmbeddingPoolingMath.Finish(a, 256);
        Assert.All(expected.Zip(b), p => Assert.Equal(p.First, p.Second, 4));
    }

    private sealed record Reference(string Purpose, string Text, float[] Vector);
}
