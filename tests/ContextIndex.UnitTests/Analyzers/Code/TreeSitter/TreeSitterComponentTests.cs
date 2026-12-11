// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;
using static ContextIndex.UnitTests.Analyzers.Code.TreeSitter.TreeSitterTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code.TreeSitter;

/// <summary>
/// Vue and Svelte single-file components: their script blocks are parsed with the TypeScript (<c>lang="ts"</c>) or JavaScript grammar,
/// with the line numbers of the component; template and style are sections and chunks as before.
/// </summary>
public sealed class TreeSitterComponentTests
{
    private static readonly string OrderList = Lines(
        "<template>",                                                        // 1
        "  <div class=\"orders\">",                                          // 2
        "    <OrderRow v-for=\"o in orders\" :key=\"o.id\" @click=\"select(o)\" />",  // 3
        "  </div>",                                                          // 4
        "</template>",                                                       // 5
        "",                                                                  // 6
        "<script setup lang=\"ts\">",                                        // 7
        "import { ref } from 'vue'",                                         // 8
        "import { fetchOrders, type Order } from '../api/orders'",           // 9
        "",                                                                  // 10
        "const orders = ref<Order[]>([])",                                   // 11
        "",                                                                  // 12
        "function select(order: Order) {",                                   // 13
        "  const local = () => order.id",                                    // 14
        "  load()",                                                          // 15
        "}",                                                                 // 16
        "",                                                                  // 17
        "async function load(): Promise<void> {",                            // 18
        "  orders.value = await fetchOrders()",                              // 19
        "}",                                                                 // 20
        "</script>",                                                         // 21
        "",                                                                  // 22
        "<style scoped>",                                                    // 23
        ".orders { display: flex; }",                                        // 24
        "</style>");                                                         // 25

    [Fact]
    public void Vue_script_setup_in_typescript_keeps_the_component_lines_and_blocks()
    {
        const string M = "src.components.orderlist";
        var analysis = AnalyzeTree("src/components/OrderList.vue", OrderList);
        analysis.HasEntity($"library:{M}", EntityKinds.Library, 1, 25);
        analysis.HasEntity($"function:{M}.select", EntityKinds.Function, 13, 16);
        analysis.HasEntity($"function:{M}.load", EntityKinds.Function, 18, 20);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "local");
        Assert.Equal(["template", "script", "select", "load", "style"], analysis.Sections.Select(s => s.Title));
        Assert.Equal((23, 25), analysis.Sections.Where(s => s.Title == "style").Select(s => (s.StartLine, s.EndLine)).Single());
        Assert.Contains(analysis.Chunks!, c => c.StartLine == 1 && c.HeadingPath == "template");
        Assert.Equal([$"function:{M}.select -> function:{M}.load"], analysis.Calls().Distinct());
        // Same declarations and imports as the structural analysis of the component.
        var structural = Analyze("src/components/OrderList.vue", OrderList);
        Assert.Equal(structural.Shape(), analysis.Shape());
        Assert.Equal(structural.Imports(), analysis.Imports());
        Assert.Equal(structural.Sections.Select(s => (s.Title, s.StartLine, s.EndLine)), analysis.Sections.Select(s => (s.Title, s.StartLine, s.EndLine)));
    }

    [Fact]
    public void Component_calls_reach_the_typescript_and_javascript_modules_they_import()
    {
        var graph = CallGraph(
            ("src/components/OrderList.vue", OrderList),
            ("src/api/orders.ts", Lines("export interface Order { id: number }", "export async function fetchOrders(): Promise<Order[]> { return [] }")),
            ("src/routes/Counter.svelte", Lines(
                "<script>",
                "  import { increment } from '../lib/counter.js';",
                "  let count = 0;",
                "  function handleClick() {",
                "    count = increment(count);",
                "  }",
                "</script>",
                "",
                "<button on:click={handleClick}>{count}</button>")),
            ("src/lib/counter.js", Lines("export function increment(n) { return n + 1 }")));
        Assert.Equal(["function:src.components.orderlist.load -> function:src.api.orders.fetchorders"], graph["src/components/OrderList.vue"].Calls());
        Assert.Equal(["function:src.routes.counter.handleclick -> function:src.lib.counter.increment"], graph["src/routes/Counter.svelte"].Calls());
        Assert.All(graph["src/routes/Counter.svelte"].Relations, r => Assert.Equal("svelte", r.Properties!["language"]));
    }

    [Fact]
    public void Svelte_with_lang_ts_uses_the_typescript_grammar()
    {
        var analysis = AnalyzeTree("src/lib/Card.svelte", Lines(
            "<script lang=\"ts\">",                                   // 1
            "  interface Props { title: string }",                    // 2
            "  let { title }: Props = $props();",                     // 3
            "  function shout(text: string): string {",               // 4
            "    return text.toUpperCase() as string;",               // 5
            "  }",                                                    // 6
            "</script>",                                              // 7
            "",                                                       // 8
            "<h1>{shout(title)}</h1>"));                              // 9
        analysis.HasEntity("type:src.lib.card.props", EntityKinds.Interface, 2, 2);
        analysis.HasEntity("function:src.lib.card.shout", EntityKinds.Function, 4, 6);
    }

    [Fact]
    public void A_template_on_one_line_ends_on_that_line()
    {
        var component = Lines("<template><div /></template>", "<script setup>", "function persist() {}", "</script>");
        var analysis = AnalyzeTree("src/View.vue", component);
        analysis.HasEntity("function:src.view.persist", EntityKinds.Function, 3, 3);
        Assert.Equal([("template", 1, 1), ("script", 2, 4)], analysis.Sections.Where(s => s.Title is "template" or "script").Select(s => (s.Title, s.StartLine, s.EndLine)));
        Assert.Equal(analysis.Shape(), Analyze("src/View.vue", component).Shape());
    }
}
