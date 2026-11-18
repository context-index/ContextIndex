using System.Text.RegularExpressions;
using ContextIndex.Domain;

namespace ContextIndex.Application;

/// <summary>
/// Extracts structured table and column evidence from Markdown documentation tables.
/// Conservative: only associates columns with explicitly named database tables.
/// </summary>
public sealed class StructuredMarkdownAnalyzer : IFileAnalyzer
{
    private static readonly Regex TableHeading = new(@"(?:^|[#\s])(?:Table|Tabelle)\s*[:\-]\s*(?<name>[\w.\[\]]+)",RegexOptions.Compiled|RegexOptions.IgnoreCase);
    private static readonly Regex HeaderSeparator = new(@"^\s*\|?\s*:?-{2,}:?\s*(?:\|\s*:?-{2,}:?\s*)+\|?\s*$",RegexOptions.Compiled);
    private static readonly Regex ReferenceName = new(@"(?<table>[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)?)\s*(?:\.[A-Za-z_]\w*|\([A-Za-z_]\w*\))?",RegexOptions.Compiled);
    public bool Supports(string extension) => extension is ".md" or ".markdown" or ".txt" or ".sql";
    public IReadOnlyList<KnowledgeEntity> ExtractEntities(SourceDocument document) => Analyze(document).Entities;
    public IReadOnlyList<KnowledgeRelation> ExtractRelations(SourceDocument document,IReadOnlyList<KnowledgeEntity> entities) => Analyze(document).Relations;
    private static (IReadOnlyList<KnowledgeEntity> Entities,IReadOnlyList<KnowledgeRelation> Relations) Analyze(SourceDocument doc)
    {
        var baseEntities = MarkdownAnalyzer.ExtractEntities(doc);
        var result = new Dictionary<string, KnowledgeEntity>(StringComparer.OrdinalIgnoreCase);
        foreach (var entity in baseEntities) result[entity.Id] = entity;
        var edges = MarkdownAnalyzer.ExtractRelations(doc,baseEntities).ToList();
        var lines = doc.Content.Replace("\r\n","\n").Split('\n');
        string? currentTable = baseEntities.FirstOrDefault(x=>x.Kind=="table")?.Name;
        for (var i=0;i<lines.Length;i++)
        {
            var heading=TableHeading.Match(lines[i]);
            if (heading.Success)
            {
                currentTable=heading.Groups["name"].Value.Trim('[',']');
                var tableId=$"{doc.ProjectId}:table:{currentTable.ToLowerInvariant()}";
                result.TryAdd(tableId,new KnowledgeEntity(tableId,doc.ProjectId,doc.Id,"table",currentTable,i+1));
            }
            if (currentTable is null || i+2 >= lines.Length || !lines[i].Contains('|')) continue;
            var headers=Cells(lines[i]);
            if (headers.Length < 2 || !HeaderSeparator.IsMatch(lines[i+1])) continue;
            var nameColumn=Array.FindIndex(headers,x=>
                x.Equals("Column",StringComparison.OrdinalIgnoreCase)
                || x.Equals("Column Name",StringComparison.OrdinalIgnoreCase)
                || x.Equals("Spalte",StringComparison.OrdinalIgnoreCase)
                || x.Equals("Spaltenname",StringComparison.OrdinalIgnoreCase)
                || x.Equals("Field",StringComparison.OrdinalIgnoreCase)
                || x.Equals("Feld",StringComparison.OrdinalIgnoreCase));
            if(nameColumn < 0)continue;
            var fkColumn=Array.FindIndex(headers,x=>x.Contains("Foreign",StringComparison.OrdinalIgnoreCase)
                || x.Equals("FK",StringComparison.OrdinalIgnoreCase)
                || x.Contains("Fremd",StringComparison.OrdinalIgnoreCase));
            var tableIdCurrent=$"{doc.ProjectId}:table:{currentTable.ToLowerInvariant()}";
            for(var row=i+2;row<lines.Length && lines[row].Contains('|');row++)
            {
                var values=Cells(lines[row]);
                if(values.Length <= nameColumn)continue;
                var columnName=values[nameColumn].Trim('`','[',']',' ');
                if(!Regex.IsMatch(columnName,@"^[A-Za-z_]\w*$"))continue;
                var entityId=$"{doc.Id}:column:{currentTable.ToLowerInvariant()}:{columnName.ToLowerInvariant()}";
                result.TryAdd(entityId,new KnowledgeEntity(entityId,doc.ProjectId,doc.Id,"column",$"{currentTable}.{columnName}",row+1));
                edges.Add(new KnowledgeRelation($"{entityId}:member",doc.ProjectId,tableIdCurrent,entityId,
                    "has-column",doc.Id,row+1,true));
                if(fkColumn < 0 || values.Length <= fkColumn)continue;
                var foreign=values[fkColumn].Trim();
                if(string.IsNullOrWhiteSpace(foreign) || foreign is "-" or "—")continue;
                var target=ReferenceName.Match(foreign);
                if(!target.Success)continue;
                var name=target.Groups["table"].Value;
                if(name.Equals("yes",StringComparison.OrdinalIgnoreCase)
                    || name.Equals("ja",StringComparison.OrdinalIgnoreCase)
                    || name.Equals("true",StringComparison.OrdinalIgnoreCase))continue;
                edges.Add(new KnowledgeRelation($"{entityId}:fk",doc.ProjectId,entityId,
                    $"{doc.ProjectId}:table:{name.ToLowerInvariant()}","foreign-key-candidate",doc.Id,row+1,false));
            }
        }
        return (result.Values.ToArray(),edges);
    }
    private static string[] Cells(string row) => row.Trim().Trim('|').Split('|').Select(x=>x.Trim()).ToArray();
}
