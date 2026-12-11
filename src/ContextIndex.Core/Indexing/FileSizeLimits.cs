// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;

namespace ContextIndex.Core.Indexing;

/// <summary>
/// The maximum size of a file that is indexed: a source folder's override, else the project's, else the server default
/// (<see cref="Settings.SystemSettings.MaxFileSizeKb"/>); every value is in KB, 1 KB to <see cref="CeilingKb"/>.
/// <para>Files up to <see cref="StreamingThresholdBytes"/> are read whole and analyzed by every analyzer; larger files are read as a stream
/// in pieces (memory stays bounded whatever their size) and chunked at the structure their format has (Markdown headings, JSON values by
/// JSON Pointer, XML elements, YAML keys, CSV rows, top-level code blocks), with size-based chunks as the fallback. Binary files are excluded
/// by their content (type detection), never by their size.</para>
/// <para>The default of 256 MB covers large handbooks, exported evidence and generated data files with room to spare while keeping a single
/// accidental dump (a database export, a log archive of gigabytes) out of the index until someone raises the limit for it; above
/// <see cref="WarningKb"/> the settings warn about indexing time, disk space and embedding cost. The ceiling of 4 GB is what one
/// knowledge database row set can still hold comfortably on SQLite and PostgreSQL (about 2.5 times the text size on disk).</para>
/// </summary>
public static class FileSizeLimits
{
    /// <summary>Server default: 256 MB.</summary>
    public const int DefaultKb = 256 * 1024;
    /// <summary>The previous default (2 MB). A folder that still has it never chose it: it inherits the new limits (upgrade).</summary>
    public const int LegacyDefaultKb = 2048;
    /// <summary>Absolute ceiling: 4 GB.</summary>
    public const int CeilingKb = 4 * 1024 * 1024;
    /// <summary>Limits above 50 MB are allowed and warned about (indexing time, disk space, embedding cost).</summary>
    public const int WarningKb = 50 * 1024;
    public const int MinKb = 1;
    /// <summary>A source folder's <see cref="Projects.SourceFolder.MaxFileSizeKb"/> of 0: the project's limit, else the server default.</summary>
    public const int Inherit = 0;
    /// <summary>Files above 16 MB are read as a stream and chunked in pieces (bounded memory); smaller files are read whole.</summary>
    public const long StreamingThresholdBytes = 16L * 1024 * 1024;

    public static bool IsValidKb(int kb) => kb is >= MinKb and <= CeilingKb;

    /// <summary>The effective limit in KB: the folder's override, else the project's, else the server default (clamped to the ceiling).</summary>
    public static int ResolveKb(int folderKb, int? projectKb, int systemKb) =>
        Math.Clamp(folderKb > 0 ? folderKb : projectKb is > 0 ? projectKb.Value : systemKb > 0 ? systemKb : DefaultKb, MinKb, CeilingKb);

    public static long ResolveBytes(int folderKb, int? projectKb, int systemKb) => ResolveKb(folderKb, projectKb, systemKb) * 1024L;

    /// <summary>Where the effective limit comes from: "folder", "project" or "server".</summary>
    public static string SourceOf(int folderKb, int? projectKb) => folderKb > 0 ? "folder" : projectKb is > 0 ? "project" : "server";

    /// <summary>A limit that covers a file of <paramref name="sizeBytes"/>: the next power of two in MB (at least 1 MB), at most the ceiling.</summary>
    public static int SuggestKbFor(long sizeBytes)
    {
        var mb = Math.Max(1L, (sizeBytes + 1024L * 1024 - 1) / (1024L * 1024));
        var power = 1L;
        while (power < mb) power *= 2;
        return (int)Math.Min(CeilingKb, power * 1024);
    }

    /// <summary>True when a file of this size lies beyond the ceiling: no limit can include it.</summary>
    public static bool BeyondCeiling(long sizeBytes) => sizeBytes > CeilingKb * 1024L;

    /// <summary>"256 MB", "2 MB", "1.5 GB", "512 KB" (invariant; for logs, audit entries and diagnostics).</summary>
    public static string Format(int kb) => kb switch
    {
        >= 1024 * 1024 when kb % (1024 * 1024) == 0 => (kb / (1024 * 1024)).ToString(CultureInfo.InvariantCulture) + " GB",
        >= 1024 * 1024 => (kb / (1024.0 * 1024)).ToString("0.#", CultureInfo.InvariantCulture) + " GB",
        >= 1024 when kb % 1024 == 0 => (kb / 1024).ToString(CultureInfo.InvariantCulture) + " MB",
        >= 1024 => (kb / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB",
        _ => kb.ToString(CultureInfo.InvariantCulture) + " KB",
    };

    public static string FormatBytes(long bytes) => bytes switch
    {
        >= 1024L * 1024 * 1024 => (bytes / (1024.0 * 1024 * 1024)).ToString("0.#", CultureInfo.InvariantCulture) + " GB",
        >= 1024L * 1024 => (bytes / (1024.0 * 1024)).ToString("0.#", CultureInfo.InvariantCulture) + " MB",
        >= 1024 => (bytes / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " KB",
        _ => bytes.ToString(CultureInfo.InvariantCulture) + " B",
    };
}

/// <summary>
/// Why a file was skipped or not indexed completely (<see cref="IndexDiagnostic.Reason"/>). Every such file is recorded as a diagnostic of its
/// run (never silently): the run page and the project's quality tab list them, and a file skipped for its size offers to raise the limit.
/// </summary>
public static class FileLimitReasons
{
    /// <summary>Skipped: larger than the effective maximum file size.</summary>
    public const string Size = "size";
    /// <summary>Skipped: binary content (type detection).</summary>
    public const string Binary = "binary";
    /// <summary>Skipped: generated file (generator marker in its first lines).</summary>
    public const string Generated = "generated";
    /// <summary>Skipped: the text could not be decoded.</summary>
    public const string Encoding = "encoding";
    /// <summary>Indexed with a limit of an analyzer (structure recorded only in part, symbols not extracted from a streamed file).</summary>
    public const string Analyzer = "analyzer";
    /// <summary>Indexed; chunks beyond the per-file embedding limit are keyword-only.</summary>
    public const string Embedding = "embedding";
    /// <summary>Indexed completely as a large file (read as a stream, larger than 16 MB): listed so large files and their cost are visible.</summary>
    public const string Streamed = "streamed";
    /// <summary>Skipped: a password-protected or encrypted attachment (PDF, Office).</summary>
    public const string Encrypted = Plugins.BinarySkipReasons.Encrypted;
    /// <summary>Skipped: a malformed attachment, a suspicious container (zip bomb) or an extraction that did not finish in time.</summary>
    public const string Unreadable = Plugins.BinarySkipReasons.Unreadable;
    /// <summary>Skipped: larger than the maximum size of its attachment type (settings, "Attachments").</summary>
    public const string AttachmentSize = "attachment-size";

    public static IReadOnlyList<string> All { get; } = [Size, Binary, Generated, Encoding, Analyzer, Embedding, Streamed, Encrypted, Unreadable, AttachmentSize];

    /// <summary>Reasons for which the file is not in the index at all.</summary>
    public static bool IsSkip(string? reason) => reason is Size or Binary or Generated or Encoding or Encrypted or Unreadable or AttachmentSize;
}
