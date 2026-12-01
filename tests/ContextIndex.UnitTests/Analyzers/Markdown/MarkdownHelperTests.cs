// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Markdown;
using ContextIndex.Core.Knowledge;

namespace ContextIndex.UnitTests.Analyzers.Markdown;

public sealed class MarkdownHelperTests
{
    [Theory]
    [InlineData("dbo.Customers.Id", "dbo.Customers", "Id")]
    [InlineData("Customers(Id)", "Customers", "Id")]
    [InlineData("dbo.Customers (Id)", "dbo.Customers", "Id")]
    [InlineData("Customers.Id", "Customers", "Id")]
    [InlineData("→ Customers.Id", "Customers", "Id")]
    [InlineData("-> [dbo].[Customers].[Id]", "dbo.Customers", "Id")]
    [InlineData("FK → Customers", "Customers", null)]
    [InlineData("FK to Customers (Id)", "Customers", "Id")]
    [InlineData("Customers", "Customers", null)]
    [InlineData("Kunden.Id", "Kunden", "Id")]
    [InlineData("verweist auf Kunden(Id)", "Kunden", "Id")]
    [InlineData("Customers.Id (optional)", "Customers", "Id")]
    [InlineData("`Customers.Id`", "Customers", "Id")]
    public void Foreign_key_targets_are_parsed(string text, string table, string? column)
    {
        var target = DocumentationTables.ParseForeignKeyTarget(text);

        Assert.NotNull(target);
        Assert.Equal(table, target.Table);
        Assert.Equal(column, target.Column);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ja")]
    [InlineData("yes")]
    [InlineData("-")]
    [InlineData("FK")]
    public void Foreign_key_without_target(string text) => Assert.Null(DocumentationTables.ParseForeignKeyTarget(text));

    [Theory]
    [InlineData("Table: dbo.Orders", false, "dbo.Orders", true)]
    [InlineData("Tabelle: Orders", false, "Orders", true)]
    [InlineData("Table `sales.Orders`", false, "sales.Orders", true)]
    [InlineData("Table: `sales.Orders` – all orders", false, "sales.Orders", true)]
    [InlineData("Tabelle „Orders“", false, "Orders", true)]
    [InlineData("Tabelle „Orders“ speichert alle Bestellungen.", false, "Orders", true)]
    [InlineData("Orders table", false, "Orders", true)]
    [InlineData("Orders-Tabelle:", false, "Orders", true)]
    [InlineData("Tabelle Orders", false, "Orders", true)]
    [InlineData("Database table: [dbo].[Order Items]", false, "[dbo].[Order Items]", true)]
    [InlineData("Tabelle: Bestellungen (Orders)", false, "Bestellungen", true)]
    [InlineData("dbo.Orders", true, "dbo.Orders", false)]
    [InlineData("sales.Orders (Bestellungen)", true, "sales.Orders", false)]
    [InlineData("Orders", true, "Orders", false)]
    public void Table_name_context_is_recognized(string text, bool isHeading, string name, bool isExplicit)
    {
        var match = DocumentationTables.MatchTableName(text, 7, isHeading);

        Assert.NotNull(match);
        Assert.Equal(name, match.Name);
        Assert.Equal(isExplicit, match.Explicit);
        Assert.Equal(7, match.Line);
    }

    [Theory]
    [InlineData("The following table:", false)]
    [InlineData("Die folgende Tabelle zeigt alle Spalten.", false)]
    [InlineData("Tabelle: Übersicht der Felder", false)]
    [InlineData("Table of contents", false)]
    [InlineData("This table lists the columns.", false)]
    [InlineData("See table:", false)]
    [InlineData("Table A: Orders", false)]
    [InlineData("dbo.Orders", false)]
    [InlineData("Columns", true)]
    [InlineData("Spalten", true)]
    [InlineData("Customer Management", true)]
    public void Non_table_context_is_rejected(string text, bool isHeading) =>
        Assert.Null(DocumentationTables.MatchTableName(text, 1, isHeading));

    [Theory]
    [InlineData("uses", RelationKinds.Uses)]
    [InlineData("nutzt", RelationKinds.Uses)]
    [InlineData("verwendet", RelationKinds.Uses)]
    [InlineData("calls", RelationKinds.Calls)]
    [InlineData("ruft auf", RelationKinds.Calls)]
    [InlineData("reads", RelationKinds.Reads)]
    [InlineData("liest", RelationKinds.Reads)]
    [InlineData("writes", RelationKinds.Writes)]
    [InlineData("schreibt", RelationKinds.Writes)]
    [InlineData("depends on", RelationKinds.DependsOn)]
    [InlineData("abhängig von", RelationKinds.DependsOn)]
    [InlineData("hängt ab von", RelationKinds.DependsOn)]
    [InlineData("references", RelationKinds.References)]
    [InlineData("referenziert", RelationKinds.References)]
    [InlineData("implements", RelationKinds.Implements)]
    [InlineData("inherits", RelationKinds.Inherits)]
    [InlineData("flows to", RelationKinds.FlowsTo)]
    [InlineData("foreign key", RelationKinds.ForeignKey)]
    [InlineData("Fremdschlüssel", RelationKinds.ForeignKey)]
    [InlineData("", RelationKinds.DependsOn)]
    [InlineData("whatever", RelationKinds.DependsOn)]
    public void Relation_kinds_are_mapped(string text, string expected) =>
        Assert.Equal(expected, DocumentationTables.MapRelationKind(text));

    [Theory]
    [InlineData("Payment Service", "any:payment service")]
    [InlineData("`OrderService`", "any:orderservice")]
    [InlineData("table:sales.Orders", "table:sales.orders")]
    [InlineData("Table:[sales].[Orders]", "table:sales.orders")]
    [InlineData("view:dbo.vOpenOrders", "view:dbo.vopenorders")]
    [InlineData("column:sales.Orders.CustomerId", "column:sales.orders.customerid")]
    [InlineData("class:MyApp.OrderService", "type:myapp.orderservice")]
    [InlineData("service:Billing", "service:billing")]
    [InlineData("component:Pdf", "module:pdf")]
    [InlineData("procedure:dbo.usp_CreateOrder", "procedure:dbo.usp_createorder")]
    [InlineData("any:Orders", "any:orders")]
    [InlineData("queue:order-events", "queue:order-events")]
    [InlineData("Orders: main table", "any:orders: main table")]
    [InlineData("https://example.com", "any:https://example.com")]
    public void Reference_values_follow_kind_or_any_convention(string value, string expected) =>
        Assert.Equal(expected, ReferenceKeys.Parse(value));

    [Theory]
    [InlineData("features/checkout/Checkout.md", "../shared/Orders.md#columns", "features/shared/Orders.md", "columns")]
    [InlineData("features/checkout/Checkout.md", "./Kunden%20Übersicht.md", "features/checkout/Kunden Übersicht.md", null)]
    [InlineData("features/checkout/Checkout.md", "<../a b/c.sql>", "features/a b/c.sql", null)]
    [InlineData("features\\checkout\\Checkout.md", "..\\shared\\Orders.cs", "features/shared/Orders.cs", null)]
    [InlineData("features/Checkout.md", "/api/Index.html?x=1#top", "api/Index.html", "top")]
    [InlineData("Root.md", "diagrams/flow.mmd", "diagrams/flow.mmd", null)]
    [InlineData("a/b.md", "../lib/main.dart", "lib/main.dart", null)]
    public void Links_are_resolved(string current, string url, string expected, string? anchor)
    {
        Assert.Equal(LinkResolution.Resolved, MarkdownLinkResolver.Resolve(current, url, out var path, out var actualAnchor));
        Assert.Equal(expected, path);
        Assert.Equal(anchor, actualAnchor);
    }

    [Theory]
    [InlineData("https://example.com/a.md")]
    [InlineData("HTTP://example.com/a.md")]
    [InlineData("mailto:team@example.com")]
    [InlineData("ftp://host/a.txt")]
    [InlineData("data:text/plain;base64,AAAA")]
    [InlineData("file:///c:/docs/a.md")]
    [InlineData("C:/docs/a.md")]
    [InlineData("//cdn.example.com/a.md")]
    [InlineData("#section")]
    [InlineData("image.png")]
    [InlineData("folder/")]
    [InlineData("")]
    public void Links_are_ignored(string url) =>
        Assert.Equal(LinkResolution.Ignored, MarkdownLinkResolver.Resolve("docs/a.md", url, out _, out _));

    [Fact]
    public void Links_escaping_the_root_are_reported()
    {
        Assert.Equal(LinkResolution.EscapesRoot, MarkdownLinkResolver.Resolve("a/b.md", "../../c.md", out _, out _));
        Assert.Equal(LinkResolution.EscapesRoot, MarkdownLinkResolver.Resolve("b.md", "../c.md", out _, out _));
    }
}
