using System.Text;
namespace ContextIndex.Application;

/// <summary>Produces a safe, bounded Mermaid flowchart from indexed relation evidence.
/// The rendered diagram is an evidence map, not a verified runtime call graph.</summary>
public static class RelationDiagramFormatter
{
    public static string ToMermaid(RelationTrace trace)
    {
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        string Id(string source)
        {
            if (!nodes.TryGetValue(source,out var id))
            {
                id="n"+nodes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                nodes[source]=id;
            }
            return id;
        }
        Id(trace.RootEntityId);
        foreach(var edge in trace.Relations)
        {
            Id(edge.Relation.FromEntityId);
            Id(edge.Relation.ToEntityId);
        }
        static string Clean(string value,int max)
        {
            var clean = new string(value.Where(c=>char.IsLetterOrDigit(c) || c is ' ' or '.' or ':' or '_' or '-').ToArray());
            return clean.Length>max?clean[..max]:clean;
        }
        var text=new StringBuilder("flowchart LR\n");
        foreach(var (label,id) in nodes)
            text.Append("    ").Append(id).Append("[\"").Append(Clean(label,100)).Append("\"]\n");
        foreach(var edge in trace.Relations)
            text.Append("    ").Append(nodes[edge.Relation.FromEntityId])
                .Append(edge.Relation.Confirmed ? " -->" : " -.->")
                .Append("|\"").Append(Clean(edge.Relation.Kind,40)).Append("\"| ")
                .Append(nodes[edge.Relation.ToEntityId]).Append('\n');
        return text.ToString();
    }
}
