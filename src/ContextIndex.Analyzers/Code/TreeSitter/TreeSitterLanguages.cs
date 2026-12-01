// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.RegularExpressions;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// The languages analyzed with Tree-sitter, their grammars and extractors. Only languages whose grammar ships for every release platform
/// (win-x64, win-arm64, linux-x64, linux-arm64, osx-x64, osx-arm64) and that measured better than the structural analyzer are listed
/// (docs/ANALYZERS.md, "Tree-sitter"); all other languages keep the structural analyzer.
/// </summary>
internal static class TreeSitterLanguages
{
    private delegate SyntaxExtractor Factory(LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId);

    /// <param name="Grammars">Every grammar the files of the language may need (all must load for the language to be analyzed with Tree-sitter).</param>
    private sealed record Entry(Factory Create, string[] Grammars);

    private static readonly Dictionary<string, Entry> Entries = new(StringComparer.Ordinal)
    {
        ["typescript"] = new((g, s, p, path, m) => new JavaScriptSyntax(g, s, p, path, m), ["typescript", "tsx"]),
        ["javascript"] = new((g, s, p, path, m) => new JavaScriptSyntax(g, s, p, path, m), ["javascript"]),
        // Single-file components: their <script> blocks, TypeScript (lang="ts") or JavaScript.
        ["vue"] = new((g, s, p, path, m) => new JavaScriptSyntax(g, s, p, path, m), ["typescript", "tsx", "javascript"]),
        ["svelte"] = new((g, s, p, path, m) => new JavaScriptSyntax(g, s, p, path, m), ["typescript", "tsx", "javascript"]),
        ["python"] = new((g, s, p, path, m) => new PythonSyntax(g, s, p, path, m), ["python"]),
        ["java"] = new((g, s, p, path, m) => new JavaSyntax(g, s, p, path, m), ["java"]),
        ["go"] = new((g, s, p, path, m) => new GoSyntax(g, s, p, path, m), ["go"]),
        ["rust"] = new((g, s, p, path, m) => new RustSyntax(g, s, p, path, m), ["rust"]),
        ["php"] = new((g, s, p, path, m) => new PhpSyntax(g, s, p, path, m), ["php"]),
        ["ruby"] = new((g, s, p, path, m) => new RubySyntax(g, s, p, path, m), ["ruby"]),
        // C headers are often C++ headers: they are parsed with the C++ grammar when they contain C++ declarations.
        ["c"] = new((g, s, p, path, m) => new CSyntax(g, s, p, path, m), ["c", "cpp"]),
        ["cpp"] = new((g, s, p, path, m) => new CSyntax(g, s, p, path, m), ["cpp"]),
        ["scala"] = new((g, s, p, path, m) => new ScalaSyntax(g, s, p, path, m), ["scala"]),
        ["shell"] = new((g, s, p, path, m) => new BashSyntax(g, s, p, path, m), ["bash"]),
        ["haskell"] = new((g, s, p, path, m) => new HaskellSyntax(g, s, p, path, m), ["haskell"]),
        ["julia"] = new((g, s, p, path, m) => new JuliaSyntax(g, s, p, path, m), ["julia"]),
    };

    private static readonly Regex ScriptLanguage = new(@"<script\b[^>]*\blang\s*=\s*[""']?(?<lang>tsx|ts|typescript)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(2));

    private static readonly Regex CppMarker = new(@"^[ \t]*(?:(?:class|namespace)\s+\w|template\s*<|(?:public|private|protected)\s*:|extern\s+""C\+\+"")|\w::~?\w",
        RegexOptions.Multiline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    /// <summary>Every grammar the analyzer may load (the native libraries <c>tree-sitter-{name}</c> shipped with the release).</summary>
    public static IReadOnlyList<string> Grammars { get; } = ["typescript", "tsx", "javascript", "python", "java", "go", "rust", "php", "ruby", "c", "cpp", "scala", "bash", "haskell", "julia"];

    /// <summary>The language ids analyzed with Tree-sitter.</summary>
    public static IReadOnlyCollection<string> Languages => Entries.Keys;

    /// <summary>The grammars a language needs (empty when the language is not analyzed with Tree-sitter).</summary>
    public static IReadOnlyList<string> GrammarsOf(string languageId) => Entries.TryGetValue(languageId, out var entry) ? entry.Grammars : [];

    /// <summary>The language of a file and the grammars it needs, or null when it is not analyzed with Tree-sitter.</summary>
    public static (SourceLanguage Language, IReadOnlyList<string> Grammars)? For(string relativePath)
    {
        if (SourceLanguages.ForPath(relativePath) is not { } language || !Entries.TryGetValue(language.Id, out var entry)) return null;
        return (language, entry.Grammars);
    }

    /// <summary>The grammar that parses a file of the language: TSX for <c>.tsx</c>, by <c>lang</c> for components, C++ for C++ headers.</summary>
    public static string GrammarFor(string languageId, string relativePath, string content) => languageId switch
    {
        "typescript" => relativePath.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) ? "tsx" : "typescript",
        "vue" or "svelte" => ScriptLanguage.Match(content) is { Success: true } match
            ? match.Groups["lang"].Value.Equals("tsx", StringComparison.OrdinalIgnoreCase) ? "tsx" : "typescript"
            : "javascript",
        "c" => relativePath.EndsWith(".h", StringComparison.OrdinalIgnoreCase) && CppMarker.IsMatch(content) ? "cpp" : "c",
        "shell" => "bash",
        _ => languageId,
    };

    /// <summary>True for single-file components (Vue, Svelte): only their script blocks are parsed.</summary>
    public static bool IsComponent(string languageId) => languageId is "vue" or "svelte";

    public static SyntaxExtractor Create(string languageId, LoadedGrammar grammar, ScannedSource scanned, LanguageProfile profile, string path, string moduleId) =>
        Entries[languageId].Create(grammar, scanned, profile, path, moduleId);
}
