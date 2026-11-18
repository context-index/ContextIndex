using System.Globalization;
using System.Net;
using System.Text;
using ContextIndex.Core.Security;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using PdfSharp.Fonts;

namespace ContextIndex.Modules.Reports;

/// <summary>Generates HTML and PDF reports from the live statistics (no placeholder data).</summary>
public sealed class ReportService(StatisticsService statistics)
{
    private static readonly Lock FontLock = new();
    private static bool fontsRegistered;

    public async Task<string> BuildHtmlAsync(AccessScope scope, string? projectId, int periodDays, CancellationToken cancellationToken)
    {
        var s = await statistics.GetAsync(scope, projectId, periodDays, cancellationToken);
        var sb = new StringBuilder();
        static string E(object? value) => WebUtility.HtmlEncode(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
        static string N(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
        sb.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append("<title>ContextIndex report</title><style>");
        sb.Append("""
            :root{--fg:#1d2433;--muted:#5b6475;--line:#e3e7ee;--accent:#1f6feb;--bg:#fff}
            @media (prefers-color-scheme:dark){:root{--fg:#e6e9ef;--muted:#9aa3b2;--line:#2c3443;--accent:#58a6ff;--bg:#0f141c}}
            body{font:15px/1.5 system-ui,-apple-system,"Segoe UI",sans-serif;color:var(--fg);background:var(--bg);max-width:1100px;margin:32px auto;padding:0 20px}
            h1{margin:0 0 4px;font-size:28px}h2{margin:32px 0 12px;font-size:19px;border-bottom:1px solid var(--line);padding-bottom:6px}
            .muted{color:var(--muted)}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:12px;margin-top:18px}
            .card{border:1px solid var(--line);border-radius:10px;padding:14px}.card b{display:block;font-size:24px}
            table{width:100%;border-collapse:collapse;font-size:14px}th,td{text-align:left;padding:8px 10px;border-bottom:1px solid var(--line)}
            th{color:var(--muted);font-weight:600}td.n,th.n{text-align:right;font-variant-numeric:tabular-nums}
            .two{display:grid;grid-template-columns:1fr 1fr;gap:24px}@media(max-width:760px){.two{grid-template-columns:1fr}}
            @media print{body{margin:0}.card{break-inside:avoid}}
            """);
        sb.Append("</style></head><body>");
        sb.Append("<h1>ContextIndex knowledge report</h1>");
        sb.Append("<div class=\"muted\">Generated ").Append(E(s.GeneratedAt.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)))
          .Append(" · period: last ").Append(s.PeriodDays).Append(" days · scope: ").Append(E(projectId ?? "all accessible projects")).Append("</div>");
        sb.Append("<div class=\"grid\">");
        void Card(string label, string value) => sb.Append("<div class=\"card\"><span class=\"muted\">").Append(E(label)).Append("</span><b>").Append(E(value)).Append("</b></div>");
        Card("Projects", N(s.Projects));
        Card("Files indexed", N(s.Documents));
        Card("Markdown documents", N(s.MarkdownDocuments));
        Card("Source-code files", N(s.SourceCodeFiles));
        Card("Entities", N(s.Entities));
        Card("Relationships", N(s.Relations));
        Card("Embedded chunks", $"{N(s.EmbeddedChunks)} / {N(s.Chunks)}");
        Card("Search requests", N(s.SearchRequests));
        Card("Search p95", $"{s.SearchP95Ms:0} ms");
        Card("MCP requests", N(s.McpRequests));
        Card("Indexing failures", N(s.FailedRunsInPeriod));
        Card("Storage", s.DatabaseSizeBytes is { } bytes ? $"{bytes / 1024d / 1024d:0.0} MB" : s.StorageProvider);
        sb.Append("</div>");

        sb.Append("<h2>Projects</h2><table><thead><tr><th>Project</th><th class=\"n\">Files</th><th class=\"n\">Markdown</th><th class=\"n\">Code</th><th class=\"n\">Entities</th><th class=\"n\">Relations</th><th class=\"n\">Unresolved</th><th class=\"n\">Embeddings</th><th>Last successful index</th><th>Last run</th><th class=\"n\">File errors</th></tr></thead><tbody>");
        foreach (var p in s.PerProject)
        {
            sb.Append("<tr><td>").Append(E(p.Name)).Append(" <span class=\"muted\">(").Append(E(p.ProjectId)).Append(")</span></td>")
              .Append("<td class=\"n\">").Append(N(p.Documents)).Append("</td><td class=\"n\">").Append(N(p.MarkdownDocuments))
              .Append("</td><td class=\"n\">").Append(N(p.SourceCodeFiles)).Append("</td><td class=\"n\">").Append(N(p.Entities))
              .Append("</td><td class=\"n\">").Append(N(p.Relations)).Append("</td><td class=\"n\">").Append(N(p.UnresolvedRelations))
              .Append("</td><td class=\"n\">").Append(E(p.EmbeddingCoverage.ToString("0.0", CultureInfo.InvariantCulture))).Append(" %</td><td>")
              .Append(E(p.LastSuccessfulIndex?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "never")).Append("</td><td>")
              .Append(E(p.LastRunStatus ?? "–")).Append("</td><td class=\"n\">").Append(N(p.FileErrors)).Append("</td></tr>");
        }
        if (s.PerProject.Count == 0) sb.Append("<tr><td colspan=\"11\" class=\"muted\">No projects.</td></tr>");
        sb.Append("</tbody></table>");

        void CountTable(string title, IReadOnlyList<CountItem> items)
        {
            sb.Append("<div><h2>").Append(E(title)).Append("</h2><table><tbody>");
            foreach (var item in items.Take(25)) sb.Append("<tr><td>").Append(E(item.Name)).Append("</td><td class=\"n\">").Append(N(item.Count)).Append("</td></tr>");
            if (items.Count == 0) sb.Append("<tr><td class=\"muted\">No data.</td></tr>");
            sb.Append("</tbody></table></div>");
        }
        sb.Append("<div class=\"two\">");
        CountTable("Documents by type", s.DocumentsByKind);
        CountTable("Entities by kind", s.EntitiesByKind);
        CountTable("Relationships by certainty", s.RelationsByCertainty);
        CountTable("Indexing runs by status", s.RunsByStatus);
        CountTable("MCP tool usage", s.McpByOperation);
        CountTable("Requests by channel", s.RequestsByChannel);
        sb.Append("</div>");
        sb.Append("<p class=\"muted\">Relationship certainty: verified = proven by a parser/compiler; documented = stated in documentation; inferred = potential, name-based. ")
          .Append("Storage: ").Append(E(s.StorageDescription)).Append(".</p></body></html>");
        return sb.ToString();
    }

    public async Task<byte[]> BuildPdfAsync(AccessScope scope, string? projectId, int periodDays, CancellationToken cancellationToken)
    {
        var s = await statistics.GetAsync(scope, projectId, periodDays, cancellationToken);
        EnsureFonts();
        var document = new Document();
        document.Info.Title = "ContextIndex knowledge report";
        document.Info.Author = "ContextIndex";
        var style = document.Styles[StyleNames.Normal]!;
        style.Font.Name = EmbeddedFontResolver.FamilyName;
        style.Font.Size = 9.5;
        var section = document.AddSection();
        section.PageSetup = document.DefaultPageSetup.Clone();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.Orientation = Orientation.Landscape;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = Unit.FromCentimeter(1.6);
        section.PageSetup.TopMargin = section.PageSetup.BottomMargin = Unit.FromCentimeter(1.5);
        var footer = section.Footers.Primary.AddParagraph();
        footer.AddText("ContextIndex · page ");
        footer.AddPageField();
        footer.Format.Font.Size = 8;
        footer.Format.Alignment = ParagraphAlignment.Right;

        var title = section.AddParagraph("ContextIndex knowledge report");
        title.Format.Font.Size = 20;
        title.Format.Font.Bold = true;
        var subtitle = section.AddParagraph($"Generated {s.GeneratedAt:yyyy-MM-dd HH:mm} UTC · last {s.PeriodDays} days · scope: {projectId ?? "all accessible projects"}");
        subtitle.Format.Font.Color = Colors.Gray;
        subtitle.Format.SpaceAfter = Unit.FromPoint(10);

        var summary = new (string, string)[]
        {
            ("Projects", Num(s.Projects)), ("Files indexed", Num(s.Documents)), ("Markdown documents", Num(s.MarkdownDocuments)),
            ("Source-code files", Num(s.SourceCodeFiles)), ("Entities", Num(s.Entities)), ("Relationships", Num(s.Relations)),
            ("Unresolved relationships", Num(s.UnresolvedRelations)), ("Embedded chunks", $"{Num(s.EmbeddedChunks)} / {Num(s.Chunks)}"),
            ("Search requests", Num(s.SearchRequests)), ("Search average / p95", $"{s.SearchAverageMs:0} ms / {s.SearchP95Ms:0} ms"),
            ("MCP requests", Num(s.McpRequests)), ("Indexing runs (failed)", $"{s.RunsInPeriod} ({s.FailedRunsInPeriod})"),
            ("Last successful index", s.LastSuccessfulIndex?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "never"),
            ("Storage", s.DatabaseSizeBytes is { } b ? $"{s.StorageProvider}, {b / 1024d / 1024d:0.0} MB" : s.StorageProvider),
        };
        Heading(section, "Summary");
        var summaryTable = Table(section, [6, 6, 6, 6]);
        for (var i = 0; i < summary.Length; i += 2)
        {
            var row = summaryTable.AddRow();
            row.Cells[0].AddParagraph(summary[i].Item1).Format.Font.Color = Colors.Gray;
            row.Cells[1].AddParagraph(summary[i].Item2).Format.Font.Bold = true;
            if (i + 1 < summary.Length)
            {
                row.Cells[2].AddParagraph(summary[i + 1].Item1).Format.Font.Color = Colors.Gray;
                row.Cells[3].AddParagraph(summary[i + 1].Item2).Format.Font.Bold = true;
            }
        }

        Heading(section, "Projects");
        var projects = Table(section, [5.2, 2, 2, 2, 2, 2, 2, 2.2, 3.3, 2.6]);
        Header(projects, "Project", "Files", "Markdown", "Code", "Entities", "Relations", "Unresolved", "Embedded", "Last success", "Last run");
        foreach (var p in s.PerProject)
        {
            var row = projects.AddRow();
            row.Cells[0].AddParagraph($"{p.Name} ({p.ProjectId})");
            row.Cells[1].AddParagraph(Num(p.Documents));
            row.Cells[2].AddParagraph(Num(p.MarkdownDocuments));
            row.Cells[3].AddParagraph(Num(p.SourceCodeFiles));
            row.Cells[4].AddParagraph(Num(p.Entities));
            row.Cells[5].AddParagraph(Num(p.Relations));
            row.Cells[6].AddParagraph(Num(p.UnresolvedRelations));
            row.Cells[7].AddParagraph($"{p.EmbeddingCoverage:0.0} %");
            row.Cells[8].AddParagraph(p.LastSuccessfulIndex?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "never");
            row.Cells[9].AddParagraph(p.LastRunStatus ?? "–");
            for (var c = 1; c <= 7; c++) row.Cells[c].Format.Alignment = ParagraphAlignment.Right;
        }
        if (s.PerProject.Count == 0) projects.AddRow().Cells[0].AddParagraph("No projects.");

        void Counts(string heading, IReadOnlyList<CountItem> items)
        {
            Heading(section, heading);
            var table = Table(section, [10, 4]);
            foreach (var item in items.Take(20))
            {
                var row = table.AddRow();
                row.Cells[0].AddParagraph(item.Name);
                row.Cells[1].AddParagraph(Num(item.Count)).Format.Alignment = ParagraphAlignment.Right;
            }
            if (items.Count == 0) table.AddRow().Cells[0].AddParagraph("No data.");
        }
        Counts("Documents by type", s.DocumentsByKind);
        Counts("Entities by kind", s.EntitiesByKind);
        Counts("Relationships by certainty", s.RelationsByCertainty);
        Counts("MCP tool usage", s.McpByOperation);
        var note = section.AddParagraph("Certainty: verified = proven by a parser/compiler; documented = stated in documentation; inferred = potential, name-based.");
        note.Format.SpaceBefore = Unit.FromPoint(12);
        note.Format.Font.Color = Colors.Gray;

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, false);
        return stream.ToArray();
    }

    private static string Num(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static void Heading(Section section, string text)
    {
        var p = section.AddParagraph(text);
        p.Format.Font.Size = 13;
        p.Format.Font.Bold = true;
        p.Format.SpaceBefore = Unit.FromPoint(14);
        p.Format.SpaceAfter = Unit.FromPoint(6);
    }

    private static Table Table(Section section, double[] widthsCm)
    {
        var table = section.AddTable();
        table.Borders.Bottom.Width = 0.5;
        table.Borders.Color = new Color(220, 224, 232);
        table.TopPadding = table.BottomPadding = Unit.FromPoint(2.5);
        foreach (var w in widthsCm) table.AddColumn(Unit.FromCentimeter(w));
        return table;
    }

    private static void Header(Table table, params string[] titles)
    {
        var row = table.AddRow();
        row.HeadingFormat = true;
        row.Format.Font.Bold = true;
        row.Shading.Color = new Color(240, 243, 248);
        for (var i = 0; i < titles.Length; i++) row.Cells[i].AddParagraph(titles[i]);
    }

    private static void EnsureFonts()
    {
        lock (FontLock)
        {
            if (fontsRegistered) return;
            if (GlobalFontSettings.FontResolver is null) GlobalFontSettings.FontResolver = new EmbeddedFontResolver();
            fontsRegistered = true;
        }
    }
}

/// <summary>Serves the bundled Noto Sans fonts (SIL OFL 1.1) so PDFs render identically on every OS, including non-Latin text.</summary>
public sealed class EmbeddedFontResolver : IFontResolver
{
    public const string FamilyName = "Noto Sans";

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
        new(bold ? "NotoSans-Bold" : "NotoSans-Regular", false, italic);

    public byte[]? GetFont(string faceName)
    {
        var assembly = typeof(EmbeddedFontResolver).Assembly;
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith(faceName + ".ttf", StringComparison.Ordinal));
        if (resource is null) return null;
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
