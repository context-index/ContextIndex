// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Modules.Indexing.FileSelection;

namespace ContextIndex.Modules.Indexing.Coordination;

/// <summary>
/// Which file-system notifications of a watched folder can mean a change of the index. A path says little about what it is: a folder has no
/// extension, and neither do Git's own files, so "no extension" must not count as "maybe indexed" (<c>obj</c>, <c>bin/Debug</c> and
/// <c>nested/.git/index</c> did, and every build, Git command or listing of the folder indexed the project).
/// </summary>
internal static class WatchedPaths
{
    /// <summary>Folders on disk whose changes are watched (not Git refs and not folders synced by the client agent).</summary>
    public static bool Watches(SourceFolder folder) =>
        folder.Enabled && folder.GitMode is (GitMode.Auto or GitMode.WorkingTree or GitMode.None);

    /// <summary>
    /// True when the notification can mean a change of an indexed file: an indexed file itself, or a folder that appeared, was moved or
    /// disappeared (its files are not reported one by one). A renamed path is asked twice: the old one as deleted, the new one as created.
    /// </summary>
    public static bool MayChangeIndex(string root, string fullPath, WatcherChangeTypes change, FileFilter filter)
    {
        var relative = Path.GetRelativePath(root, fullPath).Replace('\\', '/');
        if (relative == "." || $"/{relative}/".Contains("/.git/", StringComparison.Ordinal)) return false;
        if (filter.IsIncluded(relative)) return true;
        // A changed folder only says that something in it changed, which is reported on its own.
        if (change == WatcherChangeTypes.Changed || filter.IsDirectoryExcluded(relative)) return false;
        if (Directory.Exists(fullPath)) return true;
        // Gone: it was a folder or a file that is not indexed. Names with an extension are taken for files (editors' temporary files).
        return change == WatcherChangeTypes.Deleted && !Path.HasExtension(relative);
    }
}
