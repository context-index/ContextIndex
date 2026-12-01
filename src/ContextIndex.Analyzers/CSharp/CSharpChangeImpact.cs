// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>
/// Decides which files of a C# corpus must be analyzed again after a change set, by comparing the declaration surface
/// (everything except member bodies, comments and whitespace) of the previous and current versions of the changed files.
/// </summary>
/// <remarks>
/// <para>
/// The facts extracted from a file depend on its own text and on the declarations of other files (symbol resolution of
/// calls, type usages, base types, attributes of base types and partial parts, constant values), never on the bodies of
/// other files. So:
/// </para>
/// <list type="bullet">
/// <item>Body-only, comment or whitespace edits affect only the edited files.</item>
/// <item>A changed, added or removed member affects the files that mention its name (any identifier token with that text);
/// a changed constructor also affects files with target-typed <c>new()</c>.</item>
/// <item>A changed type header (attributes, modifiers, constraints, primary-constructor parameters) affects files that
/// mention the type; an added or removed type additionally affects files that mention its members when other files
/// mention the type.</item>
/// <item>Everything that can change the meaning of code that does not name the changed declaration is answered with a
/// full analysis: changed base types or type kinds, header changes of types that other types derive from, operators,
/// conversions, indexers and delegates, members used by language patterns without being named (GetEnumerator, Deconstruct,
/// query operators, ...), global usings and extern aliases.</item>
/// </list>
/// The name-based approximation is conservative for everything the extractor reads from other files; it is
/// cross-checked against a full analysis in the unit tests.
/// </remarks>
internal static class CSharpChangeImpact
{
    internal enum DeclarationKind { Type, Member, Constructor, Special, FileLevel }

    /// <summary>One declaration of a file. <see cref="Path"/> is the containing namespace/type path (types: their own path).</summary>
    internal sealed record Declaration(DeclarationKind Kind, string Path, string Name, string Surface)
    {
        public string BaseList { get; init; } = "";
        public string TypeKeyword { get; init; } = "";
        public IReadOnlyList<string> ParameterNames { get; init; } = [];
        public string Key => $"{(int)Kind}|{Path}|{Name}|{Surface}";
    }

    /// <summary>Outcome of the comparison: either a reason for a full analysis or the names whose users must be re-analyzed.</summary>
    internal sealed class Impact
    {
        public string? FullAnalysisReason { get; init; }
        public HashSet<string> Names { get; } = new(StringComparer.Ordinal);
        public bool ConstructorsChanged { get; set; }
        public int ChangedDeclarations { get; set; }
    }

    /// <summary>
    /// Members that the language binds without naming them at the use site and whose signature determines inferred types
    /// (foreach, await, deconstruction, query expressions, ranges and indices).
    /// </summary>
    private static readonly HashSet<string> PatternMembers = new(StringComparer.Ordinal)
    {
        "GetEnumerator", "GetAsyncEnumerator", "Current", "GetAwaiter", "GetResult", "Deconstruct", "Select", "SelectMany", "Where",
        "OrderBy", "OrderByDescending", "ThenBy", "ThenByDescending", "GroupBy", "GroupJoin", "Join", "Cast", "Slice", "Length", "Count",
    };

    /// <summary>Compares the previous and current versions of the changed files.</summary>
    /// <param name="previous">Previous versions of changed, renamed and removed files.</param>
    /// <param name="current">Current versions of changed, renamed and added files.</param>
    /// <param name="isBaseTypeName">True when a simple type name is used in a base list anywhere in the corpus.</param>
    /// <param name="isMentionedElsewhere">True when a name occurs in a file that is not part of the change set.</param>
    public static Impact Compare(IReadOnlyList<SyntaxTree> previous, IReadOnlyList<SyntaxTree> current, Func<string, bool> isBaseTypeName,
        Func<string, bool> isMentionedElsewhere, CancellationToken cancellationToken)
    {
        var before = previous.SelectMany(t => Collect(t, cancellationToken)).ToList();
        var after = current.SelectMany(t => Collect(t, cancellationToken)).ToList();
        var balance = new Dictionary<string, (int Count, Declaration Declaration)>(StringComparer.Ordinal);
        foreach (var d in before) balance[d.Key] = (balance.GetValueOrDefault(d.Key).Count + 1, d);
        foreach (var d in after) balance[d.Key] = (balance.GetValueOrDefault(d.Key).Count - 1, d);
        var changed = balance.Values.Where(v => v.Count != 0).Select(v => v.Declaration).ToList();
        var impact = new Impact { ChangedDeclarations = changed.Count };
        if (changed.Count == 0) return impact;

        var full = changed.FirstOrDefault(d => d.Kind == DeclarationKind.FileLevel) is { } fileLevel
            ? $"'{fileLevel.Surface}' changed (applies to all files)"
            : changed.FirstOrDefault(d => d.Kind == DeclarationKind.Special) is { } special
                ? $"an operator, conversion or indexer of {special.Path} changed"
                : null;
        if (full is not null) return new Impact { FullAnalysisReason = full, ChangedDeclarations = changed.Count };

        // Types: compare all parts of a type that are part of the change set.
        var typesBefore = before.Where(d => d.Kind == DeclarationKind.Type).ToLookup(d => d.Path, StringComparer.Ordinal);
        var typesAfter = after.Where(d => d.Kind == DeclarationKind.Type).ToLookup(d => d.Path, StringComparer.Ordinal);
        var addedOrRemoved = new List<string>();
        foreach (var path in changed.Where(d => d.Kind == DeclarationKind.Type).Select(d => d.Path).Distinct(StringComparer.Ordinal))
        {
            var old = typesBefore[path].ToList();
            var now = typesAfter[path].ToList();
            var name = (old.Count > 0 ? old[0] : now[0]).Name;
            if (isBaseTypeName(name))
                return new Impact { FullAnalysisReason = $"type {path} changed and other types derive from '{name}'", ChangedDeclarations = changed.Count };
            impact.Names.Add(name);
            if (old.Count == 0 || now.Count == 0)
            {
                addedOrRemoved.Add(path);
                // Code that used the type through inferred types (var) only names its members.
                if (isMentionedElsewhere(name))
                {
                    foreach (var member in before.Concat(after).Where(d => d.Kind != DeclarationKind.Type && IsWithin(d.Path, path)))
                        impact.Names.Add(member.Name);
                }
                if ((old.Count > 0 ? old : now).Any(t => t.ParameterNames.Count > 0)) impact.ConstructorsChanged = true;
                continue;
            }
            static string Signature(IEnumerable<Declaration> parts) =>
                string.Join("\n", parts.Select(p => p.TypeKeyword + ":" + p.BaseList).Where(s => s.Length > 1).Order(StringComparer.Ordinal));
            if (!string.Equals(Signature(old), Signature(now), StringComparison.Ordinal)
                || !old.Select(t => t.TypeKeyword).Distinct().Order().SequenceEqual(now.Select(t => t.TypeKeyword).Distinct().Order()))
                return new Impact { FullAnalysisReason = $"the base types or the kind of {path} changed", ChangedDeclarations = changed.Count };
            var oldParameters = old.SelectMany(t => t.ParameterNames).ToList();
            var newParameters = now.SelectMany(t => t.ParameterNames).ToList();
            if (!oldParameters.SequenceEqual(newParameters, StringComparer.Ordinal))
            {
                impact.ConstructorsChanged = true;
                impact.Names.UnionWith(oldParameters);
                impact.Names.UnionWith(newParameters);
            }
        }

        foreach (var declaration in changed)
        {
            if (declaration.Kind == DeclarationKind.Type || addedOrRemoved.Any(p => IsWithin(declaration.Path, p))) continue;
            if (declaration.Kind == DeclarationKind.Constructor) impact.ConstructorsChanged = true;
            else if (PatternMembers.Contains(declaration.Name))
                return new Impact { FullAnalysisReason = $"member '{declaration.Name}' of {declaration.Path} changed (used by language patterns)", ChangedDeclarations = changed.Count };
            impact.Names.Add(declaration.Name);
        }

        foreach (var name in impact.Names.Where(n => n.Length > "Attribute".Length && n.EndsWith("Attribute", StringComparison.Ordinal)).ToList())
            impact.Names.Add(name[..^"Attribute".Length]);
        return impact;
    }

    private static bool IsWithin(string path, string typePath) =>
        path.Length >= typePath.Length && path.StartsWith(typePath, StringComparison.Ordinal)
        && (path.Length == typePath.Length || path[typePath.Length] == '.');

    /// <summary>Declarations (types, members, global usings) of a file, each with its body-free token text.</summary>
    internal static List<Declaration> Collect(SyntaxTree tree, CancellationToken cancellationToken)
    {
        var result = new List<Declaration>();
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        foreach (var directive in root.Usings.Where(u => !u.GlobalKeyword.IsKind(SyntaxKind.None)))
            result.Add(new Declaration(DeclarationKind.FileLevel, "", "global using", Tokens(directive)));
        foreach (var alias in root.Externs)
            result.Add(new Declaration(DeclarationKind.FileLevel, "", "extern alias", Tokens(alias)));
        VisitMembers(root.Members, "", result, cancellationToken);
        return result;
    }

    private static void VisitMembers(SyntaxList<MemberDeclarationSyntax> members, string container, List<Declaration> result, CancellationToken cancellationToken)
    {
        foreach (var member in members)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (member)
            {
                case BaseNamespaceDeclarationSyntax ns:
                    VisitMembers(ns.Members, Combine(container, Tokens(ns.Name).Replace(" ", "", StringComparison.Ordinal)), result, cancellationToken);
                    break;
                case BaseTypeDeclarationSyntax type:
                    VisitType(type, container, result, cancellationToken);
                    break;
                case DelegateDeclarationSyntax d:
                    // A delegate signature types the parameters of lambdas whose code never names the delegate.
                    result.Add(new Declaration(DeclarationKind.Special, container, d.Identifier.ValueText, Tokens(d)));
                    break;
            }
        }
    }

    private static void VisitType(BaseTypeDeclarationSyntax type, string container, List<Declaration> result, CancellationToken cancellationToken)
    {
        var name = type.Identifier.ValueText;
        var arity = type is TypeDeclarationSyntax { TypeParameterList: { } typeParameters } ? typeParameters.Parameters.Count : 0;
        var path = Combine(container, name + "`" + arity);
        var keyword = type switch
        {
            RecordDeclarationSyntax r => "record " + r.ClassOrStructKeyword.Text,
            TypeDeclarationSyntax t => t.Keyword.Text,
            EnumDeclarationSyntax => "enum",
            _ => type.Kind().ToString(),
        };
        result.Add(new Declaration(DeclarationKind.Type, path, name, Tokens(type, n => n is not MemberDeclarationSyntax))
        {
            BaseList = type.BaseList is null ? "" : Tokens(type.BaseList),
            TypeKeyword = keyword,
            ParameterNames = type is TypeDeclarationSyntax { ParameterList: { } parameters }
                ? parameters.Parameters.Select(p => p.Identifier.ValueText).ToList()
                : [],
        });
        if (type is EnumDeclarationSyntax enumeration)
        {
            foreach (var value in enumeration.Members)
                result.Add(new Declaration(DeclarationKind.Member, path, value.Identifier.ValueText, Tokens(value)));
            return;
        }
        if (type is not TypeDeclarationSyntax declaration) return;
        foreach (var member in declaration.Members)
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (member)
            {
                case BaseTypeDeclarationSyntax nested:
                    VisitType(nested, path, result, cancellationToken);
                    break;
                case DelegateDeclarationSyntax d:
                    result.Add(new Declaration(DeclarationKind.Special, path, d.Identifier.ValueText, Tokens(d)));
                    break;
                case MethodDeclarationSyntax method:
                    result.Add(new Declaration(DeclarationKind.Member, path, method.Identifier.ValueText, Tokens(method, NotBody)));
                    break;
                case ConstructorDeclarationSyntax constructor:
                    result.Add(new Declaration(DeclarationKind.Constructor, path, name, Tokens(constructor, NotBody)));
                    break;
                case OperatorDeclarationSyntax or ConversionOperatorDeclarationSyntax or IndexerDeclarationSyntax:
                    result.Add(new Declaration(DeclarationKind.Special, path, member.Kind().ToString(), Tokens(member, NotBody)));
                    break;
                case PropertyDeclarationSyntax property:
                    result.Add(new Declaration(DeclarationKind.Member, path, property.Identifier.ValueText, Tokens(property, NotBody)));
                    break;
                case EventDeclarationSyntax e:
                    result.Add(new Declaration(DeclarationKind.Member, path, e.Identifier.ValueText, Tokens(e, NotBody)));
                    break;
                case BaseFieldDeclarationSyntax field:
                    var text = Tokens(field);
                    foreach (var variable in field.Declaration.Variables)
                        result.Add(new Declaration(DeclarationKind.Member, path, variable.Identifier.ValueText, text));
                    break;
            }
        }
    }

    /// <summary>Bodies of members and accessors (blocks, expression bodies, constructor initializers) are not part of the surface.</summary>
    private static bool NotBody(SyntaxNode node) => node is not (BlockSyntax or ArrowExpressionClauseSyntax or ConstructorInitializerSyntax);

    private static string Combine(string container, string name) => container.Length == 0 ? name : container + "." + name;

    /// <summary>Token texts separated by single spaces: independent of comments, whitespace and line endings.</summary>
    private static string Tokens(SyntaxNode node, Func<SyntaxNode, bool>? descend = null) =>
        string.Join(' ', node.DescendantTokens(n => n == node || descend is null || descend(n)).Select(t => t.Text));
}
