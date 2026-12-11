// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Runtime.CompilerServices;
using ContextIndex.Analyzers.Common;
using ContextIndex.Analyzers.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;
using TreeSitter;

namespace ContextIndex.Analyzers.Code.TreeSitter;

/// <summary>
/// Source code analysis with Tree-sitter syntax trees for TypeScript/TSX, JavaScript, the scripts of Vue and Svelte components, Python, Java,
/// Go, Rust, PHP, Ruby, C, C++, Scala, shell scripts, Haskell and Julia (<see cref="TreeSitterLanguages"/>).
/// Same keys, sections and chunks as the structural analyzer (<see cref="GenericCodeAnalyzer"/>, whose builder it shares), but with exact
/// declaration ranges (decorators, annotations, generics, nested types, multi-line headers), no declarations from strings, comments or
/// local scopes, and calls between the declarations of the file (<c>calls</c>, <c>uses</c> for instantiations). Calls between files are
/// resolved for the whole source folder by <see cref="TreeSitterCallGraphAnalyzer"/>.
/// </summary>
/// <remarks>
/// It claims a file only when the native Tree-sitter runtime and the file's grammar load on this machine (else the structural analyzer
/// analyzes it, see <see cref="Claims"/>). A file that is too large, whose parse fails, or whose syntax errors hide declarations the
/// structural analyzer finds, is analyzed by the structural analyzer as well, with an informational diagnostic.
/// </remarks>
public sealed class TreeSitterCodeAnalyzer : IContentAnalyzer
{
    public const string AnalyzerId = "tree-sitter";

    /// <summary>Larger files (minified bundles, generated code) are analyzed by the structural analyzer.</summary>
    internal const int MaxCharacters = 2_000_000;

    private readonly GenericCodeAnalyzer fallback = new();

    public string Id => AnalyzerId;
    public string DisplayName => "Source code (Tree-sitter: TypeScript, JavaScript, Vue, Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, shell, Haskell, Julia)";
    public string Version => "1.1.0";
    /// <summary>Above the structural analyzer (50), below the dedicated analyzers (100); no file is claimed by both.</summary>
    public int Priority => 60;

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return Claims(file.RelativePath);
    }

    /// <summary>True when the file's language is analyzed with Tree-sitter and its grammar loads here (the structural analyzer then skips it).</summary>
    public static bool Claims(string relativePath) =>
        TreeSitterLanguages.For(relativePath) is { } language && language.Grammars.All(TreeSitterRuntime.IsAvailable);

    public async Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();
        string? reason;
        try
        {
            var parsed = ParsedFile.Parse(file.RelativePath, file.Content, context, structureOnly: false, cancellationToken, out reason);
            if (parsed is not null)
            {
                parsed.AddCalls(new CallResolver(parsed.Symbols).Resolve(new FileTargets(parsed.Symbols)), context.FactCertainty);
                // The call graph of this indexing run gets the same content instance: it reuses the syntax instead of parsing again.
                SymbolCache.AddOrUpdate(file.Content, parsed.Symbols);
                return parsed.Analysis;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            reason = ex.GetType().Name + ": " + ex.Message;
        }
        // The call graph of this run skips the file instead of parsing it again (it adds no calls for a file analyzed structurally).
        if (reason is not null) FallbackCache.AddOrUpdate(file.Content, reason);
        var analysis = await fallback.AnalyzeAsync(context, file, cancellationToken);
        if (reason is not null)
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info, "Tree-sitter analysis not used (" + reason + "); analyzed structurally.", null, AnalyzerId));
        return analysis;
    }

    /// <summary>The symbols of file contents analyzed by this process, while the content string lives (the indexing run holds it).</summary>
    internal static ConditionalWeakTable<string, FileSymbols> SymbolCache { get; } = new();

    /// <summary>File contents of this process that fell back to the structural analyzer, while the content string lives (with the reason).</summary>
    internal static ConditionalWeakTable<string, string> FallbackCache { get; } = new();

    /// <summary>Call targets within the file itself.</summary>
    private sealed class FileTargets(FileSymbols symbols) : ICallTargets
    {
        private readonly Dictionary<string, IReadOnlyList<string>> bases =
            new CallResolver(symbols).TypeBases().GroupBy(b => b.Type).ToDictionary(g => g.Key, g => (IReadOnlyList<string>)g.SelectMany(b => b.Bases).ToList(), StringComparer.Ordinal);

        public bool Exists(string key) => symbols.EntityKeys.Contains(key);
        public IEnumerable<string> ModuleIds(string module) => [module];
        public IEnumerable<string> MemberPaths(string module, string member) => [EntityKey.Normalize(module + "." + member)];
        public IEnumerable<string> BasesOf(string typeBody) => bases.GetValueOrDefault(typeBody) ?? [];
        public IEnumerable<string> FieldTypes(string typeBody, string field) => [];
    }
}

/// <summary>One file parsed with Tree-sitter: the analysis (entities, relations, sections, chunks) and the symbols for call resolution.</summary>
internal sealed class ParsedFile
{
    private ParsedFile(DocumentAnalysis analysis, FileSymbols symbols)
    {
        Analysis = analysis;
        Symbols = symbols;
    }

    public DocumentAnalysis Analysis { get; }
    public FileSymbols Symbols { get; }

    /// <summary>The analyzed file, or null with the reason why the structural analyzer must analyze it (null reason: nothing to analyze).</summary>
    /// <param name="structureOnly">Entities and relations only, no sections or chunks (the call graph).</param>
    public static ParsedFile? Parse(string path, string rawContent, AnalysisContext context, bool structureOnly, CancellationToken cancellationToken, out string? reason)
    {
        reason = null;
        if (TreeSitterLanguages.For(path) is not { } selected)
        {
            reason = "the grammar is not available";
            return null;
        }
        var content = DocumentLines.WithoutBom(rawContent);
        if (string.IsNullOrWhiteSpace(content)) return null; // the structural analyzer returns the empty analysis
        if (content.Length > TreeSitterCodeAnalyzer.MaxCharacters)
        {
            reason = "file larger than " + TreeSitterCodeAnalyzer.MaxCharacters + " characters";
            return null;
        }
        var languageId = selected.Language.Id;
        if (TreeSitterRuntime.Grammar(TreeSitterLanguages.GrammarFor(languageId, path, content)) is not { } grammar)
        {
            reason = "the grammar is not available";
            return null;
        }
        if (LanguageProfiles.For(languageId) is not { } profile) return null;
        var lines = TextUtilities.SplitLines(content);
        var lastLine = DocumentLines.LastLine(lines);
        // Components (Vue, Svelte): only the script blocks are code; the other lines are blank, so line numbers stay those of the file.
        var blocks = new List<CodeDeclaration>();
        var code = TreeSitterLanguages.IsComponent(languageId) ? GenericCodeAnalyzer.ComponentScript(lines, blocks) : content;
        var text = code.Replace("\r\n", "\n", StringComparison.Ordinal);
        var scanned = CodeScanner.Scan(text, profile.Syntax);
        cancellationToken.ThrowIfCancellationRequested();

        SyntaxFile syntax;
        using (var parser = new Parser(grammar.Language))
        using (var tree = parser.Parse(text))
        {
            if (tree is null)
            {
                reason = "the parser returned no tree";
                return null;
            }
            var extractor = TreeSitterLanguages.Create(languageId, grammar, scanned, profile, path, CodeModules.ModuleId(path, profile));
            syntax = extractor.Extract(tree.RootNode, cancellationToken);
        }
        if (syntax.ErrorLines.Count > 0 && RepairWithStructure(syntax, scanned, profile, lastLine, cancellationToken) is { } hidden)
        {
            // Another dialect, a grammar gap or broken code: the line-based analysis finds more.
            reason = $"{syntax.ErrorLines.Count} lines with syntax errors hide declarations such as '{hidden}'";
            return null;
        }

        var analysis = new DocumentAnalysis { Title = System.IO.Path.GetFileName(path) };
        var builder = new CodeKnowledgeBuilder(context, path, selected.Language, profile, scanned, lines, lastLine, analysis);
        builder.Build(syntax.Declarations, blocks, structureOnly, cancellationToken);
        var symbols = new FileSymbols
        {
            Path = path,
            Language = languageId,
            DocumentKey = context.DocumentKey,
            Syntax = syntax,
            Keys = builder.Keys,
            EntityKeys = analysis.Entities.Select(e => e.Key).ToHashSet(StringComparer.Ordinal),
            ModuleId = builder.ModuleId,
            Prefix = builder.Prefix,
            LibraryKey = builder.LibraryKey,
        };
        return new ParsedFile(analysis, symbols);
    }

    /// <summary>
    /// Compares a syntax tree with syntax errors with the structural analysis of the file: returns a declaration the structural analyzer
    /// finds on a line with errors that the tree does not contain (by kind family and qualified name; the file is then analyzed
    /// structurally), else null. A declaration of the tree that ends where an error region starts (error recovery cut it short) gets the
    /// structural end line when that is later.
    /// </summary>
    private static string? RepairWithStructure(SyntaxFile syntax, ScannedSource scanned, LanguageProfile profile, int lastLine, CancellationToken cancellationToken)
    {
        var structural = CodeStructureParser.Parse(scanned, profile, 1, Math.Min(lastLine, scanned.LineCount), cancellationToken)
            .Where(d => !d.IsBlock).GroupBy(Signature, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var declaration in syntax.Declarations)
        {
            var signature = Signature(declaration);
            found.Add(signature);
            if ((syntax.ErrorLines.Contains(declaration.EndLine) || syntax.ErrorLines.Contains(declaration.EndLine + 1))
                && structural.TryGetValue(signature, out var line) && line.StartLine <= declaration.DeclarationLine && line.EndLine > declaration.EndLine)
                declaration.EndLine = line.EndLine;
        }
        foreach (var (signature, declaration) in structural)
        {
            if (syntax.ErrorLines.Contains(declaration.DeclarationLine) && !found.Contains(signature)) return declaration.Name;
        }
        return null;

        static string Signature(CodeDeclaration declaration)
        {
            var names = new List<string>();
            for (var current = declaration; current is not null; current = current.Parent) names.Insert(0, current.Name);
            var family = declaration.IsCallable ? "callable" : declaration.IsTypeLike ? "type" : declaration.Kind;
            return family + ":" + string.Join('.', names);
        }
    }

    public void AddCalls(IEnumerable<ResolvedCall> calls, Certainty certainty)
    {
        foreach (var call in calls) Analysis.Relations.Add(Relation(call, certainty, Symbols.Language));
    }

    public static ExtractedRelation Relation(ResolvedCall call, Certainty certainty, string language) => new()
    {
        FromKey = call.FromKey,
        ToKey = call.ToKey,
        Kind = call.Kind,
        Certainty = certainty,
        Line = call.Line,
        Properties = AnalysisFactory.Props(("resolution", "syntactic"), ("language", language)),
    };
}
