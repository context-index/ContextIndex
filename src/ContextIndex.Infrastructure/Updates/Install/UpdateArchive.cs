// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Formats.Tar;
using System.IO.Compression;

namespace ContextIndex.Infrastructure.Updates.Install;

/// <summary>
/// Extracts a verified release archive (<c>contextindex-&lt;version&gt;-&lt;rid&gt;.zip|.tar.gz</c>) into a new folder, without its top
/// folder. Defensive although the archive's SHA-256 was verified: every entry must stay inside the target (no absolute paths, no
/// <c>..</c>), links and devices are refused, set-user-ID bits and write access for others are dropped, and the number of entries and the extracted size are bounded
/// (a compressed archive cannot expand without limit). The target is written as <c>&lt;target&gt;.partial</c> and renamed when complete.
/// </summary>
public static class UpdateArchive
{
    public const int MaxEntries = 100_000;
    public const long MaxExtractedBytes = 8L * 1024 * 1024 * 1024;

    /// <summary>The top folder of a release archive (<c>contextindex-&lt;version&gt;-&lt;rid&gt;</c>).</summary>
    public static string TopFolder(string version, string runtimeIdentifier) => $"contextindex-{version}-{runtimeIdentifier}";

    public static async Task ExtractAsync(string archive, string target, string topFolder, CancellationToken cancellationToken)
    {
        if (Directory.Exists(target) || File.Exists(target)) throw new IOException($"The folder {target} exists already.");
        var partial = target + ".partial";
        if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true);
        Directory.CreateDirectory(partial);
        try
        {
            if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) await ExtractZipAsync(archive, partial, topFolder, cancellationToken);
            else if (archive.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)) await ExtractTarGzAsync(archive, partial, topFolder, cancellationToken);
            else throw new InvalidDataException($"Unsupported archive type: {Path.GetFileName(archive)}.");
            Directory.Move(partial, target);
        }
        catch
        {
            TryDelete(partial);
            throw;
        }
    }

    /// <summary>The path below the top folder, validated; null for the top folder itself. Throws for entries outside it.</summary>
    public static string? RelativePath(string entryName, string topFolder)
    {
        var name = entryName.Replace('\\', '/');
        while (name.StartsWith("./", StringComparison.Ordinal)) name = name[2..];
        if (name.Length == 0 || name.StartsWith('/') || name.Contains(':', StringComparison.Ordinal) || name.Contains('\0', StringComparison.Ordinal))
            throw new InvalidDataException($"The archive contains an invalid entry name '{Printable(entryName)}'.");
        var parts = name.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !string.Equals(parts[0], topFolder, StringComparison.Ordinal))
            throw new InvalidDataException($"The archive entry '{Printable(entryName)}' is not inside the folder {topFolder}.");
        if (parts.Any(p => p is "." or ".."))
            throw new InvalidDataException($"The archive entry '{Printable(entryName)}' leaves its folder.");
        return parts.Length == 1 ? null : string.Join(Path.DirectorySeparatorChar, parts.Skip(1));
    }

    private static string Destination(string root, string relative)
    {
        var full = Path.GetFullPath(Path.Combine(root, relative));
        var prefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException($"The archive entry '{relative}' leaves its folder.");
        return full;
    }

    private static async Task ExtractZipAsync(string archive, string root, string topFolder, CancellationToken cancellationToken)
    {
        using var zip = ZipFile.OpenRead(archive);
        if (zip.Entries.Count > MaxEntries) throw new InvalidDataException($"The archive has more than {MaxEntries} entries.");
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\');
            var relative = RelativePath(entry.FullName, topFolder);
            if (relative is null) continue;
            var destination = Destination(root, relative);
            if (directory)
            {
                Directory.CreateDirectory(destination);
                continue;
            }
            // Unix permission bits of zip entries made on Unix (the upper 16 bits): a link is refused.
            var unixMode = (entry.ExternalAttributes >> 16) & 0xF000;
            if (unixMode == 0xA000) throw new InvalidDataException($"The archive contains a symbolic link ({relative}).");
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await using var source = entry.Open();
            total = await CopyBoundedAsync(source, destination, total, cancellationToken);
        }
    }

    private static async Task ExtractTarGzAsync(string archive, string root, string topFolder, CancellationToken cancellationToken)
    {
        await using var file = File.OpenRead(archive);
        await using var gzip = new GZipStream(file, CompressionMode.Decompress);
        await using var reader = new TarReader(gzip);
        long total = 0;
        var count = 0;
        while (await reader.GetNextEntryAsync(copyData: false, cancellationToken) is { } entry)
        {
            if (++count > MaxEntries) throw new InvalidDataException($"The archive has more than {MaxEntries} entries.");
            if (entry.EntryType is TarEntryType.GlobalExtendedAttributes or TarEntryType.ExtendedAttributes) continue;
            var relative = RelativePath(entry.Name, topFolder);
            if (relative is null) continue;
            var destination = Destination(root, relative);
            switch (entry.EntryType)
            {
                case TarEntryType.Directory:
                    Directory.CreateDirectory(destination);
                    break;
                case TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile:
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    if (entry.DataStream is { } data) total = await CopyBoundedAsync(data, destination, total, cancellationToken);
                    else await File.WriteAllBytesAsync(destination, [], cancellationToken);
                    if (!OperatingSystem.IsWindows())
                        File.SetUnixFileMode(destination, entry.Mode & (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                                                       UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                                                                       UnixFileMode.OtherRead | UnixFileMode.OtherExecute));
                    break;
                default:
                    throw new InvalidDataException($"The archive contains an entry of type {entry.EntryType} ({relative}); only files and folders are accepted.");
            }
        }
    }

    private static async Task<long> CopyBoundedAsync(Stream source, string destination, long total, CancellationToken cancellationToken)
    {
        await using var target = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
        var buffer = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > MaxExtractedBytes) throw new InvalidDataException($"The archive expands to more than {MaxExtractedBytes / (1024 * 1024)} MB.");
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        return total;
    }

    private static string Printable(string value) => new(value.Take(200).Select(c => char.IsControl(c) ? '?' : c).ToArray());

    internal static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a leftover .partial folder is removed by the next preparation.
        }
    }
}
