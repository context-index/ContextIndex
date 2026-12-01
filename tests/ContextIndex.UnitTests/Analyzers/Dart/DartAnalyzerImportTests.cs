// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Dart;
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Dart.DartTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Dart;

public sealed class DartAnalyzerImportTests
{
    private const string Path = @"app\lib\src\services\order_service.dart";
    private const string Lib = "library:dart:src/services/order_service";

    private const string Source = """
        /// Order services.
        library orders.service;

        import 'dart:async';
        import 'dart:convert' show jsonDecode, jsonEncode;
        import 'package:http/http.dart' as http;
        import 'package:my_app/src/models/order.dart' hide OrderLine;
        import '../models/customer.dart';
        import './util.dart';
        import 'heavy.dart' deferred as heavy;
        import 'src/stub.dart'
            if (dart.library.io) 'src/io_impl.dart'
            if (dart.library.html) 'src/web_impl.dart';
        export 'src/public_api.dart' show OrderService;

        Future<void> syncOrders(http.Client client) async {
          await heavy.loadLibrary();
          final widget = heavy.HeavyWidget();
          final cfg = Config.load();
        }
        """;

    [Fact]
    public async Task Import_and_export_directives_become_imports_relations()
    {
        var a = await AnalyzeAsync(Source, Path);
        Assert.Empty(a.Diagnostics);
        var library = a.Entity(Lib);
        Assert.Equal("orders.service", library.Prop("libraryName"));
        Assert.Equal("Order services.", library.Description);
        Assert.Equal("orders.service", a.Metadata["dart.libraryName"]);

        Assert.Equal(LineOf(Source, "import 'dart:async'"), a.Relation(Lib, "library:dart:sdk/async", RelationKinds.Imports).Line);

        var convert = a.Relation(Lib, "library:dart:sdk/convert", RelationKinds.Imports);
        Assert.Equal("jsonDecode,jsonEncode", convert.Prop("show"));
        Assert.Equal("import", convert.Prop("directive"));

        Assert.Equal("http", a.Relation(Lib, "library:dart:http", RelationKinds.Imports).Prop("prefix"));
        Assert.Equal("OrderLine", a.Relation(Lib, "library:dart:src/models/order", RelationKinds.Imports).Prop("hide"));
        a.Relation(Lib, "library:dart:src/models/customer", RelationKinds.Imports);
        a.Relation(Lib, "library:dart:src/services/util", RelationKinds.Imports);

        var deferred = a.Relation(Lib, "library:dart:src/services/heavy", RelationKinds.Imports);
        Assert.Equal("true", deferred.Prop("deferred"));
        Assert.Equal("heavy", deferred.Prop("prefix"));

        var stub = a.Relation(Lib, "library:dart:src/services/src/stub", RelationKinds.Imports);
        Assert.Null(stub.Prop("conditional"));
        var io = a.Relation(Lib, "library:dart:src/services/src/io_impl", RelationKinds.Imports);
        Assert.Equal("true", io.Prop("conditional"));
        Assert.Equal("dart.library.io", io.Prop("condition"));
        Assert.Equal(LineOf(Source, "if (dart.library.io)"), io.Line);
        Assert.Equal("dart.library.html", a.Relation(Lib, "library:dart:src/services/src/web_impl", RelationKinds.Imports).Prop("condition"));

        var export = a.Relation(Lib, "library:dart:src/services/src/public_api", RelationKinds.Imports);
        Assert.Equal("export", export.Prop("directive"));
        Assert.Equal("OrderService", export.Prop("show"));
        Assert.All(a.Relations.Where(r => r.Kind == RelationKinds.Imports), r => Assert.Equal(Certainty.Verified, r.Certainty));
    }

    [Fact]
    public async Task Prefixed_references_are_inferred_type_usages()
    {
        var a = await AnalyzeAsync(Source, Path);
        var function = "function:dart:src/services/order_service#syncorders";
        Assert.Equal(Certainty.Inferred, a.Relation(function, "type:dart:#client", RelationKinds.Uses).Certainty);
        a.Relation(function, "type:dart:#heavywidget", RelationKinds.Uses);
        a.Relation(function, "type:dart:#config", RelationKinds.Uses);
        Assert.False(a.HasRelation(function, "type:dart:#future", RelationKinds.Uses));
        // Header chunk covers the directives.
        var header = a.Chunks![0];
        Assert.Equal((1, LineOf(Source, "export 'src/public_api.dart'")), (header.StartLine, header.EndLine));
        Assert.Equal("order_service.dart", header.HeadingPath);
    }

    [Fact]
    public async Task Part_of_links_the_part_to_its_library()
    {
        const string source = """
            part of '../order.dart';

            Order _$OrderFromJson(Map<String, dynamic> json) => Order();
            """;
        var a = await AnalyzeAsync(source, "lib/src/models/generated/order.g.dart");
        var library = a.Entity("library:dart:src/models/generated/order.g");
        Assert.Equal("../order.dart", library.Prop("partOf"));
        a.Relation(library.Key, "library:dart:src/models/order", RelationKinds.PartOf);
        a.Entity("function:dart:src/models/generated/order.g#_$orderfromjson");
        Assert.Equal("order.g.dart", a.Title);
    }

    [Theory]
    [InlineData("lib/main.dart", "main")]
    [InlineData("lib/src/a/b.dart", "src/a/b")]
    [InlineData(@"packages\shop\lib\src\Cart.dart", "src/cart")]
    [InlineData("tool/lib/build/lib/gen.dart", "gen")]
    [InlineData("test/widget_test.dart", "test/widget_test")]
    [InlineData("bin/server.dart", "bin/server")]
    [InlineData("./lib/x.dart", "x")]
    public void Library_ids_follow_the_last_lib_segment(string path, string expected) =>
        Assert.Equal(expected, DartLibraryIds.ForPath(path));

    [Theory]
    [InlineData("package:flutter/material.dart", "src/a", "material")]
    [InlineData("package:my_app/src/models/Order.dart", "x", "src/models/order")]
    [InlineData("dart:async", "src/a", "sdk/async")]
    [InlineData("../models/order.dart", "src/services/order_service", "src/models/order")]
    [InlineData("../../../outside.dart", "src/a", "outside")]
    [InlineData("util.dart", "main", "util")]
    [InlineData("../lib/src/x.dart", "test/x_test", "src/x")]
    [InlineData("https://example.com/x.dart", "a", null)]
    [InlineData("", "a", null)]
    public void Uris_resolve_in_library_id_space(string uri, string current, string? expected) =>
        Assert.Equal(expected, DartLibraryIds.ResolveUri(uri, current));
}
