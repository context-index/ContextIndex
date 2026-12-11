// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.UsageStatistics;

namespace ContextIndex.IntegrationTests.Embeddings.HuggingFace;

/// <summary>
/// Unit tests (no network, no host) of the Hugging Face embedding model support: the ONNX declarations reader, parsing of recorded Hub
/// responses (<c>TestData/huggingface</c>, real answers of huggingface.co trimmed to 15 hits), file-name conventions, the tokenizer type probe,
/// model ids and every compatibility rule.
/// </summary>
public sealed class HfEmbeddingRulesTests
{
    private static JsonDocument Fixture(string name) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "huggingface", name)));

    private static readonly HfMachine Machine = new(16L << 30, 100L << 30, Architecture.X64, Avx2: true, Avx512: false, Vnni: false, MaxDownloadBytes: 40L << 30);

    // ------------------------------------------------------------------ ONNX declarations

    [Fact]
    public void A_complete_model_file_declares_its_inputs_outputs_operator_sets_and_weights()
    {
        var (model, _) = TinyOnnx.Build();
        var info = OnnxModelInspector.Inspect(model)!;
        Assert.True(info.Complete);
        Assert.Equal(8, info.IrVersion);
        Assert.Equal(13, info.DefaultOpset);
        Assert.Equal(["input_ids", "attention_mask"], info.Inputs!.Select(i => i.Name));
        Assert.Equal(7, info.Inputs![0].ElementType);
        Assert.Equal("last_hidden_state", Assert.Single(info.Outputs!).Name);
        Assert.Equal([null, null, 8L], info.Outputs![0].Dimensions);
        Assert.Empty(info.ExternalDataFiles!);
        Assert.Contains("embeddings", info.InitializerNames!);
    }

    [Fact]
    public void External_weight_files_are_listed()
    {
        var (model, data) = TinyOnnx.Build(new TinyOnnx.Options { ExternalDataFile = "model.onnx_data" });
        Assert.NotNull(data);
        Assert.Equal(["model.onnx_data"], OnnxModelInspector.Inspect(model)!.ExternalDataFiles);
    }

    [Fact]
    public void The_head_and_tail_of_a_large_file_give_the_same_inputs_outputs_and_operator_sets()
    {
        var (model, _) = TinyOnnx.Build(new TinyOnnx.Options { PaddingBytes = 3 * 1024 * 1024, Opset = 17, ExtraDomain = "com.microsoft" });
        var full = OnnxModelInspector.Inspect(model)!;
        var head = model.AsSpan(0, OnnxModelInspector.HeadBytes);
        var graph = OnnxModelInspector.LocateGraph(head)!.Value;
        var tailOffset = model.Length - OnnxModelInspector.TailBytes;
        var partial = OnnxModelInspector.InspectTail(graph.IrVersion, graph.GraphStart, graph.GraphLength, model.AsSpan(tailOffset), tailOffset)!;
        Assert.False(partial.Complete);
        Assert.Equal(full.Inputs!.Select(i => i.Name), partial.Inputs!.Select(i => i.Name));
        Assert.Equal(full.Outputs!.Select(i => i.Name), partial.Outputs!.Select(i => i.Name));
        Assert.Equal(17, partial.DefaultOpset);
        Assert.Equal(1, partial.Opsets["com.microsoft"]);
        Assert.Null(partial.ExternalDataFiles);
    }

    [Fact]
    public void A_tail_that_does_not_reach_the_graph_end_or_garbage_yields_nothing()
    {
        Assert.Null(OnnxModelInspector.Inspect(Encoding.UTF8.GetBytes("not an onnx model at all")));
        Assert.Null(OnnxModelInspector.Inspect([0x08, 0x08, 0x3A, 0xFF, 0xFF, 0xFF, 0x0F]));
        Assert.Null(OnnxModelInspector.LocateGraph("{\"json\": true}"u8));
        var (model, _) = TinyOnnx.Build();
        var graph = OnnxModelInspector.LocateGraph(model)!.Value;
        Assert.Null(OnnxModelInspector.InspectTail(graph.IrVersion, graph.GraphStart, graph.GraphLength, model.AsSpan(0, 10), model.Length - 10));
    }

    // ------------------------------------------------------------------ recorded Hub responses

    [Fact]
    public void Search_hits_are_parsed_from_the_recorded_hub_answers()
    {
        using var features = Fixture("search-feature-extraction.json");
        var hits = features.RootElement.EnumerateArray().Select(HfEmbeddingClient.ParseHit).ToList();
        Assert.All(hits, Assert.NotNull);
        var xenova = hits.Single(h => h!.Id == "Xenova/all-MiniLM-L6-v2")!;
        Assert.Equal("apache-2.0", xenova.License);
        Assert.True(xenova.Permissive);
        Assert.Equal("feature-extraction", xenova.PipelineTag);
        Assert.Equal("transformers.js", xenova.LibraryName);
        Assert.Equal("bert", xenova.ModelType);
        Assert.True(xenova.HasTokenizer);
        Assert.Contains(xenova.OnnxFiles, f => f.Path == "onnx/model_quantized.onnx" && f.Precision == "int8" && f.Supported);
        Assert.Contains(xenova.OnnxFiles, f => f.Path == "onnx/model_fp16.onnx" && f.Precision == "fp16");
        Assert.Contains(xenova.OnnxFiles, f => f.Path == "onnx/model_q4f16.onnx" && f.Precision == "q4f16");
        Assert.True(xenova.Downloads > 0);
        Assert.Equal("sentence-transformers/all-MiniLM-L6-v2", xenova.BaseModel);
        // A repository without a tokenizer is recognized (shown as incompatible later).
        Assert.False(hits.Single(h => h!.Id == "EIDORA/MiniLM_L6_v2_Text")!.HasTokenizer);

        using var similarity = Fixture("search-sentence-similarity.json");
        var st = HfEmbeddingClient.ParseHit(similarity.RootElement[0])!;
        Assert.Equal("sentence-transformers/all-MiniLM-L6-v2", st.Id);
        Assert.True(st.SentenceTransformers);
        Assert.Contains("en", st.Languages);
        Assert.Contains(st.OnnxFiles, f => f.Path == "onnx/model_qint8_avx512_vnni.onnx" && f.Precision == "int8" && f.Optimization == "avx512_vnni");
        Assert.Contains(st.OnnxFiles, f => f.Path == "onnx/model_O4.onnx" && f.Precision == "fp16" && f.Optimization == "O4");
        Assert.True(st.Parameters is > 20_000_000 and < 30_000_000);
        Assert.NotNull(st.EstimatedSmallestBytes);
    }

    [Fact]
    public void Untrusted_hits_with_invalid_names_are_dropped()
    {
        using var bad = JsonDocument.Parse("""[{"id":"../../etc/passwd"},{"id":"a/b c"},{"id":42},{"nothing":true},"text"]""");
        Assert.All(bad.RootElement.EnumerateArray(), item => Assert.Null(HfEmbeddingClient.ParseHit(item)));
    }

    [Fact]
    public void Search_filters_apply_license_language_breadth_size_and_precision()
    {
        using var features = Fixture("search-feature-extraction.json");
        var hits = features.RootElement.EnumerateArray().Select(HfEmbeddingClient.ParseHit).OfType<HfEmbeddingHit>().ToList();
        Assert.Contains(hits, h => !h.Permissive);
        Assert.All(hits.Where(h => HfEmbeddingClient.Matches(h, new HfEmbeddingSearchRequest { PermissiveOnly = true })), h => Assert.True(h.Permissive));
        Assert.All(hits.Where(h => HfEmbeddingClient.Matches(h, new HfEmbeddingSearchRequest { Precision = "fp16" })),
            h => Assert.Contains(h.OnnxFiles, f => f.Precision == "fp16"));
        Assert.DoesNotContain(hits, h => HfEmbeddingClient.Matches(h, new HfEmbeddingSearchRequest { MultilingualOnly = true }) && !h.Multilingual);
        var sized = new HfEmbeddingHit("acme/big", 1, 1, "mit", false, null, "feature-extraction")
        {
            Parameters = 500_000_000, OnnxFiles = [new HfOnnxFileName("onnx/model.onnx", "fp32", null, true)],
        };
        Assert.False(HfEmbeddingClient.Matches(sized, new HfEmbeddingSearchRequest { MaxBytes = 1_000_000_000 }));
        Assert.True(HfEmbeddingClient.Matches(sized with { Parameters = null }, new HfEmbeddingSearchRequest { MaxBytes = 1_000_000_000 }));
        var decoder = sized with { OnnxFiles = [new HfOnnxFileName("onnx/decoder_model.onnx", "unknown", null, false)] };
        var noExport = sized with { OnnxFiles = [] };
        Assert.Equal("encoder-decoder", decoder.UnusableReason);
        Assert.Equal("no-onnx", noExport.UnusableReason);
        foreach (var hit in new[] { decoder, noExport })
        {
            Assert.False(HfEmbeddingClient.Matches(hit, new HfEmbeddingSearchRequest()));
            Assert.True(HfEmbeddingClient.Matches(hit, new HfEmbeddingSearchRequest { ShowUnusable = true }));
        }
    }

    [Fact]
    public void The_recorded_tree_yields_variants_with_checksums_and_the_tokenizer()
    {
        using var tree = Fixture("tree-all-minilm.json");
        var files = HfEmbeddingClient.ParseTree(tree.RootElement);
        var repository = HfEmbeddingClient.WithFiles(new HfEmbeddingRepository("sentence-transformers/all-MiniLM-L6-v2", new string('1', 40), "apache-2.0", null, true), files);
        Assert.Equal(9, repository.Variants.Count);
        var model = repository.Variants.Single(v => v.Path == "onnx/model.onnx");
        Assert.Equal("fp32", model.Precision);
        Assert.Equal("6fd5d72fe4589f189f8ebc006442dbb529bb7ce38f8082112682524616046452", model.Sha256);
        Assert.Equal(90_405_214, model.SizeBytes);
        Assert.Null(model.Problem);
        Assert.Empty(model.ExternalData);
        Assert.Equal("tokenizer.json", repository.Tokenizer!.Path);
        Assert.Null(repository.Tokenizer.Sha256);
        Assert.Equal("cb202bfe2e3c98645018a6d12f182a434c9d3e02", repository.Tokenizer.GitSha1);
        // The recommendation follows the CPU: the export quantized for an instruction set it has (VNNI, AVX-512, AVX2), else fp32.
        Assert.Equal("onnx/model_quint8_avx2.onnx", HfEmbeddingDownloadService.Recommend(repository.Variants, Machine)!.Path);
        Assert.Equal("onnx/model_qint8_avx512_vnni.onnx", HfEmbeddingDownloadService.Recommend(repository.Variants, Machine with { Avx512 = true, Vnni = true })!.Path);
        Assert.Equal("onnx/model_qint8_arm64.onnx",
            HfEmbeddingDownloadService.Recommend(repository.Variants, Machine with { Architecture = Architecture.Arm64, Avx2 = false })!.Path);
        Assert.Equal("onnx/model.onnx", HfEmbeddingDownloadService.Recommend(repository.Variants.Where(v => v.Optimization is null or "avx512"), Machine)!.Path);
    }

    [Fact]
    public void External_data_is_attached_to_its_model_by_the_exporter_conventions()
    {
        var files = new Dictionary<string, HfRepoFile>(StringComparer.Ordinal)
        {
            ["onnx/model.onnx"] = new("onnx/model.onnx", 700_000, new string('a', 64), null),
            ["onnx/model.onnx_data"] = new("onnx/model.onnx_data", 2_000_000_000, new string('b', 64), null),
            ["onnx/model_q4.onnx"] = new("onnx/model_q4.onnx", 500_000, new string('c', 64), null),
            ["onnx/model_q4.onnx_data"] = new("onnx/model_q4.onnx_data", 190_000_000, new string('d', 64), null),
            ["onnx/model_fp16.onnx"] = new("onnx/model_fp16.onnx", 900_000, null, null),
            ["onnx/decoder_model.onnx"] = new("onnx/decoder_model.onnx", 900_000, new string('e', 64), null),
        };
        var repository = HfEmbeddingClient.WithFiles(new HfEmbeddingRepository("acme/x", new string('1', 40), "mit", null, true), files);
        Assert.Equal(["onnx/model.onnx_data"], repository.Variants.Single(v => v.Path == "onnx/model.onnx").ExternalData.Select(f => f.Path));
        Assert.Equal(["onnx/model_q4.onnx_data"], repository.Variants.Single(v => v.Path == "onnx/model_q4.onnx").ExternalData.Select(f => f.Path));
        Assert.Equal("no-checksum", repository.Variants.Single(v => v.Path == "onnx/model_fp16.onnx").Problem);
        Assert.Equal("not-model-file", repository.Variants.Single(v => v.Path == "onnx/decoder_model.onnx").Problem);
        Assert.Null(repository.Tokenizer);
    }

    [Theory]
    [InlineData("onnx/model.onnx", "fp32", null)]
    [InlineData("model_optimized.onnx", "fp32", "optimized")]
    [InlineData("onnx/model_O2.onnx", "fp32", "O2")]
    [InlineData("onnx/model_O4.onnx", "fp16", "O4")]
    [InlineData("onnx/model_fp16.onnx", "fp16", null)]
    [InlineData("onnx/model_quantized.onnx", "int8", null)]
    [InlineData("onnx/model_int8.onnx", "int8", null)]
    [InlineData("onnx/model_uint8.onnx", "uint8", null)]
    [InlineData("onnx/model_qint8_arm64.onnx", "int8", "arm64")]
    [InlineData("onnx/model_quint8_avx2.onnx", "uint8", "avx2")]
    [InlineData("onnx/model_q4.onnx", "q4", null)]
    [InlineData("onnx/model_q4f16.onnx", "q4f16", null)]
    [InlineData("onnx/model_bnb4.onnx", "bnb4", null)]
    public void Precision_and_optimization_come_from_the_file_name(string path, string precision, string? optimization)
    {
        Assert.Equal((precision, optimization), HfEmbeddingNames.Precision(path));
        Assert.True(HfEmbeddingNames.IsModelFile(path));
    }

    [Theory]
    [InlineData("onnx/decoder_model.onnx")]
    [InlineData("onnx/text_model.onnx")]
    [InlineData("openvino/model.onnx")]
    [InlineData("../model.onnx")]
    [InlineData("onnx/model.onnx_data")]
    public void Only_sentence_embedding_exports_are_model_files(string path) => Assert.False(HfEmbeddingNames.IsModelFile(path));

    [Fact]
    public void The_tokenizer_type_is_read_from_the_beginning_of_tokenizer_json()
    {
        var json = """{"version":"1.0","truncation":null,"added_tokens":[{"id":0,"content":"[PAD]"}],"normalizer":{"type":"BertNormalizer"},"model":{"type":"WordPiece","vocab":{"a":1,"b":2""";
        Assert.Equal("WordPiece", HfEmbeddingClient.TokenizerModelType(Encoding.UTF8.GetBytes(json)));
        Assert.Equal("Unigram", HfEmbeddingClient.TokenizerModelType("""{"model":{"type":"Unigram","unk_id":3,"vocab":[["<s>",0"""u8));
        // The type after other model properties, a cut before the type, and no model section.
        Assert.Equal("BPE", HfEmbeddingClient.TokenizerModelType("""{"model":{"dropout":null,"type":"BPE","vocab":{"""u8));
        Assert.Null(HfEmbeddingClient.TokenizerModelType("""{"added_tokens":[{"id":0,"content":"[PA"""u8));
        Assert.Null(HfEmbeddingClient.TokenizerModelType("""{"version":"1.0"}"""u8));
        Assert.Equal("WordPiece", HfEmbeddingClient.TokenizerTypeFromClass("BertTokenizerFast"));
        Assert.Equal("Unigram", HfEmbeddingClient.TokenizerTypeFromClass("XLMRobertaTokenizer"));
        Assert.Null(HfEmbeddingClient.TokenizerTypeFromClass("SomethingElse"));
    }

    // ------------------------------------------------------------------ ids, prefixes, usage classes

    [Fact]
    public void Model_ids_are_stable_short_and_pin_repository_file_and_commit()
    {
        var a = HfEmbeddingModels.ModelId("BAAI/bge-small-en-v1.5", "onnx/model.onnx", new string('a', 40), "fp32");
        Assert.Equal(a, HfEmbeddingModels.ModelId("BAAI/bge-small-en-v1.5", "onnx/model.onnx", new string('a', 40), "fp32"));
        Assert.StartsWith("hf-bge-small-en-v1.5-fp32-", a, StringComparison.Ordinal);
        Assert.True(HfEmbeddingModels.IsValidId(a), a);
        Assert.NotEqual(a, HfEmbeddingModels.ModelId("BAAI/bge-small-en-v1.5", "onnx/model.onnx", new string('b', 40), "fp32"));
        Assert.NotEqual(a, HfEmbeddingModels.ModelId("BAAI/bge-small-en-v1.5", "onnx/model_O1.onnx", new string('a', 40), "fp32"));
        var longId = HfEmbeddingModels.ModelId("org/" + new string('x', 90), "onnx/model.onnx", new string('a', 40), "fp32");
        Assert.True(longId.Length <= 56 && HfEmbeddingModels.IsValidId(longId), longId);
        Assert.Equal(longId, ModelCatalog.SafeDirectoryName(longId));
        Assert.False(HfEmbeddingModels.IsValidId("multilingual-e5-small"));
        Assert.False(HfEmbeddingModels.IsValidId("hf-../../x"));
    }

    [Theory]
    [InlineData("intfloat/multilingual-e5-small", "query: ", "passage: ")]
    [InlineData("Xenova/e5-base-v2", "query: ", "passage: ")]
    [InlineData("BAAI/bge-small-en-v1.5", "Represent this sentence for searching relevant passages: ", "")]
    [InlineData("nomic-ai/nomic-embed-text-v1.5", "search_query: ", "search_document: ")]
    public void Well_known_families_get_their_prefixes(string repository, string query, string passage) =>
        Assert.Equal((query, passage), HfEmbeddingNames.FamilyPrefixes(repository));

    [Fact]
    public void Other_models_and_instruct_variants_get_no_guessed_prefix()
    {
        Assert.Null(HfEmbeddingNames.FamilyPrefixes("sentence-transformers/all-MiniLM-L6-v2"));
        Assert.Null(HfEmbeddingNames.FamilyPrefixes("intfloat/multilingual-e5-large-instruct"));
    }

    [Fact]
    public void Usage_statistics_count_models_from_hugging_face_as_a_class_without_their_name()
    {
        Assert.Equal("huggingface", UsageClasses.EmbeddingModel("onnx", "hf-secret-company-model-int8-0011aabb"));
        Assert.Equal("multilingual-e5-small", UsageClasses.EmbeddingModel("onnx", "multilingual-e5-small"));
        Assert.Equal("custom", UsageClasses.EmbeddingModel("onnx", "my-own-folder"));
        Assert.Equal("custom", UsageClasses.EmbeddingModel("ollama", "hf-anything"));
    }

    // ------------------------------------------------------------------ compatibility rules

    private static HfEmbeddingRepository Repository(string tokenizer = "WordPiece", IReadOnlyList<string>? pooling = null, IReadOnlyList<string>? modules = null,
        string license = "apache-2.0") =>
        new("acme/model", new string('1', 40), license, null, true)
        {
            Tokenizer = new HfRepoFile("tokenizer.json", 466_247, null, new string('9', 40)), TokenizerType = tokenizer, TokenizerTypeSource = "tokenizer.json",
            PoolingModes = pooling ?? ["mean"], Modules = modules ?? ["Transformer", "Pooling", "Normalize"], Dimensions = 384, DimensionsSource = "1_Pooling/config.json",
            MaxSequenceLength = 256, MaxSequenceLengthSource = "sentence_bert_config.json",
        };

    private static HfOnnxVariant Variant(string path = "onnx/model.onnx", long size = 90_000_000)
    {
        var (precision, optimization) = HfEmbeddingNames.Precision(path);
        return new HfOnnxVariant(path, precision, optimization, size, new string('a', 64), null, []);
    }

    private static OnnxModelInfo Onnx(string[]? inputs = null, string[]? outputs = null, long opset = 14, string? domain = null)
    {
        var opsets = new Dictionary<string, long> { [""] = opset };
        if (domain is not null) opsets[domain] = 1;
        return new OnnxModelInfo
        {
            IrVersion = 8, Opsets = opsets, Complete = true, ExternalDataFiles = [],
            Inputs = (inputs ?? ["input_ids", "attention_mask", "token_type_ids"]).Select(n => new OnnxValueInfo(n, 7, [null, null])).ToList(),
            Outputs = (outputs ?? ["last_hidden_state"]).Select(n => new OnnxValueInfo(n, 1, [null, null, 384])).ToList(),
        };
    }

    private static HfCheck Check(HfCompatibility result, string code) => Assert.Single(result.Checks, c => c.Code == code);

    [Fact]
    public void A_sentence_transformers_bert_export_is_compatible()
    {
        var result = HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(), Machine, 4);
        Assert.True(result.Compatible, string.Join(" | ", result.BlockingReasons));
        Assert.Equal(EmbeddingPooling.Mean, result.Pooling);
        Assert.Equal(384, result.Dimensions);
        Assert.Equal(256, result.MaxTokens);
        Assert.Equal(HfCheckLevel.Ok, Check(result, "inputs").Level);
        Assert.Equal(HfCheckLevel.Ok, Check(result, "outputs").Level);
        Assert.Equal(HfCheckLevel.Ok, Check(result, "opset").Level);
        Assert.Equal(HfCheckLevel.Ok, Check(result, "tokenizer").Level);
        Assert.Equal(HfCheckLevel.Info, Check(result, "normalize-model").Level);
        Assert.Equal(HfCheckLevel.Ok, Check(result, "memory").Level);
        Assert.Equal("cpu", result.Device);
        Assert.All(result.Checks, c => Assert.False(string.IsNullOrWhiteSpace(c.Message)));
    }

    [Fact]
    public void Unsupported_inputs_outputs_operators_tokenizers_and_pooling_block_with_the_reason()
    {
        Assert.Contains("pixel_values", Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(inputs: ["input_ids", "pixel_values"]), Machine, 4), "inputs").Message,
            StringComparison.Ordinal);
        Assert.Equal(HfCheckLevel.Blocked, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(inputs: ["attention_mask"]), Machine, 4), "inputs-missing").Level);
        var logits = HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(outputs: ["logits"]), Machine, 4);
        Assert.False(logits.Compatible);
        Assert.Contains("logits", Check(logits, "outputs").Message, StringComparison.Ordinal);
        Assert.Equal(HfCheckLevel.Blocked, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(domain: "ai.onnx.contrib"), Machine, 4), "opset-domain").Level);
        Assert.Equal(HfCheckLevel.Ok, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(domain: "com.microsoft"), Machine, 4), "opset").Level);
        Assert.Equal(HfCheckLevel.Warning, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(opset: 30), Machine, 4), "opset").Level);
        var wordLevel = HfEmbeddingCompatibility.Evaluate(Repository(tokenizer: "WordLevel"), Variant(), Onnx(), Machine, 4);
        Assert.Equal(HfCheckLevel.Blocked, Check(wordLevel, "tokenizer").Level);
        Assert.Contains("WordLevel", Check(wordLevel, "tokenizer").Message, StringComparison.Ordinal);
        Assert.Equal(HfCheckLevel.Blocked, Check(HfEmbeddingCompatibility.Evaluate(Repository() with { Tokenizer = null }, Variant(), Onnx(), Machine, 4), "tokenizer-missing").Level);
        var max = HfEmbeddingCompatibility.Evaluate(Repository(pooling: ["max"]), Variant(), Onnx(), Machine, 4);
        Assert.Equal(HfCheckLevel.Blocked, Check(max, "pooling").Level);
        Assert.Contains("max", Check(max, "pooling").Message, StringComparison.Ordinal);
        Assert.Equal(EmbeddingPooling.Cls, HfEmbeddingCompatibility.Evaluate(Repository(pooling: ["cls"]), Variant(), Onnx(), Machine, 4).Pooling);
        Assert.Equal(EmbeddingPooling.LastToken, HfEmbeddingCompatibility.Evaluate(Repository(pooling: ["lasttoken"]), Variant(), Onnx(), Machine, 4).Pooling);
    }

    [Fact]
    public void A_dense_projection_needs_the_pooled_output_of_the_graph()
    {
        var dense = Repository(modules: ["Transformer", "Pooling", "Dense", "Normalize"]);
        Assert.Equal(HfCheckLevel.Blocked, Check(HfEmbeddingCompatibility.Evaluate(dense, Variant(), Onnx(), Machine, 4), "pooling-dense").Level);
        var inside = HfEmbeddingCompatibility.Evaluate(dense, Variant(), Onnx(outputs: ["token_embeddings", "sentence_embedding"]), Machine, 4);
        Assert.True(inside.Compatible);
        Assert.Equal(EmbeddingPooling.SentenceEmbedding, inside.Pooling);
        // Before the graph is known: a warning, the trial inference decides.
        Assert.Equal(HfCheckLevel.Warning, Check(HfEmbeddingCompatibility.Evaluate(dense, Variant(), null, Machine, 4), "pooling-dense").Level);
    }

    [Fact]
    public void What_could_not_be_read_is_unknown_and_guessed_settings_are_warned()
    {
        var unknown = HfEmbeddingCompatibility.Evaluate(Repository(pooling: [], modules: []) with { Dimensions = null, MaxSequenceLength = null, TokenizerType = null },
            Variant(), null, Machine, 4);
        Assert.True(unknown.Compatible);
        Assert.True(unknown.HasWarnings);
        foreach (var code in new[] { "inputs", "outputs", "opset", "tokenizer", "dimensions" }) Assert.Equal(HfCheckLevel.Unknown, Check(unknown, code).Level);
        Assert.Equal(HfCheckLevel.Warning, Check(unknown, "pooling-none").Level);
        Assert.Equal(HfCheckLevel.Warning, Check(unknown, "max-tokens").Level);
        Assert.Equal(512, unknown.MaxTokens);
        Assert.Equal(EmbeddingPooling.Mean, unknown.Pooling);
    }

    [Fact]
    public void Memory_disk_and_download_limits_are_checked_against_this_machine()
    {
        var small = Machine with { AvailableMemoryBytes = 512L << 20 };
        Assert.Equal(HfCheckLevel.Blocked, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant(size: 2_000_000_000), Onnx(), small, 4), "memory").Level);
        var disk = Machine with { FreeDiskBytes = 100L << 20 };
        Assert.Equal(HfCheckLevel.Blocked, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(), disk, 4), "disk").Level);
        var limit = Machine with { MaxDownloadBytes = 10_000_000 };
        Assert.Equal(HfCheckLevel.Blocked, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(), limit, 4), "size").Level);
    }

    [Fact]
    public void Precision_decides_the_suggested_device_and_instruction_set_mismatches_are_warned()
    {
        Assert.Equal("gpu", HfEmbeddingCompatibility.Evaluate(Repository(), Variant("onnx/model_fp16.onnx"), Onnx(), Machine, 4).Device);
        Assert.Equal(HfCheckLevel.Info, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant("onnx/model_fp16.onnx"), Onnx(), Machine, 4), "device-fp16").Level);
        Assert.Equal(HfCheckLevel.Ok, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant("onnx/model_quantized.onnx"), Onnx(), Machine, 4), "device-int8").Level);
        Assert.Equal(HfCheckLevel.Warning, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant("onnx/model_O4.onnx"), Onnx(), Machine, 4), "device-o4").Level);
        Assert.Equal(HfCheckLevel.Warning, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant("onnx/model_qint8_arm64.onnx"), Onnx(), Machine, 4), "device-arm64").Level);
        var vnni = HfEmbeddingCompatibility.Evaluate(Repository(), Variant("onnx/model_qint8_avx512_vnni.onnx"), Onnx(), Machine, 4);
        Assert.Contains("AVX512 VNNI", Check(vnni, "device-isa").Message, StringComparison.Ordinal);
        Assert.DoesNotContain(HfEmbeddingCompatibility.Evaluate(Repository(), Variant("onnx/model_qint8_avx512_vnni.onnx"), Onnx(),
            Machine with { Avx512 = true, Vnni = true }, 4).Checks, c => c.Code == "device-isa");
    }

    [Fact]
    public void Gated_repositories_files_without_checksums_and_missing_weight_files_block()
    {
        Assert.Equal(HfCheckLevel.Blocked, Check(HfEmbeddingCompatibility.Evaluate(Repository() with { HasAccess = false }, Variant(), null, Machine, 4), "access").Level);
        Assert.Equal(HfCheckLevel.Blocked,
            Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant() with { Sha256 = null, Problem = "no-checksum" }, Onnx(), Machine, 4), "checksum").Level);
        var external = Onnx() with { ExternalDataFiles = ["weights.bin"] };
        var missing = HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), external, Machine, 4);
        Assert.Equal(HfCheckLevel.Blocked, Check(missing, "external-data").Level);
        Assert.Contains("weights.bin", Check(missing, "external-data").Message, StringComparison.Ordinal);
        var present = Variant() with { ExternalData = [new HfRepoFile("onnx/weights.bin", 10, new string('f', 64), null)] };
        Assert.DoesNotContain(HfEmbeddingCompatibility.Evaluate(Repository(), present, external, Machine, 4).Checks, c => c.Code == "external-data");
    }

    [Fact]
    public void Models_from_hugging_face_go_through_the_embedding_hardware_rules_like_catalog_models()
    {
        var environment = new EmbeddingHardwareEnvironment
        {
            Gpus = [new EmbeddingGpu { StableId = "gpu-1", Name = "Test GPU", Kind = ContextIndex.Modules.Chat.Runtime.GpuDeviceKind.Discrete, DedicatedMemoryBytes = 8L << 30 }],
        };
        // Before the download: the file's precision and size decide (half precision is made for the GPU).
        var fp16 = EmbeddingHardwareResolver.Resolve(environment, EmbeddingDeviceChoices.Auto, EmbeddingDeviceSource.Default, "hf-x-fp16-00000000",
            new EmbeddingModelTraits(GpuRecommended: true, Bytes: 250L << 20));
        Assert.True(fp16.UsesGpu);
        var int8 = EmbeddingHardwareResolver.Resolve(environment, EmbeddingDeviceChoices.Auto, EmbeddingDeviceSource.Default, "hf-x-int8-00000000",
            new EmbeddingModelTraits(GpuRecommended: false, Bytes: 120L << 20));
        Assert.False(int8.UsesGpu);
        Assert.Equal(EmbeddingHardwareReasons.AutoCpu, int8.Reason);
        var huge = EmbeddingHardwareResolver.Options(environment, "hf-x-fp32-00000000", new EmbeddingModelTraits(false, 6L << 30));
        Assert.Equal(EmbeddingHardwareReasons.GpuMemory, Assert.Single(huge, o => o.Gpu is not null).Reason);

        // Installed: resolved from its manifest (PreferGpu of a half-precision file) without traits.
        var manifest = new HfEmbeddingManifest
        {
            Id = "hf-rules-fp16-0badc0de", DisplayName = "rules (fp16)", Repository = "acme/rules", Revision = new string('c', 40), OnnxPath = "onnx/model_fp16.onnx",
            Precision = "fp16", PreferGpu = true, Dimensions = 8,
            Files = [new HfEmbeddingManifestFile { RemotePath = "onnx/model_fp16.onnx", LocalName = "model.onnx", Sha256 = new string('d', 64), SizeBytes = 250L << 20 }],
        };
        HfEmbeddingModels.Register(manifest);
        try
        {
            Assert.True(EmbeddingHardwareResolver.Resolve(environment, EmbeddingDeviceChoices.Auto, EmbeddingDeviceSource.Default, manifest.Id).UsesGpu);
            Assert.Null(Assert.Single(EmbeddingHardwareResolver.Options(environment, manifest.Id), o => o.Gpu is not null).Warning);
        }
        finally
        {
            HfEmbeddingModels.Remove(manifest.Id);
        }
    }

    [Fact]
    public void A_license_that_is_not_permissive_is_warned_and_must_be_accepted()
    {
        Assert.Equal(HfCheckLevel.Ok, Check(HfEmbeddingCompatibility.Evaluate(Repository(), Variant(), Onnx(), Machine, 4), "license").Level);
        // A conversion without a license of its own: the base model's license as a hint, the acceptance is still required.
        var hint = HfEmbeddingCompatibility.Evaluate(Repository() with { License = null, BaseModel = "BAAI/bge-small-en-v1.5", BaseModelLicense = "mit" }, Variant(), Onnx(), Machine, 4);
        Assert.Contains("BAAI/bge-small-en-v1.5 is licensed mit", Check(hint, "license-base").Message, StringComparison.Ordinal);
        Assert.Equal(HfCheckLevel.Warning, Check(hint, "license-base").Level);
        var restricted = HfEmbeddingCompatibility.Evaluate(Repository(license: "cc-by-nc-4.0"), Variant(), Onnx(), Machine, 4);
        Assert.Equal(HfCheckLevel.Warning, Check(restricted, "license").Level);
        Assert.True(restricted.Compatible);
    }
}
