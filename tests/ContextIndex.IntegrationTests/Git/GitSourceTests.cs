// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Git;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Knowledge.Search;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Git;

/// <summary>
/// Git-aware indexing against real repositories (main worktree, linked worktree, branch, uncommitted and untracked
/// files, .gitignore, bare remote): detection, provenance, Ref mode, filters, worktree-mixing warnings — and the
/// sources are never modified.
/// </summary>
public sealed class GitSourceTests(GitFixture git) : IClassFixture<GitFixture>
{
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private void RequireGit() => Assert.SkipUnless(GitFixture.GitAvailable, "The git CLI is not installed.");

    // Git reports link-resolved paths (macOS: /var -> /private/var), so compare resolved locations.
    private static string Full(string path) =>
        (ContextIndex.Modules.Projects.SourcePathPolicy.Canonical(path) ?? Path.GetFullPath(path)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    [Fact]
    public async Task Probe_and_inspector_detect_repository_branch_commit_worktrees_and_local_changes()
    {
        RequireGit();
        await using var env = await TestEnvironment.CreateAsync();
        var probe = env.Services.GetRequiredService<GitRepositoryProbe>();

        var main = await probe.ProbeWorkingTreeAsync(git.Main, CancellationToken.None);
        Assert.True(main.IsGitRepository);
        Assert.Equal("main", main.Branch);
        Assert.Equal(git.MainCommit, main.Commit);
        Assert.False(main.IsWorktree);
        Assert.Equal(Full(git.Main), main.RepositoryRoot, StringComparer.FromComparison(PathComparison));
        Assert.Equal(Full(Path.Combine(git.Main, ".git")), main.CommonGitDirectory, StringComparer.FromComparison(PathComparison));

        var feature = await probe.ProbeWorkingTreeAsync(git.Feature, CancellationToken.None);
        Assert.True(feature.IsWorktree);
        Assert.Equal("feature", feature.Branch);
        Assert.Equal(git.FeatureCommit, feature.Commit);
        Assert.Equal(Full(git.Feature), feature.RepositoryRoot, StringComparer.FromComparison(PathComparison));
        Assert.Equal(main.CommonGitDirectory, feature.CommonGitDirectory, StringComparer.FromComparison(PathComparison));

        var subfolder = await probe.ProbeWorkingTreeAsync(Path.Combine(git.Main, "docs"), CancellationToken.None);
        Assert.Equal(main.RepositoryRoot, subfolder.RepositoryRoot);
        var plain = Directory.CreateDirectory(Path.Combine(env.Root, "plain")).FullName;
        // (Only meaningful when the temp folder itself is not inside a repository, e.g. a versioned home directory.)
        if (!GitFixture.IsInsideRepository(Path.GetTempPath()))
            Assert.False((await probe.ProbeWorkingTreeAsync(plain, CancellationToken.None)).IsGitRepository);

        var inspector = env.Services.GetRequiredService<IGitInspector>();
        var info = await inspector.InspectAsync(git.Main, CancellationToken.None);
        Assert.Null(info.Error);
        Assert.Equal(2, info.UncommittedFiles); // modified alpha.md + untracked draft.md (ignored files do not count)
        Assert.True(info.Revision.HasUncommittedChanges);
        Assert.Contains("main", info.LocalBranches);
        Assert.Contains("feature", info.LocalBranches);
        Assert.Equal(2, info.Worktrees.Count);
        var mainTree = Assert.Single(info.Worktrees, w => w.IsMain);
        Assert.Equal(Full(git.Main), Full(mainTree.Path), StringComparer.FromComparison(PathComparison));
        Assert.Equal("main", mainTree.Branch);
        var linked = Assert.Single(info.Worktrees, w => !w.IsMain);
        Assert.Equal(Full(git.Feature), Full(linked.Path), StringComparer.FromComparison(PathComparison));
        Assert.Equal("feature", linked.Branch);
        Assert.Equal(git.FeatureCommit, linked.Commit);

        var clean = await inspector.InspectAsync(git.Feature, CancellationToken.None);
        Assert.Equal(0, clean.UncommittedFiles);
        Assert.False(clean.Revision.HasUncommittedChanges);
    }

    [Fact]
    public async Task Working_tree_indexing_flags_local_changes_honours_gitignore_and_records_provenance()
    {
        RequireGit();
        var before = GitFixture.Snapshot(git.Main);
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAsync(env, "wt", Folder("main", git.Main, GitMode.Auto));
        await CreateAsync(env, "fs", Folder("plain", git.Main, GitMode.None));
        var run = await env.IndexAsync("wt");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("fs")).Status);

        var docs = (await ListAsync(env, "wt")).ToDictionary(d => d.Path);
        Assert.Equal(["docs/alpha.md", "docs/beta.md", "docs/draft.md"], docs.Keys.Order(StringComparer.Ordinal));
        Assert.True(docs["docs/alpha.md"].Uncommitted);
        Assert.True(docs["docs/draft.md"].Uncommitted);
        Assert.False(docs["docs/beta.md"].Uncommitted);
        Assert.All(docs.Values, d => Assert.Equal("main", d.Branch));
        Assert.All(docs.Values, d => Assert.Equal(git.MainCommit, d.Commit));

        // Plain file-system enumeration also honours .gitignore (and never reads .git).
        var plain = (await ListAsync(env, "fs")).Select(d => d.Path).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["docs/alpha.md", "docs/beta.md", "docs/draft.md"], plain);

        var ignored = await SearchAsync(env, new SearchRequest { Query = "kumquat", Mode = SearchModes.Keyword });
        Assert.Empty(ignored.Results);
        var local = await SearchAsync(env, new SearchRequest { Query = "zebra", Mode = SearchModes.Keyword, Projects = ["wt"] });
        Assert.Equal(["docs/alpha.md", "docs/draft.md"], local.Results.Select(r => r.Path).Order(StringComparer.Ordinal));
        Assert.All(local.Results, r => Assert.True(r.Uncommitted));
        Assert.All(local.Results, r => Assert.Equal(git.MainCommit[..12], r.Commit));
        var committed = await SearchAsync(env, new SearchRequest { Query = "zebra", Mode = SearchModes.Keyword, Projects = ["wt"], CommittedOnly = true });
        Assert.Empty(committed.Results);
        var shipping = await SearchAsync(env, new SearchRequest { Query = "shipping", Mode = SearchModes.Keyword, Projects = ["wt"], CommittedOnly = true });
        Assert.Equal("docs/beta.md", Assert.Single(shipping.Results).Path);

        // Re-indexing an unchanged working tree is incremental.
        var again = await env.IndexAsync("wt");
        Assert.Equal(3, again.FilesUnchanged);
        Assert.Equal(before, GitFixture.Snapshot(git.Main));
    }

    [Fact]
    public async Task Ref_mode_reads_committed_content_only_and_never_touches_the_working_tree()
    {
        RequireGit();
        var before = GitFixture.Snapshot(git.Main);
        var beforeFeature = GitFixture.Snapshot(git.Feature);
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAsync(env, "approved",
            Folder("main", git.Main, GitMode.Ref, gitRef: "main", scope: KnowledgeScope.Approved),
            Folder("feature", git.Main, GitMode.Ref, gitRef: "feature", scope: KnowledgeScope.Approved));
        var run = await env.IndexAsync("approved");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);

        var docs = await ListAsync(env, "approved");
        var main = docs.Where(d => d.Source == "main").ToDictionary(d => d.Path);
        Assert.Equal(["docs/alpha.md", "docs/beta.md"], main.Keys.Order(StringComparer.Ordinal)); // no untracked draft, nothing ignored
        Assert.All(main.Values, d => Assert.False(d.Uncommitted));
        Assert.All(main.Values, d => Assert.Equal("main", d.Branch));
        Assert.All(main.Values, d => Assert.Equal(git.MainCommit, d.Commit));
        Assert.All(docs, d => Assert.Equal("approved", d.Scope));
        var feature = docs.Where(d => d.Source == "feature").ToList();
        Assert.Contains(feature, d => d.Path == "docs/gamma.md" && d.Commit == git.FeatureCommit && d.Branch == "feature");

        var alpha = await env.WithScopeAsync(sp => sp.GetRequiredService<DocumentService>().GetAsync(TestEnvironment.Admin, null, "approved",
            "main/docs/alpha.md", null, null, null, false, CancellationToken.None));
        Assert.DoesNotContain("zebra", alpha.Content);
        Assert.Contains("invoicing", alpha.Content);
        var zebra = await SearchAsync(env, new SearchRequest { Query = "zebra", Mode = SearchModes.Keyword, Projects = ["approved"] });
        Assert.Empty(zebra.Results);

        Assert.Equal(before, GitFixture.Snapshot(git.Main));
        Assert.Equal(beforeFeature, GitFixture.Snapshot(git.Feature));
    }

    [Fact]
    public async Task Branch_committed_and_approved_filters_and_worktree_mixing_warning()
    {
        RequireGit();
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAsync(env, "mixed",
            Folder("main", git.Main, GitMode.Auto),
            Folder("feat", git.Feature, GitMode.WorkingTree),
            Folder("central", git.Main, GitMode.Ref, gitRef: "main", scope: KnowledgeScope.Approved));
        var run = await env.IndexAsync("mixed");
        // Mixing is a warning, not an error.
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);

        var gamma = await SearchAsync(env, new SearchRequest { Query = "gamma refund", Mode = SearchModes.Keyword, Projects = ["mixed"], Branch = "feature" });
        Assert.NotEmpty(gamma.Results);
        Assert.All(gamma.Results, r => Assert.Equal("feature", r.Branch));
        Assert.All(gamma.Results, r => Assert.Equal("feat", r.Source));
        Assert.Empty((await SearchAsync(env, new SearchRequest { Query = "gamma refund", Mode = SearchModes.Keyword, Projects = ["mixed"], Branch = "main" })).Results);

        var invoicing = await SearchAsync(env, new SearchRequest { Query = "invoicing", Mode = SearchModes.Keyword, Projects = ["mixed"], GroupByDocument = false });
        Assert.Equal(["central", "feat", "main"], invoicing.Results.Select(r => r.Source).Distinct().Order(StringComparer.Ordinal));
        var approved = await SearchAsync(env, new SearchRequest { Query = "invoicing", Mode = SearchModes.Keyword, Projects = ["mixed"], ApprovedOnly = true, GroupByDocument = false });
        Assert.Equal("central", Assert.Single(approved.Results).Source);
        Assert.Equal("approved", approved.Results[0].Scope);
        var committed = await SearchAsync(env, new SearchRequest { Query = "invoicing", Mode = SearchModes.Keyword, Projects = ["mixed"], CommittedOnly = true, GroupByDocument = false });
        Assert.Equal(["central", "feat"], committed.Results.Select(r => r.Source).Order(StringComparer.Ordinal)); // main's alpha.md is modified locally

        var warnings = await DiagnosticsAsync(env, run.Id);
        var mixing = Assert.Single(warnings, d => d.Component == "git");
        Assert.Equal(DiagnosticSeverity.Warning, mixing.Severity);
        Assert.Contains("'main' (branch main", mixing.Message);
        Assert.Contains("'feat' (branch feature", mixing.Message);
        Assert.DoesNotContain("'central'", mixing.Message); // Ref folders are committed snapshots, not worktrees

        // Two folders of the same worktree and branch are not mixing.
        await CreateAsync(env, "same", Folder("docs", Path.Combine(git.Main, "docs"), GitMode.Auto), Folder("all", git.Main, GitMode.Auto));
        var same = await env.IndexAsync("same");
        Assert.DoesNotContain(await DiagnosticsAsync(env, same.Id), d => d.Component == "git");
    }

    [Fact]
    public async Task Remote_mirror_indexes_a_ref_of_a_bare_remote_without_modifying_it()
    {
        RequireGit();
        var url = new Uri(git.Bare).AbsoluteUri;
        // Hardened deployments may forbid file:// remotes; then only Ref mode is covered.
        Assert.SkipUnless(ProjectValidation.IsSupportedRemote(url), "file:// remotes are not supported by this build.");
        var before = GitFixture.Snapshot(git.Bare);
        await using var env = await TestEnvironment.CreateAsync();
        await CreateAsync(env, "mirror", new SourceFolder { Name = "remote", GitMode = GitMode.RemoteMirror, RemoteUrl = url, GitRef = "feature", Kind = SourceKind.Documentation, Scope = KnowledgeScope.Approved });
        var run = await env.IndexAsync("mirror");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        var docs = await ListAsync(env, "mirror");
        Assert.Equal(["docs/alpha.md", "docs/beta.md", "docs/gamma.md"], docs.Select(d => d.Path).Order(StringComparer.Ordinal));
        Assert.All(docs, d => Assert.Equal(git.FeatureCommit, d.Commit));
        Assert.Single(Directory.GetDirectories(Path.Combine(env.DataDirectory, "git-mirrors")));
        Assert.Equal(3, (await env.IndexAsync("mirror")).FilesUnchanged); // fetch + incremental re-run
        Assert.Equal(before, GitFixture.Snapshot(git.Bare));
    }

    private static SourceFolder Folder(string name, string path, GitMode mode, string? gitRef = null, KnowledgeScope scope = KnowledgeScope.Local) =>
        new() { Name = name, Path = path, GitMode = mode, GitRef = gitRef, Scope = scope, Kind = SourceKind.Documentation };

    private static Task CreateAsync(TestEnvironment env, string id, params SourceFolder[] folders) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin,
            new Project { Id = id, Name = id, IndexingMode = IndexingMode.Manual, Folders = [.. folders] }));

    private static Task<IReadOnlyList<DocumentSummary>> ListAsync(TestEnvironment env, string project) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<DocumentService>().ListAsync(TestEnvironment.Admin, project, null, null, null, 0, 500, CancellationToken.None));

    private static Task<SearchResponse> SearchAsync(TestEnvironment env, SearchRequest request) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<SearchService>().SearchAsync(TestEnvironment.Admin, request with { IncludeRelatedEntities = false }, CancellationToken.None));

    private static Task<List<IndexDiagnostic>> DiagnosticsAsync(TestEnvironment env, Guid runId) =>
        env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == runId).ToListAsync());
}
