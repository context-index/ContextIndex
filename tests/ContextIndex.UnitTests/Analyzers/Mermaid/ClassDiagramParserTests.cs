// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Mermaid.DiagramTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Mermaid;

public sealed class ClassDiagramParserTests
{
    private static readonly string Model = Lines(
        "classDiagram",
        "    direction RL",
        "    class Animal {",
        "        <<abstract>>",
        "        +String name",
        "        +int age",
        "        +makeSound() void",
        "    }",
        "    class Duck",
        "    Duck : +swim()",
        "    Duck : +String beakColor",
        "    class Order { +int id +save() bool }",
        "    class Repository~T~",
        "    class IShape",
        "    <<interface>> IShape",
        "    Animal <|-- Duck",
        "    Fish --|> Animal",
        "    Circle ..|> IShape",
        "    IShape <|.. Square",
        "    Order *-- LineItem : contains",
        "    Team o-- Player",
        "    Customer \"1\" --> \"*\" Order : places",
        "    Order ..> PaymentService : uses",
        "    Repository~T~ <-- OrderService",
        "    Car -- Engine",
        "    Logger .. Formatter",
        "    Wheel --* Car",
        "    Crew --o Ship",
        "    namespace Shapes {",
        "        class Triangle",
        "    }",
        "    note for Duck \"can fly\"",
        "    class `Payment Provider`");

    private readonly MermaidDiagramParser parser = new();

    [Fact]
    public void Classes_become_uml_class_nodes_with_members()
    {
        var analysis = parser.Parse(Context(), Model, 1);

        AssertNoWarnings(analysis);
        Assert.Equal("classDiagram", Prop(Entity(analysis, Diagram(1)), "diagramType"));

        var animal = Entity(analysis, Node("Animal"));
        Assert.Equal(EntityKinds.DiagramNode, animal.Kind);
        Assert.Equal("true", Prop(animal, "umlClass"));
        Assert.Equal("+String name;+int age;+makeSound() void", Prop(animal, "members"));
        Assert.Equal("abstract", Prop(animal, "stereotype"));
        Assert.Equal(3, animal.StartLine);
        Assert.Equal(8, animal.EndLine);
        Assert.Equal(Diagram(1), animal.ContainerKey);

        Assert.Equal("+swim();+String beakColor", Prop(Entity(analysis, Node("Duck")), "members"));
        Assert.Equal(9, Entity(analysis, Node("Duck")).StartLine);
        var order = Entity(analysis, Node("Order"));
        Assert.Equal("+int id;+save() bool", Prop(order, "members"));
        Assert.Equal(12, order.StartLine);
        Assert.Equal("T", Prop(Entity(analysis, Node("Repository")), "generic"));
        Assert.Equal("interface", Prop(Entity(analysis, Node("IShape")), "stereotype"));

        var shapes = Entity(analysis, Node("Shapes"));
        Assert.Equal("true", Prop(shapes, "namespace"));
        Assert.Null(Prop(shapes, "umlClass"));
        Assert.Equal(29, shapes.StartLine);
        Assert.Equal(31, shapes.EndLine);
        Assert.Equal(shapes.Key, Entity(analysis, Node("Triangle")).ContainerKey);
        Assert.Equal("Payment Provider", Entity(analysis, Node("Payment Provider")).Name);

        var depicts = Relation(analysis, Node("Duck"), "any:duck");
        Assert.Equal(RelationKinds.Depicts, depicts.Kind);
        Assert.Equal(Certainty.Inferred, depicts.Certainty);
        Assert.DoesNotContain(analysis.Relations, r => r.FromKey == shapes.Key && r.Kind == RelationKinds.Depicts);
    }

    [Fact]
    public void Uml_relations_map_to_relation_kinds_and_directions()
    {
        var analysis = parser.Parse(Context(), Model, 1);

        void Uml(string from, string to, string kind, string uml, string arrow, int line, string? label = null)
        {
            var relation = Relation(analysis, Node(from), Node(to));
            Assert.Equal(kind, relation.Kind);
            Assert.Equal(uml, Prop(relation, "uml"));
            Assert.Equal(arrow, Prop(relation, "arrow"));
            Assert.Equal(label, Prop(relation, "label"));
            Assert.Equal(line, relation.Line);
            Assert.Equal(Certainty.Documented, relation.Certainty);
        }

        Uml("Duck", "Animal", RelationKinds.Inherits, "inheritance", "<|--", 16);
        Uml("Fish", "Animal", RelationKinds.Inherits, "inheritance", "--|>", 17);
        Uml("Circle", "IShape", RelationKinds.Implements, "realization", "..|>", 18);
        Uml("Square", "IShape", RelationKinds.Implements, "realization", "<|..", 19);
        Uml("Order", "LineItem", RelationKinds.Uses, "composition", "*--", 20, "contains");
        Uml("Team", "Player", RelationKinds.Uses, "aggregation", "o--", 21);
        Uml("Customer", "Order", RelationKinds.Uses, "association", "-->", 22, "places");
        Uml("Order", "PaymentService", RelationKinds.DependsOn, "dependency", "..>", 23, "uses");
        Uml("OrderService", "Repository", RelationKinds.Uses, "association", "<--", 24);
        Uml("Car", "Engine", RelationKinds.Uses, "link", "--", 25);
        Uml("Logger", "Formatter", RelationKinds.DependsOn, "dashed-link", "..", 26);
        Uml("Car", "Wheel", RelationKinds.Uses, "composition", "--*", 27);
        Uml("Ship", "Crew", RelationKinds.Uses, "aggregation", "--o", 28);

        var places = Relation(analysis, Node("Customer"), Node("Order"));
        Assert.Equal("1", Prop(places, "fromCardinality"));
        Assert.Equal("*", Prop(places, "toCardinality"));
        Assert.Equal("unknown", Prop(Relation(analysis, Node("Car"), Node("Engine")), "direction"));
        Assert.Null(Prop(places, "direction"));
        Assert.DoesNotContain(analysis.Relations, r => r.FromKey == Node("Animal") && r.ToKey == Node("Duck"));
    }

    [Fact]
    public void Malformed_class_statements_warn()
    {
        var text = Lines(
            "classDiagram",
            "    class",
            "    A ~~ B",
            "    A <|--",
            "    class Broken {",
            "        +int x");

        var analysis = parser.Parse(Context(), text, 1);

        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 2);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 3);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 4);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 5 && d.Message.Contains("Broken"));
        Assert.Equal("+int x", Prop(Entity(analysis, Node("Broken")), "members"));
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }
}
