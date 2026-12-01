// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Projects;

namespace ContextIndex.Infrastructure.Connectors;

/// <summary>
/// Plain file-system enumeration (non-Git folders, or <see cref="GitMode.None"/>). Honors .gitignore files when
/// <see cref="SourceFolder.RespectGitIgnore"/> is set, skips symbolic links/reparse points and reports unreadable
/// directories as warnings (the pipeline then keeps previously indexed files instead of deleting them).
/// </summary>
public sealed class FileSystemConnector : ISourceConnector
{
    public string Id => "filesystem";
    public string DisplayName => "File system";
    public int Priority => 10;

    public bool CanHandle(SourceFolder folder) =>
        folder.GitMode is GitMode.None or GitMode.Auto or GitMode.WorkingTree && Directory.Exists(folder.Path);

    public Task<SourceSnapshot> ScanAsync(SourceFolder folder, SourceScanOptions options, CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(folder.Path);
        var entries = new List<SourceEntry>();
        var skipped = new List<SkippedSourceEntry>();
        var warnings = new List<string>();
        ScanLimits.Remember(folder, options);
        var ignore = new IgnoreMatcher(ignoreCase: OperatingSystem.IsWindows());
        var pending = new Stack<string>();
        pending.Push(root);
        var enumeration = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = false };
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();
            var relativeDirectory = Relative(root, directory);
            if (folder.RespectGitIgnore)
            {
                var gitignore = Path.Combine(directory, ".gitignore");
                if (File.Exists(gitignore))
                {
                    try { ignore.Add(File.ReadAllLines(gitignore), relativeDirectory); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { warnings.Add($"Cannot read {Relative(root, gitignore)}: {ex.Message}"); }
                }
            }
            string[] subdirectories;
            string[] files;
            try
            {
                subdirectories = Directory.GetDirectories(directory, "*", enumeration);
                files = Directory.GetFiles(directory, "*", enumeration);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Cannot read directory '{relativeDirectory}': {ex.Message}");
                continue;
            }
            foreach (var sub in subdirectories.OrderBy(s => s, StringComparer.Ordinal))
            {
                var rel = Relative(root, sub);
                var name = Path.GetFileName(sub);
                if (name is ".git" || options.IsDirectoryExcluded(rel) || ignore.IsIgnored(rel, isDirectory: true)) continue;
                pending.Push(sub);
            }
            foreach (var file in files)
            {
                var rel = Relative(root, file);
                if (!options.IsIncluded(rel) || ignore.IsIgnored(rel)) continue;
                FileInfo info;
                try { info = new FileInfo(file); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { warnings.Add($"Cannot stat '{rel}': {ex.Message}"); continue; }
                if (info.Length > options.MaxFileSizeBytes)
                {
                    skipped.Add(new SkippedSourceEntry(rel, info.Length, SkippedSourceEntry.TooLarge));
                    continue;
                }
                entries.Add(new SourceEntry(rel, info.Length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), null, false));
            }
        }
        // Oversized files are an intentional exclusion (not an incomplete scan): they are reported as skipped (the run records each), not as
        // warnings. Invalid .gitignore lines are skipped (reported as notices) instead of failing the scan on every run.
        return Task.FromResult(new SourceSnapshot(Git.GitRepositoryProbe.NotRepository, entries, warnings) { Notices = ignore.Errors.ToList(), Skipped = skipped });
    }

    public Task<byte[]> ReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken) =>
        ReadCheckedAsync(folder, entry.RelativePath, ScanLimits.For(folder), cancellationToken);

    public Task<Stream> OpenReadAsync(SourceFolder folder, SourceEntry entry, CancellationToken cancellationToken) =>
        Task.FromResult(OpenChecked(folder, entry.RelativePath, ScanLimits.For(folder)));

    /// <summary>
    /// Reads a scanned file and re-checks it at open time, on the open handle: the file actually opened must be the file at the expected
    /// place inside the source folder (no link or junction on the way; Windows, Linux and macOS compare the handle's final path with the
    /// folder's real path, other systems check the path again right after opening) and not larger than the size limit of the scan. A file
    /// replaced between the scan and the read is refused instead of read.
    /// </summary>
    internal static async Task<byte[]> ReadCheckedAsync(SourceFolder folder, string relativePath, long limitBytes, CancellationToken cancellationToken)
    {
        using var handle = OpenCheckedHandle(folder, relativePath, limitBytes, FileOptions.Asynchronous);
        var length = RandomAccess.GetLength(handle);
        var buffer = new byte[length];
        var read = 0;
        while (read < buffer.Length)
        {
            var count = await RandomAccess.ReadAsync(handle, buffer.AsMemory(read), read, cancellationToken);
            if (count == 0) break;
            read += count;
        }
        return read == buffer.Length ? buffer : buffer[..read];
    }

    /// <summary>
    /// Opens a scanned file as a read-only stream with the same checks as <see cref="ReadCheckedAsync"/> (large files are read in pieces;
    /// the stream owns the checked handle, so the file read is the file that was checked).
    /// </summary>
    internal static Stream OpenChecked(SourceFolder folder, string relativePath, long limitBytes)
    {
        var handle = OpenCheckedHandle(folder, relativePath, limitBytes, FileOptions.SequentialScan);
        try
        {
            return new FileStream(handle, FileAccess.Read, bufferSize: 1 << 16, isAsync: false);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static Microsoft.Win32.SafeHandles.SafeFileHandle OpenCheckedHandle(SourceFolder folder, string relativePath, long limitBytes, FileOptions options)
    {
        var path = SafeCombine(folder.Path, relativePath);
        var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, options);
        try
        {
            CheckOpened(folder, relativePath, handle, limitBytes);
            return handle;
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    private static void CheckOpened(SourceFolder folder, string relativePath, Microsoft.Win32.SafeHandles.SafeFileHandle handle, long limitBytes)
    {
        var root = SourcePathPolicy.Canonical(folder.Path) ?? Path.GetFullPath(folder.Path);
        var relative = relativePath.Replace('/', Path.DirectorySeparatorChar);
        if (OpenedFiles.FinalPath(handle) is { } opened && OpenedFiles.FinalDirectoryPath(root) is { } realRoot)
        {
            if (!OpenedFiles.IsExpectedFile(opened, realRoot, relativePath))
                throw new UnauthorizedAccessException($"'{relativePath}' changed into a link after the scan and is not read.");
        }
        else if (IsLinkOnPath(root, Path.GetFullPath(Path.Combine(root, relative))))
        {
            throw new UnauthorizedAccessException($"'{relativePath}' changed into a link after the scan and is not read.");
        }
        var length = RandomAccess.GetLength(handle);
        if (limitBytes > 0 && length > limitBytes) throw new IOException($"'{relativePath}' grew beyond the folder's size limit after the scan and is not read.");
    }

    /// <summary>True when the file or a folder between it and <paramref name="root"/> is a symbolic link, junction or other reparse point.</summary>
    private static bool IsLinkOnPath(string root, string file)
    {
        var rootLength = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length;
        for (FileSystemInfo? current = new FileInfo(file); current is not null; current = current is FileInfo f ? f.Directory : ((DirectoryInfo)current).Parent)
        {
            if (current.FullName.TrimEnd(Path.DirectorySeparatorChar).Length <= rootLength) return false;
            if (current.LinkTarget is not null || current.Attributes.HasFlag(FileAttributes.ReparsePoint)) return true;
        }
        return false;
    }

    internal static string Relative(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        return relative == "." ? "" : relative;
    }

    /// <summary>Combines a root and a relative path and rejects paths that escape the root.</summary>
    internal static string SafeCombine(string root, string relativePath)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!full.StartsWith(fullRoot, comparison)) throw new UnauthorizedAccessException("Path escapes the source folder.");
        return full;
    }
}
