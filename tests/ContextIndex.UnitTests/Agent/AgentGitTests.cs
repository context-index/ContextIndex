// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using ContextIndex.Agent;
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.UnitTests.Agent;

/// <summary>The git-aware sync on the agent's side: the base commits read from <c>.git</c>, and what is sent and reported.</summary>
public sealed class AgentGitTests : IDisposable
{
    private const string Head = "1111111111111111111111111111111111111111";
    private const string Upstream = "2222222222222222222222222222222222222222";
    private const string Detached = "3333333333333333333333333333333333333333";
    private readonly string root = Path.Combine(Path.GetTempPath(), "ci-agent-git-" + Guid.NewGuid().ToString("N")[..12]);

    private static void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>A repository whose branch <c>feature</c> (loose ref) tracks <c>origin/main</c> (packed), with <c>origin/HEAD</c> pointing at it.</summary>
    private static void Repository(string folder, string? remote = "https://git.example.org/acme/shop.git")
    {
        var git = Path.Combine(folder, ".git");
        Write(Path.Combine(git, "HEAD"), "ref: refs/heads/feature\n");
        Write(Path.Combine(git, "refs", "heads", "feature"), Head + "\n");
        Write(Path.Combine(git, "packed-refs"), $"# pack-refs with: peeled fully-peeled sorted\n{Upstream} refs/remotes/origin/main\n^{Detached}\n");
        Write(Path.Combine(git, "refs", "remotes", "origin", "HEAD"), "ref: refs/remotes/origin/main\n");
        Write(Path.Combine(git, "config"), "[core]\n\tbare = false\n" + (remote is null ? "" : $"[remote \"origin\"]\n\turl = {remote}\n") +
                                           "[branch \"feature\"]\n\tremote = origin\n\tmerge = refs/heads/main\n");
    }

    [Fact]
    public void The_base_commits_are_head_and_the_upstream_from_loose_and_packed_refs()
    {
        Repository(root);
        Assert.Equal([Head, Upstream], GitBase.Read(root));
    }

    [Fact]
    public void A_linked_worktree_with_a_detached_head_reads_the_refs_of_the_main_repository()
    {
        var main = Path.Combine(root, "main");
        Repository(main);
        var worktree = Path.Combine(root, "worktree");
        var gitDir = Path.Combine(main, ".git", "worktrees", "wt");
        Write(Path.Combine(gitDir, "HEAD"), Detached + "\n");
        Write(Path.Combine(gitDir, "commondir"), "../..\n");
        Write(Path.Combine(worktree, ".git"), "gitdir: " + gitDir + "\n");
        Assert.Equal([Detached, Upstream], GitBase.Read(worktree));
    }

    [Fact]
    public void A_folder_that_is_no_repository_or_has_odd_refs_has_no_base_commits()
    {
        Directory.CreateDirectory(root);
        Assert.Empty(GitBase.Read(root));
        Write(Path.Combine(root, ".git", "HEAD"), "ref: refs/heads/../../../outside\n");
        Assert.Empty(GitBase.Read(root));
        Write(Path.Combine(root, ".git", "HEAD"), "not a commit\n");
        Assert.Empty(GitBase.Read(root));
    }

    [Fact]
    public async Task A_sync_names_the_base_commits_and_reports_the_contents_taken_from_the_company_repository()
    {
        using var host = new AgentTestHost();
        Repository(host.Folder);
        host.Write("a.md", "alpha");
        host.Write("b.md", "bravo");
        host.Server.CompanyRepository[Hash("alpha")] = Encoding.UTF8.GetBytes("alpha");
        await host.EnrollAndAddAsync();
        var sync = await host.RunAsync("sync");
        Assert.True(sync.Exit == 0, sync.Error);
        Assert.Equal([Head, Upstream], host.Server.GitBases);
        Assert.Contains("1 taken from the company repository", sync.Output, StringComparison.Ordinal);
        // Only "bravo" travelled; .git itself is never synced.
        Assert.Equal(PackFrame.HeaderBytes + "bravo".Length, host.Server.PackBytesReceived);
        Assert.Equal(["a.md", "b.md"], host.Source.Manifest.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_repository_without_a_remote_sends_no_commit_ids()
    {
        using var host = new AgentTestHost();
        Repository(host.Folder, remote: null);
        host.Write("a.md", "alpha");
        await host.EnrollAndAddAsync();
        Assert.Equal(0, (await host.RunAsync("sync")).Exit);
        Assert.Empty(host.Server.GitBases);
    }

    private static string Hash(string text) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public void Dispose()
    {
        try { Directory.Delete(root, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
