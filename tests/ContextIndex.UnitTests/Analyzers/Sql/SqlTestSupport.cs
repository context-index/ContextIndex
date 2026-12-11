// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Sql;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.Sql;

internal static class SqlTestSupport
{
    public static AnalysisContext Context(Certainty certainty = Certainty.Verified, int targetCharacters = 1200, int maxCharacters = 2400) => new()
    {
        ProjectId = "demo",
        SourceName = "db",
        SourceKind = SourceKind.Code,
        DocumentKey = "document:db/schema.sql",
        FactCertainty = certainty,
        ChunkTargetCharacters = targetCharacters,
        ChunkMaxCharacters = maxCharacters,
    };

    public static Task<DocumentAnalysis> AnalyzeFileAsync(string content, string path = "db/schema.sql", AnalysisContext? context = null) =>
        new SqlAnalyzer().AnalyzeAsync(context ?? Context(), new SourceFile(path, Path.GetExtension(path), content, SourceKind.Code),
            TestContext.Current.CancellationToken);

    public static ExtractedEntity Entity(this DocumentAnalysis analysis, string key) =>
        Assert.Single(analysis.Entities, e => e.Key == key);

    public static ExtractedRelation Relation(this DocumentAnalysis analysis, string from, string to, string kind) =>
        Assert.Single(analysis.Relations, r => r.FromKey == from && r.ToKey == to && r.Kind == kind);

    public static void NoRelation(this DocumentAnalysis analysis, string from, string to, string? kind = null) =>
        Assert.DoesNotContain(analysis.Relations, r => r.FromKey == from && r.ToKey == to && (kind is null || r.Kind == kind));

    public static string? Prop(this ExtractedEntity entity, string key) => entity.Properties?.GetValueOrDefault(key);

    public static string? Prop(this ExtractedRelation relation, string key) => relation.Properties?.GetValueOrDefault(key);

    public static IReadOnlyList<ExtractedRelation> RelationsFrom(this DocumentAnalysis analysis, string from, string kind) =>
        analysis.Relations.Where(r => r.FromKey == from && r.Kind == kind).OrderBy(r => r.Line).ToList();

    /// <summary>Asserts that the pipeline-owned facts (document entity, contains relations) are never emitted.</summary>
    public static void AssertNoPipelineFacts(this DocumentAnalysis analysis)
    {
        Assert.DoesNotContain(analysis.Entities, e => e.Kind == EntityKinds.Document);
        Assert.DoesNotContain(analysis.Relations, r => r.Kind == RelationKinds.Contains);
    }
}
