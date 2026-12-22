// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Collections.Concurrent;
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Engine;
using ContextIndex.Engine.Analysis;
using ContextIndex.Engine.Analyzers.Pdf;
using ContextIndex.Engine.Sources;

namespace ContextIndex.Analyzers.Attachments;

/// <summary>
/// The PDF analyzer of the product (<c>attachment-pdf</c>): by default the PDF reader of ContextIndex Engine
/// (<c>ContextIndex.Engine.Analyzers.Pdf</c>, docs/design/ENGINE-ADOPTION.md, slice 1), which reads every file in a short-lived helper process
/// with limits for memory, time, pages and text, so a damaged or hostile file cannot end the host (a helper reads up to
/// <see cref="IndexedDocumentsPerHelper"/> indexed files one after the other, a chat upload always gets a new one); its pages become parts with the anchor
/// <c>page=N</c> like before. While <see cref="PdfReaderSelection.UseEngineReader"/> is off (settings, "Attachments") the previous in-process
/// reader (<see cref="PdfAttachmentAnalyzer"/>) reads indexed files instead, for one release; inputs of lower trust
/// (<see cref="PdfReaderSelection.UntrustedInput"/>: chat uploads) always use the engine's reader. The analyzer version follows the reader, so a
/// change reads every indexed PDF file again once.
/// </summary>
/// <param name="selection">The reader of the host; null: always the engine's reader (tests).</param>
public sealed class EnginePdfAnalyzer(PdfReaderSelection? selection = null) : AttachmentAnalyzerBase
{
    /// <summary>The engine's limits: PDF files with more pages or text are refused, never read in part (the product's limits are lower).</summary>
    private const int MinPages = 10_000;
    private const int MinTextCharacters = 8_000_000;

    /// <summary>
    /// Files one helper process reads one after the other while indexing folders (<see cref="PdfAnalyzerOptions.MaxDocumentsPerHelper"/>): the
    /// start of a process costs most of the time of a small file. The engine keeps its protections per file (a request number in every answer,
    /// a helper whose pipe is not clean, that crashes, runs out of time or memory is ended and only its file is refused) and ends a helper after
    /// <see cref="PdfAnalyzerOptions.MaxHelperLifetime"/> (5 minutes). The files of one folder index come from the same administrator.
    /// </summary>
    internal const int IndexedDocumentsPerHelper = 100;

    /// <summary>Inputs of lower trust (<see cref="PdfReaderSelection.UntrustedInput"/>: chat uploads): a new helper per file, never shared between users.</summary>
    internal const int UntrustedDocumentsPerHelper = 1;

    /// <summary>The files a helper process started now may read: one inside <see cref="PdfReaderSelection.UntrustedInput"/>, else <see cref="IndexedDocumentsPerHelper"/>.</summary>
    internal static int DocumentsPerHelper => PdfReaderSelection.InUntrustedInput ? UntrustedDocumentsPerHelper : IndexedDocumentsPerHelper;

    /// <summary>
    /// Set by <see cref="RunHelperIfRequested"/>: this executable, whose entry point reads a PDF file when it is started as the helper. Used only
    /// when the app does not run on an installed .NET host (self-contained, single file); otherwise the engine starts its own assembly with that
    /// host (builds, tests, and the command-line tool, which <c>dotnet contextindex.dll</c> starts).
    /// </summary>
    private static volatile PdfHelperCommand? helper;

    private readonly PdfAttachmentAnalyzer previous = new();

    /// <summary>
    /// One engine reader per set of limits (indexing and chat attachments, a changed time limit): each has its own pool of
    /// <see cref="PdfAnalyzerOptions.MaxHelpers"/> helper processes.
    /// </summary>
    // ponytail: one entry per distinct limit set, never evicted; the sets are few (settings values), a bounded cache if that ever changes.
    private readonly ConcurrentDictionary<PdfAnalyzerOptions, Lazy<IDocumentAnalyzer>> readers = new();

    public override string Id => AnalyzerIdPrefix + "pdf";
    public override string DisplayName => "PDF attachments";
    /// <summary>2.0.0: the engine's reader. The in-process reader keeps its own version, so a switch reads the indexed PDF files again.</summary>
    public override string Version => UsePrevious ? previous.Version : "2.0.0";
    protected override IReadOnlyCollection<string> Formats { get; } = ["pdf"];

    private bool UsePrevious => selection?.EngineReaderNow == false;

    /// <summary>
    /// The first call in <c>Main</c> of every executable that indexes or reads attachments (server, command line): when the engine started
    /// this executable as its PDF helper, the helper reads one file and the caller returns at once. Otherwise, in a self-contained or single-file
    /// app (no .NET host to start the engine's assembly with), later PDF files are read by helpers started from this executable.
    /// </summary>
    /// <param name="args">The arguments of <c>Main</c>.</param>
    /// <param name="program">The class of that <c>Main</c>. Only when its assembly started the process are helpers started from this
    /// executable: a test host that runs <c>Main</c> (WebApplicationFactory) must not start itself for every PDF file.</param>
    /// <returns>True when this process was a PDF helper and is done.</returns>
    public static bool RunHelperIfRequested(string[] args, Type program)
    {
        if (PdfHelper.RunIfRequested(args)) return true;
        if (System.Reflection.Assembly.GetEntryAssembly() == program.Assembly) helper ??= PdfHelperCommand.ThisApplication;
        return false;
    }

    protected override async Task<BinaryDocumentAnalysis> AnalyzeAttachmentAsync(AnalysisContext context, BinarySourceFile file, AttachmentFormat format,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        if (UsePrevious) return await previous.AnalyzeBinaryAsync(context, file, limits, cancellationToken);
        AnalyzedDocument document;
        try
        {
            await using var stream = await file.OpenAsync(cancellationToken);
            await using var content = SourceContent.FromStream(stream);
            document = await Reader(limits).AnalyzeAsync(DocumentKind.Pdf, content, cancellationToken);
        }
        catch (SourceReadException refused)
        {
            return refused.EngineMessage.Code == EngineMessageCodes.DocumentEncrypted
                ? BinaryDocumentAnalysis.Skip(BinarySkipReasons.Encrypted, "The PDF file is password-protected; its text cannot be read without the password.")
                // The engine's English text: its arguments are the format and limits, never content or names.
                : BinaryDocumentAnalysis.Skip(BinarySkipReasons.Unreadable, refused.EngineMessage.EnglishText);
        }
        catch (InvalidOperationException unavailable)
        {
            // No .NET host to start the helper with, and no entry point that runs it (RunHelperIfRequested was not called).
            return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Unreadable, "The PDF reader could not be started: " + unavailable.Message);
        }

        // The engine gives the pages that have text, each starting at its line; a blank line separates them.
        var lines = document.Text.Split('\n');
        var pages = document.Pages;
        var readable = Math.Min(pages.Count, limits.MaxParts);
        var builder = new AttachmentTextBuilder(limits.MaxTextCharacters);
        var diagnostics = new List<AnalysisDiagnostic>();
        var indexed = 0;
        for (var i = 0; i < readable && !builder.Full; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var anchor = new AttachmentAnchor(AttachmentAnchor.Page, pages[i].Number);
            builder.BeginPart(anchor, anchor.ToHeadingPath(), anchor.ToHeadingPath());
            if (builder.Full) break;
            var end = i + 1 < pages.Count ? pages[i + 1].Line - 1 : lines.Length;
            builder.AddParagraph(string.Join('\n', lines[(pages[i].Line - 1)..end]).TrimEnd('\n'));
            if (!builder.Full) indexed = i + 1;
        }
        if (builder.Full) diagnostics.Add(TextLimit("pages", indexed, pages.Count, limits.MaxTextCharacters));
        else if (pages.Count > readable) diagnostics.Add(PartLimit("pages", readable, pages.Count));
        if (pages.Count == 0)
            diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info,
                "The PDF file has no text layer (scanned pages): only its name is indexed; text recognition (OCR) is not available yet.", null, Id)
            { Reason = FileLimitReasons.Analyzer });
        // The engine reports neither the number of pages nor the author: "pages" is the last page with text.
        var lastPage = pages.Count == 0 ? 0 : pages[^1].Number;
        return Result(context, file, format, builder, document.Title, diagnostics, ("pages", lastPage.ToString(CultureInfo.InvariantCulture)));
    }

    private IDocumentAnalyzer Reader(BinaryAnalysisLimits limits)
    {
        var options = new PdfAnalyzerOptions
        {
            MaxPdfBytes = Math.Clamp(limits.MaxBytes, 1, Array.MaxLength),
            MaxPages = Math.Max(limits.MaxParts, MinPages),
            MaxTextCharacters = Math.Max(limits.MaxTextCharacters, MinTextCharacters),
            MaxReadTime = limits.Timeout,
            // Starting a helper process costs most of the time of a small file: more helpers on machines with more cores (engine default 2).
            MaxHelpers = Math.Clamp(Environment.ProcessorCount / 4, 2, 4),
            MaxDocumentsPerHelper = DocumentsPerHelper,
        };
        return readers.GetOrAdd(options, o => new Lazy<IDocumentAnalyzer>(() =>
        {
            try
            {
                return PdfAnalyzers.Create(o)[0];
            }
            catch (InvalidOperationException) when (helper is { } self)
            {
                // No installed .NET host (self-contained app): the helper is this executable.
                return PdfAnalyzers.Create(o with { Helper = self })[0];
            }
        })).Value;
    }
}
