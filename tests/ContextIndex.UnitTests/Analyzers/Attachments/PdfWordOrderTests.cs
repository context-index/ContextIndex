// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Analyzers.Attachments;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Tests.Shared;

namespace ContextIndex.UnitTests.Analyzers.Attachments;

/// <summary>
/// Right-to-left text of a PDF written as a word processor places it (<see cref="AttachmentFixtures.WordOrderPdf"/>; reported for Word, beta.7):
/// every word already stands where it is read, only the glyphs of a right-to-left word are drawn backwards. Unlike a line printed to PDF whole
/// (<see cref="PdfRightToLeftTests"/>), putting the whole line into logical order would move every word to the wrong place; only each word's own
/// glyphs are put back in order. The engine's reader (<see cref="EnginePdfAnalyzer"/>) does not yet read this convention: see
/// docs/design/ENGINE-ADOPTION.md.
/// </summary>
public class PdfWordOrderTests
{
    private static async Task<string> ExtractAsync(string line)
    {
        var bytes = AttachmentFixtures.WordOrderPdf([line]);
        var context = new AnalysisContext
        {
            ProjectId = "p", SourceName = "docs", SourceKind = SourceKind.Documentation, DocumentKey = EntityKey.Document("docs", "a.pdf"),
            FactCertainty = Certainty.Documented,
        };
        var file = new BinarySourceFile
        {
            RelativePath = "a.pdf", Extension = ".pdf", SizeBytes = bytes.Length, SourceKind = SourceKind.Documentation,
            OpenAsync = _ => Task.FromResult<Stream>(new MemoryStream(bytes, writable: false)),
        };
        var result = await new PdfAttachmentAnalyzer().AnalyzeBinaryAsync(context, file, new BinaryAnalysisLimits(), TestContext.Current.CancellationToken);
        Assert.False(result.Skipped);
        return Assert.Single(result.Text.Split('\n').Skip(1), l => l.Length > 0);
    }

    [Theory]
    [InlineData("يحفظ الخادم سجل الطلبات اليومية.")]
    [InlineData("يصل التقرير رقم 12 من Billing API إلى المدير في عام 2026.")]
    [InlineData("الخصم 20% على نسخة Windows 11 بسعر 3.14 دولار.")]
    [InlineData("השרת שומר את רשימת ההזמנות משנת 2026.")]
    [InlineData("گزارش فروش هر هفته برای مدیر فرستاده می شود.")]
    public async Task A_line_whose_words_already_stand_in_reading_order_keeps_its_word_order(string line) =>
        Assert.Equal(line, await ExtractAsync(line));
}
