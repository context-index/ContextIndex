// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace ContextIndex.Analyzers.Attachments;

/// <summary>
/// The text of PDF files, page by page (PdfPig, Apache-2.0, pure managed code): every page is a part with the anchor <c>page=N</c>, its text in
/// reading order (right-to-left lines in logical order, see <see cref="RightToLeftText"/>). The file is read from its stream page by page (only one page's content at a time is extracted); password-protected files are
/// skipped (<see cref="BinarySkipReasons.Encrypted"/>), malformed files are skipped as unreadable. Pages without a text layer (scans) keep their
/// header line only; text recognition is not part of this analyzer.
/// <para>The previous reader of <see cref="EnginePdfAnalyzer"/>, which reads with the engine's reader in a helper process unless the
/// setting <c>AttachmentPdfEngineReader</c> is off (kept for one release, then removed; never for chat uploads).</para>
/// </summary>
public sealed class PdfAttachmentAnalyzer : AttachmentAnalyzerBase
{
    public override string Id => AnalyzerIdPrefix + "pdf";
    public override string DisplayName => "PDF attachments";
    /// <summary>1.2.0: a right-to-left line whose words already stand in reading order (for example Word's own PDF export) keeps its word
    /// order. A new version has indexed PDF files analyzed again.</summary>
    public override string Version => "1.2.0";
    protected override IReadOnlyCollection<string> Formats { get; } = ["pdf"];

    protected override async Task<BinaryDocumentAnalysis> AnalyzeAttachmentAsync(AnalysisContext context, BinarySourceFile file, AttachmentFormat format,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        await using var stream = await file.OpenAsync(cancellationToken);
        if (!LooksLikePdf(stream)) return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Unreadable, "The file is not a PDF document (no %PDF header).");
        stream.Position = 0;
        PdfDocument document;
        try
        {
            document = PdfDocument.Open(stream, new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true, ClipPaths = false });
        }
        catch (PdfDocumentEncryptedException)
        {
            return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Encrypted, "The PDF file is password-protected; its text cannot be read without the password.");
        }
        using (document)
        {
            var pages = document.NumberOfPages;
            var readable = Math.Min(pages, limits.MaxParts);
            var builder = new AttachmentTextBuilder(limits.MaxTextCharacters);
            var diagnostics = new List<AnalysisDiagnostic>();
            var failedPages = 0;
            var indexedPages = 0;
            for (var number = 1; number <= readable; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var anchor = new AttachmentAnchor(AttachmentAnchor.Page, number);
                builder.BeginPart(anchor, anchor.ToHeadingPath(), anchor.ToHeadingPath());
                if (builder.Full) break;
                string text;
                try
                {
                    var page = document.GetPage(number);
                    text = ContentOrderTextExtractor.GetText(page, new ContentOrderTextExtractor.Options { ReplaceWhitespaceWithSpace = true, SeparateParagraphsWithDoubleNewline = true });
                    text = RightToLeftText.ToLogical(text, page.Letters);
                }
                catch (PdfDocumentEncryptedException)
                {
                    return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Encrypted, "The PDF file is encrypted; its text cannot be read.");
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    // One damaged page does not lose the others.
                    failedPages++;
                    if (failedPages > 50 && failedPages > number / 2)
                        return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Unreadable, $"The PDF file is damaged: {failedPages} of its first {number} pages could not be read.");
                    continue;
                }
                builder.AddParagraph(text);
                if (builder.Full) break;
                indexedPages = number;
            }
            if (!builder.Full) indexedPages = readable;
            if (builder.Full) diagnostics.Add(TextLimit("pages", indexedPages, pages, limits.MaxTextCharacters));
            else if (pages > readable) diagnostics.Add(PartLimit("pages", readable, pages));
            if (failedPages > 0)
                diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Warning,
                    $"{failedPages.ToString("N0", CultureInfo.InvariantCulture)} page(s) of the PDF file could not be read and are not indexed.", null, Id)
                { Reason = FileLimitReasons.Analyzer });
            if (builder.ContentCharacters == 0 && pages > 0)
                diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info,
                    "The PDF file has no text layer (scanned pages): only its name and page structure are indexed; text recognition (OCR) is not available yet.", null, Id)
                { Reason = FileLimitReasons.Analyzer });
            var info = document.Information;
            return Result(context, file, format, builder, Clean(info?.Title), diagnostics,
                ("author", Clean(info?.Author)), ("subject", Clean(info?.Subject)), ("pages", pages.ToString(CultureInfo.InvariantCulture)),
                ("pdfVersion", document.Version.ToString("0.0", CultureInfo.InvariantCulture)));
        }
    }

    /// <summary>The <c>%PDF-</c> signature within the first 1024 bytes (PDF readers accept leading garbage there).</summary>
    private static bool LooksLikePdf(Stream stream)
    {
        Span<byte> head = stackalloc byte[1024];
        var read = 0;
        while (read < head.Length)
        {
            var n = stream.Read(head[read..]);
            if (n == 0) break;
            read += n;
        }
        return head[..read].IndexOf("%PDF-"u8) >= 0;
    }

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = AttachmentTextBuilder.Normalize(value).Replace('\n', ' ').Trim();
        return trimmed.Length == 0 ? null : Shorten(trimmed, 300);
    }
}
