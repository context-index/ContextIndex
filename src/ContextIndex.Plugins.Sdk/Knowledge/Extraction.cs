// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Core.Knowledge;

/// <summary>An entity found in a document. <see cref="Key"/> is the stable, project-wide identity.</summary>
public sealed record ExtractedEntity
{
    public required string Key { get; init; }
    public required string Kind { get; init; }
    public required string Name { get; init; }
    public string? QualifiedName { get; init; }
    public int StartLine { get; init; } = 1;
    public int EndLine { get; init; } = 1;
    /// <summary>Certainty of this definition (an entity defined in real DDL is verified, one in documentation is documented).</summary>
    public Certainty Certainty { get; init; } = Certainty.Verified;
    /// <summary>Key of the containing entity (column → table, method → type).</summary>
    public string? ContainerKey { get; init; }
    public string? Signature { get; init; }
    public string? Description { get; init; }
    public IReadOnlyDictionary<string, string>? Properties { get; init; }
}

/// <summary>A directed relationship. <see cref="ToKey"/> may point to an entity that is defined elsewhere (or nowhere).</summary>
public sealed record ExtractedRelation
{
    public required string FromKey { get; init; }
    public required string ToKey { get; init; }
    /// <summary>
    /// Plugin API 1.7: optionally restrict <see cref="ToKey"/> to an exact key in this directly linked project.
    /// The host rejects a target that is not linked to the emitting project. Null keeps the default resolution rules.
    /// </summary>
    public string? TargetProjectId { get; init; }
    public required string Kind { get; init; }
    public Certainty Certainty { get; init; } = Certainty.Verified;
    public int Line { get; init; } = 1;
    public string? Description { get; init; }
    public IReadOnlyDictionary<string, string>? Properties { get; init; }
}

/// <summary>A heading/section, optionally with hierarchical numbering such as <c>1.2.3</c>.</summary>
public sealed record ExtractedSection(string? Numbering, string Title, int Level, int StartLine, int EndLine);

/// <summary>A retrievable text unit with exact line provenance.</summary>
public sealed record ExtractedChunk(int StartLine, int EndLine, string Text, string? HeadingPath);

public enum DiagnosticSeverity { Info = 0, Warning = 1, Error = 2 }

public sealed record AnalysisDiagnostic(DiagnosticSeverity Severity, string Message, int? Line = null, string? AnalyzerId = null)
{
    /// <summary>
    /// A limit of the analyzer that applied to the file (<c>analyzer</c>: structure recorded only in part): the engine records such diagnostics
    /// whatever their severity and lists the file on the run page and the project's quality tab. Null for other diagnostics.
    /// </summary>
    public string? Reason { get; init; }
}

/// <summary>Result of analyzing one document. Analyzers append to the lists; results of several analyzers are merged.</summary>
public sealed class DocumentAnalysis
{
    public string? Title { get; set; }
    public string? Numbering { get; set; }
    /// <summary>Detected natural language (ISO 639-1), if known.</summary>
    public string? Language { get; set; }
    public List<ExtractedSection> Sections { get; } = [];
    /// <summary>Analyzer-provided chunks; when null the default line/paragraph chunker is used.</summary>
    public List<ExtractedChunk>? Chunks { get; set; }
    public List<ExtractedEntity> Entities { get; } = [];
    public List<ExtractedRelation> Relations { get; } = [];
    public List<AnalysisDiagnostic> Diagnostics { get; } = [];
    public Dictionary<string, string> Metadata { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void Merge(DocumentAnalysis other)
    {
        Title ??= other.Title;
        Numbering ??= other.Numbering;
        Language ??= other.Language;
        if (Sections.Count == 0) Sections.AddRange(other.Sections);
        Chunks ??= other.Chunks;
        Entities.AddRange(other.Entities);
        Relations.AddRange(other.Relations);
        Diagnostics.AddRange(other.Diagnostics);
        foreach (var (k, v) in other.Metadata) Metadata.TryAdd(k, v);
    }

    /// <summary>Removes duplicate entities (same key; most certain/first wins) and duplicate relations.</summary>
    public void Deduplicate()
    {
        var entities = Entities
            .GroupBy(e => e.Key, StringComparer.Ordinal)
            .Select(g => g.OrderBy(e => e.Certainty).ThenBy(e => e.StartLine).First())
            .ToList();
        Entities.Clear();
        Entities.AddRange(entities);
        var relations = Relations
            .Where(r => r.TargetProjectId is not null || !string.Equals(r.FromKey, r.ToKey, StringComparison.Ordinal))
            .GroupBy(r => (r.FromKey, r.ToKey, r.Kind, r.TargetProjectId))
            .Select(g => g.OrderBy(r => r.Certainty).ThenBy(r => r.Line).First())
            .ToList();
        Relations.Clear();
        Relations.AddRange(relations);
    }
}
