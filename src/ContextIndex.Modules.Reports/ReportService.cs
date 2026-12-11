// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Net;
using System.Text;
using ContextIndex.Core.Security;
using ContextIndex.Core.Usage;
using PdfSharp.Fonts;

namespace ContextIndex.Modules.Reports;

/// <summary>Generates HTML and PDF reports from the live statistics (no placeholder data).</summary>
/// <remarks><paramref name="featureUsage"/>: counts <c>report.html</c> / <c>report.pdf</c> for the anonymous usage statistics (optional).</remarks>
public sealed class ReportService(StatisticsService statistics, FeatureUsageCounters? featureUsage = null)
{
    private const string Css = """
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
        """;

    /// <summary>The style sheet of the HTML report as rendered (LF line endings, the form browsers hash).</summary>
    private static readonly string StyleSheet = ContentSecurityPolicyHash.WithLfLineEndings(Css);

    /// <summary>
    /// The policy the HTML report is served with: nothing but its own style sheet (allowed by hash) and data: images, in a sandbox
    /// (no scripts, no same-origin access).
    /// </summary>
    public static string HtmlContentSecurityPolicy { get; } =
        $"default-src 'none'; style-src {ContentSecurityPolicyHash.Sha256(StyleSheet)}; img-src data:; sandbox";

    public async Task<string> BuildHtmlAsync(AccessScope scope, string? projectId, int periodDays, CancellationToken cancellationToken)
    {
        var s = await statistics.GetAsync(scope, projectId, periodDays, cancellationToken);
        featureUsage?.Count(FeatureUsageKeys.Feature, "report.html");
        var sb = new StringBuilder();
        static string E(object? value) => WebUtility.HtmlEncode(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
        static string N(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
        sb.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.Append("<title>ContextIndex report</title><style>").Append(StyleSheet);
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
        featureUsage?.Count(FeatureUsageKeys.Feature, "report.pdf");
        return RenderPdf(s, projectId);
    }

    /// <summary>Renders the PDF report of already collected statistics (<paramref name="projectId"/>: the scope shown, null = all accessible projects).</summary>
    public static byte[] RenderPdf(DashboardStatistics statistics, string? projectId) =>
        PdfReportComposer.Render(PdfReportComposer.Compose(statistics, projectId));
}

/// <summary>
/// Serves the bundled Noto Sans fonts (SIL OFL 1.1) so PDFs render identically on every OS: Noto Sans for Latin, Greek and
/// Cyrillic, Noto Sans Arabic (regular; bold is simulated) for Arabic text.
/// </summary>
public sealed class EmbeddedFontResolver : IFontResolver
{
    public const string FamilyName = "Noto Sans";
    public const string ArabicFamilyName = "Noto Sans Arabic";

    public FontResolverInfo? ResolveTypeface(string familyName, bool bold, bool italic) =>
        string.Equals(familyName, ArabicFamilyName, StringComparison.OrdinalIgnoreCase)
            ? new FontResolverInfo("NotoSansArabic-Regular", bold, italic)
            : new FontResolverInfo(bold ? "NotoSans-Bold" : "NotoSans-Regular", false, italic);

    public byte[]? GetFont(string faceName)
    {
        var assembly = typeof(EmbeddedFontResolver).Assembly;
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("." + faceName + ".ttf", StringComparison.Ordinal));
        if (resource is null) return null;
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
