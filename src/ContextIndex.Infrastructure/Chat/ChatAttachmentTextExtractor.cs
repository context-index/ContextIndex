// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Chat.Attachments;
using ContextIndex.Modules.Indexing.Analysis;

namespace ContextIndex.Infrastructure.Chat;

/// <summary>
/// The text of a chat attachment, read like an attachment of a source folder: the same analyzers (PDF, Word, PowerPoint, Excel) and the same
/// installed text recognition, with smaller limits.
/// </summary>
public sealed class ChatAttachmentTextExtractor(AnalyzerRegistry analyzers) : IChatAttachmentTextExtractor
{
    private static readonly BinaryAnalysisLimits Limits = new()
    {
        MaxTextCharacters = 400_000, MaxParts = 500, MaxUncompressedBytes = 200L * 1024 * 1024, MaxArchiveEntries = 5_000, MaxCells = 200_000,
        Timeout = TimeSpan.FromSeconds(30),
    };

    public async Task<string?> ExtractAsync(string mediaType, byte[] content, CancellationToken cancellationToken)
    {
        if (mediaType == "text/plain") return Encoding.UTF8.GetString(content).TrimStart('\uFEFF');
        if (AttachmentFormats.All.FirstOrDefault(f => f.MediaType == mediaType) is not { } format) return null;
        var file = new BinarySourceFile
        {
            RelativePath = "attachment" + format.Extensions[0], Extension = format.Extensions[0], SizeBytes = content.Length,
            SourceKind = SourceKind.Documentation,
            OpenAsync = _ => Task.FromResult<Stream>(new MemoryStream(content, writable: false)),
        };
        var context = new AnalysisContext { ProjectId = "chat", SourceName = "chat", SourceKind = file.SourceKind, DocumentKey = "document:" + file.RelativePath };
        // Fresh circuit breakers: a broken upload never counts against the analyzers of an indexing run or of the next upload.
        using var breakers = analyzers.BeginRun();
        // An upload is an input of lower trust: PDF files (in a helper process) and Office files are always read by the engine's readers, whatever the settings.
        using var untrusted = PdfReaderSelection.UntrustedInput();
        if (analyzers.BinaryAnalyzerFor(file.Descriptor) is not { } analyzer) return null;
        var (primary, _, _) = await analyzers.AnalyzeBinaryAsync(analyzer, context, file, Limits, cancellationToken);
        if (primary is null || primary.Skipped) return null;
        var text = new StringBuilder(primary.Text);
        foreach (var contributor in analyzers.TextContributorsFor(file.Descriptor))
        {
            var (contribution, _) = await analyzers.ContributeTextAsync(contributor, context, file, primary, Limits, cancellationToken);
            foreach (var region in contribution?.Regions.Take(10_000) ?? [])
                if (text.Length < Limits.MaxTextCharacters) text.Append('\n').Append(region.Text);
        }
        return text.Length == 0 ? null : text.ToString();
    }
}
