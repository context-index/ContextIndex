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
}
