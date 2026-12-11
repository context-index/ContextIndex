// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Dart;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Dart.DartTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Dart;

public sealed class DartAnalyzerFlutterTests
{
    private const string Path = "lib/src/screens/order_page.dart";
    private const string Lib = "src/screens/order_page";

    private const string Source = """
        import 'package:flutter/material.dart';
        import '../widgets/order_tile.dart';
        import '../models/order.dart';

        /// Shows a single order.
        class OrderPage extends StatefulWidget {
          const OrderPage({super.key, required this.orderId});

          final String orderId;

          @override
          State<OrderPage> createState() => _OrderPageState();
        }

        class _OrderPageState extends State<OrderPage> {
          late Future<Order> _order;

          @override
          void initState() {
            super.initState();
            _order = OrderRepository.instance.load(widget.orderId);
          }

          @override
          Widget build(BuildContext context) {
            return Scaffold(
              appBar: AppBar(title: Text('Order ${widget.orderId}')),
              body: FutureBuilder<Order>(
                future: _order,
                builder: (context, snapshot) => snapshot.hasData
                    ? OrderTile(order: snapshot.data!)
                    : const OrderPlaceholder(),
              ),
            );
          }
        }

        class OrderPlaceholder extends StatelessWidget {
          const OrderPlaceholder({super.key});

          @override
          Widget build(BuildContext context) => const Center(child: CircularProgressIndicator());
        }
        """;

    [Fact]
    public void Analyzer_metadata_and_file_matching()
    {
        var analyzer = new DartAnalyzer();
        Assert.Equal("dart", analyzer.Id);
        Assert.Equal("Dart / Flutter", analyzer.DisplayName);
        Assert.Equal("1.0.0", analyzer.Version);
        Assert.Equal(100, analyzer.Priority);
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("lib/main.dart", ".dart", 10, SourceKind.Code)));
        Assert.True(analyzer.CanAnalyze(new SourceFileDescriptor("lib/MAIN.DART", ".DART", 10, SourceKind.Mixed)));
        Assert.False(analyzer.CanAnalyze(new SourceFileDescriptor("lib/main.cs", ".cs", 10, SourceKind.Code)));
    }

    [Fact]
    public async Task Detects_widgets_state_classes_and_their_links()
    {
        var a = await AnalyzeAsync(Source, Path);
        Assert.Empty(a.Diagnostics);
        Assert.Equal("OrderPage", a.Title);

        var library = a.Entity("library:dart:" + Lib);
        Assert.Equal(EntityKinds.Library, library.Kind);
        Assert.Equal("order_page.dart", library.Name);

        var page = a.Entity($"type:dart:{Lib}#orderpage");
        Assert.Equal(EntityKinds.Widget, page.Kind);
        Assert.Equal("OrderPage", page.Name);
        Assert.Equal(LineOf(Source, "class OrderPage"), page.StartLine);
        Assert.Equal(LineOf(Source, "}", 2), page.EndLine);
        Assert.Equal("library:dart:" + Lib, page.ContainerKey);
        Assert.Equal("StatefulWidget", page.Prop("widgetBase"));
        Assert.Equal("Shows a single order.", page.Description);
        Assert.Equal("class OrderPage extends StatefulWidget", page.Signature);
        a.Relation(page.Key, "type:dart:#statefulwidget", RelationKinds.Inherits);

        var state = a.Entity($"type:dart:{Lib}#_orderpagestate");
        Assert.Equal(EntityKinds.Class, state.Kind);
        Assert.Equal("state", state.Prop("flutter"));
        Assert.Equal("private", state.Prop("visibility"));
        var stateOf = a.Relation(state.Key, page.Key, RelationKinds.StateOf);
        Assert.Equal(Certainty.Verified, stateOf.Certainty);
        Assert.Equal(LineOf(Source, "class _OrderPageState"), stateOf.Line);
        a.Relation(state.Key, "type:dart:#state", RelationKinds.Inherits);

        var placeholder = a.Entity($"type:dart:{Lib}#orderplaceholder");
        Assert.Equal(EntityKinds.Widget, placeholder.Kind);
        Assert.Equal("StatelessWidget", placeholder.Prop("widgetBase"));
    }

    [Fact]
    public void Members_have_exact_keys_lines_and_containers()
    {
        var a = DartAnalyzer.Analyze(Context(Path), new SourceFile(Path, ".dart", Source, SourceKind.Code));

        var ctor = a.Entity($"constructor:dart:{Lib}#orderpage.orderpage");
        Assert.Equal(EntityKinds.Constructor, ctor.Kind);
        Assert.Equal("OrderPage", ctor.Name);
        Assert.Equal("true", ctor.Prop("const"));
        Assert.Equal("const OrderPage({super.key, required this.orderId})", ctor.Signature);
        Assert.Equal($"type:dart:{Lib}#orderpage", ctor.ContainerKey);

        var field = a.Entity($"field:dart:{Lib}#orderpage.orderid");
        Assert.Equal(EntityKinds.Field, field.Kind);
        Assert.Equal("String", field.Prop("type"));
        Assert.Equal("final String orderId", field.Signature);

        var createState = a.Entity($"method:dart:{Lib}#orderpage.createstate");
        Assert.Equal(LineOf(Source, "@override"), createState.StartLine);
        Assert.Equal(LineOf(Source, "createState()"), createState.EndLine);
        Assert.Equal("override", createState.Prop("annotations"));
        Assert.Equal("State<OrderPage> createState()", createState.Signature);

        var build = a.Entity($"method:dart:{Lib}#_orderpagestate.build");
        Assert.Equal(LineOf(Source, "@override", 3), build.StartLine);
        Assert.Equal(LineOf(Source, "    );") + 1, build.EndLine);
        Assert.Equal("Widget", build.Prop("returnType"));

        var lateField = a.Entity($"field:dart:{Lib}#_orderpagestate._order");
        Assert.Equal("true", lateField.Prop("late"));
        Assert.Equal("private", lateField.Prop("visibility"));
    }

    [Fact]
    public async Task Custom_widget_usage_in_build_creates_uses_relations()
    {
        var a = await AnalyzeAsync(Source, Path);
        var build = $"method:dart:{Lib}#_orderpagestate.build";

        // Same-file widget: exact key with the file's fact certainty.
        var local = a.Relation(build, $"type:dart:{Lib}#orderplaceholder", RelationKinds.Uses);
        Assert.Equal(Certainty.Verified, local.Certainty);
        Assert.Equal(LineOf(Source, ": const OrderPlaceholder()"), local.Line);

        // Widget from another file: name-based target, inferred.
        var tile = a.Relation(build, "type:dart:#ordertile", RelationKinds.Uses);
        Assert.Equal(Certainty.Inferred, tile.Certainty);
        Assert.Equal(LineOf(Source, "? OrderTile("), tile.Line);
        Assert.Equal(Certainty.Inferred, a.Relation(build, "type:dart:#order", RelationKinds.Uses).Certainty);

        // Framework classes are excluded.
        foreach (var excluded in new[] { "scaffold", "appbar", "text", "futurebuilder", "buildcontext", "widget", "center" })
            Assert.False(a.HasRelation(build, "type:dart:#" + excluded, RelationKinds.Uses), excluded);

        a.Relation($"method:dart:{Lib}#orderpage.createstate", $"type:dart:{Lib}#_orderpagestate", RelationKinds.Uses);
        Assert.Equal(Certainty.Inferred,
            a.Relation($"method:dart:{Lib}#_orderpagestate.initstate", "type:dart:#orderrepository", RelationKinds.Uses).Certainty);
        a.Relation($"field:dart:{Lib}#_orderpagestate._order", "type:dart:#order", RelationKinds.Uses);
        // A member does not "use" its own container.
        Assert.False(a.HasRelation($"method:dart:{Lib}#orderpage.createstate", $"type:dart:{Lib}#orderpage", RelationKinds.Uses));
        // Usage relations are deduplicated per (from, to).
        Assert.Single(a.Relations, r => r.FromKey == build && r.ToKey == "type:dart:#order");
    }

    [Fact]
    public async Task Imports_resolve_package_and_relative_uris()
    {
        var a = await AnalyzeAsync(Source, Path);
        var lib = "library:dart:" + Lib;
        var material = a.Relation(lib, "library:dart:material", RelationKinds.Imports);
        Assert.Equal("import", material.Prop("directive"));
        Assert.Equal("package:flutter/material.dart", material.Prop("uri"));
        Assert.Equal(1, material.Line);
        a.Relation(lib, "library:dart:src/widgets/order_tile", RelationKinds.Imports);
        a.Relation(lib, "library:dart:src/models/order", RelationKinds.Imports);
    }

    [Fact]
    public async Task Sections_and_chunks_follow_declarations()
    {
        var a = await AnalyzeAsync(Source, Path);
        Assert.Contains(a.Sections, s => s.Title == "OrderPage" && s.Level == 1 && s.StartLine == LineOf(Source, "class OrderPage"));
        Assert.Contains(a.Sections, s => s.Title == "build" && s.Level == 2 && s.StartLine == LineOf(Source, "@override", 3));
        Assert.DoesNotContain(a.Sections, s => s.Title == "orderId");

        var chunks = a.Chunks!;
        Assert.NotEmpty(chunks);
        Assert.Equal(1, chunks[0].StartLine);
        Assert.Equal("order_page.dart", chunks[0].HeadingPath);
        Assert.Contains(chunks, c => c.HeadingPath == "OrderPage" && c.StartLine == LineOf(Source, "/// Shows a single order."));
        Assert.Contains(chunks, c => c.HeadingPath!.StartsWith("_OrderPageState", StringComparison.Ordinal));
        // Chunks never overlap and stay in order.
        for (var i = 1; i < chunks.Count; i++) Assert.True(chunks[i].StartLine > chunks[i - 1].EndLine);
        // Every non-blank line is covered by a chunk.
        var lines = Source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var line = 1; line <= lines.Length; line++)
        {
            if (string.IsNullOrWhiteSpace(lines[line - 1])) continue;
            Assert.Contains(chunks, c => c.StartLine <= line && line <= c.EndLine);
        }
    }

    [Fact]
    public async Task Never_emits_document_entity_or_contains_relations()
    {
        var a = await AnalyzeAsync(Source, Path);
        Assert.DoesNotContain(a.Entities, e => e.Kind == EntityKinds.Document || e.Key.StartsWith("document:", StringComparison.Ordinal));
        Assert.DoesNotContain(a.Relations, r => r.Kind == RelationKinds.Contains);
    }
}
