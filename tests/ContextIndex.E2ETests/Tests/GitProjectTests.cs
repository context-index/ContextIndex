using System.Diagnostics;
using System.Text;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Git-aware project editing: the folder editor's Git fields (branch, commit, uncommitted files, linked worktree,
/// worktree table), the worktree-mixing alert, and the blocking policy's validation message on save.
/// </summary>
public sealed class GitProjectTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    private static readonly bool GitAvailable = Probe();

    private (string Main, string Feature) CreateRepository(string name)
    {
        var root = Path.Combine(Server.Root, "git-" + name);
        var main = Path.Combine(root, "repo");
        var feature = Path.Combine(root, "repo-feature");
        Directory.CreateDirectory(main);
        Git(main, "init", "-q", "-b", "main");
        Write(main, "docs/alpha.md", "# Alpha\n\nCommitted alpha text.\n");
        Git(main, "add", "-A");
        Git(main, "commit", "-q", "-m", "initial");
        Git(main, "worktree", "add", "-q", "-b", "feature", feature);
        Write(main, "docs/draft.md", "# Draft\n\nUntracked draft.\n");
        return (main, feature);
    }

    [Fact]
    public async Task Folder_editor_shows_git_fields_and_the_worktree_mixing_warning()
    {
        Assert.SkipUnless(GitAvailable, "The git CLI is not installed.");
        var (main, feature) = CreateRepository("warn");
        await CreateGitProjectAsync("git-warn", ("main", main), ("feat", feature));
        await GotoAsync("/projects/git-warn");

        var mainFolder = Folder("main");
        await Expect(mainFolder.GetByText("main", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(mainFolder.GetByText("1 uncommitted files")).ToBeVisibleAsync();
        await Expect(mainFolder.GetByRole(AriaRole.Columnheader, new() { Name = "Worktree" })).ToBeVisibleAsync();
        var featureFolder = Folder("feat");
        await Expect(featureFolder.GetByText("linked worktree")).ToBeVisibleAsync();
        await Expect(featureFolder.GetByText("feature", new() { Exact = true }).First).ToBeVisibleAsync();

        var alert = Page.GetByTestId("worktree-mixing");
        await Expect(alert).ToBeVisibleAsync();
        await Expect(alert).ToContainTextAsync("Folders feat, main are different worktrees or branches (feature, main)");
        await Expect(alert).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("mud-alert-.*warning"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Blocking_policy_rejects_saving_a_mixed_project_with_an_actionable_message()
    {
        Assert.SkipUnless(GitAvailable, "The git CLI is not installed.");
        var (main, feature) = CreateRepository("block");
        await CreateGitProjectAsync("git-block", ("main", main));
        await SetPolicyAsync(WorktreeMixingPolicy.Block);
        try
        {
            await GotoAsync("/projects/git-block");
            await Page.GetByRole(AriaRole.Button, new() { Name = "Add folder" }).ClickAsync();
            var added = Page.GetByTestId("folder-editor").Nth(1);
            await added.GetByLabel("Folder name").FillAsync("feat");
            await added.GetByLabel("Absolute path").FillAsync(feature);
            await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

            await Expect(added.GetByText("this server blocks mixing them in one project", new() { Exact = false })).ToBeVisibleAsync();
            await Expect(added.GetByText("Put each worktree/branch into its own project", new() { Exact = false })).ToBeVisibleAsync();
            await ExpectSnackbarAsync("Please correct the highlighted fields.");
            var stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "git-block"));
            Assert.Single(stored!.Folders);

            // The project page explains the block as an error once the Git information is loaded.
            await Page.GetByRole(AriaRole.Button, new() { Name = "Refresh Git info" }).ClickAsync();
            var alert = Page.GetByTestId("worktree-mixing");
            await Expect(alert).ToContainTextAsync("This server blocks mixing them in one project");
            await Expect(alert).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("mud-alert-.*error"));
            await AssertHealthyAsync();
        }
        finally
        {
            await SetPolicyAsync(WorktreeMixingPolicy.Automatic);
        }
    }

    private Task<Project> CreateGitProjectAsync(string id, params (string Name, string Path)[] folders) => Server.WithScopeAsync(sp =>
        sp.GetRequiredService<ProjectService>().CreateAsync(AppServer.AdminScope, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Manual,
            Folders = folders.Select(f => new SourceFolder { Name = f.Name, Path = f.Path, Kind = SourceKind.Documentation, GitMode = GitMode.Auto }).ToList(),
        }));

    private Task SetPolicyAsync(WorktreeMixingPolicy policy) => Server.WithScopeAsync(async sp =>
    {
        var store = sp.GetRequiredService<ISettingsStore>();
        var settings = await store.GetAsync();
        settings.WorktreeMixing = policy;
        await store.SaveAsync(settings, "e2e");
    });

    private ILocator Folder(string name) =>
        Page.GetByTestId("folder-editor").Filter(new() { Has = Page.Locator(".mud-typography-subtitle1", new() { HasText = name }) });

    private static void Write(string root, string relative, string content)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
    }

    private static string Git(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var setting in new[] { "user.name=ContextIndex Tests", "user.email=tests@example.invalid", "commit.gpgsign=false", "core.autocrlf=false" })
        {
            start.ArgumentList.Add("-c");
            start.ArgumentList.Add(setting);
        }
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {error}");
        return output.Result;
    }

    private static bool Probe()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("git", "--version") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true });
            process!.WaitForExit(10_000);
            return process.ExitCode == 0;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
