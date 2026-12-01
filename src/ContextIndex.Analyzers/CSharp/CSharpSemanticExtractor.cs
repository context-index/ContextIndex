// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Common;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using Microsoft.CodeAnalysis;
using DiagnosticSeverity = ContextIndex.Core.Knowledge.DiagnosticSeverity;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>
/// Extracts entities and relations from one C# syntax tree. With a semantic model it resolves symbols; without one
/// (very large corpora) it emits syntax-only types, members and inheritance by written name.
/// </summary>
internal sealed partial class CSharpSemanticExtractor
{
    private readonly SyntaxTree tree;
    private readonly SemanticModel? model;
    private readonly CorpusFacts facts;
    private readonly DocumentAnalysis analysis;
    private readonly CancellationToken cancellationToken;
    private readonly LineIndex index;
    private readonly Certainty fact;
    private readonly Certainty guess;
    private readonly string documentKey;
    private readonly HashSet<string> entityKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<(string From, string To, string Kind), int> relationIndex = [];
    private readonly Dictionary<SyntaxNode, string> ownerKeys = [];

    public CSharpSemanticExtractor(CorpusContext context, SourceFile file, SyntaxTree tree, SemanticModel? model, CorpusFacts facts,
        DocumentAnalysis analysis, CancellationToken cancellationToken)
    {
        this.tree = tree;
        this.model = model;
        this.facts = facts;
        this.analysis = analysis;
        this.cancellationToken = cancellationToken;
        index = new LineIndex(file.Content ?? "");
        fact = context.FactCertainty;
        guess = CertaintyExtensions.Weakest(context.FactCertainty, Certainty.Inferred);
        documentKey = SafeDocumentKey(context, file.RelativePath);
    }

    private static string SafeDocumentKey(CorpusContext context, string relativePath)
    {
        try
        {
            return context.DocumentKeyFor(relativePath);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return EntityKey.Document(context.SourceName, relativePath);
        }
    }

    public void Run()
    {
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        foreach (var type in root.DescendantNodes(DescendIntoDeclarations).OfType<BaseTypeDeclarationSyntax>())
        {
            cancellationToken.ThrowIfCancellationRequested();
            Guard(type, "type " + type.Identifier.ValueText, () => VisitType(type));
        }
        if (model is null) return;

        foreach (var node in root.DescendantNodes())
        {
            cancellationToken.ThrowIfCancellationRequested();
            switch (node)
            {
                case InvocationExpressionSyntax invocation:
                    Guard(node, "invocation", () => VisitInvocation(invocation));
                    break;
                case BaseObjectCreationExpressionSyntax creation:
                    Guard(node, "object creation", () => VisitObjectCreation(creation));
                    break;
                case AssignmentExpressionSyntax assignment:
                    Guard(node, "assignment", () => VisitAssignment(assignment));
                    break;
            }
        }
    }

    private static bool DescendIntoDeclarations(SyntaxNode node) =>
        node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax;

    // ------------------------------------------------------------------ helpers

    private void Guard(SyntaxNode? node, string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                $"C# analysis of {what} failed: {ex.Message}", node is null ? null : StartLine(node), CSharpCorpusAnalyzer.AnalyzerId));
        }
    }

    private int StartLine(SyntaxNode node) => index.LineOf(node.SpanStart);

    private int EndLine(SyntaxNode node) => index.LineOf(Math.Max(node.SpanStart, node.Span.End - 1));

    private void AddEntity(ExtractedEntity entity)
    {
        if (entityKeys.Add(entity.Key)) analysis.Entities.Add(entity);
    }

    private void AddRelation(string from, string to, string kind, Certainty certainty, int line, IReadOnlyDictionary<string, string>? properties = null)
    {
        if (string.Equals(from, to, StringComparison.Ordinal)) return;
        var key = (from, to, kind);
        if (relationIndex.TryGetValue(key, out var existing))
        {
            // Deterministic regardless of traversal order: strongest certainty, then earliest line.
            var current = analysis.Relations[existing];
            if (certainty < current.Certainty || (certainty == current.Certainty && line < current.Line))
                analysis.Relations[existing] = current with { Certainty = certainty, Line = line, Properties = properties ?? current.Properties };
            return;
        }
        relationIndex[key] = analysis.Relations.Count;
        analysis.Relations.Add(new ExtractedRelation
        {
            FromKey = from, ToKey = to, Kind = kind, Certainty = certainty, Line = line, Properties = properties,
        });
    }

    private ISymbol? Declared(SyntaxNode node)
    {
        if (model is null) return null;
        try
        {
            return model.GetDeclaredSymbol(node, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    private ITypeSymbol? TypeOf(ExpressionSyntax? expression)
    {
        if (model is null || expression is null) return null;
        var info = model.GetTypeInfo(expression, cancellationToken);
        return info.Type ?? info.ConvertedType;
    }

    private string? ConstantString(ExpressionSyntax? expression)
    {
        if (expression is null) return null;
        if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)) return literal.Token.ValueText;
        if (model is null) return null;
        var value = model.GetConstantValue(expression, cancellationToken);
        return value.HasValue ? value.Value as string : null;
    }

    private static string? InvokedName(InvocationExpressionSyntax invocation) => invocation.Expression switch
    {
        MemberAccessExpressionSyntax m => m.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax b => b.Name.Identifier.ValueText,
        SimpleNameSyntax s => s.Identifier.ValueText,
        _ => null,
    };

    private static ExpressionSyntax? Receiver(InvocationExpressionSyntax invocation) =>
        invocation.Expression is MemberAccessExpressionSyntax m ? m.Expression : null;

    /// <summary>Key of the member that contains a node: method/ctor/property/non-private field, the type, or the document.</summary>
    private string OwnerKey(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            switch (ancestor)
            {
                case BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax:
                    return CachedOwner(ancestor, () => (MemberKeyFor((MemberDeclarationSyntax)ancestor) ?? ContainingTypeKey(ancestor)));
                case VariableDeclaratorSyntax { Parent.Parent: FieldDeclarationSyntax field } variable:
                    return CachedOwner(variable, () =>
                        CSharpNames.Accessibility(field.Modifiers, field) != "private" && Declared(variable) is IFieldSymbol symbol
                            ? CSharpNames.MemberKey(symbol) ?? ContainingTypeKey(field)
                            : ContainingTypeKey(field));
                case BaseTypeDeclarationSyntax type:
                    return TypeKeyFor(type);
                case GlobalStatementSyntax:
                    return documentKey;
            }
        }
        return documentKey;
    }

    private string CachedOwner(SyntaxNode node, Func<string> compute)
    {
        if (!ownerKeys.TryGetValue(node, out var key))
        {
            key = compute();
            ownerKeys[node] = key;
        }
        return key;
    }

    private string ContainingTypeKey(SyntaxNode node) =>
        node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault() is { } type ? TypeKeyFor(type) : documentKey;

    private string TypeKeyFor(BaseTypeDeclarationSyntax type) =>
        Declared(type) is INamedTypeSymbol symbol ? CSharpNames.TypeKey(symbol) : EntityKey.Type(CSharpNames.TypeFullName(type));

    /// <summary>Member key from the semantic symbol, or from syntax when no model is available.</summary>
    private string? MemberKeyFor(MemberDeclarationSyntax member)
    {
        if (model is not null)
            return Declared(member) is { } symbol ? CSharpNames.MemberKey(symbol) : null;
        return SyntaxMemberKey(member);
    }

    private static string? SyntaxMemberKey(MemberDeclarationSyntax member)
    {
        if (member.Parent is not BaseTypeDeclarationSyntax type) return null;
        var owner = CSharpNames.TypeFullName(type);
        var name = CSharpNames.MemberName(member);
        if (name is null) return null;
        return member switch
        {
            MethodDeclarationSyntax m => EntityKey.Member(EntityKinds.Method, owner + "." + name + "(" + CSharpNames.ParameterListKey(m.ParameterList) + ")"
                + (m.TypeParameterList is { } tp ? "`" + tp.Parameters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) : "")),
            ConstructorDeclarationSyntax c => EntityKey.Member(EntityKinds.Constructor, owner + "." + name + "(" + CSharpNames.ParameterListKey(c.ParameterList) + ")"),
            IndexerDeclarationSyntax i => EntityKey.Member(EntityKinds.Property, owner + ".this(" + CSharpNames.ParameterListKey(i.ParameterList) + ")"),
            PropertyDeclarationSyntax => EntityKey.Member(EntityKinds.Property, owner + "." + name),
            _ => null,
        };
    }

    /// <summary>Text of the XML doc comment &lt;summary&gt;, whitespace-collapsed.</summary>
    private static string? DocSummary(SyntaxNode node)
    {
        var doc = node.GetLeadingTrivia()
            .Select(t => t.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>()
            .FirstOrDefault();
        if (doc is null) return null;
        var summary = doc.Content.OfType<XmlElementSyntax>()
            .FirstOrDefault(e => string.Equals(e.StartTag.Name.LocalName.ValueText, "summary", StringComparison.OrdinalIgnoreCase));
        if (summary is null) return null;
        var parts = summary.Content.Select(c => c switch
        {
            XmlTextSyntax text => string.Concat(text.TextTokens.Where(t => !t.IsKind(SyntaxKind.XmlTextLiteralNewLineToken)).Select(t => t.ValueText)) + " ",
            XmlEmptyElementSyntax empty => (empty.Attributes.OfType<XmlCrefAttributeSyntax>().FirstOrDefault()?.Cref.ToString()
                ?? empty.Attributes.OfType<XmlNameAttributeSyntax>().FirstOrDefault()?.Identifier.ToString() ?? "") + " ",
            XmlElementSyntax element => string.Concat(element.Content.OfType<XmlTextSyntax>().SelectMany(t => t.TextTokens).Select(t => t.ValueText)) + " ",
            _ => " ",
        });
        var text = CSharpNames.CollapseWhitespace(string.Concat(parts));
        return text.Length == 0 ? null : text;
    }

    private static IReadOnlyDictionary<string, string>? Props(params (string Key, string? Value)[] values) => AnalysisFactory.Props(values);
}
