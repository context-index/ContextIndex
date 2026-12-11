// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>
/// Corpus-wide index of declared type names used by the syntax-only fallback to map written base-type names
/// (<c>IOrderService</c>) to declared full names (<c>MyApp.Orders.IOrderService</c>) using the enclosing namespace and
/// using directives. Results remain heuristic (<see cref="Core.Knowledge.Certainty.Inferred"/>).
/// </summary>
internal sealed class SyntaxTypeIndex
{
    private readonly Dictionary<string, HashSet<string>> bySimpleName = new(StringComparer.Ordinal);
    private readonly HashSet<string> fullNames = new(StringComparer.Ordinal);

    public void Add(SyntaxTree tree, CancellationToken cancellationToken)
    {
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        foreach (var type in root.DescendantNodes(n => n is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax or TypeDeclarationSyntax)
                     .OfType<BaseTypeDeclarationSyntax>())
        {
            var fullName = CSharpNames.TypeFullName(type);
            lock (bySimpleName)
            {
                fullNames.Add(fullName);
                if (!bySimpleName.TryGetValue(type.Identifier.ValueText, out var set))
                    bySimpleName[type.Identifier.ValueText] = set = new HashSet<string>(StringComparer.Ordinal);
                set.Add(fullName);
            }
        }
    }

    /// <summary>Best-effort full name for a written type name at <paramref name="location"/>, or null when unknown/ambiguous.</summary>
    public string? Resolve(string writtenName, SyntaxNode location)
    {
        lock (bySimpleName)
        {
            if (writtenName.Contains('.', StringComparison.Ordinal))
                return fullNames.Contains(writtenName) ? writtenName : null;
            if (!bySimpleName.TryGetValue(writtenName, out var candidates) || candidates.Count == 0) return null;

            var scopes = new HashSet<string>(StringComparer.Ordinal);
            var ns = CSharpNames.NamespaceOf(location);
            while (ns.Length > 0)
            {
                scopes.Add(ns);
                var dot = ns.LastIndexOf('.');
                ns = dot < 0 ? "" : ns[..dot];
            }
            scopes.Add("");
            foreach (var container in location.AncestorsAndSelf())
            {
                var usings = container switch
                {
                    CompilationUnitSyntax unit => unit.Usings,
                    BaseNamespaceDeclarationSyntax nsDecl => nsDecl.Usings,
                    _ => default,
                };
                foreach (var u in usings)
                {
                    if (u.Alias is null && u.StaticKeyword.IsMissing && u.Name is not null)
                        scopes.Add(CSharpNames.Flatten(u.Name).Replace(" ", "", StringComparison.Ordinal));
                }
            }

            var matches = candidates.Where(c =>
            {
                var dot = c.LastIndexOf('.');
                return scopes.Contains(dot < 0 ? "" : c[..dot]);
            }).ToList();
            if (matches.Count == 1) return matches[0];
            return candidates.Count == 1 ? candidates.First() : null;
        }
    }
}
