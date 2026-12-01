// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code;

/// <summary>Go, Rust, C, C++ and Swift.</summary>
public sealed class SystemsLanguageTests
{
    [Fact]
    public void Go_types_functions_methods_and_imports()
    {
        var analysis = Analyze("internal/store/store.go", Lines(
            "package store",                                         // 1
            "",                                                      // 2
            "import (",                                              // 3
            "\t\"context\"",                                         // 4
            "\t\"fmt\"",                                             // 5
            "\tdb \"github.com/acme/shop/internal/db\"",             // 6
            ")",                                                     // 7
            "",                                                      // 8
            "import \"net/http\"",                                   // 9
            "",                                                      // 10
            "// Store keeps orders.",                                // 11
            "type Store struct {",                                   // 12
            "\tdb *db.Conn",                                         // 13
            "}",                                                     // 14
            "",                                                      // 15
            "type Saver interface {",                                // 16
            "\tSave(ctx context.Context) error",                     // 17
            "}",                                                     // 18
            "",                                                      // 19
            "type ID string",                                        // 20
            "",                                                      // 21
            "func New(conn *db.Conn) *Store {",                      // 22
            "\treturn &Store{db: conn}",                             // 23
            "}",                                                     // 24
            "",                                                      // 25
            "func (s *Store) Save(ctx context.Context) error {",     // 26
            "\tfmt.Println(\"save {\")",                             // 27
            "\treturn nil",                                          // 28
            "}",                                                     // 29
            "",                                                      // 30
            "type (",                                                // 31
            "\tOption struct{ name string }",                        // 32
            ")"));                                                   // 33
        const string P = "internal.store";
        analysis.HasEntity("library:" + P, EntityKinds.Library, 1, 33);
        analysis.HasEntity($"type:{P}.store", EntityKinds.Struct, 12, 14);
        analysis.HasEntity($"type:{P}.saver", EntityKinds.Interface, 16, 18);
        analysis.HasEntity($"type:{P}.id", "typedef", 20, 20);
        analysis.HasEntity($"function:{P}.new", EntityKinds.Function, 22, 24);
        var save = analysis.HasEntity($"method:{P}.store.save", EntityKinds.Method, 26, 29);
        Assert.Equal($"type:{P}.store", save.ContainerKey);
        Assert.Equal("Store", save.Properties!["receiver"]);
        analysis.HasEntity($"type:{P}.option", EntityKinds.Struct, 32, 32);
        Assert.Equal(["package:go/context", "package:go/fmt", "library:github_com.acme.shop.internal.db", "package:go/net/http"], analysis.Imports());
        analysis.ChunksAreOrderedAndDisjoint();
        Assert.Contains(analysis.Chunks!, c => c.StartLine <= 11 && c.EndLine >= 14 && c.HeadingPath!.Contains("Store", StringComparison.Ordinal));
    }

    [Fact]
    public void Go_module_roots_use_the_package_name_and_major_versions_are_dropped()
    {
        var root = Analyze("chi.go", Lines("package chi", "", "func NewRouter() *Mux { return nil }"));
        Assert.Contains(root.Entities, e => e.Key == "library:chi");
        root.HasEntity("function:chi.newrouter", EntityKinds.Function, 3, 3);
        var user = Analyze("middleware/logger.go", Lines("package middleware", "", "import \"github.com/go-chi/chi/v5\"", "import \"github.com/go-chi/chi/v5/middleware/sub\""));
        Assert.Equal(["library:github_com.go-chi.chi", "library:github_com.go-chi.chi.middleware.sub"], user.Imports());
    }

    [Fact]
    public void Rust_structs_traits_impls_macros_and_use_trees()
    {
        var analysis = Analyze("src/store/mod.rs", Lines(
            "use std::collections::HashMap;",                         // 1
            "use crate::models::{Order, line::Line};",                // 2
            "use super::db::Pool as DbPool;",                         // 3
            "use serde::Serialize;",                                  // 4
            "mod helpers;",                                           // 5
            "",                                                       // 6
            "/// An order store.",                                    // 7
            "#[derive(Debug, Clone)]",                                // 8
            "pub struct Store<'a> {",                                 // 9
            "    orders: HashMap<&'a str, Order>,",                   // 10
            "}",                                                      // 11
            "",                                                       // 12
            "pub trait Repository {",                                 // 13
            "    fn save(&self, order: &Order) -> Result<(), String>;", // 14
            "}",                                                      // 15
            "",                                                       // 16
            "impl<'a> Repository for Store<'a> {",                    // 17
            "    fn save(&self, order: &Order) -> Result<(), String> {", // 18
            "        let s = \"not { a brace\";",                     // 19
            "        let c = '{';",                                   // 20
            "        Ok(())",                                         // 21
            "    }",                                                  // 22
            "}",                                                      // 23
            "",                                                       // 24
            "impl<'a> Store<'a> {",                                   // 25
            "    pub fn new() -> Self { Store { orders: HashMap::new() } }", // 26
            "}",                                                      // 27
            "",                                                       // 28
            "pub enum Status { Open, Closed }",                       // 29
            "pub type Id = u64;",                                     // 30
            "pub async fn run() {}",                                  // 31
            "macro_rules! log { ($x:expr) => { println!(\"{}\", $x) }; }")); // 32
        const string P = "store";
        analysis.HasEntity($"type:{P}.store", EntityKinds.Struct, 8, 11);
        var trait = analysis.HasEntity($"type:{P}.repository", EntityKinds.Interface, 13, 15);
        Assert.Equal("trait", trait.Properties!["declaration"]);
        analysis.HasEntity($"method:{P}.repository.save", EntityKinds.Method, 14, 14);
        var save = analysis.HasEntity($"method:{P}.store.save", EntityKinds.Method, 18, 22);
        Assert.Equal($"type:{P}.store", save.ContainerKey);
        analysis.HasEntity($"method:{P}.store.new", EntityKinds.Method, 26, 26);
        analysis.HasEntity($"type:{P}.status", EntityKinds.Enum, 29, 29);
        analysis.HasEntity($"type:{P}.id", "typedef", 30, 30);
        analysis.HasEntity($"function:{P}.run", EntityKinds.Function, 31, 31);
        Assert.Equal("macro", analysis.Entity($"function:{P}.log").Properties!["declaration"]);
        analysis.HasRelation($"type:{P}.store", "type:repository", RelationKinds.Implements);
        Assert.Equal(["package:rust/std", "library:models", "library:models.line", "library:db", "package:rust/serde", "library:store.helpers"], analysis.Imports());
        Assert.Contains(analysis.Sections, s => s.Title == "impl Repository for Store" && s.StartLine == 17 && s.EndLine == 23);
    }

    [Fact]
    public void Rust_crate_roots_and_child_modules()
    {
        var root = Analyze("src/lib.rs", Lines("pub mod api;", "mod util;", "pub fn version() -> &'static str { \"1\" }"));
        Assert.Contains(root.Entities, e => e.Key == "library:crate");
        Assert.Equal(["library:api", "library:util"], root.Imports());
        root.HasEntity("function:crate.version", EntityKinds.Function, 3, 3);
        var member = Analyze("crates/shop/src/lib.rs", Lines("mod api;"));
        Assert.Contains(member.Entities, e => e.Key == "library:shop");
        Assert.Contains(Analyze("src/api/orders.rs", Lines("fn a() {}")).Entities, e => e.Key == "library:api.orders");
    }

    [Fact]
    public void C_functions_typedefs_prototypes_and_includes()
    {
        var analysis = Analyze("src/main.c", Lines(
            "#include <stdio.h>",                                     // 1
            "#include \"store.h\"",                                   // 2
            "#include \"util/strings.h\"",                            // 3
            "",                                                       // 4
            "typedef struct {",                                       // 5
            "    int id;",                                            // 6
            "} order_t;",                                             // 7
            "",                                                       // 8
            "struct node {",                                          // 9
            "    struct node *next;",                                 // 10
            "};",                                                     // 11
            "",                                                       // 12
            "static int count_orders(const order_t *orders, size_t n);", // 13
            "",                                                       // 14
            "static int",                                             // 15
            "count_orders(const order_t *orders, size_t n)",          // 16
            "{",                                                      // 17
            "    return (int)n; /* } */",                             // 18
            "}",                                                      // 19
            "",                                                       // 20
            "int main(int argc, char **argv) {",                      // 21
            "    printf(\"%d}\\n\", count_orders(NULL, 0));",         // 22
            "    return 0;",                                          // 23
            "}"));                                                    // 24
        analysis.HasEntity("type:order_t", EntityKinds.Struct, 5, 7);
        analysis.HasEntity("type:node", EntityKinds.Struct, 9, 11);
        var count = analysis.HasEntity("function:count_orders", EntityKinds.Function, 16, 19); // the definition replaces the prototype
        Assert.Equal("library:src.main", count.ContainerKey);
        analysis.HasEntity("function:main", EntityKinds.Function, 21, 24);
        Assert.Equal(["package:c/stdio.h", "library:src.store_h", "library:util.strings_h"], analysis.Imports());
        Assert.Contains(Analyze("src/store.h", Lines("int store_open(void);")).Entities, e => e.Key == "library:src.store_h");
    }

    [Fact]
    public void Cpp_namespaces_classes_and_out_of_line_members()
    {
        var analysis = Analyze("src/model/order.cpp", Lines(
            "#include <vector>",                                       // 1
            "namespace shop {",                                        // 2
            "namespace model {",                                       // 3
            "class Order : public Entity, private Noncopyable {",       // 4
            "public:",                                                 // 5
            "    explicit Order(int id);",                             // 6
            "    ~Order();",                                           // 7
            "    virtual double total() const;",                       // 8
            "    template <typename T>",                               // 9
            "    T get(const std::string& key) const { return T(); }", // 10
            "private:",                                                // 11
            "    int id_;",                                            // 12
            "};",                                                      // 13
            "}  // namespace model",                                   // 14
            "",                                                        // 15
            "double model::Order::total() const {",                    // 16
            "    return 0.0;",                                         // 17
            "}",                                                       // 18
            "",                                                        // 19
            "model::Order::Order(int id) : id_(id) {}",                // 20
            "}"));                                                     // 21
        analysis.HasEntity("namespace:shop", EntityKinds.Namespace, 2, 21);
        analysis.HasEntity("namespace:shop.model", EntityKinds.Namespace, 3, 14);
        analysis.HasEntity("type:shop.model.order", EntityKinds.Class, 4, 13);
        analysis.HasEntity("constructor:shop.model.order.order", EntityKinds.Constructor, 20, 20);
        analysis.HasEntity("method:shop.model.order.~order", EntityKinds.Method, 7, 7);
        var total = analysis.HasEntity("method:shop.model.order.total", EntityKinds.Method, 16, 18);
        Assert.Equal("type:shop.model.order", total.ContainerKey);
        analysis.HasEntity("method:shop.model.order.get", EntityKinds.Method, 10, 10);
        analysis.HasRelation("type:shop.model.order", "type:entity", RelationKinds.Inherits);
        analysis.HasRelation("type:shop.model.order", "type:noncopyable", RelationKinds.Inherits);
        Assert.Equal(["package:c/vector"], analysis.Imports());
    }

    [Fact]
    public void Swift_protocols_classes_extensions_and_initializers()
    {
        var analysis = Analyze("Sources/Shop/OrderStore.swift", Lines(
            "import Foundation",                                      // 1
            "import UIKit",                                           // 2
            "",                                                       // 3
            "protocol Store: AnyObject {",                            // 4
            "    func save(_ order: Order) throws",                   // 5
            "}",                                                      // 6
            "",                                                       // 7
            "final class OrderStore: Store, Codable {",               // 8
            "    private var orders: [Order] = []",                   // 9
            "",                                                       // 10
            "    init(orders: [Order]) {",                            // 11
            "        self.orders = orders",                           // 12
            "    }",                                                  // 13
            "",                                                       // 14
            "    func save(_ order: Order) throws {",                 // 15
            "        orders.append(order)",                           // 16
            "    }",                                                  // 17
            "",                                                       // 18
            "    class func make() -> OrderStore { OrderStore(orders: []) }", // 19
            "}",                                                      // 20
            "",                                                       // 21
            "extension OrderStore: CustomStringConvertible {",        // 22
            "    var description: String { \"\\(orders.count) orders }\" }", // 23
            "    func reset() { orders = [] }",                       // 24
            "}",                                                      // 25
            "",                                                       // 26
            "struct Order: Hashable { let id: Int }",                 // 27
            "enum Status { case open, closed }",                      // 28
            "typealias Orders = [Order]"));                           // 29
        analysis.HasEntity("type:store", EntityKinds.Interface, 4, 6);
        analysis.HasEntity("method:store.save", EntityKinds.Method, 5, 5);
        analysis.HasEntity("type:orderstore", EntityKinds.Class, 8, 20);
        analysis.HasEntity("constructor:orderstore.init", EntityKinds.Constructor, 11, 13);
        analysis.HasEntity("method:orderstore.save", EntityKinds.Method, 15, 17);
        analysis.HasEntity("method:orderstore.make", EntityKinds.Method, 19, 19);
        var reset = analysis.HasEntity("method:orderstore.reset", EntityKinds.Method, 24, 24);
        Assert.Equal("type:orderstore", reset.ContainerKey);
        analysis.HasEntity("type:order", EntityKinds.Struct, 27, 27);
        analysis.HasEntity("type:status", EntityKinds.Enum, 28, 28);
        analysis.HasEntity("type:orders", "typedef", 29, 29);
        analysis.HasRelation("type:orderstore", "type:store", RelationKinds.Inherits);
        analysis.HasRelation("type:orderstore", "type:codable", RelationKinds.Implements);
        analysis.HasRelation("type:orderstore", "type:customstringconvertible", RelationKinds.Implements);
        analysis.HasRelation("type:store", "type:anyobject", RelationKinds.Inherits);
        Assert.Equal(["package:swift/foundation", "package:swift/uikit"], analysis.Imports());
        Assert.Equal("OrderStore", analysis.Title);
    }
}
