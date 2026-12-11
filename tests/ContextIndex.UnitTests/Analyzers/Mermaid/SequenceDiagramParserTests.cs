// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Mermaid.DiagramTestSupport;

namespace ContextIndex.UnitTests.Analyzers.Mermaid;

public sealed class SequenceDiagramParserTests
{
    private static readonly string Checkout = Lines(
        "sequenceDiagram",
        "    title Checkout flow",
        "    autonumber",
        "    actor U as User",
        "    participant \"Order Service\" as OS",
        "    participant DB as Database",
        "    participant PaymentGateway",
        "    U->>+OS: Place order",
        "    loop Retry up to 3 times",
        "        OS->>DB: Insert order",
        "        DB-->>OS: OK",
        "    end",
        "    alt card accepted",
        "        OS-)PaymentGateway: charge(card)",
        "        PaymentGateway--)OS: approved",
        "    else declined",
        "        OS-xU: decline",
        "    end",
        "    opt notify",
        "        OS->>Mailer: send confirmation",
        "    end",
        "    par parallel",
        "        OS->>DB: Update stock",
        "    and audit",
        "        OS->>Audit Log: log",
        "    end",
        "    Note right of OS: async processing",
        "    critical lock",
        "        OS->>DB: Lock row",
        "    option timeout",
        "        OS->>U: retry later",
        "    end",
        "    break failure",
        "        OS-->>U: error",
        "    end",
        "    rect rgb(200, 220, 255)",
        "        U->>OS: Track order",
        "    end",
        "    OS-->>-U: Order confirmation",
        "    create participant Courier",
        "    OS->>Courier: dispatch",
        "    destroy Courier",
        "    box Aqua Partners",
        "        participant Bank",
        "    end",
        "    activate Bank",
        "    deactivate Bank");

    private readonly MermaidDiagramParser parser = new();

    [Fact]
    public void Participants_and_aliases_become_diagram_nodes()
    {
        var analysis = parser.Parse(Context(), Checkout, 1);

        AssertNoWarnings(analysis);
        var diagram = Entity(analysis, Diagram(1));
        Assert.Equal("Checkout flow", diagram.Name);
        Assert.Equal("sequenceDiagram", Prop(diagram, "diagramType"));

        var user = Entity(analysis, Node("U"));
        Assert.Equal("User", user.Name);
        Assert.Equal("actor", Prop(user, "participantType"));
        Assert.Equal("User", Prop(user, "alias"));
        Assert.Equal("U", Prop(user, "nodeId"));
        Assert.Equal(4, user.StartLine);
        Assert.Equal(Diagram(1), user.ContainerKey);

        var orderService = Entity(analysis, Node("OS"));
        Assert.Equal("Order Service", orderService.Name);
        Assert.Equal("participant", Prop(orderService, "participantType"));
        Assert.Equal("OS", Prop(orderService, "alias"));
        Assert.Equal(5, orderService.StartLine);

        Assert.Equal("Database", Entity(analysis, Node("DB")).Name);
        Assert.Equal("PaymentGateway", Entity(analysis, Node("PaymentGateway")).Name);
        var mailer = Entity(analysis, Node("Mailer"));
        Assert.Equal("participant", Prop(mailer, "participantType"));
        Assert.Equal(20, mailer.StartLine);
        Assert.Equal("Audit Log", Entity(analysis, Node("Audit Log")).Name);
        Assert.Equal(40, Entity(analysis, Node("Courier")).StartLine);
        Assert.Equal(44, Entity(analysis, Node("Bank")).StartLine);
        Assert.Equal(8, analysis.Entities.Count(e => e.Kind == EntityKinds.DiagramNode));
    }

    [Fact]
    public void Messages_become_deduplicated_calls_and_replies_are_folded_into_the_call()
    {
        var analysis = parser.Parse(Context(Certainty.Documented), Checkout, 1);

        var placeOrder = Relation(analysis, Node("U"), Node("OS"));
        Assert.Equal(RelationKinds.Calls, placeOrder.Kind);
        Assert.Equal("Place order", Prop(placeOrder, "message"));
        Assert.Equal("->>", Prop(placeOrder, "arrow"));
        Assert.Equal("2", Prop(placeOrder, "count"));
        Assert.Equal(8, placeOrder.Line);
        Assert.Equal(Certainty.Documented, placeOrder.Certainty);

        var insert = Relation(analysis, Node("OS"), Node("DB"));
        Assert.Equal("Insert order", Prop(insert, "message"));
        Assert.Equal("3", Prop(insert, "count"));
        Assert.Equal("1", Prop(insert, "replies"));
        Assert.Equal("OK", Prop(insert, "replyMessage"));
        Assert.Equal(10, insert.Line);
        Assert.DoesNotContain(analysis.Relations, r => r.FromKey == Node("DB") && r.ToKey == Node("OS"));

        var charge = Relation(analysis, Node("OS"), Node("PaymentGateway"));
        Assert.Equal("-)", Prop(charge, "arrow"));
        Assert.Equal("charge(card)", Prop(charge, "message"));
        Assert.Equal("approved", Prop(charge, "replyMessage"));
        Assert.DoesNotContain(analysis.Relations, r => r.FromKey == Node("PaymentGateway"));

        var toUser = Relation(analysis, Node("OS"), Node("U"));
        Assert.Equal("decline", Prop(toUser, "message"));
        Assert.Equal("-x", Prop(toUser, "arrow"));
        Assert.Equal("4", Prop(toUser, "count"));
        Assert.Equal(17, toUser.Line);

        Assert.Equal(20, Relation(analysis, Node("OS"), Node("Mailer")).Line);
        Assert.Equal("log", Prop(Relation(analysis, Node("OS"), Node("Audit Log")), "message"));
        Assert.Equal("dispatch", Prop(Relation(analysis, Node("OS"), Node("Courier")), "message"));
        Assert.Equal(7, analysis.Relations.Count);
        Assert.All(analysis.Relations, r => Assert.Equal(RelationKinds.Calls, r.Kind));
    }

    [Fact]
    public void Bidirectional_arrows_hyphenated_names_and_unmatched_blocks()
    {
        var text = Lines(
            "sequenceDiagram",
            "    web-app<<->>order-svc: sync",
            "    order-svc->>x-ray: trace",
            "    end",
            "    loop forever",
            "    order-svc->>",
            "    this is not a message");

        var analysis = parser.Parse(Context(), text, 1);

        var sync = Relation(analysis, Node("web-app"), Node("order-svc"));
        Assert.Equal("<<->>", Prop(sync, "arrow"));
        Assert.Equal("true", Prop(sync, "bidirectional"));
        Assert.Equal("trace", Prop(Relation(analysis, Node("order-svc"), Node("x-ray")), "message"));
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 4);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 5 && d.Message.Contains("loop"));
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 6);
        Assert.Contains(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Warning && d.Line == 7);
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
    }
}
