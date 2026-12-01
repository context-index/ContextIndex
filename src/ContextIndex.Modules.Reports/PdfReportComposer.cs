// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Drawing;
using PdfSharp.Fonts;

namespace ContextIndex.Modules.Reports;

/// <summary>
/// Lays out the PDF knowledge report with MigraDoc: A4 portrait (a section switches to landscape only when its table does
/// not fit), branded header and "page X of Y" footer, KPI tiles, zebra tables whose column widths are measured with the
/// embedded fonts and always sum to the content width, simple bar charts and a table of contents for multi-project reports.
/// </summary>
internal static class PdfReportComposer
{
    public const string Title = "ContextIndex knowledge report";

    // A4 in points, margins in points.
    public const double PageWidth = 595.28;
    public const double PageHeight = 841.89;
    public const double SideMargin = 50;
    public const double TopMargin = 74;
    public const double BottomMargin = 60;
    public static double PortraitContentWidth => PageWidth - 2 * SideMargin;
    public static double LandscapeContentWidth => PageHeight - 2 * SideMargin;

    private const double BodySize = 9;
    private const double TableSize = 8;
    private const double CellPadding = 4;
    private const double MinTextColumn = 80;
    private const int MaxCountRows = 20;

    private static readonly Color Ink = new(27, 34, 48);
    private static readonly Color Muted = new(91, 100, 117);
    private static readonly Color Line = new(220, 225, 232);
    private static readonly Color Zebra = new(246, 248, 250);
    private static readonly Color Accent = new(11, 127, 112);
    private static readonly Color AccentSoft = new(230, 244, 242);
    private static readonly Color Tile = new(244, 246, 249);
    private static readonly Color White = new(255, 255, 255);
    private static readonly Color Danger = new(185, 28, 28);

    private static readonly Lock FontLock = new();
    private static readonly Lock MeasureLock = new();
    private static XGraphics? measure;

    /// <summary>Registers the embedded fonts (once per process; an application-wide resolver set by the host is kept).</summary>
    public static void EnsureFonts()
    {
        lock (FontLock)
        {
            GlobalFontSettings.FontResolver ??= new EmbeddedFontResolver();
        }
    }

    public static byte[] Render(Document document)
    {
        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    public static Document Compose(DashboardStatistics s, string? projectId)
    {
        EnsureFonts();
        var scope = projectId ?? "all accessible projects";
        var generated = s.GeneratedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
        var document = new Document();
        document.Info.Title = Title;
        document.Info.Author = "ContextIndex";
        document.Info.Subject = $"Knowledge report, last {s.PeriodDays} days, scope: {scope}";
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = BodySize;
        normal.Font.Color = Ink;

        var section = AddSection(document, landscape: false, scope, s.PeriodDays, generated);

        var title = section.AddParagraph(Title);
        title.Format.Font.Size = 22;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = 2;
        var subtitle = section.AddParagraph($"Generated {generated} · last {s.PeriodDays} days · scope: ");
        AddText(subtitle, scope);
        subtitle.Format.Font.Color = Muted;
        subtitle.Format.SpaceAfter = 14;

        var counts = new (string Bookmark, string Heading, IReadOnlyList<CountItem> Items, bool Chart)[]
        {
            ("documents-by-type", "Documents by type", s.DocumentsByKind, true),
            ("entities-by-kind", "Entities by kind", s.EntitiesByKind, true),
            ("relationships-by-certainty", "Relationships by certainty", s.RelationsByCertainty, true),
            ("runs-by-status", "Indexing runs by status", s.RunsByStatus, false),
            ("mcp-tool-usage", "MCP tool usage", s.McpByOperation, false),
            ("requests-by-channel", "Requests by channel", s.RequestsByChannel, false),
        };

        if (s.PerProject.Count > 1)
        {
            Heading(section, "Contents", null);
            var entries = new List<(string Bookmark, string Text)> { ("summary", "Summary"), ("projects", "Projects") };
            entries.AddRange(counts.Select(c => (c.Bookmark, c.Heading)));
            entries.Add(("notes", "Notes"));
            foreach (var (bookmark, text) in entries)
            {
                var entry = section.AddParagraph();
                entry.Format.AddTabStop(Unit.FromPoint(PortraitContentWidth), TabAlignment.Right, TabLeader.Dots);
                entry.Format.SpaceAfter = 3;
                var link = entry.AddHyperlink(bookmark);
                link.AddText(text);
                link.AddTab();
                link.AddPageRefField(bookmark);
            }
        }

        Heading(section, "Summary", "summary");
        SummaryTiles(section, s);

        var projectsTable = ProjectsTable(s);
        if (projectsTable is not null && projectsTable.Landscape)
            section = AddSection(document, landscape: true, scope, s.PeriodDays, generated);
        Heading(section, "Projects", "projects");
        if (projectsTable is null) MutedNote(section, "No projects in this scope.");
        else section.Add(projectsTable.Table);
        if (projectsTable is not null && projectsTable.Landscape)
            section = AddSection(document, landscape: false, scope, s.PeriodDays, generated);

        var width = PortraitContentWidth;
        foreach (var (bookmark, heading, items, chart) in counts)
        {
            Heading(section, heading, bookmark);
            if (items.Count == 0 || items.All(i => i.Count == 0))
            {
                MutedNote(section, "No data for this period.");
                continue;
            }
            section.Add(CountTable(items, width, chart));
            if (items.Count > MaxCountRows) MutedNote(section, $"Top {MaxCountRows} of {Num(items.Count)} shown.");
        }

        Heading(section, "Notes", "notes");
        var note = section.AddParagraph("Relationship certainty: verified = proven by a parser/compiler; documented = stated in documentation; " +
                                        "inferred = potential, name-based.");
        note.Format.Font.Color = Muted;
        note.Format.SpaceAfter = 4;
        if (!string.IsNullOrWhiteSpace(s.StorageDescription))
        {
            var storage = section.AddParagraph("Storage: ");
            AddText(storage, s.StorageDescription + ".");
            storage.Format.Font.Color = Muted;
        }
        return document;
    }

    private static Section AddSection(Document document, bool landscape, string scope, int periodDays, string generated)
    {
        var section = document.AddSection();
        var setup = section.PageSetup;
        // Explicit width and height (MigraDoc's orientation flag is not needed and would swap them again).
        setup.Orientation = Orientation.Portrait;
        setup.PageWidth = Unit.FromPoint(landscape ? PageHeight : PageWidth);
        setup.PageHeight = Unit.FromPoint(landscape ? PageWidth : PageHeight);
        setup.LeftMargin = setup.RightMargin = Unit.FromPoint(SideMargin);
        setup.TopMargin = Unit.FromPoint(TopMargin);
        setup.BottomMargin = Unit.FromPoint(BottomMargin);
        setup.HeaderDistance = Unit.FromPoint(28);
        setup.FooterDistance = Unit.FromPoint(26);
        if (document.Sections.Count > 1) section.PageSetup.SectionStart = BreakType.BreakNextPage;
        var width = landscape ? LandscapeContentWidth : PortraitContentWidth;

        var header = section.Headers.Primary.AddTable();
        header.Borders.Visible = false;
        header.AddColumn(Unit.FromPoint(width * 0.45));
        header.AddColumn(Unit.FromPoint(width * 0.55));
        header.LeftPadding = header.RightPadding = 0;
        var row = header.AddRow();
        row.Borders.Bottom.Width = 1;
        row.Borders.Bottom.Color = Accent;
        row.BottomPadding = 5;
        var brand = row.Cells[0].AddParagraph();
        var product = brand.AddFormattedText("ContextIndex", TextFormat.Bold);
        product.Color = Accent;
        product.Size = 10.5;
        var report = brand.AddFormattedText("  Knowledge report");
        report.Color = Muted;
        report.Size = 9;
        var meta = row.Cells[1].AddParagraph();
        meta.Format.Alignment = ParagraphAlignment.Right;
        meta.Format.Font.Size = 7.5;
        meta.Format.Font.Color = Muted;
        meta.AddText($"Last {periodDays} days · ");
        AddText(meta, Fit(scope, width * 0.55 - 70, 7.5, false));
        row.VerticalAlignment = VerticalAlignment.Bottom;

        var footer = section.Footers.Primary.AddTable();
        footer.Borders.Visible = false;
        footer.LeftPadding = footer.RightPadding = 0;
        footer.AddColumn(Unit.FromPoint(width * 0.7));
        footer.AddColumn(Unit.FromPoint(width * 0.3));
        var footerRow = footer.AddRow();
        footerRow.Borders.Top.Width = 0.5;
        footerRow.Borders.Top.Color = Line;
        footerRow.TopPadding = 5;
        var left = footerRow.Cells[0].AddParagraph($"ContextIndex · generated {generated}");
        left.Format.Font.Size = 7.5;
        left.Format.Font.Color = Muted;
        var pages = footerRow.Cells[1].AddParagraph("Page ");
        pages.Format.Alignment = ParagraphAlignment.Right;
        pages.Format.Font.Size = 7.5;
        pages.Format.Font.Color = Muted;
        pages.AddPageField();
        pages.AddText(" of ");
        pages.AddNumPagesField();
        return section;
    }

    private static void Heading(Section section, string text, string? bookmark)
    {
        var p = section.AddParagraph();
        if (bookmark is not null) p.AddBookmark(bookmark);
        p.AddText(text);
        p.Format.Font.Size = 12.5;
        p.Format.Font.Bold = true;
        p.Format.SpaceBefore = 16;
        p.Format.SpaceAfter = 7;
        p.Format.KeepWithNext = true;
        p.Format.Borders.Bottom.Width = 0.5;
        p.Format.Borders.Bottom.Color = Line;
        p.Format.Borders.DistanceFromBottom = 3;
    }

    private static void MutedNote(Section section, string text)
    {
        var p = section.AddParagraph(text);
        p.Format.Font.Color = Muted;
        p.Format.Font.Italic = true;
        p.Format.SpaceAfter = 4;
    }

    private static void SummaryTiles(Section section, DashboardStatistics s)
    {
        var tiles = new (string Label, string Value)[]
        {
            ("Projects", Num(s.Projects)), ("Files indexed", Num(s.Documents)), ("Markdown documents", Num(s.MarkdownDocuments)),
            ("Source-code files", Num(s.SourceCodeFiles)), ("Entities", Num(s.Entities)), ("Relationships", Num(s.Relations)),
            ("Unresolved relationships", Num(s.UnresolvedRelations)), ("Embedded chunks", $"{Num(s.EmbeddedChunks)} / {Num(s.Chunks)}"),
            ("Search requests", Num(s.SearchRequests)), ("Search average / p95", $"{s.SearchAverageMs:0} ms / {s.SearchP95Ms:0} ms"),
            ("MCP requests", Num(s.McpRequests)), ("Indexing runs (failed)", $"{s.RunsInPeriod} ({s.FailedRunsInPeriod})"),
        };
        const int perRow = 4;
        const double gap = 8;
        var tileWidth = (PortraitContentWidth - gap * (perRow - 1)) / perRow;
        var table = new Table();
        table.Borders.Visible = false;
        table.LeftPadding = table.RightPadding = 0;
        for (var c = 0; c < perRow * 2 - 1; c++) table.AddColumn(Unit.FromPoint(c % 2 == 0 ? tileWidth : gap));
        for (var i = 0; i < tiles.Length; i += perRow)
        {
            if (i > 0) table.AddRow().Height = Unit.FromPoint(gap);
            var row = table.AddRow();
            row.KeepWith = 0;
            for (var t = 0; t < perRow && i + t < tiles.Length; t++)
            {
                var (label, value) = tiles[i + t];
                var cell = row.Cells[t * 2];
                cell.Shading.Color = Tile;
                cell.Borders.Left.Width = 2.5;
                cell.Borders.Left.Color = Accent;
                var textWidth = tileWidth - 2.5 - 2 * 8;
                var labelParagraph = cell.AddParagraph();
                AddText(labelParagraph, Fit(label, textWidth, 7.5, false));
                labelParagraph.Format.Font.Size = 7.5;
                labelParagraph.Format.Font.Color = Muted;
                labelParagraph.Format.LeftIndent = labelParagraph.Format.RightIndent = 8;
                labelParagraph.Format.SpaceBefore = 7;
                var size = 15.0;
                while (size > 9 && Measure(value, size, true) > textWidth) size -= 0.5;
                var valueParagraph = cell.AddParagraph();
                AddText(valueParagraph, Fit(value, textWidth, size, true));
                valueParagraph.Format.Font.Size = size;
                valueParagraph.Format.Font.Bold = true;
                valueParagraph.Format.LeftIndent = valueParagraph.Format.RightIndent = 8;
                valueParagraph.Format.SpaceAfter = 7;
            }
        }
        section.Add(table);

        var facts = section.AddParagraph();
        facts.Format.SpaceBefore = 9;
        facts.Format.Font.Color = Muted;
        facts.AddText("Last successful index: ");
        facts.AddFormattedText(s.LastSuccessfulIndex?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "never", TextFormat.Bold).Color = Ink;
        facts.AddText("   ·   Storage: ");
        var storage = s.DatabaseSizeBytes is { } bytes
            ? $"{s.StorageProvider}, {(bytes / 1024d / 1024d).ToString("N1", CultureInfo.InvariantCulture)} MB" : s.StorageProvider;
        var formatted = facts.AddFormattedText(TextFormat.Bold);
        formatted.Color = Ink;
        foreach (var run in ReportText.Runs(storage)) AddRun(formatted, run);
        facts.AddText("   ·   Indexing failures in period: ");
        facts.AddFormattedText(Num(s.FailedRunsInPeriod), TextFormat.Bold).Color = Ink;
    }

    /// <summary>The projects table and whether it needs a landscape page; null when there are no projects.</summary>
    internal sealed record LaidOutTable(Table Table, bool Landscape);

    private static LaidOutTable? ProjectsTable(DashboardStatistics s)
    {
        if (s.PerProject.Count == 0) return null;
        var headers = new[] { "Project", "Files", "Markdown", "Code", "Entities", "Relations", "Unresolved", "Embedded", "Last index" };
        var rows = s.PerProject.Select(p => new[]
        {
            $"{p.Name} ({p.ProjectId})", Num(p.Documents), Num(p.MarkdownDocuments), Num(p.SourceCodeFiles), Num(p.Entities), Num(p.Relations),
            Num(p.UnresolvedRelations), p.EmbeddingCoverage.ToString("0.0", CultureInfo.InvariantCulture) + " %",
            LastIndex(p),
        }).ToList();
        // Column 0 is flexible text; numbers never wrap; the last index (success date and time, last run status) wraps at spaces only.
        var kinds = new[] { ColumnKind.Flexible, ColumnKind.Number, ColumnKind.Number, ColumnKind.Number, ColumnKind.Number, ColumnKind.Number,
            ColumnKind.Number, ColumnKind.Number, ColumnKind.Words };
        var landscape = false;
        var widths = ColumnWidths(headers, rows, kinds, PortraitContentWidth);
        if (widths is null)
        {
            landscape = true;
            widths = ColumnWidths(headers, rows, kinds, LandscapeContentWidth) ?? ForcedWidths(kinds.Length, LandscapeContentWidth);
        }
        var table = NewTable(widths);
        HeaderRow(table, headers, kinds);
        for (var r = 0; r < s.PerProject.Count; r++)
        {
            var p = s.PerProject[r];
            var row = BodyRow(table, r);
            var name = row.Cells[0].AddParagraph();
            var nameWidth = widths[0] - 2 * CellPadding;
            var lines = Wrap(rows[r][0], nameWidth, TableSize, false);
            if (lines.Count == 1 && !ReportText.ContainsArabic(p.ProjectId))
            {
                // One line: the name, then the id in the muted color.
                AddText(name, p.Name);
                name.AddFormattedText($" ({p.ProjectId})").Color = Muted;
            }
            else
            {
                foreach (var line in lines) AddLine(name, line);
            }
            for (var c = 1; c < headers.Length - 1; c++)
            {
                var paragraph = row.Cells[c].AddParagraph();
                foreach (var line in Wrap(rows[r][c], widths[c] - 2 * CellPadding, TableSize, false)) AddLine(paragraph, line);
                if (kinds[c] == ColumnKind.Number) paragraph.Format.Alignment = ParagraphAlignment.Right;
            }
            // Last successful index (date, time) and the status of the last run (failures in red).
            var last = row.Cells[headers.Length - 1].AddParagraph();
            if (p.LastSuccessfulIndex is { } at)
            {
                last.AddText(at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            }
            else
            {
                last.AddText("never");
            }
            last.AddLineBreak();
            var status = last.AddFormattedText(p.LastRunStatus ?? "–");
            status.Color = string.Equals(p.LastRunStatus, "Failed", StringComparison.OrdinalIgnoreCase) ? Danger : Muted;
        }
        return new LaidOutTable(table, landscape);
    }

    private static Table CountTable(IReadOnlyList<CountItem> items, double width, bool chart)
    {
        var shown = items.Take(MaxCountRows).ToList();
        var max = Math.Max(1, shown.Max(i => i.Count));
        var valueWidth = Math.Max(Measure("Count", TableSize, true), shown.Max(i => Measure(Num(i.Count), TableSize, false))) + 2 * CellPadding + 2;
        var labelNatural = Math.Max(Measure("Name", TableSize, true), shown.Max(i => Measure(i.Name, TableSize, false))) + 2 * CellPadding + 2;
        double[] widths;
        if (chart)
        {
            var labelWidth = Math.Clamp(labelNatural, MinTextColumn, width * 0.38);
            widths = [labelWidth, width - labelWidth - valueWidth, valueWidth];
        }
        else
        {
            widths = [width - valueWidth, valueWidth];
        }
        var table = NewTable(widths);
        for (var r = 0; r < shown.Count; r++)
        {
            var item = shown[r];
            var row = BodyRow(table, r);
            var label = row.Cells[0].AddParagraph();
            foreach (var line in Wrap(item.Name, widths[0] - 2 * CellPadding, TableSize, false)) AddLine(label, line);
            var value = row.Cells[widths.Length - 1].AddParagraph(Num(item.Count));
            value.Format.Alignment = ParagraphAlignment.Right;
            if (!chart) continue;
            // The bar: a shaded paragraph whose right indent leaves the unused part of the cell blank.
            row.VerticalAlignment = VerticalAlignment.Center;
            var track = widths[1] - 2 * CellPadding;
            var length = item.Count <= 0 ? 0 : Math.Max(2, track * item.Count / max);
            var bar = row.Cells[1].AddParagraph();
            bar.Format.Font.Size = 5;
            bar.Format.LineSpacingRule = LineSpacingRule.Exactly;
            bar.Format.LineSpacing = Unit.FromPoint(7);
            bar.Format.RightIndent = Unit.FromPoint(track - length);
            if (length > 0) bar.Format.Shading.Color = Accent;
        }
        return table;
    }

    private enum ColumnKind { Flexible, Number, Words }

    /// <summary>
    /// Column widths that sum to <paramref name="available"/>: numbers get their widest value (no wrapping), word columns
    /// their widest word, the flexible column the rest (at least <see cref="MinTextColumn"/>). Null when that does not fit.
    /// </summary>
    private static double[]? ColumnWidths(string[] headers, IReadOnlyList<string[]> rows, ColumnKind[] kinds, double available)
    {
        var widths = new double[headers.Length];
        var flexible = -1;
        for (var c = 0; c < headers.Length; c++)
        {
            var headerWidth = headers[c].Split(' ').Max(w => Measure(w, TableSize, true));
            var content = kinds[c] switch
            {
                ColumnKind.Number => rows.Count == 0 ? 0 : rows.Max(r => Measure(r[c], TableSize, false)),
                ColumnKind.Words => rows.Count == 0 ? 0 : rows.Max(r => r[c].Split(' ').Max(w => Measure(w, TableSize, false))),
                _ => 0,
            };
            if (kinds[c] == ColumnKind.Flexible) flexible = c;
            widths[c] = Math.Max(headerWidth, content) + 2 * CellPadding + 2;
        }
        var fixedSum = widths.Where((_, i) => i != flexible).Sum();
        var rest = available - fixedSum;
        if (rest < MinTextColumn) return null;
        // Give the flexible column what it needs (up to the rest); spread any surplus over the other columns.
        var natural = rows.Count == 0 ? 0 : rows.Max(r => Measure(r[flexible], TableSize, false)) + 2 * CellPadding + 2;
        widths[flexible] = Math.Min(rest, Math.Max(MinTextColumn, natural));
        var surplus = available - widths.Sum();
        if (surplus > 0)
        {
            var others = Enumerable.Range(0, widths.Length).Where(i => i != flexible).ToList();
            widths[flexible] += surplus * 0.5;
            foreach (var i in others) widths[i] += surplus * 0.5 / others.Count;
        }
        return widths;
    }

    private static double[] ForcedWidths(int count, double available) => Enumerable.Repeat(available / count, count).ToArray();

    private static Table NewTable(double[] widths)
    {
        var table = new Table();
        table.Borders.Visible = false;
        table.LeftPadding = table.RightPadding = Unit.FromPoint(CellPadding);
        table.TopPadding = table.BottomPadding = Unit.FromPoint(3);
        table.Format.Font.Size = TableSize;
        // Without an explicit indent MigraDoc moves the table left by the cell padding (outside the margin).
        table.Rows.LeftIndent = Unit.Zero;
        foreach (var w in widths) table.AddColumn(Unit.FromPoint(w));
        return table;
    }

    private static void HeaderRow(Table table, string[] titles, ColumnKind[] kinds)
    {
        var row = table.AddRow();
        row.HeadingFormat = true;
        row.Shading.Color = Accent;
        row.TopPadding = row.BottomPadding = 4;
        row.VerticalAlignment = VerticalAlignment.Bottom;
        for (var i = 0; i < titles.Length; i++)
        {
            var p = row.Cells[i].AddParagraph(titles[i]);
            p.Format.Font.Bold = true;
            p.Format.Font.Color = White;
            if (kinds[i] == ColumnKind.Number) p.Format.Alignment = ParagraphAlignment.Right;
        }
    }

    private static Row BodyRow(Table table, int index)
    {
        var row = table.AddRow();
        if (index % 2 == 1) row.Shading.Color = Zebra;
        row.Borders.Bottom.Width = 0.5;
        row.Borders.Bottom.Color = Line;
        return row;
    }

    // Date and time are kept on one line (no-break space).
    private static string LastIndex(ProjectStatisticsRow p) =>
        (p.LastSuccessfulIndex?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "never") + " " + (p.LastRunStatus ?? "–");

    private static string Num(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>Shortens a single-line value with an ellipsis so that it fits <paramref name="width"/>.</summary>
    private static string Fit(string text, double width, double size, bool bold)
    {
        if (Measure(text, size, bold) <= width) return text;
        var cut = text.Length;
        while (cut > 1 && Measure(text[..cut] + "…", size, bold) > width) cut--;
        return text[..cut] + "…";
    }

    /// <summary>
    /// Lines for a cell: MigraDoc wraps at spaces, but a word wider than the cell would overflow it, so such words are
    /// split into pieces that fit (on lines of their own).
    /// </summary>
    internal static IReadOnlyList<string> Wrap(string text, double width, double size, bool bold)
    {
        if (Measure(text, size, bold) <= width || ReportText.ContainsArabic(text)) return [text];
        var lines = new List<string>();
        var current = "";
        foreach (var word in text.Split(' '))
        {
            if (Measure(word, size, bold) <= width)
            {
                current = current.Length == 0 ? word : current + " " + word;
                continue;
            }
            if (current.Length > 0) lines.Add(current);
            current = "";
            // Pack the parts after hyphens (where MigraDoc would break too); split parts that are still too wide.
            foreach (var part in System.Text.RegularExpressions.Regex.Split(word, "(?<=-)"))
            {
                if (part.Length == 0) continue;
                if (Measure(current + part, size, bold) <= width)
                {
                    current += part;
                    continue;
                }
                if (current.Length > 0) lines.Add(current);
                current = "";
                var rest = part;
                while (rest.Length > 0)
                {
                    var take = rest.Length;
                    while (take > 1 && Measure(rest[..take], size, bold) > width) take--;
                    var piece = rest[..take];
                    rest = rest[take..];
                    if (rest.Length > 0) lines.Add(piece);
                    else current = piece;
                }
            }
        }
        if (current.Length > 0) lines.Add(current);
        return lines;
    }

    private static void AddLine(Paragraph paragraph, string line)
    {
        if (paragraph.Elements.Count > 0) paragraph.AddLineBreak();
        AddText(paragraph, line);
    }

    /// <summary>Adds user text: Arabic is shaped, put into visual order and drawn with the Arabic font.</summary>
    private static void AddText(Paragraph paragraph, string text)
    {
        foreach (var run in ReportText.Runs(text))
        {
            if (run.Arabic) paragraph.AddFormattedText(run.Text).FontName = EmbeddedFontResolver.ArabicFamilyName;
            else paragraph.AddText(run.Text);
        }
    }

    private static void AddRun(FormattedText formatted, TextRun run)
    {
        if (run.Arabic) formatted.AddFormattedText(run.Text).FontName = EmbeddedFontResolver.ArabicFamilyName;
        else formatted.AddText(run.Text);
    }

    /// <summary>Width of a single line in points, measured with the embedded fonts (Arabic runs with the Arabic font).</summary>
    internal static double Measure(string text, double size, bool bold)
    {
        if (text.Length == 0) return 0;
        EnsureFonts();
        lock (MeasureLock)
        {
            measure ??= XGraphics.CreateMeasureContext(new XSize(2000, 2000), XGraphicsUnit.Point, XPageDirection.Downwards);
            var style = bold ? XFontStyleEx.Bold : XFontStyleEx.Regular;
            return ReportText.Runs(text).Sum(run =>
                measure.MeasureString(run.Text, new XFont(run.Arabic ? EmbeddedFontResolver.ArabicFamilyName : EmbeddedFontResolver.FamilyName, size, style)).Width);
        }
    }
}
