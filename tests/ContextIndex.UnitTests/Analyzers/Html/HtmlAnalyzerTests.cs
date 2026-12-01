// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Html;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Mermaid.DiagramTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Html;

public sealed class HtmlAnalyzerTests
{
    private const string DocumentKey = "document:docs/architecture.html";

    internal static readonly string Page = Lines(
        "<!DOCTYPE html>",
        "<html lang=\"de-DE\">",
        "<head>",
        "  <meta charset=\"utf-8\">",
        "  <title>Architecture Overview</title>",
        "  <script>document.write(\"<h1>Injected</h1>\"); var secret = \"do-not-index\";</script>",
        "  <style>.diagram { color: red; }</style>",
        "</head>",
        "<body>",
        "  <h1>1 System</h1>",
        "  <p>The system consists of",
        "     several services.</p>",
        "  <h2>1.1 Services</h2>",
        "  <ul>",
        "    <li>Ordering</li>",
        "    <li>Billing &amp; invoicing</li>",
        "  </ul>",
        "  <h3>1.1.1 Order Service</h3>",
        "  <div class=\"architecture-diagram\" data-diagram=\"Service Map\">",
        "    <div data-node-id=\"web\" data-label=\"Web Shop\">Web</div>",
        "    <div data-node-id=\"orders\" data-type=\"service\">Order <b>Service</b></div>",
        "    <div data-node=\"db\" aria-label=\"Orders DB\"></div>",
        "    <div data-entity=\"group\" title=\"Backend group\">",
        "      <span data-id=\"cache\">Cache</span>",
        "    </div>",
        "    <span data-from=\"web\" data-to=\"orders\" data-relation=\"calls\">places order</span>",
        "    <span data-source=\"orders\" data-target=\"db\" data-kind=\"writes\"></span>",
        "    <span data-from=\"orders\" data-to=\"billing\" data-type=\"sends\">invoice</span>",
        "    <span data-from=\"orders\">dangling</span>",
        "  </div>",
        "  <h2>1.2 Data</h2>",
        "  <div>Direct text in a div",
        "    <p>Nested paragraph</p>",
        "    trailing text",
        "  </div>",
        "  <table>",
        "    <thead><tr><th>Von</th><th>Nach</th><th>Beziehung</th><th>Beschreibung</th></tr></thead>",
        "    <tbody>",
        "      <tr><td>OrderService</td><td>CustomerDb</td><td>liest</td><td>Kundendaten</td></tr>",
        "      <tr><td>OrderService</td><td>PaymentService<br>AuditService</td><td>calls</td><td></td></tr>",
        "      <tr><td>Reporting</td><td>OrderService</td><td>-</td><td>Exports</td></tr>",
        "    </tbody>",
        "  </table>",
        "  <h1>2 Appendix</h1>",
        "  <pre>",
        "code line 1",
        "code line 2",
        "  </pre>",
        "  <script>console.log(\"ignored\")</script>",
        "  <template><p>template text</p></template>",
        "  <p hidden>hidden text</p>",
        "</body>",
        "</html>");

    private readonly HtmlAnalyzer analyzer = new();

    internal static Task<DocumentAnalysis> AnalyzeAsync(string html, string path = "docs/architecture.html",
        AnalysisContext? context = null)
    {
        var file = new SourceFile(path, Path.GetExtension(path), html, SourceKind.Documentation);
        return new HtmlAnalyzer().AnalyzeAsync(context ?? Context(documentKey: DocumentKey), file, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("docs/a.html", ".html", true)]
    [InlineData("docs/a.HTM", ".HTM", true)]
    [InlineData("docs/a.svg", "svg", true)]
    [InlineData("docs/a.svg", "", true)]
    [InlineData("docs/a.md", ".md", false)]
    [InlineData("docs/a.xml", ".xml", false)]
    public void Handles_html_htm_and_svg(string path, string extension, bool expected)
    {
        Assert.Equal(expected, analyzer.CanAnalyze(new SourceFileDescriptor(path, extension, 1, SourceKind.Documentation)));
        Assert.Equal("html", analyzer.Id);
        Assert.Equal("HTML and SVG diagrams", analyzer.DisplayName);
        Assert.Equal("1.0.0", analyzer.Version);
        Assert.Equal(100, analyzer.Priority);
    }

    [Fact]
    public async Task Extracts_title_language_and_numbered_sections()
    {
        var analysis = await AnalyzeAsync(Page);

        Assert.Equal("Architecture Overview", analysis.Title);
        Assert.Equal("de", analysis.Language);
        Assert.Equal(5, analysis.Sections.Count);

        var system = analysis.Sections[0];
        Assert.Equal(new ExtractedSection("1", "System", 1, LineOf(Page, "<h1>1 System"), LineOf(Page, "<h1>2 Appendix") - 1), system);
        Assert.Equal(new ExtractedSection("1.1", "Services", 2, LineOf(Page, "<h2>1.1 Services"), LineOf(Page, "<h2>1.2 Data") - 1),
            analysis.Sections[1]);
        Assert.Equal(new ExtractedSection("1.1.1", "Order Service", 3, LineOf(Page, "<h3>1.1.1"), LineOf(Page, "<h2>1.2 Data") - 1),
            analysis.Sections[2]);
        Assert.Equal(new ExtractedSection("2", "Appendix", 1, LineOf(Page, "<h1>2 Appendix"), LineOf(Page, "</html>")),
            analysis.Sections[4]);

        string SectionKey(string marker) => "section:docs/architecture.html#l" + LineOf(Page, marker);
        var orderService = Entity(analysis, SectionKey("<h3>1.1.1"));
        Assert.Equal(EntityKinds.Section, orderService.Kind);
        Assert.Equal("Order Service", orderService.Name);
        Assert.Equal("1.1.1 Order Service", orderService.QualifiedName);
        Assert.Equal("1.1.1", Prop(orderService, "numbering"));
        Assert.Equal("3", Prop(orderService, "level"));
        Assert.Equal(Certainty.Verified, orderService.Certainty);
        Assert.Equal(SectionKey("<h2>1.1 Services"), orderService.ContainerKey);
        Assert.Equal(SectionKey("<h1>1 System"), Entity(analysis, SectionKey("<h2>1.2 Data")).ContainerKey);
        Assert.Null(Entity(analysis, SectionKey("<h1>2 Appendix")).ContainerKey);
        Assert.DoesNotContain(analysis.Entities, e => e.Name.Contains("Injected"));
    }

    [Fact]
    public async Task Chunks_hold_visible_text_with_html_source_lines()
    {
        var analysis = await AnalyzeAsync(Page);

        var chunks = Assert.IsType<List<ExtractedChunk>>(analysis.Chunks);
        Assert.All(chunks, c => Assert.DoesNotContain("do-not-index", c.Text));
        Assert.All(chunks, c => Assert.DoesNotContain("Injected", c.Text));
        Assert.All(chunks, c => Assert.DoesNotContain("ignored", c.Text));
        Assert.All(chunks, c => Assert.DoesNotContain("template text", c.Text));
        Assert.All(chunks, c => Assert.DoesNotContain("hidden text", c.Text));
        Assert.All(chunks, c => Assert.DoesNotContain("<", c.Text));
        Assert.All(chunks, c => Assert.DoesNotContain("&amp;", c.Text));

        var system = Assert.Single(chunks, c => c.HeadingPath == "1 System");
        Assert.Equal("1 System\nThe system consists of several services.", system.Text);
        Assert.Equal(LineOf(Page, "<h1>1 System"), system.StartLine);
        Assert.Equal(LineOf(Page, "several services."), system.EndLine);

        var services = Assert.Single(chunks, c => c.HeadingPath == "1 System > 1.1 Services");
        Assert.Equal("1.1 Services\nOrdering\nBilling & invoicing", services.Text);
        Assert.Equal(LineOf(Page, "<h2>1.1 Services"), services.StartLine);
        Assert.Equal(LineOf(Page, "<li>Billing"), services.EndLine);

        var data = Assert.Single(chunks, c => c.HeadingPath == "1 System > 1.2 Data");
        Assert.Contains("Direct text in a div\nNested paragraph\ntrailing text", data.Text);
        Assert.Contains("Von | Nach | Beziehung | Beschreibung", data.Text);
        Assert.Contains("OrderService | PaymentService AuditService | calls", data.Text);
        Assert.Equal(LineOf(Page, "<h2>1.2 Data"), data.StartLine);
        Assert.Equal(LineOf(Page, "<td>Reporting"), data.EndLine);

        var appendix = Assert.Single(chunks, c => c.HeadingPath == "2 Appendix");
        Assert.Equal("2 Appendix\ncode line 1\ncode line 2", appendix.Text);
        Assert.Equal(LineOf(Page, "  </pre>"), appendix.EndLine);

        var diagramChunk = Assert.Single(chunks, c => c.HeadingPath == "1 System > 1.1 Services > 1.1.1 Order Service");
        Assert.Contains("Order Service", diagramChunk.Text);
        Assert.Contains("places order", diagramChunk.Text);
    }

    [Fact]
    public async Task Long_text_is_split_within_the_configured_chunk_sizes()
    {
        var words = string.Join(" ", Enumerable.Range(0, 400).Select(i => "word" + i));
        var html = Lines("<html><body>", "<h1>Long</h1>", "<p>" + words + "</p>", "<pre>", string.Join("\n", Enumerable.Range(0, 60).Select(i => "line " + i)), "</pre>", "</body></html>");

        var analysis = await AnalyzeAsync(html, context: Context(documentKey: DocumentKey, chunkTarget: 200, chunkMax: 300));

        var chunks = Assert.IsType<List<ExtractedChunk>>(analysis.Chunks);
        Assert.True(chunks.Count > 10);
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 300, $"chunk of {c.Text.Length} characters"));
        Assert.All(chunks.Where(c => c.Text.StartsWith("word", StringComparison.Ordinal)), c => Assert.Equal(3, c.StartLine));
        var preChunks = chunks.Where(c => c.Text.StartsWith("line ", StringComparison.Ordinal)).ToList();
        Assert.Equal(5, preChunks[0].StartLine);
        Assert.Equal(64, preChunks[^1].EndLine);
        Assert.True(preChunks[1].StartLine > preChunks[0].EndLine);
    }

    [Fact]
    public async Task Falls_back_to_first_h1_then_file_name_for_the_title()
    {
        var withH1 = await AnalyzeAsync("<html><body><h1>3.2 Payments</h1><p>x</p></body></html>", "docs/payments.html");
        Assert.Equal("3.2 Payments", withH1.Title);
        Assert.Equal("3.2", withH1.Numbering);

        var plain = await AnalyzeAsync("<p>no headings</p>", "docs/1.4 Notes.htm");
        Assert.Equal("1.4 Notes", plain.Title);
        Assert.Equal("1.4", plain.Numbering);
        Assert.Empty(plain.Sections);
        Assert.Equal("no headings", Assert.Single(plain.Chunks!).Text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<<<>>> </p></div></body>")]
    [InlineData("<div><p>unclosed <b>bold <table><tr><td>x")]
    [InlineData("\0\u0001\u0002 binary <\u0003>")]
    [InlineData("<svg><g class=\"edge\"><title>-></title></g><g class=\"node\"><title></title></g></svg>")]
    [InlineData("<div data-diagram><span data-from=\"a\" data-to=\"a\">self</span><i data-from=\"\" data-to=\"b\"></i></div>")]
    [InlineData("<table><tr><th>From</th><th>To</th></tr><tr><td></td><td>x</td></tr><tr><td>y</td></tr></table>")]
    [InlineData("<pre class=\"mermaid\">graph TD\n A --> \n ??? </pre><div class=\"mermaid\"></div>")]
    [InlineData("<h1></h1><h2>   </h2><h3>1.</h3><h1>A</h1><h1>A</h1>")]
    [InlineData("<p title=\"unterminated>text</p><p>more")]
    public async Task Malformed_input_never_throws(string html)
    {
        var analysis = await AnalyzeAsync(html, "docs/broken.html");

        Assert.NotNull(analysis.Title);
        Assert.NotNull(analysis.Chunks);
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.All(analysis.Entities, e => Assert.True(e.StartLine >= 1 && e.EndLine >= e.StartLine));
    }

    [Fact]
    public async Task Random_markup_never_produces_internal_errors()
    {
        var random = new Random(1234);
        string[] tags = ["div", "p", "span", "table", "tr", "td", "th", "h1", "h2", "pre", "code", "svg", "g", "title", "text", "li", "ul", "script", "template"];
        string[] attributes =
        [
            "class=\"diagram\"", "data-diagram", "data-node-id=\"n1\"", "data-id=\"n2\"", "data-from=\"n1\"", "data-to=\"n2\"",
            "data-source=\"x\"", "data-target=\"n1\"", "class=\"mermaid\"", "class=\"language-mermaid\"", "class=\"node\"",
            "class=\"edge\"", "class=\"cluster\"", "data-relation=\"reads\"", "hidden", "points=\"1,2 3,4\"", "title=\"t\"",
        ];
        string[] texts = ["A&#45;&gt;B", "1.2 Title", "graph TD\n A-->B", "From", "To", "\n", "&amp;", "<", "x--y", "  "];
        for (var round = 0; round < 200; round++)
        {
            var sb = new System.Text.StringBuilder();
            var count = random.Next(1, 40);
            for (var i = 0; i < count; i++)
            {
                switch (random.Next(4))
                {
                    case 0:
                        sb.Append('<').Append(tags[random.Next(tags.Length)]);
                        for (var a = random.Next(3); a > 0; a--) sb.Append(' ').Append(attributes[random.Next(attributes.Length)]);
                        sb.Append('>');
                        break;
                    case 1:
                        sb.Append("</").Append(tags[random.Next(tags.Length)]).Append('>');
                        break;
                    default:
                        sb.Append(texts[random.Next(texts.Length)]);
                        break;
                }
            }

            var analysis = await AnalyzeAsync(sb.ToString(), "docs/fuzz.html");

            Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
            Assert.All(analysis.Entities, e => Assert.True(e.StartLine >= 1 && e.EndLine >= e.StartLine, e.Key));
            Assert.All(analysis.Chunks!, c => Assert.True(c.StartLine >= 1 && c.EndLine >= c.StartLine));
        }
    }

    [Fact]
    public async Task Deeply_nested_markup_is_handled()
    {
        var html = string.Concat(Enumerable.Repeat("<div>", 5000)) + "deep" + string.Concat(Enumerable.Repeat("</div>", 5000));

        var analysis = await AnalyzeAsync(html);

        Assert.Contains(analysis.Chunks!, c => c.Text.Contains("deep"));
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }

    [Fact]
    public async Task Windows_line_endings_keep_exact_lines()
    {
        var html = "<html>\r\n<body>\r\n<h1>Title</h1>\r\n<p>first\r\nsecond</p>\r\n<h2>Next</h2>\r\n</body>\r\n</html>";

        var analysis = await AnalyzeAsync(html);

        Assert.Equal(3, analysis.Sections[0].StartLine);
        Assert.Equal(8, analysis.Sections[0].EndLine);
        Assert.Equal(6, analysis.Sections[1].StartLine);
        var chunk = Assert.Single(analysis.Chunks!, c => c.HeadingPath == "Title");
        Assert.Equal(3, chunk.StartLine);
        Assert.Equal(5, chunk.EndLine);
    }

    [Fact]
    public async Task Images_and_file_links_are_attachment_references()
    {
        var html = Lines(
            "<html><body>",
            "<figure><img src=\"img/flow.png\"><figcaption>Order flow</figcaption></figure>",
            "<p><a href=\"files/Spec.docx\">the specification</a> and <a href=\"other.html\">a page</a></p>",
            "<img src=\"data:image/png;base64,AAAA\" alt=\"inline\">",
            "</body></html>");
        var analysis = await new HtmlAnalyzer().AnalyzeAsync(new AnalysisContext
        {
            ProjectId = "p", SourceName = "docs", SourceKind = SourceKind.Documentation, DocumentKey = "document:docs/site/index.html",
        }, new SourceFile("site/index.html", ".html", html, SourceKind.Documentation), TestContext.Current.CancellationToken);

        var image = Assert.Single(analysis.Relations, r => r.Kind == RelationKinds.Embeds);
        Assert.Equal("attachment:docs/site/img/flow.png", image.ToKey);
        Assert.Equal("Order flow", image.Properties!["text"]);
        Assert.Equal(2, image.Line);
        var file = Assert.Single(analysis.Relations, r => r.Kind == RelationKinds.LinksTo && r.ToKey.StartsWith("attachment:", StringComparison.Ordinal));
        Assert.Equal("attachment:docs/site/files/spec.docx", file.ToKey);
        Assert.Equal("the specification", file.Properties!["text"]);
    }
}
