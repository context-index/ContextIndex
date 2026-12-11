// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;
using S = DocumentFormat.OpenXml.Spreadsheet;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace ContextIndex.Analyzers.Attachments;

/// <summary>
/// Word files (.docx; Open XML SDK, MIT): paragraphs and tables in document order, read element by element (bounded memory). Headings (the
/// "heading N" and "Title" styles, whatever the language of their style ids, or an outline level) become sections, and the chunks carry the heading
/// path; a Word file has no fixed pages, so its passages have no page anchor.
/// </summary>
public sealed partial class WordAttachmentAnalyzer : AttachmentAnalyzerBase
{
    public override string Id => AnalyzerIdPrefix + "docx";
    public override string DisplayName => "Word attachments";
    public override string Version => "1.0.0";
    protected override IReadOnlyCollection<string> Formats { get; } = ["docx"];

    [GeneratedRegex(@"^heading\s*(\d)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HeadingStyleName();

    protected override async Task<BinaryDocumentAnalysis> AnalyzeAttachmentAsync(AnalysisContext context, BinarySourceFile file, AttachmentFormat format,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        await using var stream = await file.OpenAsync(cancellationToken);
        if (OfficeContainer.Check(stream, "Word", limits) is { } refused) return refused;
        using var document = WordprocessingDocument.Open(stream, false, OfficeContainer.Settings(limits));
        var main = document.MainDocumentPart ?? throw new InvalidDataException("The document has no main part.");
        var levels = HeadingLevels(main);
        var builder = new AttachmentTextBuilder(limits.MaxTextCharacters);
        var trail = new List<(int Level, string Title)>();
        string? firstHeading = null;
        var paragraphs = 0;
        var tables = 0;
        using (var reader = OpenXmlReader.Create(main, readMiscNodes: false))
        {
            while (reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!reader.IsStartElement || reader.Depth != 2) continue;
                if (reader.ElementType == typeof(W.Paragraph))
                {
                    var paragraph = (W.Paragraph)reader.LoadCurrentElement()!;
                    var text = ParagraphText(paragraph);
                    if (text.Length == 0) continue;
                    paragraphs++;
                    if (HeadingLevel(paragraph, levels) is { } level && text.Length <= 300)
                    {
                        firstHeading ??= text;
                        trail.RemoveAll(t => t.Level >= level);
                        trail.Add((level, text));
                        builder.BeginPart(null, text, string.Join(" > ", trail.Select(t => t.Title)), level);
                    }
                    else builder.AddParagraph(text);
                }
                else if (reader.ElementType == typeof(W.Table))
                {
                    var table = (W.Table)reader.LoadCurrentElement()!;
                    tables++;
                    builder.AddParagraph(TableText(table));
                }
                if (builder.Full) break;
            }
        }
        var diagnostics = new List<AnalysisDiagnostic>();
        if (builder.Full)
            diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                $"The Word file's text is longer than {limits.MaxTextCharacters.ToString("N0", CultureInfo.InvariantCulture)} characters: only its first part was indexed.", null, Id)
            { Reason = FileLimitReasons.Analyzer });
        var properties = document.PackageProperties;
        return Result(context, file, format, builder, Clean(properties.Title) ?? firstHeading, diagnostics,
            ("author", Clean(properties.Creator)), ("subject", Clean(properties.Subject)),
            ("paragraphs", paragraphs.ToString(CultureInfo.InvariantCulture)), ("tables", tables.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Heading level per paragraph style id, from the style names ("heading 1", "Title"), which Word keeps in English in every language.</summary>
    private static Dictionary<string, int> HeadingLevels(MainDocumentPart main)
    {
        var levels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var styles = main.StyleDefinitionsPart?.Styles;
        if (styles is null) return levels;
        foreach (var style in styles.Elements<W.Style>())
        {
            if (style.StyleId?.Value is not { } id) continue;
            var name = style.StyleName?.Val?.Value ?? "";
            if (string.Equals(name, "Title", StringComparison.OrdinalIgnoreCase)) levels[id] = 1;
            else if (HeadingStyleName().Match(name) is { Success: true } match) levels[id] = Math.Clamp(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), 1, 9);
            else if (style.StyleParagraphProperties?.OutlineLevel?.Val?.Value is { } outline && outline < 9) levels[id] = outline + 1;
        }
        return levels;
    }

    private static int? HeadingLevel(W.Paragraph paragraph, Dictionary<string, int> levels)
    {
        var properties = paragraph.ParagraphProperties;
        if (properties?.OutlineLevel?.Val?.Value is { } outline && outline < 9) return outline + 1;
        if (properties?.ParagraphStyleId?.Val?.Value is { } style)
        {
            if (levels.TryGetValue(style, out var level)) return level;
            if (HeadingStyleName().Match(style.Replace("Heading", "heading ", StringComparison.Ordinal)) is { Success: true } match)
                return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        }
        return null;
    }

    /// <summary>The text of a paragraph with its tabs and line breaks.</summary>
    internal static string ParagraphText(OpenXmlElement paragraph)
    {
        var sb = new StringBuilder();
        foreach (var element in paragraph.Descendants())
        {
            switch (element)
            {
                case W.Text t: sb.Append(t.Text); break;
                case W.TabChar: sb.Append('\t'); break;
                case W.Break or W.CarriageReturn: sb.Append('\n'); break;
                case W.NoBreakHyphen: sb.Append('-'); break;
            }
        }
        return sb.ToString().Trim();
    }

    private static string TableText(W.Table table)
    {
        var sb = new StringBuilder();
        foreach (var row in table.Elements<W.TableRow>())
        {
            var cells = row.Elements<W.TableCell>().Select(c => string.Join(' ', c.Elements<W.Paragraph>().Select(ParagraphText).Where(t => t.Length > 0)).Replace('\n', ' '))
                .ToList();
            if (cells.All(c => c.Length == 0)) continue;
            if (sb.Length > 0) sb.Append('\n');
            sb.AppendJoin(" | ", cells);
        }
        return sb.ToString();
    }

    internal static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : Shorten(value.ReplaceLineEndings(" ").Trim(), 300);
}

/// <summary>
/// PowerPoint files (.pptx): every slide is a part with the anchor <c>slide=N</c> and its title (title placeholder), its text (shapes, tables,
/// groups) and its speaker notes. Slides are read one at a time.
/// </summary>
public sealed class PowerPointAttachmentAnalyzer : AttachmentAnalyzerBase
{
    public override string Id => AnalyzerIdPrefix + "pptx";
    public override string DisplayName => "PowerPoint attachments";
    public override string Version => "1.0.0";
    protected override IReadOnlyCollection<string> Formats { get; } = ["pptx"];

    protected override async Task<BinaryDocumentAnalysis> AnalyzeAttachmentAsync(AnalysisContext context, BinarySourceFile file, AttachmentFormat format,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        await using var stream = await file.OpenAsync(cancellationToken);
        if (OfficeContainer.Check(stream, "PowerPoint", limits) is { } refused) return refused;
        using var document = PresentationDocument.Open(stream, false, OfficeContainer.Settings(limits));
        var presentation = document.PresentationPart ?? throw new InvalidDataException("The presentation has no presentation part.");
        var slideIds = presentation.Presentation?.SlideIdList?.Elements<P.SlideId>().ToList() ?? [];
        var readable = Math.Min(slideIds.Count, limits.MaxParts);
        var builder = new AttachmentTextBuilder(limits.MaxTextCharacters);
        var diagnostics = new List<AnalysisDiagnostic>();
        string? firstTitle = null;
        var indexed = 0;
        for (var i = 0; i < readable; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (slideIds[i].RelationshipId?.Value is not { } relationship || presentation.GetPartById(relationship) is not SlidePart slidePart) continue;
            var number = i + 1;
            var slide = slidePart.Slide;
            var title = slide is null ? null : SlideTitle(slide);
            firstTitle ??= title;
            var anchor = new AttachmentAnchor(AttachmentAnchor.Slide, number, title is null ? null : Shorten(title, 120));
            builder.BeginPart(anchor, anchor.ToHeadingPath(), anchor.ToHeadingPath());
            if (slide is not null)
                foreach (var paragraph in BodyParagraphs(slide)) builder.AddParagraph(paragraph);
            if (slidePart.NotesSlidePart?.NotesSlide is { } notes && NotesText(notes) is { Length: > 0 } noteText)
                builder.AddParagraph("Notes: " + noteText);
            if (builder.Full) break;
            indexed = number;
        }
        if (builder.Full) diagnostics.Add(TextLimit("slides", indexed, slideIds.Count, limits.MaxTextCharacters));
        else if (slideIds.Count > readable) diagnostics.Add(PartLimit("slides", readable, slideIds.Count));
        var properties = document.PackageProperties;
        return Result(context, file, format, builder, WordAttachmentAnalyzer.Clean(properties.Title) ?? firstTitle, diagnostics,
            ("author", WordAttachmentAnalyzer.Clean(properties.Creator)), ("slides", slideIds.Count.ToString(CultureInfo.InvariantCulture)));
    }

    private static bool IsTitle(P.Shape shape) =>
        shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.PlaceholderShape?.Type?.Value is { } type
        && (type == P.PlaceholderValues.Title || type == P.PlaceholderValues.CenteredTitle);

    private static string? SlideTitle(P.Slide slide)
    {
        var shape = slide.Descendants<P.Shape>().FirstOrDefault(IsTitle);
        if (shape?.TextBody is null) return null;
        var text = string.Join(' ', shape.TextBody.Elements<A.Paragraph>().Select(p => p.InnerText.Trim()).Where(t => t.Length > 0));
        return text.Length == 0 ? null : WordAttachmentAnalyzer.Clean(text);
    }

    /// <summary>The paragraphs of a slide except its title, in document order (shapes, groups, tables).</summary>
    private static IEnumerable<string> BodyParagraphs(P.Slide slide)
    {
        var title = slide.Descendants<P.Shape>().FirstOrDefault(IsTitle);
        foreach (var paragraph in slide.Descendants<A.Paragraph>())
        {
            if (title is not null && paragraph.Ancestors<P.Shape>().Any(s => ReferenceEquals(s, title))) continue;
            var text = paragraph.InnerText.Trim();
            if (text.Length > 0) yield return text;
        }
    }

    /// <summary>The speaker notes (the body placeholder of the notes slide; slide image, number and header placeholders are left out).</summary>
    private static string NotesText(P.NotesSlide notes)
    {
        var parts = new List<string>();
        foreach (var shape in notes.Descendants<P.Shape>())
        {
            var type = shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.PlaceholderShape?.Type?.Value;
            if (type is not null && type != P.PlaceholderValues.Body) continue;
            if (shape.TextBody is null) continue;
            parts.AddRange(shape.TextBody.Elements<A.Paragraph>().Select(p => p.InnerText.Trim()).Where(t => t.Length > 0));
        }
        return string.Join('\n', parts);
    }
}

/// <summary>
/// Excel files (.xlsx): every sheet is a part with the anchor <c>sheet=N</c> and its name; its rows become lines (cell values separated by
/// <c> | </c>; numbers and dates as stored, formulas by their last value). Sheets and the shared strings are read element by element, the cells
/// are limited (<see cref="BinaryAnalysisLimits.MaxCells"/>).
/// </summary>
public sealed class ExcelAttachmentAnalyzer : AttachmentAnalyzerBase
{
    private const int RowsPerParagraph = 25;

    public override string Id => AnalyzerIdPrefix + "xlsx";
    public override string DisplayName => "Excel attachments";
    public override string Version => "1.0.0";
    protected override IReadOnlyCollection<string> Formats { get; } = ["xlsx"];

    protected override async Task<BinaryDocumentAnalysis> AnalyzeAttachmentAsync(AnalysisContext context, BinarySourceFile file, AttachmentFormat format,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        await using var stream = await file.OpenAsync(cancellationToken);
        if (OfficeContainer.Check(stream, "Excel", limits) is { } refused) return refused;
        using var document = SpreadsheetDocument.Open(stream, false, OfficeContainer.Settings(limits));
        var workbook = document.WorkbookPart ?? throw new InvalidDataException("The workbook has no workbook part.");
        var sheets = workbook.Workbook?.Sheets?.Elements<S.Sheet>().ToList() ?? [];
        var shared = SharedStrings(workbook, limits, cancellationToken);
        var builder = new AttachmentTextBuilder(limits.MaxTextCharacters);
        var diagnostics = new List<AnalysisDiagnostic>();
        var cells = 0;
        var cellLimit = false;
        var readable = Math.Min(sheets.Count, limits.MaxParts);
        var indexed = 0;
        for (var i = 0; i < readable && !cellLimit; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sheet = sheets[i];
            var name = WordAttachmentAnalyzer.Clean(sheet.Name?.Value) ?? (i + 1).ToString(CultureInfo.InvariantCulture);
            var anchor = new AttachmentAnchor(AttachmentAnchor.Sheet, i + 1, Shorten(name, 120));
            builder.BeginPart(anchor, anchor.ToHeadingPath(), anchor.ToHeadingPath());
            if (sheet.Id?.Value is not { } id || workbook.GetPartById(id) is not WorksheetPart worksheet) continue;
            var rows = new StringBuilder();
            var rowCount = 0;
            using (var reader = OpenXmlReader.Create(worksheet, readMiscNodes: false))
            {
                while (reader.Read())
                {
                    if (!reader.IsStartElement || reader.ElementType != typeof(S.Row)) continue;
                    cancellationToken.ThrowIfCancellationRequested();
                    var row = (S.Row)reader.LoadCurrentElement()!;
                    var values = new List<string>();
                    foreach (var cell in row.Elements<S.Cell>())
                    {
                        if (++cells > limits.MaxCells) { cellLimit = true; break; }
                        if (CellText(cell, shared) is { Length: > 0 } value) values.Add(value.ReplaceLineEndings(" "));
                    }
                    if (values.Count > 0)
                    {
                        if (rows.Length > 0) rows.Append('\n');
                        rows.AppendJoin(" | ", values);
                        if (++rowCount % RowsPerParagraph == 0)
                        {
                            builder.AddParagraph(rows.ToString());
                            rows.Clear();
                        }
                    }
                    if (cellLimit || builder.Full) break;
                }
            }
            if (rows.Length > 0) builder.AddParagraph(rows.ToString());
            if (builder.Full) break;
            indexed = i + 1;
        }
        if (builder.Full) diagnostics.Add(TextLimit("sheets", indexed, sheets.Count, limits.MaxTextCharacters));
        else if (cellLimit)
            diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                $"The Excel file has more than {limits.MaxCells.ToString("N0", CultureInfo.InvariantCulture)} cells: only the first ones were indexed.", null, Id)
            { Reason = FileLimitReasons.Analyzer });
        else if (sheets.Count > readable) diagnostics.Add(PartLimit("sheets", readable, sheets.Count));
        var properties = document.PackageProperties;
        return Result(context, file, format, builder, WordAttachmentAnalyzer.Clean(properties.Title), diagnostics,
            ("author", WordAttachmentAnalyzer.Clean(properties.Creator)), ("sheets", sheets.Count.ToString(CultureInfo.InvariantCulture)),
            ("sheetNames", string.Join(", ", sheets.Take(50).Select(s => s.Name?.Value).Where(n => !string.IsNullOrWhiteSpace(n)))));
    }

    private static List<string> SharedStrings(WorkbookPart workbook, BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        var strings = new List<string>();
        if (workbook.SharedStringTablePart is not { } part) return strings;
        long characters = 0;
        using var reader = OpenXmlReader.Create(part, readMiscNodes: false);
        while (reader.Read())
        {
            if (!reader.IsStartElement || reader.ElementType != typeof(S.SharedStringItem)) continue;
            cancellationToken.ThrowIfCancellationRequested();
            var item = (S.SharedStringItem)reader.LoadCurrentElement()!;
            // Phonetic runs (rPh) are not part of the value.
            var text = string.Concat(item.Elements<S.Text>().Select(t => t.Text).Concat(item.Elements<S.Run>().Select(r => r.Text?.Text ?? "")));
            characters += text.Length;
            // Strings past the limit would never fit the indexed text anyway: their indexes resolve to an empty value.
            strings.Add(characters > limits.MaxTextCharacters * 2L || strings.Count >= limits.MaxCells ? "" : text);
        }
        return strings;
    }

    private static string? CellText(S.Cell cell, List<string> shared)
    {
        var type = cell.DataType?.Value;
        if (type == S.CellValues.InlineString) return cell.InlineString?.InnerText.Trim();
        var raw = cell.CellValue?.Text;
        if (string.IsNullOrEmpty(raw)) return null;
        if (type == S.CellValues.SharedString)
            return int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < shared.Count ? shared[index].Trim() : null;
        if (type == S.CellValues.Boolean) return raw == "1" ? "TRUE" : "FALSE";
        return raw.Trim();
    }
}
