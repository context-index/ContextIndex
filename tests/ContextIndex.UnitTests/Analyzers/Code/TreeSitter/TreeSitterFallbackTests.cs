// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers;
using ContextIndex.Analyzers.Code;
using ContextIndex.Analyzers.Code.TreeSitter;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code.TreeSitter;

/// <summary>
/// Without a loadable native library (an unsupported platform, a missing or broken file) or with the kill switch, every file is analyzed
/// by the structural analyzer exactly as before; nothing throws.
/// </summary>
[Collection(TreeSitterRuntimeCollection.Name)]
public sealed class TreeSitterFallbackTests : IDisposable
{
    private static readonly string Python = Lines("class Cart:", "    def add(self, item):", "        return item");

    public TreeSitterFallbackTests() => TreeSitterRuntime.Reset();

    public void Dispose()
    {
        TreeSitterRuntime.LoaderOverride = null;
        TreeSitterRuntime.EnabledOverride = null;
        TreeSitterRuntime.Reset();
    }

    [Theory]
    [InlineData("dll")]
    [InlineData("entry")]
    [InlineData("image")]
    public void A_native_library_that_does_not_load_hands_the_files_to_the_structural_analyzer(string failure)
    {
        TreeSitterRuntime.LoaderOverride = name => throw (failure switch
        {
            "dll" => new DllNotFoundException($"Unable to load shared library 'tree-sitter-{name}'"),
            "entry" => new EntryPointNotFoundException("tree_sitter_" + name),
            _ => (Exception)new BadImageFormatException("wrong architecture"),
        });
        AssertStructuralOnly();
        var reason = TreeSitterRuntime.FailureOf("python");
        Assert.NotNull(reason);
        Assert.StartsWith(failure switch { "dll" => "DllNotFoundException", "entry" => "EntryPointNotFoundException", _ => "BadImageFormatException" }, reason, StringComparison.Ordinal);
    }

    [Fact]
    public void The_environment_switch_turns_the_analyzer_off()
    {
        TreeSitterRuntime.EnabledOverride = false;
        AssertStructuralOnly();
        Assert.Null(TreeSitterRuntime.FailureOf("python"));
    }

    [Fact]
    public async Task Analysis_of_a_claimed_file_falls_back_when_the_parser_fails()
    {
        Assert.True(TreeSitterCodeAnalyzer.Claims("shop/cart.py"));
        // The grammar loaded for CanAnalyze, but the runtime goes away before the file is analyzed (e.g. a broken native file).
        TreeSitterRuntime.LoaderOverride = _ => throw new DllNotFoundException("gone");
        TreeSitterRuntime.Reset();
        var analysis = await new TreeSitterCodeAnalyzer().AnalyzeAsync(Context("shop/cart.py"),
            new SourceFile("shop/cart.py", ".py", Python, SourceKind.Code), TestContext.Current.CancellationToken);
        Assert.Equal(Analyze("shop/cart.py", Python).Shape(), analysis.Shape());
        var diagnostic = Assert.Single(analysis.Diagnostics, d => d.AnalyzerId == TreeSitterCodeAnalyzer.AnalyzerId);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        // The call graph adds nothing for files it cannot parse.
        var graph = await new TreeSitterCallGraphAnalyzer().AnalyzeAsync(new CorpusContext
        {
            ProjectId = "p", SourceName = "src", SourceKind = SourceKind.Code, DocumentKeyFor = p => EntityKey.Document("src", p),
        }, [new SourceFile("shop/other.py", ".py", Python, SourceKind.Code)], TestContext.Current.CancellationToken);
        Assert.Empty(graph.Values.SelectMany(a => a.Relations));
    }

    private static void AssertStructuralOnly()
    {
        var analyzers = BuiltInAnalyzers.ContentAnalyzers();
        foreach (var path in new[] { "shop/cart.py", "src/app.ts", "src/view.tsx", "lib/index.js", "Main.java", "main.go" })
        {
            var descriptor = new SourceFileDescriptor(path, System.IO.Path.GetExtension(path), 10, SourceKind.Code);
            Assert.Equal(["code"], analyzers.Where(a => a.CanAnalyze(descriptor)).Select(a => a.Id));
            Assert.Equal([], BuiltInAnalyzers.CorpusAnalyzers().Where(a => a is TreeSitterCallGraphAnalyzer && a.CanAnalyze(descriptor)).Select(a => a.Id));
        }
        var generic = analyzers.OfType<GenericCodeAnalyzer>().Single();
        var analysis = generic.AnalyzeAsync(Context("shop/cart.py"), new SourceFile("shop/cart.py", ".py", Python, SourceKind.Code),
            TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        Assert.Equal(Analyze("shop/cart.py", Python).Shape(), analysis.Shape());
    }
}

/// <summary>Built-in analyzer selection with the native library available.</summary>
[Collection(TreeSitterRuntimeCollection.Name)]
public sealed class TreeSitterSelectionTests
{
    [Fact]
    public void Each_file_has_exactly_one_code_analyzer()
    {
        TreeSitterRuntime.Reset();
        var analyzers = BuiltInAnalyzers.ContentAnalyzers();
        foreach (var path in new[] { "a.py", "a.ts", "a.tsx", "a.js", "a.java", "a.go", "a.rs", "a.php", "a.rb", "a.c", "a.h", "a.cpp", "a.hpp", "a.scala", "a.sh", "a.bash", "a.vue", "a.svelte", "a.hs", "a.jl" })
            Assert.Equal(["tree-sitter"], Applicable(analyzers, path));
        foreach (var path in new[] { "a.kt", "a.swift", "a.lua", "a.ps1", "a.pl", "a.groovy", "a.csx", "scripts/deploy", "Dockerfile" })
            Assert.Equal(["code"], Applicable(analyzers, path));
        Assert.Equal(["csharp-syntax"], Applicable(analyzers, "a.cs"));
        Assert.Contains(BuiltInAnalyzers.CorpusAnalyzers(), a => a.Id == "tree-sitter-calls" && a.CanAnalyze(Descriptor("a.py")));
        Assert.Contains(BuiltInAnalyzers.CorpusAnalyzers(), a => a.Id == "tree-sitter-calls" && a.CanAnalyze(Descriptor("a.rs")));
        Assert.DoesNotContain(BuiltInAnalyzers.CorpusAnalyzers(), a => a.Id == "tree-sitter-calls" && a.CanAnalyze(Descriptor("a.kt")));

        static IEnumerable<string> Applicable(IReadOnlyList<IContentAnalyzer> analyzers, string path) =>
            analyzers.Where(a => a.CanAnalyze(Descriptor(path))).Select(a => a.Id);
    }

    [Fact]
    public void Every_grammar_of_the_analyzer_loads_on_this_platform()
    {
        TreeSitterRuntime.Reset();
        foreach (var grammar in TreeSitterLanguages.Grammars)
            Assert.True(TreeSitterRuntime.IsAvailable(grammar), grammar + ": " + TreeSitterRuntime.FailureOf(grammar));
    }

    private static SourceFileDescriptor Descriptor(string path) => new(path, System.IO.Path.GetExtension(path), 10, SourceKind.Code);
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TreeSitterRuntimeCollection
{
    public const string Name = "Tree-sitter runtime (process-wide state, not parallel)";
}
