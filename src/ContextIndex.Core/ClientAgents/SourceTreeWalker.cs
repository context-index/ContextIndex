// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Text;

namespace ContextIndex.Core.ClientAgents;

/// <summary>What <see cref="SourceTreeWalker.Walk"/> enumerates and skips.</summary>
public sealed class SourceTreeWalkOptions
{
    /// <summary>True when a file (relative, '/'-separated) is selected, e.g. <see cref="FileSelectionRules.IsIncluded"/>.</summary>
    public required Func<string, bool> IsIncluded { get; init; }

    /// <summary>Directories (relative, '/'-separated) that are skipped entirely.</summary>
    public Func<string, bool> IsDirectoryExcluded { get; init; } = _ => false;

    /// <summary>Whether the <c>.gitignore</c> files of the tree (at any depth) exclude files and directories.</summary>
    public bool RespectGitIgnore { get; init; } = true;

    /// <summary>Selected files larger than this are not listed but reported in <see cref="SourceTreeWalkResult.Skipped"/>.</summary>
    public long MaxFileSizeBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Whether .gitignore patterns match case-insensitively; default: on Windows.</summary>
    public bool? IgnoreCase { get; init; }

    /// <summary>
    /// Optional extra check of a selected file that is not too large: a reason (for example <c>placeholder</c> for cloud files that are not
    /// on the disk) reports it in <see cref="SourceTreeWalkResult.Skipped"/> instead of listing it; null lists it. The server's indexing
    /// sets none.
    /// </summary>
    public Func<string, FileInfo, string?>? SkipReason { get; init; }
}

/// <summary>The result of <see cref="SourceTreeWalker.Walk"/>.</summary>
/// <param name="Entries">The listed files, without a change token.</param>
/// <param name="Skipped">Selected files that were not listed (too large, or a <see cref="SourceTreeWalkOptions.SkipReason"/>).</param>
/// <param name="Warnings">Directories or files that could not be read: the walk is incomplete.</param>
/// <param name="Notices">Problems that do not make the walk incomplete (invalid .gitignore lines that were ignored).</param>
public sealed record SourceTreeWalkResult(
    IReadOnlyList<SourceEntry> Entries,
    IReadOnlyList<SkippedSourceEntry> Skipped,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Notices);

/// <summary>
/// Enumerates the files of a folder on the local disk the way the server indexes a plain folder: nested <c>.gitignore</c> files (when
/// respected), never <c>.git/</c>, never through symbolic links, junctions or other reparse points, excluded directories are not entered,
/// and oversized files are reported instead of listed. Unreadable directories become warnings. Shared by the file-system connector and the
/// client agent, so both see the same files.
/// </summary>
public static class SourceTreeWalker
{
    public static SourceTreeWalkResult Walk(string rootPath, SourceTreeWalkOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(rootPath);
        ArgumentNullException.ThrowIfNull(options);
        var root = Path.GetFullPath(rootPath);
        var entries = new List<SourceEntry>();
        var skipped = new List<SkippedSourceEntry>();
        var warnings = new List<string>();
        var ignore = new IgnoreMatcher(ignoreCase: options.IgnoreCase ?? OperatingSystem.IsWindows());
        var pending = new Stack<string>();
        pending.Push(root);
        var enumeration = new EnumerationOptions { IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = false };
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();
            var relativeDirectory = Relative(root, directory);
            if (options.RespectGitIgnore)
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
                var length = info.Length;
                if (length > options.MaxFileSizeBytes)
                {
                    skipped.Add(new SkippedSourceEntry(rel, length, SkippedSourceEntry.TooLarge));
                    continue;
                }
                if (options.SkipReason?.Invoke(rel, info) is { } reason)
                {
                    skipped.Add(new SkippedSourceEntry(rel, length, reason));
                    continue;
                }
                entries.Add(new SourceEntry(rel, length, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero), null, false));
            }
        }
        // Oversized files are an intentional exclusion (not an incomplete walk): they are reported as skipped, not as warnings. Invalid
        // .gitignore lines are skipped (reported as notices) instead of failing the walk.
        return new SourceTreeWalkResult(entries, skipped, warnings, ignore.Errors.ToList());
    }

    /// <summary>The '/'-separated path of <paramref name="path"/> below <paramref name="root"/> ("" for the root itself).</summary>
    public static string Relative(string root, string path)
    {
        var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
        return relative == "." ? "" : relative;
    }
}
