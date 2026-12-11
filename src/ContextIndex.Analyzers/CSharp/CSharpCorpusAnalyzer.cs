// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using Microsoft.CodeAnalysis;
using DiagnosticSeverity = ContextIndex.Core.Knowledge.DiagnosticSeverity;
using Microsoft.CodeAnalysis.CSharp;

namespace ContextIndex.Analyzers.CSharp;

/// <summary>
/// Whole-corpus C# analyzer backed by a Roslyn compilation. Emits types, members, inheritance, calls, type usage,
/// ASP.NET Core endpoints (controllers and minimal APIs), EF Core table mappings and raw-SQL table access.
/// </summary>
/// <remarks>
/// Facts proven by the semantic model use <see cref="CorpusContext.FactCertainty"/>; heuristics (unresolved base types,
/// EF naming conventions, SQL text scanning) are <see cref="Certainty.Inferred"/> at best. Very large corpora fall back
/// to syntax-only extraction. The compilation is created per call and never cached.
/// After a change set only the affected files are extracted again (see <see cref="CSharpIncrementalSelection"/>); the
/// compilation still contains every file, so the facts of the re-analyzed files are identical to a full analysis.
/// </remarks>
public sealed class CSharpCorpusAnalyzer : IIncrementalCorpusAnalyzer
{
    public const string AnalyzerId = "csharp-roslyn";
    public const int DefaultMaxSemanticFiles = 20_000;
    public const long DefaultMaxSemanticCharacters = 200L * 1024 * 1024;

    internal static readonly CSharpParseOptions ParseOptions = CSharpParseOptions.Default
        .WithLanguageVersion(LanguageVersion.Latest)
        .WithDocumentationMode(DocumentationMode.Parse);

    /// <summary>The implicit usings of the .NET SDK (projects usually rely on the generated GlobalUsings file).</summary>
    private const string ImplicitUsings = """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Net.Http;
        global using System.Threading;
        global using System.Threading.Tasks;
        """;

    private const string WebImplicitUsings = """
        global using System.Net.Http.Json;
        global using Microsoft.AspNetCore.Builder;
        global using Microsoft.AspNetCore.Hosting;
        global using Microsoft.AspNetCore.Http;
        global using Microsoft.AspNetCore.Routing;
        global using Microsoft.Extensions.Configuration;
        global using Microsoft.Extensions.DependencyInjection;
        global using Microsoft.Extensions.Hosting;
        global using Microsoft.Extensions.Logging;
        """;

    private readonly int maxSemanticFiles;
    private readonly long maxSemanticCharacters;

    public CSharpCorpusAnalyzer() : this(DefaultMaxSemanticFiles, DefaultMaxSemanticCharacters)
    {
    }

    internal CSharpCorpusAnalyzer(int maxSemanticFiles, long maxSemanticCharacters)
    {
        this.maxSemanticFiles = maxSemanticFiles;
        this.maxSemanticCharacters = maxSemanticCharacters;
    }

    public string Id => AnalyzerId;
    public string DisplayName => "C# (Roslyn semantic model)";
    public string Version => "1.0.0";

    public bool CanAnalyze(SourceFileDescriptor file) => CSharpFileAnalyzer.IsCSharp(file.Extension);

    public Task<IReadOnlyDictionary<string, DocumentAnalysis>> AnalyzeAsync(CorpusContext context, IReadOnlyList<SourceFile> files, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // A dedicated background thread, not the thread pool: the analysis waits for its parallel loops (and they for the indexing CPU budget
        // shared by every run) as long as it takes, and a pool thread blocked that long is one fewer for web requests and for the asynchronous
        // permit holders the loops wait for (two processors: one budget thread, two pool threads to start with).
        return ContextIndex.Core.Indexing.IndexingCpuBudget.RunDedicatedAsync(() => Analyze(context, files, null, cancellationToken).Results, AnalysisThreadName,
            cancellationToken);
    }

    public Task<IncrementalCorpusResult> AnalyzeIncrementalAsync(CorpusContext context, IncrementalCorpusRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        return ContextIndex.Core.Indexing.IndexingCpuBudget.RunDedicatedAsync(() => Analyze(context, request.Files, request, cancellationToken), AnalysisThreadName,
            cancellationToken);
    }

    private IncrementalCorpusResult Analyze(CorpusContext context, IReadOnlyList<SourceFile> files, IncrementalCorpusRequest? request, CancellationToken cancellationToken)
    {
        var inputs = files
            .Where(f => f is not null && CSharpFileAnalyzer.IsCSharp(f.Extension))
            .GroupBy(f => f.RelativePath, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToArray();
        var results = new Dictionary<string, DocumentAnalysis>(StringComparer.Ordinal);
        foreach (var file in inputs) results[file.RelativePath] = new DocumentAnalysis();
        if (inputs.Length == 0) return new IncrementalCorpusResult { Results = results, IsFullAnalysis = true, State = null };

        var trees = new SyntaxTree?[inputs.Length];
        RunParallel(inputs.Length, cancellationToken, i =>
        {
            var file = inputs[i];
            try
            {
                trees[i] = CSharpSyntaxTree.ParseText(file.Content ?? "", ParseOptions, file.RelativePath, cancellationToken: cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                results[file.RelativePath].Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                    "C# parse failed: " + ex.Message, null, AnalyzerId));
            }
        });

        var totalCharacters = inputs.Sum(f => (long)(f.Content?.Length ?? 0));
        string? fallbackReason = null;
        if (inputs.Length > maxSemanticFiles || totalCharacters > maxSemanticCharacters)
        {
            fallbackReason = $"C# corpus too large for semantic analysis ({inputs.Length} files, {totalCharacters / (1024 * 1024)} MB); "
                + "using syntax-only extraction (types, members, inheritance by name).";
        }

        var webUsings = CSharpMetadataReferences.HasAspNetCore && inputs.Any(f => f.Content?.Contains("WebApplication", StringComparison.Ordinal) == true);
        Compilation? compilation = null;
        if (fallbackReason is null)
        {
            try
            {
                compilation = CreateCompilation(trees, webUsings);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fallbackReason = "C# semantic model unavailable (" + ex.Message + "); using syntax-only extraction.";
            }
        }

        if (compilation is null)
        {
            // Syntax-only extraction resolves base types by name across the whole corpus: always analyzed completely.
            var first = inputs.OrderBy(f => f.RelativePath, StringComparer.Ordinal).First();
            results[first.RelativePath].Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, fallbackReason!, null, AnalyzerId));
            var syntaxFacts = new CorpusFacts { DeclaredTypes = new SyntaxTypeIndex() };
            RunParallel(inputs.Length, cancellationToken, i =>
            {
                try
                {
                    if (trees[i] is { } tree) syntaxFacts.DeclaredTypes.Add(tree, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // The index is an optional refinement.
                }
            });
            RunParallel(inputs.Length, cancellationToken, i =>
            {
                if (trees[i] is { } tree) Extract(context, inputs[i], tree, null, syntaxFacts, results[inputs[i].RelativePath], cancellationToken);
            });
            cancellationToken.ThrowIfCancellationRequested();
            return new IncrementalCorpusResult { Results = results, IsFullAnalysis = true, State = null, Explanation = "syntax-only extraction" };
        }

        var plan = request is null
            ? CSharpIncrementalSelection.Plan.Full("full analysis requested")
            : CSharpIncrementalSelection.Prepare(inputs, trees, request, Version, webUsings, cancellationToken);

        // Corpus facts: contributed by every file on a full analysis; otherwise recomputed for the selected files only
        // (the contributions of all other files cannot change) and taken from the previous state for the rest.
        var models = new SemanticModel?[inputs.Length];
        var contributions = new List<FactRecord>?[inputs.Length];
        var collect = plan.Selected is not { } preselected
            ? Enumerable.Range(0, inputs.Length).ToArray()
            : Enumerable.Range(0, inputs.Length).Where(i => preselected.Contains(inputs[i].RelativePath)).ToArray();
        RunParallel(collect.Length, cancellationToken, n =>
        {
            var i = collect[n];
            if (trees[i] is not { } tree) return;
            var found = new List<FactRecord>();
            try
            {
                var model = compilation.GetSemanticModel(tree, ignoreAccessibility: true);
                models[i] = model;
                CSharpSemanticExtractor.CollectCorpusFacts(tree, model, found, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                results[inputs[i].RelativePath].Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                    "C# corpus pre-analysis failed: " + ex.Message, null, AnalyzerId));
            }
            contributions[i] = found;
        });
        cancellationToken.ThrowIfCancellationRequested();
        var factsByPath = new Dictionary<string, IReadOnlyList<FactRecord>>(StringComparer.Ordinal);
        for (var i = 0; i < inputs.Length; i++)
        {
            var path = inputs[i].RelativePath;
            if (contributions[i] is { } fresh) factsByPath[path] = fresh;
            else if (plan.Previous?.Facts.TryGetValue(path, out var kept) == true) factsByPath[path] = kept;
        }
        var state = new CSharpCorpusState(Version, webUsings, factsByPath);
        var facts = state.CorpusFacts();

        var (selected, explanation) = plan.Previous is null
            ? (plan.Selected, plan.Explanation)
            : CSharpIncrementalSelection.Complete(plan, inputs, trees, plan.Previous.CorpusFacts().Describe(), facts.Describe(), cancellationToken);
        var indexes = selected is null
            ? Enumerable.Range(0, inputs.Length).ToArray()
            : Enumerable.Range(0, inputs.Length).Where(i => selected.Contains(inputs[i].RelativePath)).ToArray();
        RunParallel(indexes.Length, cancellationToken, n =>
        {
            var i = indexes[n];
            if (trees[i] is not { } tree) return;
            var model = models[i] ??= compilation.GetSemanticModel(tree, ignoreAccessibility: true);
            Extract(context, inputs[i], tree, model, facts, results[inputs[i].RelativePath], cancellationToken);
        });
        cancellationToken.ThrowIfCancellationRequested();
        return new IncrementalCorpusResult
        {
            Results = selected is null ? results : indexes.ToDictionary(i => inputs[i].RelativePath, i => results[inputs[i].RelativePath], StringComparer.Ordinal),
            IsFullAnalysis = selected is null,
            State = state.Serialize(),
            Explanation = explanation,
        };
    }

    private static void Extract(CorpusContext context, SourceFile file, SyntaxTree tree, SemanticModel? model, CorpusFacts? facts,
        DocumentAnalysis analysis, CancellationToken cancellationToken)
    {
        try
        {
            new CSharpSemanticExtractor(context, file, tree, model, facts ?? new CorpusFacts(), analysis, cancellationToken).Run();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, "C# analysis failed: " + ex.Message, null, AnalyzerId));
        }
    }

    private static CSharpCompilation CreateCompilation(SyntaxTree?[] trees, bool webUsings)
    {
        var allTrees = new List<SyntaxTree>(trees.Length + 2);
        allTrees.AddRange(trees.OfType<SyntaxTree>());
        allTrees.Add(CSharpSyntaxTree.ParseText(ImplicitUsings, ParseOptions, "__ContextIndex.ImplicitUsings.g.cs"));
        if (webUsings)
            allTrees.Add(CSharpSyntaxTree.ParseText(WebImplicitUsings, ParseOptions, "__ContextIndex.WebImplicitUsings.g.cs"));
        var options = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            nullableContextOptions: NullableContextOptions.Enable,
            allowUnsafe: true,
            // Roslyn's concurrent build would use every processor regardless of the indexing CPU budget.
            concurrentBuild: ContextIndex.Core.Indexing.IndexingCpuBudget.Percent >= ContextIndex.Core.Indexing.IndexingCpuBudget.MaxPercent);
        return CSharpCompilation.Create("ContextIndex.AnalyzedCorpus", allTrees, CSharpMetadataReferences.References, options);
    }

    /// <summary>
    /// Runs work items in parallel within the indexing CPU budget (shared with every other indexing run and the embedding
    /// workers; dedicated below-normal-priority threads, not the thread pool). Cancellation is rethrown once.
    /// </summary>
    internal static void RunParallel(int count, CancellationToken cancellationToken, Action<int> body) =>
        ContextIndex.Core.Indexing.IndexingCpuBudget.ParallelFor(count, body, cancellationToken, AnalysisThreadName);

    private const string AnalysisThreadName = "ContextIndex C# analysis";
}
