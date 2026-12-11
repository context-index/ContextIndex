// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Dart.DartTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Dart;

public sealed class DartAnalyzerModelTests
{
    private const string Path = "packages/shop/lib/src/models/order.dart";
    private const string Lib = "src/models/order";
    private const string T = "type:dart:" + Lib + "#";

    private const string Source = """
        import 'package:json_annotation/json_annotation.dart';
        import 'package:meta/meta.dart';

        part 'order.g.dart';

        enum OrderStatus {
          pending('P'),
          paid('X'),
          shipped('S');

          const OrderStatus(this.code);

          final String code;

          bool get isFinal => this == shipped;
        }

        abstract class Entity {
          String get id;
        }

        mixin Auditable on Entity {
          DateTime? updatedAt;

          void touch() => updatedAt = DateTime.now();
        }

        /// An order.
        @JsonSerializable()
        @immutable
        class Order extends Entity with Auditable implements Comparable<Order> {
          Order({required this.id, this.status = OrderStatus.pending, List<OrderLine>? lines})
              : lines = lines ?? const [],
                _cache = {};

          Order.empty() : this(id: '');

          const Order.fixed(this.id) : status = OrderStatus.paid, lines = const [], _cache = const {};

          factory Order.fromJson(Map<String, dynamic> json) => _$OrderFromJson(json);

          @override
          final String id;
          final OrderStatus status;
          final List<OrderLine> lines;
          final Map<String, Object> _cache;

          static const int maxLines = 100, minLines = 1;

          double get total => lines.fold(0, (sum, l) => sum + l.amount);
          Money get price => Money.zero;

          set note(String value) {}
          String get note => '';

          bool operator ==(Object other) => other is Order && other.id == id;

          int operator [](int index) => index;

          @override
          int compareTo(Order other) => id.compareTo(other.id);

          Map<String, dynamic> toJson() => _$OrderToJson(this);
        }

        class OrderLine {
          const OrderLine(this.amount);
          final double amount;
        }

        extension OrderListX on List<Order> {
          double get grandTotal => fold(0, (s, o) => s + o.total);
        }

        extension on String {
          bool get isBlank => trim().isEmpty;
        }

        extension type OrderId(String value) implements Object {
          OrderId.parse(String raw) : this(raw.trim());
        }

        class Repo<T extends Entity> {
          final Map<String, T> _items = <String, T>{};
          T? find(String id) => _items[id];
        }

        typedef OrderMap = Map<String, Order>;
        typedef void OrderCallback(Order order);

        const defaultStatus = OrderStatus.pending;

        Order parseOrder(String json) => Order.fromJson(jsonDecode(json));
        """;

    [Fact]
    public async Task Library_id_uses_the_path_below_the_last_lib_segment()
    {
        var a = await AnalyzeAsync(Source, Path);
        Assert.Empty(a.Diagnostics);
        var library = a.Entity("library:dart:" + Lib);
        Assert.Equal("order.dart", library.Name);
        Assert.Equal(Lib, library.QualifiedName);
        Assert.Equal(Source.Split('\n').Length, library.EndLine);
        Assert.Equal("Order", a.Title);
        Assert.Equal(Lib, a.Metadata["dart.libraryId"]);
    }

    [Fact]
    public async Task Enhanced_enum_with_values_constructor_and_members()
    {
        var a = await AnalyzeAsync(Source, Path);
        var status = a.Entity(T + "orderstatus");
        Assert.Equal(EntityKinds.Enum, status.Kind);
        Assert.Equal((LineOf(Source, "enum OrderStatus"), LineOf(Source, "}", 1)), (status.StartLine, status.EndLine));

        foreach (var value in new[] { "pending", "paid", "shipped" })
        {
            var field = a.Entity($"field:dart:{Lib}#orderstatus.{value}");
            Assert.Equal(EntityKinds.Field, field.Kind);
            Assert.Equal("true", field.Prop("enumValue"));
            Assert.Equal(status.Key, field.ContainerKey);
        }
        Assert.Equal(LineOf(Source, "paid('X')"), a.Entity($"field:dart:{Lib}#orderstatus.paid").StartLine);
        var ctor = a.Entity($"constructor:dart:{Lib}#orderstatus.orderstatus");
        Assert.Equal("true", ctor.Prop("const"));
        Assert.Equal("String", a.Entity($"field:dart:{Lib}#orderstatus.code").Prop("type"));
        Assert.Equal("get", a.Entity($"method:dart:{Lib}#orderstatus.isfinal").Prop("accessor"));
    }

    [Fact]
    public async Task Extends_with_implements_and_on_relations()
    {
        var a = await AnalyzeAsync(Source, Path);
        var order = a.Entity(T + "order");
        Assert.Equal(EntityKinds.Class, order.Kind);
        Assert.Equal(LineOf(Source, "@JsonSerializable"), order.StartLine);
        Assert.Equal("An order.", order.Description);
        Assert.Equal("class Order extends Entity with Auditable implements Comparable<Order>", order.Signature);

        var inherits = a.Relation(order.Key, T + "entity", RelationKinds.Inherits);
        Assert.Equal(Certainty.Verified, inherits.Certainty);
        Assert.Equal(LineOf(Source, "class Order extends"), inherits.Line);
        Assert.Null(inherits.Properties);
        Assert.Equal("mixin", a.Relation(order.Key, T + "auditable", RelationKinds.Inherits).Prop("via"));
        a.Relation(order.Key, "type:dart:#comparable", RelationKinds.Implements);

        var auditable = a.Entity(T + "auditable");
        Assert.Equal(EntityKinds.Mixin, auditable.Kind);
        Assert.Equal("on", a.Relation(auditable.Key, T + "entity", RelationKinds.Uses).Prop("via"));
        Assert.Equal("Entity", auditable.Prop("on"));

        var entity = a.Entity(T + "entity");
        Assert.Equal("abstract", entity.Prop("modifiers"));
        Assert.Equal("true", a.Entity($"method:dart:{Lib}#entity.id").Prop("abstract"));
    }

    [Fact]
    public async Task Codegen_annotations_are_type_properties()
    {
        var a = await AnalyzeAsync(Source, Path);
        var order = a.Entity(T + "order");
        Assert.Equal("JsonSerializable,immutable", order.Prop("annotations"));
        Assert.Equal("json_serializable", order.Prop("codegen"));
        Assert.Equal("true", order.Prop("immutable"));
    }

    [Fact]
    public async Task Constructors_factory_named_const_and_redirecting()
    {
        var a = await AnalyzeAsync(Source, Path);
        var main = a.Entity($"constructor:dart:{Lib}#order.order");
        Assert.Equal("Order", main.Name);
        Assert.Equal((LineOf(Source, "  Order({required"), LineOf(Source, "_cache = {};")), (main.StartLine, main.EndLine));
        Assert.Equal("Order({required this.id, this.status = OrderStatus.pending, List<OrderLine>? lines}) : lines = lines ?? const [], _cache = {}", main.Signature);

        var empty = a.Entity($"constructor:dart:{Lib}#order.order.empty");
        Assert.Equal("Order.empty", empty.Name);
        Assert.Equal("Order.empty() : this(id: '')", empty.Signature);

        var fixedCtor = a.Entity($"constructor:dart:{Lib}#order.order.fixed");
        Assert.Equal("true", fixedCtor.Prop("const"));

        var fromJson = a.Entity($"constructor:dart:{Lib}#order.order.fromjson");
        Assert.Equal("true", fromJson.Prop("factory"));
        Assert.Equal(T + "order", fromJson.ContainerKey);

        // Constructors use same-file types with the fact certainty.
        Assert.Equal(Certainty.Verified, a.Relation(main.Key, T + "orderstatus", RelationKinds.Uses).Certainty);
        a.Relation(main.Key, T + "orderline", RelationKinds.Uses);
        a.Relation(fixedCtor.Key, T + "orderstatus", RelationKinds.Uses);
    }

    [Fact]
    public async Task Fields_getters_setters_and_operators()
    {
        var a = await AnalyzeAsync(Source, Path);
        var cache = a.Entity($"field:dart:{Lib}#order._cache");
        Assert.Equal("private", cache.Prop("visibility"));
        Assert.Equal("Map<String, Object>", cache.Prop("type"));

        var maxLines = a.Entity($"field:dart:{Lib}#order.maxlines");
        Assert.Equal("true", maxLines.Prop("static"));
        Assert.Equal("true", maxLines.Prop("const"));
        Assert.Equal("static const int maxLines = 100", maxLines.Signature);
        Assert.Equal("static const int minLines = 1", a.Entity($"field:dart:{Lib}#order.minlines").Signature);

        var getter = a.Entity($"method:dart:{Lib}#order.note");
        Assert.Equal("get", getter.Prop("accessor"));
        Assert.Equal(LineOf(Source, "String get note"), getter.StartLine);
        var setter = a.Entity($"method:dart:{Lib}#order.note=");
        Assert.Equal("set", setter.Prop("accessor"));
        Assert.Equal("note", setter.Name);
        Assert.Equal(LineOf(Source, "set note"), setter.StartLine);

        var eq = a.Entity($"method:dart:{Lib}#order.operator==");
        Assert.Equal("operator ==", eq.Name);
        Assert.Equal("==", eq.Prop("operator"));
        Assert.Equal("operator==", EntityKey.ShortName(eq.Key));
        Assert.Equal("operator[]", EntityKey.ShortName(a.Entity($"method:dart:{Lib}#order.operator[]").Key));

        a.Entity($"method:dart:{Lib}#order.compareto");
        a.Entity($"method:dart:{Lib}#order.tojson");
        Assert.Equal("double", a.Entity($"method:dart:{Lib}#order.total").Prop("returnType"));
    }

    [Fact]
    public async Task Extensions_extension_types_generics_and_typedefs()
    {
        var a = await AnalyzeAsync(Source, Path);
        var listX = a.Entity(T + "orderlistx");
        Assert.Equal(EntityKinds.Extension, listX.Kind);
        Assert.Equal("List<Order>", listX.Prop("on"));
        Assert.Equal("on", a.Relation(listX.Key, "type:dart:#list", RelationKinds.Uses).Prop("via"));
        a.Entity($"method:dart:{Lib}#orderlistx.grandtotal");

        var unnamed = a.Entity(T + "_on_string");
        Assert.Equal("extension on String", unnamed.Name);
        Assert.Equal(EntityKinds.Extension, unnamed.Kind);
        Assert.Equal(unnamed.Key, a.Entity($"method:dart:{Lib}#_on_string.isblank").ContainerKey);

        var orderId = a.Entity(T + "orderid");
        Assert.Equal(EntityKinds.Extension, orderId.Kind);
        Assert.Equal("true", orderId.Prop("extensionType"));
        Assert.Equal("String value", orderId.Prop("representation"));
        a.Relation(orderId.Key, "type:dart:#object", RelationKinds.Implements);
        a.Entity($"constructor:dart:{Lib}#orderid.orderid.parse");

        var repo = a.Entity(T + "repo");
        Assert.Equal("T extends Entity", repo.Prop("typeParameters"));
        Assert.Equal("class Repo<T extends Entity>", repo.Signature);
        a.Relation(repo.Key, T + "entity", RelationKinds.Uses);
        // Type parameters are never treated as types.
        Assert.DoesNotContain(a.Relations, r => r.ToKey == "type:dart:#t");

        var orderMap = a.Entity(T + "ordermap");
        Assert.Equal("typedef", orderMap.Kind);
        Assert.Equal("Map<String, Order>", orderMap.Prop("aliasOf"));
        Assert.Equal(Certainty.Verified, a.Relation(orderMap.Key, T + "order", RelationKinds.Uses).Certainty);
        Assert.Equal("typedef", a.Entity(T + "ordercallback").Kind);
    }

    [Fact]
    public async Task Top_level_functions_and_variables()
    {
        var a = await AnalyzeAsync(Source, Path);
        var variable = a.Entity($"variable:dart:{Lib}#defaultstatus");
        Assert.Equal("variable", variable.Kind);
        Assert.Equal("library:dart:" + Lib, variable.ContainerKey);
        Assert.Equal("true", variable.Prop("const"));
        a.Relation(variable.Key, T + "orderstatus", RelationKinds.Uses);

        var function = a.Entity($"function:dart:{Lib}#parseorder");
        Assert.Equal(EntityKinds.Function, function.Kind);
        Assert.Equal("Order parseOrder(String json)", function.Signature);
        Assert.Equal(LineOf(Source, "Order parseOrder"), function.StartLine);
        a.Relation(function.Key, T + "order", RelationKinds.Uses);
        Assert.Contains(a.Sections, s => s.Title == "parseOrder" && s.Level == 1);
    }

    [Fact]
    public async Task Documented_fact_certainty_propagates_but_inferred_stays_inferred()
    {
        var a = await AnalyzeAsync(Source, Path, Certainty.Documented);
        Assert.All(a.Entities, e => Assert.Equal(Certainty.Documented, e.Certainty));
        Assert.Equal(Certainty.Documented, a.Relation(T + "order", T + "entity", RelationKinds.Inherits).Certainty);
        Assert.Equal(Certainty.Documented, a.Relation(T + "order", "type:dart:#comparable", RelationKinds.Implements).Certainty);
        Assert.Equal(Certainty.Documented, a.Relation("library:dart:" + Lib, "library:dart:json_annotation", RelationKinds.Imports).Certainty);
        Assert.Equal(Certainty.Documented, a.Relation($"constructor:dart:{Lib}#order.order", T + "orderstatus", RelationKinds.Uses).Certainty);
        // Structural `on` clauses keep the fact certainty even for name-based targets.
        Assert.Equal(Certainty.Documented, a.Relation(T + "orderlistx", "type:dart:#list", RelationKinds.Uses).Certainty);
        // Heuristic usages of types from other files stay inferred.
        var inferred = a.Relation($"method:dart:{Lib}#order.price", "type:dart:#money", RelationKinds.Uses);
        Assert.Equal(Certainty.Inferred, inferred.Certainty);
        Assert.Equal(LineOf(Source, "Money get price"), inferred.Line);
        Assert.All(a.Relations.Where(r => r.Kind == RelationKinds.Uses && r.ToKey.StartsWith("type:dart:#", StringComparison.Ordinal)
                && r.Properties is null),
            r => Assert.Equal(Certainty.Inferred, r.Certainty));
    }
}
