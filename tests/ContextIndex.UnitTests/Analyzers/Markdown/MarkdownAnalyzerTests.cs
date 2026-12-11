// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Markdown;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Markdown.MarkdownTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Markdown;

public sealed class MarkdownAnalyzerTests
{
    private const string CustomerPath = "customers/1.2.3 Customer Management.md";

    private static readonly string NumberedDocument = Doc(
        "# 1.2.3 Customer Management",                                                                   // 1
        "",                                                                                              // 2
        "The customer management module is responsible for the master data and is used by all modules.", // 3
        "",                                                                                              // 4
        "## 1.2.3.1 Customer Data",                                                                      // 5
        "",                                                                                              // 6
        "Customer data is stored in the customer table and is never deleted.",                           // 7
        "",                                                                                              // 8
        "### 1.2.3.1.1 Addresses",                                                                       // 9
        "",                                                                                              // 10
        "Addresses are linked to the customer with a foreign key.",                                      // 11
        "",                                                                                              // 12
        "## 1.2.3.2 Customer History",                                                                   // 13
        "",                                                                                              // 14
        "The history is read-only and is kept for ten years.");                                          // 15

    [Fact]
    public void Metadata_and_file_selection()
    {
        var analyzer = new MarkdownAnalyzer();
        Assert.Equal("markdown", analyzer.Id);
        Assert.Equal("Markdown", analyzer.DisplayName);
        Assert.Equal("1.0.0", analyzer.Version);
        Assert.Equal(100, analyzer.Priority);
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("a/b.md", ".md", 1, SourceKind.Documentation)));
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("a/b.MARKDOWN", ".MARKDOWN", 1, SourceKind.Documentation)));
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("a/b.md", "", 1, SourceKind.Mixed)));
        Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor("a/b.txt", ".txt", 1, SourceKind.Documentation)));
        Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor("a/b.mdx", ".mdx", 1, SourceKind.Documentation)));
    }

    [Fact]
    public async Task Numbered_hierarchy_yields_title_sections_and_section_entities()
    {
        var analysis = await AnalyzeMarkdownAsync(CustomerPath, NumberedDocument);

        Assert.Equal("Customer Management", analysis.Title);
        Assert.Equal("1.2.3", analysis.Numbering);
        Assert.Equal("en", analysis.Language);
        Assert.Equal(
        [
            new ExtractedSection("1.2.3", "Customer Management", 1, 1, 15),
            new ExtractedSection("1.2.3.1", "Customer Data", 2, 5, 12),
            new ExtractedSection("1.2.3.1.1", "Addresses", 3, 9, 12),
            new ExtractedSection("1.2.3.2", "Customer History", 2, 13, 15),
        ], analysis.Sections);

        var documentKey = DocumentKey(CustomerPath);
        Assert.Equal("document:docs/customers/1.2.3 customer management.md", documentKey);
        var root = Entity(analysis, "section:docs/customers/1.2.3 customer management.md#l1");
        var data = Entity(analysis, EntityKey.Section(documentKey, 5));
        var addresses = Entity(analysis, EntityKey.Section(documentKey, 9));
        var history = Entity(analysis, EntityKey.Section(documentKey, 13));

        Assert.Equal(EntityKinds.Section, root.Kind);
        Assert.Equal("Customer Management", root.Name);
        Assert.Equal("1.2.3 Customer Management", root.QualifiedName);
        Assert.Null(root.ContainerKey);
        Assert.Equal((1, 15), (root.StartLine, root.EndLine));
        Assert.Equal(Certainty.Verified, root.Certainty);
        Assert.Equal("1.2.3", Property(root, "numbering"));
        Assert.Equal("1", Property(root, "level"));

        Assert.Equal(root.Key, data.ContainerKey);
        Assert.Equal("1.2.3.1 Customer Data", data.QualifiedName);
        Assert.Equal("2", Property(data, "level"));
        Assert.Equal(data.Key, addresses.ContainerKey);
        Assert.Equal((9, 12), (addresses.StartLine, addresses.EndLine));
        Assert.Equal(root.Key, history.ContainerKey);
        Assert.All(analysis.Entities, e => Assert.Equal(Certainty.Verified, e.Certainty));
        Assert.DoesNotContain(analysis.Entities, e => e.Kind == EntityKinds.Document);
        Assert.DoesNotContain(analysis.Relations, r => r.Kind == RelationKinds.Contains);
        Assert.Empty(analysis.Diagnostics);
    }

    [Fact]
    public async Task Chunks_follow_sections_with_heading_paths()
    {
        var analysis = await AnalyzeMarkdownAsync(CustomerPath, NumberedDocument);

        Assert.NotNull(analysis.Chunks);
        Assert.Equal(
        [
            (1, 3, "1.2.3 Customer Management"),
            (5, 11, "1.2.3 Customer Management > 1.2.3.1 Customer Data"),
            (13, 15, "1.2.3 Customer Management > 1.2.3.2 Customer History"),
        ], analysis.Chunks.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)));
        Assert.StartsWith("## 1.2.3.1 Customer Data", analysis.Chunks[1].Text, StringComparison.Ordinal);
        Assert.EndsWith("foreign key.", analysis.Chunks[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Code_blocks_and_tables_are_atomic_chunk_segments_with_nested_heading_paths()
    {
        var content = Doc(
            "# 1 Sales",                                                                                       // 1
            "",                                                                                                // 2
            "Sales covers orders, invoices and payments for all customer channels.",                           // 3
            "",                                                                                                // 4
            "## 1.2 Orders",                                                                                   // 5
            "",                                                                                                // 6
            "Table: sales.Orders",                                                                             // 7
            "",                                                                                                // 8
            "Orders are created by the checkout feature and processed asynchronously by the fulfillment service " +
            "every night; cancelled orders are archived after ninety days and never physically deleted.",      // 9
            "",                                                                                                // 10
            "### 1.2.1 Columns",                                                                               // 11
            "",                                                                                                // 12
            "| Column | Type | Description |",                                                               // 13
            "|--------|------|-------------|",                                                               // 14
            "| Id | int | Primary key |",                                                                      // 15
            "| Total | decimal(18,2) | Order total |",                                                         // 16
            "",                                                                                                // 17
            "```sql",                                                                                          // 18
            "SELECT o.Id, o.Total, o.CustomerId FROM sales.Orders AS o WHERE o.Total > 0 ORDER BY o.Id;",     // 19
            "```",                                                                                             // 20
            "",                                                                                                // 21
            "## 1.3 Invoices",                                                                                 // 22
            "",                                                                                                // 23
            "Invoices are created from orders.");                                                              // 24

        var analysis = await AnalyzeMarkdownAsync("sales/sales.md", content, targetCharacters: 200, maxCharacters: 400);

        Assert.NotNull(analysis.Chunks);
        Assert.Equal(
        [
            (1, 3, "1 Sales"),
            (5, 9, "1 Sales > 1.2 Orders"),
            (11, 16, "1 Sales > 1.2 Orders > 1.2.1 Columns"),
            (18, 20, "1 Sales > 1.2 Orders > 1.2.1 Columns"),
            (22, 24, "1 Sales > 1.3 Invoices"),
        ], analysis.Chunks.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)));

        // The generic "Columns" subsection inherits the table name stated in its parent section.
        var table = Entity(analysis, "table:sales.orders");
        Assert.Equal("Orders", table.Name);
        Assert.Equal("sales.Orders", table.QualifiedName);
        Assert.Equal(Certainty.Documented, table.Certainty);
        Assert.StartsWith("Orders are created by the checkout feature", table.Description, StringComparison.Ordinal);
        var total = Entity(analysis, "column:sales.orders.total");
        Assert.Equal("decimal(18,2)", total.Signature);
        Assert.Equal("table:sales.orders", total.ContainerKey);
        Assert.Equal((16, 16), (total.StartLine, total.EndLine));
    }

    [Fact]
    public async Task Setext_headings_and_unnumbered_documents()
    {
        var content = Doc(
            "Integration Notes",                                         // 1
            "=================",                                         // 2
            "",                                                          // 3
            "The legacy application has several SQL Server databases.",  // 4
            "",                                                          // 5
            "Shared APIs",                                               // 6
            "-----------",                                               // 7
            "",                                                          // 8
            "All shared APIs are documented in the API catalog.",        // 9
            "",                                                          // 10
            "## Error Handling",                                         // 11
            "",                                                          // 12
            "Errors are logged centrally.");                             // 13

        var analysis = await AnalyzeMarkdownAsync("Independent.md", content);

        Assert.Equal("Integration Notes", analysis.Title);
        Assert.Null(analysis.Numbering);
        Assert.Equal(
        [
            new ExtractedSection(null, "Integration Notes", 1, 1, 13),
            new ExtractedSection(null, "Shared APIs", 2, 6, 10),
            new ExtractedSection(null, "Error Handling", 2, 11, 13),
        ], analysis.Sections);
        var root = Entity(analysis, EntityKey.Section(DocumentKey("Independent.md"), 1));
        var shared = Entity(analysis, EntityKey.Section(DocumentKey("Independent.md"), 6));
        Assert.Equal("Shared APIs", shared.QualifiedName);
        Assert.Equal(root.Key, shared.ContainerKey);
        Assert.Null(Property(shared, "numbering"));
    }

    [Fact]
    public async Task Title_falls_back_to_first_heading_and_file_name()
    {
        var withoutH1 = await AnalyzeMarkdownAsync("notes/Ops.md", Doc("Intro text.", "", "## 4.1 Deployment", "", "Steps."));
        Assert.Equal("Deployment", withoutH1.Title);
        Assert.Equal("4.1", withoutH1.Numbering);

        var laterH1 = await AnalyzeMarkdownAsync("notes/Ops.md", Doc("## Preface", "", "# 2 Operations", "", "Text."));
        Assert.Equal("Operations", laterH1.Title);
        Assert.Equal("2", laterH1.Numbering);

        var noHeading = await AnalyzeMarkdownAsync("legacy/1.2.4 Inventory.md", Doc("Inventory decreases after confirmed orders."));
        Assert.Equal("Inventory", noHeading.Title);
        Assert.Equal("1.2.4", noHeading.Numbering);
        Assert.Empty(noHeading.Sections);
        var chunk = Assert.Single(noHeading.Chunks!);
        Assert.Equal((1, 1, (string?)null), (chunk.StartLine, chunk.EndLine, chunk.HeadingPath));
    }

    [Fact]
    public async Task Front_matter_feature_creates_entity_metadata_and_relations()
    {
        const string path = "features/Checkout.md";
        var content = Doc(
            "---",                                      // 1
            "title: Checkout",                          // 2
            "type: feature",                            // 3
            "name: Checkout",                           // 4
            "application: Webshop",                     // 5
            "owner: Team Sales",                        // 6
            "description: Converts a cart into an order.", // 7
            "tags: [checkout, orders]",                 // 8
            "tables:",                                  // 9
            "  - sales.Orders",                         // 10
            "  - sales.OrderLines",                     // 11
            "depends_on:",                              // 12
            "  - Payment Service",                      // 13
            "  - service:Inventory",                    // 14
            "writes: table:sales.Orders",               // 15
            "---",                                      // 16
            "# Checkout Feature",                       // 17
            "",                                         // 18
            "The checkout feature creates orders.");    // 19

        var analysis = await AnalyzeMarkdownAsync(path, content);
        var documentKey = DocumentKey(path);

        Assert.Equal("Checkout", analysis.Title);
        Assert.Null(analysis.Numbering);
        Assert.Equal([new ExtractedSection(null, "Checkout Feature", 1, 17, 19)], analysis.Sections);

        var feature = Entity(analysis, "feature:checkout");
        Assert.Equal(EntityKinds.Feature, feature.Kind);
        Assert.Equal("Checkout", feature.Name);
        Assert.Equal(Certainty.Documented, feature.Certainty);
        Assert.Equal(1, feature.StartLine);
        Assert.Equal("Converts a cart into an order.", feature.Description);
        Assert.Equal("Team Sales", Property(feature, "owner"));
        Assert.Equal("checkout, orders", Property(feature, "tags"));

        Assert.Equal(3, Relation(analysis, documentKey, "feature:checkout", RelationKinds.Describes).Line);
        Assert.Equal(5, Relation(analysis, "feature:checkout", "application:webshop", RelationKinds.PartOf).Line);
        Assert.Equal(10, Relation(analysis, "feature:checkout", "table:sales.orders", RelationKinds.Reads).Line);
        Assert.Equal(11, Relation(analysis, "feature:checkout", "table:sales.orderlines", RelationKinds.Reads).Line);
        Assert.Equal(13, Relation(analysis, "feature:checkout", "any:payment service", RelationKinds.DependsOn).Line);
        Assert.Equal(14, Relation(analysis, "feature:checkout", "service:inventory", RelationKinds.DependsOn).Line);
        Assert.Equal(15, Relation(analysis, "feature:checkout", "table:sales.orders", RelationKinds.Writes).Line);
        Assert.Equal(7, analysis.Relations.Count);
        Assert.All(analysis.Relations, r => Assert.Equal(Certainty.Documented, r.Certainty));

        Assert.Equal("feature", analysis.Metadata["type"]);
        Assert.Equal("Webshop", analysis.Metadata["application"]);
        Assert.Equal("Team Sales", analysis.Metadata["OWNER"]);
        Assert.Equal("checkout, orders", analysis.Metadata["tags"]);
        Assert.Equal("sales.Orders, sales.OrderLines", analysis.Metadata["tables"]);
        Assert.Equal("Payment Service, service:Inventory", analysis.Metadata["depends_on"]);

        var chunk = Assert.Single(analysis.Chunks!);
        Assert.Equal((17, 19), (chunk.StartLine, chunk.EndLine));
        Assert.DoesNotContain("type: feature", chunk.Text, StringComparison.Ordinal);
        Assert.Empty(analysis.Diagnostics);
    }

    [Fact]
    public async Task Front_matter_aliases_without_typed_entity_relate_the_document()
    {
        const string path = "modules/Billing.md";
        var content = Doc(
            "---",                      // 1
            "Kind: Guide",              // 2
            "App: Webshop",             // 3
            "module: Billing",          // 4
            "feature: Invoicing",       // 5
            "dependsOn: [Ledger, table:dbo.Accounts]", // 6
            "Uses: Mail Gateway; Pdf Renderer",        // 7
            "calls:",                   // 8
            "  - endpoint:POST /api/invoices",         // 9
            "reads: [view:dbo.OpenInvoices]",          // 10
            "---",                      // 11
            "Billing overview.");       // 12

        var analysis = await AnalyzeMarkdownAsync(path, content, certainty: Certainty.Inferred);
        var documentKey = DocumentKey(path);

        Assert.DoesNotContain(analysis.Entities, e => e.Kind is EntityKinds.Feature or EntityKinds.Module or EntityKinds.Application);
        Assert.Equal(3, Relation(analysis, documentKey, "application:webshop", RelationKinds.PartOf).Line);
        Assert.Equal(4, Relation(analysis, documentKey, "module:billing", RelationKinds.PartOf).Line);
        Assert.Equal(5, Relation(analysis, documentKey, "feature:invoicing", RelationKinds.Describes).Line);
        Assert.Equal(6, Relation(analysis, documentKey, "any:ledger", RelationKinds.DependsOn).Line);
        Assert.Equal(6, Relation(analysis, documentKey, "table:dbo.accounts", RelationKinds.DependsOn).Line);
        Assert.Equal(7, Relation(analysis, documentKey, "any:mail gateway", RelationKinds.Uses).Line);
        Assert.Equal(7, Relation(analysis, documentKey, "any:pdf renderer", RelationKinds.Uses).Line);
        Assert.Equal(9, Relation(analysis, documentKey, "endpoint:post /api/invoices", RelationKinds.Calls).Line);
        Assert.Equal(10, Relation(analysis, documentKey, "view:dbo.openinvoices", RelationKinds.Reads).Line);
        Assert.All(analysis.Relations, r => Assert.Equal(Certainty.Inferred, r.Certainty));
        Assert.Equal("Guide", analysis.Metadata["kind"]);
        Assert.Equal("Guide", analysis.Metadata["type"]);
        Assert.Equal("Webshop", analysis.Metadata["application"]);
        Assert.Equal("Billing", analysis.Title);
    }

    [Theory]
    [InlineData("service", "OrderService", "service:orderservice", EntityKinds.Service)]
    [InlineData("module", "Billing", "module:billing", EntityKinds.Module)]
    [InlineData("component", "Pdf Renderer", "module:pdf renderer", EntityKinds.Module)]
    [InlineData("Application", "Webshop", "application:webshop", EntityKinds.Application)]
    public async Task Front_matter_typed_entities(string type, string name, string expectedKey, string expectedKind)
    {
        var content = Doc("---", "type: " + type, "name: " + name, "uses: [Ledger]", "---", "# Overview", "", "Text.");

        var analysis = await AnalyzeMarkdownAsync("x/Overview.md", content);

        var entity = Entity(analysis, expectedKey);
        Assert.Equal(expectedKind, entity.Kind);
        Assert.Equal(name, entity.Name);
        Assert.Equal((1, 5), (entity.StartLine, entity.EndLine));
        Relation(analysis, DocumentKey("x/Overview.md"), expectedKey, RelationKinds.Describes);
        Assert.Equal(4, Relation(analysis, expectedKey, "any:ledger", RelationKinds.Uses).Line);
    }

    [Theory]
    // YamlDotNet reports no position for this input: the warning points at the opening delimiter.
    [InlineData("tags: [a, b", "owner: \"unterminated", 1)]
    // Syntax error with a position: mapped to the exact file line.
    [InlineData("bad: [1,", "  - y: : z", 4)]
    public async Task Malformed_front_matter_produces_warning_and_analysis_continues(string yamlLine3, string yamlLine4, int expectedLine)
    {
        var content = Doc(
            "---",                      // 1
            "title: Broken",            // 2
            yamlLine3,                  // 3
            yamlLine4,                  // 4
            "---",                      // 5
            "# Real Title",             // 6
            "",                         // 7
            "Text.");                   // 8

        var analysis = await AnalyzeMarkdownAsync("broken.md", content);

        var warning = Assert.Single(analysis.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.StartsWith("Invalid YAML front matter", warning.Message, StringComparison.Ordinal);
        Assert.Equal("markdown", warning.AnalyzerId);
        Assert.Equal(expectedLine, warning.Line);
        Assert.Equal("Real Title", analysis.Title);
        Assert.Empty(analysis.Metadata);
        Assert.Equal([new ExtractedSection(null, "Real Title", 1, 6, 8)], analysis.Sections);
        Assert.Equal((6, 8), (analysis.Chunks![0].StartLine, analysis.Chunks[0].EndLine));
    }

    [Fact]
    public async Task Non_mapping_front_matter_is_ignored_with_warning()
    {
        var analysis = await AnalyzeMarkdownAsync("list.md", Doc("---", "- a", "- b", "---", "# List"));

        var warning = Assert.Single(analysis.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(1, warning.Line);
        Assert.Equal("List", analysis.Title);
    }

    [Fact]
    public async Task Relative_links_are_resolved_against_the_document_folder()
    {
        const string path = "features/checkout/Checkout.md";
        var content = Doc(
            "# Checkout",                                                                                              // 1
            "",                                                                                                        // 2
            "See [order columns](../shared/Orders.md#columns) and the [Kundenübersicht](./Kunden%20Übersicht.md).",  // 3
            "External: [Markdig](https://github.com/xoofx/markdig), [mail](mailto:team@example.com), [top](#checkout).", // 4
            "Image: ![diagram](../img/flow.md) and [setup guide][setup] and [picture](../img/flow.png).",             // 5
            "Root link: [glossary](/glossary.md?version=2) and [escape](../../../outside.md).",                       // 6
            "Windows style: [legacy](..\\legacy\\Old.TXT) and [self](Checkout.md#top).",                             // 7
            "",                                                                                                        // 8
            "[setup]: ../../guides/setup.html");                                                                      // 9

        var analysis = await AnalyzeMarkdownAsync(path, content);
        var documentKey = DocumentKey(path);

        var orders = Relation(analysis, documentKey, "document:docs/features/shared/orders.md", RelationKinds.LinksTo);
        Assert.Equal(3, orders.Line);
        Assert.Equal(Certainty.Documented, orders.Certainty);
        Assert.Equal("order columns", Property(orders, "text"));
        Assert.Equal("columns", Property(orders, "anchor"));

        var german = Relation(analysis, documentKey, "document:docs/features/checkout/kunden übersicht.md", RelationKinds.LinksTo);
        Assert.Equal(3, german.Line);
        Assert.Equal("Kundenübersicht", Property(german, "text"));

        Assert.Equal(5, Relation(analysis, documentKey, "document:docs/guides/setup.html", RelationKinds.LinksTo).Line);
        Assert.Equal(6, Relation(analysis, documentKey, "document:docs/glossary.md", RelationKinds.LinksTo).Line);
        Assert.Equal(7, Relation(analysis, documentKey, "document:docs/features/legacy/old.txt", RelationKinds.LinksTo).Line);
        // A link to an image file is a reference to the attachment; an image of a non-image target is ignored.
        var picture = Relation(analysis, documentKey, "attachment:docs/features/img/flow.png", RelationKinds.LinksTo);
        Assert.Equal(5, picture.Line);
        Assert.Equal("picture", Property(picture, "text"));
        Assert.Equal(6, analysis.Relations.Count);

        var info = Assert.Single(analysis.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Info, info.Severity);
        Assert.Equal(6, info.Line);
        Assert.Contains("../../../outside.md", info.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Images_and_linked_files_become_attachment_references_with_alt_texts()
    {
        const string path = "guides/setup.md";
        var content = Doc(
            "# Setup",                                                                   // 1
            "",                                                                          // 2
            "![Deployment overview](img/deploy.png \"The three tiers\")",                // 3
            "",                                                                          // 4
            "See the [slides](../slides/Roadmap.pptx) and the [handbook, page 3](manual.pdf#page=3).", // 5
            "Remote images are not attachments: ![logo](https://example.com/logo.png).", // 6
            "Vector diagrams stay unlinked: ![arch](arch.svg)");                         // 7

        var analysis = await AnalyzeMarkdownAsync(path, content);
        var documentKey = DocumentKey(path);

        var image = Relation(analysis, documentKey, "attachment:docs/guides/img/deploy.png", RelationKinds.Embeds);
        Assert.Equal(3, image.Line);
        Assert.Equal("Deployment overview", Property(image, "text"));
        Assert.Equal("The three tiers", Property(image, "title"));
        Assert.Equal("true", Property(image, "attachment"));
        Assert.Equal(5, Relation(analysis, documentKey, "attachment:docs/slides/roadmap.pptx", RelationKinds.LinksTo).Line);
        var pdf = Relation(analysis, documentKey, "attachment:docs/guides/manual.pdf", RelationKinds.LinksTo);
        Assert.Equal("page=3", Property(pdf, "anchor"));
        Assert.Equal(3, analysis.Relations.Count);
    }

    [Fact]
    public async Task Fenced_code_and_html_blocks_are_delegated_and_results_merged()
    {
        var content = Doc(
            "# 1.2.3 Order Processing",                       // 1
            "",                                               // 2
            "The order workflow updates inventory.",          // 3
            "",                                               // 4
            "```sql",                                         // 5
            "CREATE TABLE sales.Orders (",                    // 6
            "    Id INT PRIMARY KEY",                         // 7
            ");",                                             // 8
            "```",                                            // 9
            "",                                               // 10
            "~~~ Mermaid {theme=dark}",                       // 11
            "flowchart TD",                                   // 12
            "    A[Create order] --> B[Commit order]",        // 13
            "~~~",                                            // 14
            "",                                               // 15
            "```",                                            // 16
            "no language",                                    // 17
            "```",                                            // 18
            "",                                               // 19
            "<div class=\"diagram\">",                        // 20
            "<p>Flow</p>",                                    // 21
            "</div>",                                         // 22
            "",                                               // 23
            "<!-- comment -->",                               // 24
            "",                                               // 25
            "- Step",                                         // 26
            "  ```csharp",                                    // 27
            "  var x = 1;",                                   // 28
            "  ```");                                         // 29
        var fragments = new RecordingFragmentAnalyzer
        {
            Respond = (language, _, firstLine) =>
            {
                if (language != "sql") return null;
                var fragment = new DocumentAnalysis { Title = "Fragment title", Numbering = "9.9", Chunks = [new ExtractedChunk(1, 1, "x", null)] };
                fragment.Sections.Add(new ExtractedSection(null, "Fragment section", 1, 1, 1));
                fragment.Entities.Add(new ExtractedEntity { Key = "table:sales.orders", Kind = EntityKinds.Table, Name = "Orders", StartLine = firstLine, Certainty = Certainty.Documented });
                fragment.Relations.Add(new ExtractedRelation { FromKey = "table:sales.orders", ToKey = "table:sales.customers", Kind = RelationKinds.ForeignKey, Line = firstLine + 1, Certainty = Certainty.Documented });
                fragment.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info, "from sql", firstLine, "sql"));
                return fragment;
            },
        };

        var analysis = await AnalyzeMarkdownAsync("orders/1.2.3 Orders.md", content, fragments);

        Assert.Equal(
        [
            ("sql", "CREATE TABLE sales.Orders (\n    Id INT PRIMARY KEY\n);", 6),
            ("mermaid", "flowchart TD\n    A[Create order] --> B[Commit order]", 12),
            ("html", "<div class=\"diagram\">\n<p>Flow</p>\n</div>", 20),
            ("csharp", "var x = 1;", 28),
        ], fragments.Calls);

        Assert.Equal("Order Processing", analysis.Title);
        Assert.Equal("1.2.3", analysis.Numbering);
        Assert.Equal([new ExtractedSection("1.2.3", "Order Processing", 1, 1, 29)], analysis.Sections);
        Assert.DoesNotContain(analysis.Chunks!, c => c.Text == "x");
        Assert.Equal(6, Entity(analysis, "table:sales.orders").StartLine);
        Assert.Equal(7, Relation(analysis, "table:sales.orders", "table:sales.customers", RelationKinds.ForeignKey).Line);
        Assert.Contains(analysis.Diagnostics, d => d.Message == "from sql" && d.Line == 6);
    }

    [Fact]
    public async Task Fragments_are_skipped_without_fragment_analyzer_and_failures_become_warnings()
    {
        var content = Doc("# Flow", "", "```mermaid", "flowchart TD", "  A --> B", "```");

        var withoutFragments = await AnalyzeMarkdownAsync("flow.md", content);
        Assert.Empty(withoutFragments.Diagnostics);
        Assert.Single(withoutFragments.Entities);

        var failing = await AnalyzeMarkdownAsync("flow.md", content, new ThrowingFragmentAnalyzer());
        var warning = Assert.Single(failing.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(4, warning.Line);
        Assert.Contains("mermaid", warning.Message, StringComparison.Ordinal);
        Assert.Equal("Flow", failing.Title);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\n  \n")]
    [InlineData("﻿")]
    public async Task Empty_files_produce_file_name_title_and_no_chunks(string content)
    {
        var analysis = await AnalyzeMarkdownAsync("docs/2.1 Empty Page.md", content);

        Assert.Equal("Empty Page", analysis.Title);
        Assert.Equal("2.1", analysis.Numbering);
        Assert.NotNull(analysis.Chunks);
        Assert.Empty(analysis.Chunks);
        Assert.Empty(analysis.Sections);
        Assert.Empty(analysis.Entities);
        Assert.Empty(analysis.Diagnostics);
        Assert.Null(analysis.Language);
    }

    [Fact]
    public async Task Crlf_line_endings_and_bom_keep_exact_line_numbers()
    {
        var content = "﻿---\r\ntitle: Bestellungen\r\nmodule: Vertrieb\r\n---\r\n# 3 Bestellungen\r\n\r\nDie Bestellungen werden täglich und nicht stündlich mit dem ERP abgeglichen.\r\n\r\n## 3.1 Ablauf\r\n\r\nDer Ablauf ist für alle Mandanten identisch.\r\n";

        var analysis = await AnalyzeMarkdownAsync("vertrieb/Bestellungen.md", content);

        Assert.Equal("Bestellungen", analysis.Title);
        Assert.Null(analysis.Numbering);
        Assert.Equal("de", analysis.Language);
        Assert.Equal(
        [
            new ExtractedSection("3", "Bestellungen", 1, 5, 11),
            new ExtractedSection("3.1", "Ablauf", 2, 9, 11),
        ], analysis.Sections);
        Assert.Equal(3, Relation(analysis, DocumentKey("vertrieb/Bestellungen.md"), "module:vertrieb", RelationKinds.PartOf).Line);
        Assert.Equal([(5, 7), (9, 11)], analysis.Chunks!.Select(c => (c.StartLine, c.EndLine)));
        Assert.DoesNotContain('\r', analysis.Chunks![0].Text);
    }

    [Fact]
    public async Task Language_is_null_when_evidence_is_weak_or_mixed()
    {
        var weak = await AnalyzeMarkdownAsync("x.md", Doc("# API", "", "GET /orders"));
        Assert.Null(weak.Language);

        var mixed = await AnalyzeMarkdownAsync("y.md", Doc("# Mixed", "", "The order and the invoice.", "", "Die Bestellung und die Rechnung."));
        Assert.Null(mixed.Language);
    }

    public static TheoryData<string> MalformedDocuments => new()
    {
        "```sql\nSELECT * FROM unclosed\n",
        "| a | b |\n|---|\n| x |\n| y | z | extra |\n",
        "\0\0binary\u0001\u0002 content\n# Heading\0\n",
        "<!-- unclosed comment\n# Not a heading?\n",
        "[link](<unclosed\n[ref]: \n",
        "#\n# \n##\n",
        "---\n---\n",
        "---\nunterminated: front matter\n",
        new string('>', 50) + " quoted\n",
        new string('-', 5000) + "\n" + new string('x', 100_000) + "\n",
        "Table: dbo.Orders\n\n| Column | Type |\n|---|---|\n| | |\n| --- | |\n",
        "| Von | Nach |\n|---|---|\n| | |\n| - | X |\n",
        "# Title\r\n\r\n\r\n",
    };

    [Theory]
    [MemberData(nameof(MalformedDocuments))]
    public async Task Malformed_documents_never_throw(string content)
    {
        var analysis = await AnalyzeMarkdownAsync("weird/doc.md", content, new RecordingFragmentAnalyzer());

        Assert.NotNull(analysis.Title);
        Assert.NotNull(analysis.Chunks);
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.All(analysis.Sections, s => Assert.True(s.StartLine >= 1 && s.EndLine >= s.StartLine));
        Assert.All(analysis.Chunks, c => Assert.True(c.StartLine >= 1 && c.EndLine >= c.StartLine));
    }

    [Fact]
    public async Task Parser_failure_produces_error_and_paragraph_fallback()
    {
        // Markdig rejects excessive nesting with an exception.
        var content = Doc("First paragraph.", "", new string('>', 2000) + " deeply quoted", "", "Last paragraph.");

        var analysis = await AnalyzeMarkdownAsync("docs/3 Nested.md", content);

        var error = Assert.Single(analysis.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.StartsWith("Markdown parsing failed", error.Message, StringComparison.Ordinal);
        Assert.Equal("Nested", analysis.Title);
        Assert.Equal("3", analysis.Numbering);
        // Paragraph chunks; the 2000-character paragraph exceeds the merge target and stays on its own.
        Assert.Equal([(1, 1), (3, 3), (5, 5)], analysis.Chunks!.Select(c => (c.StartLine, c.EndLine)));
        Assert.Empty(analysis.Sections);
    }

    [Fact]
    public async Task Oversized_front_matter_is_ignored_with_warning()
    {
        var content = Doc("---", "title: " + new string('[', 300), "---", "# Heading");

        var analysis = await AnalyzeMarkdownAsync("big.md", content);

        var warning = Assert.Single(analysis.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal(1, warning.Line);
        Assert.Equal("Heading", analysis.Title);
    }
}
