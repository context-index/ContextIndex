// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code;

/// <summary>Python, Java, Kotlin, Scala and Groovy.</summary>
public sealed class PythonAndJvmTests
{
    internal static readonly string Python = Lines(
        "\"\"\"Order module.\"\"\"",                        // 1
        "from __future__ import annotations",               // 2
        "import os, sys",                                   // 3
        "from typing import Optional",                      // 4
        "from .models import Order",                        // 5
        "from ..db import session as db_session",           // 6
        "from . import utils, helpers",                     // 7
        "import app.config",                                // 8
        "",                                                 // 9
        "",                                                 // 10
        "@dataclass",                                       // 11
        "class OrderService(BaseService, metaclass=Meta):", // 12
        "    \"\"\"Saves orders.",                           // 13
        "",                                                 // 14
        "def not_a_function(self): pass",                   // 15
        "    \"\"\"",                                       // 16
        "",                                                 // 17
        "    def __init__(self, repo):",                    // 18
        "        self.repo = repo",                         // 19
        "",                                                 // 20
        "    async def save(self, order: Order) -> None:",  // 21
        "        def local():",                             // 22
        "            pass",                                 // 23
        "# a comment at column 0 inside the body",          // 24
        "        self.repo.save(order)",                    // 25
        "",                                                 // 26
        "",                                                 // 27
        "def create(",                                      // 28
        "    repo,",                                        // 29
        "):",                                               // 30
        "    return OrderService(repo)",                    // 31
        "",                                                 // 32
        "x = 1");                                           // 33

    [Fact]
    public void Python_declarations_follow_indentation()
    {
        var analysis = Analyze("app/services/orders.py", Python);
        const string M = "app.services.orders";
        var service = analysis.HasEntity($"type:{M}.orderservice", EntityKinds.Class, 11, 25);
        Assert.Equal("library:" + M, service.ContainerKey);
        analysis.HasEntity($"constructor:{M}.orderservice.__init__", EntityKinds.Constructor, 18, 19);
        analysis.HasEntity($"method:{M}.orderservice.save", EntityKinds.Method, 21, 25);
        analysis.HasEntity($"function:{M}.create", EntityKinds.Function, 28, 31);
        Assert.DoesNotContain(analysis.Entities, e => e.Name is "local" or "not_a_function");
        analysis.HasRelation($"type:{M}.orderservice", "type:baseservice", RelationKinds.Inherits);
        Assert.DoesNotContain(analysis.Relations, r => r.ToKey.Contains("meta", StringComparison.Ordinal));
        Assert.Equal("orders.py", analysis.Title); // no type is named like the file
    }

    [Fact]
    public void Python_imports_resolve_relative_packages_and_mark_the_standard_library()
    {
        var analysis = Analyze("app/services/orders.py", Python);
        Assert.Equal(
        [
            "package:python/__future__", "package:python/os", "package:python/sys", "package:python/typing",
            "library:app.services.models", "library:app.db", "library:app.services.utils", "library:app.services.helpers", "library:app.config",
        ], analysis.Imports());
        // __init__.py stands for its package: one dot is the package itself.
        var package = Analyze("app/services/__init__.py", Lines("from .orders import OrderService"));
        Assert.Equal(["library:app.services.orders"], package.Imports());
        Assert.Contains(package.Entities, e => e.Key == "library:app.services");
    }

    [Fact]
    public void Python_one_liners_and_nested_classes()
    {
        var analysis = Analyze("m.py", Lines(
            "class Empty: pass",
            "class Outer:",
            "    class Inner:",
            "        def run(self): return 1",
            "    def after(self):",
            "        return 2"));
        analysis.HasEntity("type:m.empty", EntityKinds.Class, 1, 1);
        analysis.HasEntity("type:m.outer", EntityKinds.Class, 2, 6);
        var inner = analysis.HasEntity("type:m.outer.inner", EntityKinds.Class, 3, 4);
        Assert.Equal("type:m.outer", inner.ContainerKey);
        analysis.HasEntity("method:m.outer.inner.run", EntityKinds.Method, 4, 4);
        analysis.HasEntity("method:m.outer.after", EntityKinds.Method, 5, 6);
    }

    [Fact]
    public void Java_types_members_and_package_imports()
    {
        var analysis = Analyze("src/main/java/com/acme/orders/OrderService.java", Lines(
            "package com.acme.orders;",                                          // 1
            "",                                                                  // 2
            "import java.util.List;",                                            // 3
            "import com.acme.core.BaseService;",                                 // 4
            "import static com.acme.util.Strings.trim;",                         // 5
            "import com.acme.model.*;",                                          // 6
            "",                                                                  // 7
            "/**",                                                               // 8
            " * Order service.",                                                 // 9
            " */",                                                               // 10
            "@Service",                                                          // 11
            "public class OrderService extends BaseService implements Saver<Order>, AutoCloseable {", // 12
            "    private final List<Order> orders = new ArrayList<>();",         // 13
            "",                                                                  // 14
            "    public OrderService(Repo repo) {",                              // 15
            "        super(repo);",                                              // 16
            "    }",                                                             // 17
            "",                                                                  // 18
            "    @Override",                                                     // 19
            "    public <T> List<T> find(String query, int limit) throws IOException {", // 20
            "        if (query == null) { return List.of(); }",                  // 21
            "        return repo.find(\"}\");",                                  // 22
            "    }",                                                             // 23
            "",                                                                  // 24
            "    public interface Listener {",                                   // 25
            "        void onSaved(Order order);",                                // 26
            "    }",                                                             // 27
            "",                                                                  // 28
            "    public enum Status { OPEN, CLOSED }",                           // 29
            "}"));                                                               // 30
        const string P = "com.acme.orders";
        var type = analysis.HasEntity($"type:{P}.orderservice", EntityKinds.Class, 11, 30);
        Assert.Equal(P, type.Properties!["namespace"]);
        Assert.Null(type.ContainerKey);
        analysis.HasEntity($"constructor:{P}.orderservice.orderservice", EntityKinds.Constructor, 15, 17);
        analysis.HasEntity($"method:{P}.orderservice.find", EntityKinds.Method, 19, 23);
        analysis.HasEntity($"type:{P}.orderservice.listener", EntityKinds.Interface, 25, 27);
        var onSaved = analysis.HasEntity($"method:{P}.orderservice.listener.onsaved", EntityKinds.Method, 26, 26);
        Assert.Equal("false", onSaved.Properties!["body"]);
        analysis.HasEntity($"type:{P}.orderservice.status", EntityKinds.Enum, 29, 29);
        analysis.HasRelation($"type:{P}.orderservice", "type:baseservice", RelationKinds.Inherits);
        analysis.HasRelation($"type:{P}.orderservice", "type:saver", RelationKinds.Implements);
        analysis.HasRelation($"type:{P}.orderservice", "type:autocloseable", RelationKinds.Implements);
        Assert.Equal(["package:jvm/java.util", "type:com.acme.core.baseservice", "type:com.acme.util.strings"], analysis.Imports());
        Assert.All(analysis.Relations.Where(r => r.Kind == RelationKinds.Imports), r => Assert.Equal(EntityKey.Document("src", "src/main/java/com/acme/orders/OrderService.java"), r.FromKey));
        Assert.Equal("OrderService", analysis.Title);
    }

    [Fact]
    public void Kotlin_classes_objects_companions_and_extension_functions()
    {
        var analysis = Analyze("app/src/main/kotlin/com/acme/app/OrderViewModel.kt", Lines(
            "package com.acme.app",                                                   // 1
            "",                                                                       // 2
            "import kotlinx.coroutines.flow.Flow",                                    // 3
            "import com.acme.data.Repo as Repository",                                // 4
            "",                                                                       // 5
            "data class Order(val id: String, val total: Double)",                    // 6
            "",                                                                       // 7
            "sealed interface Event",                                                 // 8
            "",                                                                       // 9
            "class OrderViewModel(private val repo: Repository) : ViewModel(), Event {", // 10
            "    val orders: Flow<List<Order>> = repo.orders()",                      // 11
            "",                                                                       // 12
            "    suspend fun refresh(force: Boolean = false) {",                      // 13
            "        repo.refresh(force)",                                            // 14
            "    }",                                                                  // 15
            "",                                                                       // 16
            "    fun total() = orders.value.sumOf { it.total }",                      // 17
            "",                                                                       // 18
            "    companion object {",                                                 // 19
            "        fun create(): OrderViewModel = OrderViewModel(Repo())",          // 20
            "    }",                                                                  // 21
            "}",                                                                      // 22
            "",                                                                       // 23
            "fun String.slug(): String = lowercase().replace(' ', '-')",              // 24
            "",                                                                       // 25
            "typealias OrderId = String",                                             // 26
            "",                                                                       // 27
            "enum class Status { OPEN, CLOSED }",                                     // 28
            "",                                                                       // 29
            "object Registry {",                                                      // 30
            "    fun register() {}",                                                  // 31
            "}"));                                                                    // 32
        const string P = "com.acme.app";
        analysis.HasEntity($"type:{P}.order", EntityKinds.Class, 6, 6);
        analysis.HasEntity($"type:{P}.event", EntityKinds.Interface, 8, 8);
        analysis.HasEntity($"type:{P}.orderviewmodel", EntityKinds.Class, 10, 22);
        analysis.HasEntity($"method:{P}.orderviewmodel.refresh", EntityKinds.Method, 13, 15);
        analysis.HasEntity($"method:{P}.orderviewmodel.total", EntityKinds.Method, 17, 17);
        var create = analysis.HasEntity($"method:{P}.orderviewmodel.create", EntityKinds.Method, 20, 20);
        Assert.Equal($"type:{P}.orderviewmodel", create.ContainerKey);
        var slug = analysis.HasEntity($"function:{P}.slug", EntityKinds.Function, 24, 24);
        Assert.Equal("String", slug.Properties!["receiver"]);
        analysis.HasEntity($"type:{P}.orderid", "typedef", 26, 26);
        analysis.HasEntity($"type:{P}.status", EntityKinds.Enum, 28, 28);
        var registry = analysis.HasEntity($"type:{P}.registry", EntityKinds.Class, 30, 32);
        Assert.Equal("object", registry.Properties!["declaration"]);
        analysis.HasEntity($"method:{P}.registry.register", EntityKinds.Method, 31, 31);
        analysis.HasRelation($"type:{P}.orderviewmodel", "type:viewmodel", RelationKinds.Inherits);
        analysis.HasRelation($"type:{P}.orderviewmodel", "type:event", RelationKinds.Implements);
        Assert.Equal(["package:jvm/kotlinx.coroutines", "type:com.acme.data.repo"], analysis.Imports());
    }

    [Fact]
    public void Scala_traits_objects_and_group_imports()
    {
        var analysis = Analyze("src/main/scala/shop/Orders.scala", Lines(
            "package shop",
            "import scala.concurrent.Future",
            "import shop.model.{Order, Line}",
            "",
            "trait Repo {",
            "  def find(id: String): Option[Order]",
            "}",
            "",
            "case class Total(amount: BigDecimal)",
            "",
            "object Orders extends App with Logging {",
            "  def run(): Unit = {",
            "    println(\"}\")",
            "  }",
            "}"));
        analysis.HasEntity("type:shop.repo", EntityKinds.Interface, 5, 7);
        analysis.HasEntity("method:shop.repo.find", EntityKinds.Method, 6, 6);
        analysis.HasEntity("type:shop.total", EntityKinds.Class, 9, 9);
        analysis.HasEntity("type:shop.orders", EntityKinds.Class, 11, 15);
        analysis.HasEntity("method:shop.orders.run", EntityKinds.Method, 12, 14);
        analysis.HasRelation("type:shop.orders", "type:app", RelationKinds.Inherits);
        analysis.HasRelation("type:shop.orders", "type:logging", RelationKinds.Implements);
        Assert.Equal(["package:jvm/scala.concurrent", "type:shop.model.order", "type:shop.model.line"], analysis.Imports());
    }

    [Fact]
    public void Groovy_and_gradle_blocks_become_sections()
    {
        var analysis = Analyze("build.gradle", Lines(
            "plugins {",
            "    id 'java'",
            "}",
            "",
            "dependencies {",
            "    implementation 'com.acme:core:1.0'",
            "}",
            "",
            "def version() {",
            "    return '1.0'",
            "}"));
        Assert.Contains(analysis.Sections, s => s.Title == "plugins" && s.StartLine == 1 && s.EndLine == 3);
        Assert.Contains(analysis.Sections, s => s.Title == "dependencies" && s.StartLine == 5 && s.EndLine == 7);
        analysis.HasEntity("function:version", EntityKinds.Function, 9, 11);
    }
}
