// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.Core.Projects;

public sealed record GitWorktreeInfo(string Path, string? Branch, string? Commit, bool IsMain);

public sealed record GitFolderInfo(
    string Folder,
    SourceRevision Revision,
    int UncommittedFiles,
    IReadOnlyList<GitWorktreeInfo> Worktrees,
    IReadOnlyList<string> LocalBranches,
    IReadOnlyList<string> Remotes,
    string? Error);

/// <summary>Read-only Git inspection used for display and validation. Never modifies repositories.</summary>
public interface IGitInspector
{
    bool IsGitAvailable { get; }
    Task<GitFolderInfo> InspectAsync(string folder, CancellationToken cancellationToken);

    /// <summary>Repository, worktree root, common Git directory, branch and commit of a folder (no status or worktree listing).</summary>
    async Task<SourceRevision> ProbeAsync(string folder, CancellationToken cancellationToken) => (await InspectAsync(folder, cancellationToken)).Revision;
}
