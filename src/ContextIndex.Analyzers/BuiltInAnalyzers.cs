// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Analyzers.Code;
using ContextIndex.Analyzers.Code.TreeSitter;
using ContextIndex.Analyzers.CSharp;
using ContextIndex.Analyzers.Dart;
using ContextIndex.Analyzers.Html;
using ContextIndex.Analyzers.Mermaid;
using ContextIndex.Analyzers.Markdown;
using ContextIndex.Analyzers.Sql;
using ContextIndex.Analyzers.Text;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers;

/// <summary>Catalog of the built-in analyzers. Hosts register these instances like plugins.</summary>
public static class BuiltInAnalyzers
{
    /// <summary>The analyzers of file contents: source text, documentation and attachments.</summary>
    /// <param name="pdfReader">Which reader the PDF analyzer uses (<see cref="Attachments.EnginePdfAnalyzer"/>; null: a selection of its own, the engine's reader).</param>
    /// <param name="officeReader">Which reader the Word, PowerPoint and Excel analyzers use (<see cref="Attachments.EngineOfficeAnalyzer"/>; null: the engine's reader).</param>
    public static IReadOnlyList<IContentAnalyzer> ContentAnalyzers(Core.Indexing.PdfReaderSelection? pdfReader = null,
        Core.Indexing.OfficeReaderSelection? officeReader = null) =>
    [
        new MarkdownAnalyzer(),
        new PlainTextAnalyzer(),
        new SqlAnalyzer(),
        new DartAnalyzer(),
        new CSharpFileAnalyzer(),
        new HtmlAnalyzer(),
        new MermaidFileAnalyzer(),
        // Tree-sitter languages whose grammar loads here are analyzed by the Tree-sitter analyzer, all others (and those files on a platform
        // without the native library) by the structural analyzer.
        new TreeSitterCodeAnalyzer(),
        new GenericCodeAnalyzer(TreeSitterCodeAnalyzer.Claims),
        new ConfigFileAnalyzer(),
        // Attachments (binary files: the engine hands them over as bytes, docs/ANALYZERS.md, "Attachments").
        new Attachments.EnginePdfAnalyzer(pdfReader ?? new Core.Indexing.PdfReaderSelection()),
        new Attachments.EngineWordAnalyzer(officeReader),
        new Attachments.EnginePowerPointAnalyzer(officeReader),
        new Attachments.EngineExcelAnalyzer(officeReader),
        new Attachments.ImageAttachmentAnalyzer(),
    ];

    public static IReadOnlyList<ICorpusAnalyzer> CorpusAnalyzers() =>
        [new CSharpCorpusAnalyzer(), new Manifests.BuildManifestAnalyzer(), new TreeSitterCallGraphAnalyzer()];

    public static IReadOnlyList<IDiagramParser> DiagramParsers() => [new MermaidDiagramParser()];

    public static IReadOnlyList<IFragmentLanguageAnalyzer> FragmentAnalyzers() =>
    [
        new SqlFragmentAnalyzer(),
        new HtmlFragmentAnalyzer(),
    ];
}

/// <summary>Analyzes fenced SQL blocks in documentation (documented DDL, procedures, triggers).</summary>
public sealed class SqlFragmentAnalyzer : IFragmentLanguageAnalyzer
{
    public string Id => "sql-fragment";

    public bool CanAnalyzeFragment(string language) => SqlFragment.IsSqlLanguage(language);

    public Task<DocumentAnalysis> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, CancellationToken cancellationToken) =>
        Task.FromResult(SqlFragment.Analyze(context, content, firstLine));
}

public static class BuiltInAnalyzerRegistration
{
    /// <summary>Registers all built-in analyzers, diagram parsers and fragment analyzers.</summary>
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddBuiltInAnalyzers(this Microsoft.Extensions.DependencyInjection.IServiceCollection services)
    {
        // The settings store sets the PDF and Office readers of this host (SystemSettings.AttachmentPdfEngineReader, AttachmentOfficeEngineReader).
        var pdfReader = new Core.Indexing.PdfReaderSelection();
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, pdfReader);
        var officeReader = new Core.Indexing.OfficeReaderSelection();
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, officeReader);
        foreach (var analyzer in BuiltInAnalyzers.ContentAnalyzers(pdfReader, officeReader)) Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, analyzer);
        foreach (var analyzer in BuiltInAnalyzers.CorpusAnalyzers()) Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, analyzer);
        foreach (var parser in BuiltInAnalyzers.DiagramParsers()) Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, parser);
        foreach (var analyzer in BuiltInAnalyzers.FragmentAnalyzers()) Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, analyzer);
        return services;
    }
}

/// <summary>Analyzes raw HTML blocks embedded in documentation (diagram markup, relationship tables).</summary>
public sealed class HtmlFragmentAnalyzer : IFragmentLanguageAnalyzer
{
    private readonly HtmlAnalyzer analyzer = new();

    public string Id => "html-fragment";

    public bool CanAnalyzeFragment(string language) => language is "html" or "htm" or "svg";

    public async Task<DocumentAnalysis> AnalyzeFragmentAsync(AnalysisContext context, string language, string content, int firstLine, CancellationToken cancellationToken)
    {
        // Pad with empty lines so line numbers stay relative to the host document.
        var padded = new string('\n', Math.Max(0, firstLine - 1)) + content;
        // The host document's path (lowercase, as in its key), so relative image and file references resolve against its folder.
        var body = EntityKey.DocumentBody(context.DocumentKey);
        var prefix = EntityKey.Normalize(context.SourceName) + "/";
        var host = body.StartsWith(prefix, StringComparison.Ordinal) ? body[prefix.Length..] : "fragment.html";
        var analysis = await analyzer.AnalyzeAsync(context, new SourceFile(host, ".html", padded, context.SourceKind), cancellationToken);
        var result = new DocumentAnalysis();
        // Keep only diagram/relationship facts; headings and chunks belong to the host document.
        result.Entities.AddRange(analysis.Entities.Where(e => e.Kind != EntityKinds.Section));
        result.Relations.AddRange(analysis.Relations);
        result.Diagnostics.AddRange(analysis.Diagnostics);
        return result;
    }
}
