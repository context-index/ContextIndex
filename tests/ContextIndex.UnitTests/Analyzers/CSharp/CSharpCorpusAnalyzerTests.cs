// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.CSharp;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.CSharp;

public class CSharpCorpusAnalyzerTests
{
    private static async Task<DocumentAnalysis> FileAsync(string path) => (await CSharpTestCorpus.VerifiedResult)[path];

    [Fact]
    public void Metadata_and_applicability()
    {
        var analyzer = new CSharpCorpusAnalyzer();
        Assert.Equal("csharp-roslyn", analyzer.Id);
        Assert.Equal("C# (Roslyn semantic model)", analyzer.DisplayName);
        Assert.Equal("1.0.0", analyzer.Version);
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("a/B.cs", ".cs", 10, SourceKind.Code)));
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("a/B.CS", ".CS", 10, SourceKind.Code)));
        Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor("a/b.csx", ".csx", 10, SourceKind.Code)));
        Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor("a/b.md", ".md", 10, SourceKind.Documentation)));
    }

    [Fact]
    public async Task Returns_one_analysis_per_file_without_document_entities_or_contains_relations()
    {
        var results = await CSharpTestCorpus.VerifiedResult;
        Assert.Equal(CSharpTestCorpus.Files.Select(f => f.Path).Order(), results.Keys.Order());
        foreach (var analysis in results.Values)
        {
            Assert.DoesNotContain(analysis.Entities, e => e.Kind == EntityKinds.Document || e.Key.StartsWith("document:", StringComparison.Ordinal));
            Assert.DoesNotContain(analysis.Relations, r => r.Kind == RelationKinds.Contains);
            Assert.Null(analysis.Chunks);
            Assert.Empty(analysis.Sections);
            Assert.DoesNotContain(analysis.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
        }
    }

    [Fact]
    public async Task Type_entities_have_keys_signatures_lines_and_properties()
    {
        var service = (await FileAsync("src/Orders/OrderService.cs")).Entity("type:myapp.orders.orderservice");
        Assert.Equal(EntityKinds.Class, service.Kind);
        Assert.Equal("OrderService", service.Name);
        Assert.Equal("MyApp.Orders.OrderService", service.QualifiedName);
        Assert.Equal("public sealed class OrderService : IOrderService", service.Signature);
        Assert.Equal((4, 22), (service.StartLine, service.EndLine));
        Assert.Equal(Certainty.Verified, service.Certainty);
        Assert.Null(service.ContainerKey);
        Assert.Equal("Coordinates order retrieval.", service.Description);
        Assert.Equal("public", service.Properties!["accessibility"]);
        Assert.Equal("sealed", service.Properties["modifiers"]);
        Assert.Equal("service", service.Properties["role"]);

        var iface = (await FileAsync("src/Orders/IOrderService.cs")).Entity("type:myapp.orders.iorderservice");
        Assert.Equal(EntityKinds.Interface, iface.Kind);
        Assert.Equal((3, 6), (iface.StartLine, iface.EndLine));

        var record = (await FileAsync("src/Orders/Order.cs")).Entity("type:myapp.orders.customer");
        Assert.Equal(EntityKinds.Record, record.Kind);
        Assert.Equal("public record Customer(int Id, string Name)", record.Signature);
        var positional = (await FileAsync("src/Orders/Order.cs")).Entity("property:myapp.orders.customer.name");
        Assert.Equal("type:myapp.orders.customer", positional.ContainerKey);
        Assert.Equal((10, 10), (positional.StartLine, positional.EndLine));
    }

    [Fact]
    public async Task Roles_are_classified_heuristically_as_properties()
    {
        Assert.Equal("controller", (await FileAsync("src/Web/OrdersController.cs")).Entity("type:myapp.web.orderscontroller").Properties!["role"]);
        Assert.Equal("dbcontext", (await FileAsync("src/Data/ShopDbContext.cs")).Entity("type:myapp.data.shopdbcontext").Properties!["role"]);
        Assert.Equal("repository", (await FileAsync("src/Orders/OrderRepository.cs")).Entity("type:myapp.orders.orderrepository").Properties!["role"]);
        Assert.Equal("entity", (await FileAsync("src/Orders/Order.cs")).Entity("type:myapp.orders.order").Properties!["role"]);
        Assert.Equal("entity", (await FileAsync("src/Billing/Payment.cs")).Entity("type:myapp.billing.payment").Properties!["role"]);
    }

    [Fact]
    public async Task Members_have_exact_keys_lines_containers_and_signatures()
    {
        var file = await FileAsync("src/Orders/OrderService.cs");
        var ctor = file.Entity("constructor:myapp.orders.orderservice.#ctor(iorderrepository)");
        Assert.Equal(EntityKinds.Constructor, ctor.Kind);
        Assert.Equal("OrderService", ctor.Name);
        Assert.Equal((8, 11), (ctor.StartLine, ctor.EndLine));
        Assert.Equal("public OrderService(IOrderRepository repository)", ctor.Signature);

        var get = file.Entity("method:myapp.orders.orderservice.getasync(int,cancellationtoken)");
        Assert.Equal(EntityKinds.Method, get.Kind);
        Assert.Equal("GetAsync", get.Name);
        Assert.Equal("MyApp.Orders.OrderService.GetAsync(int,CancellationToken)", get.QualifiedName);
        Assert.Equal((13, 17), (get.StartLine, get.EndLine));
        Assert.Equal("type:myapp.orders.orderservice", get.ContainerKey);
        Assert.Equal("public async Task<Order?> GetAsync(int id, CancellationToken cancellationToken)", get.Signature);
        Assert.Equal(Certainty.Verified, get.Certainty);

        // Private fields are not indexed; public properties are.
        Assert.DoesNotContain(file.Entities, e => e.Kind == EntityKinds.Field);
        var number = (await FileAsync("src/Orders/Order.cs")).Entity("property:myapp.orders.order.number");
        Assert.Equal("public string Number { get; set; }", number.Signature);
        Assert.Equal((6, 6), (number.StartLine, number.EndLine));
    }

    [Fact]
    public async Task Overloads_produce_distinct_member_keys()
    {
        var file = await FileAsync("src/Orders/OrderService.cs");
        var one = file.Entity("method:myapp.orders.orderservice.create(string)");
        var two = file.Entity("method:myapp.orders.orderservice.create(string,int)");
        Assert.Equal((19, 21), (one.StartLine, two.StartLine));
        Assert.Equal(2, file.Entities.Count(e => e.Name == "Create"));
    }

    [Fact]
    public async Task Implements_interface_from_another_file_with_fact_certainty()
    {
        var relation = (await FileAsync("src/Orders/OrderService.cs"))
            .Relation("type:myapp.orders.orderservice", RelationKinds.Implements, "type:myapp.orders.iorderservice");
        Assert.Equal(Certainty.Verified, relation.Certainty);
        Assert.Equal(4, relation.Line);
    }

    [Fact]
    public async Task Inherits_external_metadata_base_type()
    {
        Assert.SkipUnless(CSharpMetadataReferences.HasAspNetCore, "ASP.NET Core shared framework not installed.");
        var relation = (await FileAsync("src/Web/OrdersController.cs"))
            .Relation("type:myapp.web.orderscontroller", RelationKinds.Inherits, "type:microsoft.aspnetcore.mvc.controllerbase");
        Assert.Equal(Certainty.Verified, relation.Certainty);
        Assert.Equal(8, relation.Line);
    }

    [Fact]
    public async Task Unresolved_base_types_are_inferred_by_written_name()
    {
        var file = await FileAsync("src/Legacy/LegacyThing.cs");
        Assert.Equal(Certainty.Inferred, file.Relation("type:myapp.legacy.legacything", RelationKinds.Inherits, "type:baseentity").Certainty);
        Assert.Equal(Certainty.Inferred, file.Relation("type:myapp.legacy.legacything", RelationKinds.Implements, "type:iauditable").Certainty);
        var dbContext = (await FileAsync("src/Data/ShopDbContext.cs"))
            .Relation("type:myapp.data.shopdbcontext", RelationKinds.Inherits, "type:dbcontext");
        Assert.Equal(Certainty.Inferred, dbContext.Certainty);
    }

    [Fact]
    public async Task Calls_target_source_members_across_files()
    {
        var call = (await FileAsync("src/Orders/OrderService.cs")).Relation(
            "method:myapp.orders.orderservice.getasync(int,cancellationtoken)", RelationKinds.Calls,
            "method:myapp.orders.iorderrepository.findasync(int,cancellationtoken)");
        Assert.Equal(Certainty.Verified, call.Certainty);
        Assert.Equal(15, call.Line);

        var controller = await FileAsync("src/Web/OrdersController.cs");
        controller.Relation("method:myapp.web.orderscontroller.get(int,cancellationtoken)", RelationKinds.Calls,
            "method:myapp.orders.iorderservice.getasync(int,cancellationtoken)");
        // Framework (metadata) methods such as Ok()/NotFound() are not call targets.
        Assert.All(controller.Relations.Where(r => r.Kind == RelationKinds.Calls), r => Assert.StartsWith("method:myapp.", r.ToKey, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Calls_into_other_partial_part()
    {
        var call = (await FileAsync("src/Orders/OrderValidator.cs")).Relation(
            "method:myapp.orders.ordervalidator.validate(order)", RelationKinds.Calls, "method:myapp.orders.ordervalidator.hasnumber(order)");
        Assert.Equal(Certainty.Verified, call.Certainty);
    }

    [Fact]
    public async Task Partial_class_parts_emit_their_own_type_entity()
    {
        var first = (await FileAsync("src/Orders/OrderValidator.cs")).Entity("type:myapp.orders.ordervalidator");
        var second = (await FileAsync("src/Orders/OrderValidator.Rules.cs")).Entity("type:myapp.orders.ordervalidator");
        Assert.Equal((3, 6), (first.StartLine, first.EndLine));
        Assert.Equal((3, 6), (second.StartLine, second.EndLine));
        Assert.Equal("public partial class OrderValidator : IValidator", first.Signature);
        Assert.Equal("public partial class OrderValidator", second.Signature);
        (await FileAsync("src/Orders/OrderValidator.cs")).Relation("type:myapp.orders.ordervalidator", RelationKinds.Implements, "type:myapp.orders.ivalidator");
        Assert.DoesNotContain((await FileAsync("src/Orders/OrderValidator.Rules.cs")).Relations, r => r.Kind == RelationKinds.Implements);
        var helper = (await FileAsync("src/Orders/OrderValidator.Rules.cs")).Entity("method:myapp.orders.ordervalidator.hasnumber(order)");
        Assert.Equal("private", helper.Properties!["accessibility"]);
    }

    [Fact]
    public async Task Uses_relations_reference_source_types_only()
    {
        var file = await FileAsync("src/Orders/OrderService.cs");
        file.Relation("constructor:myapp.orders.orderservice.#ctor(iorderrepository)", RelationKinds.Uses, "type:myapp.orders.iorderrepository");
        file.Relation("method:myapp.orders.orderservice.getasync(int,cancellationtoken)", RelationKinds.Uses, "type:myapp.orders.order");
        var creation = file.Relation("method:myapp.orders.orderservice.create(string)", RelationKinds.Uses, "type:myapp.orders.order");
        Assert.Equal(Certainty.Verified, creation.Certainty);
        Assert.DoesNotContain(file.Relations, r => r.Kind == RelationKinds.Uses && (r.ToKey.StartsWith("type:system", StringComparison.Ordinal) || r.ToKey == "type:myapp.orders.orderservice"));
        // Generic arguments: Task<IEnumerable<Customer>> uses Customer.
        (await FileAsync("src/Orders/OrderRepository.cs")).Relation(
            "method:myapp.orders.orderrepository.customerswithordersasync()", RelationKinds.Uses, "type:myapp.orders.customer");
    }

    [Fact]
    public async Task Controller_actions_expose_attribute_routed_endpoints()
    {
        var file = await FileAsync("src/Web/OrdersController.cs");
        var get = file.Entity("endpoint:get /api/orders/{id}");
        Assert.Equal(EntityKinds.Endpoint, get.Kind);
        Assert.Equal("GET", get.Properties!["httpMethod"]);
        Assert.Equal("/api/Orders/{id}", get.Properties["route"]);
        Assert.Equal("MyApp.Web.OrdersController.Get", get.Properties["handler"]);
        Assert.Equal((14, 19), (get.StartLine, get.EndLine));
        var exposes = file.Relation("method:myapp.web.orderscontroller.get(int,cancellationtoken)", RelationKinds.Exposes, "endpoint:get /api/orders/{id}");
        Assert.Equal(14, exposes.Line);

        file.Entity("endpoint:post /api/orders");
        file.Relation("method:myapp.web.orderscontroller.create(order)", RelationKinds.Exposes, "endpoint:post /api/orders");
        var expected = CSharpMetadataReferences.HasAspNetCore ? Certainty.Verified : Certainty.Inferred;
        Assert.Equal(expected, get.Certainty);
        Assert.Equal(expected, exposes.Certainty);
    }

    [Fact]
    public async Task Minimal_api_with_fluent_map_group_exposes_endpoint_and_calls_handler()
    {
        var file = await FileAsync("src/Web/CustomerEndpoints.cs");
        var endpoint = file.Entity("endpoint:get /api/customers/{id}");
        Assert.Equal("/api/customers/{id}", endpoint.Properties!["route"]);
        Assert.Equal("MyApp.Web.CustomerEndpoints.GetCustomer", endpoint.Properties["handler"]);
        Assert.Equal((7, 7), (endpoint.StartLine, endpoint.EndLine));
        file.Relation("method:myapp.web.customerendpoints.mapcustomerendpoints(iendpointroutebuilder)", RelationKinds.Exposes, "endpoint:get /api/customers/{id}");
        var handler = file.Relation("endpoint:get /api/customers/{id}", RelationKinds.Calls, "method:myapp.web.customerendpoints.getcustomer(int)");
        Assert.Equal(7, handler.Line);
        Assert.Equal(CSharpMetadataReferences.HasAspNetCore ? Certainty.Verified : Certainty.Inferred, endpoint.Certainty);
        Assert.Equal(CSharpMetadataReferences.HasAspNetCore ? Certainty.Verified : Certainty.Inferred, handler.Certainty);
    }

    [Fact]
    public async Task Minimal_api_in_top_level_statements_uses_group_variable_and_document_owner()
    {
        var file = await FileAsync("src/Web/Program.cs");
        var endpoint = file.Entity("endpoint:get /api/v2/orders/{id}");
        Assert.Equal("/api/v2/orders/{id:int}", endpoint.Properties!["route"]);
        Assert.Equal("lambda", endpoint.Properties["handler"]);
        var documentKey = EntityKey.Document(CSharpTestCorpus.SourceName, "src/Web/Program.cs");
        file.Relation(documentKey, RelationKinds.Exposes, "endpoint:get /api/v2/orders/{id}");
        file.Relation("endpoint:get /api/v2/orders/{id}", RelationKinds.Calls, "method:myapp.web.customerendpoints.describe(int)");
        file.Relation(documentKey, RelationKinds.Calls, "method:myapp.web.customerendpoints.mapcustomerendpoints(iendpointroutebuilder)");
    }

    [Fact]
    public async Task DbContext_maps_entities_to_tables_with_explicit_and_conventional_names()
    {
        var file = await FileAsync("src/Data/ShopDbContext.cs");
        var fluent = file.Relation("type:myapp.orders.order", RelationKinds.MapsTo, "table:sales.orders");
        Assert.Equal(Certainty.Verified, fluent.Certainty);
        Assert.Equal(9, fluent.Line);
        Assert.Equal("fluent", fluent.Properties!["source"]);

        var convention = file.Relation("type:myapp.orders.invoice", RelationKinds.MapsTo, "table:invoices");
        Assert.Equal(Certainty.Inferred, convention.Certainty);
        Assert.Equal("convention", convention.Properties!["source"]);
        Assert.Equal(10, convention.Line);

        var attribute = file.Relation("type:myapp.billing.payment", RelationKinds.MapsTo, "table:billing.payments");
        Assert.Equal(Certainty.Verified, attribute.Certainty);
        Assert.Equal("attribute", attribute.Properties!["source"]);
        Assert.DoesNotContain(file.Relations, r => r.ToKey == "table:orders");
    }

    [Fact]
    public async Task Table_attribute_maps_class_to_table()
    {
        var relation = (await FileAsync("src/Billing/Payment.cs")).Relation("type:myapp.billing.payment", RelationKinds.MapsTo, "table:billing.payments");
        Assert.Equal(Certainty.Verified, relation.Certainty);
        Assert.Equal(5, relation.Line);
    }

    [Fact]
    public async Task Raw_sql_in_dapper_calls_and_commands_yields_inferred_reads_and_writes()
    {
        var file = await FileAsync("src/Orders/OrderRepository.cs");
        const string query = "method:myapp.orders.orderrepository.customerswithordersasync()";
        var customers = file.Relation(query, RelationKinds.Reads, "table:dbo.customers");
        var orders = file.Relation(query, RelationKinds.Reads, "table:dbo.orders");
        Assert.Equal((Certainty.Inferred, Certainty.Inferred), (customers.Certainty, orders.Certainty));
        Assert.Equal(22, customers.Line);
        Assert.Equal("QueryAsync", customers.Properties!["via"]);

        const string archive = "method:myapp.orders.orderrepository.archive(int)";
        Assert.Equal(Certainty.Inferred, file.Relation(archive, RelationKinds.Writes, "table:dbo.orders").Certainty);
        Assert.Equal(28, file.Relation(archive, RelationKinds.Writes, "table:archive.orders").Line);
        Assert.Equal(Certainty.Inferred, file.Relation(archive, RelationKinds.Reads, "table:dbo.orders").Certainty);
    }

    [Fact]
    public async Task Documented_fact_certainty_propagates_but_heuristics_stay_inferred()
    {
        var results = await CSharpTestCorpus.AnalyzeAsync(Certainty.Documented);
        var service = results["src/Orders/OrderService.cs"];
        Assert.Equal(Certainty.Documented, service.Entity("type:myapp.orders.orderservice").Certainty);
        Assert.Equal(Certainty.Documented, service.Entity("method:myapp.orders.orderservice.getasync(int,cancellationtoken)").Certainty);
        Assert.Equal(Certainty.Documented, service.Relation("type:myapp.orders.orderservice", RelationKinds.Implements, "type:myapp.orders.iorderservice").Certainty);
        Assert.Equal(Certainty.Documented, service.Relation("method:myapp.orders.orderservice.getasync(int,cancellationtoken)", RelationKinds.Calls,
            "method:myapp.orders.iorderrepository.findasync(int,cancellationtoken)").Certainty);
        Assert.Equal(Certainty.Inferred, results["src/Legacy/LegacyThing.cs"].Relation("type:myapp.legacy.legacything", RelationKinds.Inherits, "type:baseentity").Certainty);
        Assert.Equal(Certainty.Inferred, results["src/Data/ShopDbContext.cs"].Relation("type:myapp.orders.invoice", RelationKinds.MapsTo, "table:invoices").Certainty);
        Assert.Equal(Certainty.Documented, results["src/Data/ShopDbContext.cs"].Relation("type:myapp.orders.order", RelationKinds.MapsTo, "table:sales.orders").Certainty);
        Assert.All(results.Values.SelectMany(a => a.Entities.Concat<object>(a.Relations)),
            item => Assert.NotEqual(Certainty.Verified, item is ExtractedEntity e ? e.Certainty : ((ExtractedRelation)item).Certainty));
    }
}
