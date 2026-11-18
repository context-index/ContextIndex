using System.Text.RegularExpressions;
using ContextIndex.Domain;
namespace ContextIndex.Application;

public static partial class MarkdownAnalyzer
{
    [GeneratedRegex(@"^\s*#{1,6}\s+(?:(?<num>\d+(?:\.\d+)*)\s*[.:-]?\s+)?(?<title>.+?)\s*$")]
    private static partial Regex HeadingRegex();
    [GeneratedRegex(@"\b(?:CREATE\s+TABLE|TABLE)\s+(?:\[?(?<schema>[\w]+)\]?\.)?\[?(?<name>[\w]+)\]?", RegexOptions.IgnoreCase)]
    private static partial Regex TableRegex();
    [GeneratedRegex(@"\b(?:CREATE\s+TRIGGER|TRIGGER)\s+\[?(?<name>[\w]+)\]?", RegexOptions.IgnoreCase)]
    private static partial Regex TriggerRegex();
    [GeneratedRegex(@"\b(?:FOREIGN\s+KEY|REFERENCES)\s+(?:\([^)]*\)\s*)?(?:\[?(?<schema>[\w]+)\]?\.)?\[?(?<name>[\w]+)\]?", RegexOptions.IgnoreCase)]
    private static partial Regex ReferencesRegex();
    [GeneratedRegex(@"\b(?:CREATE\s+(?:UNIQUE\s+)?INDEX|INDEX)\s+\[?(?<name>[\w]+)\]?", RegexOptions.IgnoreCase)]
    private static partial Regex IndexRegex();

    public static (string Title, string? Numbering) ReadHeading(string text, string fallback)
    {
        foreach (var line in text.Split('\n'))
        {
            var match = HeadingRegex().Match(line);
            if (match.Success) return (match.Groups["title"].Value.Trim(),
                match.Groups["num"].Success ? match.Groups["num"].Value : null);
        }
        return (fallback, null);
    }

    public static IReadOnlyList<DocumentChunk> Chunk(SourceDocument doc, int targetLines = 45)
    {
        if (targetLines < 5) throw new ArgumentOutOfRangeException(nameof(targetLines));
        var lines = doc.Content.Replace("\r\n", "\n").Split('\n');
        var boundaries = new List<int> { 0 };
        var inFence = false;
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].TrimStart().StartsWith("```", StringComparison.Ordinal)) inFence = !inFence;
            if (i > boundaries[^1] && !inFence && lines[i].StartsWith("# ", StringComparison.Ordinal)) boundaries.Add(i);
            else if (i - boundaries[^1] >= targetLines && !inFence && string.IsNullOrWhiteSpace(lines[i])) boundaries.Add(i + 1);
        }
        if (boundaries[^1] != lines.Length) boundaries.Add(lines.Length);
        var output = new List<DocumentChunk>();
        for (var i = 0; i < boundaries.Count - 1; i++)
        {
            var start = boundaries[i]; var end = boundaries[i + 1];
            var text = string.Join('\n', lines[start..end]).Trim();
            if (text.Length == 0) continue;
            output.Add(new DocumentChunk($"{doc.Id}:{start + 1}", doc.Id, doc.ProjectId, text, start + 1, end));
        }
        return output;
    }

    public static IReadOnlyList<KnowledgeEntity> ExtractEntities(SourceDocument doc)
    {
        var lines = doc.Content.Replace("\r\n", "\n").Split('\n');
        var entities = new Dictionary<string, KnowledgeEntity>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < lines.Length; i++)
        {
            foreach (var (kind, re) in new[] { ("table", TableRegex()), ("trigger", TriggerRegex()), ("index", IndexRegex()) })
            foreach (Match match in re.Matches(lines[i]))
            {
                var name = (match.Groups["schema"].Success ? match.Groups["schema"].Value + "." : "") + match.Groups["name"].Value;
                var id = $"{doc.ProjectId}:{kind}:{name.ToLowerInvariant()}";
                entities.TryAdd(id, new KnowledgeEntity(id, doc.ProjectId, doc.Id, kind, name, i + 1));
            }
        }
        return entities.Values.ToArray();
    }

    public static IReadOnlyList<KnowledgeRelation> ExtractRelations(SourceDocument doc, IReadOnlyList<KnowledgeEntity> entities)
    {
        // Cross-file references are only candidates until validated against a known table.
        var primary = entities.FirstOrDefault(e => e.Kind == "table");
        if (primary is null) return [];
        var relations = new List<KnowledgeRelation>();
        var lines = doc.Content.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        foreach (Match match in ReferencesRegex().Matches(lines[i]))
        {
            var name = (match.Groups["schema"].Success ? match.Groups["schema"].Value + "." : "") + match.Groups["name"].Value;
            if (name.Equals(primary.Name, StringComparison.OrdinalIgnoreCase)) continue;
            var to = $"{doc.ProjectId}:table:{name.ToLowerInvariant()}";
            relations.Add(new KnowledgeRelation($"{doc.Id}:ref:{i + 1}:{relations.Count}", doc.ProjectId,
                primary.Id, to, "references_candidate", doc.Id, i + 1, false));
        }
        return relations;
    }
}
