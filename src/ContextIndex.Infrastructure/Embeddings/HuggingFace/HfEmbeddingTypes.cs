// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>Filters and order of the Hugging Face search for embedding models.</summary>
public sealed record HfEmbeddingSearchRequest
{
    /// <summary>Search text (repository and model names); empty lists the most popular embedding models.</summary>
    public string Query { get; init; } = "";
    /// <summary>downloads (default), likes or updated.</summary>
    public string Sort { get; init; } = "downloads";
    /// <summary>A language code the model card lists (en, de, ...): filtered by the Hub.</summary>
    public string? Language { get; init; }
    /// <summary>Only models tagged multilingual or listing at least five languages.</summary>
    public bool MultilingualOnly { get; init; }
    /// <summary>Only standard permissive licenses (Apache-2.0, MIT, BSD, ...).</summary>
    public bool PermissiveOnly { get; init; }
    public bool ShowUnusable { get; init; }
    /// <summary>Upper limit of the estimated size of the smallest ONNX file (models of unknown size stay in the list, marked).</summary>
    public long? MaxBytes { get; init; }
    /// <summary>Only repositories with an ONNX file of this precision (fp32, fp16, int8, q4).</summary>
    public string? Precision { get; init; }
}

/// <summary>An ONNX file named in a search hit (sizes and checksums come with the repository details).</summary>
public sealed record HfOnnxFileName(string Path, string Precision, string? Optimization, bool Supported);

/// <summary>A repository found by the embedding model search.</summary>
public sealed record HfEmbeddingHit(string Id, long Downloads, long Likes, string? License, bool Gated, DateTimeOffset? LastModified, string? PipelineTag)
{
    public string Revision { get; init; } = "main";
    public string? UnusableReason => OnnxFiles.Any(f => f.Supported) ? null
        : OnnxFiles.Count == 0 ? "no-onnx"
        : OnnxFiles.Any(f => Path.GetFileName(f.Path).StartsWith("encoder", StringComparison.OrdinalIgnoreCase)
            || Path.GetFileName(f.Path).StartsWith("decoder", StringComparison.OrdinalIgnoreCase)) ? "encoder-decoder" : "file";
    public string? LibraryName { get; init; }
    /// <summary>Model type from the repository's config (bert, xlm-roberta, gemma3_text, ...).</summary>
    public string? ModelType { get; init; }
    /// <summary>Parameters (safetensors metadata), when the Hub knows them.</summary>
    public long? Parameters { get; init; }
    public IReadOnlyList<string> Languages { get; init; } = [];
    public bool Multilingual { get; init; }
    public IReadOnlyList<HfOnnxFileName> OnnxFiles { get; init; } = [];
    /// <summary>The repository has a <c>tokenizer.json</c> (root or <c>onnx/</c>).</summary>
    public bool HasTokenizer { get; init; }
    /// <summary>The repository has sentence-transformers configuration (pooling and normalization are known before the download).</summary>
    public bool SentenceTransformers { get; init; }
    public string? BaseModel { get; init; }
    public bool Permissive => Chat.HuggingFaceClient.IsPermissive(License);

    /// <summary>Estimated size of the smallest supported ONNX file (parameters × bytes per weight of its precision), null when unknown.</summary>
    public long? EstimatedSmallestBytes => OnnxFiles.Where(f => f.Supported).Select(f => HfEmbeddingNames.EstimateBytes(Parameters, f.Precision)).Where(b => b is not null).Min();
}

public sealed record HfEmbeddingSearchResult(IReadOnlyList<HfEmbeddingHit> Hits, int Found);

/// <summary>A file of a repository at a commit with its size and checksum (SHA-256 from the LFS metadata, or the git blob SHA-1 of a small file).</summary>
public sealed record HfRepoFile(string Path, long SizeBytes, string? Sha256, string? GitSha1)
{
    public bool Verifiable => Sha256 is not null || GitSha1 is not null;
}

/// <summary>An ONNX file of a repository with the files it needs next to it (external weights).</summary>
public sealed record HfOnnxVariant(string Path, string Precision, string? Optimization, long SizeBytes, string? Sha256, string? GitSha1, IReadOnlyList<HfRepoFile> ExternalData)
{
    /// <summary>Why the file cannot be used at all (null when it can be checked further).</summary>
    public string? Problem { get; init; }
    public long TotalBytes => SizeBytes + ExternalData.Sum(f => f.SizeBytes);
}

/// <summary>A repository at one commit: files, sentence-transformers configuration and model card facts.</summary>
public sealed record HfEmbeddingRepository(string Id, string Commit, string? License, string? Gated, bool HasAccess)
{
    public IReadOnlyList<HfOnnxVariant> Variants { get; init; } = [];
    public HfRepoFile? Tokenizer { get; init; }
    /// <summary>Unigram, BPE, WordPiece, WordLevel, ... (null: unknown).</summary>
    public string? TokenizerType { get; init; }
    /// <summary>Where <see cref="TokenizerType"/> comes from (<c>tokenizer.json</c> or the class in <c>tokenizer_config.json</c>).</summary>
    public string? TokenizerTypeSource { get; init; }
    /// <summary>Pooling modes of <c>1_Pooling/config.json</c> (cls, mean, max, lasttoken, mean_sqrt_len, weightedmean); empty: no configuration.</summary>
    public IReadOnlyList<string> PoolingModes { get; init; } = [];
    /// <summary>Where <see cref="PoolingModes"/> come from (<c>1_Pooling/config.json</c>, or the base model's: <c>org/name: 1_Pooling/config.json</c>).</summary>
    public string? PoolingSource { get; init; }
    /// <summary>The sentence-transformers modules (Transformer, Pooling, Dense, Normalize, ...); empty when the repository has none.</summary>
    public IReadOnlyList<string> Modules { get; init; } = [];
    public int? Dimensions { get; init; }
    public string? DimensionsSource { get; init; }
    public int? MaxSequenceLength { get; init; }
    public string? MaxSequenceLengthSource { get; init; }
    public string? QueryPrefix { get; init; }
    public string? PassagePrefix { get; init; }
    /// <summary>Where the prefixes come from (<c>config_sentence_transformers.json</c> or the model family).</summary>
    public string? PrefixSource { get; init; }
    public string? ModelType { get; init; }
    public string? PipelineTag { get; init; }
    public string? LibraryName { get; init; }
    public long Downloads { get; init; }
    public long Likes { get; init; }
    public DateTimeOffset? LastModified { get; init; }
    public long? Parameters { get; init; }
    public IReadOnlyList<string> Languages { get; init; } = [];
    public bool Multilingual { get; init; }
    public string? BaseModel { get; init; }
    /// <summary>The license of <see cref="BaseModel"/> when this repository declares none (a hint only: the acceptance is still required).</summary>
    public string? BaseModelLicense { get; init; }
    public bool Permissive => Chat.HuggingFaceClient.IsPermissive(License);
    public bool Normalize => Modules.Contains("Normalize");
    public int DenseLayers => Modules.Count(m => m == "Dense");
}

/// <summary>File-name conventions of ONNX exports (Optimum, transformers.js, sentence-transformers).</summary>
public static partial class HfEmbeddingNames
{
    /// <summary>
    /// Precision of an export from its file name: <c>model.onnx</c> and the Optimum levels O1-O3 fp32, O4 and <c>_fp16</c> fp16,
    /// <c>_quantized</c>/<c>_int8</c>/<c>_qint8_*</c> int8, <c>_uint8</c>/<c>_quint8_*</c> uint8, <c>_q4</c>, <c>_q4f16</c>, <c>_bnb4</c>.
    /// </summary>
    public static (string Precision, string? Optimization) Precision(string path)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
        var suffix = name.StartsWith("model", StringComparison.Ordinal) ? name[5..].TrimStart('_') : name;
        return suffix switch
        {
            "" or "optimized" => ("fp32", suffix.Length == 0 ? null : "optimized"),
            "o1" or "o2" or "o3" => ("fp32", suffix.ToUpperInvariant()),
            "o4" => ("fp16", "O4"),
            "fp16" or "f16" => ("fp16", null),
            "quantized" or "int8" or "qint8" => ("int8", null),
            "uint8" or "quint8" => ("uint8", null),
            "q4" => ("q4", null),
            "q4f16" => ("q4f16", null),
            "bnb4" => ("bnb4", null),
            _ when suffix.StartsWith("qint8_", StringComparison.Ordinal) => ("int8", suffix["qint8_".Length..]),
            _ when suffix.StartsWith("quint8_", StringComparison.Ordinal) => ("uint8", suffix["quint8_".Length..]),
            _ when suffix.Contains("fp16", StringComparison.Ordinal) => ("fp16", null),
            _ when suffix.Contains("int8", StringComparison.Ordinal) || suffix.Contains("quant", StringComparison.Ordinal) => ("int8", null),
            _ => ("unknown", null),
        };
    }

    /// <summary>A sentence embedding export: <c>model*.onnx</c> in the repository root or in <c>onnx/</c> (not encoder/decoder pairs or vision parts).</summary>
    public static bool IsModelFile(string path) => ModelFilePattern().IsMatch(path);

    /// <summary>Bytes per weight of a precision (file size ≈ parameters × bytes).</summary>
    public static double? BytesPerWeight(string precision) => precision switch
    {
        "fp32" => 4, "fp16" => 2, "int8" or "uint8" => 1.05, "q4" or "bnb4" => 0.75, "q4f16" => 0.7, _ => null,
    };

    public static long? EstimateBytes(long? parameters, string precision) =>
        parameters is { } p && BytesPerWeight(precision) is { } bytes ? (long)(p * bytes) : null;

    /// <summary>
    /// Suggested query and passage prefixes of well-known model families whose repositories do not declare them (sentence-transformers
    /// <c>prompts</c>): E5 ("query: " / "passage: "), English BGE v1.5 and mxbai (instruction for queries), Nomic ("search_query: " /
    /// "search_document: "), Snowflake Arctic Embed ("query: "). Null for other models (no prefix).
    /// </summary>
    public static (string Query, string Passage)? FamilyPrefixes(string repository)
    {
        var name = repository.ToLowerInvariant();
        if (E5Pattern().IsMatch(name)) return name.Contains("instruct", StringComparison.Ordinal) ? null : ("query: ", "passage: ");
        if (name.Contains("nomic-embed-text", StringComparison.Ordinal)) return ("search_query: ", "search_document: ");
        if (name.Contains("arctic-embed", StringComparison.Ordinal)) return ("query: ", "");
        if ((name.Contains("bge-", StringComparison.Ordinal) && name.Contains("-en", StringComparison.Ordinal) && name.Contains("v1.5", StringComparison.Ordinal))
            || name.Contains("mxbai-embed-large", StringComparison.Ordinal))
            return ("Represent this sentence for searching relevant passages: ", "");
        return null;
    }

    [GeneratedRegex(@"^(?:onnx/)?model(?:_[A-Za-z0-9]+(?:_[A-Za-z0-9]+)*)?\.onnx$", RegexOptions.CultureInvariant)]
    private static partial Regex ModelFilePattern();

    [GeneratedRegex(@"(?:^|[/_-])(?:multilingual-)?e5-(?:small|base|large)", RegexOptions.CultureInvariant)]
    private static partial Regex E5Pattern();
}
