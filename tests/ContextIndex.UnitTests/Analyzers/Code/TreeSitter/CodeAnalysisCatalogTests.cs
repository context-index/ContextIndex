// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Analyzers.Code;
using ContextIndex.Analyzers.Code.TreeSitter;

namespace ContextIndex.UnitTests.Analyzers.Code.TreeSitter;

/// <summary>
/// The analysis level per language that the Plugins page shows: what applies on this machine, including a Tree-sitter language that fell
/// back to the structural analyzer and why.
/// </summary>
[Collection(TreeSitterRuntimeCollection.Name)]
public sealed class CodeAnalysisCatalogTests : IDisposable
{
    public CodeAnalysisCatalogTests() => TreeSitterRuntime.Reset();

    public void Dispose()
    {
        TreeSitterRuntime.LoaderOverride = null;
        TreeSitterRuntime.EnabledOverride = null;
        TreeSitterRuntime.Reset();
    }

    private static LanguageAnalysis Of(string id) => CodeAnalysisCatalog.Describe().Single(l => l.Language.Id == id);

    [Fact]
    public void Every_language_has_its_level_analyzers_and_features()
    {
        var all = CodeAnalysisCatalog.Describe();
        Assert.Equal(ContextIndex.Core.Text.SourceLanguages.All.Select(l => l.Id), all.Select(l => l.Language.Id));

        foreach (var id in new[] { "typescript", "javascript", "vue", "svelte", "python", "java", "go", "rust", "php", "ruby", "c", "cpp", "scala", "shell", "haskell", "julia" })
        {
            var language = Of(id);
            Assert.Equal(CodeAnalysisLevel.Syntax, language.Level);
            Assert.Equal(TreeSitterState.Active, language.TreeSitter);
            Assert.Equal(["tree-sitter", "tree-sitter-calls"], language.Analyzers);
            Assert.True(language.Declarations && language.Imports && language.Calls && language.CrossFileCalls, id);
            Assert.Null(language.FallbackReason);
        }
        Assert.Equal(["c", "cpp"], Of("c").Grammars);
        Assert.Equal(["bash"], Of("shell").Grammars);

        var csharp = Of("csharp");
        Assert.Equal(CodeAnalysisLevel.Compiler, csharp.Level);
        Assert.Equal(["csharp-syntax", "csharp-roslyn"], csharp.Analyzers);
        Assert.True(csharp.Calls && csharp.CrossFileCalls);
        Assert.Equal(CodeAnalysisLevel.Compiler, Of("sql").Level);
        Assert.Equal(CodeAnalysisLevel.Parser, Of("dart").Level);

        var kotlin = Of("kotlin");
        Assert.Equal(CodeAnalysisLevel.Structural, kotlin.Level);
        Assert.Equal(TreeSitterState.NotUsed, kotlin.TreeSitter);
        Assert.Equal(["code"], kotlin.Analyzers);
        Assert.True(kotlin.Declarations && kotlin.Imports);
        Assert.False(kotlin.Calls || kotlin.CrossFileCalls);
        Assert.False(Of("graphql").Imports);
        Assert.False(Of("terraform").Declarations); // blocks are sections, not entities

        var yaml = Of("yaml");
        Assert.Equal(CodeAnalysisLevel.Configuration, yaml.Level);
        Assert.Equal(["config"], yaml.Analyzers);
        Assert.False(yaml.Declarations || yaml.Imports || yaml.Calls || yaml.CrossFileCalls);
        Assert.Equal(CodeAnalysisLevel.Text, Of("batch").Level);

        var (loaded, failed) = CodeAnalysisCatalog.TreeSitterGrammarStatus();
        Assert.Equal(CodeAnalysisCatalog.TreeSitterGrammars, loaded);
        Assert.Empty(failed);
    }

    [Fact]
    public void A_grammar_that_does_not_load_shows_its_languages_at_the_structural_level_with_the_reason()
    {
        TreeSitterRuntime.LoaderOverride = name => name == "rust"
            ? throw new DllNotFoundException("Unable to load shared library 'tree-sitter-rust'")
            : new global::TreeSitter.Language(name);
        var rust = Of("rust");
        Assert.Equal(CodeAnalysisLevel.Structural, rust.Level);
        Assert.Equal(TreeSitterState.Unavailable, rust.TreeSitter);
        Assert.Equal(["code"], rust.Analyzers);
        Assert.False(rust.Calls);
        Assert.StartsWith("tree-sitter-rust: DllNotFoundException: Unable to load shared library 'tree-sitter-rust'", rust.FallbackReason, StringComparison.Ordinal);
        Assert.Equal(CodeAnalysisLevel.Syntax, Of("python").Level);
        var (loaded, failed) = CodeAnalysisCatalog.TreeSitterGrammarStatus();
        Assert.DoesNotContain("rust", loaded);
        Assert.StartsWith("DllNotFoundException", Assert.Single(failed, f => f.Key == "rust").Value, StringComparison.Ordinal);
    }

    [Fact]
    public void The_switch_shows_every_tree_sitter_language_at_the_structural_level()
    {
        TreeSitterRuntime.EnabledOverride = false;
        Assert.False(CodeAnalysisCatalog.TreeSitterEnabled);
        foreach (var language in CodeAnalysisCatalog.Describe().Where(l => l.Grammars.Count > 0))
        {
            Assert.Equal(CodeAnalysisLevel.Structural, language.Level);
            Assert.Equal(TreeSitterState.Disabled, language.TreeSitter);
            Assert.Equal("CONTEXTINDEX_TREE_SITTER=0", language.FallbackReason);
        }
        Assert.Empty(CodeAnalysisCatalog.TreeSitterGrammarStatus().Loaded);
    }
}
