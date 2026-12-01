// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Mermaid;

/// <summary>Analyzer for standalone Mermaid files (<c>.mmd</c>, <c>.mermaid</c>).</summary>
public sealed class MermaidFileAnalyzer : IContentAnalyzer
{
    public const string AnalyzerId = "mermaid-file";

    public string Id => AnalyzerId;

    public string DisplayName => "Mermaid files";

    public string Version => "1.0.0";

    public int Priority => 100;

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var extension = string.IsNullOrEmpty(file.Extension) ? Path.GetExtension(file.RelativePath) : file.Extension;
        if (!extension.StartsWith('.')) extension = "." + extension;
        return extension.Equals(".mmd", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".mermaid", StringComparison.OrdinalIgnoreCase);
    }

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();

        var content = file.Content ?? "";
        var result = MermaidDiagramParser.ParseDiagram(context, content, 1);
        var title = result.Title ?? Path.GetFileNameWithoutExtension(file.RelativePath);
        var analysis = new DocumentAnalysis { Title = title };
        if (HeadingNumbering.TryParse(title, out var numbering, out _)) analysis.Numbering = numbering;
        analysis.Chunks = ChunkBuilder.ByParagraphs(TextUtilities.SplitLines(content), title,
            context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        analysis.Entities.AddRange(result.Analysis.Entities);
        analysis.Relations.AddRange(result.Analysis.Relations);
        analysis.Diagnostics.AddRange(result.Analysis.Diagnostics);
        analysis.Metadata["diagramType"] = result.Analysis.Entities.FirstOrDefault(e => e.Kind == EntityKinds.Diagram)
            ?.Properties?.GetValueOrDefault("diagramType") ?? "unknown";
        return Task.FromResult(analysis);
    }
}
