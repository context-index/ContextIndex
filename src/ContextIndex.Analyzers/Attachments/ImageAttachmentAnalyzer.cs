// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;

namespace ContextIndex.Analyzers.Attachments;

/// <summary>
/// Images (PNG, JPEG, GIF, WebP, BMP): registered as attachments with their file name, size, format and dimensions (read from the file header;
/// the pixels are never decoded). The indexed text is a short description (the file name in words, the format and size), so an image is found
/// by its name; the documents that show it add their alt texts and captions as <c>embeds</c> relations. Text recognition (OCR) and captions come
/// later.
/// </summary>
public sealed class ImageAttachmentAnalyzer : AttachmentAnalyzerBase
{
    public override string Id => AnalyzerIdPrefix + "image";
    public override string DisplayName => "Image attachments";
    public override string Version => "1.0.0";
    protected override IReadOnlyCollection<string> Formats { get; } = ["png", "jpeg", "gif", "webp", "bmp"];

    protected override async Task<BinaryDocumentAnalysis> AnalyzeAttachmentAsync(AnalysisContext context, BinarySourceFile file, AttachmentFormat format,
        BinaryAnalysisLimits limits, CancellationToken cancellationToken)
    {
        byte[] head;
        await using (var stream = await file.OpenAsync(cancellationToken))
        {
            head = new byte[(int)Math.Min(stream.Length, 256 * 1024)];
            await stream.ReadExactlyAsync(head, cancellationToken);
        }
        var size = ImageHeaders.Read(head);
        if (size is null) return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Unreadable, $"The file is not a valid {format.Id.ToUpperInvariant()} image (unknown header).");
        var (detected, width, height) = size.Value;
        var title = DocumentTitleOf(file.FileName);
        var builder = new AttachmentTextBuilder(limits.MaxTextCharacters);
        builder.AddParagraph(title);
        builder.AddParagraph($"Image {file.FileName}: {detected.ToUpperInvariant()}, {width.ToString(CultureInfo.InvariantCulture)} × {height.ToString(CultureInfo.InvariantCulture)} pixels, " +
                             FileSizeLimits.FormatBytes(file.SizeBytes) + ".");
        var diagnostics = new List<AnalysisDiagnostic>();
        if (!string.Equals(detected, format.Id, StringComparison.Ordinal))
            diagnostics.Add(new AnalysisDiagnostic(DiagnosticSeverity.Info, $"The file is a {detected.ToUpperInvariant()} image despite its extension.", null, Id));
        return Result(context, file, format, builder, title, diagnostics,
            ("width", width.ToString(CultureInfo.InvariantCulture)), ("height", height.ToString(CultureInfo.InvariantCulture)), ("detectedFormat", detected));
    }

    /// <summary>The file name in words: <c>order-flow_v2.png</c> → <c>order flow v2</c>.</summary>
    internal static string DocumentTitleOf(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var sb = new StringBuilder(name.Length);
        foreach (var c in name) sb.Append(c is '-' or '_' or '.' ? ' ' : c);
        var words = string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return words.Length == 0 ? fileName : words;
    }
}

/// <summary>Image dimensions from the first bytes of PNG, JPEG, GIF, WebP and BMP files (no pixel decoding, no library).</summary>
internal static class ImageHeaders
{
    public static (string Format, int Width, int Height)? Read(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 24 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }) && data.Slice(12, 4).SequenceEqual("IHDR"u8))
            return Valid("png", BinaryPrimitives.ReadInt32BigEndian(data[16..]), BinaryPrimitives.ReadInt32BigEndian(data[20..]));
        if (data.Length >= 10 && (data[..6].SequenceEqual("GIF87a"u8) || data[..6].SequenceEqual("GIF89a"u8)))
            return Valid("gif", BinaryPrimitives.ReadUInt16LittleEndian(data[6..]), BinaryPrimitives.ReadUInt16LittleEndian(data[8..]));
        if (data.Length >= 26 && data[0] == (byte)'B' && data[1] == (byte)'M')
            return Valid("bmp", BinaryPrimitives.ReadInt32LittleEndian(data[18..]), Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(data[22..])));
        if (data.Length >= 30 && data[..4].SequenceEqual("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8)) return WebP(data);
        if (data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8) return Jpeg(data);
        return null;
    }

    private static (string, int, int)? Valid(string format, long width, long height) =>
        width is > 0 and <= 1_000_000 && height is > 0 and <= 1_000_000 ? (format, (int)width, (int)height) : null;

    private static (string, int, int)? WebP(ReadOnlySpan<byte> data)
    {
        var chunk = data.Slice(12, 4);
        if (chunk.SequenceEqual("VP8X"u8))
            return Valid("webp", 1 + (data[24] | data[25] << 8 | data[26] << 16), 1 + (data[27] | data[28] << 8 | data[29] << 16));
        if (chunk.SequenceEqual("VP8 "u8) && data.Length >= 30)
            return Valid("webp", BinaryPrimitives.ReadUInt16LittleEndian(data[26..]) & 0x3FFF, BinaryPrimitives.ReadUInt16LittleEndian(data[28..]) & 0x3FFF);
        if (chunk.SequenceEqual("VP8L"u8) && data.Length >= 25 && data[20] == 0x2F)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[21..]);
            return Valid("webp", 1 + (int)(bits & 0x3FFF), 1 + (int)((bits >> 14) & 0x3FFF));
        }
        return null;
    }

    /// <summary>The first start-of-frame marker (SOF0-SOF15 except DHT, JPG and DAC) carries the height and width.</summary>
    private static (string, int, int)? Jpeg(ReadOnlySpan<byte> data)
    {
        var i = 2;
        while (i + 9 < data.Length)
        {
            if (data[i] != 0xFF) { i++; continue; }
            var marker = data[i + 1];
            if (marker is 0xFF) { i++; continue; }
            if (marker is 0xD8 or 0x01 || marker is >= 0xD0 and <= 0xD7) { i += 2; continue; }
            if (marker is 0xD9 or 0xDA) return null;
            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(i + 2)..]);
            if (length < 2) return null;
            if (marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC))
                return Valid("jpeg", BinaryPrimitives.ReadUInt16BigEndian(data[(i + 7)..]), BinaryPrimitives.ReadUInt16BigEndian(data[(i + 5)..]));
            i += 2 + length;
        }
        return null;
    }
}
