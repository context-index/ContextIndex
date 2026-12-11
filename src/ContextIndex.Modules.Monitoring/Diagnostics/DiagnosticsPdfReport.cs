// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text.Json;
using ContextIndex.Modules.Reports;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes.Charts;
using MigraDoc.DocumentObjectModel.Tables;

namespace ContextIndex.Modules.Monitoring.Diagnostics;

/// <summary>
/// The diagnostics report as PDF (PDFsharp-MigraDoc with the embedded Noto fonts, the same as the knowledge report): the same
/// content as the HTML report, rendered from <see cref="DiagnosticsData"/> and therefore with the same redaction. Labels are in
/// the administrator's UI language. PDFsharp neither shapes Arabic nor lays text out right to left, so Arabic text is shaped
/// and put into visual order by <see cref="ReportText"/>, broken into lines here (each line is reordered on its own, so a
/// paragraph wraps in the right order), right-aligned, and tables run from right to left.
/// </summary>
public static class DiagnosticsPdfReport
{
    public static readonly IReadOnlyList<string> GpuColumns = ["name", "kind", "source", "utilizationPercent", "memoryUsedBytes", "memoryTotalBytes", "temperatureCelsius"];

    private const double PageWidth = 595.28;
    private const double PageHeight = 841.89;
    private const double SideMargin = 42;
    private const double ContentWidth = PageWidth - 2 * SideMargin;
    private const double BodySize = 9;
    private const double TableSize = 7.5;
    private const double CellPadding = 3;
    private const int MaxColumns = 7;

    private static readonly Color Ink = new(27, 34, 48);
    private static readonly Color Muted = new(91, 100, 117);
    private static readonly Color Line = new(220, 225, 232);
    private static readonly Color Zebra = new(246, 248, 250);
    private static readonly Color Accent = new(11, 127, 112);
    private static readonly Color AccentSoft = new(230, 244, 242);

    public static byte[] Render(DiagnosticsData data, DiagnosticsReportText text) => PdfReportComposer.Render(Compose(data, text));

    /// <summary>The MigraDoc document (tests read its text: the PDF itself stores glyph ids, not searchable text).</summary>
    public static Document Compose(DiagnosticsData data, DiagnosticsReportText text)
    {
        PdfReportComposer.EnsureFonts();
        var p = data.Package;
        var document = new Document();
        document.Info.Title = DiagnosticsReportText.Defaults["Title"];
        document.Info.Author = "ContextIndex";
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = EmbeddedFontResolver.FamilyName;
        normal.Font.Size = BodySize;
        normal.Font.Color = Ink;
        var writer = new Writer(text, AddSection(document, text, data));

        writer.Paragraph(text["Title"], 20, bold: true, spaceAfter: 2);
        writer.Paragraph(text.Format("Generated", text.Time(data.GeneratedAt)) + " · ContextIndex " + DiagnosticsHtmlReport.Str(p, "version"), BodySize, color: Muted);
        writer.Paragraph(text["RedactionNote"], 8, color: Muted, spaceAfter: 8);

        var database = DiagnosticsHtmlReport.Prop(p, "database");
        writer.Heading(text["Summary"]);
        writer.Facts([
            (text["Version"], DiagnosticsHtmlReport.Str(p, "version")),
            (text["Database"], $"{DiagnosticsHtmlReport.Str(database, "databaseProvider")} · {DiagnosticsHtmlReport.YesNo(text, DiagnosticsHtmlReport.Prop(database, "reachable"))}"),
            (text["DatabaseSize"], text.Bytes(DiagnosticsHtmlReport.Num(database, "databaseSizeBytes"))),
            (text["Projects"], text.Number(DiagnosticsHtmlReport.Count(DiagnosticsHtmlReport.Prop(p, "projects")))),
            (text["OpenAlerts"], text.Number(DiagnosticsHtmlReport.Count(DiagnosticsHtmlReport.Prop(p, "openNotifications")))),
            (text["RecentErrors"], text.Number(DiagnosticsHtmlReport.Num(p, "recentErrorCount") ?? 0)),
        ]);

        writer.Heading(text["System"]);
        writer.Facts([
            (text["Host"], DiagnosticsHtmlReport.Str(p, "hostKind")), (text["Deployment"], DiagnosticsHtmlReport.Str(p, "deploymentMode")),
            (text["OperatingSystem"], DiagnosticsHtmlReport.Str(p, "operatingSystem")), (text["Architecture"], DiagnosticsHtmlReport.Str(p, "architecture")),
            (text["Runtime"], DiagnosticsHtmlReport.Str(p, "runtime")), (text["Processors"], text.Number(DiagnosticsHtmlReport.Num(p, "processorCount") ?? 0)),
        ]);
        writer.SubHeading(text["Modules"]);
        writer.Table(DiagnosticsHtmlReport.Prop(p, "modules"), ["name", "version"]);

        writer.Heading(text["Configuration"]);
        writer.SubHeading(text["Features"]);
        writer.Object(DiagnosticsHtmlReport.Prop(p, "features"));
        writer.SubHeading(text["Findings"]);
        if (DiagnosticsHtmlReport.Count(DiagnosticsHtmlReport.Prop(p, "configurationFindings")) == 0) writer.Note(text["NoFindings"]);
        else writer.Table(DiagnosticsHtmlReport.Prop(p, "configurationFindings"), ["severity", "code", "message"]);
        writer.SubHeading(text["EmbeddingProfiles"]);
        writer.Table(DiagnosticsHtmlReport.Prop(p, "embeddingProfiles"), ["id", "provider", "model", "dimensions", "enabled", "isDefault", "hasEndpoint"]);
        writer.SubHeading(text["SystemSettings"]);
        writer.Object(DiagnosticsHtmlReport.Prop(p, "systemSettings"));
        writer.SubHeading(text["MonitoringSettings"]);
        writer.Object(DiagnosticsHtmlReport.Prop(p, "monitoringSettings"));

        writer.Heading(text["DatabaseStorage"]);
        var disk = DiagnosticsHtmlReport.Prop(DiagnosticsHtmlReport.Prop(p, "resources"), "disk");
        writer.Facts([
            (text["Database"], DiagnosticsHtmlReport.Str(database, "databaseProvider")),
            (text["Reachable"], DiagnosticsHtmlReport.YesNo(text, DiagnosticsHtmlReport.Prop(database, "reachable"))),
            (text["DatabaseSize"], text.Bytes(DiagnosticsHtmlReport.Num(database, "databaseSizeBytes"))),
            (text["Storage"], DiagnosticsHtmlReport.Str(database, "storageDescription")),
            (text["DataVolume"], disk.ValueKind == JsonValueKind.Object
                ? $"{text.Bytes(DiagnosticsHtmlReport.Num(disk, "freeBytes"))} / {text.Bytes(DiagnosticsHtmlReport.Num(disk, "totalBytes"))}" : "–"),
        ]);

        writer.Heading(text["Indexing"]);
        if (DiagnosticsHtmlReport.Count(DiagnosticsHtmlReport.Prop(p, "projects")) == 0) writer.Note(text["NoProjects"]);
        else writer.Table(DiagnosticsHtmlReport.Prop(p, "projects"), ["id", "enabled", "documents", "chunks", "embeddedChunks", "runsLast30Days", "filesFailedLast30Days"]);
        writer.SubHeading(text["RecentRuns"]);
        if (data.Runs.Count == 0) writer.Note(text["NoRuns"]);
        else writer.Rows(data.RunColumns, data.Runs.Take(25).ToList(), ["queued_at", "project", "status", "trigger", "duration_s", "files_discovered", "files_failed"]);

        writer.Heading(text["Alerts"]);
        if (DiagnosticsHtmlReport.Count(DiagnosticsHtmlReport.Prop(p, "openNotifications")) == 0) writer.Note(text["NoAlerts"]);
        else writer.Table(DiagnosticsHtmlReport.Prop(p, "openNotifications"), ["severity", "kind", "title", "projectId", "updatedAt", "occurrences"]);

        writer.Heading(text["Resources"]);
        var resources = DiagnosticsHtmlReport.Prop(p, "resources");
        if (resources.ValueKind == JsonValueKind.Object)
        {
            writer.SubHeading(text["Current"]);
            writer.Facts([
                (text["Cpu"], DiagnosticsHtmlReport.Percent(text, DiagnosticsHtmlReport.Num(DiagnosticsHtmlReport.Prop(resources, "cpu"), "hostPercent"))),
                (text["ProcessCpu"], DiagnosticsHtmlReport.Percent(text, DiagnosticsHtmlReport.Num(DiagnosticsHtmlReport.Prop(resources, "cpu"), "processPercent"))),
                (text["Memory"], DiagnosticsHtmlReport.Percent(text, DiagnosticsHtmlReport.Num(DiagnosticsHtmlReport.Prop(resources, "memory"), "hostUsedPercent"))),
                (text["DiskActive"], DiagnosticsHtmlReport.Percent(text, DiagnosticsHtmlReport.Num(resources, "diskActivePercent"))),
                (text["Gpu"], DiagnosticsHtmlReport.Percent(text, DiagnosticsHtmlReport.Num(resources, "gpuUtilizationPercent"))),
            ]);
        }
        var series = DiagnosticsHtmlReport.Prop(DiagnosticsHtmlReport.Prop(p, "resourceSummary"), "series");
        if (DiagnosticsHtmlReport.Count(series) == 0) writer.Note(text["NoHistory"]);
        else
        {
            writer.Note(text["ChartsHint"]);
            foreach (var s in series.EnumerateArray()) writer.Chart(s);
        }

        writer.Heading(text["AiRuntime"]);
        writer.SubHeading(text["Gpus"]);
        var gpus = DiagnosticsHtmlReport.Prop(resources, "gpus");
        if (DiagnosticsHtmlReport.Count(gpus) == 0) writer.Note(text["NoGpus"]);
        else writer.Table(gpus, GpuColumns);
        var ai = DiagnosticsHtmlReport.Prop(p, "aiRuntime");
        if (ai.ValueKind != JsonValueKind.Object) writer.Note(text["NoAiRuntime"]);
        else
        {
            writer.Object(ai, skip: "models");
            writer.SubHeading(text["Models"]);
            writer.Table(DiagnosticsHtmlReport.Prop(ai, "models"), ["ref", "provider", "state", "backend", "device", "gpuLayers", "lastError"]);
        }

        writer.Heading(text["Plugins"]);
        var plugins = DiagnosticsHtmlReport.Prop(p, "plugins");
        if (plugins.ValueKind != JsonValueKind.Object) writer.Note(text["NoAiRuntime"]);
        else
        {
            writer.Object(plugins, skip: "items");
            if (DiagnosticsHtmlReport.Count(DiagnosticsHtmlReport.Prop(plugins, "items")) == 0) writer.Note(text["NoPlugins"]);
            else writer.Table(DiagnosticsHtmlReport.Prop(plugins, "items"), ["pluginId", "version", "status", "publisher", "contributions"]);
        }

        writer.Heading(text["RecentErrors"]);
        if (data.RecentErrors.Count == 0) writer.Note(text["NoErrors"]);
        else
        {
            const int shown = 50;
            if (data.RecentErrors.Count > shown) writer.Note(text.Format("ErrorsShown", shown, data.RecentErrors.Count));
            writer.Rows(data.ErrorColumns, data.RecentErrors.Take(shown).ToList(), ["timestamp", "project", "stage", "path", "message"]);
        }
        return document;
    }

    private static Section AddSection(Document document, DiagnosticsReportText text, DiagnosticsData data)
    {
        var section = document.AddSection();
        var setup = section.PageSetup;
        setup.Orientation = Orientation.Portrait;
        setup.PageWidth = Unit.FromPoint(PageWidth);
        setup.PageHeight = Unit.FromPoint(PageHeight);
        setup.LeftMargin = setup.RightMargin = Unit.FromPoint(SideMargin);
        setup.TopMargin = Unit.FromPoint(64);
        setup.BottomMargin = Unit.FromPoint(54);
        setup.HeaderDistance = Unit.FromPoint(24);
        setup.FooterDistance = Unit.FromPoint(22);

        var header = section.Headers.Primary.AddParagraph();
        header.Format.Borders.Bottom.Width = 1;
        header.Format.Borders.Bottom.Color = Accent;
        header.Format.Borders.DistanceFromBottom = 4;
        header.Format.Alignment = text.RightToLeft ? ParagraphAlignment.Right : ParagraphAlignment.Left;
        var brand = header.AddFormattedText("ContextIndex  ", TextFormat.Bold);
        brand.Color = Accent;
        brand.Size = 10;
        var title = header.AddFormattedText();
        title.Size = 8.5;
        title.Color = Muted;
        foreach (var run in ReportText.Runs(text["Title"])) AddRun(title, run);

        var footer = section.Footers.Primary.AddParagraph();
        footer.Format.Font.Size = 7.5;
        footer.Format.Font.Color = Muted;
        footer.Format.Alignment = ParagraphAlignment.Center;
        footer.AddText(data.GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC · ");
        footer.AddPageField();
        footer.AddText(" / ");
        footer.AddNumPagesField();
        return section;
    }

    private static void AddRun(FormattedText formatted, TextRun run)
    {
        if (run.Arabic) formatted.AddFormattedText(run.Text).FontName = EmbeddedFontResolver.ArabicFamilyName;
        else formatted.AddText(run.Text);
    }

    /// <summary>
    /// Lines of <paramref name="text"/> that fit <paramref name="width"/>: Arabic text is broken at spaces in logical order (each
    /// line is then shaped and reordered on its own); other text is split where a word would overflow (MigraDoc wraps the rest).
    /// </summary>
    internal static IReadOnlyList<string> Lines(string text, double width, double size, bool bold)
    {
        if (!ReportText.ContainsArabic(text)) return PdfReportComposer.Wrap(text, width, size, bold);
        var lines = new List<string>();
        foreach (var paragraph in text.Split('\n'))
        {
            var current = "";
            foreach (var word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && PdfReportComposer.Measure(candidate, size, bold) > width)
                {
                    lines.Add(current);
                    current = word;
                }
                else current = candidate;
            }
            lines.Add(current);
        }
        return lines;
    }

    /// <summary>Writes the report into one section in the reading direction of the UI language.</summary>
    private sealed class Writer(DiagnosticsReportText text, Section section)
    {
        private ParagraphAlignment Start => text.RightToLeft ? ParagraphAlignment.Right : ParagraphAlignment.Left;

        private void Fill(Paragraph paragraph, string value, double width, double size, bool bold)
        {
            var first = true;
            foreach (var line in Lines(value, width, size, bold))
            {
                if (!first) paragraph.AddLineBreak();
                first = false;
                foreach (var run in ReportText.Runs(line))
                {
                    if (run.Arabic) paragraph.AddFormattedText(run.Text).FontName = EmbeddedFontResolver.ArabicFamilyName;
                    else paragraph.AddText(run.Text);
                }
            }
        }

        public void Paragraph(string value, double size, bool bold = false, Color? color = null, double spaceAfter = 4)
        {
            var paragraph = section.AddParagraph();
            paragraph.Format.Alignment = Start;
            paragraph.Format.Font.Size = size;
            paragraph.Format.Font.Bold = bold;
            if (color is { } c) paragraph.Format.Font.Color = c;
            paragraph.Format.SpaceAfter = spaceAfter;
            Fill(paragraph, value, ContentWidth, size, bold);
        }

        public void Heading(string value)
        {
            var paragraph = section.AddParagraph();
            paragraph.Format.Alignment = Start;
            paragraph.Format.Font.Size = 12.5;
            paragraph.Format.Font.Bold = true;
            paragraph.Format.SpaceBefore = 14;
            paragraph.Format.SpaceAfter = 6;
            paragraph.Format.KeepWithNext = true;
            paragraph.Format.Borders.Bottom.Width = 0.75;
            paragraph.Format.Borders.Bottom.Color = Accent;
            paragraph.Format.Borders.DistanceFromBottom = 3;
            Fill(paragraph, value, ContentWidth, 12.5, true);
        }

        public void SubHeading(string value)
        {
            var paragraph = section.AddParagraph();
            paragraph.Format.Alignment = Start;
            paragraph.Format.Font.Size = 10;
            paragraph.Format.Font.Bold = true;
            paragraph.Format.SpaceBefore = 8;
            paragraph.Format.SpaceAfter = 3;
            paragraph.Format.KeepWithNext = true;
            Fill(paragraph, value, ContentWidth, 10, true);
        }

        public void Note(string value) => Paragraph(value, 8.5, color: Muted);

        public void Facts(IReadOnlyList<(string Label, string Value)> facts) =>
            Grid([text["Name"], text["Value"]], facts.Select(f => new[] { f.Label, f.Value }).ToList(), [0.35, 0.65]);

        public void Object(JsonElement value, string? skip = null)
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                Note("–");
                return;
            }
            Grid([text["Name"], text["Value"]], value.EnumerateObject().Where(p => p.Name != skip)
                .Select(p => new[] { p.Name, DiagnosticsHtmlReport.Value(p.Value, text.Culture) }).ToList(), [0.38, 0.62]);
        }

        public void Table(JsonElement array, IReadOnlyList<string>? columns)
        {
            if (DiagnosticsHtmlReport.Count(array) == 0)
            {
                Note("–");
                return;
            }
            var names = DiagnosticsHtmlReport.Columns(array, columns).Take(MaxColumns).ToList();
            Grid(names, array.EnumerateArray().Take(300)
                .Select(row => names.Select(n => DiagnosticsHtmlReport.Value(DiagnosticsHtmlReport.Prop(row, n), text.Culture)).ToArray()).ToList(), null);
        }

        public void Rows(IReadOnlyList<string> columns, IReadOnlyList<object?[]> rows, IReadOnlyList<string> shown)
        {
            var indexes = shown.Select(c => columns.ToList().IndexOf(c)).Where(i => i >= 0).ToList();
            Grid(indexes.Select(i => columns[i]).ToList(),
                rows.Select(r => indexes.Select(i => i < r.Length ? DiagnosticsHtmlReport.Cell(r[i], text) : "").ToArray()).ToList(), null);
        }

        /// <summary>A zebra table; columns run right to left in an RTL report. Widths: given fractions, else by content length.</summary>
        private void Grid(IReadOnlyList<string> header, IReadOnlyList<string[]> rows, IReadOnlyList<double>? fractions)
        {
            if (header.Count == 0) return;
            var weights = fractions?.ToList() ?? Enumerable.Range(0, header.Count)
                .Select(i => Math.Clamp(rows.Take(50).Select(r => i < r.Length ? r[i].Length : 0).DefaultIfEmpty(0).Max() + 4.0, 6, 48)).ToList();
            var total = weights.Sum();
            var widths = weights.Select(w => ContentWidth * w / total).ToList();
            var order = Enumerable.Range(0, header.Count).ToList();
            if (text.RightToLeft) order.Reverse();
            var table = section.AddTable();
            table.Borders.Visible = false;
            table.Format.Font.Size = TableSize;
            table.LeftPadding = table.RightPadding = Unit.FromPoint(CellPadding);
            table.TopPadding = table.BottomPadding = Unit.FromPoint(2);
            foreach (var i in order) table.AddColumn(Unit.FromPoint(widths[i]));
            var head = table.AddRow();
            head.HeadingFormat = true;
            head.Shading.Color = AccentSoft;
            head.Format.Font.Bold = true;
            for (var c = 0; c < order.Count; c++) Cell(head.Cells[c], header[order[c]], widths[order[c]], bold: true);
            for (var r = 0; r < rows.Count; r++)
            {
                var row = table.AddRow();
                if (r % 2 == 1) row.Shading.Color = Zebra;
                row.Borders.Bottom.Width = 0.25;
                row.Borders.Bottom.Color = Line;
                for (var c = 0; c < order.Count; c++) Cell(row.Cells[c], order[c] < rows[r].Length ? rows[r][order[c]] : "", widths[order[c]], bold: false);
            }
            section.AddParagraph().Format.SpaceAfter = 4;
        }

        private void Cell(Cell cell, string value, double width, bool bold)
        {
            var paragraph = cell.AddParagraph();
            paragraph.Format.Alignment = Start;
            // Long values (hashes, messages) are capped: the ZIP keeps the full text.
            if (value.Length > 600) value = value[..600] + "…";
            Fill(paragraph, value, Math.Max(10, width - 2 * CellPadding - 1), TableSize, bold);
        }

        /// <summary>A line chart of the hourly averages and maxima.</summary>
        public void Chart(JsonElement series)
        {
            var metric = DiagnosticsHtmlReport.Str(series, "metric");
            var points = DiagnosticsHtmlReport.Points(series);
            if (points.Count == 0) return;
            SubHeading(DiagnosticsHtmlReport.MetricLabel(text, metric));
            var summary = $"{text["Average"]} {points.Average(x => x.Average).ToString("0.#", text.Culture)} · {text["Maximum"]} {points.Max(x => x.Max).ToString("0.#", text.Culture)}";
            // A line needs two points (a fresh installation has one hour of history).
            if (points.Count < 2)
            {
                Note(summary);
                return;
            }
            var chart = new Chart(ChartType.Line)
            {
                Width = Unit.FromPoint(ContentWidth),
                Height = Unit.FromPoint(120),
            };
            chart.Format.Font.Size = 6.5;
            chart.Format.Font.Name = EmbeddedFontResolver.FamilyName;
            var average = chart.SeriesCollection.AddSeries();
            average.Name = text["Average"];
            average.LineFormat.Color = Accent;
            average.LineFormat.Width = 1.2;
            average.MarkerStyle = MarkerStyle.None;
            average.Add(points.Select(x => Math.Round(x.Average, 1)).ToArray());
            var max = chart.SeriesCollection.AddSeries();
            max.Name = text["Maximum"];
            max.LineFormat.Color = Muted;
            max.LineFormat.Width = 0.6;
            max.MarkerStyle = MarkerStyle.None;
            max.Add(points.Select(x => Math.Round(x.Max, 1)).ToArray());
            var labels = chart.XValues.AddXSeries();
            var step = Math.Max(1, points.Count / 6);
            for (var i = 0; i < points.Count; i++)
                labels.Add(i % step == 0 ? DateTimeOffset.FromUnixTimeSeconds(points[i].Time).UtcDateTime.ToString("d", text.Culture) : "");
            chart.XAxis.MajorTickMark = TickMarkType.None;
            chart.YAxis.MajorTickMark = TickMarkType.Outside;
            chart.YAxis.HasMajorGridlines = true;
            chart.YAxis.MajorGridlines.LineFormat.Color = Line;
            chart.YAxis.MinimumScale = 0;
            if (metric != SystemResources.ResourceMetrics.TemperatureMaxCelsius) chart.YAxis.MaximumScale = 100;
            chart.PlotArea.LineFormat.Color = Line;
            chart.RightArea.AddLegend();
            section.Add(chart);
            Note(summary);
        }
    }
}
