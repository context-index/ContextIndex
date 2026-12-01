// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using Microsoft.CodeAnalysis;
using DiagnosticSeverity = ContextIndex.Core.Knowledge.DiagnosticSeverity;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>
/// Syntax-only structure analyzer for C# files: title, type/member sections and declaration-aligned chunks.
/// It never emits entities or relations; those come from <see cref="CSharpCorpusAnalyzer"/>.
/// </summary>
/// <remarks>
/// Line conventions (1-based): sections span the declaration itself (first attribute or modifier through the closing
/// brace/semicolon, doc comments excluded); chunks start at the first doc comment/comment line preceding a declaration so
/// that documentation travels with the code. Types are level 1 (nested types one level deeper), members one level below
/// their type.
/// </remarks>
public sealed class CSharpFileAnalyzer : IContentAnalyzer
{
    public const string AnalyzerId = "csharp-syntax";

    public string Id => AnalyzerId;
    public string DisplayName => "C# syntax structure";
    public string Version => "1.0.0";
    public int Priority => 100;

    public bool CanAnalyze(SourceFileDescriptor file) => IsCSharp(file.Extension);

    internal static bool IsCSharp(string? extension) =>
        string.Equals(extension?.TrimStart('.'), "cs", StringComparison.OrdinalIgnoreCase);

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var analysis = new DocumentAnalysis();
        var lines = TextUtilities.SplitLines(file.Content);
        try
        {
            Analyze(context, file, lines, analysis, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                "C# structure analysis failed: " + ex.Message, null, AnalyzerId));
            analysis.Title ??= System.IO.Path.GetFileName(file.RelativePath);
            analysis.Chunks = ChunkBuilder.ByParagraphs(lines, null, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        }
        return Task.FromResult(analysis);
    }

    private static void Analyze(AnalysisContext context, SourceFile file, string[] lines, DocumentAnalysis analysis, CancellationToken cancellationToken)
    {
        var tree = CSharpSyntaxTree.ParseText(file.Content, CSharpCorpusAnalyzer.ParseOptions, file.RelativePath, cancellationToken: cancellationToken);
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        var index = new LineIndex(file.Content);

        var walker = new StructureWalker(index);
        foreach (var member in root.Members) walker.Visit(member, 1);

        analysis.Title = ChooseTitle(file.RelativePath, root);
        analysis.Sections.AddRange(walker.Sections.OrderBy(s => s.StartLine).ThenBy(s => s.Level));

        var ns = root.Members.OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault() is { } nsDecl
            ? CSharpNames.Flatten(nsDecl.Name).Replace(" ", "", StringComparison.Ordinal) : null;
        var boundaries = new List<ChunkSegment>();
        if (!walker.Boundaries.Any(b => b.StartLine == 1)) boundaries.Add(new ChunkSegment(1, 1, ns));
        boundaries.AddRange(walker.Boundaries);
        analysis.Chunks = ChunkBuilder.Build(lines, ToSegments(boundaries, lines.Length), context.ChunkTargetCharacters, context.ChunkMaxCharacters);

        var errors = tree.GetDiagnostics(cancellationToken).Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).ToList();
        if (errors.Count > 0)
        {
            var first = errors.OrderBy(e => e.Location.SourceSpan.Start).First();
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info,
                $"C# syntax errors: {errors.Count} (first: {first.GetMessage(System.Globalization.CultureInfo.InvariantCulture)})",
                index.LineOf(first.Location.SourceSpan.Start), AnalyzerId));
        }
    }

    /// <summary>Converts boundary start lines into contiguous segments that cover the whole file.</summary>
    private static List<ChunkSegment> ToSegments(List<ChunkSegment> boundaries, int lineCount)
    {
        var ordered = boundaries
            .Select((b, i) => (b, i))
            .OrderBy(x => x.b.StartLine).ThenBy(x => x.i)
            .GroupBy(x => x.b.StartLine)
            .Select(g => g.First().b)
            .ToList();
        var segments = new List<ChunkSegment>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var start = ordered[i].StartLine;
            var end = i + 1 < ordered.Count ? ordered[i + 1].StartLine - 1 : lineCount;
            if (end < start) continue;
            segments.Add(ordered[i] with { EndLine = end });
        }
        return segments;
    }

    internal static string ChooseTitle(string relativePath, CompilationUnitSyntax root)
    {
        var fileName = System.IO.Path.GetFileName(relativePath);
        var stem = System.IO.Path.GetFileNameWithoutExtension(relativePath);
        var cut = stem.IndexOfAny(['.', '`', '{', '(']);
        if (cut > 0) stem = stem[..cut];
        var types = root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
            .OfType<BaseTypeDeclarationSyntax>().ToList();
        if (types.Count == 0) return fileName;
        var match = types.FirstOrDefault(t => string.Equals(t.Identifier.ValueText, stem, StringComparison.OrdinalIgnoreCase));
        if (match is not null) return match.Identifier.ValueText;
        var topLevel = types.FirstOrDefault(t => t.Parent is not BaseTypeDeclarationSyntax) ?? types[0];
        return topLevel.Identifier.ValueText;
    }

    private sealed class StructureWalker(LineIndex index)
    {
        public List<ExtractedSection> Sections { get; } = [];
        public List<ChunkSegment> Boundaries { get; } = [];

        public void Visit(MemberDeclarationSyntax member, int level)
        {
            switch (member)
            {
                case BaseNamespaceDeclarationSyntax ns:
                    foreach (var child in ns.Members) Visit(child, level);
                    break;
                case BaseTypeDeclarationSyntax type:
                    VisitType(type, level);
                    break;
                case DelegateDeclarationSyntax del:
                {
                    var path = CSharpNames.TypeFullName(del);
                    Sections.Add(new ExtractedSection(null, del.Identifier.ValueText, level, StartLine(del), EndLine(del)));
                    Boundaries.Add(new ChunkSegment(LeadingLine(del), 0, path, StartsNewChunk: level == 1));
                    break;
                }
            }
        }

        private void VisitType(BaseTypeDeclarationSyntax type, int level)
        {
            var path = CSharpNames.TypeFullName(type);
            Sections.Add(new ExtractedSection(null, CSharpNames.TypeDisplay(type), level, StartLine(type), EndLine(type)));
            Boundaries.Add(new ChunkSegment(LeadingLine(type), 0, path, StartsNewChunk: true));
            if (type is not TypeDeclarationSyntax typeDecl) return; // enums stay one unit

            foreach (var member in typeDecl.Members)
            {
                if (member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
                {
                    Visit(member, level + 1);
                    continue;
                }
                var display = CSharpNames.MemberDisplay(member);
                Sections.Add(new ExtractedSection(null, display, level + 1, StartLine(member), EndLine(member)));
                Boundaries.Add(new ChunkSegment(LeadingLine(member), 0, path + " > " + display));
            }

            if (!typeDecl.CloseBraceToken.IsMissing && typeDecl.CloseBraceToken.Span.Length > 0)
            {
                var closeLine = index.LineOf(typeDecl.CloseBraceToken.SpanStart);
                var lastMember = typeDecl.Members.LastOrDefault();
                if (lastMember is null || closeLine > EndLine(lastMember))
                    Boundaries.Add(new ChunkSegment(closeLine, 0, path));
            }
        }

        private int StartLine(SyntaxNode node) => index.LineOf(node.SpanStart);

        private int EndLine(SyntaxNode node) => index.LineOf(Math.Max(node.SpanStart, node.Span.End - 1));

        /// <summary>First line of the declaration including preceding comments/doc comments (blank lines excluded).</summary>
        private int LeadingLine(SyntaxNode node)
        {
            foreach (var trivia in node.GetLeadingTrivia())
            {
                if (trivia.IsKind(SyntaxKind.WhitespaceTrivia) || trivia.IsKind(SyntaxKind.EndOfLineTrivia)) continue;
                return index.LineOf(trivia.SpanStart);
            }
            return index.LineOf(node.SpanStart);
        }
    }
}
