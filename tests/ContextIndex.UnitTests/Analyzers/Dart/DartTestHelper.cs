// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Dart;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.Dart;

internal static class DartTestHelper
{
    public static AnalysisContext Context(string path, Certainty certainty = Certainty.Verified, int? chunkTarget = null, int? chunkMax = null)
    {
        var context = new AnalysisContext
        {
            ProjectId = "test",
            SourceName = "app",
            SourceKind = SourceKind.Code,
            DocumentKey = EntityKey.Document("app", path),
            FactCertainty = certainty,
        };
        if (chunkTarget is not null || chunkMax is not null)
        {
            context = new AnalysisContext
            {
                ProjectId = context.ProjectId,
                SourceName = context.SourceName,
                SourceKind = context.SourceKind,
                DocumentKey = context.DocumentKey,
                FactCertainty = certainty,
                ChunkTargetCharacters = chunkTarget ?? context.ChunkTargetCharacters,
                ChunkMaxCharacters = chunkMax ?? context.ChunkMaxCharacters,
            };
        }
        return context;
    }

    public static Task<DocumentAnalysis> AnalyzeAsync(string content, string path = "lib/src/sample.dart",
        Certainty certainty = Certainty.Verified, int? chunkTarget = null, int? chunkMax = null) =>
        new DartAnalyzer().AnalyzeAsync(Context(path, certainty, chunkTarget, chunkMax),
            new SourceFile(path, ".dart", content, SourceKind.Code), TestContext.Current.CancellationToken);

    public static ExtractedEntity Entity(this DocumentAnalysis analysis, string key)
    {
        var matches = analysis.Entities.Where(e => e.Key == key).ToList();
        Assert.True(matches.Count == 1,
            $"Expected exactly one entity '{key}' but found {matches.Count}. Keys:\n" + string.Join("\n", analysis.Entities.Select(e => e.Key)));
        return matches[0];
    }

    public static bool HasEntity(this DocumentAnalysis analysis, string key) => analysis.Entities.Any(e => e.Key == key);

    public static ExtractedRelation Relation(this DocumentAnalysis analysis, string from, string to, string kind)
    {
        var matches = analysis.Relations.Where(r => r.FromKey == from && r.ToKey == to && r.Kind == kind).ToList();
        Assert.True(matches.Count == 1,
            $"Expected exactly one {kind} relation {from} -> {to} but found {matches.Count}. Relations:\n"
            + string.Join("\n", analysis.Relations.Select(r => $"{r.FromKey} -[{r.Kind}/{r.Certainty}]-> {r.ToKey}")));
        return matches[0];
    }

    public static bool HasRelation(this DocumentAnalysis analysis, string from, string to, string kind) =>
        analysis.Relations.Any(r => r.FromKey == from && r.ToKey == to && r.Kind == kind);

    public static string? Prop(this ExtractedEntity entity, string name) =>
        entity.Properties is not null && entity.Properties.TryGetValue(name, out var value) ? value : null;

    public static string? Prop(this ExtractedRelation relation, string name) =>
        relation.Properties is not null && relation.Properties.TryGetValue(name, out var value) ? value : null;

    /// <summary>1-based line of the first occurrence of <paramref name="marker"/>.</summary>
    public static int LineOf(string source, string marker, int occurrence = 1)
    {
        var index = -1;
        for (var i = 0; i < occurrence; i++)
        {
            index = source.IndexOf(marker, index + 1, StringComparison.Ordinal);
            Assert.True(index >= 0, $"Marker '{marker}' not found.");
        }
        var line = 1;
        for (var i = 0; i < index; i++) if (source[i] == '\n') line++;
        return line;
    }
}
