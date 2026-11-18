using System.Text.RegularExpressions;
using ContextIndex.Domain;
namespace ContextIndex.Application;

/// <summary>Extracts explicit arrows from Mermaid and data-source/data-target from HTML snippets.
/// These are diagram edges, NOT verified code dependencies or database foreign keys.</summary>
public static class DiagramAnalyzer
{
    private static readonly Regex Arrow = new(@"(?<from>[A-Za-z][\w-]*)\s*(?:-->|-.->|==>|---)\s*(?:\|[^|]*\|\s*)?(?<to>[A-Za-z][\w-]*)", RegexOptions.Compiled);
    private static readonly Regex DataEdge = new("""data-source\s*=\s*['"](?<from>[^'"]+)['"][^>]*data-target\s*=\s*['"](?<to>[^'"]+)['"]""", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    public static (IReadOnlyList<KnowledgeEntity> Entities, IReadOnlyList<KnowledgeRelation> Relations) Extract(SourceDocument doc)
    {
        var nodes = new Dictionary<string, KnowledgeEntity>(StringComparer.Ordinal);
        var edges = new List<KnowledgeRelation>();
        var lines = doc.Content.Replace("\r\n", "\n").Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var text = lines[i];
            foreach (var regex in new[] { Arrow, DataEdge })
            foreach (Match m in regex.Matches(text))
            {
                var from = m.Groups["from"].Value;
                var to = m.Groups["to"].Value;
                if (from.Length > 120 || to.Length > 120) continue;
                KnowledgeEntity Node(string name)
                {
                    if (!nodes.TryGetValue(name, out var entity))
                    {
                        entity = new KnowledgeEntity($"{doc.Id}:diagram:{name}", doc.ProjectId, doc.Id, "diagram-node", name, i + 1);
                        nodes.Add(name, entity);
                    }
                    return entity;
                }
                var left = Node(from); var right = Node(to);
                edges.Add(new KnowledgeRelation($"{doc.Id}:diagram-edge:{i + 1}:{edges.Count}",doc.ProjectId,
                    left.Id,right.Id,"diagram-flow",doc.Id,i + 1,false));
            }
        }
        return (nodes.Values.ToArray(), edges);
    }
}
