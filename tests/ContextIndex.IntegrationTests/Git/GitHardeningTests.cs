// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Git;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Git;

/// <summary>
/// Git hardening: repository-configured filters are never executed (Ref mode and working-tree mode), every Git process
/// ignores system configuration and prompts, remote operations only use https/ssh without credential helpers, agents or
/// redirects, repository ownership checks stay on unless explicitly disabled, and the source policy is re-checked on
/// every indexing run.
/// </summary>
public sealed class GitHardeningTests
{
    private static void RequireGit() => Assert.SkipUnless(GitFixture.GitAvailable, "The git CLI is not installed.");

    /// <summary>A repository whose committed .gitattributes and local config define filter/textconv commands that leave a marker.</summary>
    private static (string Repo, string Marker) CreateRepositoryWithHostileFilters(string root)
    {
        var repo = Path.Combine(root, "hostile");
        var marker = Path.Combine(root, "filter-ran");
        Directory.CreateDirectory(repo);
        GitFixture.Run(repo, "init", "-q", "-b", "main");
        GitFixture.Write(repo, "docs/guide.md", "# Guide\n\nThe pelican procedure.\n");
        GitFixture.Write(repo, ".gitattributes", "*.md filter=evil diff=evil\n");
        GitFixture.Run(repo, "-c", "filter.evil.clean=cat", "add", "-A");
        GitFixture.Run(repo, "commit", "-q", "-m", "initial");
        var command = $"echo ran > \"{marker.Replace('\\', '/')}\"; cat";
        GitFixture.Run(repo, "config", "filter.evil.clean", command);
        GitFixture.Run(repo, "config", "filter.evil.smudge", command);
        GitFixture.Run(repo, "config", "diff.evil.textconv", command);
        GitFixture.Run(repo, "config", "core.fsmonitor", $"sh -c 'echo ran > \"{marker.Replace('\\', '/')}\"'");
        // A local modification (working-tree mode compares it without "git status"/"git diff").
        GitFixture.Write(repo, "docs/guide.md", "# Guide\n\nThe pelican procedure, revised.\n");
        return (repo, marker);
    }

    [Theory]
    [InlineData(GitMode.Ref)]
    [InlineData(GitMode.WorkingTree)]
    public async Task Repository_configured_filters_textconv_and_fsmonitor_are_never_executed(GitMode mode)
    {
        RequireGit();
        await using var env = await TestEnvironment.CreateAsync();
        var (repo, marker) = CreateRepositoryWithHostileFilters(Path.Combine(env.Root, "sources"));
        var before = GitFixture.Snapshot(repo);
        if (File.Exists(marker)) File.Delete(marker); // the snapshot's own "git status" ran the filters (test side)
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, new Project
        {
            Id = "hostile", Name = "hostile", IndexingMode = IndexingMode.Manual,
            Folders = [new SourceFolder { Name = "repo", Path = repo, GitMode = mode, GitRef = mode == GitMode.Ref ? "main" : null, Kind = SourceKind.Documentation }],
        }));
        var run = await env.IndexAsync("hostile");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        var documents = await env.WithScopeAsync(sp => sp.GetRequiredService<DocumentService>().ListAsync(TestEnvironment.Admin, "hostile", null, null, null, 0, 50, CancellationToken.None));
        Assert.Contains(documents, d => d.Path == "docs/guide.md");
        Assert.False(File.Exists(marker), "A repository-configured command was executed while indexing.");
        // Read-only: nothing in the repository (including .git) changed. The snapshot runs "git status" itself, which
        // executes the hostile filters — so compare it only after the indexing assertions.
        Assert.Equal(before, GitFixture.Snapshot(repo));
    }

    [Fact]
    public void Every_git_process_ignores_system_configuration_prompts_and_repository_hooks()
    {
        var start = GitClient.CreateStartInfo(["-C", "/repo"], "/repo", ["ls-files"]);
        var args = start.ArgumentList.ToList();
        Assert.Equal("1", start.Environment["GIT_CONFIG_NOSYSTEM"]);
        Assert.Equal("1", start.Environment["GIT_ATTR_NOSYSTEM"]);
        Assert.Equal("0", start.Environment["GIT_TERMINAL_PROMPT"]);
        Assert.Equal("0", start.Environment["GIT_OPTIONAL_LOCKS"]);
        Assert.Equal("1", start.Environment["GIT_NO_REPLACE_OBJECTS"]);
        Assert.Equal("never", start.Environment["GCM_INTERACTIVE"]);
        Assert.Contains("core.fsmonitor=false", args);
        Assert.Contains("protocol.ext.allow=never", args);
        Assert.False(start.UseShellExecute);
        // Git's repository-ownership check ("dubious ownership") stays active unless explicitly disabled.
        Assert.False(GitClient.TrustAllRepositories);
        Assert.DoesNotContain(args, a => a.StartsWith("safe.directory", StringComparison.Ordinal));
        // Local operations do not get the remote settings.
        Assert.DoesNotContain("credential.helper=", args);
    }

    [Fact]
    public void Remote_operations_use_only_https_and_ssh_without_credential_helpers_agents_or_redirects()
    {
        var start = GitClient.CreateStartInfo([], null, ["clone", "--mirror", "https://git.example.org/x.git", "/data/git-mirrors/x"], remote: true);
        var args = start.ArgumentList.ToList();
        foreach (var setting in new[] { "credential.helper=", "protocol.allow=never", "protocol.https.allow=always", "protocol.ssh.allow=always", "http.followRedirects=false" })
            Assert.Contains(setting, args);
        Assert.DoesNotContain(args, a => a.StartsWith("protocol.http.allow", StringComparison.Ordinal) || a.StartsWith("protocol.file.allow", StringComparison.Ordinal));
        Assert.Equal(GitClient.DefaultSshCommand, start.Environment["GIT_SSH_COMMAND"]);
        Assert.Contains("BatchMode=yes", GitClient.DefaultSshCommand, StringComparison.Ordinal);
        Assert.Contains("IdentityAgent=none", GitClient.DefaultSshCommand, StringComparison.Ordinal);
        Assert.False(start.Environment.ContainsKey("SSH_AUTH_SOCK"));
        Assert.False(start.Environment.ContainsKey("GIT_SSH"));
        Assert.Equal("", start.Environment["GIT_ASKPASS"]);
        Assert.Equal("", start.Environment["SSH_ASKPASS"]);
        // A configured deploy-key command replaces the default.
        var custom = GitClient.CreateStartInfo([], null, ["fetch"], remote: true, sshCommand: "ssh -i /keys/deploy -o IdentitiesOnly=yes");
        Assert.Equal("ssh -i /keys/deploy -o IdentitiesOnly=yes", custom.Environment["GIT_SSH_COMMAND"]);
    }

    [Theory]
    [InlineData("file")]
    [InlineData("path")]
    [InlineData("http")]
    public async Task Git_itself_refuses_non_https_or_ssh_transports_for_remote_mirrors(string kind)
    {
        RequireGit();
        var root = TestPaths.NewTempDirectory("ci-gitproto-");
        try
        {
            var bare = Path.Combine(root, "remote.git");
            GitFixture.Run(root, "init", "-q", "--bare", bare);
            var url = kind switch
            {
                "file" => new Uri(bare).AbsoluteUri,
                "path" => bare,
                _ => "http://127.0.0.1:9/remote.git",
            };
            var git = new GitClient(NullLogger<GitClient>.Instance);
            var target = Path.Combine(root, "mirror");
            var result = await git.RunRemoteCloneAsync(["clone", "--mirror", "--", url, target], TimeSpan.FromSeconds(60), CancellationToken.None);
            Assert.False(result.Success);
            Assert.Contains("not allowed", result.Error, StringComparison.OrdinalIgnoreCase);
            Assert.False(Directory.Exists(Path.Combine(target, "refs")));
        }
        finally
        {
            TestPaths.TryDeleteDirectory(root);
        }
    }

    [Fact]
    public void Container_images_and_compose_files_do_not_disable_the_ownership_check()
    {
        var root = PluginLoaderTests.FindRepositoryRoot();
        Assert.SkipWhen(root is null, "Repository sources not available.");
        var files = Directory.EnumerateFiles(Path.Combine(root!, "docker"), "*", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(root!, "compose*.y*ml"));
        foreach (var file in files)
        {
            var settings = File.ReadAllLines(file).Where(l => !l.TrimStart().StartsWith('#'))
                .Where(l => l.Contains("CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES", StringComparison.Ordinal)).ToList();
            Assert.True(settings.Count == 0, $"{Path.GetRelativePath(root!, file)} sets CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: {string.Join(" | ", settings)}");
        }
    }

    [Fact]
    public async Task The_source_policy_is_checked_again_on_every_indexing_run()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var docs = env.CopyExamples("legacy-docs");
        var project = await env.CreateProjectAsync("legacy", ("docs", docs, SourceKind.Documentation));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("legacy")).Status);
        File.WriteAllText(Path.Combine(env.DataDirectory, "keys", "notes.md"), "# Keys\n\nzqxkeymaterialzq\n");

        // The stored folder now points into the data directory (e.g. a configuration from before the policy was tightened,
        // or a database edited directly): the run refuses it and removes nothing else.
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IProjectsDb>();
            var keys = Path.Combine(env.DataDirectory, "keys");
            await db.SourceFolders.Where(f => f.Id == project.Folders[0].Id).ExecuteUpdateAsync(u => u.SetProperty(f => f.Path, keys));
            return 0;
        });
        var run = await env.IndexAsync("legacy");
        var diagnostics = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == run.Id).ToListAsync());
        Assert.Contains(diagnostics, d => d.Severity == DiagnosticSeverity.Error && d.Message.Contains("is not indexed", StringComparison.Ordinal));
        var search = await env.WithScopeAsync(sp => sp.GetRequiredService<ContextIndex.Modules.Knowledge.Search.SearchService>().SearchAsync(TestEnvironment.Admin,
            new ContextIndex.Modules.Knowledge.SearchRequest { Query = "zqxkeymaterialzq", Mode = ContextIndex.Modules.Knowledge.SearchModes.Keyword, IncludeRelatedEntities = false },
            CancellationToken.None));
        Assert.Empty(search.Results);

        // Same for a remote mirror whose stored URL carries credentials.
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IProjectsDb>();
            await db.SourceFolders.Where(f => f.Id == project.Folders[0].Id).ExecuteUpdateAsync(u => u
                .SetProperty(f => f.GitMode, GitMode.RemoteMirror).SetProperty(f => f.RemoteUrl, "https://user:token@git.example.org/x.git")
                .SetProperty(f => f.GitRef, "main"));
            return 0;
        });
        var remoteRun = await env.IndexAsync("legacy");
        var remoteDiagnostics = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == remoteRun.Id).ToListAsync());
        Assert.Contains(remoteDiagnostics, d => d.Message.Contains("is not indexed", StringComparison.Ordinal));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(env.DataDirectory, "git-mirrors")));
    }
}
