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
/// </remarks>
public sealed class CSharpCorpusAnalyzer : ICorpusAnalyzer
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
        return Task.Run(() => Analyze(context, files, cancellationToken), cancellationToken);
    }

    private IReadOnlyDictionary<string, DocumentAnalysis> Analyze(CorpusContext context, IReadOnlyList<SourceFile> files, CancellationToken cancellationToken)
    {
        var inputs = files
            .Where(f => f is not null && CSharpFileAnalyzer.IsCSharp(f.Extension))
            .GroupBy(f => f.RelativePath, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToArray();
        var results = new Dictionary<string, DocumentAnalysis>(StringComparer.Ordinal);
        foreach (var file in inputs) results[file.RelativePath] = new DocumentAnalysis();
        if (inputs.Length == 0) return results;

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

        Compilation? compilation = null;
        if (fallbackReason is null)
        {
            try
            {
                compilation = CreateCompilation(inputs, trees);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                fallbackReason = "C# semantic model unavailable (" + ex.Message + "); using syntax-only extraction.";
            }
        }

        if (compilation is null)
        {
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
            return results;
        }

        var models = new SemanticModel?[inputs.Length];
        var facts = new CorpusFacts();
        RunParallel(inputs.Length, cancellationToken, i =>
        {
            if (trees[i] is not { } tree) return;
            try
            {
                var model = compilation.GetSemanticModel(tree, ignoreAccessibility: true);
                models[i] = model;
                CSharpSemanticExtractor.CollectCorpusFacts(tree, model, facts, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                lock (results[inputs[i].RelativePath])
                {
                    results[inputs[i].RelativePath].Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                        "C# corpus pre-analysis failed: " + ex.Message, null, AnalyzerId));
                }
            }
        });
        cancellationToken.ThrowIfCancellationRequested();

        RunParallel(inputs.Length, cancellationToken, i =>
        {
            if (trees[i] is { } tree) Extract(context, inputs[i], tree, models[i], facts, results[inputs[i].RelativePath], cancellationToken);
        });
        cancellationToken.ThrowIfCancellationRequested();
        return results;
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

    private static CSharpCompilation CreateCompilation(SourceFile[] inputs, SyntaxTree?[] trees)
    {
        var allTrees = new List<SyntaxTree>(trees.Length + 2);
        allTrees.AddRange(trees.OfType<SyntaxTree>());
        allTrees.Add(CSharpSyntaxTree.ParseText(ImplicitUsings, ParseOptions, "__ContextIndex.ImplicitUsings.g.cs"));
        if (CSharpMetadataReferences.HasAspNetCore && inputs.Any(f => f.Content?.Contains("WebApplication", StringComparison.Ordinal) == true))
            allTrees.Add(CSharpSyntaxTree.ParseText(WebImplicitUsings, ParseOptions, "__ContextIndex.WebImplicitUsings.g.cs"));
        var options = new CSharpCompilationOptions(
            OutputKind.DynamicallyLinkedLibrary,
            nullableContextOptions: NullableContextOptions.Enable,
            allowUnsafe: true,
            concurrentBuild: true);
        return CSharpCompilation.Create("ContextIndex.AnalyzedCorpus", allTrees, CSharpMetadataReferences.References, options);
    }

    /// <summary>Runs work items in parallel; per-item cancellation is swallowed and rethrown once by the caller.</summary>
    private static void RunParallel(int count, CancellationToken cancellationToken, Action<int> body)
    {
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount), CancellationToken = cancellationToken };
        try
        {
            Parallel.For(0, count, options, i =>
            {
                if (cancellationToken.IsCancellationRequested) return;
                try
                {
                    body(i);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                }
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        cancellationToken.ThrowIfCancellationRequested();
    }
}
