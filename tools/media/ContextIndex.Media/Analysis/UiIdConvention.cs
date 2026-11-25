namespace ContextIndex.Media.Analysis;

/// <summary>
/// The stable UI ids of the feature catalog (AGENTS.md, "Stable UI ids"; the web app's <c>UiCatalog</c>): <c>data-ui-id</c> carries the
/// catalog id, <c>data-ui-key</c> the key of a repeated item. A page's id is its route without parameters, segments joined by dots;
/// the root route is <c>home</c>. Sections and elements nest below it.
/// </summary>
public static class UiIdConvention
{
    public const string IdAttribute = "data-ui-id";
    public const string KeyAttribute = "data-ui-key";

    public static string PageId(string route)
    {
        var segments = route.Split('?', '#')[0].Split('/', StringSplitOptions.RemoveEmptyEntries).Where(s => !s.StartsWith('{')).ToArray();
        return segments.Length == 0 ? "home" : string.Join('.', segments).ToLowerInvariant();
    }

    /// <summary>Whether a catalog id lies on or below a page (<c>admin.ai-models.loaded-card</c> is below <c>admin.ai-models</c>).</summary>
    public static bool IsUnder(string id, string page) => id == page || id.StartsWith(page + ".", StringComparison.Ordinal);
}
