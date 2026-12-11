// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Projects;
using ContextIndex.Modules.Reports;
using Microsoft.Extensions.DependencyInjection;
using PdfSharp.Pdf.IO;

namespace ContextIndex.IntegrationTests.Reports;

/// <summary>The HTML and PDF summary reports carry the real indexed counts and usage figures.</summary>
public sealed class ReportTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Card(string label, string value) =>
        $"<div class=\"card\"><span class=\"muted\">{label}</span><b>{value}</b></div>";

    private static async Task<TestEnvironment> CreateAsync()
    {
        var env = await TestEnvironment.CreateAsync();
        var docs = env.CopyExamples("legacy-docs");
        var shop = TestPaths.CopyExamples("shop-system", Path.Combine(env.Root, "sources", "shop-system"));
        await env.CreateProjectAsync("legacy", ("docs", docs, SourceKind.Documentation));
        await env.CreateProjectAsync("shop-db", ("schema", Path.Combine(shop, "database"), SourceKind.Code));
        await env.WithScopeAsync(async sp =>
        {
            var projects = sp.GetRequiredService<ProjectService>();
            var p = (await projects.GetAsync(TestEnvironment.Admin, "shop-db"))!;
            p.Name = "Shop <DB> & Co";
            await projects.UpdateAsync(TestEnvironment.Admin, p);
            return 0;
        });
        await env.IndexAsync("legacy");
        await env.IndexAsync("shop-db");
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IReportsDb>();
            for (var i = 0; i < 3; i++) db.UsageEvents.Add(new UsageEvent { Channel = "api", Operation = "search", ProjectId = "legacy", DurationMs = 10 * (i + 1) });
            for (var i = 0; i < 2; i++) db.UsageEvents.Add(new UsageEvent { Channel = "mcp", Operation = "tool:search_knowledge", ProjectId = "legacy", DurationMs = 5 });
            db.UsageEvents.Add(new UsageEvent { Channel = "api", Operation = "search", ProjectId = "legacy", DurationMs = 1, Timestamp = DateTimeOffset.UtcNow.AddDays(-90) });
            return await db.SaveChangesAsync(Ct);
        });
        return env;
    }

    [Fact]
    public async Task Html_report_contains_the_real_counts()
    {
        await using var env = await CreateAsync();
        var (stats, html) = await env.WithScopeAsync(async sp =>
            (await sp.GetRequiredService<StatisticsService>().GetAsync(TestEnvironment.Admin, null, 30, Ct),
             await sp.GetRequiredService<ReportService>().BuildHtmlAsync(TestEnvironment.Admin, null, 30, Ct)));

        // The statistics reflect the index …
        Assert.Equal(2, stats.Projects);
        Assert.Equal(4, stats.Documents);
        Assert.Equal(3, stats.MarkdownDocuments);
        Assert.Equal(1, stats.SourceCodeFiles);
        Assert.True(stats.Entities > 10);
        Assert.True(stats.Relations > 0);
        Assert.True(stats.Chunks > 0);
        Assert.Equal(stats.Chunks, stats.EmbeddedChunks);
        Assert.Equal(3, stats.SearchRequests); // the 90-day-old event is outside the period
        Assert.Equal(2, stats.McpRequests);
        Assert.Equal(0, stats.FailedRunsInPeriod);

        // … and the HTML shows exactly those numbers.
        static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);
        Assert.StartsWith("<!doctype html>", html);
        Assert.Contains(Card("Projects", "2"), html);
        Assert.Contains(Card("Files indexed", "4"), html);
        Assert.Contains(Card("Markdown documents", "3"), html);
        Assert.Contains(Card("Source-code files", "1"), html);
        Assert.Contains(Card("Entities", N(stats.Entities)), html);
        Assert.Contains(Card("Relationships", N(stats.Relations)), html);
        Assert.Contains(Card("Embedded chunks", $"{N(stats.EmbeddedChunks)} / {N(stats.Chunks)}"), html);
        Assert.Contains(Card("Search requests", "3"), html);
        Assert.Contains(Card("MCP requests", "2"), html);
        Assert.Contains(Card("Indexing failures", "0"), html);
        var legacy = stats.PerProject.Single(p => p.ProjectId == "legacy");
        Assert.Contains($"<td class=\"n\">{N(legacy.Documents)}</td><td class=\"n\">{N(legacy.MarkdownDocuments)}</td>", html);
        Assert.Contains("100.0 %", html);
        Assert.Contains("Succeeded", html);
        // Project names are HTML-encoded.
        Assert.Contains("Shop &lt;DB&gt; &amp; Co", html);
        Assert.DoesNotContain("Shop <DB>", html);
    }

    [Fact]
    public async Task Reports_are_scoped_to_the_callers_projects()
    {
        await using var env = await CreateAsync();
        var reader = new AccessScope { IsAuthenticated = true, UserId = "r", DisplayName = "r", ReadableProjects = new HashSet<string> { "legacy" } };
        var html = await env.WithScopeAsync(sp => sp.GetRequiredService<ReportService>().BuildHtmlAsync(reader, null, 30, Ct));
        Assert.Contains(Card("Projects", "1"), html);
        Assert.Contains(Card("Files indexed", "3"), html);
        Assert.DoesNotContain("Shop &lt;DB&gt;", html);
        var filtered = await env.WithScopeAsync(sp => sp.GetRequiredService<ReportService>().BuildHtmlAsync(TestEnvironment.Admin, "shop-db", 30, Ct));
        Assert.Contains(Card("Files indexed", "1"), filtered);
        Assert.Contains(Card("Search requests", "0"), filtered); // usage is filtered by project
        await Assert.ThrowsAsync<NotFoundException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<ReportService>().BuildHtmlAsync(reader, "shop-db", 30, Ct)));
    }

    [Fact]
    public async Task Pdf_report_is_a_valid_document()
    {
        await using var env = await CreateAsync();
        var pdf = await env.WithScopeAsync(sp => sp.GetRequiredService<ReportService>().BuildPdfAsync(TestEnvironment.Admin, null, 30, Ct));
        Assert.True(pdf.Length > 1000, $"{pdf.Length} bytes");
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5));
        Assert.Contains("%%EOF", Encoding.ASCII.GetString(pdf, pdf.Length - 32, 32));
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Assert.True(document.PageCount >= 1);
    }

    [Fact]
    public async Task Pdf_report_shows_the_real_counts()
    {
        await using var env = await CreateAsync();
        var (stats, pdf) = await env.WithScopeAsync(async sp =>
            (await sp.GetRequiredService<StatisticsService>().GetAsync(TestEnvironment.Admin, null, 30, Ct),
             await sp.GetRequiredService<ReportService>().BuildPdfAsync(TestEnvironment.Admin, null, 30, Ct)));
        // Collapse the layout (one text run per cell, hyphenation breaks) into a single line.
        var text = System.Text.RegularExpressions.Regex.Replace(PdfText.Extract(pdf), @"\s+", " ").Replace("- ", "-", StringComparison.Ordinal);
        static string N(long v) => v.ToString("N0", CultureInfo.InvariantCulture);

        Assert.Contains("ContextIndex knowledge report", text);
        Assert.Contains("scope: all accessible projects", text);
        Assert.Contains("Projects 2 ", text);
        Assert.Contains("Files indexed 4 ", text);
        Assert.Contains("Markdown documents 3 ", text);
        Assert.Contains("Source-code files 1 ", text);
        Assert.Contains($"Entities {N(stats.Entities)} ", text);
        Assert.Contains($"Relationships {N(stats.Relations)} ", text);
        Assert.Contains($"Unresolved relationships {N(stats.UnresolvedRelations)} ", text);
        Assert.Contains($"Embedded chunks {N(stats.EmbeddedChunks)} / {N(stats.Chunks)} ", text);
        Assert.Contains("Search requests 3 ", text);
        Assert.Contains("MCP requests 2 ", text);
        Assert.Contains("Indexing runs (failed) 2 (0) ", text);
        var legacy = stats.PerProject.Single(p => p.ProjectId == "legacy");
        Assert.Contains($"legacy (legacy) {N(legacy.Documents)} {N(legacy.MarkdownDocuments)} {N(legacy.SourceCodeFiles)} {N(legacy.Entities)} {N(legacy.Relations)} " +
                        $"{N(legacy.UnresolvedRelations)} 100.0 %", text);
        // Project names are written as text (no HTML encoding in the PDF).
        Assert.Contains("Shop <DB> & Co (shop-db) 1 0 1 ", text);
        Assert.Contains("Succeeded", text);
        Assert.Contains("Documents by type markdown 3 sql 1 ", text);
        Assert.Matches(@"MCP tool usage .*search_knowledge 2", text);

        // Scoped report: only the selected project's figures.
        var filtered = await env.WithScopeAsync(sp => sp.GetRequiredService<ReportService>().BuildPdfAsync(TestEnvironment.Admin, "shop-db", 30, Ct));
        var filteredText = System.Text.RegularExpressions.Regex.Replace(PdfText.Extract(filtered), @"\s+", " ").Replace("- ", "-", StringComparison.Ordinal);
        Assert.Contains("scope: shop-db", filteredText);
        Assert.Contains("Files indexed 1 ", filteredText);
        Assert.Contains("Search requests 0 ", filteredText);
        Assert.DoesNotContain("legacy (legacy)", filteredText);
    }
}

/// <summary>
/// Minimal text extraction for PDFs written by PDFsharp/MigraDoc (fonts with <c>/ToUnicode</c> maps, Identity-H
/// two-byte glyph codes): enough to check that the report shows the expected labels and numbers.
/// </summary>
internal static class PdfText
{
    public static string Extract(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        using var document = PdfSharp.Pdf.IO.PdfReader.Open(stream, PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import);
        var text = new StringBuilder();
        foreach (var page in document.Pages)
        {
            var maps = new Dictionary<string, Dictionary<int, string>>(StringComparer.Ordinal);
            var fonts = page.Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/Font");
            if (fonts is not null)
            {
                foreach (var name in fonts.Elements.Keys)
                {
                    var toUnicode = fonts.Elements.GetDictionary(name)?.Elements.GetDictionary("/ToUnicode");
                    if (toUnicode?.Stream is { } cmap) maps[name] = ParseCMap(Encoding.ASCII.GetString(cmap.UnfilteredValue));
                }
            }
            Dictionary<int, string>? current = null;
            void Show(PdfSharp.Pdf.Content.Objects.CString value)
            {
                // Simple (WinAnsi) fonts: one byte per character; Identity-H fonts with ToUnicode: two-byte glyph codes.
                if (current is null)
                {
                    text.Append(Encoding.Latin1.GetString(value.Value.Select(c => (byte)c).ToArray()));
                    return;
                }
                var bytes = value.Value.Select(c => (byte)c).ToArray();
                for (var i = 0; i + 1 < bytes.Length; i += 2)
                    text.Append(current.TryGetValue((bytes[i] << 8) | bytes[i + 1], out var s) ? s : "�");
            }
            void Walk(PdfSharp.Pdf.Content.Objects.CSequence sequence)
            {
                foreach (var item in sequence)
                {
                    if (item is not PdfSharp.Pdf.Content.Objects.COperator op) continue;
                    switch (op.OpCode.Name)
                    {
                        case "Tf" when op.Operands.Count > 0 && op.Operands[0] is PdfSharp.Pdf.Content.Objects.CName font:
                            maps.TryGetValue(font.Name, out current);
                            break;
                        case "Tj" or "'" or "\"" when op.Operands.LastOrDefault() is PdfSharp.Pdf.Content.Objects.CString s:
                            Show(s);
                            text.Append(' ');
                            break;
                        case "TJ" when op.Operands.Count > 0 && op.Operands[0] is PdfSharp.Pdf.Content.Objects.CArray array:
                            foreach (var part in array.OfType<PdfSharp.Pdf.Content.Objects.CString>()) Show(part);
                            text.Append(' ');
                            break;
                        case "ET":
                            text.Append('\n');
                            break;
                    }
                }
            }
            Walk(PdfSharp.Pdf.Content.ContentReader.ReadContent(page));
        }
        return text.ToString();
    }

    /// <summary>bfchar and bfrange entries of a ToUnicode CMap (hex source codes → UTF-16BE destination strings).</summary>
    private static Dictionary<int, string> ParseCMap(string cmap)
    {
        var map = new Dictionary<int, string>();
        static string Utf16(string hex) => Encoding.BigEndianUnicode.GetString(Convert.FromHexString(hex));
        foreach (System.Text.RegularExpressions.Match block in System.Text.RegularExpressions.Regex.Matches(cmap, @"beginbfchar(.*?)endbfchar", System.Text.RegularExpressions.RegexOptions.Singleline))
            foreach (System.Text.RegularExpressions.Match entry in System.Text.RegularExpressions.Regex.Matches(block.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
                map[Convert.ToInt32(entry.Groups[1].Value, 16)] = Utf16(entry.Groups[2].Value);
        foreach (System.Text.RegularExpressions.Match block in System.Text.RegularExpressions.Regex.Matches(cmap, @"beginbfrange(.*?)endbfrange", System.Text.RegularExpressions.RegexOptions.Singleline))
            foreach (System.Text.RegularExpressions.Match entry in System.Text.RegularExpressions.Regex.Matches(block.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
            {
                var start = Convert.ToInt32(entry.Groups[1].Value, 16);
                var end = Convert.ToInt32(entry.Groups[2].Value, 16);
                var first = Convert.ToInt32(entry.Groups[3].Value, 16);
                for (var code = start; code <= end; code++) map[code] = char.ConvertFromUtf32(first + code - start);
            }
        return map;
    }
}
