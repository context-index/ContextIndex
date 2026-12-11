// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.Code.TreeSitter;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Code;

/// <summary>How a language is analyzed on this machine, from the most to the least exact.</summary>
public enum CodeAnalysisLevel
{
    /// <summary>A compiler front end: Roslyn (C#), ScriptDom (T-SQL).</summary>
    Compiler,
    /// <summary>A dedicated lexer and parser for the language (Dart).</summary>
    Parser,
    /// <summary>Tree-sitter syntax trees.</summary>
    Syntax,
    /// <summary>Line-based declaration patterns on comment- and string-free text.</summary>
    Structural,
    /// <summary>Key paths of configuration files.</summary>
    Configuration,
    /// <summary>Paragraphs and headings only.</summary>
    Text,
}

/// <summary>Whether a language's Tree-sitter analysis runs on this machine.</summary>
public enum TreeSitterState
{
    /// <summary>The language is not analyzed with Tree-sitter.</summary>
    NotUsed,
    /// <summary>The native runtime and the language's grammars loaded: its files are analyzed with syntax trees.</summary>
    Active,
    /// <summary>Turned off with <c>CONTEXTINDEX_TREE_SITTER=0</c>: the structural analyzer analyzes the language.</summary>
    Disabled,
    /// <summary>The native runtime or a grammar did not load here: the structural analyzer analyzes the language.</summary>
    Unavailable,
}

/// <summary>The analysis of one language with the built-in analyzers on this machine.</summary>
/// <param name="Analyzers">Ids of the built-in analyzers that analyze its files (content analyzers, then corpus analyzers).</param>
/// <param name="Declarations">Declarations (types, functions, members) become entities.</param>
/// <param name="Imports">Imports become <c>imports</c> relations.</param>
/// <param name="Calls">Calls between the declarations of a file become relations.</param>
/// <param name="CrossFileCalls">Calls to declarations of other files are resolved.</param>
/// <param name="Grammars">The Tree-sitter grammars of the language (empty when it is not analyzed with Tree-sitter).</param>
/// <param name="FallbackReason">Why Tree-sitter is not used here (<see cref="TreeSitterState.Disabled"/>, <see cref="TreeSitterState.Unavailable"/>).</param>
public sealed record LanguageAnalysis(SourceLanguage Language, CodeAnalysisLevel Level, IReadOnlyList<string> Analyzers, bool Declarations, bool Imports,
    bool Calls, bool CrossFileCalls, TreeSitterState TreeSitter, IReadOnlyList<string> Grammars, string? FallbackReason);

/// <summary>
/// The analysis level and features of every language (<see cref="SourceLanguages"/>) with the built-in analyzers, as they apply on this
/// machine: a Tree-sitter language whose native library or grammar does not load, or with the kill switch set, is shown at the
/// structural level with the reason. Plugins may analyze languages in addition; they are not part of this catalog.
/// </summary>
public static class CodeAnalysisCatalog
{
    /// <summary>The environment variable that turns the Tree-sitter analyzer off.</summary>
    public static string TreeSitterSwitch => TreeSitterRuntime.EnvironmentVariable;

    /// <summary>False when the Tree-sitter analyzer is turned off with <see cref="TreeSitterSwitch"/>.</summary>
    public static bool TreeSitterEnabled => TreeSitterRuntime.Enabled;

    /// <summary>Every grammar the Tree-sitter analyzer uses.</summary>
    public static IReadOnlyList<string> TreeSitterGrammars => TreeSitterLanguages.Grammars;

    /// <summary>The grammars that loaded on this machine (loading them on first use), and the reason of each that did not.</summary>
    public static (IReadOnlyList<string> Loaded, IReadOnlyDictionary<string, string> Failed) TreeSitterGrammarStatus()
    {
        var loaded = new List<string>();
        var failed = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!TreeSitterRuntime.Enabled) return (loaded, failed);
        foreach (var grammar in TreeSitterLanguages.Grammars)
        {
            if (TreeSitterRuntime.IsAvailable(grammar)) loaded.Add(grammar);
            else failed[grammar] = TreeSitterRuntime.FailureOf(grammar) ?? "not available";
        }
        return (loaded, failed);
    }

    public static IReadOnlyList<LanguageAnalysis> Describe()
    {
        var content = BuiltInAnalyzers.ContentAnalyzers();
        var corpus = BuiltInAnalyzers.CorpusAnalyzers();
        var result = new List<LanguageAnalysis>(SourceLanguages.All.Count);
        foreach (var language in SourceLanguages.All)
        {
            var sample = SamplePath(language);
            var descriptor = new SourceFileDescriptor(sample, System.IO.Path.GetExtension(sample), 1, SourceKind.Code);
            var ids = content.Where(a => a.CanAnalyze(descriptor)).Select(a => a.Id)
                .Concat(corpus.Where(a => a.CanAnalyze(descriptor)).Select(a => a.Id)).Distinct(StringComparer.Ordinal).ToList();
            result.Add(Describe(language, ids));
        }
        return result;
    }

    private static LanguageAnalysis Describe(SourceLanguage language, IReadOnlyList<string> analyzers)
    {
        var grammars = TreeSitterLanguages.GrammarsOf(language.Id);
        var (state, reason) = TreeSitterStateOf(grammars);
        var profile = LanguageProfiles.For(language.Id);
        var structuralDeclarations = profile is not null && profile.Declarations.Any(r => r.Kind != "block");
        var structuralImports = profile is not null && profile.Imports.Length > 0;
        if (analyzers.Contains(TreeSitterCodeAnalyzer.AnalyzerId))
            return new(language, CodeAnalysisLevel.Syntax, analyzers, true, structuralImports, true, true, state, grammars, null);
        switch (language.Id)
        {
            case "csharp":
                // Usings are resolved by the compiler (references to the used types), not stored as imports.
                return new(language, CodeAnalysisLevel.Compiler, analyzers, true, false, true, true, state, grammars, reason);
            case "sql":
                // Procedure and function calls; tables, views and routines are keyed by name across files.
                return new(language, CodeAnalysisLevel.Compiler, analyzers, true, false, true, true, state, grammars, reason);
            case "dart":
                return new(language, CodeAnalysisLevel.Parser, analyzers, true, true, false, false, state, grammars, reason);
        }
        if (analyzers.Contains(GenericCodeAnalyzer.AnalyzerId))
        {
            var level = language.Depth == LanguageDepth.Text ? CodeAnalysisLevel.Text : CodeAnalysisLevel.Structural;
            return new(language, level, analyzers, structuralDeclarations, structuralImports, false, false, state, grammars, reason);
        }
        var fallbackLevel = language.Depth == LanguageDepth.Configuration ? CodeAnalysisLevel.Configuration : CodeAnalysisLevel.Text;
        return new(language, fallbackLevel, analyzers, false, false, false, false, state, grammars, reason);
    }

    private static (TreeSitterState State, string? Reason) TreeSitterStateOf(IReadOnlyList<string> grammars)
    {
        if (grammars.Count == 0) return (TreeSitterState.NotUsed, null);
        if (!TreeSitterRuntime.Enabled) return (TreeSitterState.Disabled, TreeSitterRuntime.EnvironmentVariable + "=0");
        foreach (var grammar in grammars)
            if (!TreeSitterRuntime.IsAvailable(grammar)) return (TreeSitterState.Unavailable, "tree-sitter-" + grammar + ": " + (TreeSitterRuntime.FailureOf(grammar) ?? "not available"));
        return (TreeSitterState.Active, null);
    }

    /// <summary>A path the language is recognized by (its first extension or well-known file name).</summary>
    private static string SamplePath(SourceLanguage language) =>
        language.Extensions.Count > 0 ? "sample" + language.Extensions[0] : language.FileNames.Count > 0 ? language.FileNames[0] : "sample." + language.Id;
}
