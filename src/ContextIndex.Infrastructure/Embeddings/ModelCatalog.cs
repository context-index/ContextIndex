using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Embeddings;

public sealed record ModelFile(string RemotePath, string LocalName, string Sha256, long SizeBytes);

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
    IReadOnlyList<ModelFile> Files)
{
    public long TotalBytes => Files.Sum(f => f.SizeBytes);
}

/// <summary>
/// Built-in local embedding models. Files are pinned to an exact upstream revision and verified by SHA-256 after
/// download; models can also be copied manually for air-gapped installations.
/// </summary>
public static class ModelCatalog
{
    public const string ModelFileName = "model.onnx";
    public const string TokenizerFileName = "tokenizer.json";
    public const string DefaultModelId = "multilingual-e5-small";
    public const string DefaultProfileId = "default";

    public static readonly IReadOnlyList<CatalogModel> Models =
    [
        new CatalogModel(
            Id: DefaultModelId,
            DisplayName: "multilingual-e5-small (int8, 384 dimensions)",
            Description: "Multilingual retrieval model (about 100 languages incl. German, English, French, Italian). Quantized for CPU inference; about 118 MB.",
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
            ]),
    ];

    public static CatalogModel? Find(string id) => Models.FirstOrDefault(m => string.Equals(m.Id, id, StringComparison.OrdinalIgnoreCase));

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
        var model = Models[0];
        return new EmbeddingProfile
        {
            Id = DefaultProfileId,
            DisplayName = "Local multilingual (default)",
            Provider = "onnx",
            Model = model.Id,
            Dimensions = model.Dimensions,
            MaxInputTokens = model.MaxTokens,
            BatchSize = 16,
            QueryPrefix = model.QueryPrefix,
            PassagePrefix = model.PassagePrefix,
            Revision = model.Revision[..12],
            IsDefault = true,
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
