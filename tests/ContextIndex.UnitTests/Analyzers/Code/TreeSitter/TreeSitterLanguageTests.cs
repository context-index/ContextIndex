// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;
using static ContextIndex.UnitTests.Analyzers.Code.TreeSitter.TreeSitterTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code.TreeSitter;

/// <summary>
/// Rust, PHP, Ruby, C, C++, Scala and shell scripts with Tree-sitter: the keys of the structural analyzer, exact ranges where the
/// line-based patterns go wrong, calls within a file and between the files of a source folder.
/// </summary>
public sealed class TreeSitterLanguageTests
{
    // ───────────────────────── Rust ─────────────────────────

    private static readonly string RustStore = Lines(
        "use std::collections::HashMap;",                          // 1
        "",                                                        // 2
        "#[derive(Debug, Default)]",                               // 3
        "pub struct Store {",                                      // 4
        "    items: HashMap<u32, String>,",                        // 5
        "}",                                                       // 6
        "",                                                        // 7
        "pub trait Repo: Send {",                                  // 8
        "    fn find(&self, id: u32) -> Option<String>;",          // 9
        "}",                                                       // 10
        "",                                                        // 11
        "impl<'a, T> Store",                                       // 12  a multi-line impl header with a where clause
        "where",                                                   // 13
        "    T: Clone,",                                           // 14
        "{",                                                       // 15
        "    pub fn new() -> Self {",                              // 16
        "        Store { items: HashMap::new() }",                 // 17
        "    }",                                                   // 18
        "",                                                        // 19
        "    pub fn count(&self) -> usize {",                      // 20
        "        let label = \"fn fake() {\";",                    // 21
        "        self.items.len()",                                // 22
        "    }",                                                   // 23
        "}",                                                       // 24
        "",                                                        // 25
        "impl Repo for Store {",                                   // 26
        "    fn find(&self, id: u32) -> Option<String> {",         // 27
        "        self.items.get(&id).cloned()",                    // 28
        "    }",                                                   // 29
        "}",                                                       // 30
        "",                                                        // 31
        "impl Default for Settings {",                             // 32
        "    fn default() -> Self { Settings }",                   // 33
        "}",                                                       // 34
        "",                                                        // 35
        "pub struct Settings;",                                    // 36
        "",                                                        // 37
        "macro_rules! square { ($x:expr) => { $x * $x }; }",       // 38
        "",                                                        // 39
        "pub fn total(store: &Store) -> usize {",                  // 40
        "    let fresh = Store::new();",                           // 41
        "    fresh.count() + store.count() + square!(2)",          // 42
        "}");                                                      // 43

    [Fact]
    public void Rust_declarations_have_the_structural_keys_and_exact_ranges()
    {
        const string M = "store";
        var analysis = AnalyzeTree("src/store.rs", RustStore);
        analysis.HasEntity($"type:{M}.store", EntityKinds.Struct, 3, 6);
        analysis.HasEntity($"type:{M}.repo", EntityKinds.Interface, 8, 10);
        Assert.Equal("false", analysis.HasEntity($"method:{M}.repo.find", EntityKinds.Method, 9, 9).Properties!["body"]);
        // The impl with a where clause: its methods belong to Store (the line-based patterns lose the header over several lines).
        Assert.Equal($"type:{M}.store", analysis.HasEntity($"method:{M}.store.new", EntityKinds.Method, 16, 18).ContainerKey);
        analysis.HasEntity($"method:{M}.store.count", EntityKinds.Method, 20, 23);
        analysis.HasEntity($"method:{M}.store.find", EntityKinds.Method, 27, 29);
        // `default` is a method name in Rust, not a keyword.
        analysis.HasEntity($"method:{M}.settings.default", EntityKinds.Method, 33, 33);
        Assert.Equal("macro", analysis.HasEntity($"function:{M}.square", EntityKinds.Function, 38, 38).Properties!["declaration"]);
        analysis.HasEntity($"function:{M}.total", EntityKinds.Function, 40, 43);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "fake");
        analysis.HasRelation($"type:{M}.store", "type:repo", RelationKinds.Implements);
        analysis.HasRelation($"type:{M}.repo", "type:send", RelationKinds.Inherits);
        Assert.Equal(
        [
            $"function:{M}.total -> function:{M}.square",
            $"function:{M}.total -> method:{M}.store.count",
            $"function:{M}.total -> method:{M}.store.new",
        ], analysis.Calls().Distinct());
        Assert.Equal([$"method:{M}.store.new -> type:{M}.store"], analysis.Calls(RelationKinds.Uses));
    }

    [Fact]
    public void Rust_call_graph_follows_use_trees_mod_items_and_self_fields()
    {
        var graph = CallGraph(
            ("src/store.rs", RustStore),
            ("src/util/mod.rs", Lines("pub fn run() {}", "pub mod deep {", "    pub fn work() {}", "}")),
            ("src/lib.rs", Lines(
                "mod util;",
                "use crate::store::{Store, total as sum};",
                "",
                "pub struct App {",
                "    store: Store,",
                "}",
                "",
                "impl App {",
                "    pub fn start(&self) -> usize {",
                "        util::run();",
                "        util::deep::work();",
                "        self.store.count() + sum(&self.store)",
                "    }",
                "}")));
        Assert.Equal(
        [
            "method:crate.app.start -> function:store.total",
            "method:crate.app.start -> function:util.deep.work",
            "method:crate.app.start -> function:util.run",
            "method:crate.app.start -> method:store.store.count",
        ], graph["src/lib.rs"].Calls());
    }

    // ───────────────────────── PHP ─────────────────────────

    [Fact]
    public void Php_declarations_calls_and_the_call_graph_through_use_statements()
    {
        const string P = "app.http";
        var controller = Lines(
            "<?php",                                                          // 1
            "namespace App\\Http;",                                           // 2
            "use App\\Models\\Order;",                                        // 3
            "use App\\Services\\{Billing, Mailer as M};",                     // 4
            "",                                                               // 5
            "#[Route('/orders')]",                                            // 6
            "final class OrderController extends Controller implements HasOrders",  // 7
            "{",                                                              // 8
            "    public function __construct(private Billing $billing) {}",   // 9
            "",                                                               // 10
            "    public function store(): array",                             // 11
            "    {",                                                          // 12
            "        $order = new Order();",                                  // 13
            "        $this->billing->charge($order);",                        // 14
            "        $order->save();",                                        // 15
            "        Order::find(1);",                                        // 16
            "        return $this->format(helper($order));",                  // 17
            "    }",                                                          // 18
            "",                                                               // 19
            "    private function format($x) { return $x; }",                 // 20
            "}",                                                              // 21
            "",                                                               // 22
            "interface HasOrders { public function orders(): array; }",       // 23
            "",                                                               // 24
            "function helper($x) { return $x; }");                            // 25
        var analysis = AnalyzeTree("app/Http/OrderController.php", controller);
        analysis.HasEntity($"type:{P}.ordercontroller", EntityKinds.Class, 6, 21);
        analysis.HasEntity($"constructor:{P}.ordercontroller.__construct", EntityKinds.Constructor, 9, 9);
        analysis.HasEntity($"method:{P}.ordercontroller.store", EntityKinds.Method, 11, 18);
        // A method on the line of its interface: the line-based patterns find only the interface.
        analysis.HasEntity($"method:{P}.hasorders.orders", EntityKinds.Method, 23, 23);
        analysis.HasEntity($"function:{P}.helper", EntityKinds.Function, 25, 25);
        analysis.HasRelation($"type:{P}.ordercontroller", "type:controller", RelationKinds.Inherits);
        analysis.HasRelation($"type:{P}.ordercontroller", "type:hasorders", RelationKinds.Implements);
        Assert.Equal(
        [
            $"method:{P}.ordercontroller.store -> function:{P}.helper",
            $"method:{P}.ordercontroller.store -> method:{P}.ordercontroller.format",
        ], analysis.Calls().Distinct());

        var graph = CallGraph(
            ("app/Http/OrderController.php", controller),
            ("app/Models/Order.php", Lines("<?php", "namespace App\\Models;", "class Order extends Model {",
                "    public function save() {}", "    public static function find($id) {}", "}")),
            ("app/Services/Billing.php", Lines("<?php", "namespace App\\Services;", "class Billing {", "    public function charge($o) {}", "}")));
        Assert.Equal(
        [
            $"method:{P}.ordercontroller.store -> method:app.models.order.find",
            $"method:{P}.ordercontroller.store -> method:app.models.order.save",
            $"method:{P}.ordercontroller.store -> method:app.services.billing.charge",
        ], graph["app/Http/OrderController.php"].Calls());
        Assert.Equal([$"method:{P}.ordercontroller.store -> type:app.models.order"], graph["app/Http/OrderController.php"].Calls(RelationKinds.Uses));
    }

    // ───────────────────────── Ruby ─────────────────────────

    [Fact]
    public void Ruby_classes_modules_setters_and_calls_on_self_instance_variables_and_constants()
    {
        var order = Lines(
            "module Shop",                                   // 1
            "  class Order < Base",                          // 2
            "    def initialize(store)",                     // 3
            "      @store = Store.new",                      // 4
            "    end",                                       // 5
            "",                                              // 6
            "    def total=(value)",                         // 7  a setter: the line-based patterns ended the class here
            "      @total = value",                          // 8
            "    end",                                       // 9
            "",                                              // 10
            "    def total",                                 // 11
            "      @store.count",                            // 12
            "      helper(1)",                               // 13
            "      Util.run",                                // 14
            "    end",                                       // 15
            "",                                              // 16
            "    def self.build(x) = new(x)",                // 17
            "",                                              // 18
            "    private def helper(x)",                     // 19
            "      x",                                       // 20
            "    end",                                       // 21
            "  end",                                         // 22
            "",                                              // 23
            "  module Util",                                 // 24
            "    def self.run; end",                         // 25
            "  end",                                         // 26
            "end",                                           // 27
            "",                                              // 28
            "def checkout",                                  // 29
            "  Shop::Order.build(1)",                        // 30
            "end");                                          // 31
        var analysis = AnalyzeTree("lib/shop/order.rb", order);
        analysis.HasEntity("namespace:shop", EntityKinds.Namespace, 1, 27);
        analysis.HasEntity("type:shop.order", EntityKinds.Class, 2, 22);
        analysis.HasEntity("constructor:shop.order.initialize", EntityKinds.Constructor, 3, 5);
        analysis.HasEntity("method:shop.order.total=", EntityKinds.Method, 7, 9);
        analysis.HasEntity("method:shop.order.total", EntityKinds.Method, 11, 15);
        analysis.HasEntity("method:shop.order.build", EntityKinds.Method, 17, 17);
        analysis.HasEntity("method:shop.order.helper", EntityKinds.Method, 19, 21);
        analysis.HasEntity("function:shop.util.run", EntityKinds.Function, 25, 25);
        analysis.HasRelation("type:shop.order", "type:base", RelationKinds.Inherits);
        Assert.Equal(
        [
            "function:checkout -> method:shop.order.build",
            "method:shop.order.total -> function:shop.util.run",
            "method:shop.order.total -> method:shop.order.helper",
        ], analysis.Calls().Distinct());

        var graph = CallGraph(("lib/shop/order.rb", order),
            ("lib/shop/store.rb", Lines("module Shop", "  class Store", "    def initialize; end", "    def count; 0; end", "  end", "end")));
        Assert.Equal(["constructor:shop.order.initialize -> constructor:shop.store.initialize", "method:shop.order.total -> method:shop.store.count"],
            graph["lib/shop/order.rb"].Calls());
        Assert.Equal(["constructor:shop.order.initialize -> type:shop.store"], graph["lib/shop/order.rb"].Calls(RelationKinds.Uses));
    }

    // ───────────────────────── C ─────────────────────────

    [Fact]
    public void C_functions_with_the_return_type_on_its_own_line_typedefs_prototypes_and_calls()
    {
        var store = Lines(
            "#include <stdio.h>",                            // 1
            "#include \"store.h\"",                          // 2
            "",                                              // 3
            "typedef struct {",                              // 4
            "    int count;",                                // 5
            "} store_t;",                                    // 6
            "",                                              // 7
            "typedef int (*visit_fn)(int);",                 // 8
            "",                                              // 9
            "static int helper(int x);",                     // 10
            "",                                              // 11
            "static int",                                    // 12  the return type on its own line
            "helper(int x)",                                 // 13
            "{",                                             // 14
            "    return x + 1;",                             // 15
            "}",                                             // 16
            "",                                              // 17
            "int store_count(store_t *s) {",                 // 18
            "    printf(\"%d\", s->count);",                 // 19
            "    return helper(s->count);",                  // 20
            "}");                                            // 21
        var analysis = AnalyzeTree("src/store.c", store);
        analysis.HasEntity("type:store_t", EntityKinds.Struct, 4, 6);
        analysis.HasEntity("type:visit_fn", LanguageKinds.Typedef, 8, 8);
        // The definition wins over the prototype, from its return type on.
        var helper = analysis.HasEntity("function:helper", EntityKinds.Function, 12, 16);
        Assert.False(helper.Properties?.ContainsKey("body") ?? false);
        analysis.HasEntity("function:store_count", EntityKinds.Function, 18, 21);
        Assert.Equal(["function:store_count -> function:helper"], analysis.Calls().Distinct());

        var graph = CallGraph(("src/store.c", store), ("src/main.c", Lines("#include \"store.h\"", "int main(void) {", "    return store_count(0);", "}")));
        Assert.Equal(["function:main -> function:store_count"], graph["src/main.c"].Calls());
    }

    [Fact]
    public void C_files_whose_macros_break_the_syntax_tree_are_analyzed_structurally()
    {
        // A macro that opens a namespace makes the C++ grammar read the block as a function named `namespace`.
        var content = Lines(
            "#include <string>",
            "FMT_BEGIN_NAMESPACE",
            "namespace detail {",
            "inline int helper(int x) { return x; }",
            "struct writer { void write(); };",
            "}",
            "FMT_END_NAMESPACE");
        var analysis = Raw("include/fmt/detail.h", content);
        Assert.Contains(analysis.Diagnostics, d => d.AnalyzerId == "tree-sitter" && d.Message.Contains("analyzed structurally", StringComparison.Ordinal));
        Assert.Equal(Analyze("include/fmt/detail.h", content).Shape(), analysis.Shape());
    }

    // ───────────────────────── C++ ─────────────────────────

    [Fact]
    public void Cpp_templates_namespaces_out_of_line_members_and_the_call_graph()
    {
        var header = Lines(
            "#include <vector>",                                       // 1
            "namespace shop {",                                        // 2
            "namespace model {",                                       // 3
            "template <typename T>",                                   // 4  the template line belongs to the class
            "class Order : public Base {",                             // 5
            "public:",                                                 // 6
            "    Order();",                                            // 7
            "    ~Order();",                                           // 8
            "    int total() const { return helper(n_) + store_.count(); }",  // 9
            "    static Order make();",                                // 10
            "    explicit operator bool() const;",                     // 11
            "private:",                                                // 12
            "    int n_;",                                             // 13
            "    Store store_;",                                       // 14
            "};",                                                      // 15
            "template <> struct formatter<Order<int>> {",              // 16  a specialization shares the template's key
            "    void format();",                                      // 17
            "};",                                                      // 18
            "int helper(int x);",                                      // 19
            "}",                                                       // 20
            "}");                                                      // 21
        var analysis = AnalyzeTree("include/shop/order.hpp", header);
        analysis.HasEntity("namespace:shop", EntityKinds.Namespace, 2, 21);
        analysis.HasEntity("type:shop.model.order", EntityKinds.Class, 4, 15);
        analysis.HasEntity("constructor:shop.model.order.order", EntityKinds.Constructor, 7, 7);
        analysis.HasEntity("method:shop.model.order.~order", EntityKinds.Method, 8, 8);
        analysis.HasEntity("method:shop.model.order.total", EntityKinds.Method, 9, 9);
        analysis.HasEntity("method:shop.model.order.operator bool", EntityKinds.Method, 11, 11);
        analysis.HasEntity("type:shop.model.formatter", EntityKinds.Struct, 16, 18);
        analysis.HasEntity("method:shop.model.formatter.format", EntityKinds.Method, 17, 17);
        analysis.HasRelation("type:shop.model.order", "type:base", RelationKinds.Inherits);

        var source = Lines(
            "#include \"order.hpp\"",                                  // 1
            "namespace shop {",                                        // 2
            "namespace model {",                                       // 3
            "Order::Order() {}",                                       // 4
            "int helper(int x) { return x; }",                         // 5
            "Order Order::make() {",                                   // 6
            "    auto o = new Order();",                               // 7
            "    o->total();",                                         // 8
            "    return *o;",                                          // 9
            "}",                                                       // 10
            "}",                                                       // 11
            "}",                                                       // 12
            "int main() { return shop::model::helper(1); }");          // 13
        var cpp = AnalyzeTree("src/order.cpp", source);
        cpp.HasEntity("constructor:shop.model.order.order", EntityKinds.Constructor, 4, 4);
        cpp.HasEntity("method:shop.model.order.make", EntityKinds.Method, 6, 10);
        // The constructor declared in the header is defined here: this file reports the call, the call graph the use of the type.
        Assert.Equal(["function:main -> function:shop.model.helper", "method:shop.model.order.make -> constructor:shop.model.order.order"], cpp.Calls().Distinct());

        var graph = CallGraph(("include/shop/order.hpp", header), ("src/order.cpp", source));
        Assert.Equal(["method:shop.model.order.make -> method:shop.model.order.total"], graph["src/order.cpp"].Calls());
        Assert.Equal(["method:shop.model.order.make -> type:shop.model.order"], graph["src/order.cpp"].Calls(RelationKinds.Uses));
        // helper is declared in the header (its prototype), so the header's own analysis reports the call.
        Assert.Equal(["method:shop.model.order.total -> function:shop.model.helper"], analysis.Calls().Distinct());
        Assert.Empty(graph["include/shop/order.hpp"].Calls());
    }

    // ───────────────────────── Scala ─────────────────────────

    [Fact]
    public void Scala_classes_companions_traits_and_calls_of_parameterless_methods()
    {
        const string P = "com.acme.shop";
        var order = Lines(
            "package com.acme.shop",                                   // 1
            "",                                                        // 2
            "import com.acme.store.{Store, Item => It}",               // 3
            "",                                                        // 4
            "@deprecated(\"use Cart\")",                               // 5
            "case class Order(id: Int, store: Store) extends Base with Serializable {",  // 6
            "  def total: Int = {",                                    // 7
            "    store.count()",                                       // 8
            "    helper(1) + Order.make().id + this.size",             // 9
            "  }",                                                     // 10
            "  private def helper(x: Int): Int = x",                   // 11
            "  def size: Int = 0",                                     // 12
            "  val ordering = new Ordering[Int] {",                    // 13
            "    def compare(a: Int, b: Int): Int = 0",                // 14  a method of an anonymous class: no declaration
            "  }",                                                     // 15
            "}",                                                       // 16
            "",                                                        // 17
            "object Order {",                                          // 18
            "  def make(): Order = Order(1, new Store())",             // 19
            "}",                                                       // 20
            "",                                                        // 21
            "trait Repo[T] {",                                         // 22
            "  def find(id: Int): Option[T]",                          // 23
            "}");                                                      // 24
        var analysis = AnalyzeTree("src/main/scala/com/acme/shop/Order.scala", order);
        analysis.HasEntity($"type:{P}.order", EntityKinds.Class, 5, 16);
        analysis.HasEntity($"method:{P}.order.total", EntityKinds.Method, 7, 10);
        analysis.HasEntity($"method:{P}.order.make", EntityKinds.Method, 19, 19);
        Assert.Equal("false", analysis.HasEntity($"method:{P}.repo.find", EntityKinds.Method, 23, 23).Properties!["body"]);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "compare");
        analysis.HasRelation($"type:{P}.order", "type:base", RelationKinds.Inherits);
        analysis.HasRelation($"type:{P}.order", "type:serializable", RelationKinds.Implements);
        Assert.Equal(
        [
            $"method:{P}.order.total -> method:{P}.order.helper",
            $"method:{P}.order.total -> method:{P}.order.make",
            $"method:{P}.order.total -> method:{P}.order.size",
        ], analysis.Calls().Distinct());
        Assert.Equal([$"method:{P}.order.make -> type:{P}.order"], analysis.Calls(RelationKinds.Uses));

        var graph = CallGraph(("src/main/scala/com/acme/shop/Order.scala", order),
            ("src/main/scala/com/acme/store/Store.scala", Lines("package com.acme.store", "class Store {", "  def count(): Int = 0", "}")));
        Assert.Equal([$"method:{P}.order.total -> method:com.acme.store.store.count"], graph["src/main/scala/com/acme/shop/Order.scala"].Calls());
        Assert.Equal([$"method:{P}.order.make -> type:com.acme.store.store"], graph["src/main/scala/com/acme/shop/Order.scala"].Calls(RelationKinds.Uses));
    }

    // ───────────────────────── Shell ─────────────────────────

    [Fact]
    public void Shell_functions_calls_and_functions_of_sourced_scripts()
    {
        var deploy = Lines(
            "#!/usr/bin/env bash",                   // 1
            "source ./lib/log.sh",                   // 2
            "",                                      // 3
            "build() {",                             // 4
            "  log_info \"building\"",               // 5
            "  cat <<EOF",                           // 6
            "fake() {",                              // 7  heredoc text, no function
            "EOF",                                   // 8
            "}",                                     // 9
            "",                                      // 10
            "function deploy {",                     // 11
            "  build",                               // 12
            "  ls -la",                              // 13
            "}",                                     // 14
            "",                                      // 15
            "deploy \"$@\"");                         // 16
        var analysis = AnalyzeTree("scripts/deploy.sh", deploy);
        analysis.HasEntity("function:scripts.deploy.build", EntityKinds.Function, 4, 9);
        analysis.HasEntity("function:scripts.deploy.deploy", EntityKinds.Function, 11, 14);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "fake");
        Assert.Equal(
        [
            "function:scripts.deploy.deploy -> function:scripts.deploy.build",
            "library:scripts.deploy -> function:scripts.deploy.deploy",
        ], analysis.Calls().Distinct());

        var graph = CallGraph(("scripts/deploy.sh", deploy), ("scripts/lib/log.sh", Lines("log_info() {", "  echo \"$@\"", "}")));
        Assert.Equal(["function:scripts.deploy.build -> function:scripts.lib.log.log_info"], graph["scripts/deploy.sh"].Calls());
    }

    // ───────────────────────── same keys as the structural analyzer ─────────────────────────

    public static TheoryData<string, string> StructuralFixtures => new()
    {
        { "src/model.rs", Lines("pub struct Point { x: i32 }", "", "impl Point {", "    pub fn new() -> Self { Point { x: 0 } }", "}", "", "pub enum Kind { A }", "", "pub fn origin() -> Point { Point::new() }") },
        { "src/Model.php", Lines("<?php", "namespace App;", "", "class Point extends Base", "{", "    public function x(): int", "    {", "        return 0;", "    }", "}", "", "function origin() { return new Point(); }") },
        { "lib/point.rb", Lines("module Geo", "  class Point < Base", "    def initialize(x)", "      @x = x", "    end", "", "    def x", "      @x", "    end", "  end", "end") },
        { "src/point.c", Lines("#include <stdlib.h>", "", "struct point {", "    int x;", "};", "", "int origin(void) {", "    return 0;", "}") },
        { "src/point.cpp", Lines("namespace geo {", "class Point : public Base {", "public:", "    Point();", "    int x() const { return 0; }", "};", "}") },
        { "src/Point.scala", Lines("package geo", "", "class Point(x: Int) extends Base {", "  def norm(): Int = {", "    x", "  }", "}", "", "object Point {", "  def origin(): Point = new Point(0)", "}") },
        { "bin/run.sh", Lines("#!/bin/sh", "start() {", "  echo start", "}", "", "stop() {", "  echo stop", "}") },
    };

    [Theory]
    [MemberData(nameof(StructuralFixtures))]
    public void Keys_kinds_ranges_sections_and_chunks_equal_the_structural_analyzer_where_it_is_right(string path, string content)
    {
        var structural = Analyze(path, content);
        var tree = AnalyzeTree(path, content);
        Assert.Equal(structural.Shape(), tree.Shape());
        Assert.Equal(structural.Imports(), tree.Imports());
        Assert.Equal(structural.Relations.Where(r => r.Kind is RelationKinds.Inherits or RelationKinds.Implements).Select(r => r.FromKey + ">" + r.ToKey),
            tree.Relations.Where(r => r.Kind is RelationKinds.Inherits or RelationKinds.Implements).Select(r => r.FromKey + ">" + r.ToKey));
        Assert.Equal(structural.Sections.Select(s => (s.Title, s.Level, s.StartLine, s.EndLine)), tree.Sections.Select(s => (s.Title, s.Level, s.StartLine, s.EndLine)));
        Assert.Equal(structural.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)), tree.Chunks!.Select(c => (c.StartLine, c.EndLine, c.HeadingPath)));
        Assert.Equal(structural.Title, tree.Title);
    }

    private static class LanguageKinds
    {
        public const string Typedef = "typedef";
    }
}
