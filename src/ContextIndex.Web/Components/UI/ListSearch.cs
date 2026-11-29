namespace ContextIndex.Web.Components.UI;

internal static class ListSearch
{
    /// <summary>Lists longer than this get a search box (shorter lists are shown whole).</summary>
    internal const int Threshold = 10;

    /// <summary>Whether a list of <paramref name="count"/> items offers a search box.</summary>
    internal static bool Searchable(int count) => count > Threshold;

    internal static bool Matches(string? query, params ReadOnlySpan<string?> fields)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        foreach (var field in fields)
            if (field?.Contains(query, StringComparison.CurrentCultureIgnoreCase) == true) return true;
        return false;
    }
}
