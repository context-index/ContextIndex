using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Embeddings;
using MudBlazor;

namespace ContextIndex.Web.Components.Shared;

/// <summary>Recommendation badges, localized texts and time estimates for catalog embedding models.</summary>
public static class ModelAdvice
{
    /// <summary>Workers of the reference machine (24 logical processors, one worker per physical core).</summary>
    private const int ReferenceParallelism = ModelCatalog.ReferenceProcessorCount / 2;

    /// <summary>The catalog model of a profile that uses the built-in ONNX provider.</summary>
    public static CatalogModel? Catalog(EmbeddingProfile profile) =>
        string.Equals(profile.Provider, "onnx", StringComparison.OrdinalIgnoreCase) ? ModelCatalog.Find(profile.Model) : null;

    /// <summary>Resource key of the recommendation badge, or null.</summary>
    public static string? BadgeKey(ModelRecommendation recommendation) => recommendation switch
    {
        ModelRecommendation.Fast => "ModelBadgeFast",
        ModelRecommendation.Balanced => "ModelBadgeBalanced",
        ModelRecommendation.BestQuality => "ModelBadgeBest",
        ModelRecommendation.Large => "ModelBadgeLarge",
        _ => null,
    };

    public static Color BadgeColor(ModelRecommendation recommendation) => recommendation switch
    {
        ModelRecommendation.Fast => Color.Success,
        ModelRecommendation.Balanced => Color.Info,
        ModelRecommendation.BestQuality => Color.Primary,
        _ => Color.Default,
    };

    /// <summary>Resource key suffix of a model id ("snowflake-arctic-embed-l-v2.0" → "snowflake_arctic_embed_l_v2_0").</summary>
    private static string KeyPart(CatalogModel model) => new(model.Id.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '_').ToArray());

    /// <summary>Localized recommendation text of a model (based on the measured comparison).</summary>
    public static string AdviceKey(CatalogModel model) => "ModelAdvice_" + KeyPart(model);

    /// <summary>Localized description of a model.</summary>
    public static string DescriptionKey(CatalogModel model) => "ModelDescription_" + KeyPart(model);

    /// <summary>
    /// Expected passages per second on this machine: the throughput measured on the reference machine, scaled by the number of
    /// inference workers (one per physical core). A rough estimate: memory bandwidth, CPU generation and other load matter too.
    /// </summary>
    public static double EstimatedChunksPerSecond(CatalogModel model) =>
        model.ReferenceChunksPerSecond * OnnxEmbeddingProvider.DefaultParallelism / ReferenceParallelism;

    /// <summary>Estimated time to embed <paramref name="chunks"/> passages with the profile's model; null when unknown (server providers).</summary>
    public static TimeSpan? EstimateDuration(EmbeddingProfile profile, long chunks)
    {
        if (chunks <= 0) return TimeSpan.Zero;
        if (Catalog(profile) is not { ReferenceChunksPerSecond: > 0 } model) return null;
        return TimeSpan.FromSeconds(chunks / EstimatedChunksPerSecond(model));
    }

    /// <summary>"≈ 3h 05m" style duration (rounded up to whole minutes above one minute).</summary>
    public static string Duration(TimeSpan duration) =>
        duration.TotalMinutes < 1 ? "< 1m" : Ui.Duration(Math.Ceiling(duration.TotalMinutes) * 60);
}
