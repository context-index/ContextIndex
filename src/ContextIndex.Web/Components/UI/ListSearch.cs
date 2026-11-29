namespace ContextIndex.Web.Components.UI;

internal static class ListSearch
{
    internal static bool Matches(string? query, params ReadOnlySpan<string?> fields)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        foreach (var field in fields)
            if (field?.Contains(query, StringComparison.CurrentCultureIgnoreCase) == true) return true;
        return false;
    }
}
