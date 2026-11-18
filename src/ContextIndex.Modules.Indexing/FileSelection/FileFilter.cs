using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;

namespace ContextIndex.Modules.Indexing.FileSelection;

/// <summary>Decides which files of a source folder are indexed and how certain their facts are.</summary>
public sealed class FileFilter
{
    private static readonly string[] ReadMeExtensions = [".md", ".markdown", ".txt"];
    private readonly HashSet<string> extensions;
    private readonly HashSet<string> documentationExtensions;
    private readonly IgnoreMatcher excludes;
    private readonly SourceKind kind;

    private FileFilter(HashSet<string> extensions, HashSet<string> documentationExtensions, IgnoreMatcher excludes, SourceKind kind)
    {
        this.extensions = extensions;
        this.documentationExtensions = documentationExtensions;
        this.excludes = excludes;
        this.kind = kind;
    }

    public IReadOnlyCollection<string> Extensions => extensions;

    /// <summary>Configured exclusion patterns that are invalid and therefore ignored.</summary>
    public IReadOnlyList<string> PatternErrors => excludes.Errors;

    public static FileFilter Create(SourceFolder folder, SystemSettings settings)
    {
        var docs = new HashSet<string>(settings.DocumentationExtensions.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        var code = new HashSet<string>(settings.CodeExtensions.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        HashSet<string> selected;
        if (folder.IncludeExtensions.Count > 0)
        {
            selected = new HashSet<string>(folder.IncludeExtensions.Select(Normalize), StringComparer.OrdinalIgnoreCase);
        }
        else
        {
            selected = folder.Kind switch
            {
                SourceKind.Documentation => [.. docs, ".sql"],
                SourceKind.Code => [.. code, .. ReadMeExtensions],
                _ => [.. docs, .. code],
            };
            selected = new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase);
        }
        var matcher = new IgnoreMatcher(ignoreCase: OperatingSystem.IsWindows());
        matcher.Add(settings.GlobalExcludePatterns);
        matcher.Add(folder.ExcludePatterns);
        return new FileFilter(selected, docs, matcher, folder.Kind);
    }

    public bool IsIncluded(string relativePath)
    {
        var ext = System.IO.Path.GetExtension(relativePath);
        if (string.IsNullOrEmpty(ext) || !extensions.Contains(ext)) return false;
        return !excludes.IsIgnored(relativePath);
    }

    public bool IsDirectoryExcluded(string relativeDirectory) => excludes.IsIgnored(relativeDirectory, isDirectory: true);

    /// <summary>
    /// Facts from documentation formats, or from any file in a documentation folder, are <see cref="Certainty.Documented"/>;
    /// facts parsed from real source artifacts in code folders are <see cref="Certainty.Verified"/>.
    /// </summary>
    public Certainty FactCertaintyFor(string relativePath)
    {
        if (kind == SourceKind.Documentation) return Certainty.Documented;
        var ext = System.IO.Path.GetExtension(relativePath);
        return documentationExtensions.Contains(ext) ? Certainty.Documented : Certainty.Verified;
    }

    public static string DocumentKindFor(string relativePath) => System.IO.Path.GetExtension(relativePath).ToLowerInvariant() switch
    {
        ".md" or ".markdown" => "markdown",
        ".txt" or ".text" => "text",
        ".cs" => "csharp",
        ".sql" => "sql",
        ".dart" => "dart",
        ".html" or ".htm" => "html",
        ".svg" => "svg",
        ".mmd" or ".mermaid" => "mermaid",
        var other => other.TrimStart('.') is { Length: > 0 } e ? e : "file",
    };

    private static string Normalize(string ext)
    {
        var e = ext.Trim().ToLowerInvariant();
        return e.StartsWith('.') ? e : "." + e;
    }
}
