// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Text;

/// <summary>
/// Analyzer for plain text documentation (<c>.txt</c>, <c>.text</c>). Detects the title, heading-like lines
/// (numbered such as <c>1.2 Scope</c> or underlined with <c>===</c>/<c>---</c>) and produces section-aware chunks.
/// </summary>
/// <remarks>
/// A line is treated as a heading when it is short (&lt; 100 characters), does not end with sentence punctuation,
/// is preceded by a blank line (or starts the file), is followed by more text, and is either numbered
/// (<see cref="HeadingNumbering"/>; the title must not start with a lowercase letter and the next line must not be another
/// numbered/bulleted line, which indicates a list) or underlined. The level is the numbering depth; unnumbered headings
/// underlined with <c>===</c> are level 1 and those underlined with <c>---</c> level 2 (setext convention).
/// </remarks>
public sealed class PlainTextAnalyzer : IContentAnalyzer
{
    private const int MaxTitleLength = 120;
    private const int MaxHeadingLength = 100;

    public string Id => "text";
    public string DisplayName => "Plain text";
    public string Version => "1.0.0";
    public int Priority => 10;

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        ArgumentNullException.ThrowIfNull(file);
        // CMakeLists.txt is a build script (GenericCodeAnalyzer), not documentation.
        return DocumentLines.Extension(file.Extension, file.RelativePath) is "txt" or "text"
               && !string.Equals(file.FileName, "CMakeLists.txt", StringComparison.OrdinalIgnoreCase);
    }

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();
        var analysis = new DocumentAnalysis();
        try
        {
            Analyze(context, file, analysis);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Error, "Plain text analysis failed: " + ex.Message, null, Id));
            if (analysis.Title is null)
            {
                var (title, numbering) = DocumentLines.FileTitle(file.RelativePath);
                analysis.Title = title;
                analysis.Numbering = numbering;
            }
            var lines = TextUtilities.SplitLines(DocumentLines.WithoutBom(file.Content));
            analysis.Chunks ??= DocumentLines.ParagraphChunks(lines, DocumentLines.LastLine(lines), context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        }
        return Task.FromResult(analysis);
    }

    private static void Analyze(AnalysisContext context, SourceFile file, DocumentAnalysis analysis)
    {
        var text = DocumentLines.WithoutBom(file.Content);
        var lines = TextUtilities.SplitLines(text);
        var lastLine = DocumentLines.LastLine(lines);

        SetTitle(file, lines, analysis);
        if (string.IsNullOrWhiteSpace(text))
        {
            analysis.Chunks = [];
            return;
        }

        var outline = SectionOutline.Build(FindHeadings(lines, lastLine), lastLine, context.DocumentKey);
        outline.AddTo(analysis);
        analysis.Chunks = BuildChunks(context, lines, lastLine, outline);
        analysis.Language = LanguageHeuristics.Detect(lines);
    }

    private static void SetTitle(SourceFile file, string[] lines, DocumentAnalysis analysis)
    {
        var first = lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?.Trim();
        if (first is null)
        {
            var (fileTitle, fileNumbering) = DocumentLines.FileTitle(file.RelativePath);
            analysis.Title = fileTitle;
            analysis.Numbering = fileNumbering;
            return;
        }
        if (HeadingNumbering.TryParse(first, out var numbering, out var title))
        {
            analysis.Numbering = numbering;
            first = title;
        }
        analysis.Title = first.Length > MaxTitleLength ? first[..MaxTitleLength].TrimEnd() : first;
    }

    internal static List<HeadingInfo> FindHeadings(IReadOnlyList<string> lines, int lastLine)
    {
        var headings = new List<HeadingInfo>();
        for (var i = 0; i < lastLine; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.Length >= MaxHeadingLength) continue;
            if (i > 0 && !string.IsNullOrWhiteSpace(lines[i - 1])) continue;
            if (line[^1] is '.' or ',' or ';' || IsUnderline(line, out _) || IsBullet(line)) continue;

            var underlineChar = '\0';
            var underlined = i + 1 < lastLine && IsUnderline(lines[i + 1].Trim(), out underlineChar);
            var numbered = HeadingNumbering.TryParse(line, out var numbering, out var title);
            if (numbered && char.IsLower(title[0])) numbered = false;
            if (!numbered && !underlined) continue;

            var next = underlined ? i + 2 : i + 1;
            if (numbered && !underlined && next < lastLine && LooksLikeListItem(lines[next])) continue;
            if (!HasTextAfter(lines, next, lastLine)) continue;

            var level = numbered ? HeadingNumbering.Depth(numbering) : underlineChar == '=' ? 1 : 2;
            headings.Add(numbered ? new HeadingInfo(i + 1, level, numbering, title) : new HeadingInfo(i + 1, level, null, line));
        }
        return headings;

        static bool HasTextAfter(IReadOnlyList<string> lines, int from, int lastLine)
        {
            for (var j = from; j < lastLine; j++)
            {
                if (!string.IsNullOrWhiteSpace(lines[j])) return true;
            }
            return false;
        }
    }

    private static bool IsUnderline(string line, out char character)
    {
        character = line.Length > 0 ? line[0] : '\0';
        if (line.Length < 3 || character is not ('=' or '-')) return false;
        foreach (var c in line)
        {
            if (c != character) return false;
        }
        return true;
    }

    private static bool IsBullet(string line) => line.Length > 1 && line[0] is '-' or '*' or '•' or '+' && line[1] == ' ';

    private static bool LooksLikeListItem(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length > 0 && (IsBullet(trimmed) || HeadingNumbering.TryParse(trimmed, out _, out _));
    }

    private static List<ExtractedChunk> BuildChunks(AnalysisContext context, string[] lines, int lastLine, SectionOutline outline)
    {
        if (outline.Count == 0)
            return DocumentLines.ParagraphChunks(lines, lastLine, context.ChunkTargetCharacters, context.ChunkMaxCharacters);

        var segments = new List<ChunkSegment>();
        var firstHeading = outline.Headings[0].Line;
        if (firstHeading > 1)
            segments.AddRange(DocumentLines.ParagraphSegments(lines, 1, firstHeading - 1, null, false));
        for (var i = 0; i < outline.Count; i++)
        {
            var heading = outline.Headings[i];
            segments.AddRange(DocumentLines.ParagraphSegments(lines, heading.Line, outline.BodyEnd(i, lastLine), outline.Path(i), heading.Level <= 2));
        }
        return ChunkBuilder.Build(lines, segments, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
    }
}
