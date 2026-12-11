// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;

namespace ContextIndex.Core.Plugins;

/// <summary>Lightweight description of a file used to decide whether an analyzer applies.</summary>
public sealed record SourceFileDescriptor(string RelativePath, string Extension, long SizeBytes, SourceKind SourceKind)
{
    public string FileName => System.IO.Path.GetFileName(RelativePath);
}

/// <summary>A file's content handed to analyzers. Analyzers must never write to the original source.</summary>
public sealed record SourceFile(string RelativePath, string Extension, string Content, SourceKind SourceKind)
{
    public SourceFileDescriptor Descriptor => new(RelativePath, Extension, Content.Length, SourceKind);
}

/// <summary>Context shared with analyzers for one document.</summary>
public sealed class AnalysisContext
{
    public required string ProjectId { get; init; }
    public required string SourceName { get; init; }
    public required SourceKind SourceKind { get; init; }
    /// <summary>The document entity key, e.g. <c>document:docs/orders.md</c>.</summary>
    public required string DocumentKey { get; init; }
    /// <summary>
    /// Certainty to use for facts parsed from this file. Real source artifacts (e.g. <c>.sql</c> in a code folder) are
    /// <see cref="Certainty.Verified"/>; DDL or diagrams embedded in documentation are <see cref="Certainty.Documented"/>.
    /// </summary>
    public Certainty FactCertainty { get; init; } = Certainty.Verified;
    /// <summary>Lets document analyzers delegate embedded fragments (e.g. fenced SQL or Mermaid) to other analyzers.</summary>
    public IFragmentAnalyzer? Fragments { get; init; }
    public IServiceProvider? Services { get; init; }
    /// <summary>Preferred chunk size in characters (see <see cref="Text.ChunkBuilder"/>).</summary>
    public int ChunkTargetCharacters { get; init; } = Text.ChunkBuilder.DefaultTargetCharacters;
    /// <summary>Maximum chunk size in characters.</summary>
    public int ChunkMaxCharacters { get; init; } = Text.ChunkBuilder.DefaultMaxCharacters;
    /// <summary>
    /// Plugin API 1.8: read-only access to the links of this project and to the keys of the projects it links to (never any other project).
    /// Never null; a context the host did not fill has no links.
    /// </summary>
    public ILinkedProjects LinkedProjects { get; init; } = NoLinkedProjects.Instance;

    public AnalysisContext WithCertainty(Certainty certainty) => new()
    {
        ProjectId = ProjectId, SourceName = SourceName, SourceKind = SourceKind, DocumentKey = DocumentKey,
        FactCertainty = certainty, Fragments = Fragments, Services = Services,
        ChunkTargetCharacters = ChunkTargetCharacters, ChunkMaxCharacters = ChunkMaxCharacters, LinkedProjects = LinkedProjects,
    };
}

/// <summary>
/// Per-file analyzer plugin (documentation parsers, language analyzers). Implementations must be thread-safe,
/// side-effect free and must not access the network. Failures are isolated by the indexing engine.
/// </summary>
public interface IContentAnalyzer
{
    /// <summary>Stable lowercase identifier, e.g. "markdown".</summary>
    string Id { get; }
    string DisplayName { get; }
    /// <summary>Changing the version forces re-analysis of unchanged files.</summary>
    string Version { get; }
    /// <summary>When several analyzers handle a file, the one with the highest priority supplies title, sections and chunks.</summary>
    int Priority { get; }
    bool CanAnalyze(SourceFileDescriptor file);
    Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken);
}

/// <summary>
/// Analyzer that needs to see a whole corpus (all matching files of a source folder) at once,
/// e.g. Roslyn semantic analysis. Re-run when any of its files change.
/// </summary>
public interface ICorpusAnalyzer
{
    string Id { get; }
    string DisplayName { get; }
    string Version { get; }
    bool CanAnalyze(SourceFileDescriptor file);
    /// <summary>Returns one analysis per relative path. Missing paths are treated as "no extra facts".</summary>
    Task<IReadOnlyDictionary<string, DocumentAnalysis>> AnalyzeAsync(CorpusContext context, IReadOnlyList<SourceFile> files, CancellationToken cancellationToken);
}

/// <summary>
/// Optional extension of <see cref="ICorpusAnalyzer"/>: after a change, re-analyzes only the files whose facts can change
/// instead of the whole corpus. The engine persists the returned <see cref="IncrementalCorpusResult.State"/> per source
/// folder and passes it back on the next run; without a (valid) state the analyzer must analyze everything.
/// </summary>
public interface IIncrementalCorpusAnalyzer : ICorpusAnalyzer
{
    Task<IncrementalCorpusResult> AnalyzeIncrementalAsync(CorpusContext context, IncrementalCorpusRequest request, CancellationToken cancellationToken);
}

public sealed class IncrementalCorpusRequest
{
    /// <summary>All current files of the corpus (the analyzer may need all of them, e.g. for a compilation).</summary>
    public required IReadOnlyList<SourceFile> Files { get; init; }
    /// <summary>
    /// Current paths of the files added, changed or renamed since the previous run, or null to request a full analysis
    /// (first run, full rebuild, unknown previous content).
    /// </summary>
    public IReadOnlyCollection<string>? ChangedPaths { get; init; }
    /// <summary>
    /// Previous content of every changed, renamed (under its previous path) and removed file; together with
    /// <see cref="ChangedPaths"/> this is the complete change set since the previous run.
    /// </summary>
    public IReadOnlyList<SourceFile> PreviousVersions { get; init; } = [];
    /// <summary>State returned by the previous successful run of this analyzer for this corpus.</summary>
    public string? PreviousState { get; init; }
}

public sealed class IncrementalCorpusResult
{
    /// <summary>Analyses to store, one per relative path. Files not contained keep their previously stored facts.</summary>
    public required IReadOnlyDictionary<string, DocumentAnalysis> Results { get; init; }
    /// <summary>True when every file was analyzed (the results replace the facts of all files).</summary>
    public bool IsFullAnalysis { get; init; }
    /// <summary>State to pass to the next run; null when the next run must analyze everything.</summary>
    public string? State { get; init; }
    /// <summary>Why the analysis was full, or how many files were selected (for logs).</summary>
    public string? Explanation { get; init; }
}

public sealed class CorpusContext
{
    public required string ProjectId { get; init; }
    public required string SourceName { get; init; }
    public required SourceKind SourceKind { get; init; }
    public required Func<string, string> DocumentKeyFor { get; init; }
    public Certainty FactCertainty { get; init; } = Certainty.Verified;
    public IServiceProvider? Services { get; init; }
    /// <summary>
    /// Plugin API 1.8: read-only access to the links of this project and to the keys of the projects it links to (never any other project).
    /// Never null; a context the host did not fill has no links.
    /// </summary>
    public ILinkedProjects LinkedProjects { get; init; } = NoLinkedProjects.Instance;
}

/// <summary>Analyzes embedded fragments (fenced code blocks, HTML script blocks) by language tag.</summary>
public interface IFragmentAnalyzer
{
    /// <param name="language">Fence language tag, e.g. "sql", "mermaid", "csharp".</param>
    /// <param name="content">Fragment text.</param>
    /// <param name="firstLine">1-based line in the host document where the fragment starts.</param>
    Task<DocumentAnalysis?> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, CancellationToken cancellationToken);
}

/// <summary>Diagram parser plugin (Mermaid, PlantUML, ...). Used for fenced blocks and HTML diagram containers.</summary>
public interface IDiagramParser
{
    string Id { get; }
    string DisplayName { get; }
    string Version { get; }
    /// <summary>True when this parser handles the fence/language tag (e.g. "mermaid").</summary>
    bool CanParse(string language);
    DocumentAnalysis Parse(AnalysisContext context, string diagramText, int firstLine);
}
