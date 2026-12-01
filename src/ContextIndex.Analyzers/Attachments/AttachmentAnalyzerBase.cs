// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Attachments;

/// <summary>
/// Shared part of the built-in attachment analyzers (docs/ANALYZERS.md, "Attachments"): the applicability by extension, the attachment entity and
/// the conversion of the extracted text into the document's facts. The text method of <see cref="IContentAnalyzer"/> is never called for binary
/// files (the engine calls <see cref="AnalyzeBinaryAsync"/>); it returns nothing.
/// </summary>
public abstract class AttachmentAnalyzerBase : IBinaryContentAnalyzer
{
    public const string AnalyzerIdPrefix = "attachment-";

    public abstract string Id { get; }
    public abstract string DisplayName { get; }
    public abstract string Version { get; }
    public int Priority => 50;

    /// <summary>The format ids this analyzer reads (<see cref="AttachmentFormats"/>).</summary>
    protected abstract IReadOnlyCollection<string> Formats { get; }

    public bool CanAnalyze(SourceFileDescriptor file) => AttachmentFormats.ForPath(file.Extension) is { } format && Formats.Contains(format.Id);

    public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken) =>
        Task.FromResult(new DocumentAnalysis());

    public async Task<BinaryDocumentAnalysis> AnalyzeBinaryAsync(AnalysisContext context, BinarySourceFile file, BinaryAnalysisLimits limits,
        CancellationToken cancellationToken)
    {
        var format = AttachmentFormats.ForPath(file.Extension) ?? throw new NotSupportedException($"'{file.Extension}' is not an attachment format.");
        try
        {
            return await AnalyzeAttachmentAsync(context, file, format, limits, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A malformed or hostile file is a property of the file, not a failure of the analyzer: skipped with its reason.
            return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Unreadable, $"The {format.Id.ToUpperInvariant()} file could not be read: {Describe(ex)}");
        }
    }

    protected abstract Task<BinaryDocumentAnalysis> AnalyzeAttachmentAsync(AnalysisContext context, BinarySourceFile file, AttachmentFormat format,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken);

    /// <summary>The attachment entity of a file with its format, media type, size and the given properties.</summary>
    protected static ExtractedEntity AttachmentEntity(AnalysisContext context, BinarySourceFile file, AttachmentFormat format, int endLine,
        params (string Key, string? Value)[] properties) => new()
    {
        Key = EntityKey.Attachment(context.SourceName, file.RelativePath),
        Kind = EntityKinds.Attachment,
        Name = file.FileName,
        QualifiedName = context.SourceName + "/" + file.RelativePath,
        StartLine = 1,
        EndLine = Math.Max(1, endLine),
        Certainty = Certainty.Verified,
        Properties = AttachmentProperties.Of([("format", format.Id), ("mediaType", format.MediaType), ("type", format.Type),
            ("sizeBytes", file.SizeBytes.ToString(CultureInfo.InvariantCulture)), .. properties]),
    };

    /// <summary>Assembles the result from the text builder: title, sections, chunks, the attachment and its parts.</summary>
    private protected static BinaryDocumentAnalysis Result(AnalysisContext context, BinarySourceFile file, AttachmentFormat format, AttachmentTextBuilder builder,
        string? title, IReadOnlyList<AnalysisDiagnostic> diagnostics, params (string Key, string? Value)[] properties)
    {
        var attachmentKey = EntityKey.Attachment(context.SourceName, file.RelativePath);
        var (text, sections, chunks, parts) = builder.Build(attachmentKey, Certainty.Verified, context.ChunkTargetCharacters, context.ChunkMaxCharacters);
        var analysis = new DocumentAnalysis
        {
            Title = string.IsNullOrWhiteSpace(title) ? null : Shorten(title.Trim(), 300),
            Chunks = chunks,
        };
        analysis.Sections.AddRange(sections);
        var lineCount = text.Length == 0 ? 1 : text.Count(c => c == '\n') + 1;
        analysis.Entities.Add(AttachmentEntity(context, file, format, lineCount,
            [("title", title), ("parts", builder.PartCount.ToString(CultureInfo.InvariantCulture)), ("partKind", format.PartKind), .. properties]));
        analysis.Entities.AddRange(parts);
        analysis.Diagnostics.AddRange(diagnostics);
        analysis.Metadata["attachmentFormat"] = format.Id;
        return new BinaryDocumentAnalysis { Analysis = analysis, Text = text };
    }

    /// <summary>The limit diagnostic of a file whose text did not fit (indexed in part, never silently).</summary>
    protected AnalysisDiagnostic TextLimit(string what, int indexed, int total, int maxCharacters) => new(DiagnosticSeverity.Warning,
        $"Only the first {indexed.ToString("N0", CultureInfo.InvariantCulture)} of {total.ToString("N0", CultureInfo.InvariantCulture)} {what} were indexed " +
        $"(the text of an attachment is limited to {maxCharacters.ToString("N0", CultureInfo.InvariantCulture)} characters).", null, Id)
    { Reason = FileLimitReasons.Analyzer };

    /// <summary>The limit diagnostic of a file with more parts than <see cref="BinaryAnalysisLimits.MaxParts"/>.</summary>
    protected AnalysisDiagnostic PartLimit(string what, int indexed, int total) => new(DiagnosticSeverity.Warning,
        $"Only the first {indexed.ToString("N0", CultureInfo.InvariantCulture)} of {total.ToString("N0", CultureInfo.InvariantCulture)} {what} were indexed " +
        "(the limit of parts per attachment).", null, Id)
    { Reason = FileLimitReasons.Analyzer };

    internal static string Shorten(string value, int max) => value.Length <= max ? value : value[..max];

    private static string Describe(Exception ex)
    {
        var message = ex.Message.ReplaceLineEndings(" ").Trim();
        if (message.Length > 300) message = message[..300] + "…";
        return message.Length == 0 ? ex.GetType().Name : message;
    }
}
