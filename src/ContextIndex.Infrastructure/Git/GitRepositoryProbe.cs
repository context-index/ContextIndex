// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;

namespace ContextIndex.Infrastructure.Git;

/// <summary>Reads repository identity, branch, commit and worktree information (read-only).</summary>
public sealed class GitRepositoryProbe(GitClient git)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public async Task<SourceRevision> ProbeWorkingTreeAsync(string folder, CancellationToken cancellationToken)
    {
        if (!git.IsAvailable || !Directory.Exists(folder)) return NotRepository;
        var top = await git.RunAsync(folder, ["rev-parse", "--show-toplevel"], Timeout, cancellationToken);
        if (!top.Success) return NotRepository;
        // Independent read-only queries: started together (each Git process start costs noticeable time, e.g. on Windows).
        var gitDirTask = git.RunAsync(folder, ["rev-parse", "--absolute-git-dir"], Timeout, cancellationToken);
        var commonDirTask = git.RunAsync(folder, ["rev-parse", "--path-format=absolute", "--git-common-dir"], Timeout, cancellationToken);
        var branchTask = git.RunAsync(folder, ["symbolic-ref", "--short", "-q", "HEAD"], Timeout, cancellationToken);
        var headTask = git.RunAsync(folder, ["rev-parse", "-q", "--verify", "HEAD"], Timeout, cancellationToken);
        await Task.WhenAll(gitDirTask, commonDirTask, branchTask, headTask);
        var (gitDir, commonDir, branch, head) = (await gitDirTask, await commonDirTask, await branchTask, await headTask);
        var gitDirPath = Normalize(gitDir.Text);
        var commonPath = Normalize(commonDir.Text);
        return new SourceRevision(
            IsGitRepository: true,
            RepositoryRoot: Normalize(top.Text),
            CommonGitDirectory: commonPath,
            IsWorktree: commonDir.Success && gitDir.Success && !string.Equals(gitDirPath, commonPath, StringComparison.OrdinalIgnoreCase),
            Branch: branch.Success ? branch.Text.Trim() : SourceRevision.DetachedBranch,
            Commit: head.Success ? head.Text.Trim() : null,
            Ref: null,
            HasUncommittedChanges: false);
    }

    public static readonly SourceRevision NotRepository = new(false, null, null, false, null, null, null, false);

    private static string? Normalize(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length == 0 ? null : Path.GetFullPath(trimmed).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
