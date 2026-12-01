// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Git;

/// <summary>
/// The worktree-mixing policy: Automatic warns in Local mode and blocks in Central mode; Block rejects saving a project
/// whose folders are different worktrees/branches of one repository (actionable validation error) and skips indexing a
/// project configured that way before the policy applied.
/// </summary>
public sealed class WorktreeMixingPolicyTests(GitFixture git) : IClassFixture<GitFixture>
{
    private void RequireGit() => Assert.SkipUnless(GitFixture.GitAvailable, "The git CLI is not installed.");

    private Project Mixed(string id) => new()
    {
        Id = id, Name = id, IndexingMode = IndexingMode.Manual,
        Folders =
        [
            new SourceFolder { Name = "main", Path = git.Main, GitMode = GitMode.Auto, Kind = SourceKind.Documentation },
            new SourceFolder { Name = "feat", Path = git.Feature, GitMode = GitMode.WorkingTree, Kind = SourceKind.Documentation },
            // Ref folders are committed snapshots, never mixing.
            new SourceFolder { Name = "central", Path = git.Main, GitMode = GitMode.Ref, GitRef = "feature", Kind = SourceKind.Documentation, Scope = KnowledgeScope.Approved },
        ],
    };

    private static async Task SetPolicyAsync(TestEnvironment env, WorktreeMixingPolicy policy)
    {
        var store = env.Services.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync();
        settings.WorktreeMixing = policy;
        await store.SaveAsync(settings, "test");
    }

    [Fact]
    public void Automatic_warns_in_local_mode_and_blocks_in_central_mode()
    {
        Assert.Equal(WorktreeMixingPolicy.Warn, WorktreeMixingGuard.Effective(WorktreeMixingPolicy.Automatic, DeploymentMode.Local));
        Assert.Equal(WorktreeMixingPolicy.Block, WorktreeMixingGuard.Effective(WorktreeMixingPolicy.Automatic, DeploymentMode.Central));
        Assert.Equal(WorktreeMixingPolicy.Warn, WorktreeMixingGuard.Effective(WorktreeMixingPolicy.Warn, DeploymentMode.Central));
        Assert.Equal(WorktreeMixingPolicy.Block, WorktreeMixingGuard.Effective(WorktreeMixingPolicy.Block, DeploymentMode.Local));
        Assert.Equal(WorktreeMixingPolicy.Automatic, new SystemSettings().WorktreeMixing);
    }

    [Fact]
    public async Task Default_local_mode_allows_mixing_with_a_warning()
    {
        RequireGit();
        await using var env = await TestEnvironment.CreateAsync();
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, Mixed("allowed")));
        var run = await env.IndexAsync("allowed");
        Assert.Equal(IndexRunStatus.Succeeded, run.Status);
        var diagnostics = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == run.Id).ToListAsync());
        Assert.Equal(DiagnosticSeverity.Warning, Assert.Single(diagnostics, d => d.Component == "git").Severity);
    }

    [Fact]
    public async Task Central_mode_blocks_by_default()
    {
        RequireGit();
        await using var env = await TestEnvironment.CreateAsync();
        var guard = new WorktreeMixingGuard(env.Services.GetRequiredService<ISettingsStore>(), env.Services.GetRequiredService<IGitInspector>(),
            new SourcePathPolicy(new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central }));
        Assert.Equal(WorktreeMixingPolicy.Block, await guard.GetEffectivePolicyAsync(CancellationToken.None));
        var error = await Assert.ThrowsAsync<ValidationException>(() => guard.EnsureAllowedAsync(Mixed("central").Folders, CancellationToken.None));
        Assert.Contains("Folders[feat].Worktree", error.Errors.Keys);

        await SetPolicyAsync(env, WorktreeMixingPolicy.Warn);
        await guard.EnsureAllowedAsync(Mixed("central").Folders, CancellationToken.None);
    }

    [Fact]
    public async Task Block_rejects_saving_with_an_actionable_error_and_allows_fixes()
    {
        RequireGit();
        await using var env = await TestEnvironment.CreateAsync();
        await SetPolicyAsync(env, WorktreeMixingPolicy.Block);

        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, Mixed("blocked"))));
        var message = Assert.Single(error.Errors["Folders[feat].Worktree"]);
        Assert.Contains("'main'", message);
        Assert.Contains("'feat'", message);
        Assert.Contains("Folders[main].Worktree", error.Errors.Keys);
        Assert.Contains("feature", message);
        Assert.Contains("own project", message);
        Assert.Contains("Ref", message);
        Assert.Contains("disable one of the folders", message);
        Assert.Null(await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(TestEnvironment.Admin, "blocked")));

        // Two folders of the same worktree and branch, or a disabled second worktree, are fine.
        var same = new Project
        {
            Id = "same", Name = "same", IndexingMode = IndexingMode.Manual,
            Folders =
            [
                new SourceFolder { Name = "docs", Path = Path.Combine(git.Main, "docs"), GitMode = GitMode.Auto, Kind = SourceKind.Documentation },
                new SourceFolder { Name = "all", Path = git.Main, GitMode = GitMode.Auto, Kind = SourceKind.Documentation },
            ],
        };
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, same));
        var disabled = Mixed("disabled");
        disabled.Folders[1].Enabled = false;
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, disabled));

        // Enabling the second worktree later is rejected as well.
        var stored = (await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(TestEnvironment.Admin, "disabled")))!;
        stored.Folders.Single(f => f.Name == "feat").Enabled = true;
        await Assert.ThrowsAsync<ValidationException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(TestEnvironment.Admin, stored)));
    }

    [Fact]
    public async Task Block_skips_indexing_a_project_configured_before_the_policy_applied()
    {
        RequireGit();
        await using var env = await TestEnvironment.CreateAsync();
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(TestEnvironment.Admin, Mixed("legacy")));
        await SetPolicyAsync(env, WorktreeMixingPolicy.Block);

        var run = await env.IndexAsync("legacy");
        Assert.Equal(IndexRunStatus.Failed, run.Status);
        Assert.Contains("worktrees or branches", run.Summary);
        var diagnostics = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking().Where(d => d.RunId == run.Id).ToListAsync());
        var skipped = Assert.Single(diagnostics, d => d.Component == "git");
        Assert.Equal(DiagnosticSeverity.Error, skipped.Severity);
        Assert.StartsWith("Indexing skipped:", skipped.Message);
        var documents = await env.WithScopeAsync(sp => sp.GetRequiredService<DocumentService>().ListAsync(TestEnvironment.Admin, "legacy", null, null, null, 0, 50, CancellationToken.None));
        Assert.Empty(documents);

        // Saving the unchanged configuration is rejected until it is fixed; disabling one worktree fixes it.
        var project = (await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(TestEnvironment.Admin, "legacy")))!;
        await Assert.ThrowsAsync<ValidationException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(TestEnvironment.Admin, project)));
        project.Folders.Single(f => f.Name == "feat").Enabled = false;
        await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(TestEnvironment.Admin, project));
        Assert.Equal(IndexRunStatus.Succeeded, (await env.IndexAsync("legacy")).Status);
    }
}
