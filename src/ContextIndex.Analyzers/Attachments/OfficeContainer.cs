// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using System.IO.Compression;
using ContextIndex.Core.Plugins;
using DocumentFormat.OpenXml.Packaging;

namespace ContextIndex.Analyzers.Attachments;

/// <summary>
/// Checks an Office Open XML file before it is opened: it must be a ZIP container within the limits (entries, total uncompressed size, the
/// compression ratio of large entries: zip-bomb protection; the sizes are read from the central directory without inflating anything), and the
/// Open XML SDK reads every part with a character limit. Password-protected Office files are not ZIP files but OLE compound files with an
/// encrypted package: they are skipped as <see cref="BinarySkipReasons.Encrypted"/>.
/// </summary>
internal static class OfficeContainer
{
    private static ReadOnlySpan<byte> ZipSignature => [0x50, 0x4B, 0x03, 0x04];
    private static ReadOnlySpan<byte> CompoundFileSignature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Null when the container may be opened; otherwise why the file is skipped.</summary>
    public static BinaryDocumentAnalysis? Check(Stream stream, string what, BinaryAnalysisLimits limits)
    {
        Span<byte> head = stackalloc byte[8];
        var read = stream.ReadAtLeast(head, 8, throwOnEndOfStream: false);
        stream.Position = 0;
        if (read >= 8 && head.SequenceEqual(CompoundFileSignature))
            return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Encrypted,
                $"The {what} file is password-protected (or a legacy binary Office file); its content cannot be read.");
        if (read < 4 || !head[..4].SequenceEqual(ZipSignature))
            return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Unreadable, $"The file is not a valid {what} file (not an Office Open XML container).");
        try
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
            if (zip.Entries.Count > limits.MaxArchiveEntries)
                return Bomb(what, $"it has {zip.Entries.Count.ToString("N0", CultureInfo.InvariantCulture)} entries (at most {limits.MaxArchiveEntries.ToString("N0", CultureInfo.InvariantCulture)})");
            long total = 0;
            foreach (var entry in zip.Entries)
            {
                total += entry.Length;
                if (total > limits.MaxUncompressedBytes)
                    return Bomb(what, $"its entries unpack to more than {Megabytes(limits.MaxUncompressedBytes)}");
                if (entry.Length > 1024 * 1024 && entry.CompressedLength > 0 && entry.Length / entry.CompressedLength > limits.MaxCompressionRatio)
                    return Bomb(what, $"the entry '{Shorten(entry.FullName)}' is compressed {(entry.Length / entry.CompressedLength).ToString("N0", CultureInfo.InvariantCulture)} : 1 " +
                                      $"(at most {limits.MaxCompressionRatio.ToString(CultureInfo.InvariantCulture)} : 1)");
            }
        }
        catch (InvalidDataException ex)
        {
            return BinaryDocumentAnalysis.Skip(BinarySkipReasons.Unreadable, $"The {what} file is damaged: {ex.Message}");
        }
        finally
        {
            stream.Position = 0;
        }
        return null;
    }

    /// <summary>Settings of the Open XML SDK: read-only, no auto-save, every XML part limited in characters (protects the XML parser too).</summary>
    public static OpenSettings Settings(BinaryAnalysisLimits limits) => new()
    {
        AutoSave = false,
        MaxCharactersInPart = Math.Clamp(limits.MaxUncompressedBytes, 1024 * 1024, 512L * 1024 * 1024),
    };

    private static BinaryDocumentAnalysis Bomb(string what, string detail) =>
        BinaryDocumentAnalysis.Skip(BinarySkipReasons.Unreadable, $"The {what} file was not opened because {detail}: a possible zip bomb.");

    private static string Megabytes(long bytes) => (bytes / (1024 * 1024)).ToString("N0", CultureInfo.InvariantCulture) + " MB";

    private static string Shorten(string value) => value.Length <= 80 ? value : value[..80] + "…";
}
