// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.CSharp;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.CSharp;

public class CSharpCorpusAnalyzerRobustnessTests
{
    [Fact]
    public async Task Malformed_code_does_not_throw_and_still_yields_entities()
    {
        (string, string)[] files =
        [
            ("Broken.cs", """
                namespace Broken
                {
                    public class Half :
                    {
                        public void M( { if (
                    }
                    public class Ok { public int X { get; set; } }
                """),
            ("Garbage.cs", "}}}} class <<< %%% \"unterminated"),
            ("Empty.cs", ""),
        ];
        var results = await CSharpTestCorpus.AnalyzeAsync(files: files);
        Assert.Equal(3, results.Count);
        // Parser error recovery nests Ok inside the broken Half class; both are still reported.
        results["Broken.cs"].Entity("type:broken.half");
        Assert.Single(results["Broken.cs"].Entities, e => e.Kind == EntityKinds.Class && e.Name == "Ok");
        Assert.Single(results["Broken.cs"].Entities, e => e.Kind == EntityKinds.Property && e.Name == "X");
        Assert.Empty(results["Empty.cs"].Entities);
    }

    [Fact]
    public async Task Non_csharp_and_duplicate_files_are_ignored()
    {
        var files = new List<SourceFile>
        {
            new("a.cs", ".cs", "namespace N; public class A {}", SourceKind.Code),
            new("a.cs", ".cs", "namespace N; public class A {}", SourceKind.Code),
            new("readme.md", ".md", "# Hi", SourceKind.Documentation),
        };
        var results = await new CSharpCorpusAnalyzer().AnalyzeAsync(CSharpTestCorpus.Context(), files, TestContext.Current.CancellationToken);
        Assert.Equal(["a.cs"], results.Keys);
        results["a.cs"].Entity("type:n.a");
    }

    [Fact]
    public async Task Empty_input_returns_empty_result()
    {
        var results = await new CSharpCorpusAnalyzer().AnalyzeAsync(CSharpTestCorpus.Context(), [], TestContext.Current.CancellationToken);
        Assert.Empty(results);
    }

    [Fact]
    public async Task Cancellation_is_respected()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new CSharpCorpusAnalyzer().AnalyzeAsync(CSharpTestCorpus.Context(), CSharpTestCorpus.SourceFiles(CSharpTestCorpus.Files), cts.Token));
    }

    [Fact]
    public async Task Oversized_corpus_falls_back_to_syntax_only_with_warning()
    {
        var analyzer = new CSharpCorpusAnalyzer(maxSemanticFiles: 1, maxSemanticCharacters: long.MaxValue);
        var results = await CSharpTestCorpus.AnalyzeAsync(analyzer: analyzer);

        var warnings = results.Values.SelectMany(a => a.Diagnostics).Where(d => d.Severity == DiagnosticSeverity.Warning).ToList();
        var warning = Assert.Single(warnings);
        Assert.Equal(CSharpCorpusAnalyzer.AnalyzerId, warning.AnalyzerId);
        Assert.Contains("syntax-only", warning.Message, StringComparison.Ordinal);

        var service = results["src/Orders/OrderService.cs"];
        var type = service.Entity("type:myapp.orders.orderservice");
        Assert.Equal((4, 22), (type.StartLine, type.EndLine));
        service.Entity("method:myapp.orders.orderservice.create(string)");
        service.Entity("method:myapp.orders.orderservice.create(string,int)");
        service.Entity("constructor:myapp.orders.orderservice.#ctor(iorderrepository)");
        // Written base names are mapped to declared corpus types, but stay inferred.
        var implements = service.Relation("type:myapp.orders.orderservice", RelationKinds.Implements, "type:myapp.orders.iorderservice");
        Assert.Equal(Certainty.Inferred, implements.Certainty);
        Assert.Equal(Certainty.Inferred, results["src/Web/OrdersController.cs"]
            .Relation("type:myapp.web.orderscontroller", RelationKinds.Inherits, "type:controllerbase").Certainty);
        // No semantic facts in fallback mode.
        Assert.DoesNotContain(results.Values.SelectMany(a => a.Relations), r => r.Kind is RelationKinds.Calls or RelationKinds.Uses or RelationKinds.Exposes or RelationKinds.MapsTo);
        Assert.DoesNotContain(results.Values.SelectMany(a => a.Entities), e => e.Kind == EntityKinds.Endpoint);
    }

    [Fact]
    public async Task Character_limit_also_triggers_fallback()
    {
        var analyzer = new CSharpCorpusAnalyzer(maxSemanticFiles: 100, maxSemanticCharacters: 10);
        var results = await CSharpTestCorpus.AnalyzeAsync(analyzer: analyzer);
        Assert.Single(results.Values.SelectMany(a => a.Diagnostics), d => d.Severity == DiagnosticSeverity.Warning);
        Assert.DoesNotContain(results.Values.SelectMany(a => a.Relations), r => r.Kind == RelationKinds.Calls);
    }

    [Fact]
    public async Task Nested_generic_and_explicit_members_get_stable_keys()
    {
        (string, string)[] files =
        [
            ("Repo.cs", """
                namespace App.Data;

                public class Repository<T> : IDisposable where T : class
                {
                    public T? Find(int id) => default;
                    public TOut Map<TOut>(T item) => default!;
                    public T this[int index] => default!;
                    void IDisposable.Dispose() { }
                    public static Repository<T> operator +(Repository<T> a, Repository<T> b) => a;
                    public const int PageSize = 50;
                    protected internal string? Name;

                    public class Page
                    {
                        public bool TryGet(out T? value, ref int cursor) { value = null; return false; }
                    }
                }
                """),
        ];
        var file = (await CSharpTestCorpus.AnalyzeAsync(files: files))["Repo.cs"];
        var type = file.Entity("type:app.data.repository");
        Assert.Equal("1", type.Properties!["arity"]);
        Assert.Equal("public class Repository<T> : IDisposable", type.Signature);
        file.Relation("type:app.data.repository", RelationKinds.Implements, "type:system.idisposable");
        file.Entity("method:app.data.repository.find(int)");
        file.Entity("method:app.data.repository.map(t)`1");
        file.Entity("property:app.data.repository.this(int)");
        file.Entity("method:app.data.repository.idisposable.dispose()");
        file.Entity("method:app.data.repository.op_addition(repository<t>,repository<t>)");
        Assert.Equal("const", file.Entity("field:app.data.repository.pagesize").Properties!["modifiers"]);
        Assert.Equal("protected internal", file.Entity("field:app.data.repository.name").Properties!["accessibility"]);
        var nested = file.Entity("type:app.data.repository.page");
        Assert.Equal("type:app.data.repository", nested.ContainerKey);
        // Nullable reference annotations are not part of member keys (T? == T for reference types).
        Assert.Equal("type:app.data.repository.page", file.Entity("method:app.data.repository.page.tryget(out t,ref int)").ContainerKey);
    }

    [Fact]
    public async Task Sql_scanner_skips_ctes_functions_and_non_sql_text()
    {
        (string, string)[] files =
        [
            ("Sql.cs", """
                namespace App;

                public class Db
                {
                    public void Run(Db db, int id)
                    {
                        db.Execute("WITH recent AS (SELECT * FROM sales.Orders) SELECT * FROM recent JOIN OPENJSON(@j) j ON 1 = 1");
                        db.Execute("Copy data from somewhere");
                        db.ExecuteAsync("UPDATE [dbo].[Customers] SET Name = 'x' WHERE Id = " + id);
                        db.Query("EXEC dbo.RebuildIndexes");
                    }

                    public int Execute(string sql) => 0;
                    public Task<int> ExecuteAsync(string sql) => Task.FromResult(0);
                    public int Query(string sql) => 0;
                }
                """),
        ];
        var file = (await CSharpTestCorpus.AnalyzeAsync(files: files))["Sql.cs"];
        const string run = "method:app.db.run(db,int)";
        file.Relation(run, RelationKinds.Reads, "table:sales.orders");
        file.NoRelation(run, RelationKinds.Reads, "table:recent");
        Assert.DoesNotContain(file.Relations, r => r.ToKey.Contains("openjson", StringComparison.Ordinal) || r.ToKey.Contains("somewhere", StringComparison.Ordinal));
        Assert.Equal(Certainty.Inferred, file.Relation(run, RelationKinds.Writes, "table:dbo.customers").Certainty);
        Assert.Equal(Certainty.Inferred, file.Relation(run, RelationKinds.Calls, "procedure:dbo.rebuildindexes").Certainty);
        // Calls to the source-defined helpers are semantic facts.
        Assert.Equal(Certainty.Verified, file.Relation(run, RelationKinds.Calls, "method:app.db.execute(string)").Certainty);
    }

    [Fact]
    public async Task Controller_routes_support_tokens_absolute_templates_and_constraints()
    {
        (string, string)[] files =
        [
            ("Api.cs", """
                using Microsoft.AspNetCore.Mvc;

                namespace App.Api;

                [Route("api/v1/[controller]/[action]")]
                public class ProductsController : Controller
                {
                    [HttpGet("{id:int?}")]
                    public IActionResult DetailsAsync(int id) => Ok();

                    [HttpDelete("/admin/products/{id}")]
                    public IActionResult Remove(int id) => Ok();

                    [AcceptVerbs("PUT", "PATCH")]
                    public IActionResult Update() => Ok();

                    [NonAction]
                    [HttpGet("hidden")]
                    public IActionResult Hidden() => Ok();
                }
                """),
        ];
        var file = (await CSharpTestCorpus.AnalyzeAsync(files: files))["Api.cs"];
        var details = file.Entity("endpoint:get /api/v1/products/details/{id}");
        Assert.Equal("/api/v1/Products/Details/{id:int?}", details.Properties!["route"]);
        file.Relation("method:app.api.productscontroller.detailsasync(int)", RelationKinds.Exposes, "endpoint:get /api/v1/products/details/{id}");
        file.Entity("endpoint:delete /admin/products/{id}");
        file.Entity("endpoint:put /api/v1/products/update");
        file.Entity("endpoint:patch /api/v1/products/update");
        Assert.DoesNotContain(file.Entities, e => e.Kind == EntityKinds.Endpoint && e.Key.Contains("hidden", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Entity_type_configuration_and_lambda_builders_map_tables()
    {
        (string, string)[] files =
        [
            ("Model.cs", """
                namespace App.Model;
                public class Customer { public int Id { get; set; } }
                public class Address { public int Id { get; set; } }
                """),
            ("Config.cs", """
                using Microsoft.EntityFrameworkCore;
                using Microsoft.EntityFrameworkCore.Metadata.Builders;
                using App.Model;

                namespace App.Data;

                public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
                {
                    public void Configure(EntityTypeBuilder<Customer> builder)
                    {
                        builder.ToTable("Customers", schema: "crm");
                    }
                }

                public class AppDb : DbContext
                {
                    public DbSet<Customer> Customers { get; set; } = null!;
                    public DbSet<Address> Addresses { get; set; } = null!;

                    protected override void OnModelCreating(ModelBuilder modelBuilder)
                    {
                        modelBuilder.Entity<Address>(b =>
                        {
                            b.ToTable("tbl_address");
                        });
                    }
                }
                """),
        ];
        var file = (await CSharpTestCorpus.AnalyzeAsync(files: files))["Config.cs"];
        Assert.Equal(11, file.Relation("type:app.model.customer", RelationKinds.MapsTo, "table:crm.customers").Line);
        Assert.Equal(Certainty.Verified, file.Relation("type:app.model.address", RelationKinds.MapsTo, "table:tbl_address").Certainty);
        file.NoRelation("type:app.model.customer", RelationKinds.MapsTo, "table:customers");
        file.NoRelation("type:app.model.address", RelationKinds.MapsTo, "table:addresses");
    }
}
