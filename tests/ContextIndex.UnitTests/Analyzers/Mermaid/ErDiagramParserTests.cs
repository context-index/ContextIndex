// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Mermaid.DiagramTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Mermaid;

public sealed class ErDiagramParserTests
{
    private static readonly string Schema = Lines(
        "---",
        "title: Order Schema",
        "---",
        "erDiagram",
        "    CUSTOMER ||--o{ ORDER : places",
        "    ORDER ||--|{ LINE-ITEM : contains",
        "    CUSTOMER }|..|{ DELIVERY-ADDRESS : uses",
        "    PRODUCT |o--o| WARRANTY : \"has optional\"",
        "    ORDER }o--|| PAYMENT-TERMS : \"uses terms\"",
        "    CUSTOMER ||--|| ACCOUNT : owns",
        "    LINE-ITEM }o..|| PRODUCT : \"ordered as\"",
        "    SUPPLIER o|--o{ PRODUCT : supplies",
        "    CAR 1 to zero or more NAMED-DRIVER : allows",
        "    PERSON only one optionally to one or more NAMED-DRIVER : is",
        "    CUSTOMER[\"Customer\"] {",
        "        string id PK \"customer number\"",
        "        string name",
        "        string email UK",
        "    }",
        "    ORDER {",
        "        int id PK",
        "        string customer_id FK \"references CUSTOMER\"",
        "        varchar(32) status",
        "    }",
        "    LINE-ITEM { int order_id PK, FK string product_id PK, FK int quantity }",
        "    WAREHOUSE");

    private readonly MermaidDiagramParser parser = new();

    [Fact]
    public void Maps_entities_to_tables_and_attributes_to_columns()
    {
        var analysis = parser.Parse(Context(), Schema, 20);

        AssertNoWarnings(analysis);
        var diagram = Entity(analysis, Diagram(20));
        Assert.Equal("Order Schema", diagram.Name);
        Assert.Equal("erDiagram", Prop(diagram, "diagramType"));

        var customer = Entity(analysis, "table:customer");
        Assert.Equal(EntityKinds.Table, customer.Kind);
        Assert.Equal("CUSTOMER", customer.Name);
        Assert.Equal("Customer", Prop(customer, "alias"));
        Assert.Equal(24, customer.StartLine);
        Assert.Equal(38, customer.EndLine);
        Assert.Equal(Diagram(20), customer.ContainerKey);
        Assert.Equal(Certainty.Documented, customer.Certainty);

        var id = Entity(analysis, "column:customer.id");
        Assert.Equal(EntityKinds.Column, id.Kind);
        Assert.Equal("id", id.Name);
        Assert.Equal("table:customer", id.ContainerKey);
        Assert.Equal(35, id.StartLine);
        Assert.Equal("string", Prop(id, "dataType"));
        Assert.Equal("true", Prop(id, "primaryKey"));
        Assert.Null(Prop(id, "foreignKey"));
        Assert.Equal("customer number", Prop(id, "comment"));
        Assert.Equal(Certainty.Documented, id.Certainty);

        Assert.Null(Prop(Entity(analysis, "column:customer.name"), "primaryKey"));
        Assert.Equal("true", Prop(Entity(analysis, "column:customer.email"), "unique"));

        var customerId = Entity(analysis, "column:order.customer_id");
        Assert.Equal("true", Prop(customerId, "foreignKey"));
        Assert.Equal("references CUSTOMER", Prop(customerId, "comment"));
        Assert.Equal(41, customerId.StartLine);
        Assert.Equal("varchar(32)", Prop(Entity(analysis, "column:order.status"), "dataType"));

        var orderId = Entity(analysis, "column:line-item.order_id");
        Assert.Equal("true", Prop(orderId, "primaryKey"));
        Assert.Equal("true", Prop(orderId, "foreignKey"));
        Assert.Equal(44, orderId.StartLine);
        var productId = Entity(analysis, "column:line-item.product_id");
        Assert.Equal("true", Prop(productId, "primaryKey"));
        Assert.Equal("true", Prop(productId, "foreignKey"));
        Assert.Equal("int", Prop(Entity(analysis, "column:line-item.quantity"), "dataType"));
        Assert.Equal(44, Entity(analysis, "table:line-item").EndLine);

        Entity(analysis, "table:warehouse");
        Assert.Equal(13, analysis.Entities.Count(e => e.Kind == EntityKinds.Table));
        Assert.Equal(9, analysis.Entities.Count(e => e.Kind == EntityKinds.Column));
    }

    [Fact]
    public void Relationships_point_from_the_many_side_to_the_one_side()
    {
        var analysis = parser.Parse(Context(), Schema, 20);

        void References(string from, string to, string cardinality, string? label, bool identifying, int line, bool unknownDirection = false)
        {
            var relation = Relation(analysis, "table:" + from, "table:" + to);
            Assert.Equal(RelationKinds.References, relation.Kind);
            Assert.Equal(Certainty.Documented, relation.Certainty);
            Assert.Equal(cardinality, Prop(relation, "cardinality"));
            Assert.Equal(label, Prop(relation, "label"));
            Assert.Equal(identifying ? "true" : "false", Prop(relation, "identifying"));
            Assert.Equal(unknownDirection ? "unknown" : null, Prop(relation, "direction"));
            Assert.Equal(line, relation.Line);
        }

        References("order", "customer", "||--o{", "places", true, 24);
        References("line-item", "order", "||--|{", "contains", true, 25);
        References("customer", "delivery-address", "}|..|{", "uses", false, 26, unknownDirection: true);
        References("product", "warranty", "|o--o|", "has optional", true, 27, unknownDirection: true);
        References("order", "payment-terms", "}o--||", "uses terms", true, 28);
        References("customer", "account", "||--||", "owns", true, 29, unknownDirection: true);
        References("line-item", "product", "}o..||", "ordered as", false, 30);
        References("product", "supplier", "o|--o{", "supplies", true, 31);
        References("named-driver", "car", "1 to zero or more", "allows", true, 32);
        References("named-driver", "person", "only one optionally to one or more", "is", false, 33);
        Assert.Equal(10, analysis.Relations.Count);
        Assert.DoesNotContain(analysis.Relations, r => r.FromKey == "table:customer" && r.ToKey == "table:order");
    }

    [Fact]
    public void Malformed_er_statements_produce_warnings_without_losing_valid_facts()
    {
        var text = Lines(
            "erDiagram",
            "    CUSTOMER ||--o{ : missing target",
            "    CUSTOMER <> ORDER : bad",
            "    ORDER {",
            "        int",
            "        \"stray comment\"",
            "        string number",
            "    ORDER ||--|{ ITEM : has");

        var analysis = parser.Parse(Context(), text, 1);

        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 2);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 3);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 5);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 6);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 4 && d.Message.Contains("not closed"));
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        Assert.Equal(7, Entity(analysis, "column:order.number").StartLine);
        Assert.Equal(7, Entity(analysis, "table:order").EndLine);
        Assert.Equal(8, Relation(analysis, "table:item", "table:order").Line);
        Assert.DoesNotContain(analysis.Entities, e => e.Kind == EntityKinds.Column && e.Name.Contains('|'));
    }
}
