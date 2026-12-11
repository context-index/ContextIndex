// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Code;
using ContextIndex.Analyzers.Code.TreeSitter;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code.TreeSitter;

internal static class TreeSitterTestHelper
{
    /// <summary>Analysis with the Tree-sitter analyzer; fails when it fell back to the structural analyzer.</summary>
    public static DocumentAnalysis AnalyzeTree(string path, string content, int target = 1200)
    {
        var analysis = Raw(path, content, target);
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
        Assert.DoesNotContain(analysis.Diagnostics, d => d.AnalyzerId == TreeSitterCodeAnalyzer.AnalyzerId);
        return analysis;
    }

    public static DocumentAnalysis Raw(string path, string content, int target = 1200) =>
        new TreeSitterCodeAnalyzer().AnalyzeAsync(Context(path, target),
            new SourceFile(path, System.IO.Path.GetExtension(path), content, SourceKind.Code), TestContext.Current.CancellationToken).GetAwaiter().GetResult();

    /// <summary>The call graph of several files (path, content) of one source folder: the corpus analyzer's relations per file.</summary>
    public static IReadOnlyDictionary<string, DocumentAnalysis> CallGraph(params (string Path, string Content)[] files)
    {
        var context = new CorpusContext
        {
            ProjectId = "p", SourceName = "src", SourceKind = SourceKind.Code, DocumentKeyFor = path => EntityKey.Document("src", path),
        };
        return new TreeSitterCallGraphAnalyzer().AnalyzeAsync(context,
            files.Select(f => new SourceFile(f.Path, System.IO.Path.GetExtension(f.Path), f.Content, SourceKind.Code)).ToList(),
            TestContext.Current.CancellationToken).GetAwaiter().GetResult();
    }

    public static IReadOnlyList<string> Calls(this DocumentAnalysis analysis, string kind = RelationKinds.Calls) =>
        analysis.Relations.Where(r => r.Kind == kind).Select(r => $"{r.FromKey} -> {r.ToKey}").Order(StringComparer.Ordinal).ToList();

    /// <summary>"key kind start-end" of every entity, for comparing analyzers.</summary>
    public static IReadOnlyList<string> Shape(this DocumentAnalysis analysis) =>
        analysis.Entities.Select(e => $"{e.Key} {e.Kind} {e.StartLine}-{e.EndLine}").Order(StringComparer.Ordinal).ToList();
}
