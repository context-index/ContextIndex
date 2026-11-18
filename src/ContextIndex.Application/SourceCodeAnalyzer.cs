using System.Text.RegularExpressions;
using ContextIndex.Domain;

namespace ContextIndex.Application;

/// <summary>
/// Conservative source-symbol extractor for .cs and .dart. This is a lexical analyzer,
/// not a substitute for Roslyn or a Dart AST; cross-file references are candidates only.
/// </summary>
public sealed class SourceCodeAnalyzer : IFileAnalyzer
{
    private static readonly Regex CSharpType = new(@"\b(?:class|record|struct|interface|enum)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);
    private static readonly Regex DartType = new(@"\b(?:class|mixin|enum|extension)\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled);
    private static readonly Regex CSharpMethod = new(@"\b(?:public|private|protected|internal)\s+(?:(?:static|async|virtual|override|sealed|abstract|partial)\s+)*(?:[A-Za-z_][\w<>,?.\[\]]*\s+)+(?<name>[A-Za-z_]\w*)\s*\(", RegexOptions.Compiled);
    private static readonly Regex DartMethod = new(@"\b(?:Future<[^>]+>|Future|void|int|bool|String|double)\s+(?<name>[A-Za-z_]\w*)\s*\(", RegexOptions.Compiled);
    public bool Supports(string extension) => extension.Equals(".cs", StringComparison.OrdinalIgnoreCase)
        || extension.Equals(".dart", StringComparison.OrdinalIgnoreCase);
    public IReadOnlyList<KnowledgeEntity> ExtractEntities(SourceDocument document)
    {
        var csharp = document.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
        var types = csharp ? CSharpType : DartType;
        var methods = csharp ? CSharpMethod : DartMethod;
        var results = new List<KnowledgeEntity>();
        var lines = document.Content.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            // Avoid treating single-line comments as declarations.
            var line = lines[i].TrimStart();
            if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith("*", StringComparison.Ordinal)) continue;
            foreach (Match match in types.Matches(line))
            {
                var name = match.Groups["name"].Value;
                results.Add(new KnowledgeEntity($"{document.Id}:type:{i + 1}:{name}", document.ProjectId,
                    document.Id, "type", name, i + 1));
            }
            foreach (Match match in methods.Matches(line))
            {
                var name = match.Groups["name"].Value;
                results.Add(new KnowledgeEntity($"{document.Id}:method:{i + 1}:{name}", document.ProjectId,
                    document.Id, "method", name, i + 1));
            }
        }
        return results;
    }
    public IReadOnlyList<KnowledgeRelation> ExtractRelations(SourceDocument document, IReadOnlyList<KnowledgeEntity> entities) => [];
}
