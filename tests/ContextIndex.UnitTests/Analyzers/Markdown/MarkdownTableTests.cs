// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Markdown.MarkdownTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Markdown;

public sealed class MarkdownTableTests
{
    [Fact]
    public async Task English_column_definition_table_yields_table_columns_and_foreign_keys()
    {
        var content = Doc(
            "# 2.1 Orders",                                                                  // 1
            "",                                                                              // 2
            "Table: dbo.Orders",                                                             // 3
            "Stores one row per customer order.",                                            // 4
            "",                                                                              // 5
            "| Column | Type | Nullable | PK | FK | Description |",                           // 6
            "|--------|------|----------|----|----|-------------|",                           // 7
            "| Id | int | no | yes | | Primary key |",                                        // 8
            "| CustomerId | int | no | | dbo.Customers.Id | Ordering customer |",            // 9
            "| ShippingAddressId | int | yes | | Addresses(Id) | Delivery address |",        // 10
            "| Status | nvarchar(20) NOT NULL | | | | Order status |",                       // 11
            "| Note | nvarchar(max) | yes | no | - | Free text |");                          // 12

        var analysis = await AnalyzeMarkdownAsync("schema/Orders.md", content);

        var table = Entity(analysis, "table:dbo.orders");
        Assert.Equal(EntityKinds.Table, table.Kind);
        Assert.Equal("Orders", table.Name);
        Assert.Equal("dbo.Orders", table.QualifiedName);
        Assert.Equal("Stores one row per customer order.", table.Description);
        Assert.Equal(Certainty.Documented, table.Certainty);
        Assert.Equal((3, 12), (table.StartLine, table.EndLine));
        Assert.Null(table.ContainerKey);

        var id = Entity(analysis, "column:dbo.orders.id");
        Assert.Equal(EntityKinds.Column, id.Kind);
        Assert.Equal("Id", id.Name);
        Assert.Equal("dbo.Orders.Id", id.QualifiedName);
        Assert.Equal("table:dbo.orders", id.ContainerKey);
        Assert.Equal("int", id.Signature);
        Assert.Equal("Primary key", id.Description);
        Assert.Equal((8, 8), (id.StartLine, id.EndLine));
        Assert.Equal(Certainty.Documented, id.Certainty);
        Assert.Equal("int", Property(id, "dataType"));
        Assert.Equal("false", Property(id, "nullable"));
        Assert.Equal("true", Property(id, "primaryKey"));
        Assert.Null(Property(id, "foreignKey"));
        Assert.Equal("Primary key", Property(id, "description"));

        var customer = Entity(analysis, "column:dbo.orders.customerid");
        Assert.Equal("false", Property(customer, "primaryKey"));
        Assert.Equal("dbo.Customers.Id", Property(customer, "foreignKey"));
        var columnFk = Relation(analysis, "column:dbo.orders.customerid", "column:dbo.customers.id", RelationKinds.ForeignKey);
        Assert.Equal(9, columnFk.Line);
        Assert.Equal(Certainty.Documented, columnFk.Certainty);
        Assert.Equal("documentation-table", Property(columnFk, "via"));
        var tableFk = Relation(analysis, "table:dbo.orders", "table:dbo.customers", RelationKinds.ForeignKey);
        Assert.Equal(9, tableFk.Line);
        Assert.Equal("documentation-table", Property(tableFk, "via"));

        var shipping = Entity(analysis, "column:dbo.orders.shippingaddressid");
        Assert.Equal("true", Property(shipping, "nullable"));
        Assert.Equal("Addresses.Id", Property(shipping, "foreignKey"));
        Assert.Equal(10, Relation(analysis, "column:dbo.orders.shippingaddressid", "column:addresses.id", RelationKinds.ForeignKey).Line);
        Relation(analysis, "table:dbo.orders", "table:addresses", RelationKinds.ForeignKey);

        var status = Entity(analysis, "column:dbo.orders.status");
        Assert.Equal("nvarchar(20)", status.Signature);
        Assert.Equal("false", Property(status, "nullable"));

        var note = Entity(analysis, "column:dbo.orders.note");
        Assert.Equal("true", Property(note, "nullable"));
        Assert.Equal("false", Property(note, "primaryKey"));
        Assert.Null(Property(note, "foreignKey"));

        Assert.Equal(4, analysis.Relations.Count);
        Assert.Empty(analysis.Diagnostics);
    }

    [Fact]
    public async Task German_column_definition_table_with_key_flags_and_foreign_keys()
    {
        var content = Doc(
            "# Bestellungen",                                                                       // 1
            "",                                                                                     // 2
            "Tabelle: Bestellungen",                                                                // 3
            "",                                                                                     // 4
            "Die Tabelle enthält alle Bestellungen der Kunden.",                                    // 5
            "",                                                                                     // 6
            "| Spalte | Datentyp | Pflicht | Schlüssel | Fremdschlüssel | Beschreibung |",          // 7
            "|---|---|---|---|---|---|",                                                            // 8
            "| BestellungId | int | ja | PK | | Primärschlüssel |",                                // 9
            "| KundeId | int | ja | FK | Kunden.Id | Verweis auf den Kunden |",                    // 10
            "| Bemerkung | nvarchar(200) | nein | | | Freitext |");                                 // 11

        var analysis = await AnalyzeMarkdownAsync("datenmodell/Bestellungen.md", content);

        var table = Entity(analysis, "table:bestellungen");
        Assert.Equal("Bestellungen", table.Name);
        Assert.Equal("Die Tabelle enthält alle Bestellungen der Kunden.", table.Description);
        Assert.Equal((3, 11), (table.StartLine, table.EndLine));

        var id = Entity(analysis, "column:bestellungen.bestellungid");
        Assert.Equal("true", Property(id, "primaryKey"));
        Assert.Equal("false", Property(id, "nullable"));
        Assert.Equal("int", id.Signature);
        Assert.Equal("Primärschlüssel", id.Description);

        var customer = Entity(analysis, "column:bestellungen.kundeid");
        Assert.Equal("false", Property(customer, "primaryKey"));
        Assert.Equal("false", Property(customer, "nullable"));
        Assert.Equal("Kunden.Id", Property(customer, "foreignKey"));
        Assert.Equal(10, Relation(analysis, "column:bestellungen.kundeid", "column:kunden.id", RelationKinds.ForeignKey).Line);
        Assert.Equal(10, Relation(analysis, "table:bestellungen", "table:kunden", RelationKinds.ForeignKey).Line);

        var remark = Entity(analysis, "column:bestellungen.bemerkung");
        Assert.Equal("true", Property(remark, "nullable"));
        Assert.Equal("nvarchar(200)", remark.Signature);
        Assert.Equal("de", analysis.Language);
    }

    [Fact]
    public async Task Key_flag_column_with_inline_foreign_key_targets()
    {
        var content = Doc(
            "## Table `sales.OrderLines`",                          // 1
            "",                                                     // 2
            "| Name | Type | Key | Notes |",                         // 3
            "|---|---|---|---|",                                    // 4
            "| OrderId | int | PK, FK → sales.Orders(Id) | |",      // 5
            "| LineNo | int | PK | |",                              // 6
            "| ProductId | int | FK to Products (Id) | |",          // 7
            "| WarehouseId | int | FK → Warehouses | |",            // 8
            "| Discount | decimal | | optional |");                  // 9

        var analysis = await AnalyzeMarkdownAsync("schema/lines.md", content, certainty: Certainty.Verified);

        Assert.Equal(Certainty.Verified, Entity(analysis, "table:sales.orderlines").Certainty);
        var order = Entity(analysis, "column:sales.orderlines.orderid");
        Assert.Equal("true", Property(order, "primaryKey"));
        Assert.Equal("sales.Orders.Id", Property(order, "foreignKey"));
        Relation(analysis, "column:sales.orderlines.orderid", "column:sales.orders.id", RelationKinds.ForeignKey);
        Relation(analysis, "table:sales.orderlines", "table:sales.orders", RelationKinds.ForeignKey);
        Assert.Equal("true", Property(Entity(analysis, "column:sales.orderlines.lineno"), "primaryKey"));
        Relation(analysis, "column:sales.orderlines.productid", "column:products.id", RelationKinds.ForeignKey);
        Assert.Equal("false", Property(Entity(analysis, "column:sales.orderlines.productid"), "primaryKey"));
        Assert.Equal(8, Relation(analysis, "table:sales.orderlines", "table:warehouses", RelationKinds.ForeignKey).Line);
        Assert.DoesNotContain(analysis.Relations, r => r.FromKey == "column:sales.orderlines.warehouseid");
        Assert.Equal("Warehouses", Property(Entity(analysis, "column:sales.orderlines.warehouseid"), "foreignKey"));
        var discount = Entity(analysis, "column:sales.orderlines.discount");
        Assert.Equal("false", Property(discount, "primaryKey"));
        Assert.Equal("optional", discount.Description);
        Assert.Null(Property(discount, "foreignKey"));
    }

    [Fact]
    public async Task Affirmative_foreign_key_without_target_only_sets_property()
    {
        var content = Doc("Table: Invoices", "", "| Column | FK |", "|---|---|", "| CustomerId | ja |", "| Total | |");

        var analysis = await AnalyzeMarkdownAsync("schema/invoices.md", content);

        Assert.Equal("true", Property(Entity(analysis, "column:invoices.customerid"), "foreignKey"));
        Assert.Null(Property(Entity(analysis, "column:invoices.total"), "foreignKey"));
        Assert.Empty(analysis.Relations);
    }

    [Fact]
    public async Task Table_names_from_headings_require_qualification_or_strong_columns()
    {
        var content = Doc(
            "# Data Model",                         // 1
            "",                                     // 2
            "## sales.Customers (Kunden)",          // 3
            "",                                     // 4
            "| Column | Type |",                    // 5
            "|---|---|",                            // 6
            "| Id | int |",                         // 7
            "",                                     // 8
            "## Products",                          // 9
            "",                                     // 10
            "| Column | Type | Nullable |",         // 11
            "|---|---|---|",                        // 12
            "| Sku | nvarchar(20) | no |",          // 13
            "",                                     // 14
            "## Parameters",                        // 15
            "",                                     // 16
            "| Name | Type | Description |",        // 17
            "|---|---|---|",                        // 18
            "| pageSize | int | Page size |",       // 19
            "",                                     // 20
            "## Glossary",                          // 21
            "",                                     // 22
            "| Name | Description |",               // 23
            "|---|---|",                            // 24
            "| SKU | Stock keeping unit |",         // 25
            "",                                     // 26
            "## Lookup",                            // 27
            "",                                     // 28
            "| Name | Description |",               // 29
            "|---|---|",                            // 30
            "| Code | Lookup code |");              // 31

        var analysis = await AnalyzeMarkdownAsync("model.md", content);

        var customers = Entity(analysis, "table:sales.customers");
        Assert.Equal(Certainty.Documented, customers.Certainty);
        Assert.Equal("Customers", customers.Name);
        Assert.Equal(Certainty.Documented, Entity(analysis, "column:sales.customers.id").Certainty);

        var products = Entity(analysis, "table:products");
        Assert.Equal(Certainty.Inferred, products.Certainty);
        Assert.Equal(Certainty.Inferred, Entity(analysis, "column:products.sku").Certainty);

        Assert.DoesNotContain(analysis.Entities, e => e.Key is "table:parameters" or "table:glossary" or "table:lookup" or "table:data");
        Assert.Equal(2, analysis.Entities.Count(e => e.Kind == EntityKinds.Table));
        var info = Assert.Single(analysis.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Info, info.Severity);
        Assert.Equal(17, info.Line);
    }

    [Fact]
    public async Task Context_does_not_leak_from_sibling_sections_or_earlier_tables()
    {
        var content = Doc(
            "# Schema",                         // 1
            "",                                 // 2
            "## Orders",                        // 3
            "",                                 // 4
            "Table: dbo.Orders",                // 5
            "",                                 // 6
            "| Column | Type |",                // 7
            "|---|---|",                        // 8
            "| Id | int |",                     // 9
            "",                                 // 10
            "| Column | Type |",                // 11
            "|---|---|",                        // 12
            "| Legacy | int |",                 // 13
            "",                                 // 14
            "## Notes about the import",        // 15
            "",                                 // 16
            "| Column | Type |",                // 17
            "|---|---|",                        // 18
            "| Imported | bit |");              // 19

        var analysis = await AnalyzeMarkdownAsync("schema.md", content);

        Entity(analysis, "column:dbo.orders.id");
        Assert.DoesNotContain(analysis.Entities, e => e.Key is "column:dbo.orders.legacy" or "column:dbo.orders.imported");
        Assert.Equal([11, 17], analysis.Diagnostics.Select(d => d.Line ?? 0));
    }

    [Fact]
    public async Task German_relationship_table_creates_name_only_relations()
    {
        var content = Doc(
            "# Abhängigkeiten",                                                // 1
            "",                                                                // 2
            "| Von | Nach | Beziehung | Beschreibung |",                       // 3
            "|-----|------|-----------|--------------|",                       // 4
            "| Bestellservice | Kundenservice | nutzt | Lädt Kundendaten |",   // 5
            "| Bestellservice | table:sales.Orders | schreibt | |",            // 6
            "| Lagerverwaltung | Bestellservice, Versand | ruft auf | |",      // 7
            "| Rechnungsmodul | Bestellservice | abhängig von | |",            // 8
            "| Reporting | `sales.Orders` | liest | |",                        // 9
            "| Bestellservice | Zahlungsdienst (extern) | | |");               // 10

        var analysis = await AnalyzeMarkdownAsync("architektur/abhaengigkeiten.md", content);

        var uses = Relation(analysis, "any:bestellservice", "any:kundenservice", RelationKinds.Uses);
        Assert.Equal(5, uses.Line);
        Assert.Equal(Certainty.Documented, uses.Certainty);
        Assert.Equal("nutzt", Property(uses, "label"));
        Assert.Equal("Lädt Kundendaten", uses.Description);
        Assert.Equal("schreibt", Property(Relation(analysis, "any:bestellservice", "table:sales.orders", RelationKinds.Writes), "label"));
        Assert.Equal(7, Relation(analysis, "any:lagerverwaltung", "any:bestellservice", RelationKinds.Calls).Line);
        Assert.Equal(7, Relation(analysis, "any:lagerverwaltung", "any:versand", RelationKinds.Calls).Line);
        Assert.Equal("abhängig von", Property(Relation(analysis, "any:rechnungsmodul", "any:bestellservice", RelationKinds.DependsOn), "label"));
        Relation(analysis, "any:reporting", "any:sales.orders", RelationKinds.Reads);
        var fallback = Relation(analysis, "any:bestellservice", "any:zahlungsdienst", RelationKinds.DependsOn);
        Assert.Null(fallback.Properties);
        Assert.Equal(7, analysis.Relations.Count);
        Assert.DoesNotContain(analysis.Entities, e => e.Kind == EntityKinds.Table);
    }

    [Fact]
    public async Task English_relationship_table_with_explicit_kinds()
    {
        var content = Doc(
            "| Source | Target | Relationship |",
            "|---|---|---|",
            "| service:Orders | service:Billing | calls |",
            "| class:OrderService | interface:IOrderService | implements |",
            "| Orders | Audit | flows to |",
            "| feature:Checkout | application:Webshop | part of |");

        var analysis = await AnalyzeMarkdownAsync("relations.md", content);

        Relation(analysis, "service:orders", "service:billing", RelationKinds.Calls);
        Relation(analysis, "type:orderservice", "type:iorderservice", RelationKinds.Implements);
        Relation(analysis, "any:orders", "any:audit", RelationKinds.FlowsTo);
        Relation(analysis, "feature:checkout", "application:webshop", RelationKinds.PartOf);
    }
}
