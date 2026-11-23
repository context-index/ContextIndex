using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// The languages analyzed with Tree-sitter, their grammars and extractors. Only languages whose grammar ships for every release platform
/// (win-x64, win-arm64, linux-x64, linux-arm64, osx-x64, osx-arm64) and that measured better than the structural analyzer are listed
/// (docs/ANALYZERS.md, "Tree-sitter"); all other languages keep the structural analyzer.
/// </summary>
internal static class TreeSitterLanguages
{
    private delegate SyntaxExtractor Factory(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId);

    private static readonly Dictionary<string, Factory> Extractors = new(StringComparer.Ordinal)
    {
        ["typescript"] = (g, s, p, path, m) => new JavaScriptSyntax(g, s, p, path, m),
        ["javascript"] = (g, s, p, path, m) => new JavaScriptSyntax(g, s, p, path, m),
        ["python"] = (g, s, p, path, m) => new PythonSyntax(g, s, p, path, m),
        ["java"] = (g, s, p, path, m) => new JavaSyntax(g, s, p, path, m),
        ["go"] = (g, s, p, path, m) => new GoSyntax(g, s, p, path, m),
    };

    /// <summary>Every grammar the analyzer may load (the native libraries <c>tree-sitter-{name}</c> shipped with the release).</summary>
    public static IReadOnlyList<string> Grammars { get; } = ["typescript", "tsx", "javascript", "python", "java", "go"];

    /// <summary>The language ids analyzed with Tree-sitter.</summary>
    public static IReadOnlyCollection<string> Languages => Extractors.Keys;

    /// <summary>The language and grammar of a file, or null when it is not analyzed with Tree-sitter.</summary>
    public static (SourceLanguage Language, string Grammar)? For(string relativePath)
    {
        if (SourceLanguages.ForPath(relativePath) is not { } language || !Extractors.ContainsKey(language.Id)) return null;
        var grammar = language.Id switch
        {
            "typescript" => relativePath.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) ? "tsx" : "typescript",
            _ => language.Id,
        };
        return (language, grammar);
    }

    public static SyntaxExtractor Create(string languageId, LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId) =>
        Extractors[languageId](grammar, scanned, profile, path, moduleId);
}
