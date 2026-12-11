// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Analyzers.Common;
using ContextIndex.Analyzers.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Analyzers.Code;

/// <summary>
/// Structure-aware analyzer for the programming, script and build languages without a dedicated analyzer: TypeScript,
/// JavaScript, Vue, Svelte, Python, Java, Kotlin, Scala, Groovy, Go, Rust, PHP, Ruby, Swift, C, C++, C# scripts, shell, Haskell, Julia,
/// PowerShell, Lua, Perl, GraphQL, Terraform, Dockerfile, Makefile, CMake and Windows batch files
/// (<see cref="SourceLanguages"/>; extensionless scripts by their shebang). For the languages with a Tree-sitter grammar it is the
/// fallback of <see cref="ContextIndex.Analyzers.Code.TreeSitter.TreeSitterCodeAnalyzer"/> (per file, or for all files when the native library does not load).
/// </summary>
/// <remarks>
/// <para>A lexer masks comments and string literals (<see cref="CodeScanner"/>); declaration patterns per language
/// (<see cref="LanguageProfiles"/>) then find classes, interfaces, structs, enums, traits, type aliases, namespaces/modules,
/// functions, methods and constructors with their line ranges (braces, indentation or <c>end</c> keywords). Declarations
/// inside function bodies are not reported. It is a structural analysis, not a compiler: overloads share one key, macros and
/// generated declarations are not seen.</para>
/// <para>Keys (lowercase): <c>library:{module id}</c> per file for module-based languages, <c>type:{prefix}.{Type}</c>,
/// <c>function:{prefix}.{name}</c>, <c>method:{prefix}.{Type}.{name}</c>, <c>constructor:{prefix}.{Type}.{name}</c>,
/// <c>namespace:{name}</c>. The prefix is the module id (TypeScript, Python, Go package directory, Rust, Lua, shell, ...),
/// the package/namespace statement (Java, Kotlin, Scala, Groovy, PHP, Perl) or empty (C/C++, Ruby,
/// Swift, GraphQL), see <see cref="SymbolPrefix"/>.</para>
/// <para>Relations, all with the context's fact certainty: <c>imports</c> from the file's library (or document) to the
/// imported module/type (<see cref="CodeModules"/>), <c>inherits</c>/<c>implements</c> from a type to its base types (by name;
/// resolved by the linker).</para>
/// <para>Chunks follow declarations: each type, member and top-level function starts a segment (with its leading comments),
/// small neighbours are merged up to the target size and large bodies are split at blank lines.</para>
/// </remarks>
public sealed class GenericCodeAnalyzer : IContentAnalyzer
{
    public const string AnalyzerId = "code";

    private readonly Func<string, bool>? claimedElsewhere;

    public GenericCodeAnalyzer()
    {
    }

    /// <param name="claimedElsewhere">Files another built-in analyzer analyzes instead (the Tree-sitter analyzer, when its grammar loads).</param>
    internal GenericCodeAnalyzer(Func<string, bool> claimedElsewhere) => this.claimedElsewhere = claimedElsewhere;

    public string Id => AnalyzerId;
    public string DisplayName => "Source code (structural: Kotlin, Swift, PowerShell, Lua, ...; the Tree-sitter fallback)";
    public string Version => "1.1.0";
    /// <summary>Below the dedicated analyzers (100), above plain text (10); no file is claimed by both.</summary>
    public int Priority => 50;

    public bool CanAnalyze(SourceFileDescriptor file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (claimedElsewhere is not null && claimedElsewhere(file.RelativePath)) return false;
        if (SourceLanguages.ForPath(file.RelativePath) is { } language) return LanguageProfiles.For(language.Id) is not null;
        return SourceLanguages.IsExtensionlessScript(file.RelativePath);
    }

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(file);
        cancellationToken.ThrowIfCancellationRequested();
        var analysis = new DocumentAnalysis();
        var content = DocumentLines.WithoutBom(file.Content);
        var lines = TextUtilities.SplitLines(content);
        try
        {
            Analyze(context, file.RelativePath, content, lines, analysis, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            analysis.Diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning, "Code structure analysis failed: " + ex.Message, null, AnalyzerId));
            analysis.Entities.Clear();
            analysis.Relations.Clear();
            analysis.Sections.Clear();
            analysis.Title ??= System.IO.Path.GetFileName(file.RelativePath);
            analysis.Chunks = DocumentLines.ParagraphChunks(lines, DocumentLines.LastLine(lines), context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        }
        return Task.FromResult(analysis);
    }

    /// <summary>The language of a file: by name or extension, else by shebang.</summary>
    internal static SourceLanguage? LanguageOf(string relativePath, string content)
    {
        if (SourceLanguages.ForPath(relativePath) is { } byPath) return byPath;
        var end = content.IndexOf('\n', StringComparison.Ordinal);
        return SourceLanguages.ForShebang((end < 0 ? content : content[..end]).TrimEnd('\r'));
    }

    private static void Analyze(AnalysisContext context, string path, string content, string[] lines, DocumentAnalysis analysis, CancellationToken cancellationToken)
    {
        var fileName = System.IO.Path.GetFileName(path);
        var lastLine = DocumentLines.LastLine(lines);
        analysis.Title = fileName;
        var language = LanguageOf(path, content);
        var profile = language is null ? null : LanguageProfiles.For(language.Id);
        if (profile is null || string.IsNullOrWhiteSpace(content))
        {
            analysis.Chunks = string.IsNullOrWhiteSpace(content) ? [] : DocumentLines.ParagraphChunks(lines, lastLine, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
            return;
        }

        var blocks = new List<CodeDeclaration>();
        var scanContent = content;
        if (profile.Id is "vue" or "svelte") scanContent = ComponentScript(lines, blocks);
        var source = CodeScanner.Scan(scanContent, profile.Syntax);
        cancellationToken.ThrowIfCancellationRequested();

        var builder = new CodeKnowledgeBuilder(context, path, language!, profile, source, lines, lastLine, analysis);
        var declarations = CodeStructureParser.Parse(source, profile, 1, Math.Min(lastLine, source.LineCount), cancellationToken);
        builder.Build(declarations, blocks, cancellationToken);
    }

    /// <summary>
    /// Vue/Svelte single-file components: keeps only the lines of the &lt;script&gt; blocks for the code analysis (other lines
    /// become empty, so line numbers stay exact) and reports the template, script and style blocks as sections.
    /// </summary>
    internal static string ComponentScript(string[] lines, List<CodeDeclaration> blocks)
    {
        var result = new string[lines.Length];
        Array.Fill(result, "");
        string? open = null;
        var openLine = 0;
        var depth = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (open is null)
            {
                var tag = Regex.Match(trimmed, @"^<(?<tag>template|script|style)\b", RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase);
                if (!tag.Success) continue;
                open = tag.Groups["tag"].Value.ToLowerInvariant();
                openLine = i + 1;
                depth = 0;
                if (open == "template")
                {
                    // Nested <template> elements; the block may close on its own line (<template><div /></template>).
                    depth = Regex.Matches(trimmed, @"<template\b", RegexOptions.IgnoreCase).Count - Regex.Matches(trimmed, @"</template\s*>", RegexOptions.IgnoreCase).Count;
                    if (depth <= 0)
                    {
                        blocks.Add(Block(open, openLine, openLine, lines));
                        open = null;
                    }
                    continue;
                }
                var closesHere = trimmed.Contains("</" + open, StringComparison.OrdinalIgnoreCase);
                if (closesHere && open != "template")
                {
                    blocks.Add(Block(open, openLine, openLine, lines));
                    open = null;
                }
                continue;
            }
            if (open == "template")
            {
                depth += Regex.Matches(trimmed, @"<template\b", RegexOptions.IgnoreCase).Count;
                depth -= Regex.Matches(trimmed, @"</template\s*>", RegexOptions.IgnoreCase).Count;
                if (depth > 0) continue;
            }
            else if (!trimmed.StartsWith("</" + open, StringComparison.OrdinalIgnoreCase))
            {
                if (open == "script") result[i] = lines[i];
                continue;
            }
            blocks.Add(Block(open, openLine, i + 1, lines));
            open = null;
        }
        if (open is not null) blocks.Add(Block(open, openLine, lines.Length, lines));
        return string.Join('\n', result);

        static CodeDeclaration Block(string tag, int start, int end, string[] lines) => new()
        {
            Kind = "block", Name = tag, StartLine = start, DeclarationLine = start, EndLine = end, LeadingLine = start,
            Header = lines[start - 1].Trim(), HasBody = true,
        };
    }
}
