// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Diagnostics;
using System.Text;
using ContextIndex.Analyzers.Dart;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Dart.DartTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Dart;

public sealed class DartAnalyzerRobustnessTests
{
    private const string Tricky = """"
        class Formatter {
          String describe(List<int> a) {
            final s = '${a.map((x) => '${x}').join(',')}';
            final raw = r'$notInterpolated ${alsoNot} {';
            final multi = """
              { unbalanced braces in a string } } {
              ${a.length} items
            """;
            final single = '''it's {{ fine }}''';
            return '$s $raw $multi $single "}" \'{\'';
          }

          /* a /* nested */ comment with } brace */
          int after() => 42;
        }

        int topLevelAfter() => 1;
        """";

    [Fact]
    public async Task Tricky_strings_and_nested_comments_do_not_break_structure()
    {
        var a = await AnalyzeAsync(Tricky, "lib/formatter.dart");
        Assert.Empty(a.Diagnostics);
        var describe = a.Entity("method:dart:formatter#formatter.describe");
        Assert.Equal((LineOf(Tricky, "String describe"), LineOf(Tricky, "  }")), (describe.StartLine, describe.EndLine));
        var after = a.Entity("method:dart:formatter#formatter.after");
        Assert.Equal(LineOf(Tricky, "int after()"), after.StartLine);
        var formatter = a.Entity("type:dart:formatter#formatter");
        Assert.Equal(LineOf(Tricky, "int after()") + 1, formatter.EndLine);
        Assert.Equal(LineOf(Tricky, "int topLevelAfter"), a.Entity("function:dart:formatter#toplevelafter").StartLine);
    }

    [Fact]
    public async Task Unbalanced_braces_yield_diagnostics_and_partial_results()
    {
        const string source = """
            class Broken {
              void a() {
                if (true) {
                  print('x');
              }

              void b() {}
            }

            class Next extends Broken {
              void c() {}
            }
            """;
        var a = await AnalyzeAsync(source, "lib/broken.dart");
        var warning = Assert.Single(a.Diagnostics);
        Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
        Assert.Equal("dart", warning.AnalyzerId);
        Assert.Equal(1, warning.Line);

        var broken = a.Entity("type:dart:broken#broken");
        Assert.Equal((1, 8), (broken.StartLine, broken.EndLine));
        Assert.Equal((2, 8), (a.Entity("method:dart:broken#broken.a").StartLine, a.Entity("method:dart:broken#broken.a").EndLine));
        var next = a.Entity("type:dart:broken#next");
        Assert.Equal((10, 12), (next.StartLine, next.EndLine));
        a.Entity("method:dart:broken#next.c");
        a.Relation(next.Key, broken.Key, RelationKinds.Inherits);
    }

    [Fact]
    public async Task Unterminated_body_stops_at_an_annotated_top_level_declaration()
    {
        const string source = """
            class A {
              void broken() {
                if (x) {
                  y();

            /// Doc of B.
            @immutable
            abstract class B {
              /** The value. */
              int get v;
            }
            """;
        var a = await AnalyzeAsync(source, "lib/rec.dart");
        Assert.Equal(2, a.Diagnostics.Count);
        Assert.Contains(a.Diagnostics, d => d.Line == 2 && d.Message.Contains("broken", StringComparison.Ordinal));
        Assert.Contains(a.Diagnostics, d => d.Line == 1 && d.Message.Contains("close A", StringComparison.Ordinal));
        Assert.Equal((1, 4), (a.Entity("type:dart:rec#a").StartLine, a.Entity("type:dart:rec#a").EndLine));
        Assert.Equal(4, a.Entity("method:dart:rec#a.broken").EndLine);
        var b = a.Entity("type:dart:rec#b");
        Assert.Equal((7, 11), (b.StartLine, b.EndLine));
        Assert.Equal("Doc of B.", b.Description);
        Assert.Equal("abstract", b.Prop("modifiers"));
        Assert.Equal("immutable", b.Prop("annotations"));
        Assert.Equal("The value.", a.Entity("method:dart:rec#b.v").Description);
        Assert.Contains(a.Chunks!, c => c.HeadingPath == "B" && c.StartLine == 6);
    }

    [Fact]
    public async Task Missing_closing_brace_at_end_of_file_is_reported()
    {
        const string source = """
            import 'a.dart';

            class Open {
              int x = 1;
              void m() {
                call(
            """;
        var a = await AnalyzeAsync(source, "lib/open.dart");
        Assert.NotEmpty(a.Diagnostics);
        Assert.All(a.Diagnostics, d => Assert.Equal("dart", d.AnalyzerId));
        a.Entity("type:dart:open#open");
        a.Entity("field:dart:open#open.x");
        a.Entity("method:dart:open#open.m");
        a.Relation("library:dart:open", "library:dart:a", RelationKinds.Imports);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \n\n  ")]
    [InlineData("}}}}{{{{")]
    [InlineData("class")]
    [InlineData("class {")]
    [InlineData("enum E { a b c }")]
    [InlineData("@")]
    [InlineData("@Foo(")]
    [InlineData("import")]
    [InlineData("import 'x.dart' if (")]
    [InlineData("typedef")]
    [InlineData("typedef = ;")]
    [InlineData("extension on {}")]
    [InlineData("extension type (int x) {}")]
    [InlineData("void f(")]
    [InlineData("var x = '${'${'${")]
    [InlineData("r'")]
    [InlineData("/* /* */")]
    [InlineData("class A { A.( }")]
    [InlineData("mixin M on { }")]
    [InlineData("class A<T extends> {}")]
    [InlineData("int operator")]
    [InlineData("get")]
    [InlineData("äöü \U0001F600 class X {}")]
    public async Task Malformed_input_never_throws(string source)
    {
        var a = await AnalyzeAsync(source, "lib/bad.dart");
        Assert.DoesNotContain(a.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
        a.Entity("library:dart:bad");
    }

    private const string Compact = """
        import 'package:flutter/material.dart' if (dart.library.io) 'io.dart' as m show Text;
        @RestApi(baseUrl: '/api')
        abstract class Api { @GET('/x/{id}') Future<X> get(@Path() String id); factory Api(Dio d) = _Api; }
        enum E with M implements I { a(1), b(2); const E(this.v); final int v; }
        extension type Id(int v) implements Object { Id.zero() : this(0); }
        mixin M on Object { void m() {} }
        typedef F<T> = void Function(T);
        class W extends StatelessWidget { const W({super.key}); @override Widget build(BuildContext c) => Text('${c.mounted ? 'a' : "b"}'); }
        Map<String, List<int>> top = {'a': [1]}, other = {};
        """;

    [Fact]
    public void Every_prefix_of_a_real_file_analyzes_without_errors()
    {
        var source = Tricky + "\n" + Compact;
        for (var length = 0; length <= source.Length; length++)
        {
            var text = source[..length];
            var a = DartAnalyzer.Analyze(Context("lib/prefix.dart"), new SourceFile("lib/prefix.dart", ".dart", text, SourceKind.Code));
            Assert.DoesNotContain(a.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
            Assert.NotNull(a.Chunks);
            foreach (var entity in a.Entities) Assert.True(entity.StartLine >= 1 && entity.EndLine >= entity.StartLine, entity.Key);
        }
        var full = DartAnalyzer.Analyze(Context("lib/prefix.dart"), new SourceFile("lib/prefix.dart", ".dart", source, SourceKind.Code));
        Assert.Empty(full.Diagnostics);
        full.Entity("type:dart:prefix#w");
        full.Entity("variable:dart:prefix#other");
    }

    [Fact]
    public async Task Large_files_are_analyzed_in_linear_time()
    {
        var sb = new StringBuilder();
        var i = 0;
        while (sb.Length < 2 * 1024 * 1024)
        {
            sb.Append($$"""
                /// Model number {{i}}.
                @JsonSerializable()
                class Model{{i}} extends Base with Mixin{{i % 7}} implements Contract {
                  Model{{i}}({required this.id, this.items = const []}) : super(id);
                  factory Model{{i}}.fromJson(Map<String, dynamic> json) => _$Model{{i}}FromJson(json);
                  final String id;
                  final List<Item> items;
                  String describe() => '${id.toUpperCase()} ${items.map((e) => '${e.name}').join(', ')}';
                  Widget build(BuildContext context) {
                    return Column(children: [for (final item in items) ItemTile(item: item), Model{{i}}View(model: this)]);
                  }
                }

                """);
            i++;
        }
        var source = sb.ToString();
        var stopwatch = Stopwatch.StartNew();
        var a = await AnalyzeAsync(source, "lib/big.dart");
        stopwatch.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine($"Analyzed {source.Length:N0} chars ({i} classes) in {stopwatch.ElapsedMilliseconds} ms.");
        Assert.Empty(a.Diagnostics);
        Assert.Equal(i, a.Entities.Count(e => e.Kind == EntityKinds.Class));
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), $"Analysis took {stopwatch.Elapsed}.");
        Assert.Equal(i, a.Relations.Count(r => r.Kind == RelationKinds.Implements));
    }

    [Fact]
    public void Pathological_inputs_stay_fast()
    {
        string Repeat(string s, int n) => new StringBuilder(s.Length * n).Insert(0, s, n).ToString();
        var inputs = new[]
        {
            "void f() {\n" + Repeat("@a(\n", 100_000),
            Repeat("typedef A<", 50_000),
            "class A { void f() {" + Repeat("(", 200_000),
            "void f() {\n" + Repeat("final\n", 100_000),
            "var s = " + Repeat("'${", 20_000),
            "List" + Repeat("<List", 100_000) + " x;",
            Repeat("{", 200_000) + Repeat("}", 100_000),
            Repeat("class A extends ", 30_000),
            Repeat("/* ", 100_000),
            Repeat("@x ", 100_000) + "class Z {}",
        };
        var stopwatch = Stopwatch.StartNew();
        foreach (var input in inputs)
        {
            var each = Stopwatch.StartNew();
            var a = DartAnalyzer.Analyze(Context("lib/p.dart"), new SourceFile("lib/p.dart", ".dart", input, SourceKind.Code));
            Assert.DoesNotContain(a.Diagnostics, d => d.Severity == DiagnosticSeverity.Error);
            Assert.True(a.Diagnostics.Count <= 202, $"{a.Diagnostics.Count} diagnostics");
            TestContext.Current.TestOutputHelper?.WriteLine($"  {input.Length:N0} chars starting '{input[..Math.Min(12, input.Length)].ReplaceLineEndings(" ")}': {each.ElapsedMilliseconds} ms");
        }
        stopwatch.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine($"Pathological inputs analyzed in {stopwatch.ElapsedMilliseconds} ms.");
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), $"Took {stopwatch.Elapsed}.");
    }

    [Fact]
    public async Task Large_types_are_chunked_per_member_with_heading_paths()
    {
        var sb = new StringBuilder("import 'x.dart';\n\nclass Big {\n");
        for (var m = 0; m < 6; m++)
        {
            sb.Append($"  /// Method {m}.\n  int method{m}() {{\n");
            for (var l = 0; l < 8; l++) sb.Append($"    final value{l} = compute({l}, 'some padding text to grow the method body');\n");
            sb.Append("    return 0;\n  }\n\n");
        }
        sb.Append("}\n");
        var source = sb.ToString();
        var a = await AnalyzeAsync(source, "lib/big.dart", chunkTarget: 400, chunkMax: 900);
        var chunks = a.Chunks!;
        for (var m = 0; m < 6; m++)
        {
            var docLine = LineOf(source, $"/// Method {m}.");
            var chunk = Assert.Single(chunks, c => c.StartLine <= docLine && docLine <= c.EndLine);
            Assert.True(chunk.HeadingPath is "Big" || chunk.HeadingPath == $"Big > method{m}", chunk.HeadingPath);
        }
        // The segment of method3 starts at the blank line after method2; the chunk trims it.
        Assert.Contains(chunks, c => c.HeadingPath == "Big > method3" && c.StartLine == LineOf(source, "/// Method 3."));
        Assert.Equal(LineOf(source, "}\n", 7), chunks[^1].EndLine);
        Assert.All(chunks, c => Assert.True(c.Text.Length <= 900));
        Assert.Contains(a.Sections, s => s.Title == "method5" && s.Level == 2);
    }
}
