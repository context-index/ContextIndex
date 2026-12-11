// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Connectors;

namespace ContextIndex.Infrastructure.Git;

/// <summary>Read-only repository information for the UI and the project API.</summary>
public sealed class GitInspector(GitClient git, GitRepositoryProbe probe, GitWorkingTreeStatus workingTree) : IGitInspector
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    public bool IsGitAvailable => git.IsAvailable;

    public async Task<SourceRevision> ProbeAsync(string folder, CancellationToken cancellationToken)
    {
        if (!git.IsAvailable || !Directory.Exists(folder)) return GitRepositoryProbe.NotRepository;
        try { return await probe.ProbeWorkingTreeAsync(folder, cancellationToken); }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { return GitRepositoryProbe.NotRepository; }
    }

    public async Task<GitFolderInfo> InspectAsync(string folder, CancellationToken cancellationToken)
    {
        try
        {
            if (!Directory.Exists(folder))
                return new GitFolderInfo(folder, GitRepositoryProbe.NotRepository, 0, [], [], [], "The folder does not exist.");
            if (!git.IsAvailable)
                return new GitFolderInfo(folder, GitRepositoryProbe.NotRepository, 0, [], [], [], "Git is not installed.");
            var revision = await probe.ProbeWorkingTreeAsync(folder, cancellationToken);
            if (!revision.IsGitRepository)
                return new GitFolderInfo(folder, revision, 0, [], [], [], null);
            // Never "git status": it can run repository-configured filters. See GitWorkingTreeStatus.
            // The independent git calls run concurrently: each one is a process start, which is slow on loaded Windows hosts.
            var uncommittedTask = CountUncommittedAsync(folder, cancellationToken);
            var listTask = git.RunAsync(folder, ["worktree", "list", "--porcelain"], Timeout, cancellationToken);
            var branchesTask = git.RunAsync(folder, ["for-each-ref", "--format=%(refname:short)", "refs/heads", "--count=200"], Timeout, cancellationToken);
            var remotesTask = git.RunAsync(folder, ["remote"], Timeout, cancellationToken);
            await Task.WhenAll(uncommittedTask, listTask, branchesTask, remotesTask);
            var (uncommitted, statusError) = await uncommittedTask;
            var worktrees = new List<GitWorktreeInfo>();
            var list = await listTask;
            if (list.Success)
            {
                string? path = null, head = null, branch = null;
                var first = true;
                foreach (var line in list.Text.Split('\n').Append(""))
                {
                    if (line.Length == 0)
                    {
                        if (path is not null) worktrees.Add(new GitWorktreeInfo(path, branch, head, first));
                        if (path is not null) first = false;
                        path = head = branch = null;
                        continue;
                    }
                    if (line.StartsWith("worktree ", StringComparison.Ordinal)) path = line[9..].Trim();
                    else if (line.StartsWith("HEAD ", StringComparison.Ordinal)) head = line[5..].Trim();
                    else if (line.StartsWith("branch ", StringComparison.Ordinal)) branch = line[7..].Trim().Replace("refs/heads/", "", StringComparison.Ordinal);
                    else if (line.StartsWith("detached", StringComparison.Ordinal)) branch = SourceRevision.DetachedBranch;
                }
            }
            var branches = await branchesTask;
            var remotes = await remotesTask;
            return new GitFolderInfo(folder, revision with { HasUncommittedChanges = uncommitted > 0 }, uncommitted, worktrees,
                branches.Success ? branches.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [],
                remotes.Success ? remotes.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [],
                statusError);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return new GitFolderInfo(folder, GitRepositoryProbe.NotRepository, 0, [], [], [], ex.Message);
        }
    }

    private async Task<(int Count, string? Error)> CountUncommittedAsync(string folder, CancellationToken cancellationToken)
    {
        try { return (await workingTree.CountUncommittedAsync(folder, cancellationToken), null); }
        catch (IOException ex) { return (0, GitRefConnector.Redact(ex.Message)); }
    }
}
