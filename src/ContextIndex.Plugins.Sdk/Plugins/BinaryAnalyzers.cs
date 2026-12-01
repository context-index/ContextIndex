// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;

namespace ContextIndex.Core.Plugins;

/// <summary>
/// A file whose content is binary (PDF, Word, PowerPoint, Excel, images), handed to an <see cref="IBinaryContentAnalyzer"/>. The engine never
/// decodes it as text; the analyzer reads it through <see cref="OpenAsync"/> (a read-only, seekable stream, a new view per call that the caller
/// disposes). Analyzers must never write to the original source.
/// </summary>
public sealed class BinarySourceFile
{
    public required string RelativePath { get; init; }
    /// <summary>Lowercase extension with the dot, e.g. <c>.pdf</c>.</summary>
    public required string Extension { get; init; }
    public required long SizeBytes { get; init; }
    public required SourceKind SourceKind { get; init; }
    /// <summary>Opens the file: a read-only, seekable stream positioned at the start. Each call returns a new view; dispose it.</summary>
    public required Func<CancellationToken, Task<Stream>> OpenAsync { get; init; }

    public string FileName => System.IO.Path.GetFileName(RelativePath);
    public SourceFileDescriptor Descriptor => new(RelativePath, Extension, SizeBytes, SourceKind);
}

/// <summary>
/// Limits an <see cref="IBinaryContentAnalyzer"/> must respect so that a malformed, hostile or huge file never exhausts memory or time: the
/// engine also enforces the time limit from outside (the analyzer is abandoned when it does not stop).
/// </summary>
public sealed record BinaryAnalysisLimits
{
    /// <summary>The largest file of this type that is analyzed (bytes); larger files are skipped by the engine before the analyzer runs.</summary>
    public long MaxBytes { get; init; } = 100L * 1024 * 1024;
    /// <summary>Characters of extracted text at most; the rest of the file is not indexed (reported as a limit of the analyzer).</summary>
    public int MaxTextCharacters { get; init; } = 8_000_000;
    /// <summary>Pages, slides or sheets read at most.</summary>
    public int MaxParts { get; init; } = 5_000;
    /// <summary>Office files are ZIP containers: the sum of their entries' uncompressed sizes at most (zip-bomb protection).</summary>
    public long MaxUncompressedBytes { get; init; } = 1024L * 1024 * 1024;
    /// <summary>Entries of a ZIP container at most.</summary>
    public int MaxArchiveEntries { get; init; } = 20_000;
    /// <summary>The largest ratio of uncompressed to compressed size of one entry above 1 MB (zip-bomb protection).</summary>
    public int MaxCompressionRatio { get; init; } = 200;
    /// <summary>Spreadsheet cells read at most (all sheets together).</summary>
    public int MaxCells { get; init; } = 2_000_000;
    /// <summary>Time the analysis of one file may take; the engine stops waiting after it and records the file as unreadable.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(120);
}

/// <summary>
/// Result of an <see cref="IBinaryContentAnalyzer"/>: the facts (<see cref="Analysis"/>: title, sections per page, slide or sheet, chunks, the
/// attachment entity and its parts) and the extracted text they refer to by line, which becomes the document's indexed content. A file that
/// cannot be indexed (password-protected, malformed) is reported with <see cref="SkipReason"/> instead: the engine records it as a skipped file
/// with its reason, like files over the size limit, and keeps nothing of it in the index.
/// </summary>
public sealed class BinaryDocumentAnalysis
{
    public DocumentAnalysis Analysis { get; init; } = new();
    /// <summary>The extracted text, one part (page, slide, sheet) after the other; line numbers of sections, chunks and entities refer to it.</summary>
    public string Text { get; init; } = "";
    /// <summary>Why the file is not indexed (<see cref="BinarySkipReasons"/>), or null.</summary>
    public string? SkipReason { get; init; }
    /// <summary>The message of the skip, shown with the file on the run page and the project's quality tab.</summary>
    public string? SkipMessage { get; init; }

    public bool Skipped => SkipReason is not null;

    public static BinaryDocumentAnalysis Skip(string reason, string message) => new() { SkipReason = reason, SkipMessage = message };
}

/// <summary>Why a binary file is not indexed (the engine's file limit reasons of the same names).</summary>
public static class BinarySkipReasons
{
    /// <summary>Password-protected or encrypted: its content cannot be read without the password.</summary>
    public const string Encrypted = "encrypted";
    /// <summary>Malformed, truncated, a suspicious container (zip bomb) or the analysis did not finish in time.</summary>
    public const string Unreadable = "unreadable";
}

/// <summary>
/// A content analyzer for binary files (registered like every <see cref="IContentAnalyzer"/>, built-in or by a plugin): when an analyzer of this
/// kind applies to a file, the engine does not decode the file as text but calls <see cref="AnalyzeBinaryAsync"/> with the file's bytes. The
/// text method <see cref="IContentAnalyzer.AnalyzeAsync"/> is not called for such files. Implementations must be thread-safe, side-effect free,
/// must not access the network, must respect <see cref="BinaryAnalysisLimits"/> and should report malformed or protected files as skipped
/// (<see cref="BinaryDocumentAnalysis.Skip"/>) rather than throw; exceptions and time-outs are isolated by the engine.
/// </summary>
public interface IBinaryContentAnalyzer : IContentAnalyzer
{
    Task<BinaryDocumentAnalysis> AnalyzeBinaryAsync(AnalysisContext context, BinarySourceFile file, BinaryAnalysisLimits limits, CancellationToken cancellationToken);
}

/// <summary>
/// Where a passage of an attachment is: a page (PDF), a slide (PowerPoint) or a sheet (Excel). Binary analyzers give each chunk the heading
/// path <see cref="ToHeadingPath"/> (<c>Page 3</c>, <c>Slide 4 › Title</c>, <c>Sheet Revenue</c>), so search results and chat sources carry their
/// anchor without another lookup (<see cref="FromHeadingPath"/>).
/// </summary>
/// <param name="Kind"><c>page</c>, <c>slide</c> or <c>sheet</c>.</param>
/// <param name="Number">1-based page or slide number, or the sheet's position.</param>
/// <param name="Name">Sheet name or slide title, if any.</param>
public sealed record AttachmentAnchor(string Kind, int Number, string? Name = null)
{
    public const string Page = "page";
    public const string Slide = "slide";
    public const string Sheet = "sheet";

    /// <summary>The heading path of the part's chunks (stable text: parsed by <see cref="FromHeadingPath"/>; not translated).</summary>
    public string ToHeadingPath() => Kind switch
    {
        Page => "Page " + Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Slide => "Slide " + Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + (string.IsNullOrWhiteSpace(Name) ? "" : " › " + Name),
        _ => "Sheet " + (string.IsNullOrWhiteSpace(Name) ? Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : Name),
    };

    /// <summary>The URL fragment of the part: <c>page=3</c> (PDF open parameters, understood by browser PDF viewers), <c>slide=4</c>, <c>sheet=2</c>.</summary>
    public string ToFragment() => Kind + "=" + Number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The anchor of a chunk's heading path written by <see cref="ToHeadingPath"/>; null for other heading paths.</summary>
    public static AttachmentAnchor? FromHeadingPath(string? headingPath, IReadOnlyList<string>? sheetNames = null)
    {
        if (string.IsNullOrWhiteSpace(headingPath)) return null;
        if (headingPath.StartsWith("Page ", StringComparison.Ordinal))
        {
            // "Page 3", also "Page 3 · Recognized text" (text a contributor added to the page).
            var digits = headingPath.AsSpan(5);
            var length = 0;
            while (length < digits.Length && char.IsAsciiDigit(digits[length])) length++;
            if (length > 0 && int.TryParse(digits[..length], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var page) && page > 0)
                return new AttachmentAnchor(Page, page);
        }
        if (headingPath.StartsWith("Slide ", StringComparison.Ordinal))
        {
            var rest = headingPath.AsSpan(6);
            var end = rest.IndexOf(' ');
            var digits = end < 0 ? rest : rest[..end];
            if (int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var slide) && slide > 0)
            {
                var title = end < 0 ? null : rest[end..].TrimStart().TrimStart('›').Trim().ToString();
                return new AttachmentAnchor(Slide, slide, string.IsNullOrEmpty(title) ? null : title);
            }
        }
        if (headingPath.StartsWith("Sheet ", StringComparison.Ordinal) && headingPath.Length > 6)
        {
            var name = headingPath[6..];
            var position = sheetNames is null ? -1 : IndexOf(sheetNames, name);
            if (position >= 0) return new AttachmentAnchor(Sheet, position + 1, name);
            return int.TryParse(name, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number > 0
                ? new AttachmentAnchor(Sheet, number)
                : new AttachmentAnchor(Sheet, 0, name);
        }
        return null;
    }

    private static int IndexOf(IReadOnlyList<string> names, string name)
    {
        for (var i = 0; i < names.Count; i++)
            if (string.Equals(names[i], name, StringComparison.Ordinal)) return i;
        return -1;
    }
}

/// <summary>
/// Adds text to attachments that the built-in analyzers index without it (the extension point of text recognition, e.g. an OCR plugin): registered
/// like every <see cref="IContentAnalyzer"/> (<c>AddContentAnalyzer</c>), it applies to the formats its <see cref="IContentAnalyzer.CanAnalyze"/>
/// accepts (images, scanned PDF pages). After the attachment's own analyzer (<see cref="IBinaryContentAnalyzer"/>) the engine calls
/// <see cref="ContributeAsync"/> with the file's bytes and the primary result; the returned regions are appended to the document's text as parts of
/// their own (heading path <c>Page 3 · Recognized text</c>, or <c>Recognized text</c> for an image), chunked, embedded and searchable like the
/// rest, with their page and region anchors. Contributors run isolated (time limit, circuit breaker, one call at a time for plugins); a failure
/// keeps the primary result. Their id and version are part of the file's fingerprint: installing or updating one indexes the files again.
/// </summary>
public interface IAttachmentTextContributor : IContentAnalyzer
{
    /// <summary>The text found in the file, or null for none. <paramref name="primary"/> is the attachment analyzer's result (read-only).</summary>
    Task<AttachmentTextContribution?> ContributeAsync(AnalysisContext context, BinarySourceFile file, BinaryDocumentAnalysis primary,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken);
}

/// <summary>Text a contributor found in an attachment.</summary>
public sealed class AttachmentTextContribution
{
    /// <summary>What produced the text, shown with it (e.g. <c>ocr</c>, <c>caption</c>); lowercase.</summary>
    public string Kind { get; init; } = "ocr";
    /// <summary>The regions in reading order (at most 10,000 are used).</summary>
    public List<AttachmentTextRegion> Regions { get; } = [];
}

/// <summary>A piece of recognized text with where it is.</summary>
/// <param name="Text">The text (line breaks are kept).</param>
/// <param name="Page">1-based page of a PDF file (null for images).</param>
/// <param name="Region">Where on the page or image, as <c>x,y,width,height</c> in fractions of 0-1 (null: the whole page or image).</param>
/// <param name="Confidence">0-1, if the recognizer reports it.</param>
public sealed record AttachmentTextRegion(string Text, int? Page = null, string? Region = null, double? Confidence = null);
