// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.Modules.Projects;

/// <summary>A warning that several folders of one project read different worktrees/branches of the same Git repository.</summary>
public sealed record WorktreeMixingWarning(string CommonGitDirectory, IReadOnlyList<string> Folders, IReadOnlyList<string> Branches, string Message);

/// <summary>
/// Detects worktree mixing (GIT-09): two or more folders of one project resolve to the same Git common directory but
/// to different working trees or branches. Whether this is allowed is the <see cref="WorktreeMixingGuard"/> policy: when allowed
/// (the default in Local mode) each document keeps its branch and commit and search can
/// filter by branch, but results combine branches, so it is surfaced as a warning; Central mode blocks it by default.
/// Folders inside the same working tree on the same branch (e.g. <c>docs/</c> and <c>src/</c>) are not mixing.
/// </summary>
public static class WorktreeMixing
{
    public static IReadOnlyList<WorktreeMixingWarning> Detect(IEnumerable<(string Folder, SourceRevision Revision)> folders)
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var warnings = new List<WorktreeMixingWarning>();
        var groups = folders
            .Where(f => f.Revision.IsGitRepository && !string.IsNullOrEmpty(f.Revision.CommonGitDirectory))
            .GroupBy(f => Normalize(f.Revision.CommonGitDirectory!), comparer)
            .OrderBy(g => g.Key, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var checkouts = group
                .Select(f => (f.Folder, Root: Normalize(f.Revision.RepositoryRoot ?? ""), Branch: f.Revision.Branch ?? "(unknown)"))
                .ToList();
            var distinct = checkouts.Select(c => (c.Root, c.Branch)).Distinct(new CheckoutComparer(comparer)).Count();
            if (distinct < 2) continue;
            var ordered = checkouts.OrderBy(c => c.Folder, StringComparer.Ordinal).ToList();
            var description = string.Join(", ", ordered.Select(c => $"'{c.Folder}' (branch {c.Branch}, {c.Root})"));
            warnings.Add(new WorktreeMixingWarning(group.Key, ordered.Select(c => c.Folder).ToList(),
                ordered.Select(c => c.Branch).Distinct(StringComparer.Ordinal).ToList(),
                $"Folders {description} are different worktrees or branches of the same Git repository ({group.Key}). " +
                "Their documents are mixed in this project; use the branch filter when searching, or split the folders into separate projects."));
        }
        return warnings;
    }

    private static string Normalize(string path) => path.Replace('\\', '/').TrimEnd('/');

    private sealed class CheckoutComparer(StringComparer paths) : IEqualityComparer<(string Root, string Branch)>
    {
        public bool Equals((string Root, string Branch) x, (string Root, string Branch) y) =>
            paths.Equals(x.Root, y.Root) && string.Equals(x.Branch, y.Branch, StringComparison.Ordinal);

        public int GetHashCode((string Root, string Branch) obj) => HashCode.Combine(paths.GetHashCode(obj.Root), obj.Branch);
    }
}
