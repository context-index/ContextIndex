// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Knowledge;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>
/// Naming conventions shared by the C# analyzers. Keys are built so that the syntax-only and the semantic paths agree
/// for ordinary code:
/// <list type="bullet">
/// <item>Types: <c>type:</c> + namespace + containing types + name, without generic parameters
/// (<c>type:myapp.orders.orderservice</c>, nested <c>type:myapp.outer.inner</c>).</item>
/// <item>Members: <c>{kind}:</c> + type name + <c>.</c> + member name + parameter list with short type names
/// (<c>method:myapp.orders.orderservice.getasync(int,cancellationtoken)</c>). Constructors use the XML documentation
/// ID convention <c>#ctor</c> / <c>#cctor</c> (<c>constructor:myapp.orders.orderservice.#ctor(iorderrepository)</c>),
/// indexers are named <c>this</c>, explicit interface implementations <c>IFoo.Bar</c>, and generic methods get a
/// <c>`N</c> arity suffix after the parameter list (<c>method:ns.t.map(t)`1</c>).</item>
/// </list>
/// </summary>
internal static partial class CSharpNames
{
    public const string ConstructorName = "#ctor";
    public const string StaticConstructorName = "#cctor";

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    // ---------------------------------------------------------------- symbols

    /// <summary>Fully qualified type name without generic parameters, nested types as <c>Outer.Inner</c>.</summary>
    public static string TypeFullName(INamedTypeSymbol type)
    {
        var parts = new List<string>();
        for (INamedTypeSymbol? t = type; t is not null; t = t.ContainingType)
            parts.Add(string.IsNullOrEmpty(t.Name) ? t.ToDisplayString() : t.Name);
        parts.Reverse();
        var ns = type.ContainingNamespace;
        var name = string.Join('.', parts);
        return ns is null || ns.IsGlobalNamespace ? name : ns.ToDisplayString() + "." + name;
    }

    public static string TypeKey(INamedTypeSymbol type) => EntityKey.Type(TypeFullName((INamedTypeSymbol)type.OriginalDefinition));

    /// <summary>Short display name used inside member keys: <c>int</c>, <c>List&lt;Order&gt;</c>, <c>int?</c>, <c>Order[]</c>.</summary>
    public static string ShortTypeName(ITypeSymbol type) => type switch
    {
        IArrayTypeSymbol a => ShortTypeName(a.ElementType) + "[" + new string(',', Math.Max(0, a.Rank - 1)) + "]",
        IPointerTypeSymbol p => ShortTypeName(p.PointedAtType) + "*",
        IFunctionPointerTypeSymbol => "delegate*",
        ITypeParameterSymbol tp => tp.Name,
        IDynamicTypeSymbol => "dynamic",
        INamedTypeSymbol { IsTupleType: true } t => "(" + string.Join(",", t.TupleElements.Select(e => ShortTypeName(e.Type))) + ")",
        INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T, TypeArguments.Length: 1 } n => ShortTypeName(n.TypeArguments[0]) + "?",
        INamedTypeSymbol n when Keyword(n.SpecialType) is { } keyword => keyword,
        INamedTypeSymbol { TypeArguments.Length: > 0 } n => n.Name + "<" + string.Join(",", n.TypeArguments.Select(ShortTypeName)) + ">",
        _ => string.IsNullOrEmpty(type.Name) ? type.ToDisplayString() : type.Name,
    };

    private static string? Keyword(SpecialType type) => type switch
    {
        SpecialType.System_Object => "object",
        SpecialType.System_Void => "void",
        SpecialType.System_Boolean => "bool",
        SpecialType.System_Char => "char",
        SpecialType.System_SByte => "sbyte",
        SpecialType.System_Byte => "byte",
        SpecialType.System_Int16 => "short",
        SpecialType.System_UInt16 => "ushort",
        SpecialType.System_Int32 => "int",
        SpecialType.System_UInt32 => "uint",
        SpecialType.System_Int64 => "long",
        SpecialType.System_UInt64 => "ulong",
        SpecialType.System_Decimal => "decimal",
        SpecialType.System_Single => "float",
        SpecialType.System_Double => "double",
        SpecialType.System_String => "string",
        SpecialType.System_IntPtr => "nint",
        SpecialType.System_UIntPtr => "nuint",
        _ => null,
    };

    /// <summary>Entity kind of a member symbol, or null when members of that kind are not indexed.</summary>
    public static string? MemberKind(ISymbol symbol) => symbol switch
    {
        IMethodSymbol { MethodKind: MethodKind.Constructor or MethodKind.StaticConstructor } => EntityKinds.Constructor,
        IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation or MethodKind.UserDefinedOperator or MethodKind.Conversion } => EntityKinds.Method,
        IPropertySymbol => EntityKinds.Property,
        IFieldSymbol { IsImplicitlyDeclared: false } => EntityKinds.Field,
        _ => null,
    };

    /// <summary>Qualified member name used for keys, e.g. <c>MyApp.OrderService.GetAsync(int,CancellationToken)</c>.</summary>
    public static string MemberQualifiedName(ISymbol symbol)
    {
        var owner = symbol.ContainingType is { } type ? TypeFullName((INamedTypeSymbol)type.OriginalDefinition) : "";
        var prefix = owner.Length == 0 ? "" : owner + ".";
        switch (symbol)
        {
            case IMethodSymbol method:
            {
                method = method.ReducedFrom ?? method;
                method = method.OriginalDefinition;
                var name = method.MethodKind switch
                {
                    MethodKind.Constructor => ConstructorName,
                    MethodKind.StaticConstructor => StaticConstructorName,
                    _ when method.ExplicitInterfaceImplementations.Length > 0 =>
                        method.ExplicitInterfaceImplementations[0].ContainingType.Name + "." + method.ExplicitInterfaceImplementations[0].Name,
                    _ => method.Name,
                };
                var arity = method.Arity > 0 ? "`" + method.Arity.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
                return prefix + name + "(" + string.Join(",", method.Parameters.Select(ParameterText)) + ")" + arity;
            }
            case IPropertySymbol property:
            {
                property = property.OriginalDefinition;
                if (property.IsIndexer)
                    return prefix + "this(" + string.Join(",", property.Parameters.Select(ParameterText)) + ")";
                var name = property.ExplicitInterfaceImplementations.Length > 0
                    ? property.ExplicitInterfaceImplementations[0].ContainingType.Name + "." + property.ExplicitInterfaceImplementations[0].Name
                    : property.Name;
                return prefix + name;
            }
            default:
                return prefix + symbol.Name;
        }
    }

    public static string? MemberKey(ISymbol symbol) =>
        MemberKind(symbol) is { } kind ? EntityKey.Member(kind, MemberQualifiedName(symbol)) : null;

    private static string ParameterText(IParameterSymbol p) => RefPrefix(p.RefKind) + ShortTypeName(p.Type);

    private static string RefPrefix(RefKind kind) => kind switch
    {
        RefKind.Ref => "ref ",
        RefKind.Out => "out ",
        RefKind.In => "in ",
        RefKind.RefReadOnlyParameter => "ref readonly ",
        _ => "",
    };

    /// <summary>True when the type is declared in the analyzed corpus (not metadata, not an error type).</summary>
    public static bool IsSourceType(ITypeSymbol? type) =>
        type is INamedTypeSymbol { TypeKind: not TypeKind.Error } named
        && !named.IsImplicitlyDeclared && !named.IsAnonymousType && !named.IsTupleType
        && named.OriginalDefinition.Locations.Any(l => l.IsInSource);

    public static bool IsSourceSymbol(ISymbol symbol) => symbol.Locations.Any(l => l.IsInSource) && !symbol.IsImplicitlyDeclared;

    // ---------------------------------------------------------------- syntax

    /// <summary>Namespace (possibly nested/file-scoped) that encloses a node, or "" for the global namespace.</summary>
    public static string NamespaceOf(SyntaxNode node)
    {
        var parts = node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Select(n => Flatten(n.Name).Replace(" ", "", StringComparison.Ordinal)).Reverse();
        return string.Join('.', parts);
    }

    /// <summary>Fully qualified type name from syntax (namespace + containing types + identifier).</summary>
    public static string TypeFullName(BaseTypeDeclarationSyntax type)
    {
        var names = new List<string> { type.Identifier.ValueText };
        names.AddRange(type.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.ValueText));
        names.Reverse();
        var ns = NamespaceOf(type);
        var name = string.Join('.', names);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    public static string TypeFullName(DelegateDeclarationSyntax type)
    {
        var names = new List<string> { type.Identifier.ValueText };
        names.AddRange(type.Ancestors().OfType<BaseTypeDeclarationSyntax>().Select(t => t.Identifier.ValueText));
        names.Reverse();
        var ns = NamespaceOf(type);
        var name = string.Join('.', names);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    /// <summary>Syntax counterpart of <see cref="ShortTypeName(ITypeSymbol)"/>. Nullable annotations are only kept for
    /// predefined value types because reference/value types cannot be told apart without a semantic model.</summary>
    public static string ShortTypeName(TypeSyntax type) => type switch
    {
        PredefinedTypeSyntax p => p.Keyword.ValueText,
        NullableTypeSyntax { ElementType: PredefinedTypeSyntax p } n when p.Keyword.IsKind(SyntaxKind.StringKeyword) || p.Keyword.IsKind(SyntaxKind.ObjectKeyword)
            => ShortTypeName(n.ElementType),
        NullableTypeSyntax { ElementType: PredefinedTypeSyntax } n => ShortTypeName(n.ElementType) + "?",
        NullableTypeSyntax n => ShortTypeName(n.ElementType),
        ArrayTypeSyntax a => ShortTypeName(a.ElementType) + string.Concat(a.RankSpecifiers.Select(r => "[" + new string(',', Math.Max(0, r.Rank - 1)) + "]")),
        PointerTypeSyntax p => ShortTypeName(p.ElementType) + "*",
        FunctionPointerTypeSyntax => "delegate*",
        TupleTypeSyntax t => "(" + string.Join(",", t.Elements.Select(e => ShortTypeName(e.Type))) + ")",
        GenericNameSyntax g => g.Identifier.ValueText + "<" + string.Join(",", g.TypeArgumentList.Arguments.Select(ShortTypeName)) + ">",
        IdentifierNameSyntax i => i.Identifier.ValueText,
        QualifiedNameSyntax q => ShortTypeName(q.Right),
        AliasQualifiedNameSyntax a => ShortTypeName(a.Name),
        RefTypeSyntax r => ShortTypeName(r.Type),
        ScopedTypeSyntax s => ShortTypeName(s.Type),
        _ => WhitespaceRegex().Replace(type.ToString(), ""),
    };

    /// <summary>Type name as written, without generic arguments (<c>Foo.Bar&lt;T&gt;</c> → <c>Foo.Bar</c>).</summary>
    public static string WrittenTypeName(TypeSyntax type) => type switch
    {
        GenericNameSyntax g => g.Identifier.ValueText,
        IdentifierNameSyntax i => i.Identifier.ValueText,
        QualifiedNameSyntax q => WrittenTypeName(q.Left) + "." + WrittenTypeName(q.Right),
        AliasQualifiedNameSyntax a => WrittenTypeName(a.Name),
        NullableTypeSyntax n => WrittenTypeName(n.ElementType),
        PredefinedTypeSyntax p => p.Keyword.ValueText,
        _ => WhitespaceRegex().Replace(type.ToString(), ""),
    };

    /// <summary>Simple (rightmost) identifier of a written type name.</summary>
    public static string SimpleTypeName(TypeSyntax type) => type switch
    {
        GenericNameSyntax g => g.Identifier.ValueText,
        IdentifierNameSyntax i => i.Identifier.ValueText,
        QualifiedNameSyntax q => SimpleTypeName(q.Right),
        AliasQualifiedNameSyntax a => SimpleTypeName(a.Name),
        NullableTypeSyntax n => SimpleTypeName(n.ElementType),
        _ => WrittenTypeName(type),
    };

    private static string ParameterText(ParameterSyntax p)
    {
        var mods = p.Modifiers.Where(m => m.IsKind(SyntaxKind.RefKeyword) || m.IsKind(SyntaxKind.OutKeyword)
            || m.IsKind(SyntaxKind.InKeyword) || m.IsKind(SyntaxKind.ReadOnlyKeyword)).Select(m => m.ValueText + " ");
        return string.Concat(mods) + (p.Type is null ? "" : ShortTypeName(p.Type));
    }

    public static string ParameterListKey(BaseParameterListSyntax? list) =>
        list is null ? "" : string.Join(",", list.Parameters.Select(ParameterText));

    /// <summary>Parameter list for display (sections, heading paths): <c>(int, CancellationToken)</c>.</summary>
    public static string ParameterListDisplay(BaseParameterListSyntax? list) =>
        list is null ? "()" : "(" + string.Join(", ", list.Parameters.Select(ParameterText)) + ")";

    /// <summary>Member name used in keys/displays from syntax, or null when the member is not indexed.</summary>
    public static string? MemberName(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax m => (m.ExplicitInterfaceSpecifier is { } e ? SimpleTypeName(e.Name) + "." : "") + m.Identifier.ValueText,
        ConstructorDeclarationSyntax c => c.Modifiers.Any(SyntaxKind.StaticKeyword) ? StaticConstructorName : ConstructorName,
        PropertyDeclarationSyntax p => (p.ExplicitInterfaceSpecifier is { } e ? SimpleTypeName(e.Name) + "." : "") + p.Identifier.ValueText,
        IndexerDeclarationSyntax => "this",
        _ => null,
    };

    /// <summary>Human readable member label for sections and heading paths.</summary>
    public static string MemberDisplay(MemberDeclarationSyntax member) => member switch
    {
        MethodDeclarationSyntax m => m.Identifier.ValueText + (m.TypeParameterList is { } tp ? Flatten(tp) : "") + ParameterListDisplay(m.ParameterList),
        ConstructorDeclarationSyntax c => c.Identifier.ValueText + ParameterListDisplay(c.ParameterList),
        DestructorDeclarationSyntax d => "~" + d.Identifier.ValueText + "()",
        PropertyDeclarationSyntax p => p.Identifier.ValueText,
        IndexerDeclarationSyntax i => "this[" + string.Join(", ", i.ParameterList.Parameters.Select(ParameterText)) + "]",
        EventDeclarationSyntax e => e.Identifier.ValueText,
        BaseFieldDeclarationSyntax f => string.Join(", ", f.Declaration.Variables.Select(v => v.Identifier.ValueText)),
        OperatorDeclarationSyntax o => "operator " + o.OperatorToken.ValueText + ParameterListDisplay(o.ParameterList),
        ConversionOperatorDeclarationSyntax c => c.ImplicitOrExplicitKeyword.ValueText + " operator " + Flatten(c.Type) + ParameterListDisplay(c.ParameterList),
        _ => Flatten(member).Split(' ').FirstOrDefault() ?? "",
    };

    /// <summary>Type label with type parameters, e.g. <c>Repository&lt;T&gt;</c>.</summary>
    public static string TypeDisplay(BaseTypeDeclarationSyntax type) =>
        type.Identifier.ValueText + (type is TypeDeclarationSyntax { TypeParameterList: { } tp } ? Flatten(tp) : "");

    public static string KindOf(BaseTypeDeclarationSyntax type) => type switch
    {
        RecordDeclarationSyntax => EntityKinds.Record,
        ClassDeclarationSyntax => EntityKinds.Class,
        InterfaceDeclarationSyntax => EntityKinds.Interface,
        StructDeclarationSyntax => EntityKinds.Struct,
        EnumDeclarationSyntax => EntityKinds.Enum,
        _ => EntityKinds.Class,
    };

    /// <summary>Declared accessibility from modifiers, applying C# defaults when none is written.</summary>
    public static string Accessibility(SyntaxTokenList modifiers, SyntaxNode declaration)
    {
        var hasPublic = modifiers.Any(SyntaxKind.PublicKeyword);
        var hasInternal = modifiers.Any(SyntaxKind.InternalKeyword);
        var hasProtected = modifiers.Any(SyntaxKind.ProtectedKeyword);
        var hasPrivate = modifiers.Any(SyntaxKind.PrivateKeyword);
        if (modifiers.Any(SyntaxKind.FileKeyword)) return "file";
        if (hasPublic) return "public";
        if (hasProtected && hasInternal) return "protected internal";
        if (hasPrivate && hasProtected) return "private protected";
        if (hasProtected) return "protected";
        if (hasInternal) return "internal";
        if (hasPrivate) return "private";
        if (declaration.Parent is InterfaceDeclarationSyntax || declaration.Parent is EnumDeclarationSyntax) return "public";
        if (declaration is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
            return declaration.Parent is BaseTypeDeclarationSyntax ? "private" : "internal";
        return "private";
    }

    /// <summary>Non-accessibility modifiers, e.g. "static async".</summary>
    public static string? OtherModifiers(SyntaxTokenList modifiers)
    {
        var list = modifiers.Where(m => !m.IsKind(SyntaxKind.PublicKeyword) && !m.IsKind(SyntaxKind.InternalKeyword)
            && !m.IsKind(SyntaxKind.ProtectedKeyword) && !m.IsKind(SyntaxKind.PrivateKeyword) && !m.IsKind(SyntaxKind.FileKeyword))
            .Select(m => m.ValueText).ToArray();
        return list.Length == 0 ? null : string.Join(' ', list);
    }

    /// <summary>Single-line text of a node with comments removed and whitespace collapsed.</summary>
    public static string Flatten(SyntaxNode node)
    {
        var cleaned = node.ReplaceTrivia(node.DescendantTrivia(descendIntoTrivia: false), (_, _) => SyntaxFactory.Space);
        return WhitespaceRegex().Replace(cleaned.ToString(), " ").Trim();
    }

    public static string CollapseWhitespace(string text) => WhitespaceRegex().Replace(text, " ").Trim();

    // ---------------------------------------------------------------- signatures

    public static string TypeSignature(BaseTypeDeclarationSyntax type)
    {
        var parts = new List<string>();
        AddModifiers(parts, type.Modifiers);
        switch (type)
        {
            case RecordDeclarationSyntax r:
                parts.Add(r.ClassOrStructKeyword.IsKind(SyntaxKind.None) ? r.Keyword.ValueText : r.Keyword.ValueText + " " + r.ClassOrStructKeyword.ValueText);
                break;
            case TypeDeclarationSyntax t:
                parts.Add(t.Keyword.ValueText);
                break;
            case EnumDeclarationSyntax e:
                parts.Add(e.EnumKeyword.ValueText);
                break;
        }
        var name = new StringBuilder(type.Identifier.ValueText);
        if (type is TypeDeclarationSyntax { TypeParameterList: { } tpl }) name.Append(Flatten(tpl));
        if (type is TypeDeclarationSyntax { ParameterList: { } pl }) name.Append(Flatten(pl));
        parts.Add(name.ToString());
        if (type.BaseList is { } baseList) parts.Add(Flatten(baseList));
        return string.Join(' ', parts);
    }

    public static string? MemberSignature(MemberDeclarationSyntax member, VariableDeclaratorSyntax? variable = null)
    {
        var parts = new List<string>();
        AddModifiers(parts, member.Modifiers);
        switch (member)
        {
            case MethodDeclarationSyntax m:
                parts.Add(Flatten(m.ReturnType));
                parts.Add((m.ExplicitInterfaceSpecifier is { } e ? Flatten(e) : "") + m.Identifier.ValueText
                    + (m.TypeParameterList is { } tp ? Flatten(tp) : "") + Flatten(m.ParameterList));
                break;
            case ConstructorDeclarationSyntax c:
                parts.Add(c.Identifier.ValueText + Flatten(c.ParameterList));
                break;
            case PropertyDeclarationSyntax p:
                parts.Add(Flatten(p.Type));
                parts.Add((p.ExplicitInterfaceSpecifier is { } pe ? Flatten(pe) : "") + p.Identifier.ValueText);
                parts.Add(AccessorSummary(p.AccessorList, p.ExpressionBody is not null));
                break;
            case IndexerDeclarationSyntax i:
                parts.Add(Flatten(i.Type));
                parts.Add("this" + Flatten(i.ParameterList));
                parts.Add(AccessorSummary(i.AccessorList, i.ExpressionBody is not null));
                break;
            case BaseFieldDeclarationSyntax f:
                parts.Add(Flatten(f.Declaration.Type));
                parts.Add(variable?.Identifier.ValueText ?? string.Join(", ", f.Declaration.Variables.Select(v => v.Identifier.ValueText)));
                break;
            case OperatorDeclarationSyntax o:
                parts.Add(Flatten(o.ReturnType));
                parts.Add("operator " + o.OperatorToken.ValueText + Flatten(o.ParameterList));
                break;
            case ConversionOperatorDeclarationSyntax co:
                parts.Add(co.ImplicitOrExplicitKeyword.ValueText + " operator " + Flatten(co.Type) + Flatten(co.ParameterList));
                break;
            default:
                return null;
        }
        return string.Join(' ', parts.Where(p => p.Length > 0));
    }

    private static string AccessorSummary(AccessorListSyntax? accessors, bool expressionBodied)
    {
        if (accessors is null) return expressionBodied ? "{ get; }" : "";
        var items = accessors.Accessors.Select(a =>
            (a.Modifiers.Count > 0 ? string.Join(' ', a.Modifiers.Select(m => m.ValueText)) + " " : "") + a.Keyword.ValueText + ";");
        return "{ " + string.Join(' ', items) + " }";
    }

    private static void AddModifiers(List<string> parts, SyntaxTokenList modifiers)
    {
        if (modifiers.Count > 0) parts.Add(string.Join(' ', modifiers.Select(m => m.ValueText)));
    }
}
