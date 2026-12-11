// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Embeddings;

public sealed record ModelFile(string RemotePath, string LocalName, string Sha256, long SizeBytes);

/// <summary>Recommendation shown with a catalog model.</summary>
public enum ModelRecommendation
{
    None = 0,
    /// <summary>Smallest and quickest; the default.</summary>
    Fast = 1,
    /// <summary>Highest measured quality, also for source code.</summary>
    BestQuality = 3,
    /// <summary>High quality, large download and slow on the CPU.</summary>
    Large = 4,
}

public sealed record CatalogModel(
    string Id,
    string DisplayName,
    string Description,
    string Repository,
    string Revision,
    int Dimensions,
    int MaxTokens,
    string QueryPrefix,
    string PassagePrefix,
    string License,
    IReadOnlyList<ModelFile> Files,
    bool PreferGpu = false)
{
    public long TotalBytes => Files.Sum(f => f.SizeBytes);

    /// <summary>Exact ONNX variant from the repository (e.g. "int8 (onnx/model_quantized.onnx)").</summary>
    public string Variant { get; init; } = "";
    /// <summary>How token states become the sentence vector.</summary>
    public EmbeddingPooling Pooling { get; init; } = EmbeddingPooling.Mean;
    public ModelRecommendation Recommendation { get; init; }
    /// <summary>Supported language coverage, in English (shown as is).</summary>
    public string Languages { get; init; } = "";
    /// <summary>License text to read before use (shown and linked in the UI).</summary>
    public string LicenseUrl { get; init; } = "";
    /// <summary>The license has terms beyond a standard permissive license (Apache-2.0, MIT, BSD, ...): downloading requires an explicit acknowledgement.</summary>
    public bool RequiresLicenseAcceptance { get; init; }
    /// <summary>Smaller vector sizes the model was trained for (Matryoshka representation learning), largest first.</summary>
    public IReadOnlyList<int> MatryoshkaDimensions { get; init; } = [];
    /// <summary>Input tokens per passage in profiles created from the catalog (whole default chunks fit; longer inputs cost quadratic time).</summary>
    public int ProfileInputTokens => Math.Min(MaxTokens, 1024);
    /// <summary>
    /// Measured passage throughput (chunks per second) on the reference machine (AMD Ryzen AI 9 HX 370, 24 logical processors,
    /// 12 workers), CPU, built-in ONNX provider, fixed sample of 2,000 corpus chunks (docs/EMBEDDINGS.md). Measured while other
    /// workloads ran on the machine (not final). Used for time estimates, scaled by the number of processors.
    /// </summary>
    public double ReferenceChunksPerSecond { get; init; }
    /// <summary>Measured Recall@10 of hybrid search on the evaluation set (see docs/EMBEDDINGS.md).</summary>
    public double? HybridRecallAt10 { get; init; }
    /// <summary>Measured MRR@10 of hybrid search on the evaluation set.</summary>
    public double? HybridMrrAt10 { get; init; }
    /// <summary>
    /// The same model in a precision made for GPUs (another catalog id and vector space: switching re-embeds), e.g. the fp16 variant of
    /// multilingual-e5-small and the fp32 variant of EmbeddingGemma; null when there is none or this is that variant.
    /// </summary>
    public string? GpuVariantId { get; init; }
    /// <summary>The variant of the same model made for CPUs, for a GPU variant; null otherwise.</summary>
    public string? CpuVariantId { get; init; }
    /// <summary>
    /// Measured passage throughput (chunks per second) on the reference GPU (RTX 5080 Laptop, DirectML, the automatic session count), inference
    /// only; null when not measured.
    /// </summary>
    public double? ReferenceGpuChunksPerSecond { get; init; }

    /// <summary>The precision of the weights (<see cref="EmbeddingPrecisions"/>), from <see cref="Variant"/>.</summary>
    public string Precision => EmbeddingPrecisions.Normalize(Variant);
}

/// <summary>
/// Built-in local embedding models. Files are pinned to an exact upstream revision and verified by SHA-256 after
/// download; models can also be copied manually for air-gapped installations. Every model runs with the built-in ONNX
/// provider on the CPU (no Ollama or LM Studio needed).
/// </summary>
public static class ModelCatalog
{
    public const string ModelFileName = "model.onnx";
    public const string TokenizerFileName = "tokenizer.json";
    public const string DefaultModelId = "multilingual-e5-small";
    public const string DefaultProfileId = "default";
    public const string EmbeddingGemmaId = "embeddinggemma-300m";
    /// <summary>EmbeddingGemma in full precision, the GPU variant of <see cref="EmbeddingGemmaId"/>.</summary>
    public const string EmbeddingGemmaFp32Id = "embeddinggemma-300m-fp32";
    public const string Qwen3EmbeddingId = "qwen3-embedding-0.6b";
    public const string BgeM3Id = "bge-m3";
    public const string ArcticEmbedId = "snowflake-arctic-embed-l-v2.0";

    /// <summary>Logical processors of the machine on which <see cref="CatalogModel.ReferenceChunksPerSecond"/> was measured.</summary>
    public const int ReferenceProcessorCount = 24;

    public static readonly IReadOnlyList<CatalogModel> Models =
    [
        new CatalogModel(
            Id: DefaultModelId,
            DisplayName: "multilingual-e5-small (int8, 384 dimensions)",
            Description: "Multilingual retrieval model (about 100 languages incl. German, English, French, Italian). Quantized for CPU inference; about 135 MB.",
            Repository: "https://huggingface.co/Xenova/multilingual-e5-small",
            Revision: "761b726dd34fb83930e26aab4e9ac3899aa1fa78",
            Dimensions: 384,
            MaxTokens: 512,
            QueryPrefix: "query: ",
            PassagePrefix: "passage: ",
            License: "MIT",
            Files:
            [
                new ModelFile("onnx/model_quantized.onnx", ModelFileName, "f80102d3f2a1229f387d3c81909990d8945513e347b0eab049f7de3c6f98c193", 118_308_185),
                new ModelFile("tokenizer.json", TokenizerFileName, "0b44a9d7b51c3c62626640cda0e2c2f70fdacdc25bbbd68038369d14ebdf4c39", 17_082_730),
            ])
        {
            Variant = "int8 (onnx/model_quantized.onnx)",
            Pooling = EmbeddingPooling.Mean,
            Recommendation = ModelRecommendation.Fast,
            GpuVariantId = Fp16ModelId,
            ReferenceChunksPerSecond = 65.9,
            HybridRecallAt10 = 0.9550,
            HybridMrrAt10 = 0.6874,
            Languages = "about 100 languages",
            LicenseUrl = "https://huggingface.co/intfloat/multilingual-e5-small",
        },
        // The same model in half precision for GPUs (DirectML). Its vectors differ from the int8 model (own model key:
        // switching re-embeds); on the CPU it is slower than the int8 model but produces the same vectors as on the GPU.
        new CatalogModel(
            Id: Fp16ModelId,
            DisplayName: "multilingual-e5-small (fp16, 384 dimensions, GPU)",
            Description: "The default model in half precision, for GPU inference (DirectML on Windows). Runs on the CPU too, but slower than the int8 model. About 252 MB.",
            Repository: "https://huggingface.co/Xenova/multilingual-e5-small",
            Revision: "761b726dd34fb83930e26aab4e9ac3899aa1fa78",
            Dimensions: 384,
            MaxTokens: 512,
            QueryPrefix: "query: ",
            PassagePrefix: "passage: ",
            License: "MIT",
            Files:
            [
                new ModelFile("onnx/model_fp16.onnx", ModelFileName, "0e0fe349c99ea21c6f3aa273af21f7fb753c1e1174ef1647032029c2be3251c3", 235_336_732),
                new ModelFile("tokenizer.json", TokenizerFileName, "0b44a9d7b51c3c62626640cda0e2c2f70fdacdc25bbbd68038369d14ebdf4c39", 17_082_730),
            ],
            PreferGpu: true)
        {
            Variant = "fp16 (onnx/model_fp16.onnx)",
            Pooling = EmbeddingPooling.Mean,
            CpuVariantId = DefaultModelId,
            // RTX 5080 Laptop GPU, 2 sessions, inference only (4 sessions: 591).
            ReferenceGpuChunksPerSecond = 516,
            Languages = "about 100 languages",
            LicenseUrl = "https://huggingface.co/intfloat/multilingual-e5-small",
        },
        new CatalogModel(
            Id: EmbeddingGemmaId,
            DisplayName: "EmbeddingGemma 300M (4-bit, 768 dimensions)",
            Description: "Google's multilingual embedding model (over 100 languages) with task prompts. About 217 MB.",
            Repository: "https://huggingface.co/onnx-community/embeddinggemma-300m-ONNX",
            Revision: "5090578d9565bb06545b4552f76e6bc2c93e4a66",
            Dimensions: 768,
            MaxTokens: 2048,
            QueryPrefix: "task: search result | query: ",
            PassagePrefix: "title: none | text: ",
            License: "Gemma Terms of Use",
            Files:
            [
                new ModelFile("onnx/model_q4.onnx", ModelFileName, "ad1dfee81a70f7944b9b9d1cc6e48075b832881cf33fab2f2b248be78f3f0043", 519_322),
                new ModelFile("onnx/model_q4.onnx_data", "model_q4.onnx_data", "599962c3143b040de2dd05e5975be3e9091dd067cacc6a8f7186e3203bab9e02", 196_725_760),
                new ModelFile("tokenizer.json", TokenizerFileName, "4dda02faaf32bc91031dc8c88457ac272b00c1016cc679757d1c441b248b9c47", 20_323_312),
            ])
        {
            // The 4-bit export gathers token embeddings directly from the quantized table. The int8 export (model_quantized.onnx)
            // dequantizes the whole 262k x 768 embedding table in every run: about 0.8 GB per concurrent inference and a third
            // of the throughput (measured), so it is not used.
            Variant = "4-bit weights (onnx/model_q4.onnx + external data)",
            Pooling = EmbeddingPooling.SentenceEmbedding,
            // Highest measured MRR@10 (semantic 0.7945, hybrid 0.7609; also for source code) and the fastest of the larger models.
            Recommendation = ModelRecommendation.BestQuality,
            GpuVariantId = EmbeddingGemmaFp32Id,
            ReferenceChunksPerSecond = 17.1,
            HybridRecallAt10 = 0.9820,
            HybridMrrAt10 = 0.7609,
            Languages = "over 100 languages",
            LicenseUrl = "https://ai.google.dev/gemma/terms",
            RequiresLicenseAcceptance = true,
            MatryoshkaDimensions = [512, 256, 128],
        },
        // EmbeddingGemma in full precision for GPUs. The 4-bit export's quantized operators produce other vectors on DirectML than on the CPU
        // (minimum cosine 0.963) and run partly on the CPU; the fp32 export gives the same vectors on both (minimum cosine 1.000000) and,
        // with the Gelu activation adapted for DirectML (OnnxGraphAdapter), runs entirely on the GPU. fp16 is not offered: the model's
        // activations do not support it (model card). Own model key: switching from the 4-bit model re-embeds.
        new CatalogModel(
            Id: EmbeddingGemmaFp32Id,
            DisplayName: "EmbeddingGemma 300M (fp32, 768 dimensions, GPU)",
            Description: "EmbeddingGemma in full precision for GPU inference (DirectML on Windows): the same vectors on the GPU and the CPU. About 1.2 GB.",
            Repository: "https://huggingface.co/onnx-community/embeddinggemma-300m-ONNX",
            Revision: "5090578d9565bb06545b4552f76e6bc2c93e4a66",
            Dimensions: 768,
            MaxTokens: 2048,
            QueryPrefix: "task: search result | query: ",
            PassagePrefix: "title: none | text: ",
            License: "Gemma Terms of Use",
            Files:
            [
                new ModelFile("onnx/model.onnx", ModelFileName, "ea91fd315a7c152d427d231746f0f811a1ac93beaba656abfdf2b24e091265e4", 479_932),
                new ModelFile("onnx/model.onnx_data", "model.onnx_data", "ef835ae565d8695236652475903078e8ed794c7c35faf1164d78ec3238e8a88d", 1_234_521_088),
                new ModelFile("tokenizer.json", TokenizerFileName, "4dda02faaf32bc91031dc8c88457ac272b00c1016cc679757d1c441b248b9c47", 20_323_312),
            ],
            PreferGpu: true)
        {
            Variant = "fp32 (onnx/model.onnx + external data)",
            Pooling = EmbeddingPooling.SentenceEmbedding,
            CpuVariantId = EmbeddingGemmaId,
            // RTX 5080 Laptop GPU, inference only, dotnet/runtime chunk lengths: 26.9 / 49.8 / 64.1 chunks/s with 1 / 2 / 4 sessions.
            ReferenceGpuChunksPerSecond = 49.8,
            Languages = "over 100 languages",
            LicenseUrl = "https://ai.google.dev/gemma/terms",
            RequiresLicenseAcceptance = true,
            MatryoshkaDimensions = [512, 256, 128],
        },
        new CatalogModel(
            Id: Qwen3EmbeddingId,
            DisplayName: "Qwen3-Embedding 0.6B (fp32, 1024 dimensions)",
            Description: "Alibaba's Qwen3 embedding model (over 100 natural and programming languages) in full precision. About 2.4 GB.",
            Repository: "https://huggingface.co/onnx-community/Qwen3-Embedding-0.6B-ONNX",
            Revision: "c25a394dd583836952667c12f008335071b3f43d",
            Dimensions: 1024,
            MaxTokens: 32768,
            QueryPrefix: "Instruct: Given a search query, retrieve relevant passages that answer the query\nQuery:",
            PassagePrefix: "",
            License: "Apache-2.0",
            Files:
            [
                new ModelFile("onnx/model.onnx", ModelFileName, "bf27b2f3f9ef9c32ca337d75b361fa99439deaeaefe82e4701b2dbd8439197cc", 307_161_415),
                new ModelFile("onnx/model.onnx_data", "model.onnx_data", "f0a61604465929a27e68aa6217c8c89ec6186572f0209fdb7711adda48a9b9a9", 2_093_436_928),
                new ModelFile("tokenizer.json", TokenizerFileName, "def76fb086971c7867b829c23a26261e38d9d74e02139253b38aeb9df8b4b50a", 11_423_705),
            ])
        {
            // Full precision on purpose. Compared with the official PyTorch model (sentence vectors of 24 queries and passages), the
            // fp32 export matches (cosine 1.0000), the 4-bit export reaches 0.944 on average and the int8 export only 0.853 (minimum
            // 0.61), which cost it its whole quality advantage in the retrieval evaluation (docs/EMBEDDINGS.md).
            Variant = "fp32 (onnx/model.onnx + external data)",
            Pooling = EmbeddingPooling.LastToken,
            // Measured below EmbeddingGemma and Arctic Embed on the evaluation set and the slowest model on the CPU.
            Recommendation = ModelRecommendation.Large,
            ReferenceChunksPerSecond = 2.9,
            HybridRecallAt10 = 0.9550,
            HybridMrrAt10 = 0.7200,
            Languages = "over 100 natural and programming languages",
            LicenseUrl = "https://huggingface.co/Qwen/Qwen3-Embedding-0.6B",
            MatryoshkaDimensions = [768, 512, 256, 128],
        },
        new CatalogModel(
            Id: BgeM3Id,
            DisplayName: "BGE-M3 (fp32, 1024 dimensions)",
            Description: "BAAI's multilingual retrieval model (over 100 languages, inputs up to 8,192 tokens). Only published in full precision: a 2.3 GB download.",
            Repository: "https://huggingface.co/BAAI/bge-m3",
            Revision: "5617a9f61b028005a4858fdac845db406aefb181",
            Dimensions: 1024,
            MaxTokens: 8192,
            QueryPrefix: "",
            PassagePrefix: "",
            License: "MIT",
            Files:
            [
                new ModelFile("onnx/model.onnx", ModelFileName, "f84251230831afb359ab26d9fd37d5936d4d9bb5d1d5410e66442f630f24435b", 724_923),
                new ModelFile("onnx/model.onnx_data", "model.onnx_data", "1eebfb28493f67bba03ce0ef64bfdc7fc5a3bd9d7493f818bb1d78cd798416b4", 2_266_820_608),
                new ModelFile("onnx/Constant_7_attr__value", "Constant_7_attr__value", "cdf16f72c5d07b36484056e601ed9687f78477e5d85cee85a34f2406b7fb5906", 65_552),
                new ModelFile("onnx/tokenizer.json", TokenizerFileName, "6710678b12670bc442b99edc952c4d996ae309a7020c1fa0096dd245c2faf790", 17_082_821),
            ])
        {
            Variant = "fp32 (onnx/model.onnx + external data)",
            Pooling = EmbeddingPooling.Cls,
            Recommendation = ModelRecommendation.Large,
            ReferenceChunksPerSecond = 3.8,
            HybridRecallAt10 = 0.9820,
            HybridMrrAt10 = 0.7405,
            Languages = "over 100 languages",
            LicenseUrl = "https://huggingface.co/BAAI/bge-m3",
        },
        new CatalogModel(
            Id: ArcticEmbedId,
            DisplayName: "Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)",
            Description: "Snowflake's multilingual retrieval model (inputs up to 8,192 tokens). About 590 MB.",
            Repository: "https://huggingface.co/Snowflake/snowflake-arctic-embed-l-v2.0",
            Revision: "ac6544c8a46e00af67e330e85a9028c66b8cfd9a",
            Dimensions: 1024,
            MaxTokens: 8192,
            QueryPrefix: "query: ",
            PassagePrefix: "",
            License: "Apache-2.0",
            Files:
            [
                new ModelFile("onnx/model_int8.onnx", ModelFileName, "4b164a8bd09dd9806e035bdf3c34a2d81848b3db9642ba2e342b8367c00872d8", 569_721_975),
                new ModelFile("tokenizer.json", TokenizerFileName, "39feb9863a378165ab9c5c689047203d789422966c0c58721c5309fd039a8edc", 17_083_074),
            ])
        {
            Variant = "int8 (onnx/model_int8.onnx)",
            Pooling = EmbeddingPooling.Cls,
            // Practically EmbeddingGemma's quality (semantic Recall@10 100 %) under Apache-2.0, at half its speed.
            Recommendation = ModelRecommendation.Large,
            ReferenceChunksPerSecond = 9.9,
            HybridRecallAt10 = 0.9820,
            HybridMrrAt10 = 0.7504,
            Languages = "multilingual (about 75 languages)",
            LicenseUrl = "https://huggingface.co/Snowflake/snowflake-arctic-embed-l-v2.0",
            MatryoshkaDimensions = [256],
        },
    ];

    public const string Fp16ModelId = "multilingual-e5-small-fp16";

    /// <summary>A built-in model, or a model installed from Hugging Face (<see cref="HfEmbeddingModels"/>).</summary>
    public static CatalogModel? Find(string id) => Models.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase)) ?? HfEmbeddingModels.Find(id);

    /// <summary>The built-in models followed by the models installed from Hugging Face.</summary>
    public static IReadOnlyList<CatalogModel> Available => [.. Models, .. HfEmbeddingModels.All];

    /// <summary>A model of the built-in catalog (not one installed from Hugging Face).</summary>
    public static bool IsBuiltIn(string? id) => id is not null && Models.Any(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Download URL of a model file, from the upstream repository or a mirror with the same path layout.</summary>
    public static string DownloadUrl(CatalogModel model, ModelFile file, string? mirrorBaseUrl = null)
    {
        var repository = string.IsNullOrWhiteSpace(mirrorBaseUrl)
            ? model.Repository
            : mirrorBaseUrl.Trim().TrimEnd('/') + new Uri(model.Repository).AbsolutePath;
        return $"{repository}/resolve/{model.Revision}/{file.RemotePath}";
    }

    public static EmbeddingProfile CreateDefaultProfile()
    {
        var profile = CreateProfile(Models[0], DefaultProfileId, "Local multilingual (default)");
        profile.IsDefault = true;
        return profile;
    }

    /// <summary>
    /// A profile that uses a catalog model with its preset (prefixes, input tokens, revision). <paramref name="dimensions"/>
    /// selects one of the model's smaller Matryoshka sizes; it becomes part of the revision marker (a vector space of its own).
    /// </summary>
    public static EmbeddingProfile CreateProfile(CatalogModel model, string id, string displayName, int dimensions = 0)
    {
        var truncated = dimensions > 0 && dimensions < model.Dimensions && model.MatryoshkaDimensions.Contains(dimensions);
        return new EmbeddingProfile
        {
            Id = id,
            DisplayName = displayName,
            Provider = "onnx",
            Model = model.Id,
            Dimensions = truncated ? dimensions : model.Dimensions,
            MaxInputTokens = model.ProfileInputTokens,
            BatchSize = 16,
            QueryPrefix = model.QueryPrefix,
            PassagePrefix = model.PassagePrefix,
            Revision = truncated ? $"{model.Revision[..12]}-d{dimensions}" : model.Revision[..12],
            Enabled = true,
        };
    }

    /// <summary>Directory-safe name for a model id.</summary>
    public static string SafeDirectoryName(string modelId)
    {
        var chars = modelId.Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '_').ToArray();
        var name = new string(chars).Trim('.');
        return name.Length == 0 ? "model" : name;
    }
}
