// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Analyzers.Dart;

public enum DartDirectiveKind { Library, Import, Export, Part, PartOf }

/// <summary>A conditional import/export alternative: <c>if (dart.library.io) 'io.dart'</c>.</summary>
public sealed record DartImportConfiguration(string Condition, string Uri, int Line);

/// <summary>A <c>library</c>, <c>import</c>, <c>export</c>, <c>part</c> or <c>part of</c> directive.</summary>
public sealed class DartDirective
{
    public required DartDirectiveKind Kind { get; init; }
    /// <summary>The URI string (imports, exports, parts, <c>part of 'uri'</c>).</summary>
    public string? Uri { get; set; }
    /// <summary>Dotted library name (<c>library a.b;</c>, <c>part of a.b;</c>).</summary>
    public string? Name { get; set; }
    public string? Prefix { get; set; }
    public bool Deferred { get; set; }
    public List<string> Show { get; } = [];
    public List<string> Hide { get; } = [];
    public List<DartImportConfiguration> Configurations { get; } = [];
    public int StartLine { get; set; }
    public int EndLine { get; set; }
}

/// <summary>A type reference such as <c>Map&lt;String, List&lt;Order&gt;&gt;?</c>, <c>p.Foo</c>, a record or a function type.</summary>
public sealed class DartTypeRef
{
    /// <summary>Simple type name without prefix and type arguments; "Function" for function types, "" for records.</summary>
    public string Name { get; set; } = "";
    /// <summary>Import prefix (<c>p</c> in <c>p.Foo</c>).</summary>
    public string? Prefix { get; set; }
    public List<DartTypeRef> TypeArguments { get; } = [];
    public bool IsNullable { get; set; }
    public bool IsRecord { get; set; }
    public bool IsFunctionType { get; set; }
    /// <summary>Source text normalized to one line.</summary>
    public string Text { get; set; } = "";
    public int Line { get; set; }
    public int FirstToken { get; set; }
    public int LastToken { get; set; }

    public override string ToString() => Text;
}

public sealed record DartTypeParameter(string Name, DartTypeRef? Bound);

/// <summary>One annotation argument; <see cref="StringValue"/> is set when the value is a (possibly adjacent) string literal.</summary>
public sealed record DartAnnotationArgument(string? Name, string? StringValue, string Text);

/// <summary>Metadata such as <c>@JsonSerializable()</c> or <c>@GET('/orders/{id}')</c>.</summary>
public sealed class DartAnnotation
{
    public required string Name { get; init; }
    public string? Prefix { get; init; }
    public int Line { get; init; }
    public int EndLine { get; set; }
    public bool HasArguments { get; set; }
    public List<DartAnnotationArgument> Arguments { get; } = [];

    /// <summary>Named argument value, or the first positional argument when <paramref name="name"/> is null.</summary>
    public DartAnnotationArgument? Argument(string? name) => name is null
        ? Arguments.FirstOrDefault(a => a.Name is null)
        : Arguments.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.Ordinal));
}

public enum DartDeclarationKind
{
    Class,
    Mixin,
    Enum,
    Extension,
    ExtensionType,
    Typedef,
    /// <summary>Top-level function.</summary>
    Function,
    Getter,
    Setter,
    /// <summary>Top-level variable or constant.</summary>
    Variable,
    Constructor,
    Method,
    Operator,
    Field,
    EnumValue,
}

/// <summary>Common shape of all declarations. Line numbers are 1-based and inclusive.</summary>
public abstract class DartDeclaration
{
    public DartDeclarationKind Kind { get; set; }
    public string Name { get; set; } = "";
    /// <summary>First line of the declaration including annotations (doc comments excluded).</summary>
    public int StartLine { get; set; }
    public int EndLine { get; set; }
    /// <summary>First line including the doc comment (equals <see cref="StartLine"/> without a doc comment).</summary>
    public int LeadingLine { get; set; }
    public string? DocComment { get; set; }
    public List<DartAnnotation> Annotations { get; } = [];
    public List<string> Modifiers { get; } = [];
    public List<DartTypeParameter> TypeParameters { get; } = [];
    /// <summary>Declaration header normalized to one line, without body.</summary>
    public string Signature { get; set; } = "";
    /// <summary>Index of the first token after annotations.</summary>
    public int FirstToken { get; set; }
    /// <summary>Index of the last token (inclusive).</summary>
    public int LastToken { get; set; }

    public bool HasModifier(string modifier) => Modifiers.Contains(modifier, StringComparer.Ordinal);

    public DartAnnotation? FindAnnotation(params string[] names) =>
        Annotations.FirstOrDefault(a => names.Contains(a.Name, StringComparer.Ordinal));
}

/// <summary>Class, mixin, enum, extension or extension type.</summary>
public sealed class DartTypeDeclaration : DartDeclaration
{
    public DartTypeRef? ExtendsType { get; set; }
    public List<DartTypeRef> With { get; } = [];
    public List<DartTypeRef> Implements { get; } = [];
    /// <summary>Mixin <c>on</c> constraints or the extended type of an extension.</summary>
    public List<DartTypeRef> On { get; } = [];
    /// <summary>Extension type representation, e.g. <c>int id</c>.</summary>
    public string? Representation { get; set; }
    public DartTypeRef? RepresentationType { get; set; }
    /// <summary>True for <c>class A = B with C;</c>.</summary>
    public bool IsMixinApplication { get; set; }
    /// <summary>True for <c>extension on T</c> without a name.</summary>
    public bool IsUnnamed { get; set; }
    public List<DartMemberDeclaration> Members { get; } = [];
}

/// <summary>Function, getter, setter, variable, constructor, method, operator, field, enum value or typedef.</summary>
public sealed class DartMemberDeclaration : DartDeclaration
{
    /// <summary>Return type, field/variable type or (for typedefs) the aliased type.</summary>
    public DartTypeRef? Type { get; set; }
    public string? ParametersText { get; set; }
    /// <summary>Redirecting factory target (<c>= _Order</c>).</summary>
    public DartTypeRef? RedirectTarget { get; set; }
    public string? OperatorSymbol { get; set; }
    /// <summary>True when the member has a block or expression body.</summary>
    public bool HasBody { get; set; }
    /// <summary>async, async* or sync*.</summary>
    public string? AsyncModifier { get; set; }
    /// <summary>Token ranges (inclusive) scanned for type usages: header and body, excluding annotations.</summary>
    public List<(int Start, int End)> UsageRanges { get; } = [];
}

/// <summary>Parsed structure of one Dart file.</summary>
public sealed class DartCompilationUnit
{
    public required IReadOnlyList<DartToken> Tokens { get; init; }
    public required IReadOnlyList<DartComment> Comments { get; init; }
    public required int LineCount { get; init; }
    public string? LibraryName { get; set; }
    public string? LibraryDocComment { get; set; }
    public List<DartDirective> Directives { get; } = [];
    /// <summary>Top-level declarations in source order (<see cref="DartTypeDeclaration"/> and <see cref="DartMemberDeclaration"/>).</summary>
    public List<DartDeclaration> Declarations { get; } = [];
    public List<DartSyntaxDiagnostic> Diagnostics { get; } = [];
}
