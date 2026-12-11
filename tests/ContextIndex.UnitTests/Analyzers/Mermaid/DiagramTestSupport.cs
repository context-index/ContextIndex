// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.Mermaid;

/// <summary>Helpers shared by the Mermaid and HTML diagram analyzer tests.</summary>
internal static class DiagramTestSupport
{
    public const string DocumentKey = "document:docs/architecture.md";

    public static AnalysisContext Context(Certainty certainty = Certainty.Documented, IFragmentAnalyzer? fragments = null,
        string documentKey = DocumentKey, int chunkTarget = 1200, int chunkMax = 2400) => new()
    {
        ProjectId = "shop",
        SourceName = "docs",
        SourceKind = SourceKind.Documentation,
        DocumentKey = documentKey,
        FactCertainty = certainty,
        Fragments = fragments,
        ChunkTargetCharacters = chunkTarget,
        ChunkMaxCharacters = chunkMax,
    };

    public static string Node(string nodeId, string documentKey = DocumentKey) => EntityKey.DiagramNode(documentKey, nodeId);

    public static string Diagram(int line, string documentKey = DocumentKey) =>
        "diagram:" + documentKey["document:".Length..] + "#l" + line;

    public static ExtractedEntity Entity(DocumentAnalysis analysis, string key) => Assert.Single(analysis.Entities, e => e.Key == key);

    public static ExtractedRelation Relation(DocumentAnalysis analysis, string fromKey, string toKey) =>
        Assert.Single(analysis.Relations, r => r.FromKey == fromKey && r.ToKey == toKey);

    public static string? Prop(ExtractedEntity entity, string key) =>
        entity.Properties is not null && entity.Properties.TryGetValue(key, out var value) ? value : null;

    public static string? Prop(ExtractedRelation relation, string key) =>
        relation.Properties is not null && relation.Properties.TryGetValue(key, out var value) ? value : null;

    /// <summary>1-based line of the first occurrence of <paramref name="marker"/> in <paramref name="text"/>.</summary>
    public static int LineOf(string text, string marker)
    {
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        Assert.True(index >= 0, $"marker '{marker}' not found");
        return text[..index].Count(c => c == '\n') + 1;
    }

    public static string Lines(params string[] lines) => string.Join("\n", lines);

    public static void AssertNoWarnings(DocumentAnalysis analysis) =>
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
}

/// <summary>Fragment analyzer fake that records calls and optionally answers with a canned analysis.</summary>
internal sealed class RecordingFragmentAnalyzer(Func<string, int, DocumentAnalysis?>? respond = null) : IFragmentAnalyzer
{
    public List<(string Language, string Content, int FirstLine)> Calls { get; } = [];

    public Task<DocumentAnalysis?> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine,
        CancellationToken cancellationToken)
    {
        Calls.Add((language, content, firstLine));
        return Task.FromResult(respond?.Invoke(content, firstLine));
    }
}
