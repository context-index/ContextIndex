using System.Text.Json;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;

namespace ContextIndex.Modules.Knowledge;

internal static class Mapping
{
    public static string ScopeName(KnowledgeScope scope) => scope == KnowledgeScope.Approved ? "approved" : "local";

    public static DocumentSummary ToSummary(DocumentRecord d) => new()
    {
        DocumentId = d.Id, ProjectId = d.ProjectId, Source = d.SourceName, Path = d.Path, Title = d.Title, Kind = d.Kind,
        Numbering = d.Numbering, Language = d.Language, LineCount = d.LineCount, SizeBytes = d.SizeBytes, Branch = d.GitBranch,
        Commit = d.GitCommit, Uncommitted = d.Uncommitted, Scope = ScopeName(d.Scope), IndexedAt = d.IndexedAt, ModifiedAt = d.ModifiedAt,
        AnalysisStatus = d.AnalysisStatus,
    };

    public static EntityLocation Location(EntityRecord e) =>
        new(e.DocumentId, e.ProjectId, e.SourceName, e.DocumentPath, e.StartLine, e.EndLine, e.Certainty.ToWire(), ScopeName(e.Scope), e.GitBranch, e.GitCommit, e.Uncommitted);

    public static EntityLocation Evidence(RelationRecord r) =>
        new(r.DocumentId, r.ProjectId, r.SourceName, r.DocumentPath, r.Line, r.Line, r.Certainty.ToWire(), ScopeName(r.Scope), r.GitBranch, r.GitCommit, r.Uncommitted);

    public static IReadOnlyDictionary<string, string>? Properties(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<Dictionary<string, string>>(json); }
        catch (JsonException) { return null; }
    }

    /// <summary>Groups per-document entity rows by key into summaries (strongest certainty first).</summary>
    public static List<EntitySummary> Summarize(IEnumerable<EntityRecord> records) => records
        .GroupBy(e => e.Key, StringComparer.Ordinal)
        .Select(g =>
        {
            var ordered = g.OrderBy(e => e.Certainty).ThenBy(e => e.ProjectId, StringComparer.Ordinal).ThenBy(e => e.DocumentPath, StringComparer.Ordinal).ThenBy(e => e.StartLine).ToList();
            var primary = ordered[0];
            return new EntitySummary
            {
                Key = g.Key, Kind = primary.Kind, Name = primary.Name, QualifiedName = primary.QualifiedName,
                Projects = ordered.Select(e => e.ProjectId).Distinct(StringComparer.Ordinal).ToList(),
                PrimaryLocation = Location(primary), Definitions = ordered.Count, Certainty = primary.Certainty.ToWire(),
                UncommittedOnly = ordered.All(e => e.Uncommitted), LocalOnly = ordered.All(e => e.Scope != KnowledgeScope.Approved),
            };
        })
        .ToList();

    public static EntityDefinition Definition(EntityRecord e) => new()
    {
        Location = Location(e), Signature = e.Signature, Description = e.Description, Properties = Properties(e.PropertiesJson), Origin = e.Origin,
    };
}
