namespace ContextIndex.Core.Text;

/// <summary>Process-wide regular-expression safety net.</summary>
public static class RegexDefaults
{
    public static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Sets the default match timeout for every <see cref="System.Text.RegularExpressions.Regex"/> without an explicit
    /// timeout (analyzers, plugins), so a pathological input cannot pin a worker thread. Call before any regex is created.
    /// </summary>
    public static void Apply() => AppContext.SetData("REGEX_DEFAULT_MATCH_TIMEOUT", MatchTimeout);
}
