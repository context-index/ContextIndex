// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Dart.DartTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Dart;

public sealed class DartAnalyzerRestClientTests
{
    private const string RetrofitPath = "lib/src/api/orders_api.dart";
    private const string RetrofitLib = "src/api/orders_api";

    private const string Retrofit = """
        import 'package:dio/dio.dart';
        import 'package:retrofit/retrofit.dart';

        part 'orders_api.g.dart';

        @RestApi(baseUrl: 'https://api.example.com/v1')
        abstract class OrdersApi {
          factory OrdersApi(Dio dio, {String baseUrl}) = _OrdersApi;

          @GET('/orders/{id}')
          Future<Order> getOrder(@Path('id') String id);

          @POST('/orders')
          Future<Order> createOrder(@Body() CreateOrderRequest request);

          @DELETE('/orders/{id}')
          @Headers(<String, dynamic>{'X-Reason': 'cleanup'})
          Future<void> deleteOrder(@Path() String id, @Query('force') bool force);
        }
        """;

    [Fact]
    public async Task Retrofit_methods_become_client_endpoints()
    {
        var a = await AnalyzeAsync(Retrofit, RetrofitPath);
        Assert.Empty(a.Diagnostics);

        var api = a.Entity($"type:dart:{RetrofitLib}#ordersapi");
        Assert.Equal(EntityKinds.Class, api.Kind);
        Assert.Equal("retrofit", api.Prop("restClient"));
        Assert.Equal("retrofit", api.Prop("codegen"));
        Assert.Equal("https://api.example.com/v1", api.Prop("baseUrl"));
        Assert.Equal("abstract", api.Prop("modifiers"));

        var get = a.Entity("endpoint:get /orders/{id}");
        Assert.Equal(EntityKinds.Endpoint, get.Kind);
        Assert.Equal("GET /orders/{id}", get.Name);
        Assert.Equal("GET", get.Prop("httpMethod"));
        Assert.Equal("/orders/{id}", get.Prop("route"));
        Assert.Equal("true", get.Prop("client"));
        Assert.Equal("https://api.example.com/v1", get.Prop("baseUrl"));
        Assert.Equal("https://api.example.com/v1/orders/{id}", get.Prop("url"));
        Assert.Equal(LineOf(Retrofit, "@GET"), get.StartLine);
        Assert.Equal(LineOf(Retrofit, "Future<Order> getOrder"), get.EndLine);

        var getOrder = $"method:dart:{RetrofitLib}#ordersapi.getorder";
        var calls = a.Relation(getOrder, "endpoint:get /orders/{id}", RelationKinds.Calls);
        Assert.Equal(Certainty.Verified, calls.Certainty);
        Assert.Equal(LineOf(Retrofit, "@GET"), calls.Line);
        Assert.Equal("true", a.Entity(getOrder).Prop("abstract"));
        Assert.Equal("GET", a.Entity(getOrder).Prop("annotations"));

        a.Entity("endpoint:post /orders");
        a.Relation($"method:dart:{RetrofitLib}#ordersapi.createorder", "endpoint:post /orders", RelationKinds.Calls);
        a.Relation($"method:dart:{RetrofitLib}#ordersapi.deleteorder", "endpoint:delete /orders/{id}", RelationKinds.Calls);
        Assert.Equal("DELETE,Headers", a.Entity($"method:dart:{RetrofitLib}#ordersapi.deleteorder").Prop("annotations"));
    }

    [Fact]
    public async Task Retrofit_client_usages_and_part_directive()
    {
        var a = await AnalyzeAsync(Retrofit, RetrofitPath);
        var factory = a.Entity($"constructor:dart:{RetrofitLib}#ordersapi.ordersapi");
        Assert.Equal("true", factory.Prop("factory"));
        Assert.Equal("_OrdersApi", factory.Prop("redirectsTo"));
        Assert.Equal("factory OrdersApi(Dio dio, {String baseUrl}) = _OrdersApi", factory.Signature);
        Assert.Equal(Certainty.Inferred, a.Relation(factory.Key, "type:dart:#_ordersapi", RelationKinds.Uses).Certainty);
        Assert.False(a.HasRelation(factory.Key, "type:dart:#dio", RelationKinds.Uses));

        a.Relation($"method:dart:{RetrofitLib}#ordersapi.createorder", "type:dart:#createorderrequest", RelationKinds.Uses);
        a.Relation($"method:dart:{RetrofitLib}#ordersapi.getorder", "type:dart:#order", RelationKinds.Uses);
        // Parameter annotations (@Path, @Body) are not type usages.
        Assert.DoesNotContain(a.Relations, r => r.ToKey is "type:dart:#path" or "type:dart:#body" or "type:dart:#query");

        var part = a.Relation($"library:dart:{RetrofitLib}", $"library:dart:{RetrofitLib}.g", RelationKinds.Imports);
        Assert.Equal("part", part.Prop("directive"));
        a.Relation($"library:dart:{RetrofitLib}", "library:dart:retrofit", RelationKinds.Imports);
    }

    [Fact]
    public async Task Chopper_service_paths_are_combined_with_the_service_base_url()
    {
        const string source = """
            import 'package:chopper/chopper.dart';

            @ChopperApi(baseUrl: '/customers')
            abstract class CustomerService extends ChopperService {
              @Get(path: '/{id}')
              Future<Response<Customer>> getCustomer(@Path() String id);

              @Post()
              Future<Response> create(@Body() Map<String, dynamic> body);

              @Get(path: 'https://other.example.com/health?full=1')
              Future<Response> health();
            }
            """;
        var a = await AnalyzeAsync(source, "lib/services/customer_service.dart");
        Assert.Empty(a.Diagnostics);
        var service = a.Entity("type:dart:services/customer_service#customerservice");
        Assert.Equal("chopper", service.Prop("restClient"));
        a.Relation(service.Key, "type:dart:#chopperservice", RelationKinds.Inherits);

        var get = a.Entity("endpoint:get /customers/{id}");
        Assert.Equal("/customers/{id}", get.Prop("route"));
        Assert.Equal("chopper", get.Prop("clientType"));
        Assert.Null(get.Prop("url"));
        a.Relation("method:dart:services/customer_service#customerservice.getcustomer", get.Key, RelationKinds.Calls);
        a.Relation("method:dart:services/customer_service#customerservice.create", "endpoint:post /customers", RelationKinds.Calls);
        a.Relation("method:dart:services/customer_service#customerservice.health", "endpoint:get /health", RelationKinds.Calls);
        a.Relation("method:dart:services/customer_service#customerservice.getcustomer", "type:dart:#customer", RelationKinds.Uses);
    }

    [Fact]
    public async Task Non_literal_paths_are_reported_and_skipped()
    {
        const string source = """
            @RestApi()
            abstract class Api {
              @GET(Paths.orders)
              Future<String> list();
            }
            """;
        var a = await AnalyzeAsync(source, "lib/api.dart");
        Assert.DoesNotContain(a.Entities, e => e.Kind == EntityKinds.Endpoint);
        Assert.Contains(a.Diagnostics, d => d.Severity == DiagnosticSeverity.Info && d.Line == 3 && d.AnalyzerId == "dart");
    }
}
