// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Dart;

namespace ContextIndex.UnitTests.Analyzers.Dart;

public sealed class DartParserTests
{
    [Fact]
    public void Parses_directives_with_all_combinators_and_configurations()
    {
        const string source = """
            library orders.service;

            import 'dart:convert' show jsonDecode, jsonEncode hide utf8;
            import 'heavy.dart' deferred as heavy;
            import 'src/stub.dart'
                if (dart.library.io) 'src/io_impl.dart'
                if (dart.library.html) 'src/web_impl.dart';
            export 'src/api.dart' show Api;
            part 'service.g.dart';
            """;
        var unit = DartParser.Parse(source);
        Assert.Empty(unit.Diagnostics);
        Assert.Equal("orders.service", unit.LibraryName);
        Assert.Equal(6, unit.Directives.Count);

        var convert = unit.Directives[1];
        Assert.Equal(DartDirectiveKind.Import, convert.Kind);
        Assert.Equal("dart:convert", convert.Uri);
        Assert.Equal(["jsonDecode", "jsonEncode"], convert.Show);
        Assert.Equal(["utf8"], convert.Hide);

        var heavy = unit.Directives[2];
        Assert.True(heavy.Deferred);
        Assert.Equal("heavy", heavy.Prefix);

        var conditional = unit.Directives[3];
        Assert.Equal(5, conditional.StartLine);
        Assert.Equal(7, conditional.EndLine);
        Assert.Equal(2, conditional.Configurations.Count);
        Assert.Equal("dart.library.io", conditional.Configurations[0].Condition);
        Assert.Equal("src/web_impl.dart", conditional.Configurations[1].Uri);

        Assert.Equal(DartDirectiveKind.Export, unit.Directives[4].Kind);
        Assert.Equal(DartDirectiveKind.Part, unit.Directives[5].Kind);
    }

    [Fact]
    public void Parses_class_members_with_exact_lines_and_signatures()
    {
        const string source = """
            /// A repository.
            @immutable
            abstract base class Repo<T extends Model> extends Base<T> with Logging implements Disposable {
              Repo(this.store, {int? limit}) : _limit = limit ?? 10, super(store);

              const Repo.empty() : store = const {}, _limit = 0;

              factory Repo.of(Store s) = MemoryRepo<T>;

              static late final int _count;
              final Map<String, T> store;
              final int _limit, other = 2;

              T? find(String id) {
                return store[id];
              }

              Future<List<T>> all<R>() async => [...store.values];

              int get size => store.length;
              set size(int value) {}
              bool operator ==(Object other) => identical(this, other);
              T operator [](String id) => store[id]!;
              void operator []=(String id, T value) => store[id] = value;
            }
            """;
        var unit = DartParser.Parse(source);
        Assert.Empty(unit.Diagnostics);
        var repo = Assert.IsType<DartTypeDeclaration>(Assert.Single(unit.Declarations));
        Assert.Equal("Repo", repo.Name);
        Assert.Equal(DartDeclarationKind.Class, repo.Kind);
        Assert.Equal(["abstract", "base"], repo.Modifiers);
        Assert.Equal(2, repo.StartLine);
        Assert.Equal(1, repo.LeadingLine);
        Assert.Equal(25, repo.EndLine);
        Assert.Equal("A repository.", repo.DocComment);
        Assert.Equal("Base", repo.ExtendsType!.Name);
        Assert.Equal("T", Assert.Single(repo.ExtendsType.TypeArguments).Name);
        Assert.Equal("Logging", Assert.Single(repo.With).Name);
        Assert.Equal("Disposable", Assert.Single(repo.Implements).Name);
        var typeParameter = Assert.Single(repo.TypeParameters);
        Assert.Equal("T", typeParameter.Name);
        Assert.Equal("Model", typeParameter.Bound!.Name);
        Assert.Equal("abstract base class Repo<T extends Model> extends Base<T> with Logging implements Disposable", repo.Signature);

        var names = repo.Members.Select(m => (m.Kind, m.Name, m.StartLine, m.EndLine)).ToList();
        Assert.Equal(
        [
            (DartDeclarationKind.Constructor, "Repo", 4, 4),
            (DartDeclarationKind.Constructor, "Repo.empty", 6, 6),
            (DartDeclarationKind.Constructor, "Repo.of", 8, 8),
            (DartDeclarationKind.Field, "_count", 10, 10),
            (DartDeclarationKind.Field, "store", 11, 11),
            (DartDeclarationKind.Field, "_limit", 12, 12),
            (DartDeclarationKind.Field, "other", 12, 12),
            (DartDeclarationKind.Method, "find", 14, 16),
            (DartDeclarationKind.Method, "all", 18, 18),
            (DartDeclarationKind.Getter, "size", 20, 20),
            (DartDeclarationKind.Setter, "size", 21, 21),
            (DartDeclarationKind.Operator, "operator ==", 22, 22),
            (DartDeclarationKind.Operator, "operator []", 23, 23),
            (DartDeclarationKind.Operator, "operator []=", 24, 24),
        ], names);

        var ctor = repo.Members[0];
        Assert.Equal("Repo(this.store, {int? limit}) : _limit = limit ?? 10, super(store)", ctor.Signature);
        Assert.True(repo.Members[1].HasModifier("const"));
        var factory = repo.Members[2];
        Assert.True(factory.HasModifier("factory"));
        Assert.Equal("MemoryRepo", factory.RedirectTarget!.Name);
        Assert.Equal(["static", "late", "final"], repo.Members[3].Modifiers);
        Assert.Equal("Map<String, T>", repo.Members[4].Type!.Text);
        Assert.Equal("final int other = 2", repo.Members[6].Signature);
        Assert.Equal("async", repo.Members[8].AsyncModifier);
        Assert.Equal("R", Assert.Single(repo.Members[8].TypeParameters).Name);
        Assert.Equal("Future<List<T>> all<R>() async", repo.Members[8].Signature);
    }

    [Fact]
    public void Parses_enhanced_enum_mixin_extensions_and_typedefs()
    {
        const string source = """
            enum Planet with Describable implements Comparable<Planet> {
              mercury(mass: 3.3e23),
              earth(mass: 5.9e24);

              const Planet({required this.mass});
              final double mass;
              @override
              int compareTo(Planet other) => mass.compareTo(other.mass);
            }

            base mixin Describable on Object {
              String describe() => '$this';
            }

            extension<T> on List<T> {
              T? get firstOrNull => isEmpty ? null : first;
            }

            extension type const Meters(double value) implements Comparable<Meters> {
              Meters operator +(Meters other) => Meters(value + other.value);
            }

            typedef Json = Map<String, Object?>;
            typedef Future<T> Loader<T>(String key);
            typedef Callback(int code);
            """;
        var unit = DartParser.Parse(source);
        Assert.Empty(unit.Diagnostics);
        var types = unit.Declarations.ToList();
        Assert.Equal(7, types.Count);

        var planet = Assert.IsType<DartTypeDeclaration>(types[0]);
        Assert.Equal(DartDeclarationKind.Enum, planet.Kind);
        Assert.Equal((1, 9), (planet.StartLine, planet.EndLine));
        Assert.Equal(["mercury", "earth"], planet.Members.Where(m => m.Kind == DartDeclarationKind.EnumValue).Select(m => m.Name));
        Assert.Contains(planet.Members, m => m.Kind == DartDeclarationKind.Constructor && m.Name == "Planet" && m.StartLine == 5);
        var compareTo = planet.Members.Single(m => m.Name == "compareTo");
        Assert.Equal((7, 8), (compareTo.StartLine, compareTo.EndLine));
        Assert.Equal("override", Assert.Single(compareTo.Annotations).Name);

        var mixin = Assert.IsType<DartTypeDeclaration>(types[1]);
        Assert.Equal(DartDeclarationKind.Mixin, mixin.Kind);
        Assert.Equal(["base"], mixin.Modifiers);
        Assert.Equal("Object", Assert.Single(mixin.On).Name);

        var extension = Assert.IsType<DartTypeDeclaration>(types[2]);
        Assert.True(extension.IsUnnamed);
        Assert.Equal("List<T>", Assert.Single(extension.On).Text);
        Assert.Equal(DartDeclarationKind.Getter, Assert.Single(extension.Members).Kind);

        var meters = Assert.IsType<DartTypeDeclaration>(types[3]);
        Assert.Equal(DartDeclarationKind.ExtensionType, meters.Kind);
        Assert.Equal("double value", meters.Representation);
        Assert.Equal("double", meters.RepresentationType!.Name);
        Assert.Equal("operator +", Assert.Single(meters.Members).Name);

        var json = Assert.IsType<DartMemberDeclaration>(types[4]);
        Assert.Equal((DartDeclarationKind.Typedef, "Json"), (json.Kind, json.Name));
        Assert.Equal("Map<String, Object?>", json.Type!.Text);
        Assert.Equal("Loader", types[5].Name);
        Assert.Equal("Callback", types[6].Name);
    }

    [Fact]
    public void Top_level_functions_getters_and_variables()
    {
        const string source = """
            const apiVersion = 'v1', apiName = 'orders';
            late final Map<String, int> counters = <String, int>{};
            void main(List<String> args) async {
              runApp(const MyApp());
            }
            String get appName => 'Shop';
            set appName(String value) {}
            Stream<int> ticks() async* {
              yield 1;
            }
            (int, String) pair() => (1, 'a');
            void Function(int)? callback;
            """;
        var unit = DartParser.Parse(source);
        Assert.Empty(unit.Diagnostics);
        var decls = unit.Declarations.Cast<DartMemberDeclaration>().Select(d => (d.Kind, d.Name, d.StartLine, d.EndLine)).ToList();
        Assert.Equal(
        [
            (DartDeclarationKind.Variable, "apiVersion", 1, 1),
            (DartDeclarationKind.Variable, "apiName", 1, 1),
            (DartDeclarationKind.Variable, "counters", 2, 2),
            (DartDeclarationKind.Function, "main", 3, 5),
            (DartDeclarationKind.Getter, "appName", 6, 6),
            (DartDeclarationKind.Setter, "appName", 7, 7),
            (DartDeclarationKind.Function, "ticks", 8, 10),
            (DartDeclarationKind.Function, "pair", 11, 11),
            (DartDeclarationKind.Variable, "callback", 12, 12),
        ], decls);
        var ticks = unit.Declarations.Cast<DartMemberDeclaration>().Single(d => d.Name == "ticks");
        Assert.Equal("async*", ticks.AsyncModifier);
        var counters = unit.Declarations.Cast<DartMemberDeclaration>().Single(d => d.Name == "counters");
        Assert.Equal("late final Map<String, int> counters = <String, int>{}", counters.Signature);
    }

    [Fact]
    public void Parses_annotation_arguments()
    {
        const string source = """
            @RestApi(baseUrl: 'https://api.example.com/' 'v1')
            abstract class Api {
              @GET('/orders/{id}')
              @Headers(<String, dynamic>{'Accept': 'json'})
              Future<String> get(@Path('id') String id);
            }
            """;
        var unit = DartParser.Parse(source);
        Assert.Empty(unit.Diagnostics);
        var api = Assert.IsType<DartTypeDeclaration>(Assert.Single(unit.Declarations));
        var restApi = Assert.Single(api.Annotations);
        Assert.Equal("https://api.example.com/v1", restApi.Argument("baseUrl")!.StringValue);
        var method = Assert.Single(api.Members);
        Assert.Equal(DartDeclarationKind.Method, method.Kind);
        Assert.Equal("get", method.Name);
        Assert.Equal(3, method.StartLine);
        Assert.Equal(["GET", "Headers"], method.Annotations.Select(a => a.Name));
        Assert.Equal("/orders/{id}", method.Annotations[0].Argument(null)!.StringValue);
        Assert.Null(method.Annotations[1].Argument(null)!.StringValue);
    }

    [Fact]
    public void Recovers_from_garbage_inside_class_bodies()
    {
        const string source = """
            class A {
              int x = ;
              ))) ]] 42 'str';
              void ok() {}
            }
            class B {}
            """;
        var unit = DartParser.Parse(source);
        Assert.NotEmpty(unit.Diagnostics);
        var a = Assert.IsType<DartTypeDeclaration>(unit.Declarations[0]);
        Assert.Contains(a.Members, m => m.Name == "ok" && m.StartLine == 4);
        Assert.Equal(5, a.EndLine);
        Assert.Equal("B", unit.Declarations[1].Name);
    }
}
