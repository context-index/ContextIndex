// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.Text;
using System.Text.Json;
using ContextIndex.Modules.Monitoring.Diagnostics;
using ContextIndex.Modules.Reports;

namespace ContextIndex.IntegrationTests.Monitoring;

/// <summary>The HTML and PDF diagnostics reports rendered from package data: sections, inline SVG charts, languages and RTL.</summary>
public sealed class DiagnosticsReportTests
{
    private static DiagnosticsData Data()
    {
        var start = new DateTimeOffset(2026, 11, 14, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        var points = Enumerable.Range(0, 168).Select(h => new object[] { start + h * 3600, 30 + h % 24, 60 + h % 24 }).ToList();
        var package = new Dictionary<string, object?>
        {
            ["version"] = "1.2.3-test", ["hostKind"] = "Web", ["deploymentMode"] = "Local", ["operatingSystem"] = "TestOS", ["architecture"] = "X64",
            ["runtime"] = ".NET 10", ["processorCount"] = 8,
            ["database"] = new { databaseProvider = "Sqlite", reachable = true, databaseSizeBytes = 123_456_789L, storageDescription = "SQLite at <data>" },
            ["modules"] = new[] { new { name = "ContextIndex.Modules.Monitoring", version = "1.2.3" } },
            ["features"] = new { oAuthEnabled = false, remoteMcpEnabled = true },
            ["configurationFindings"] = new[] { new { severity = "warning", code = "public-url", message = "No public base URL." } },
            ["resources"] = new
            {
                cpu = new { hostPercent = 42.5, processPercent = 3.1 }, memory = new { hostUsedPercent = 61.0 }, diskActivePercent = 4.0, gpuUtilizationPercent = 12.0,
                disk = new { freeBytes = 10L << 30, totalBytes = 100L << 30 },
                gpus = new[] { new { name = "Test GPU", kind = "gpu", source = "pdh", utilizationPercent = 12.0, memoryUsedBytes = 1L << 30, memoryTotalBytes = 8L << 30 } },
            },
            ["resourceSummary"] = new { resolution = "hour", series = new[] { new { metric = "host.cpu.percent", points }, new { metric = "sensors.temperature_max_celsius", points } } },
            ["systemSettings"] = new { usageRetentionDays = 90 },
            ["monitoringSettings"] = new { rawMetricsRetentionDays = 7, dayRollupRetentionDays = 1825 },
            ["projects"] = new[] { new { id = "alpha", enabled = true, documents = 12, chunks = 40, embeddedChunks = 40, runsLast30Days = 3, filesFailedLast30Days = 1 } },
            ["openNotifications"] = new[] { new { severity = "critical", kind = "database.unreachable", title = "Database unreachable", updatedAt = DateTimeOffset.UnixEpoch, occurrences = 2 } },
            ["recentErrorCount"] = 1,
            ["aiRuntime"] = new { enabled = true, defaultModel = "local:test", models = new[] { new { @ref = "local:test", provider = "llama", state = "loaded", backend = "vulkan", device = "Test GPU", gpuLayers = "28/28" } } },
            ["plugins"] = new { loadingEnabled = true, discovered = 1, items = new[] { new { pluginId = "acme.parser", version = "2.0", status = "approved", publisher = "ACME", contributions = "analyzer" } } },
        };
        return new DiagnosticsData
        {
            GeneratedAt = new DateTimeOffset(2026, 11, 21, 12, 0, 0, TimeSpan.Zero),
            Package = JsonSerializer.SerializeToElement(package),
            ErrorColumns = ["timestamp", "project", "stage", "component", "path", "line", "message"],
            RecentErrors = [[new DateTimeOffset(2026, 11, 21, 11, 0, 0, TimeSpan.Zero), "alpha", "parse", "markdown", "guide.md", 3, "Broken table in <alpha/src>/guide.md"]],
            RunColumns = ["queued_at", "project", "status", "trigger", "full_rebuild", "duration_s", "files_discovered", "files_failed", "chunks_embedded", "cpu_ms", "peak_working_set_bytes"],
            Runs = [[new DateTimeOffset(2026, 11, 21, 10, 0, 0, TimeSpan.Zero), "alpha", "Succeeded", "Manual", false, 12.5, 30, 1, 40, 900L, 1L << 28]],
        };
    }

    private static DiagnosticsReportText Language(string code) =>
        new(key => code == "ar" && key == "Title" ? "تقرير تشخيص ContextIndex" : code == "ar" && key == "System" ? "النظام" : null,
            CultureInfo.GetCultureInfo(code), rightToLeft: code == "ar");

    [Fact]
    public void The_html_report_is_one_self_contained_page_with_every_section_and_inline_svg_charts()
    {
        var html = DiagnosticsHtmlReport.Render(Data(), DiagnosticsReportText.English);
        Assert.StartsWith("<!doctype html>", html, StringComparison.Ordinal);
        Assert.Contains("default-src 'none'", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("http://", html, StringComparison.Ordinal);
        Assert.DoesNotContain("https://", html, StringComparison.Ordinal);
        foreach (var id in new[] { "summary", "system", "configuration", "database", "indexing", "alerts", "resources", "ai", "plugins", "errors" })
            Assert.Contains($"<h2 id=\"{id}\">", html, StringComparison.Ordinal);
        Assert.Equal(2, html.Split("<svg ").Length - 1);
        Assert.Contains("role=\"img\" aria-label=\"CPU (whole computer): Average", html, StringComparison.Ordinal);
        Assert.Contains("°C", System.Net.WebUtility.HtmlDecode(html), StringComparison.Ordinal);
        Assert.Contains("acme.parser", html, StringComparison.Ordinal);
        Assert.Contains("28/28", html, StringComparison.Ordinal);
        Assert.Contains("class=\"sev-critical\"", html, StringComparison.Ordinal);
        // User data is encoded, never markup.
        Assert.Contains("&lt;alpha/src&gt;/guide.md", html, StringComparison.Ordinal);
        Assert.Contains("prefers-color-scheme:dark", html, StringComparison.Ordinal);
        // Its policy allows only its own style sheet, by hash of the text a browser parses (LF line endings), no inline styles.
        var sheet = Assert.Single(System.Text.RegularExpressions.Regex.Matches(html, "<style>(.*?)</style>", System.Text.RegularExpressions.RegexOptions.Singleline)).Groups[1].Value;
        Assert.DoesNotContain("unsafe-inline", html, StringComparison.Ordinal);
        Assert.Contains($"content=\"default-src 'none'; style-src {ContextIndex.Core.Security.ContentSecurityPolicyHash.Sha256(sheet)}; img-src data:\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(" style=", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Html_and_pdf_follow_the_ui_language_and_arabic_runs_right_to_left()
    {
        var arabic = DiagnosticsHtmlReport.Render(Data(), Language("ar"));
        Assert.Contains("<html lang=\"ar\" dir=\"rtl\">", arabic, StringComparison.Ordinal);
        Assert.Contains("تقرير تشخيص ContextIndex", arabic, StringComparison.Ordinal);
        // Numbers in the culture of the language: German uses a decimal comma.
        var german = DiagnosticsHtmlReport.Render(Data(), new DiagnosticsReportText(_ => null, CultureInfo.GetCultureInfo("de-CH"), false));
        Assert.Contains("42.5 %", DiagnosticsHtmlReport.Render(Data(), DiagnosticsReportText.English), StringComparison.Ordinal);
        Assert.Contains("lang=\"de\"", german, StringComparison.Ordinal);

        var document = DiagnosticsPdfReport.Compose(Data(), Language("ar"));
        var pdf = PdfReportComposer.Render(document);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        var english = DiagnosticsPdfReport.Render(Data(), DiagnosticsReportText.English);
        // The extraction separates the runs MigraDoc splits at hyphens.
        var text = Reports.PdfText.Extract(english).Replace("- ", "-", StringComparison.Ordinal);
        foreach (var expected in new[] { "ContextIndex diagnostics report", "1.2.3-test", "Database and storage", "acme.parser", "Test GPU", "<alpha/src>/guide.md", "No public base URL." })
            Assert.True(text.Contains(expected, StringComparison.Ordinal), $"PDF text lacks {expected}: {text[..Math.Min(text.Length, 1500)]}");
    }

    [Fact]
    public void Arabic_pdf_text_is_broken_into_lines_that_fit_before_it_is_reordered()
    {
        const string sentence = "لا يحتوي على أسرار أو رموز مميزة أو سلاسل اتصال أو نقاط نهاية للتضمين أو محتويات مستندات أو نصوص استعلام";
        var lines = DiagnosticsPdfReport.Lines(sentence, 150, 9, bold: false);
        Assert.True(lines.Count > 1);
        Assert.All(lines, line => Assert.True(PdfReportComposer.Measure(line, 9, false) <= 150 || !line.Contains(' '), line));
        // Logical order is kept across the lines (each line is shaped and reordered on its own).
        Assert.Equal(sentence, string.Join(" ", lines));
        Assert.Equal(["Latin text stays"], DiagnosticsPdfReport.Lines("Latin text stays", 500, 9, false));
    }
}
