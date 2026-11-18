using System.Text.Json;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Storage;

namespace ContextIndex.Infrastructure.Persistence;

/// <summary>Dapper row types and mapping shared by the provider knowledge stores.</summary>
public static class KnowledgeRows
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string? SerializeProperties(IReadOnlyDictionary<string, string>? properties) =>
        properties is null || properties.Count == 0 ? null : JsonSerializer.Serialize(properties, Json);

    public static long ToUnixMs(DateTimeOffset value) => value.ToUnixTimeMilliseconds();
    public static DateTimeOffset FromUnixMs(long value) => DateTimeOffset.FromUnixTimeMilliseconds(value);

    public sealed class DocumentRow
    {
        public long Id { get; set; }
        public string ProjectId { get; set; } = "";
        public string SourceId { get; set; } = "";
        public string SourceName { get; set; } = "";
        public string Path { get; set; } = "";
        public string DocumentKey { get; set; } = "";
        public string Title { get; set; } = "";
        public string Kind { get; set; } = "";
        public string? Numbering { get; set; }
        public string? Language { get; set; }
        public string ContentHash { get; set; } = "";
        public long SizeBytes { get; set; }
        public long LineCount { get; set; }
        public string? GitBranch { get; set; }
        public string? GitCommit { get; set; }
        public bool Uncommitted { get; set; }
        public string Scope { get; set; } = "Local";
        public long? ModifiedAt { get; set; }
        public long IndexedAt { get; set; }
        public string AnalysisStatus { get; set; } = "ok";
        public string? Content { get; set; }

        public DocumentRecord ToRecord() => new()
        {
            Id = Id, ProjectId = ProjectId, SourceId = Guid.TryParse(SourceId, out var g) ? g : Guid.Empty, SourceName = SourceName,
            Path = Path, DocumentKey = DocumentKey, Title = Title, Kind = Kind, Numbering = Numbering, Language = Language,
            ContentHash = ContentHash, SizeBytes = SizeBytes, LineCount = (int)LineCount, GitBranch = GitBranch, GitCommit = GitCommit,
            Uncommitted = Uncommitted, Scope = Enum.TryParse<KnowledgeScope>(Scope, true, out var s) ? s : KnowledgeScope.Local,
            ModifiedAt = ModifiedAt is { } m ? FromUnixMs(m) : null, IndexedAt = FromUnixMs(IndexedAt), AnalysisStatus = AnalysisStatus, Content = Content,
        };
    }

    public sealed class StateRow
    {
        public long Id { get; set; }
        public string Path { get; set; } = "";
        public string ContentHash { get; set; } = "";
        public long SizeBytes { get; set; }
        public long? ModifiedAt { get; set; }
        public string? ChangeToken { get; set; }
        public string AnalyzerFingerprint { get; set; } = "";
        public string? GitCommit { get; set; }
        public bool Uncommitted { get; set; }

        public StoredDocumentState ToRecord() => new(Id, Path, ContentHash, SizeBytes, ModifiedAt is { } m ? FromUnixMs(m) : null,
            ChangeToken, AnalyzerFingerprint, GitCommit, Uncommitted);
    }

    public sealed class ChunkRow
    {
        public long Id { get; set; }
        public long DocumentId { get; set; }
        public long Ordinal { get; set; }
        public long StartLine { get; set; }
        public long EndLine { get; set; }
        public string Text { get; set; } = "";
        public string? HeadingPath { get; set; }
        public string TextHash { get; set; } = "";

        public ChunkRecord ToRecord() => new(Id, DocumentId, (int)Ordinal, (int)StartLine, (int)EndLine, Text, HeadingPath, TextHash);
    }

    public sealed class EntityRow
    {
        public long Id { get; set; }
        public string ProjectId { get; set; } = "";
        public long DocumentId { get; set; }
        public string DocumentPath { get; set; } = "";
        public string SourceName { get; set; } = "";
        public string Key { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Name { get; set; } = "";
        public string? QualifiedName { get; set; }
        public string? ContainerKey { get; set; }
        public long StartLine { get; set; }
        public long EndLine { get; set; }
        public long Certainty { get; set; }
        public string? Signature { get; set; }
        public string? Description { get; set; }
        public string? Properties { get; set; }
        public string Origin { get; set; } = "";
        public string? GitCommit { get; set; }
        public string? GitBranch { get; set; }
        public bool Uncommitted { get; set; }
        public string Scope { get; set; } = "Local";

        public EntityRecord ToRecord() => new()
        {
            Id = Id, ProjectId = ProjectId, DocumentId = DocumentId, DocumentPath = DocumentPath, SourceName = SourceName, Key = Key, Kind = Kind,
            Name = Name, QualifiedName = QualifiedName, ContainerKey = ContainerKey, StartLine = (int)StartLine, EndLine = (int)EndLine,
            Certainty = (Certainty)Certainty, Signature = Signature, Description = Description, PropertiesJson = Properties, Origin = Origin, GitCommit = GitCommit,
            GitBranch = GitBranch, Uncommitted = Uncommitted, Scope = ParseScope(Scope),
        };
    }

    public sealed class RelationRow
    {
        public long Id { get; set; }
        public string ProjectId { get; set; } = "";
        public long DocumentId { get; set; }
        public string DocumentPath { get; set; } = "";
        public string SourceName { get; set; } = "";
        public string FromKey { get; set; } = "";
        public string ToKey { get; set; } = "";
        public string? ResolvedKey { get; set; }
        public string? ResolvedProjectId { get; set; }
        public string Resolution { get; set; } = "pending";
        public string Kind { get; set; } = "";
        public long Certainty { get; set; }
        public long Line { get; set; }
        public string? Description { get; set; }
        public string? Properties { get; set; }
        public string Origin { get; set; } = "";
        public string? GitCommit { get; set; }
        public string? GitBranch { get; set; }
        public bool Uncommitted { get; set; }
        public string Scope { get; set; } = "Local";

        public RelationRecord ToRecord() => new()
        {
            Id = Id, ProjectId = ProjectId, DocumentId = DocumentId, DocumentPath = DocumentPath, SourceName = SourceName, FromKey = FromKey,
            ToKey = ToKey, ResolvedKey = ResolvedKey, ResolvedProjectId = ResolvedProjectId, Resolution = Resolution, Kind = Kind,
            Certainty = (Certainty)Certainty, Line = (int)Line, Description = Description, PropertiesJson = Properties, Origin = Origin, GitCommit = GitCommit,
            GitBranch = GitBranch, Uncommitted = Uncommitted, Scope = ParseScope(Scope),
        };
    }

    private static KnowledgeScope ParseScope(string? scope) => Enum.TryParse<KnowledgeScope>(scope, true, out var s) ? s : KnowledgeScope.Local;

    public sealed class SectionRow
    {
        public long Id { get; set; }
        public long DocumentId { get; set; }
        public string ProjectId { get; set; } = "";
        public string SourceId { get; set; } = "";
        public string DocumentPath { get; set; } = "";
        public string DocumentTitle { get; set; } = "";
        public string? Numbering { get; set; }
        public string Title { get; set; } = "";
        public long Level { get; set; }
        public long StartLine { get; set; }
        public long EndLine { get; set; }

        public SectionRecord ToRecord() => new(Id, DocumentId, ProjectId, Guid.TryParse(SourceId, out var g) ? g : Guid.Empty, DocumentPath,
            DocumentTitle, Numbering, Title, (int)Level, (int)StartLine, (int)EndLine);
    }

    /// <summary>Builds full-text query terms: words of the query plus split identifiers ("CustomerId" → customer, id).</summary>
    public static IReadOnlyList<string> QueryTerms(string query)
    {
        var terms = new List<string>();
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(query, @"[\p{L}\p{N}_]+"))
        {
            var raw = match.Value;
            if (raw.Length >= 2) terms.Add(raw.ToLowerInvariant());
            foreach (var part in Core.Text.TextUtilities.SplitIdentifier(raw).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (part.Length >= 2) terms.Add(part);
            }
        }
        return terms.Distinct(StringComparer.Ordinal).Take(24).ToList();
    }
}
