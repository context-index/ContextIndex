// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ContextIndex.Plugins.Signing;

/// <summary>A file of a plugin package: '/'-separated path relative to the package root, SHA-256 (lower-case hex) and size.</summary>
public sealed record PackageFileEntry(string Path, string Sha256, long SizeBytes);

/// <summary>Limits applied while reading a package (defaults suit plugin packages; the host may lower them).</summary>
public sealed record PackageLimits
{
    public static PackageLimits Default { get; } = new();
    /// <summary>Maximum number of entries (files and directories).</summary>
    public int MaxEntries { get; init; } = 1000;
    /// <summary>Maximum uncompressed size of one file.</summary>
    public long MaxFileBytes { get; init; } = 128L * 1024 * 1024;
    /// <summary>Maximum uncompressed size of all files.</summary>
    public long MaxTotalBytes { get; init; } = 512L * 1024 * 1024;
    /// <summary>Maximum ratio of uncompressed to compressed size for files above 1 MB (zip bombs).</summary>
    public int MaxCompressionRatio { get; init; } = 200;
}

/// <summary>A package that was rejected; the message explains why (meant for administrators and publishers).</summary>
public sealed class PluginPackageException(string message) : Exception(message);

/// <summary>The validated content of a package.</summary>
/// <param name="Files">Every file except the signature, ordered by path.</param>
/// <param name="Manifest">The bytes of <c>contextindex-plugin.json</c>.</param>
/// <param name="Signature">The bytes of the <c>signature</c> file, or null for unsigned packages.</param>
public sealed record PackageContents(IReadOnlyList<PackageFileEntry> Files, byte[] Manifest, byte[]? Signature)
{
    /// <summary>Path → SHA-256 of every file except the signature (what a signature covers).</summary>
    public IReadOnlyDictionary<string, string> Hashes => Files.ToDictionary(f => f.Path, f => f.Sha256, StringComparer.Ordinal);
}

/// <summary>
/// The ContextIndex plugin package format (<c>.cipkg</c>): a ZIP archive with the manifest <c>contextindex-plugin.json</c> at its
/// root, the plugin assemblies and their dependencies, optional resources and an optional publisher <c>signature</c>. Reading is
/// strict - anything that could escape the target directory or hide content is rejected, never "fixed": absolute paths, drive
/// letters, <c>..</c>/<c>.</c> segments, backslashes, colons (alternate data streams), control and reserved characters, Windows
/// device names, hidden files, symbolic links and other special entries, duplicates (case-insensitive), file types outside the
/// allow-list, too many or too large entries and suspicious compression ratios.
/// </summary>
public static class PluginPackageArchive
{
    public const string FileExtension = ".cipkg";
    public const string ManifestFileName = "contextindex-plugin.json";
    public const string SignatureFileName = "signature";
    public const int MaxPathLength = 240;
    public const int MaxSegmentLength = 128;
    public const int MaxDepth = 8;

    /// <summary>Allowed file extensions (assemblies, native libraries, symbols, JSON/XML/text resources).</summary>
    public static IReadOnlySet<string> AllowedExtensions { get; } =
        new HashSet<string>([".dll", ".so", ".dylib", ".pdb", ".json", ".xml", ".txt", ".md"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Allowed file names without an allowed extension.</summary>
    public static IReadOnlySet<string> AllowedNames { get; } = new HashSet<string>([SignatureFileName, "LICENSE", "NOTICE"], StringComparer.Ordinal);

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$",
        "COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³",
    };

    /// <summary>
    /// Validates a package and optionally extracts it into <paramref name="extractTo"/> (an empty directory). The returned hashes
    /// are computed from the bytes that were written. Throws <see cref="PluginPackageException"/> when the package is rejected.
    /// </summary>
    public static PackageContents Read(Stream package, string? extractTo = null, PackageLimits? limits = null)
    {
        limits ??= PackageLimits.Default;
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true, Encoding.UTF8);
        }
        catch (InvalidDataException ex)
        {
            throw new PluginPackageException("The file is not a valid ZIP archive: " + ex.Message);
        }
        using (archive)
        {
            if (archive.Entries.Count == 0) throw new PluginPackageException("The package is empty.");
            if (archive.Entries.Count > limits.MaxEntries) throw new PluginPackageException($"The package has more than {limits.MaxEntries} entries.");
            var root = extractTo is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(extractTo));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var files = new List<PackageFileEntry>();
            byte[]? manifest = null;
            byte[]? signature = null;
            long total = 0;
            foreach (var entry in archive.Entries)
            {
                var isDirectory = entry.FullName.EndsWith('/');
                var path = isDirectory ? entry.FullName[..^1] : entry.FullName;
                ValidatePath(path);
                CheckEntryType(entry, path);
                if (!seen.Add(path)) throw new PluginPackageException($"'{Display(path)}' occurs more than once (names are compared case-insensitively).");
                if (isDirectory)
                {
                    if (entry.Length != 0) throw new PluginPackageException($"The directory entry '{Display(path)}' has content.");
                    continue;
                }
                var name = path[(path.LastIndexOf('/') + 1)..];
                if (!AllowedNames.Contains(name) && !AllowedExtensions.Contains(Path.GetExtension(name)))
                    throw new PluginPackageException($"'{Display(path)}' has a file type that is not allowed in plugin packages (allowed: {string.Join(", ", AllowedExtensions.Order(StringComparer.Ordinal))}, {string.Join(", ", AllowedNames.Order(StringComparer.Ordinal))}).");
                if (name is SignatureFileName && path != SignatureFileName) throw new PluginPackageException("The signature file must be at the root of the package.");
                if (entry.IsEncrypted) throw new PluginPackageException($"'{Display(path)}' is encrypted; packages must not be encrypted.");
                if (entry.Length > limits.MaxFileBytes) throw new PluginPackageException($"'{Display(path)}' is larger than {limits.MaxFileBytes / (1024 * 1024)} MB.");
                if (entry.Length > 1024 * 1024 && entry.CompressedLength > 0 && entry.Length / entry.CompressedLength > limits.MaxCompressionRatio)
                    throw new PluginPackageException($"'{Display(path)}' has a suspicious compression ratio (more than {limits.MaxCompressionRatio}:1).");
                total += entry.Length;
                if (total > limits.MaxTotalBytes) throw new PluginPackageException($"The package expands to more than {limits.MaxTotalBytes / (1024 * 1024)} MB.");

                var (hash, size, small) = Copy(entry, path, root, limits, keep: path is ManifestFileName or SignatureFileName);
                if (path == ManifestFileName) manifest = small;
                if (path == SignatureFileName)
                {
                    signature = small;
                    continue;
                }
                files.Add(new PackageFileEntry(path, hash, size));
            }
            if (manifest is null)
                throw new PluginPackageException($"The package has no manifest: '{ManifestFileName}' must be at the root of the package.");
            return new PackageContents(files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList(), manifest, signature);
        }
    }

    /// <summary>The rules for a path inside a package (also used for paths in signatures). Throws <see cref="PluginPackageException"/>.</summary>
    public static void ValidatePath(string path)
    {
        if (string.IsNullOrEmpty(path)) throw new PluginPackageException("An entry has an empty name.");
        if (path.Length > MaxPathLength) throw new PluginPackageException($"'{Display(path)}' is longer than {MaxPathLength} characters.");
        if (path.Contains('\\', StringComparison.Ordinal)) throw new PluginPackageException($"'{Display(path)}' contains a backslash; package paths use '/'.");
        if (path.StartsWith('/')) throw new PluginPackageException($"'{Display(path)}' is an absolute path.");
        if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':') throw new PluginPackageException($"'{Display(path)}' starts with a drive letter.");
        foreach (var c in path)
        {
            if (char.IsControl(c) || c is ':' or '<' or '>' or '"' or '|' or '?' or '*' || char.GetUnicodeCategory(c) is System.Globalization.UnicodeCategory.Format)
                throw new PluginPackageException($"'{Display(path)}' contains a character that is not allowed in package paths.");
        }
        var segments = path.Split('/');
        if (segments.Length > MaxDepth) throw new PluginPackageException($"'{Display(path)}' is nested deeper than {MaxDepth} levels.");
        foreach (var segment in segments)
        {
            if (segment.Length == 0) throw new PluginPackageException($"'{Display(path)}' contains an empty path segment.");
            if (segment is "." or "..") throw new PluginPackageException($"'{Display(path)}' contains a relative path segment ('{segment}').");
            if (segment.Length > MaxSegmentLength) throw new PluginPackageException($"'{Display(path)}' has a name longer than {MaxSegmentLength} characters.");
            if (segment.StartsWith('.')) throw new PluginPackageException($"'{Display(path)}' is a hidden file or directory; hidden entries are not allowed.");
            if (segment.EndsWith('.') || segment.EndsWith(' ') || segment.StartsWith(' '))
                throw new PluginPackageException($"'{Display(path)}' has a name that starts with a space or ends with a dot or space.");
            var stem = segment.Split('.')[0].TrimEnd();
            if (ReservedNames.Contains(stem)) throw new PluginPackageException($"'{Display(path)}' uses the reserved device name '{stem}'.");
        }
    }

    private static void CheckEntryType(ZipArchiveEntry entry, string path)
    {
        // Unix mode in the upper 16 bits (made by Unix tools): only regular files and directories.
        var unixType = (entry.ExternalAttributes >> 16) & 0xF000;
        if (unixType == 0xA000) throw new PluginPackageException($"'{Display(path)}' is a symbolic link; links are not allowed in plugin packages.");
        if (unixType is not (0 or 0x8000 or 0x4000)) throw new PluginPackageException($"'{Display(path)}' is a special file (device, pipe or socket).");
        // MS-DOS attributes in the low byte: reparse points (junctions, links) are not allowed.
        if ((entry.ExternalAttributes & 0x400) != 0) throw new PluginPackageException($"'{Display(path)}' is a reparse point (link or junction).");
    }

    private static (string Hash, long Size, byte[]? Kept) Copy(ZipArchiveEntry entry, string path, string? root, PackageLimits limits, bool keep)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var kept = keep ? new MemoryStream() : null;
        FileStream? output = null;
        string? target = null;
        try
        {
            if (root is not null)
            {
                target = Path.GetFullPath(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)));
                if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new PluginPackageException($"'{Display(path)}' would be written outside the package directory.");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            }
            using var input = entry.Open();
            var buffer = new byte[81920];
            long size = 0;
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                size += read;
                // The declared size can lie: enforce the limits on the bytes actually produced.
                if (size > entry.Length || size > limits.MaxFileBytes)
                    throw new PluginPackageException($"'{Display(path)}' expands to more data than declared.");
                hash.AppendData(buffer, 0, read);
                output?.Write(buffer, 0, read);
                if (kept is not null)
                {
                    if (kept.Length + read > 1024 * 1024) throw new PluginPackageException($"'{Display(path)}' is larger than 1 MB.");
                    kept.Write(buffer, 0, read);
                }
            }
            if (size != entry.Length) throw new PluginPackageException($"'{Display(path)}' is truncated.");
            return (Convert.ToHexStringLower(hash.GetHashAndReset()), size, kept?.ToArray());
        }
        catch (InvalidDataException ex)
        {
            throw new PluginPackageException($"'{Display(path)}' cannot be decompressed: {ex.Message}");
        }
        catch (IOException ex) when (target is not null && ex is not PathTooLongException && File.Exists(target) && output is null)
        {
            throw new PluginPackageException($"'{Display(path)}' exists already.");
        }
        finally
        {
            output?.Dispose();
        }
    }

    /// <summary>Hashes the files of a package directory the way <see cref="Read"/> does (every file except the signature).</summary>
    public static IReadOnlyList<PackageFileEntry> HashDirectory(string directory)
    {
        var root = Path.GetFullPath(directory);
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };
        var files = new List<PackageFileEntry>();
        foreach (var file in Directory.EnumerateFiles(root, "*", options))
        {
            var info = new FileInfo(file);
            if (info.LinkTarget is not null || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new PluginPackageException($"'{Path.GetRelativePath(root, file)}' is a link; packages contain regular files only.");
            var relative = Path.GetRelativePath(root, file).Replace(Path.DirectorySeparatorChar, '/');
            ValidatePath(relative);
            if (relative == SignatureFileName) continue;
            files.Add(new PackageFileEntry(relative, Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))), info.Length));
        }
        return files.OrderBy(f => f.Path, StringComparer.Ordinal).ToList();
    }

    private static string Display(string path)
    {
        var clean = new string(path.Select(c => char.IsControl(c) ? '?' : c).ToArray());
        return clean.Length > 120 ? clean[..120] + "…" : clean;
    }
}
