// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;
using static ContextIndex.UnitTests.Analyzers.Code.TreeSitter.TreeSitterTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code.TreeSitter;

/// <summary>
/// Calls and instantiations: within a file from the file analysis, between files from the call graph (corpus analyzer). A relation is
/// only written when its target exists, and never twice.
/// </summary>
public sealed class TreeSitterCallTests
{
    [Fact]
    public void Python_calls_within_a_file_resolve_functions_methods_classes_and_inherited_methods()
    {
        var analysis = AnalyzeTree("shop/cart.py", Lines(
            "class Base:",
            "    def log(self, text):",
            "        print(text)",
            "",
            "class Cart(Base):",
            "    def __init__(self, repo: Repo):",
            "        self.repo = repo",
            "        self.items = []",
            "",
            "    def add(self, item):",
            "        self.items.append(item)",
            "        self.log('added')",
            "        return total(self.items)",
            "",
            "def total(items):",
            "    return sum(i.price for i in items)",
            "",
            "def checkout():",
            "    cart = Cart(None)",
            "    cart.add(1)",
            "    unknown()",
            "    return total([])"));
        const string M = "shop.cart";
        Assert.Equal(
        [
            $"function:{M}.checkout -> constructor:{M}.cart.__init__",
            $"function:{M}.checkout -> function:{M}.total",
            $"function:{M}.checkout -> method:{M}.cart.add",
            $"method:{M}.cart.add -> function:{M}.total",
            $"method:{M}.cart.add -> method:{M}.base.log",
        ], analysis.Calls().Distinct());
        Assert.Equal([$"function:{M}.checkout -> type:{M}.cart"], analysis.Calls(RelationKinds.Uses));
        Assert.All(analysis.Relations.Where(r => r.Kind == RelationKinds.Calls), r =>
        {
            Assert.Equal(Certainty.Verified, r.Certainty);
            Assert.Equal("syntactic", r.Properties!["resolution"]);
            Assert.Equal("python", r.Properties["language"]);
        });
    }

    [Fact]
    public void Python_call_graph_follows_imports_package_reexports_and_annotated_parameters()
    {
        var graph = CallGraph(
            ("app/__init__.py", Lines("from .applications import FastAPI as FastAPI")),
            ("app/applications.py", Lines(
                "from app.routing import APIRouter",
                "class FastAPI:",
                "    def __init__(self):",
                "        self.router = APIRouter()",
                "    def get(self, path):",
                "        return self.router.add(path)")),
            ("app/routing.py", Lines(
                "class APIRouter:",
                "    def add(self, path):",
                "        return path")),
            ("app/utils.py", Lines("def slug(text):", "    return text")),
            ("main.py", Lines(
                "from app import FastAPI",
                "from app import utils",
                "import app.routing as routing",
                "from pydantic import BaseModel",
                "def build(app: FastAPI):",
                "    app.get('/')",
                "    utils.slug('x')",
                "    routing.APIRouter()",
                "    BaseModel()",
                "app = FastAPI()")));
        Assert.Equal(["constructor:app.applications.fastapi.__init__ -> type:app.routing.apirouter"], graph["app/applications.py"].Calls(RelationKinds.Uses));
        Assert.Equal(["method:app.applications.fastapi.get -> method:app.routing.apirouter.add"], graph["app/applications.py"].Calls());
        Assert.Equal(
        [
            "function:main.build -> function:app.utils.slug",
            "function:main.build -> method:app.applications.fastapi.get",
            "library:main -> constructor:app.applications.fastapi.__init__",
        ], graph["main.py"].Calls());
        Assert.Equal(
        [
            "function:main.build -> type:app.routing.apirouter",
            "library:main -> type:app.applications.fastapi",
        ], graph["main.py"].Calls(RelationKinds.Uses));
        // Nothing points to packages that are not part of the folder.
        Assert.DoesNotContain(graph.Values.SelectMany(a => a.Relations), r => r.ToKey.Contains("basemodel", StringComparison.Ordinal));
    }

    [Fact]
    public void TypeScript_calls_this_members_typed_fields_imports_namespaces_and_new()
    {
        var files = new[]
        {
            ("src/repo.ts", Lines(
                "export class Repo {",
                "  save(order: Order): void {}",
                "}",
                "export function connect(): Repo { return new Repo() }")),
            ("src/index.ts", Lines("export { connect as open } from './repo'", "export * from './util'")),
            ("src/util.ts", Lines("export const slug = (text: string) => text.toLowerCase()")),
            ("src/service.ts", Lines(
                "import { Repo } from './repo'",
                "import { open, slug } from './index'",
                "import * as util from './util'",
                "import express from 'express'",
                "export class OrderService {",
                "  constructor(private readonly repo: Repo) {}",
                "  place(order: Order) {",
                "    this.validate(order)",
                "    this.repo.save(order)",
                "    util.slug('x')",
                "    return slug(order.id)",
                "  }",
                "  validate(order: Order) { return express() }",
                "}",
                "export function create() {",
                "  const service = new OrderService(open())",
                "  service.place({ id: '1' })",
                "}")),
        };
        var file = AnalyzeTree(files[3].Item1, files[3].Item2);
        const string M = "src.service";
        Assert.Equal(
        [
            $"function:{M}.create -> constructor:{M}.orderservice.constructor",
            $"function:{M}.create -> method:{M}.orderservice.place",
            $"method:{M}.orderservice.place -> method:{M}.orderservice.validate",
        ], file.Calls());
        var graph = CallGraph(files);
        Assert.Equal(
        [
            $"function:{M}.create -> function:src.repo.connect",
            $"method:{M}.orderservice.place -> function:src.util.slug",
            $"method:{M}.orderservice.place -> method:src.repo.repo.save",
        ], graph["src/service.ts"].Calls());
        Assert.Empty(graph["src/service.ts"].Calls(RelationKinds.Uses)); // OrderService is in the same file: the file analysis has it
        Assert.Equal(["function:src.repo.connect -> type:src.repo.repo"], AnalyzeTree(files[0].Item1, files[0].Item2).Calls(RelationKinds.Uses));
    }

    [Fact]
    public void JavaScript_commonjs_requires_bind_modules_and_members()
    {
        var graph = CallGraph(
            ("lib/util.js", Lines("function merge(a, b) { return a }", "module.exports = { merge }")),
            ("lib/app.js", Lines(
                "const { merge } = require('./util')",
                "const util = require('./util')",
                "function init() {",
                "  merge({}, {})",
                "  util.merge({}, {})",
                "}")));
        Assert.Equal(["function:lib.app.init -> function:lib.util.merge"], graph["lib/app.js"].Calls());
    }

    [Fact]
    public void Java_calls_through_fields_parameters_locals_imports_same_package_and_base_classes()
    {
        var graph = CallGraph(
            ("src/main/java/org/acme/model/BaseEntity.java", Lines(
                "package org.acme.model;",
                "public class BaseEntity {",
                "    public void setId(Integer id) { }",
                "}")),
            ("src/main/java/org/acme/owner/Owner.java", Lines(
                "package org.acme.owner;",
                "import org.acme.model.BaseEntity;",
                "public class Owner extends BaseEntity {",
                "    public String getName() { return \"\"; }",
                "}")),
            ("src/main/java/org/acme/owner/OwnerRepository.java", Lines(
                "package org.acme.owner;",
                "import org.springframework.data.repository.Repository;",
                "public interface OwnerRepository extends Repository<Owner, Integer> {",
                "    Owner findById(Integer id);",
                "}")),
            ("src/main/java/org/acme/owner/OwnerController.java", Lines(
                "package org.acme.owner;",
                "import java.util.List;",
                "class OwnerController {",
                "    private final OwnerRepository owners;",
                "    OwnerController(OwnerRepository owners) { this.owners = owners; }",
                "    String show(int id) {",
                "        Owner owner = this.owners.findById(id);",
                "        owner.setId(id);",
                "        owners.save(owner);",
                "        var copy = new Owner();",
                "        for (Owner o : List.of(owner)) { o.getName(); }",
                "        return format(copy.getName());",
                "    }",
                "    private String format(String text) { return text.trim(); }",
                "}")));
        const string C = "org.acme.owner.ownercontroller";
        Assert.Equal(
        [
            $"method:{C}.show -> method:org.acme.model.baseentity.setid",
            $"method:{C}.show -> method:org.acme.owner.owner.getname",
            $"method:{C}.show -> method:org.acme.owner.ownerrepository.findbyid",
        ], graph["src/main/java/org/acme/owner/OwnerController.java"].Calls());
        Assert.Equal([$"method:{C}.show -> type:org.acme.owner.owner"], graph["src/main/java/org/acme/owner/OwnerController.java"].Calls(RelationKinds.Uses));
        // save() is inherited from a type outside the folder: no relation.
        Assert.DoesNotContain(graph.Values.SelectMany(a => a.Relations), r => r.ToKey.EndsWith(".save", StringComparison.Ordinal));
        var file = AnalyzeTree("src/main/java/org/acme/owner/OwnerController.java", Lines(
            "package org.acme.owner;",
            "class OwnerController {",
            "    String show() { return format(\"x\"); }",
            "    private String format(String text) { return text; }",
            "}"));
        Assert.Equal([$"method:{C}.show -> method:{C}.format"], file.Calls());
    }

    [Fact]
    public void Go_calls_across_the_files_of_a_package_receivers_struct_fields_and_imported_packages()
    {
        var graph = CallGraph(
            ("gin.go", Lines(
                "package gin",
                "import \"github.com/gin-gonic/gin/render\"",
                "type Engine struct { trees methodTrees }",
                "func New() *Engine { return &Engine{} }",
                "func (engine *Engine) handle(c *Context) {",
                "\tc.Next()",
                "\tc.engine.handle(c)",
                "\trender.WriteJSON(nil)",
                "\tdebugPrint(\"x\")",
                "\tlen(engine.trees)",
                "}")),
            ("context.go", Lines(
                "package gin",
                "type Context struct { engine *Engine }",
                "func (c *Context) Next() {}",
                "func debugPrint(format string) {}")),
            ("render/json.go", Lines(
                "package render",
                "func WriteJSON(obj any) error { return nil }")),
            ("cmd/main.go", Lines(
                "package main",
                "import gin \"github.com/gin-gonic/gin\"",
                "func main() {",
                "\tengine := gin.New()",
                "\tvar c gin.Context",
                "\tc.Next()",
                "}")));
        Assert.Equal(
        [
            "method:gin.engine.handle -> function:gin.debugprint",
            "method:gin.engine.handle -> function:render.writejson",
            "method:gin.engine.handle -> method:gin.context.next",
        ], graph["gin.go"].Calls());
        Assert.Equal(
        [
            "function:cmd.main -> function:gin.new",
            "function:cmd.main -> method:gin.context.next",
        ], graph["cmd/main.go"].Calls());
        // c.engine.handle(c) is a call of the same file: the file analysis reports it.
        var file = AnalyzeTree("gin.go", Lines(
            "package gin",
            "type Engine struct { }",
            "type Context struct { engine *Engine }",
            "func (engine *Engine) handle(c *Context) {",
            "\tc.engine.handle(c)",
            "\t_ = Engine{}",
            "}"));
        Assert.Empty(file.Calls()); // recursion is no relation
        Assert.Equal(["method:gin.engine.handle -> type:gin.engine"], file.Calls(RelationKinds.Uses));
    }

    [Fact]
    public void The_call_graph_never_repeats_relations_of_the_file_analysis()
    {
        var content = Lines("def a():", "    return b()", "def b():", "    return 1");
        Assert.Equal(["function:m.a -> function:m.b"], AnalyzeTree("m.py", content).Calls());
        Assert.Empty(CallGraph(("m.py", content))["m.py"].Relations);
    }
}
