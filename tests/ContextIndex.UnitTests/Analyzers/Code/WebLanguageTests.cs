// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Code;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code;

/// <summary>TypeScript, JavaScript, Vue and Svelte.</summary>
public sealed class WebLanguageTests
{
    internal static readonly string TypeScript = Lines(
        "import { Order, OrderLine } from './models/order';",           // 1
        "import type { Repo } from '../repo';",                         // 2
        "import * as fs from 'node:fs';",                               // 3
        "import React from 'react';",                                   // 4
        "const merge = require('lodash/merge');",                       // 5
        "",                                                             // 6
        "/** Computes totals. */",                                      // 7
        "export interface PriceCalculator extends Base<Order> {",       // 8
        "  total(order: Order): number;",                               // 9
        "}",                                                            // 10
        "",                                                             // 11
        "@Injectable()",                                                // 12
        "export class OrderService extends BaseService implements PriceCalculator, Disposable {", // 13
        "  private readonly cache = new Map<string, Order>();",         // 14
        "",                                                             // 15
        "  constructor(private repo: Repo) {",                          // 16
        "    super();",                                                 // 17
        "  }",                                                          // 18
        "",                                                             // 19
        "  async save(order: Order): Promise<void> {",                  // 20
        "    if (order.lines.length === 0) {",                          // 21
        "      throw new Error(\"empty { order\");",                    // 22
        "    }",                                                        // 23
        "    await this.repo.save(order); // } not a brace",           // 24
        "  }",                                                          // 25
        "",                                                             // 26
        "  handle = (e: Event) => {",                                   // 27
        "    console.log(`value ${e} }`);",                             // 28
        "  };",                                                         // 29
        "}",                                                            // 30
        "",                                                             // 31
        "export type OrderId = string | number;",                       // 32
        "",                                                             // 33
        "export function createService(repo: Repo): OrderService {",    // 34
        "  const helper = () => 1;",                                    // 35
        "  return new OrderService(repo);",                             // 36
        "}",                                                            // 37
        "",                                                             // 38
        "export const formatPrice = (value: number): string => `${value} CHF`;", // 39
        "",                                                             // 40
        "export enum Status {",                                         // 41
        "  Open,",                                                      // 42
        "  Closed,",                                                    // 43
        "}");                                                           // 44

    private const string Module = "src.services.order-service";

    [Fact]
    public void TypeScript_declarations_have_kinds_keys_and_line_ranges()
    {
        var analysis = Analyze("src/services/order-service.ts", TypeScript);
        analysis.HasEntity("library:" + Module, EntityKinds.Library, 1, 44);
        analysis.HasEntity($"type:{Module}.pricecalculator", EntityKinds.Interface, 8, 10);
        var service = analysis.HasEntity($"type:{Module}.orderservice", EntityKinds.Class, 12, 30);
        Assert.Equal("library:" + Module, service.ContainerKey);
        Assert.Equal("OrderService", service.Name);
        Assert.Equal(Module + ".OrderService", service.QualifiedName);
        Assert.StartsWith("export class OrderService extends BaseService", service.Signature);
        Assert.Equal(Certainty.Verified, service.Certainty);
        Assert.Equal("typescript", service.Properties!["language"]);
        analysis.HasEntity($"constructor:{Module}.orderservice.constructor", EntityKinds.Constructor, 16, 18);
        var save = analysis.HasEntity($"method:{Module}.orderservice.save", EntityKinds.Method, 20, 25);
        Assert.Equal($"type:{Module}.orderservice", save.ContainerKey);
        analysis.HasEntity($"method:{Module}.orderservice.handle", EntityKinds.Method, 27, 29);
        analysis.HasEntity($"type:{Module}.orderid", "typedef", 32, 32);
        analysis.HasEntity($"function:{Module}.createservice", EntityKinds.Function, 34, 37);
        analysis.HasEntity($"function:{Module}.formatprice", EntityKinds.Function, 39, 39);
        analysis.HasEntity($"type:{Module}.status", EntityKinds.Enum, 41, 44);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "helper"); // local function inside a body
        Assert.Equal("OrderService", analysis.Title);
    }

    [Fact]
    public void TypeScript_inheritance_and_imports()
    {
        var analysis = Analyze("src/services/order-service.ts", TypeScript);
        analysis.HasRelation($"type:{Module}.orderservice", "type:baseservice", RelationKinds.Inherits);
        analysis.HasRelation($"type:{Module}.orderservice", "type:pricecalculator", RelationKinds.Implements);
        analysis.HasRelation($"type:{Module}.orderservice", "type:disposable", RelationKinds.Implements);
        analysis.HasRelation($"type:{Module}.pricecalculator", "type:base", RelationKinds.Inherits);
        Assert.Equal(["library:src.services.models.order", "library:src.repo", "package:node/fs", "package:npm/react", "package:npm/lodash"], analysis.Imports());
        var import = analysis.Relations.First(r => r.ToKey == "library:src.services.models.order");
        Assert.Equal("library:" + Module, import.FromKey);
        Assert.Equal(1, import.Line);
        Assert.Equal("./models/order", import.Properties!["specifier"]);
        Assert.Equal("{ Order, OrderLine }", import.Properties["names"]);
    }

    [Fact]
    public void TypeScript_chunks_follow_declarations()
    {
        var analysis = Analyze("src/services/order-service.ts", TypeScript, target: 200);
        analysis.ChunksAreOrderedAndDisjoint();
        var save = Assert.Single(analysis.Chunks!, c => c.HeadingPath == "OrderService > save");
        Assert.Equal(20, save.StartLine);
        Assert.Equal(25, save.EndLine);
        Assert.Contains(analysis.Chunks!, c => c.HeadingPath == "PriceCalculator" && c.StartLine == 7); // with its doc comment
        Assert.Contains(analysis.Sections, s => s.Title == "OrderService" && s.Level == 1 && s.StartLine == 12 && s.EndLine == 30);
        Assert.Contains(analysis.Sections, s => s.Title == "save" && s.Level == 2);
    }

    [Fact]
    public void JavaScript_commonjs_and_index_modules()
    {
        var analysis = Analyze("lib/index.js", Lines(
            "'use strict';",
            "const path = require('path');",
            "const { helper } = require('./util/index.js');",
            "import('./lazy').then(m => m);",
            "const re = /['\"{]/g;",
            "",
            "module.exports = function main() {};",
            "",
            "async function* stream(items) {",
            "  for (const item of items) yield item;",
            "}",
            "",
            "class Queue {",
            "  #items = [];",
            "  push(item) { this.#items.push(item); }",
            "  get size() { return this.#items.length; }",
            "  static from(list) {",
            "    return new Queue();",
            "  }",
            "}"));
        Assert.Equal(["package:node/path", "library:lib.util", "library:lib.lazy"], analysis.Imports());
        Assert.Contains(analysis.Entities, e => e.Key == "library:lib" && e.Kind == EntityKinds.Library); // index.js stands for its directory
        analysis.HasEntity("function:lib.stream", EntityKinds.Function, 9, 11);
        analysis.HasEntity("type:lib.queue", EntityKinds.Class, 13, 20);
        analysis.HasEntity("method:lib.queue.push", EntityKinds.Method, 15, 15);
        analysis.HasEntity("method:lib.queue.size", EntityKinds.Method, 16, 16);
        analysis.HasEntity("method:lib.queue.from", EntityKinds.Method, 17, 19);
    }

    [Fact]
    public void Vue_components_analyze_the_script_and_report_blocks()
    {
        var analysis = Analyze("src/components/OrderSummary.vue", Lines(
            "<template>",                                       // 1
            "  <div>{{ total }}</div>",                         // 2
            "  <template v-if=\"x\"><span/></template>",        // 3
            "</template>",                                      // 4
            "",                                                 // 5
            "<script setup lang=\"ts\">",                       // 6
            "import { computed } from 'vue'",                   // 7
            "import OrderLine from './OrderLine.vue'",          // 8
            "",                                                 // 9
            "const props = defineProps<{ orders: number[] }>()", // 10
            "const total = computed(() => props.orders.length)", // 11
            "function reset() {",                               // 12
            "  console.log('reset')",                           // 13
            "}",                                                // 14
            "</script>",                                        // 15
            "",                                                 // 16
            "<style scoped>",                                   // 17
            ".x { color: red; }",                               // 18
            "</style>"));                                       // 19
        analysis.HasEntity("function:src.components.ordersummary.reset", EntityKinds.Function, 12, 14);
        Assert.Equal(["package:npm/vue", "library:src.components.orderline"], analysis.Imports());
        Assert.Contains(analysis.Sections, s => s.Title == "template" && s.StartLine == 1 && s.EndLine == 4);
        Assert.Contains(analysis.Sections, s => s.Title == "script" && s.StartLine == 6 && s.EndLine == 15);
        Assert.Contains(analysis.Sections, s => s.Title == "style" && s.StartLine == 17 && s.EndLine == 19);
        Assert.DoesNotContain(analysis.Entities, e => e.Name is "total" or "props");
    }

    [Fact]
    public void Svelte_components_use_the_javascript_rules()
    {
        var analysis = Analyze("src/Counter.svelte", Lines(
            "<script>",
            "  import Button from './Button.svelte';",
            "  export let count = 0;",
            "  function increment() { count += 1; }",
            "</script>",
            "",
            "<Button on:click={increment}>{count}</Button>"));
        Assert.Equal(["library:src.button"], analysis.Imports());
        analysis.HasEntity("function:src.counter.increment", EntityKinds.Function, 4, 4);
    }

    [Fact]
    public void Selection_never_claims_files_of_dedicated_analyzers()
    {
        var analyzer = new GenericCodeAnalyzer();
        foreach (var path in new[] { "a.cs", "a.dart", "a.sql", "a.md", "a.markdown", "a.txt", "a.html", "a.htm", "a.svg", "a.mmd", "a.mermaid", "a.json", "a.yaml", "a.png", "README" })
            Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor(path, System.IO.Path.GetExtension(path), 1, SourceKind.Code)), path);
        foreach (var path in new[] { "a.ts", "a.tsx", "a.js", "a.mjs", "a.vue", "a.py", "a.java", "a.kt", "a.go", "a.rs", "a.php", "a.rb", "a.swift", "a.c", "a.h", "a.cpp", "a.csx", "a.sh", "a.ps1", "a.lua", "Dockerfile", "Makefile", "CMakeLists.txt", "scripts/deploy" })
            Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor(path, System.IO.Path.GetExtension(path), 1, SourceKind.Code)), path);
        Assert.Equal("code", analyzer.Id);
        Assert.Equal("1.1.0", analyzer.Version);
        Assert.Equal(50, analyzer.Priority);
    }
}
