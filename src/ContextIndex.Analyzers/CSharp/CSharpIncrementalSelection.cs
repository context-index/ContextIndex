// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.Json;
using ContextIndex.Core.Plugins;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>State of a complete C# corpus analysis that the next run needs to continue incrementally.</summary>
/// <param name="Version">Analyzer version (a new version analyzes everything).</param>
/// <param name="WebUsings">Whether the implicit ASP.NET Core usings were part of the compilation.</param>
/// <param name="Facts">Corpus facts (EF Core entities and table mappings) per contributing file.</param>
internal sealed record CSharpCorpusState(string Version, bool WebUsings, IReadOnlyDictionary<string, IReadOnlyList<FactRecord>> Facts)
{
    private const int Format = 2;

    public CorpusFacts CorpusFacts() => CSharp.CorpusFacts.From(Facts.Values.SelectMany(f => f));

    public string Serialize() => JsonSerializer.Serialize(new Stored(Format, Version, WebUsings,
        Facts.Where(f => f.Value.Count > 0).ToDictionary(f => f.Key, f => f.Value.Select(r => r.ToArray()).ToArray(), StringComparer.Ordinal)));

    public static CSharpCorpusState? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json) || json[0] != '{') return null;
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(json);
            if (stored is not { Format: Format, Version: not null, Facts: not null }) return null;
            var facts = new Dictionary<string, IReadOnlyList<FactRecord>>(StringComparer.Ordinal);
            foreach (var (path, records) in stored.Facts)
            {
                var parsed = records.Select(FactRecord.FromArray).ToList();
                if (parsed.Any(r => r is null)) return null;
                facts[path] = parsed!;
            }
            return new CSharpCorpusState(stored.Version, stored.WebUsings, facts);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Stored(int Format, string? Version, bool WebUsings, Dictionary<string, string[][]>? Facts);
}

/// <summary>Chooses the files of a C# corpus whose facts must be extracted again after a change set.</summary>
/// <remarks>
/// Two steps: <see cref="Prepare"/> compares the declarations of the changed files (see <see cref="CSharpChangeImpact"/>)
/// and selects the changed files and the files that use changed names; the corpus facts are then recomputed for exactly
/// these files (the contributions of all other files cannot change), and <see cref="Complete"/> adds the files whose
/// extraction reads a corpus fact that changed.
/// </remarks>
internal static class CSharpIncrementalSelection
{
    /// <param name="Selected">Files to analyze again, or null for a full analysis.</param>
    /// <param name="Explanation">Reason for a full analysis or a summary of the selection.</param>
    /// <param name="Previous">State of the previous analysis (only for an incremental selection).</param>
    public sealed record Plan(HashSet<string>? Selected, string Explanation, CSharpCorpusState? Previous = null, int Changed = 0,
        CSharpChangeImpact.Impact? Impact = null)
    {
        public static Plan Full(string reason) => new(null, reason);
    }

    public static Plan Prepare(SourceFile[] inputs, SyntaxTree?[] trees, IncrementalCorpusRequest request, string version, bool webUsings,
        CancellationToken cancellationToken)
    {
        if (request.ChangedPaths is null) return Plan.Full("full analysis requested");
        var previous = CSharpCorpusState.TryParse(request.PreviousState);
        if (previous is null) return Plan.Full("no state of a previous complete analysis");
        if (!string.Equals(previous.Version, version, StringComparison.Ordinal)) return Plan.Full("analyzer version changed");
        if (previous.WebUsings != webUsings) return Plan.Full("implicit ASP.NET Core usings changed");

        var indexByPath = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < inputs.Length; i++) indexByPath[inputs[i].RelativePath] = i;
        var changed = new HashSet<string>(request.ChangedPaths.Where(indexByPath.ContainsKey), StringComparer.Ordinal);
        var previousTrees = request.PreviousVersions
            .Where(f => f is not null && CSharpFileAnalyzer.IsCSharp(f.Extension))
            .Select(f => CSharpSyntaxTree.ParseText(f.Content ?? "", CSharpCorpusAnalyzer.ParseOptions, f.RelativePath, cancellationToken: cancellationToken))
            .ToList();
        if (changed.Count == 0 && previousTrees.Count == 0) return new Plan([], "no C# file changed", previous);
        var currentTrees = changed.Select(p => trees[indexByPath[p]]).OfType<SyntaxTree>().ToList();
        var unchanged = Unselected(inputs, trees, changed);

        var baseTypeNames = BaseTypeNames(trees.OfType<SyntaxTree>().Concat(previousTrees).ToList(), cancellationToken);
        HashSet<string>? identifiersElsewhere = null;
        var impact = CSharpChangeImpact.Compare(previousTrees, currentTrees, baseTypeNames.Contains, name =>
        {
            identifiersElsewhere ??= Identifiers(unchanged.Select(i => trees[i]!).ToList(), cancellationToken);
            return identifiersElsewhere.Contains(name);
        }, cancellationToken);
        if (impact.FullAnalysisReason is { } reason) return Plan.Full(reason);

        var selected = new HashSet<string>(changed, StringComparer.Ordinal);
        if (impact.Names.Count > 0 || impact.ConstructorsChanged)
            AddMatches(inputs, trees, unchanged, selected, tree => UsesChangedDeclarations(tree, impact, cancellationToken), cancellationToken);
        return new Plan(selected, "", previous, changed.Count, impact);
    }

    /// <summary>Adds the files that read a corpus fact that changed; returns null when (nearly) everything must be analyzed.</summary>
    public static (HashSet<string>? Selected, string Explanation) Complete(Plan plan, SourceFile[] inputs, SyntaxTree?[] trees,
        IReadOnlyList<string> previousFacts, IReadOnlyList<string> currentFacts, CancellationToken cancellationToken)
    {
        if (plan.Selected is null) return (null, plan.Explanation);
        var selected = plan.Selected;
        // Entity and table facts of a type are read where the type is declared (its role) and by every DbContext (DbSet mappings).
        var changedFacts = new HashSet<string>(previousFacts, StringComparer.Ordinal);
        changedFacts.SymmetricExceptWith(currentFacts);
        var factTypes = new HashSet<string>(changedFacts.Select(l => l.Split('\t')[0]), StringComparer.Ordinal);
        if (factTypes.Count > 0)
            AddMatches(inputs, trees, Unselected(inputs, trees, selected), selected, tree => ReadsChangedFacts(tree, factTypes, cancellationToken), cancellationToken);

        var impact = plan.Impact;
        var names = impact is null || impact.Names.Count == 0 ? ""
            : "; names: " + string.Join(", ", impact.Names.Order(StringComparer.Ordinal).Take(12)) + (impact.Names.Count > 12 ? $" (+{impact.Names.Count - 12})" : "");
        var summary = $"{selected.Count} of {inputs.Length} files ({plan.Changed} changed, {impact?.ChangedDeclarations ?? 0} changed declarations{names}"
            + (factTypes.Count > 0 ? $"; EF Core facts of {factTypes.Count} type(s) changed" : "") + ")";
        // Re-analyzing most of the corpus file by file is not cheaper than one full pass (which also refreshes all diagnostics).
        return selected.Count * 2 > inputs.Length ? (null, "the change affects most files: " + summary) : (selected, summary);
    }

    private static int[] Unselected(SourceFile[] inputs, SyntaxTree?[] trees, HashSet<string> selected) =>
        Enumerable.Range(0, inputs.Length).Where(i => trees[i] is not null && !selected.Contains(inputs[i].RelativePath)).ToArray();

    private static void AddMatches(SourceFile[] inputs, SyntaxTree?[] trees, int[] candidates, HashSet<string> selected,
        Func<SyntaxTree, bool> matches, CancellationToken cancellationToken)
    {
        var hits = new bool[candidates.Length];
        CSharpCorpusAnalyzer.RunParallel(candidates.Length, cancellationToken, n => hits[n] = matches(trees[candidates[n]]!));
        for (var n = 0; n < candidates.Length; n++)
            if (hits[n]) selected.Add(inputs[candidates[n]].RelativePath);
    }

    private static bool UsesChangedDeclarations(SyntaxTree tree, CSharpChangeImpact.Impact impact, CancellationToken cancellationToken)
    {
        var root = tree.GetCompilationUnitRoot(cancellationToken);
        if (impact.Names.Count > 0)
        {
            foreach (var token in root.DescendantTokens())
                if (token.IsKind(SyntaxKind.IdentifierToken) && impact.Names.Contains(token.ValueText)) return true;
        }
        return impact.ConstructorsChanged && root.DescendantNodes().OfType<ImplicitObjectCreationExpressionSyntax>().Any();
    }

    private static bool ReadsChangedFacts(SyntaxTree tree, HashSet<string> factTypes, CancellationToken cancellationToken) =>
        tree.GetCompilationUnitRoot(cancellationToken).DescendantNodes(n => n is not (BlockSyntax or ArrowExpressionClauseSyntax)).Any(node => node switch
        {
            BaseTypeDeclarationSyntax type => factTypes.Contains(type.Identifier.ValueText),
            PropertyDeclarationSyntax property => CSharpSemanticExtractor.DbSetElementType(property.Type) is not null,
            _ => false,
        });

    /// <summary>Simple names used in base lists (base classes and interfaces) anywhere in the given files.</summary>
    private static HashSet<string> BaseTypeNames(IReadOnlyList<SyntaxTree> trees, CancellationToken cancellationToken)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var gate = new Lock();
        CSharpCorpusAnalyzer.RunParallel(trees.Count, cancellationToken, i =>
        {
            var local = new List<string>();
            foreach (var node in trees[i].GetCompilationUnitRoot(cancellationToken).DescendantNodes(n => n is not (BlockSyntax or ArrowExpressionClauseSyntax)))
            {
                if (node is BaseListSyntax list && list.Parent is BaseTypeDeclarationSyntax and not EnumDeclarationSyntax)
                    local.AddRange(list.Types.Select(t => CSharpNames.SimpleTypeName(t.Type)));
            }
            if (local.Count == 0) return;
            lock (gate) names.UnionWith(local);
        });
        return names;
    }

    private static HashSet<string> Identifiers(IReadOnlyList<SyntaxTree> trees, CancellationToken cancellationToken)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var gate = new Lock();
        CSharpCorpusAnalyzer.RunParallel(trees.Count, cancellationToken, i =>
        {
            var local = new HashSet<string>(StringComparer.Ordinal);
            foreach (var token in trees[i].GetCompilationUnitRoot(cancellationToken).DescendantTokens())
                if (token.IsKind(SyntaxKind.IdentifierToken)) local.Add(token.ValueText);
            lock (gate) names.UnionWith(local);
        });
        return names;
    }
}
