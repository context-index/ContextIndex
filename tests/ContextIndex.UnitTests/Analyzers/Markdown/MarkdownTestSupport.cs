// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Markdown;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.Markdown;

internal static class MarkdownTestSupport
{
    public const string SourceName = "docs";

    /// <summary>Joins lines with \n and appends a final line break, so line N of the array is line N+1 of the file.</summary>
    public static string Doc(params string[] lines) => string.Join("\n", lines) + "\n";

    public static string DocumentKey(string relativePath) => EntityKey.Document(SourceName, relativePath);

    public static AnalysisContext Context(string relativePath, IFragmentAnalyzer? fragments = null,
        Certainty certainty = Certainty.Documented, int targetCharacters = 1200, int maxCharacters = 2400) => new()
    {
        ProjectId = "webshop",
        SourceName = SourceName,
        SourceKind = SourceKind.Documentation,
        DocumentKey = DocumentKey(relativePath),
        FactCertainty = certainty,
        Fragments = fragments,
        ChunkTargetCharacters = targetCharacters,
        ChunkMaxCharacters = maxCharacters,
    };

    public static Task<DocumentAnalysis> AnalyzeMarkdownAsync(string relativePath, string content, IFragmentAnalyzer? fragments = null,
        Certainty certainty = Certainty.Documented, int targetCharacters = 1200, int maxCharacters = 2400) =>
        new MarkdownAnalyzer().AnalyzeAsync(
            Context(relativePath, fragments, certainty, targetCharacters, maxCharacters),
            new SourceFile(relativePath, System.IO.Path.GetExtension(relativePath), content, SourceKind.Documentation),
            TestContext.Current.CancellationToken);

    public static ExtractedEntity Entity(DocumentAnalysis analysis, string key) =>
        Assert.Single(analysis.Entities, e => e.Key == key);

    public static ExtractedRelation Relation(DocumentAnalysis analysis, string from, string to, string kind) =>
        Assert.Single(analysis.Relations, r => r.FromKey == from && r.ToKey == to && r.Kind == kind);

    public static string? Property(ExtractedEntity entity, string name) =>
        entity.Properties is not null && entity.Properties.TryGetValue(name, out var value) ? value : null;

    public static string? Property(ExtractedRelation relation, string name) =>
        relation.Properties is not null && relation.Properties.TryGetValue(name, out var value) ? value : null;
}

/// <summary>Fake fragment analyzer that records every delegated fragment.</summary>
internal sealed class RecordingFragmentAnalyzer : IFragmentAnalyzer
{
    public List<(string Language, string Content, int FirstLine)> Calls { get; } = [];

    public Func<string, string, int, DocumentAnalysis?>? Respond { get; init; }

    public Task<DocumentAnalysis?> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, CancellationToken cancellationToken)
    {
        Calls.Add((language, content, firstLine));
        return Task.FromResult(Respond?.Invoke(language, content, firstLine));
    }
}

/// <summary>Fake fragment analyzer that always fails.</summary>
internal sealed class ThrowingFragmentAnalyzer : IFragmentAnalyzer
{
    public Task<DocumentAnalysis?> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("boom");
}
