// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Numerics.Tensors;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.IntegrationTests.Embeddings.HuggingFace;
using Microsoft.ML.OnnxRuntime;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>
/// The tokenizers, the pooling and the CPU session of ContextIndex Engine give exactly what the previous code of this product gives
/// (<c>ContextIndex:Embeddings:EngineInference</c> = <c>false</c>), so stored vectors stay valid. Small generated models run everywhere; the
/// catalog models run when CONTEXTINDEX_TEST_MODELS_ROOT (one sub-folder per model id) or CONTEXTINDEX_TEST_MODEL_DIR is set.
/// </summary>
public sealed class EngineInferenceTests(ITestOutputHelper output)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Texts of many scripts, with special tokens, control characters, long words and characters outside the basic plane.</summary>
    private static List<string> Texts()
    {
        string[] parts =
        [
            "Orders", "Die Tabelle Bestellungen speichert alle Kundenaufträge.", "Café, Résumé? STRASSE Straße", "ΟΔΟΣ ορος", "订单 数据库 abc", "注文を取り消す",
            "الطلبات المحفوظة في قاعدة البيانات", "заказы клиентов", "👩‍💻 deploys 🚀", "a\u0301 e\u0301 ﬁ ½ Å", "<s> </s> [MASK] [SEP] <|endoftext|> <bos> <eos> <pad>",
            "\t\r\n\n\n  spaces   ", "\u0000\u0007\u200b\u200d\ufeff\ufffd", new string('x', 400), "public async Task<int> RunAsync(CancellationToken token) => await x?.y ?? 0;",
            "hi hié ab abc cancelled the orders was", "", " ", "SELECT * FROM [dbo].[Orders] WHERE Id = @id -- comment",
        ];
        var texts = new List<string>(parts);
        var random = new Random(20261223);
        for (var i = 0; i < 200; i++) texts.Add(string.Join(random.Next(3) == 0 ? "" : " ", Enumerable.Range(0, random.Next(1, 40)).Select(_ => parts[random.Next(parts.Length)])));
        return texts;
    }

    public static TheoryData<string> SmallTokenizers => new("wordpiece", "byte-level", "sentencepiece", "unigram");

    private static string TokenizerJson(string kind) => kind switch
    {
        "wordpiece" => WordPieceTokenizerTests.SyntheticJson,
        "byte-level" => TokenizerAndPoolingTests.ByteLevelJson,
        "sentencepiece" => TokenizerAndPoolingTests.SentencePieceJson,
        _ => UnigramJson,
    };

    /// <summary>SentencePiece Unigram as in the XLM-RoBERTa family, without its table of characters (the catalog models cover that).</summary>
    private const string UnigramJson = """
        {
          "added_tokens": [ { "id": 0, "content": "<s>", "special": true }, { "id": 1, "content": "<pad>", "special": true },
                            { "id": 2, "content": "</s>", "special": true }, { "id": 3, "content": "<unk>", "special": true },
                            { "id": 13, "content": "[MASK]", "special": true, "lstrip": true, "rstrip": true } ],
          "normalizer": { "type": "Replace", "pattern": { "Regex": " {2,}" }, "content": " " },
          "model": { "type": "Unigram", "unk_id": 3,
            "vocab": [ ["<s>", 0], ["<pad>", 0], ["</s>", 0], ["<unk>", 0], ["\u2581", -3.5], ["\u2581order", -4.5], ["s", -3], ["order", -6],
                       ["\u2581hi", -5], ["h", -7], ["i", -7.5], ["cancel", -6.5], ["led", -5.5], ["[MASK]", 0], ["ab", -4], ["a", -5], ["b", -5] ] }
        }
        """;

    [Theory]
    [MemberData(nameof(SmallTokenizers))]
    public void Small_tokenizers_give_the_previous_ids(string kind)
    {
        using var folder = new TemporaryFolder();
        var path = Path.Join(folder.Path, ModelCatalog.TokenizerFileName);
        File.WriteAllText(path, TokenizerJson(kind), new UTF8Encoding(false));
        AssertSameTokens(path);
    }

    /// <summary>
    /// Models from Hugging Face whose ids changed in the engine with 0.1.0-preview.5: the product keeps the ids its stored vectors were made
    /// from, with the engine's switch for Unigram and with its own tokenizer for byte-level BPE.
    /// </summary>
    [Theory]
    [InlineData("unigram, whitespace and metaspace", false)]
    [InlineData("use_regex missing", true)]
    [InlineData("use_regex null", true)]
    [InlineData("space added after another step", true)]
    [InlineData("added token with lstrip", true)]
    [InlineData("added token as a whole word", true)]
    public void Models_the_engine_reads_differently_now_keep_their_ids(string kind, bool previousTokenizer)
    {
        var json = kind switch
        {
            "use_regex missing" => Changed(", \"use_regex\": false", ""),
            "use_regex null" => Changed("\"use_regex\": false", "\"use_regex\": null"),
            "space added after another step" => Changed("\"add_prefix_space\": false", "\"add_prefix_space\": true"),
            "added token with lstrip" => Changed("\"special\": true }", "\"special\": true, \"lstrip\": true }"),
            "added token as a whole word" => Changed("\"special\": true }", "\"special\": true, \"single_word\": true }"),
            _ => UnigramJson.Replace("  \"model\": {", """
                  "pre_tokenizer": { "type": "Sequence", "pretokenizers": [ { "type": "WhitespaceSplit" },
                    { "type": "Metaspace", "replacement": "\u2581", "prepend_scheme": "always", "split": true } ] },
                  "model": {
                """, StringComparison.Ordinal),
        };
        using var folder = new TemporaryFolder();
        var path = Path.Join(folder.Path, ModelCatalog.TokenizerFileName);
        File.WriteAllText(path, json, new UTF8Encoding(false));
        Assert.Equal(previousTokenizer, EmbeddingTokenizer.Load(path) is BpeTokenizer);
        AssertSameTokens(path, previousTokenizer);

        static string Changed(string from, string to)
        {
            Assert.Contains(from, TokenizerAndPoolingTests.ByteLevelJson, StringComparison.Ordinal);
            return TokenizerAndPoolingTests.ByteLevelJson.Replace(from, to, StringComparison.Ordinal);
        }
    }

    private static int AssertSameTokens(string path, bool previousTokenizer = false)
    {
        var engine = EmbeddingTokenizer.Load(path);
        var previous = EmbeddingTokenizer.Load(path, useEngine: false);
        Assert.Equal(previousTokenizer, engine.GetType() == previous.GetType());
        Assert.Equal(previous.PadId, engine.PadId);
        var compared = 0;
        foreach (var text in Texts())
        {
            foreach (var limit in new[] { 16, 512 })
            {
                var expected = Outcome(() => previous.Encode(text, limit));
                Assert.Equal(expected, Outcome(() => engine.Encode(text, limit)));
                compared++;
            }
        }
        return compared;

        // A text a tokenizer refuses (a character without a token) is refused by both, with the same kind of exception.
        static string Outcome(Func<int[]> encode)
        {
            try { return string.Join(',', encode()); }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException or KeyNotFoundException) { return ex.GetType().Name; }
        }
    }

    [Fact]
    public void A_tokenizer_that_cannot_be_read_fails_as_before()
    {
        using var folder = new TemporaryFolder();
        var path = Path.Join(folder.Path, ModelCatalog.TokenizerFileName);
        foreach (var useEngine in new[] { true, false })
        {
            File.Delete(path);
            Assert.Throws<FileNotFoundException>(() => EmbeddingTokenizer.Load(path, useEngine));
            File.WriteAllText(path, "{ not json");
            Assert.ThrowsAny<JsonException>(() => EmbeddingTokenizer.Load(path, useEngine));
            File.WriteAllText(path, """{ "model": { "type": "WordLevel" } }""");
            Assert.Contains("WordLevel", Assert.Throws<InvalidDataException>(() => EmbeddingTokenizer.Load(path, useEngine)).Message);
        }
    }

    [Fact]
    public void Pooling_and_normalization_are_bit_identical_to_the_previous_code()
    {
        var random = new Random(6);
        foreach (var (rows, length, dimensions) in new[] { (1, 1, 3), (1, 17, 384), (3, 32, 768), (2, 5, 1024) })
        {
            var states = Enumerable.Range(0, rows * length * dimensions).Select(_ => (float)(random.NextDouble() * 8 - 4)).ToArray();
            for (var row = 0; row < rows; row++)
            {
                var tokens = random.Next(1, length + 1);
                foreach (var pooling in new[] { EmbeddingPooling.Mean, EmbeddingPooling.Cls, EmbeddingPooling.LastToken })
                {
                    var expected = PreviousPool(pooling, states, row, length, tokens, dimensions);
                    var actual = EmbeddingPoolingMath.Pool(pooling, states, row, length, tokens, dimensions);
                    AssertSameBits(expected, actual);
                    foreach (var size in new[] { 0, dimensions, Math.Max(1, dimensions / 3) })
                        AssertSameBits(PreviousFinish([.. expected], size), EmbeddingPoolingMath.Finish(actual, size));
                }
            }
        }
        // Vectors without a direction are kept, not replaced by an error.
        Assert.Equal([0f, 0f], EmbeddingPoolingMath.Finish([0f, 0f, 1f], 2));
        Assert.True(float.IsNaN(EmbeddingPoolingMath.Finish([float.NaN, 1f], 0)[0]));
    }

    [Theory]
    [InlineData(EmbeddingPooling.Mean)]
    [InlineData(EmbeddingPooling.Cls)]
    [InlineData(EmbeddingPooling.LastToken)]
    public async Task A_small_model_gives_bit_identical_vectors_on_every_cpu_path(EmbeddingPooling pooling)
    {
        using var folder = new TemporaryFolder();
        var profile = SmallModel(folder.Path, pooling);
        var texts = Enumerable.Range(1, 24).Select(i => string.Concat(Enumerable.Repeat("The orders / trial: order cancelled. ", i))).ToList();
        foreach (var parallelism in new[] { 1, 4 })
        {
            using var engine = Provider(profile, folder.Path, engine: true, parallelism);
            using var previous = Provider(profile, folder.Path, engine: false, parallelism);
            foreach (var purpose in new[] { EmbeddingPurpose.Passage, EmbeddingPurpose.Query })
            {
                var expected = await previous.EmbedCountingTokensAsync(texts, purpose, Ct);
                var actual = await engine.EmbedCountingTokensAsync(texts, purpose, Ct);
                Assert.Equal(expected.Tokens, actual.Tokens);
                for (var i = 0; i < texts.Count; i++) AssertSameBits(expected.Vectors[i], actual.Vectors[i]);
            }
            Assert.Equal(previous.ExecutionStatus, engine.ExecutionStatus);
        }
    }

    [Fact]
    public void The_setting_and_the_model_decide_which_session_is_used()
    {
        Assert.True(new EmbeddingOptions().EngineInference);
        Assert.All(ModelCatalog.Models, model => Assert.True(LocalEmbeddingSession.EngineSupports(model), model.Id));
        Assert.False(LocalEmbeddingSession.EngineSupports(null));
        Assert.False(LocalEmbeddingSession.EngineSupports(ModelCatalog.Models[0] with { Dimensions = 0 }));
        Assert.False(LocalEmbeddingSession.EngineSupports(ModelCatalog.Models[0] with { Pooling = EmbeddingPooling.Auto }));
    }

    [Fact]
    public async Task A_model_the_engine_does_not_know_runs_on_the_previous_session()
    {
        using var folder = new TemporaryFolder();
        // The previous code takes the first output of a model without a known output name.
        var profile = SmallModel(folder.Path, EmbeddingPooling.Mean, new TinyOnnx.Options { OutputName = "hidden_states" });
        Assert.Throws<InvalidDataException>(() => OpenEngine(folder.Path, profile, Ct).Dispose());
        using var engine = Provider(profile, folder.Path, engine: true);
        using var previous = Provider(profile, folder.Path, engine: false);
        AssertSameBits((await previous.EmbedAsync(["order cancelled"], EmbeddingPurpose.Query, Ct))[0], (await engine.EmbedAsync(["order cancelled"], EmbeddingPurpose.Query, Ct))[0]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Another_vector_size_than_declared_is_reported_with_both_sizes(bool engine)
    {
        using var folder = new TemporaryFolder();
        var wrong = SmallModel(folder.Path, EmbeddingPooling.Mean, dimensions: 16);
        // Found when the model loads; the previous session then reports it.
        if (engine) Assert.Throws<InvalidDataException>(() => OpenEngine(folder.Path, wrong, Ct).Dispose());
        using var provider = Provider(wrong, folder.Path, engine);
        var failure = await Assert.ThrowsAsync<InvalidDataException>(() => provider.EmbedAsync(["order cancelled"], EmbeddingPurpose.Query, Ct));
        Assert.Equal("Model returned 8 dimensions, profile expects 16.", failure.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_damaged_model_is_reported_as_before(bool engine)
    {
        using var folder = new TemporaryFolder();
        var profile = SmallModel(folder.Path, EmbeddingPooling.Mean);
        File.WriteAllBytes(Path.Join(folder.Path, profile.Model, ModelCatalog.ModelFileName), [1, 2, 3]);
        using var provider = Provider(profile, folder.Path, engine);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.EmbedAsync(["order cancelled"], EmbeddingPurpose.Query, Ct));
        Assert.IsType<OnnxRuntimeException>(failure.InnerException);
        Assert.False((await provider.CheckAvailabilityAsync(Ct)).Available);
    }

    [Fact]
    public void A_cancelled_load_creates_no_session()
    {
        using var folder = new TemporaryFolder();
        var profile = SmallModel(folder.Path, EmbeddingPooling.Mean);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => OpenEngine(folder.Path, profile, stop.Token).Dispose());
        using var session = OpenEngine(folder.Path, profile, Ct);
        Assert.Null(session.Previous);
        Assert.ThrowsAny<OperationCanceledException>(() => session.Pooled([1, 2], stop.Token));
        Assert.Equal(8, session.Pooled([1, 2], Ct).Length);
        // No token at all: no usable vector, not a failed call.
        Assert.All(session.Pooled([], Ct), value => Assert.True(float.IsNaN(value)));
    }

    public static TheoryData<string> CatalogModels => [.. ModelCatalog.Models.Select(m => m.Id)];

    /// <summary>Every shipped model: the same tokens and the same bits, also for shortened vectors and the probe texts of the device check.</summary>
    [Theory]
    [MemberData(nameof(CatalogModels))]
    public async Task Catalog_models_give_bit_identical_vectors(string id)
    {
        var model = ModelCatalog.Find(id)!;
        var root = new[] { Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODELS_ROOT"), Path.GetDirectoryName(Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR") ?? "") }
            .FirstOrDefault(r => !string.IsNullOrEmpty(r) && model.Files.All(f => File.Exists(Path.Join(r, id, f.LocalName))));
        Assert.SkipWhen(root is null, $"Set CONTEXTINDEX_TEST_MODELS_ROOT to a folder with the files of {id}.");
        var tokenizer = Path.Join(root, id, ModelCatalog.TokenizerFileName);
        var compared = AssertSameTokens(tokenizer);

        var texts = OnnxEmbeddingEquivalenceTests.Passages().Take(id == ModelCatalog.DefaultModelId ? 48 : 10).Concat(EmbeddingConsistency.ProbeTexts).ToList();
        var profiles = new List<EmbeddingProfile> { ModelCatalog.CreateProfile(model, "full", "full") };
        if (model.MatryoshkaDimensions.Count > 0) profiles.Add(ModelCatalog.CreateProfile(model, "short", "short", model.MatryoshkaDimensions[^1]));
        var parallelism = Math.Min(4, OnnxEmbeddingProvider.DefaultParallelism);
        foreach (var profile in profiles)
        {
            // One after the other: the largest models need several gigabytes.
            var (previous, previousTime) = await EmbedAsync(profile, root!, engine: false, texts, parallelism);
            var (engine, engineTime) = await EmbedAsync(profile, root!, engine: true, texts, parallelism);
            var different = Enumerable.Range(0, texts.Count).Count(i => !SameBits(previous[i], engine[i]));
            var cosine = previous.Zip(engine, (a, b) => TensorPrimitives.CosineSimilarity(a, b)).Min();
            var largest = previous.Zip(engine, MaxDifference).Max();
            var line = FormattableString.Invariant(
                $"{id} ({engine[0].Length}): {texts.Count} vectors, {different} differ, min cosine {cosine:F7}, max difference {largest:E1}; {compared} token lists equal; previous {previousTime:F1} s, engine {engineTime:F1} s");
            output.WriteLine(line);
            if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_RESULTS_FILE") is { Length: > 0 } file) await File.AppendAllTextAsync(file, line + Environment.NewLine, Ct);
            Assert.True(different == 0, line);
        }
    }

    private static async Task<(IReadOnlyList<float[]> Vectors, double Seconds)> EmbedAsync(EmbeddingProfile profile, string root, bool engine, List<string> texts, int parallelism)
    {
        using var provider = Provider(profile, root, engine, parallelism);
        // The load is not part of the time.
        await provider.EmbedAsync(["warm-up"], EmbeddingPurpose.Query, Ct);
        var watch = Stopwatch.StartNew();
        var vectors = await provider.EmbedAsync(texts, EmbeddingPurpose.Passage, Ct);
        return (vectors, watch.Elapsed.TotalSeconds);
    }

    private static OnnxEmbeddingProvider Provider(EmbeddingProfile profile, string root, bool engine, int parallelism = 2) =>
        new(profile, root, parallelism, new EmbeddingOptions { Acceleration = EmbeddingAcceleration.Cpu, EngineInference = engine });

    private static LocalEmbeddingSession OpenEngine(string root, EmbeddingProfile profile, CancellationToken cancellationToken)
    {
        var directory = Path.Join(root, profile.Model);
        return LocalEmbeddingSession.OpenCpu(HfEmbeddingManifest.TryRead(directory)!.ToCatalogModel(), directory,
            EmbeddingTokenizer.Load(Path.Join(directory, ModelCatalog.TokenizerFileName)), cancellationToken);
    }

    /// <summary>A generated model with its tokenizer and manifest, as an installation from Hugging Face leaves it.</summary>
    private static EmbeddingProfile SmallModel(string root, EmbeddingPooling pooling, TinyOnnx.Options? options = null, int dimensions = 8)
    {
        const string id = "hf-tiny-engine-test";
        var directory = Directory.CreateDirectory(Path.Join(root, id)).FullName;
        File.WriteAllBytes(Path.Join(directory, ModelCatalog.ModelFileName), TinyOnnx.Build(options).Model);
        File.WriteAllBytes(Path.Join(directory, ModelCatalog.TokenizerFileName), FakeEmbeddingHub.Tokenizer);
        var manifest = new HfEmbeddingManifest
        {
            Id = id, DisplayName = "Tiny", Repository = FakeEmbeddingHub.Repository, Revision = FakeEmbeddingHub.Commit, OnnxPath = "onnx/model.onnx",
            Files = [], Pooling = pooling, Dimensions = dimensions, MaxTokens = 64,
        };
        manifest.Write(directory);
        var profile = ModelCatalog.CreateProfile(manifest.ToCatalogModel(), "tiny", "Tiny");
        profile.Dimensions = dimensions;
        return profile;
    }

    private static void AssertSameBits(float[] expected, float[] actual) => Assert.True(SameBits(expected, actual), "the vectors differ");

    private static bool SameBits(float[] a, float[] b) => a.Length == b.Length && a.AsSpan().SequenceEqual(b);

    private static float MaxDifference(float[] a, float[] b) => a.Zip(b, (x, y) => Math.Abs(x - y)).Max();

    /// <summary>The pooling as it was in this product before the engine.</summary>
    private static float[] PreviousPool(EmbeddingPooling pooling, ReadOnlySpan<float> hidden, int row, int paddedLength, int tokens, int dimensions)
    {
        var offset = row * paddedLength * dimensions;
        var vector = new float[dimensions];
        switch (pooling)
        {
            case EmbeddingPooling.Cls:
                hidden.Slice(offset, dimensions).CopyTo(vector);
                break;
            case EmbeddingPooling.LastToken:
                hidden.Slice(offset + (tokens - 1) * dimensions, dimensions).CopyTo(vector);
                break;
            default:
                for (var t = 0; t < tokens; t++) TensorPrimitives.Add(vector, hidden.Slice(offset + t * dimensions, dimensions), vector);
                TensorPrimitives.Divide(vector, tokens, vector);
                break;
        }
        return vector;
    }

    private static float[] PreviousFinish(float[] vector, int dimensions)
    {
        if (dimensions > 0 && dimensions < vector.Length) vector = vector[..dimensions];
        var norm = TensorPrimitives.Norm(vector);
        if (norm > 0) TensorPrimitives.Divide(vector, norm, vector);
        return vector;
    }

    private sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("ci-engine-inference-").FullName;

        public void Dispose()
        {
            try { Directory.Delete(Path, recursive: true); }
            catch (IOException) { /* a virus scanner may still read a file; the system cleans its temporary folder */ }
        }
    }
}
