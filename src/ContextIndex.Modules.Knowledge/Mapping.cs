// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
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
    /// <remarks>
    /// The primary location is the strongest definition, and among equally certain ones the implementation (<see cref="Search.SourceFileRoles"/>):
    /// a type declared in a reference-assembly source, generated, in a sample or a test and implemented elsewhere is located at its implementation.
    /// </remarks>
    public static List<EntitySummary> Summarize(IEnumerable<EntityRecord> records) => records
        .GroupBy(e => e.Key, StringComparer.Ordinal)
        .Select(g =>
        {
            var ordered = DefinitionOrder(g).ToList();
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

    /// <summary>Definitions of one entity, the primary first: certainty, file role (implementation first), project, path, line.</summary>
    public static IOrderedEnumerable<EntityRecord> DefinitionOrder(IEnumerable<EntityRecord> definitions) => definitions
        .OrderBy(e => e.Certainty).ThenBy(e => Search.SourceFileRoles.Classify(e.DocumentPath)).ThenBy(e => e.ProjectId, StringComparer.Ordinal)
        .ThenBy(e => e.DocumentPath, StringComparer.Ordinal).ThenBy(e => e.StartLine);

    public static EntityDefinition Definition(EntityRecord e) => new()
    {
        Location = Location(e), Signature = e.Signature, Description = e.Description, Properties = Properties(e.PropertiesJson), Origin = e.Origin,
    };
}
