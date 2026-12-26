// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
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

    /// <summary>A stored relation of an analysis origin, as <see cref="UnchangedAnalyses"/> compares it.</summary>
    public sealed record StoredAnalysisRelation(long DocumentId, string Origin, string FromKey, string ToKey, string Kind, int Certainty, int Line,
        string? Description, string? Properties, string? TargetProjectId);

    /// <summary>
    /// The replacements to apply with the semantics of applying them one after another: for a document and origin listed more than
    /// once only the last list remains, so earlier ones are dropped (in order otherwise).
    /// </summary>
    public static IReadOnlyList<AnalysisReplacement> LastPerDocumentAndOrigin(IReadOnlyList<AnalysisReplacement> replacements)
    {
        var last = new Dictionary<(long, string), int>();
        for (var i = 0; i < replacements.Count; i++) last[(replacements[i].DocumentId, replacements[i].Origin)] = i;
        if (last.Count == replacements.Count) return replacements;
        return replacements.Where((r, i) => last[(r.DocumentId, r.Origin)] == i).ToList();
    }

    /// <summary>
    /// The (document, origin) pairs of <paramref name="candidates"/> (replacements with <see cref="AnalysisReplacement.SkipIfUnchanged"/>)
    /// whose stored facts already are exactly the replacement: no entities on either side and the same relations as a multiset, compared
    /// as the store writes them (<paramref name="store"/> maps a new relation's description and properties to the stored values).
    /// </summary>
    public static HashSet<(long DocumentId, string Origin)> UnchangedAnalyses(IEnumerable<AnalysisReplacement> candidates,
        IEnumerable<(long DocumentId, string Origin)> withEntities, IEnumerable<StoredAnalysisRelation> stored,
        Func<ExtractedRelation, (string? Description, string? Properties)> store)
    {
        var entities = withEntities.ToHashSet();
        var existing = new Dictionary<(long, string), List<string>>();
        foreach (var row in stored)
        {
            if (!existing.TryGetValue((row.DocumentId, row.Origin), out var list)) existing[(row.DocumentId, row.Origin)] = list = [];
            list.Add(Signature(row.FromKey, row.ToKey, row.Kind, row.Certainty, row.Line, row.Description, row.Properties, row.TargetProjectId));
        }
        var unchanged = new HashSet<(long, string)>();
        foreach (var candidate in candidates)
        {
            var key = (candidate.DocumentId, candidate.Origin);
            if (!candidate.SkipIfUnchanged || candidate.Entities.Count > 0 || entities.Contains(key)) continue;
            var before = existing.GetValueOrDefault(key) ?? [];
            if (before.Count != candidate.Relations.Count) continue;
            var after = candidate.Relations.Select(r =>
            {
                var (description, properties) = store(r);
                return Signature(r.FromKey, r.ToKey, r.Kind, (int)r.Certainty, r.Line, description, properties, r.TargetProjectId);
            }).ToList();
            before.Sort(StringComparer.Ordinal);
            after.Sort(StringComparer.Ordinal);
            if (before.SequenceEqual(after, StringComparer.Ordinal)) unchanged.Add(key);
        }
        return unchanged;

        static string Signature(string from, string to, string kind, int certainty, int line, string? description, string? properties, string? targetProjectId) =>
            string.Join('\u001f', from, to, kind, certainty.ToString(System.Globalization.CultureInfo.InvariantCulture),
                line.ToString(System.Globalization.CultureInfo.InvariantCulture), description is null ? "\u0000" : "=" + description,
                properties is null ? "\u0000" : "=" + properties, targetProjectId is null ? "\u0000" : "=" + targetProjectId);
    }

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
        public string? ChangeToken { get; set; }
        public long? TokenCount { get; set; }

        public DocumentRecord ToRecord() => new()
        {
            Id = Id, ProjectId = ProjectId, SourceId = Guid.TryParse(SourceId, out var g) ? g : Guid.Empty, SourceName = SourceName,
            Path = Path, DocumentKey = DocumentKey, Title = Title, Kind = Kind, Numbering = Numbering, Language = Language,
            ContentHash = ContentHash, SizeBytes = SizeBytes, LineCount = (int)LineCount, GitBranch = GitBranch, GitCommit = GitCommit,
            Uncommitted = Uncommitted, Scope = Enum.TryParse<KnowledgeScope>(Scope, true, out var s) ? s : KnowledgeScope.Local,
            ModifiedAt = ModifiedAt is { } m ? FromUnixMs(m) : null, IndexedAt = FromUnixMs(IndexedAt), AnalysisStatus = AnalysisStatus, Content = Content,
            ChangeToken = ChangeToken, TokenCount = TokenCount,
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
        public string? TargetProjectId { get; set; }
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
            ToKey = ToKey, ResolvedKey = ResolvedKey, ResolvedProjectId = ResolvedProjectId, TargetProjectId = TargetProjectId, Resolution = Resolution, Kind = Kind,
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

    /// <summary>
    /// Builds full-text query terms: words of the query plus split identifiers ("CustomerId" → customer, id), without Arabic marks
    /// and tatweel like the indexed text (<see cref="Core.Text.KeywordText"/>).
    /// </summary>
    public static IReadOnlyList<string> QueryTerms(string query)
    {
        var terms = new List<string>();
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(Core.Text.KeywordText.Normalize(query), @"[\p{L}\p{N}_]+"))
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

/// <summary>Column lists and reader mapping for moving a project's knowledge between databases (both providers share the schema).</summary>
public static class KnowledgeTransferRows
{
    public const string DocumentColumns = "id, project_id, source_id, source_name, path, document_key, title, kind, numbering, language, content, content_hash, " +
        "size_bytes, line_count, modified_at, change_token, git_branch, git_commit, uncommitted, scope, analyzer_fingerprint, analysis_status, indexed_at, token_count";
    public const string ChunkColumns = "id, document_id, project_id, ordinal, start_line, end_line, heading_path, text, search_text, text_hash, token_estimate";
    public const string SectionColumns = "id, document_id, project_id, source_id, numbering, title, level, start_line, end_line";
    public const string EntityColumns = "id, document_id, project_id, key, kind, name, qualified_name, container_key, start_line, end_line, certainty, " +
        "signature, description, properties, origin";
    public const string RelationColumns = "id, document_id, project_id, from_key, to_key, kind, certainty, line, description, properties, origin, " +
        "resolved_key, resolved_project_id, resolution, target_project_id";

    public static DocumentRow ReadDocument(System.Data.Common.DbDataReader r) => new(
        I64(r, 0), Str(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), Str(r, 5), Str(r, 6), Str(r, 7), NStr(r, 8), NStr(r, 9), Str(r, 10), Str(r, 11),
        I64(r, 12), I32(r, 13), NI64(r, 14), NStr(r, 15), NStr(r, 16), NStr(r, 17), Bool(r, 18), Str(r, 19), Str(r, 20), Str(r, 21), I64(r, 22)) { TokenCount = NI64(r, 23) };

    public static ChunkRow ReadChunk(System.Data.Common.DbDataReader r) => new(
        I64(r, 0), I64(r, 1), Str(r, 2), I32(r, 3), I32(r, 4), I32(r, 5), NStr(r, 6), Str(r, 7), Str(r, 8), Str(r, 9), I32(r, 10));

    public static SectionRow ReadSection(System.Data.Common.DbDataReader r) => new(
        I64(r, 0), I64(r, 1), Str(r, 2), Str(r, 3), NStr(r, 4), Str(r, 5), I32(r, 6), I32(r, 7), I32(r, 8));

    public static EntityRow ReadEntity(System.Data.Common.DbDataReader r) => new(
        I64(r, 0), I64(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), Str(r, 5), NStr(r, 6), NStr(r, 7), I32(r, 8), I32(r, 9), I32(r, 10), NStr(r, 11),
        NStr(r, 12), NStr(r, 13), Str(r, 14));

    public static RelationRow ReadRelation(System.Data.Common.DbDataReader r) => new(
        I64(r, 0), I64(r, 1), Str(r, 2), Str(r, 3), Str(r, 4), Str(r, 5), I32(r, 6), I32(r, 7), NStr(r, 8), NStr(r, 9), Str(r, 10), NStr(r, 11),
        NStr(r, 12), Str(r, 13)) { TargetProjectId = NStr(r, 14) };

    /// <summary>Meta keys that belong to a project: the linker fingerprint and the corpus-analyzer state of its source folders.</summary>
    public static bool IsProjectMetaKey(string key, string projectId, IReadOnlyCollection<Guid> sourceIds)
    {
        if (string.Equals(key, "linker:mentions:" + projectId, StringComparison.Ordinal)) return true;
        if (!key.StartsWith("corpus-state:", StringComparison.Ordinal)) return false;
        var last = key.LastIndexOf(':');
        return last > 0 && Guid.TryParseExact(key[(last + 1)..], "N", out var folder) && sourceIds.Contains(folder);
    }

    /// <summary>SHA-256 over the ordered "source/path:hash" lines of a project's documents.</summary>
    public static string Fingerprint(IEnumerable<(string Source, string Path, string Hash)> documents)
    {
        using var sha = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach (var (source, path, hash) in documents.OrderBy(d => d.Source, StringComparer.Ordinal).ThenBy(d => d.Path, StringComparer.Ordinal))
            sha.AppendData(System.Text.Encoding.UTF8.GetBytes(source + "/" + path + ":" + hash + "\n"));
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    private static string Str(System.Data.Common.DbDataReader r, int i) => Convert.ToString(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture) ?? "";
    private static string? NStr(System.Data.Common.DbDataReader r, int i) => r.IsDBNull(i) ? null : Str(r, i);
    private static long I64(System.Data.Common.DbDataReader r, int i) => Convert.ToInt64(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture);
    private static long? NI64(System.Data.Common.DbDataReader r, int i) => r.IsDBNull(i) ? null : I64(r, i);
    private static int I32(System.Data.Common.DbDataReader r, int i) => Convert.ToInt32(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture);
    private static bool Bool(System.Data.Common.DbDataReader r, int i) => r.GetValue(i) switch
    {
        bool b => b,
        var v => Convert.ToInt64(v, System.Globalization.CultureInfo.InvariantCulture) != 0,
    };
}
