// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Engine;
using ContextIndex.Engine.Analysis;
using ContextIndex.Engine.Analyzers.Documents;
using ContextIndex.Engine.Sources;

namespace ContextIndex.Analyzers.Attachments;

/// <summary>
/// Shared part of the Word, PowerPoint and Excel analyzers of the product: by default the readers of ContextIndex Engine
/// (<c>ContextIndex.Engine.Analyzers.Documents</c>, docs/design/ENGINE-ADOPTION.md, slice 2), which stream the XML with limits for nesting, names,
/// text and what is really unpacked. The analyzers turn the engine's text, headings and pages into the same parts, anchors, sections and chunks as
/// before. While <see cref="OfficeReaderSelection.UseEngineReader"/> is off (settings, "Attachments") the previous reader (Open XML SDK) reads
/// indexed files instead, for one release; inputs of lower trust (chat uploads) always use the engine's reader. The analyzer version follows the
/// reader, so a change reads every indexed Office file again once.
/// </summary>
/// <param name="previous">The previous reader of the format; its id and name stay.</param>
/// <param name="what">The program's name in messages, for example "Word".</param>
/// <param name="selection">The reader of the host; null: always the engine's reader (tests).</param>
public abstract class EngineOfficeAnalyzer(AttachmentAnalyzerBase previous, string what, OfficeReaderSelection? selection) : AttachmentAnalyzerBase
{
    /// <summary>The engine's limits: a file with more text or cells is refused, never read in part (the product's limits are lower or equal).</summary>
    private const int MinTextCharacters = 8_000_000;
    private const int MinCells = 2_000_000;

    public override string Id => previous.Id;
    public override string DisplayName => previous.DisplayName;
    /// <summary>2.0.0: the engine's reader. The previous reader keeps its own version, so a switch reads the indexed files again.</summary>
    public override string Version => UsePrevious ? previous.Version : "2.0.0";

    private bool UsePrevious => selection?.EngineReaderNow == false;

    protected override async Task<BinaryDocumentAnalysis> AnalyzeAttachmentAsync(AnalysisContext context, BinarySourceFile file, AttachmentFormat format,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        if (UsePrevious) return await previous.AnalyzeBinaryAsync(context, file, limits, cancellationToken);
        AnalyzedDocument document;
        await using (var stream = await file.OpenAsync(cancellationToken))
        {
            // The product's own container checks first: its messages, and the compression ratio (BinaryAnalysisLimits.MaxCompressionRatio).
            if (OfficeContainer.Check(stream, what, limits) is { } refused) return refused;
            try
            {
                await using var content = SourceContent.FromStream(stream);
                document = await Reader(format.Id, limits).AnalyzeAsync(format.Id, content, cancellationToken);
            }
            catch (SourceReadException unreadable)
            {
                // The engine's English text: its arguments are the format and limits, never content or names.
                return BinaryDocumentAnalysis.Skip(
                    unreadable.EngineMessage.Code == EngineMessageCodes.DocumentEncrypted ? BinarySkipReasons.Encrypted : BinarySkipReasons.Unreadable,
                    unreadable.EngineMessage.EnglishText);
            }
        }
        return Build(context, file, format, document, limits, cancellationToken);
    }

    /// <summary>The product's result from the engine's text.</summary>
    private protected abstract BinaryDocumentAnalysis Build(AnalysisContext context, BinarySourceFile file, AttachmentFormat format, AnalyzedDocument document,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken);

    private static IDocumentAnalyzer Reader(string kind, BinaryAnalysisLimits limits) => DocumentAnalyzers.Create(new DocumentAnalyzerOptions
    {
        MaxOfficeBytes = Math.Max(1, limits.MaxBytes),
        MaxTextCharacters = Math.Max(limits.MaxTextCharacters, MinTextCharacters),
        MaxUnpackedBytes = Math.Max(1, limits.MaxUncompressedBytes),
        MaxArchiveEntries = Math.Max(1, limits.MaxArchiveEntries),
        MaxCells = Math.Max(limits.MaxCells, MinCells),
    }).First(analyzer => analyzer.Formats.Any(f => f.Kind == kind));

    /// <summary>The blocks of the lines from <paramref name="start"/> to before <paramref name="end"/> (0-based), which blank lines separate.</summary>
    private protected static IEnumerable<string> Blocks(string[] lines, int start, int end)
    {
        for (var i = start; i < end; i++)
        {
            if (lines[i].Length == 0) continue;
            var first = i;
            while (i < end && lines[i].Length > 0) i++;
            yield return string.Join('\n', lines[first..i]);
        }
    }
}

/// <summary>
/// Word files (.docx) with the engine's reader: headings become sections and the chunks carry the heading path; a table is one paragraph with a line
/// per row. The text of footnotes (after the paragraph that refers to them), of content controls and of nested tables is indexed too.
/// </summary>
public sealed class EngineWordAnalyzer(OfficeReaderSelection? selection = null) : EngineOfficeAnalyzer(new WordAttachmentAnalyzer(), "Word", selection)
{
    protected override IReadOnlyCollection<string> Formats { get; } = ["docx"];

    private protected override BinaryDocumentAnalysis Build(AnalysisContext context, BinarySourceFile file, AttachmentFormat format, AnalyzedDocument document,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        var lines = document.Text.Split('\n');
        var headings = document.Headings;
        var builder = new AttachmentTextBuilder(limits.MaxTextCharacters);
        var trail = new List<(int Level, string Title)>();
        // -1: the text before the first heading.
        for (var i = -1; i < headings.Count && !builder.Full; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (i >= 0)
            {
                var heading = headings[i];
                trail.RemoveAll(t => t.Level >= heading.Level);
                trail.Add((heading.Level, heading.Title));
                builder.BeginPart(null, heading.Title, string.Join(" > ", trail.Select(t => t.Title)), heading.Level);
            }
            var end = i + 1 < headings.Count ? headings[i + 1].Line - 1 : lines.Length;
            foreach (var paragraph in Blocks(lines, i < 0 ? 0 : headings[i].Line, end)) builder.AddParagraph(paragraph);
        }
        var diagnostics = new List<AnalysisDiagnostic>();
        if (builder.Full)
            diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                $"The Word file's text is longer than {limits.MaxTextCharacters.ToString("N0", CultureInfo.InvariantCulture)} characters: only its first part was indexed.", null, Id)
            { Reason = FileLimitReasons.Analyzer });
        return Result(context, file, format, builder, document.Title, diagnostics);
    }
}

/// <summary>
/// PowerPoint files (.pptx) with the engine's reader: every slide with text is a part with the anchor <c>slide=N</c> and its title, then its text,
/// its tables (a line per row) and its speaker notes.
/// </summary>
public sealed class EnginePowerPointAnalyzer(OfficeReaderSelection? selection = null)
    : EngineOfficeAnalyzer(new PowerPointAttachmentAnalyzer(), "PowerPoint", selection)
{
    protected override IReadOnlyCollection<string> Formats { get; } = ["pptx"];

    private protected override BinaryDocumentAnalysis Build(AnalysisContext context, BinarySourceFile file, AttachmentFormat format, AnalyzedDocument document,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        var lines = document.Text.Split('\n');
        var slides = document.Pages;
        // The only headings are the slide titles, each on the first line of its slide.
        var titles = document.Headings.ToDictionary(h => h.Line, h => h.Title);
        var readable = Math.Min(slides.Count, limits.MaxParts);
        var builder = new AttachmentTextBuilder(limits.MaxTextCharacters);
        var diagnostics = new List<AnalysisDiagnostic>();
        var indexed = 0;
        for (var i = 0; i < readable && !builder.Full; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var title = titles.GetValueOrDefault(slides[i].Line);
            var anchor = new AttachmentAnchor(AttachmentAnchor.Slide, slides[i].Number, title is null ? null : Shorten(title, 120));
            builder.BeginPart(anchor, anchor.ToHeadingPath(), anchor.ToHeadingPath());
            var end = i + 1 < slides.Count ? slides[i + 1].Line - 1 : lines.Length;
            foreach (var line in lines[(title is null ? slides[i].Line - 1 : slides[i].Line)..end]) builder.AddParagraph(line);
            if (!builder.Full) indexed = i + 1;
        }
        if (builder.Full) diagnostics.Add(TextLimit("slides", indexed, slides.Count, limits.MaxTextCharacters));
        else if (slides.Count > readable) diagnostics.Add(PartLimit("slides", readable, slides.Count));
        // The engine reports only the slides that have text: "slides" is the number of the last one.
        return Result(context, file, format, builder, document.Title, diagnostics,
            ("slides", (slides.Count == 0 ? 0 : slides[^1].Number).ToString(CultureInfo.InvariantCulture)));
    }
}

/// <summary>
/// Excel files (.xlsx) with the engine's reader: every worksheet (hidden ones too) is a part with the anchor <c>sheet=N</c> and its name; its rows
/// are lines of cell values separated by <c> | </c>.
/// </summary>
public sealed class EngineExcelAnalyzer(OfficeReaderSelection? selection = null) : EngineOfficeAnalyzer(new ExcelAttachmentAnalyzer(), "Excel", selection)
{
    private const string CellSeparator = " | ";

    protected override IReadOnlyCollection<string> Formats { get; } = ["xlsx"];

    private protected override BinaryDocumentAnalysis Build(AnalysisContext context, BinarySourceFile file, AttachmentFormat format, AnalyzedDocument document,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        var lines = document.Text.Split('\n');
        // The only headings are the names of the worksheets.
        var sheets = document.Headings;
        var readable = Math.Min(sheets.Count, limits.MaxParts);
        var builder = new AttachmentTextBuilder(limits.MaxTextCharacters);
        var diagnostics = new List<AnalysisDiagnostic>();
        long cells = 0;
        var indexed = 0;
        for (var i = 0; i < readable && !builder.Full && cells <= limits.MaxCells; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var anchor = new AttachmentAnchor(AttachmentAnchor.Sheet, i + 1, Shorten(sheets[i].Title, 120));
            builder.BeginPart(anchor, anchor.ToHeadingPath(), anchor.ToHeadingPath());
            var end = i + 1 < sheets.Count ? sheets[i + 1].Line - 1 : lines.Length;
            // A cell whose own text contains the separator counts as two: the limit may then apply a little earlier.
            var rows = lines[sheets[i].Line..end].Where(row => row.Length > 0)
                .TakeWhile(row => (cells += row.AsSpan().Count(CellSeparator.AsSpan()) + 1) <= limits.MaxCells);
            foreach (var paragraph in rows.Chunk(ExcelAttachmentAnalyzer.RowsPerParagraph)) builder.AddParagraph(string.Join('\n', paragraph));
            if (!builder.Full) indexed = i + 1;
        }
        if (builder.Full) diagnostics.Add(TextLimit("sheets", indexed, sheets.Count, limits.MaxTextCharacters));
        else if (cells > limits.MaxCells)
            diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                $"The Excel file has more than {limits.MaxCells.ToString("N0", CultureInfo.InvariantCulture)} cells: only the first ones were indexed.", null, Id)
            { Reason = FileLimitReasons.Analyzer });
        else if (sheets.Count > readable) diagnostics.Add(PartLimit("sheets", readable, sheets.Count));
        return Result(context, file, format, builder, document.Title, diagnostics, ("sheets", sheets.Count.ToString(CultureInfo.InvariantCulture)),
            ("sheetNames", string.Join(", ", sheets.Take(50).Select(s => s.Title))));
    }
}
