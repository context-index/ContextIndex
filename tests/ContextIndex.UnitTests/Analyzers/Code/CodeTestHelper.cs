// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Code;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.Code;

internal static class CodeTestHelper
{
    public static string Lines(params string[] lines) => string.Join("\n", lines) + "\n";

    public static AnalysisContext Context(string path, int target = 1200, Certainty certainty = Certainty.Verified) => new()
    {
        ProjectId = "p",
        SourceName = "src",
        SourceKind = SourceKind.Code,
        DocumentKey = EntityKey.Document("src", path),
        FactCertainty = certainty,
        ChunkTargetCharacters = target,
        ChunkMaxCharacters = target * 2,
    };

    public static DocumentAnalysis Analyze(string path, string content, int target = 1200)
    {
        var analysis = new GenericCodeAnalyzer().AnalyzeAsync(Context(path, target),
            new SourceFile(path, System.IO.Path.GetExtension(path), content, SourceKind.Code), TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
        return analysis;
    }

    /// <summary>Analysis without assertions on the diagnostics.</summary>
    public static DocumentAnalysis Raw(AnalysisContext context, string path, string content) =>
        new GenericCodeAnalyzer().AnalyzeAsync(context, new SourceFile(path, System.IO.Path.GetExtension(path), content, context.SourceKind),
            TestContext.Current.CancellationToken).GetAwaiter().GetResult();

    public static DocumentAnalysis AnalyzeConfig(string path, string content, int target = 1200) =>
        new ConfigFileAnalyzer().AnalyzeAsync(Context(path, target),
            new SourceFile(path, System.IO.Path.GetExtension(path), content, SourceKind.Code), TestContext.Current.CancellationToken).GetAwaiter().GetResult();

    public static ExtractedEntity Entity(this DocumentAnalysis analysis, string key)
    {
        var entity = analysis.Entities.FirstOrDefault(e => e.Key == key);
        Assert.True(entity is not null, $"Entity '{key}' not found. Entities: {string.Join(", ", analysis.Entities.Select(e => e.Key))}");
        return entity!;
    }

    /// <summary>Asserts an entity with kind and 1-based line range.</summary>
    public static ExtractedEntity HasEntity(this DocumentAnalysis analysis, string key, string kind, int start, int end)
    {
        var entity = analysis.Entity(key);
        Assert.Equal(kind, entity.Kind);
        Assert.True(start == entity.StartLine && end == entity.EndLine, $"{key}: expected lines {start}-{end}, got {entity.StartLine}-{entity.EndLine}");
        return entity;
    }

    public static void HasRelation(this DocumentAnalysis analysis, string from, string to, string kind)
    {
        Assert.True(analysis.Relations.Any(r => r.FromKey == from && r.ToKey == to && r.Kind == kind),
            $"Relation {from} -[{kind}]-> {to} not found. Relations: {string.Join("; ", analysis.Relations.Select(r => $"{r.FromKey} -[{r.Kind}]-> {r.ToKey}"))}");
    }

    public static IReadOnlyList<string> Imports(this DocumentAnalysis analysis) =>
        analysis.Relations.Where(r => r.Kind == RelationKinds.Imports).Select(r => r.ToKey).ToList();

    /// <summary>Chunks cover the file without gaps or overlaps in order (blank lines between chunks excepted).</summary>
    public static void ChunksAreOrderedAndDisjoint(this DocumentAnalysis analysis)
    {
        Assert.NotNull(analysis.Chunks);
        var previousEnd = 0;
        foreach (var chunk in analysis.Chunks!)
        {
            Assert.True(chunk.StartLine > previousEnd, $"Chunk {chunk.StartLine}-{chunk.EndLine} overlaps the previous one ending at {previousEnd}");
            Assert.True(chunk.EndLine >= chunk.StartLine);
            previousEnd = chunk.EndLine;
        }
    }
}
