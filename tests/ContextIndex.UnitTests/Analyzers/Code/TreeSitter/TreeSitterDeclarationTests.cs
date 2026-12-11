// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Code.TreeSitter;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;
using static ContextIndex.UnitTests.Analyzers.Code.TreeSitter.TreeSitterTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code.TreeSitter;

/// <summary>
/// Declarations found by the Tree-sitter analyzer: the same keys as the structural analyzer where both are right, exact ranges where
/// the line-based patterns go wrong (multi-line decorators and generics, braces in types, docstrings, local functions).
/// </summary>
public sealed class TreeSitterDeclarationTests
{
    [Theory]
    [InlineData("src/services/order-service.ts")]
    [InlineData("app/services/orders.py")]
    public void Keys_kinds_and_ranges_equal_the_structural_analyzer_on_its_fixtures(string path)
    {
        var content = path.EndsWith(".ts", StringComparison.Ordinal) ? WebLanguageTests.TypeScript : PythonAndJvmTests.Python;
        var structural = Analyze(path, content);
        var tree = AnalyzeTree(path, content);
        Assert.Equal(structural.Shape(), tree.Shape());
        Assert.Equal(structural.Imports(), tree.Imports());
        Assert.Equal(structural.Relations.Where(r => r.Kind is RelationKinds.Inherits or RelationKinds.Implements).Select(r => r.FromKey + ">" + r.ToKey),
            tree.Relations.Where(r => r.Kind is RelationKinds.Inherits or RelationKinds.Implements).Select(r => r.FromKey + ">" + r.ToKey));
        Assert.Equal(structural.Sections.Select(s => (s.Title, s.Level, s.StartLine, s.EndLine)), tree.Sections.Select(s => (s.Title, s.Level, s.StartLine, s.EndLine)));
        Assert.Equal(structural.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)), tree.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)));
        Assert.Equal(structural.Title, tree.Title);
        var service = tree.Entities.Single(e => e.Name == "OrderService");
        Assert.Equal(structural.Entities.Single(e => e.Name == "OrderService").Signature, service.Signature);
        Assert.Equal(structural.Entities.Single(e => e.Name == "OrderService").ContainerKey, service.ContainerKey);
    }

    [Fact]
    public void TypeScript_multi_line_generics_keep_the_members_in_their_class()
    {
        const string M = "src.hono";
        var analysis = AnalyzeTree("src/hono.ts", Lines(
            "export class Hono<",                                   // 1
            "  E extends Env = Env,",                               // 2
            "  S extends Schema = {},",                             // 3  `{}` ended the class for the line-based analysis
            "> {",                                                  // 4
            "  #routes: Route[] = []",                              // 5
            "",                                                     // 6
            "  constructor(options: Options = {}) {",               // 7
            "    this.#routes = []",                                // 8
            "  }",                                                  // 9
            "",                                                     // 10
            "  route(path: string): this {",                        // 11
            "    return this",                                      // 12
            "  }",                                                  // 13
            "",                                                     // 14
            "  #dispatch(request: Request) {",                      // 15
            "    return this.route('/')",                           // 16
            "  }",                                                  // 17
            "}"), target: 60);                                      // 18
        analysis.HasEntity($"type:{M}.hono", EntityKinds.Class, 1, 18);
        Assert.Equal($"type:{M}.hono", analysis.HasEntity($"constructor:{M}.hono.constructor", EntityKinds.Constructor, 7, 9).ContainerKey);
        analysis.HasEntity($"method:{M}.hono.route", EntityKinds.Method, 11, 13);
        analysis.HasEntity($"method:{M}.hono.#dispatch", EntityKinds.Method, 15, 17);
        Assert.Contains(analysis.Chunks!, c => c.HeadingPath == "Hono > route");
    }

    [Fact]
    public void TypeScript_local_functions_and_types_in_callbacks_are_no_declarations()
    {
        var analysis = AnalyzeTree("src/app.test.ts", Lines(
            "describe('app', () => {",
            "  type Variables = { user: string }",
            "  class CustomError extends Error {}",
            "  function setup() { return 1 }",
            "  it('works', () => { setup() })",
            "})",
            "export const createApp = () => {",
            "  const helper = () => 1",
            "  async function dispatch(i: number) { return helper() }",
            "  return dispatch",
            "}"));
        Assert.Equal(["function:src.app_test.createapp", "library:src.app_test"], analysis.Entities.Select(e => e.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void TypeScript_decorated_members_interfaces_namespaces_and_declarations()
    {
        var analysis = AnalyzeTree("src/api.ts", Lines(
            "@Controller('/orders')",                               // 1
            "export class OrdersController {",                      // 2
            "  @Get(':id')",                                        // 3
            "  @UseGuards(AuthGuard)",                              // 4
            "  find(@Param('id') id: string) {",                    // 5
            "    return id",                                        // 6
            "  }",                                                  // 7
            "  abstract close(): void",                             // 8
            "}",                                                    // 9
            "export interface Repo<T> extends Base<T>, Disposable {", // 10
            "  save(item: T): Promise<void>",                       // 11
            "  readonly name: string",                              // 12
            "}",                                                    // 13
            "export namespace Api.V1 {",                            // 14
            "  export function version() { return 1 }",             // 15
            "}",                                                    // 16
            "declare function fetchAll(url: string): Promise<void>;", // 17
            "export default function main() {}",                    // 18
            "export enum Status { Open = 'open' }",                 // 19
            "export type Id = string | number"));                   // 20
        const string M = "src.api";
        analysis.HasEntity($"type:{M}.orderscontroller", EntityKinds.Class, 1, 9);
        analysis.HasEntity($"method:{M}.orderscontroller.find", EntityKinds.Method, 3, 7);
        Assert.Equal("false", analysis.HasEntity($"method:{M}.orderscontroller.close", EntityKinds.Method, 8, 8).Properties!["body"]);
        analysis.HasEntity($"type:{M}.repo", EntityKinds.Interface, 10, 13);
        analysis.HasEntity($"method:{M}.repo.save", EntityKinds.Method, 11, 11);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "name");
        analysis.HasRelation($"type:{M}.repo", "type:base", RelationKinds.Inherits);
        analysis.HasRelation($"type:{M}.repo", "type:disposable", RelationKinds.Inherits);
        analysis.HasEntity($"namespace:{M}.api.v1", EntityKinds.Namespace, 14, 16);
        analysis.HasEntity($"function:{M}.api.v1.version", EntityKinds.Function, 15, 15);
        Assert.Equal("false", analysis.HasEntity($"function:{M}.fetchall", EntityKinds.Function, 17, 17).Properties!["body"]);
        analysis.HasEntity($"function:{M}.main", EntityKinds.Function, 18, 18);
        analysis.HasEntity($"type:{M}.status", EntityKinds.Enum, 19, 19);
        Assert.Equal("type alias", analysis.HasEntity($"type:{M}.id", "typedef", 20, 20).Properties!["declaration"]);
    }

    [Fact]
    public void JavaScript_commonjs_assignments_of_functions_are_functions()
    {
        var analysis = AnalyzeTree("lib/application.js", Lines(
            "var app = exports = module.exports = {};",                // 1
            "/** Initialize the server. */",                            // 2
            "app.init = function init() {",                             // 3
            "  this.set('x', 1);",                                      // 4
            "};",                                                       // 5
            "app.set = function set(setting, val) {",                   // 6
            "  return this;",                                           // 7
            "};",                                                       // 8
            "exports.parse = (text) => JSON.parse(text);",              // 9
            "module.exports.format = function () {};",                  // 10
            "module.exports = function main() {};",                     // 11
            "res.locals.x = function () {};"));                         // 12
        analysis.HasEntity("function:lib.application.app.init", EntityKinds.Function, 3, 5);
        Assert.Equal("init", analysis.Entity("function:lib.application.app.init").Name);
        analysis.HasEntity("function:lib.application.app.set", EntityKinds.Function, 6, 8);
        analysis.HasEntity("function:lib.application.parse", EntityKinds.Function, 9, 9);
        analysis.HasEntity("function:lib.application.format", EntityKinds.Function, 10, 10);
        Assert.DoesNotContain(analysis.Entities, e => e.Name is "main" or "x" or "exports");
        Assert.Contains(analysis.Chunks!, c => c.HeadingPath == "app.init" && c.StartLine == 2);
        Assert.Equal(["function:lib.application.app.init -> function:lib.application.app.set"], analysis.Calls());
    }

    [Fact]
    public void Tsx_and_jsx_files_parse_with_their_grammars()
    {
        var tsx = AnalyzeTree("src/components/OrderList.tsx", Lines(
            "import { useState } from 'react';",
            "export function OrderList({ orders }: Props) {",
            "  const [open, setOpen] = useState(false);",
            "  return <ul>{orders.map(o => <li key={o.id}>{o.name}</li>)}</ul>;",
            "}",
            "export const Empty = () => <p>No orders</p>;"));
        tsx.HasEntity("function:src.components.orderlist.orderlist", EntityKinds.Function, 2, 5);
        tsx.HasEntity("function:src.components.orderlist.empty", EntityKinds.Function, 6, 6);
        var jsx = AnalyzeTree("src/App.jsx", Lines(
            "export default function App() {",
            "  return <div className=\"app\"><Header title={'x'} /></div>;",
            "}"));
        jsx.HasEntity("function:src.app.app", EntityKinds.Function, 1, 3);
    }

    [Fact]
    public void Python_multi_line_decorators_and_docstring_parameters_get_exact_ranges()
    {
        var analysis = AnalyzeTree("app/api.py", Lines(
            "@pytest.fixture(",                                      // 1
            "    name=\"client\",",                                  // 2
            "    params=[",                                          // 3
            "        pytest.param(\"a\"),",                          // 4
            "    ],",                                                // 5
            ")",                                                     // 6
            "def get_client(request):",                              // 7
            "    return request.param",                              // 8
            "",                                                      // 9
            "def body(",                                             // 10
            "    default: Annotated[",                               // 11
            "        str,",                                          // 12
            "        Doc(",                                          // 13
            "            \"\"\"",                                    // 14
            "Text at column 0 inside a docstring argument.",         // 15
            "            \"\"\"",                                    // 16
            "        ),",                                            // 17
            "    ] = None,",                                         // 18
            ") -> str:",                                             // 19
            "    return default",                                    // 20
            "",                                                      // 21
            "class Router(BaseRouter, Generic[T], metaclass=Meta):", // 22
            "    async def add(self, path: str) -> None:",           // 23
            "        def inner(): pass",                             // 24
            "        self.routes.append(path)"));                    // 25
        analysis.HasEntity("function:app.api.get_client", EntityKinds.Function, 1, 8);
        analysis.HasEntity("function:app.api.body", EntityKinds.Function, 10, 20);
        analysis.HasEntity("type:app.api.router", EntityKinds.Class, 22, 25);
        analysis.HasEntity("method:app.api.router.add", EntityKinds.Method, 23, 25);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "inner");
        analysis.HasRelation("type:app.api.router", "type:baserouter", RelationKinds.Inherits);
        Assert.DoesNotContain(analysis.Relations, r => r.ToKey is "type:generic" or "type:meta");
    }

    [Fact]
    public void Python_definitions_in_conditional_blocks_are_module_level()
    {
        var analysis = AnalyzeTree("pkg/compat.py", Lines(
            "try:",
            "    import ujson as json",
            "except ImportError:",
            "    def loads(text):",
            "        return text",
            "if TYPE_CHECKING:",
            "    class Proxy:",
            "        def get(self): ...",
            "s = \"\"\"",
            "def not_a_function(): pass",
            "\"\"\""));
        analysis.HasEntity("function:pkg.compat.loads", EntityKinds.Function, 4, 5);
        analysis.HasEntity("method:pkg.compat.proxy.get", EntityKinds.Method, 8, 8);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "not_a_function");
    }

    [Fact]
    public void Java_annotations_nested_types_records_and_anonymous_classes()
    {
        var analysis = AnalyzeTree("src/main/java/com/acme/orders/OrderService.java", Lines(
            "package com.acme.orders;",                                          // 1
            "",                                                                  // 2
            "@Service",                                                          // 3
            "@Transactional(",                                                   // 4
            "    readOnly = true)",                                              // 5
            "public class OrderService<T extends Order> extends BaseService implements Saver<T>, java.io.Closeable {", // 6
            "    private final Runnable task = new Runnable() {",               // 7
            "        @Override public void run() { }",                          // 8
            "    };",                                                            // 9
            "",                                                                  // 10
            "    @Autowired",                                                    // 11
            "    public OrderService(Repo repo) { }",                           // 12
            "",                                                                  // 13
            "    public <R> List<R> find(",                                      // 14
            "            String query,",                                         // 15
            "            int limit) {",                                          // 16
            "        Comparator<String> c = new Comparator<>() {",              // 17
            "            public int compare(String a, String b) { return 0; }", // 18
            "        };",                                                        // 19
            "        return List.of();",                                         // 20
            "    }",                                                             // 21
            "",                                                                  // 22
            "    public record Line(String sku, int quantity) {",               // 23
            "        public Line { if (quantity < 0) throw new IllegalArgumentException(); }", // 24
            "    }",                                                             // 25
            "",                                                                  // 26
            "    enum Status { OPEN { void close() { } }, CLOSED; abstract void x(); }", // 27
            "    @interface Audited { String value(); }",                       // 28
            "}"));                                                               // 29
        const string P = "com.acme.orders";
        analysis.HasEntity($"type:{P}.orderservice", EntityKinds.Class, 3, 29);
        analysis.HasEntity($"constructor:{P}.orderservice.orderservice", EntityKinds.Constructor, 11, 12);
        analysis.HasEntity($"method:{P}.orderservice.find", EntityKinds.Method, 14, 21);
        Assert.DoesNotContain(analysis.Entities, e => e.Name is "run" or "compare" or "close");
        Assert.Equal("record", analysis.HasEntity($"type:{P}.orderservice.line", EntityKinds.Record, 23, 25).Properties!["declaration"]);
        analysis.HasEntity($"constructor:{P}.orderservice.line.line", EntityKinds.Constructor, 24, 24);
        analysis.HasEntity($"type:{P}.orderservice.status", EntityKinds.Enum, 27, 27);
        analysis.HasEntity($"method:{P}.orderservice.status.x", EntityKinds.Method, 27, 27);
        Assert.Equal("@interface", analysis.HasEntity($"type:{P}.orderservice.audited", EntityKinds.Interface, 28, 28).Properties!["declaration"]);
        analysis.HasEntity($"method:{P}.orderservice.audited.value", EntityKinds.Method, 28, 28);
        analysis.HasRelation($"type:{P}.orderservice", "type:baseservice", RelationKinds.Inherits);
        analysis.HasRelation($"type:{P}.orderservice", "type:saver", RelationKinds.Implements);
        analysis.HasRelation($"type:{P}.orderservice", "type:java.io.closeable", RelationKinds.Implements);
    }

    [Fact]
    public void Go_methods_groups_and_braces_in_result_types()
    {
        var analysis = AnalyzeTree("gin/context.go", Lines(
            "package gin",                                           // 1
            "",                                                      // 2
            "type (",                                                // 3
            "\tH map[string]any",                                    // 4
            "\tContext struct {",                                    // 5
            "\t\tengine *Engine",                                    // 6
            "\t}",                                                   // 7
            ")",                                                     // 8
            "",                                                      // 9
            "// Done returns a channel.",                            // 10
            "func (c *Context) Done() <-chan struct{} {",            // 11
            "\treturn nil",                                          // 12
            "}",                                                     // 13
            "",                                                      // 14
            "func function(pc uintptr) string {",                    // 15
            "\treturn \"\"",                                         // 16
            "}",                                                     // 17
            "",                                                      // 18
            "func Map[K comparable, V any](m map[K]V) []K {",        // 19
            "\tf := func() { }",                                     // 20
            "\treturn nil",                                          // 21
            "}"));                                                   // 22
        analysis.HasEntity("type:gin.h", "typedef", 4, 4);
        analysis.HasEntity("type:gin.context", EntityKinds.Struct, 5, 7);
        var done = analysis.HasEntity("method:gin.context.done", EntityKinds.Method, 11, 13);
        Assert.Equal("type:gin.context", done.ContainerKey);
        Assert.Equal("Context", done.Properties!["receiver"]);
        analysis.HasEntity("function:gin.function", EntityKinds.Function, 15, 17);
        analysis.HasEntity("function:gin.map", EntityKinds.Function, 19, 22);
        Assert.Contains(analysis.Chunks!, c => c.HeadingPath == "Context.Done" || c.HeadingPath == "Done");
    }

    [Fact]
    public void Syntax_errors_that_hide_declarations_fall_back_to_the_structural_analysis()
    {
        // Call signatures without semicolons followed by a generic signature are not understood by the TypeScript grammar.
        var content = Lines(
            "interface Factory {",
            "  <E extends Env>(init?: Init<E>): Factory<E>",
            "  <E extends Env, P extends string>(path: P): Factory<E>",
            "}",
            "export interface Handler {",
            "  <",
            "    T extends string,",
            "  >(x: T): void",
            "  <",
            "    T extends number,",
            "  >(x: T): void",
            "}",
            "export function createFactory() {",
            "  return 1",
            "}");
        var analysis = Raw("src/factory.ts", content);
        Assert.Equal(Analyze("src/factory.ts", content).Shape(), analysis.Shape());
        Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
    }

    [Fact]
    public void Broken_files_keep_the_tree_when_no_declaration_is_lost()
    {
        var analysis = Raw("src/broken.py", Lines(
            "def ok():",
            "    return 1",
            "",
            "x = (1, 2",
            "",
            "def also_ok():",
            "    return 2"));
        Assert.Contains(analysis.Entities, e => e.Key == "function:src.broken.ok");
        Assert.Contains(analysis.Entities, e => e.Key == "function:src.broken.also_ok");
    }

    [Fact]
    public void Empty_and_oversized_files_use_the_structural_analysis()
    {
        Assert.Empty(Raw("src/empty.ts", "").Entities);
        var big = Lines("export function f() { return 1 }") + new string(' ', TreeSitterCodeAnalyzer.MaxCharacters);
        var analysis = Raw("src/big.ts", big);
        Assert.Contains(analysis.Diagnostics, d => d.AnalyzerId == TreeSitterCodeAnalyzer.AnalyzerId && d.Severity == DiagnosticSeverity.Info);
        Assert.Contains(analysis.Entities, e => e.Key == "function:src.big.f");
    }

    [Fact]
    public void Selection_metadata_and_claimed_files()
    {
        var analyzer = new TreeSitterCodeAnalyzer();
        Assert.Equal("tree-sitter", analyzer.Id);
        Assert.Equal("1.1.0", analyzer.Version);
        Assert.Equal(60, analyzer.Priority);
        foreach (var path in new[] { "a.ts", "a.tsx", "a.mts", "a.cts", "a.js", "a.jsx", "a.mjs", "a.cjs", "a.py", "a.pyi", "a.java", "a.go", "a.rs", "a.php",
                     "a.rb", "a.rake", "Gemfile", "a.c", "a.h", "a.cpp", "a.cc", "a.hpp", "a.scala", "a.sc", "a.sh", "a.bash", "a.zsh", "a.vue", "a.svelte", "a.hs", "a.jl" })
            Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor(path, System.IO.Path.GetExtension(path), 1, SourceKind.Code)), path);
        foreach (var path in new[] { "a.kt", "a.swift", "a.groovy", "a.lua", "a.ps1", "a.pl", "a.cs", "a.csx", "a.md", "a.json", "a.html", "scripts/deploy", "Dockerfile" })
            Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor(path, System.IO.Path.GetExtension(path), 1, SourceKind.Code)), path);
    }
}
