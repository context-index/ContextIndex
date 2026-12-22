// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Project list and project editor: creation, folders, links, unsaved-changes guard, saving and deletion.</summary>
public sealed class ProjectTests(SeededServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<SeededServerFixture>(fixture, playwright), IClassFixture<SeededServerFixture>
{
    [Fact]
    public async Task Project_tabs_follow_anchors_keyboard_and_browser_history()
    {
        await GotoAsync("/projects/" + SeededServerFixture.ShopProject + "#project-folders");
        var sources = Page.Locator("[data-ui-id='projects.id.tab.sources']");
        await Expect(sources).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(Page.Locator("#project-folders")).ToBeFocusedAsync();
        await sources.PressAsync("End");
        await Expect(Page).ToHaveURLAsync(new Regex(@"\?tab=settings$"));
        await Expect(Page.Locator("#project-name")).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Settings", Exact = true }).PressAsync("Home");
        await Expect(Page.Locator("[data-ui-id='projects.id.tab.overview']")).ToBeFocusedAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"\?tab=overview$"));
        await Page.GoBackAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"\?tab=settings$"));
        await Expect(Page.Locator("#project-name")).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Create_project_wizard_suggests_an_id_validates_and_creates()
    {
        await GotoAsync("/projects");
        await Page.GetByRole(AriaRole.Link, new() { Name = "New project" }).First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects/new$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Add a project", Level = 1 })).ToBeVisibleAsync();
        var next = Page.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true });
        // "Next" stays enabled: without a name it lists the problem, marks the field and moves the focus there.
        await Expect(next).ToBeEnabledAsync();
        await next.ClickAsync();
        await Expect(Page.GetByTestId("validation-summary")).ToContainTextAsync("A name of 1-120 characters is required.");
        await Expect(Page.GetByLabel("Name", new() { Exact = true })).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(Page.GetByLabel("Name", new() { Exact = true })).ToBeFocusedAsync();

        // The id is suggested from the name (umlauts transliterated) until it is edited by hand.
        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Billing Größe Service");
        await Expect(Page.GetByLabel("Project id")).ToHaveValueAsync("billing-groesse-service");
        await Expect(Page.GetByTestId("validation-summary")).ToHaveCountAsync(0);

        // An invalid id is reported at the field while typing and blocks the wizard.
        await Page.GetByLabel("Project id").FillAsync("Bad Id!");
        await Expect(Page.Locator(".ci-field-error").Filter(new() { HasText = "Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit)." }))
            .ToBeVisibleAsync();
        await next.ClickAsync();
        await Expect(Page.GetByTestId("folders-code")).ToHaveCountAsync(0);
        await Expect(Page.GetByLabel("Project id")).ToBeFocusedAsync();

        // A duplicate id is rejected by the server on creation; the wizard returns to the details step and marks the field.
        await CommitFieldAsync(Page.GetByLabel("Project id"), SeededServerFixture.ShopProject);
        await WalkToReviewWithoutFoldersAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Create project", Exact = true }).ClickAsync();
        await Expect(Page.Locator(".ci-field-error").Filter(new() { HasText = "A project with id 'shop' already exists." })).ToBeVisibleAsync();
        await ExpectSnackbarAsync("Please correct the highlighted fields.");
        await Expect(Page.GetByTestId("validation-summary")).ToContainTextAsync("A project with id 'shop' already exists.");
        await Expect(Page.GetByLabel("Project id")).ToBeFocusedAsync();

        // Valid.
        await CommitFieldAsync(Page.GetByLabel("Project id"), "billing");
        await Page.GetByLabel("Description").FillAsync("Invoices and payments");
        await WalkToReviewWithoutFoldersAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Create and start indexing" })).ToBeDisabledAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Create project", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects/billing$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Billing Größe Service", Level = 1 })).ToBeVisibleAsync();
        await ExpectSnackbarAsync("Project created. Add source folders next.");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Sources" }).ClickAsync();
        await Expect(Page.GetByText("Add at least one source folder to index this project.")).ToBeVisibleAsync();

        await GotoAsync("/projects");
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Billing Größe Service", Exact = true })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task On_a_small_window_every_step_change_shows_the_new_question_from_its_top()
    {
        // Before: "Next" was pressed at the bottom of a long step and the page stayed scrolled down, so the schedule cards of the next
        // step were out of view and their default was kept unnoticed. Reduced motion: the scroll is instant.
        await Page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await Page.SetViewportSizeAsync(390, 700);
        await GotoAsync("/projects/new");
        await Page.EvaluateAsync("() => { window.__ciWizardShell = true; }");
        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Small Window");
        var next = Page.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true });
        await next.ClickAsync();
        await Expect(Page.GetByTestId("folders-code")).ToBeVisibleAsync();
        var remove = Page.GetByRole(AriaRole.Button, new() { Name = "Remove folder" });
        for (var count = await remove.CountAsync(); count > 0; count--)
        {
            await remove.First.ClickAsync();
            await Expect(remove).ToHaveCountAsync(count - 1);
        }
        var step = Page.Locator("#wizard-step");

        async Task ExpectQuestionAsync(string key, string question)
        {
            await Expect(step).ToHaveAttributeAsync("data-step", key);
            var heading = step.GetByRole(AriaRole.Heading, new() { Name = question, Exact = true });
            await Expect(heading).ToBeFocusedAsync();
            await Expect(heading).ToBeInViewportAsync();
            await Expect(step.Locator(".ci-radio-card").First).ToBeInViewportAsync(new() { Ratio = 1 });
            // Not hidden under the sticky top bar.
            var top = await heading.EvaluateAsync<double>("h => h.getBoundingClientRect().top");
            var bar = await Page.Locator(".ci-shell-topbar").EvaluateAsync<double>("b => b.getBoundingClientRect().bottom");
            Assert.True(top >= bar - 1, $"The heading starts at {top:0} px, under the top bar ending at {bar:0} px.");
        }

        async Task NextFromTheBottomAsync()
        {
            await Page.EvaluateAsync("() => window.scrollTo(0, document.documentElement.scrollHeight)");
            Assert.True(await Page.EvaluateAsync<double>("() => window.scrollY") > 0, "The step is not longer than the window.");
            await next.ClickAsync();
        }

        await NextFromTheBottomAsync();
        await ExpectQuestionAsync("schedule", "When should this project be indexed?");
        await NextFromTheBottomAsync();
        await ExpectQuestionAsync("database", "Where should the knowledge of this project be stored?");
        // Back and the stepper do the same.
        await Page.EvaluateAsync("() => window.scrollTo(0, document.documentElement.scrollHeight)");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Back", Exact = true }).ClickAsync();
        await ExpectQuestionAsync("schedule", "When should this project be indexed?");
        await Page.Locator(".ci-step[data-ui-key=database] button").ClickAsync();
        await ExpectQuestionAsync("database", "Where should the knowledge of this project be stored?");
        // The summary card names the choices that are kept.
        var summary = Page.GetByTestId("wizard-summary-choices");
        await Expect(summary.Locator("[data-ui-key=schedule]")).ToHaveTextAsync("System default");
        await Expect(summary.Locator("[data-ui-key=database]")).ToHaveTextAsync("SQLite");
        // Only the page content changed: the shell was not loaded again.
        Assert.True(await Page.EvaluateAsync<bool>("() => window.__ciWizardShell === true"));
        await AssertHealthyAsync();
    }

    /// <summary>From the details step: removes the initial (empty) folder rows and walks through schedule, database and embedding model to the review step.</summary>
    private async Task WalkToReviewWithoutFoldersAsync()
    {
        var next = Page.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true });
        await next.ClickAsync();
        await Expect(Page.GetByTestId("folders-code")).ToBeVisibleAsync();
        var remove = Page.GetByRole(AriaRole.Button, new() { Name = "Remove folder" });
        for (var count = await remove.CountAsync(); count > 0; count--)
        {
            await remove.First.ClickAsync();
            await Expect(remove).ToHaveCountAsync(count - 1);
        }
        foreach (var step in new[] { "schedule", "database", "embedding", "review" })
        {
            await next.ClickAsync();
            await Expect(Page.Locator("#wizard-step")).ToHaveAttributeAsync("data-step", step);
        }
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Create project", Exact = true })).ToBeVisibleAsync();
    }

    [Fact]
    public async Task Folders_are_validated_saved_edited_and_removed()
    {
        await Server.CreateProjectAsync("folders-test", "Folders test");
        var docs = Server.CopyExample("legacy-docs", "folders-test-docs");
        await GotoAsync("/projects/folders-test?tab=sources");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Add folder" }).ClickAsync();
        var folder = Folder("docs");
        await Expect(folder.GetByLabel("Folder name")).ToHaveValueAsync("docs");
        await Expect(Page.GetByText("Unsaved changes", new() { Exact = true })).ToBeVisibleAsync();

        // Missing, relative and non-existent paths are rejected by the server.
        await SaveAsync();
        await Expect(folder.GetByText("An absolute folder path is required.")).ToBeVisibleAsync();
        await folder.GetByLabel("Absolute path", new() { Exact = true }).FillAsync("relative/docs");
        await SaveAsync();
        await Expect(folder.GetByText("The path must be absolute (as seen by the server).")).ToBeVisibleAsync();
        await folder.GetByLabel("Absolute path", new() { Exact = true }).FillAsync(Path.Combine(Server.Root, "does-not-exist"));
        await SaveAsync();
        await Expect(folder.GetByText("The folder does not exist or is not accessible to the server.")).ToBeVisibleAsync();

        // Invalid extension.
        await folder.GetByLabel("Absolute path", new() { Exact = true }).FillAsync(docs);
        await folder.GetByLabel("Include extensions").FillAsync("md, t*t");
        await SaveAsync();
        await Expect(folder.GetByText("'.t*t' is not a valid file extension (e.g. .md).")).ToBeVisibleAsync();

        // Valid folder with include/exclude patterns.
        await folder.GetByLabel("Include extensions").FillAsync("md, .TXT");
        await folder.GetByLabel("Include extensions").PressAsync("Tab");
        await Expect(folder.Locator(".ci-chip").Filter(new() { HasText = ".md" })).ToBeVisibleAsync();
        await Expect(folder.Locator(".ci-chip").Filter(new() { HasText = ".txt" })).ToBeVisibleAsync();
        await folder.GetByLabel("Exclude patterns").FillAsync("drafts/\n*.tmp");
        await SelectAsync("Kind", "Mixed", folder);
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");
        await Expect(Page.Locator("[data-ui-id='projects.id.save-bar']")).ToHaveCountAsync(0);

        // Persisted (reload).
        await GotoAsync("/projects/folders-test?tab=sources");
        folder = Folder("docs");
        await Expect(folder.GetByLabel("Absolute path", new() { Exact = true })).ToHaveValueAsync(docs);
        await Expect(folder.GetByLabel("Include extensions")).ToHaveValueAsync(".md, .txt");
        await Expect(folder.GetByLabel("Exclude patterns")).ToHaveValueAsync("drafts/\n*.tmp");
        var stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "folders-test"));
        var storedFolder = Assert.Single(stored!.Folders);
        Assert.Equal([".md", ".txt"], storedFolder.IncludeExtensions);
        Assert.Equal(["drafts/", "*.tmp"], storedFolder.ExcludePatterns);

        // Edit: an invalid folder name is reported on the field, a valid one is saved.
        await folder.GetByLabel("Folder name").FillAsync("Bad Name");
        await SaveAsync();
        await Expect(Page.GetByTestId("folder-editor").GetByText("Use 1-63 lowercase letters, digits, '-' or '_'.")).ToBeVisibleAsync();
        // The project's own Name field is not marked invalid by the folder's error.
        await Expect(Page.Locator(".ci-field").Filter(new() { Has = Page.GetByLabel("Name", new() { Exact = true }) }).GetByText("Use 1-63")).ToHaveCountAsync(0);
        await Page.GetByTestId("folder-editor").GetByLabel("Folder name").FillAsync("manuals");
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");

        // Remove (never indexed: no confirmation needed).
        await Folder("manuals").GetByRole(AriaRole.Button, new() { Name = "Remove folder" }).ClickAsync();
        await Expect(Page.GetByText("Folders (0)")).ToBeVisibleAsync();
        await SaveAsync();
        // The snackbar of the previous save may still be visible: wait for the page state of this save.
        await Expect(Page.Locator("[data-ui-id='projects.id.save-bar']")).ToHaveCountAsync(0);
        await ExpectSnackbarAsync("Project saved.");
        stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "folders-test"));
        Assert.Empty(stored!.Folders);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Removing_an_indexed_folder_asks_for_confirmation()
    {
        var docs = Server.CopyExample("legacy-docs", "indexed-folder-docs");
        await Server.CreateProjectAsync("indexed-folder", "Indexed folder", ("docs", docs, SourceKind.Documentation));
        await Server.IndexAndWaitAsync("indexed-folder");
        await GotoAsync("/projects/indexed-folder?tab=sources");

        await Folder("docs").GetByRole(AriaRole.Button, new() { Name = "Remove folder" }).ClickAsync();
        await ConfirmDialogAsync("Cancel");
        await Expect(Page.GetByText("Folders (1)")).ToBeVisibleAsync();

        await Folder("docs").GetByRole(AriaRole.Button, new() { Name = "Remove folder" }).ClickAsync();
        await ConfirmDialogAsync("Remove");
        await Expect(Page.GetByText("Folders (0)")).ToBeVisibleAsync();
        await SaveAsync();
        // The snackbar of the previous save may still be visible: wait for the page state of this save.
        await Expect(Page.Locator("[data-ui-id='projects.id.save-bar']")).ToHaveCountAsync(0);
        await ExpectSnackbarAsync("Project saved.");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Project_links_can_be_added_saved_and_removed()
    {
        await Server.CreateProjectAsync("links-test", "Links test");
        await GotoAsync("/projects/links-test?tab=sources");
        await Expect(Page.GetByText("No linked projects.")).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Add link" }).ClickAsync();
        var links = LinksSection;
        await SelectAsync("Project", "Legacy docs (legacy)", links);
        await SelectAsync("Link type", "Shares database", links);
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");

        await GotoAsync("/projects/links-test?tab=sources");
        await Expect(SelectedOption("Project", LinksSection)).ToHaveTextAsync("Legacy docs (legacy)");
        await Expect(SelectedOption("Link type", LinksSection)).ToHaveTextAsync("Shares database");
        var stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "links-test"));
        var link = Assert.Single(stored!.Links);
        Assert.Equal((SeededServerFixture.LegacyProject, ProjectLinkKind.SharesDatabase), (link.LinkedProjectId, link.Kind));

        // Save an edit made on another tab, then return to the link.
        await Page.Locator("[data-ui-id='projects.id.tab.settings']").ClickAsync();
        await Page.GetByLabel("Description").FillAsync("Depends on the legacy database");
        await Page.Locator("[data-ui-id='projects.id.tab.sources']").ClickAsync();
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");
        stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "links-test"));
        Assert.Single(stored!.Links);
        Assert.Equal("Depends on the legacy database", stored.Description);

        await Page.Locator("[data-ui-id='projects.id.tab.sources']").ClickAsync();
        await LinksSection.GetByRole(AriaRole.Button, new() { Name = "Remove link" }).ClickAsync();
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");
        await Expect(Page.GetByText("No linked projects.")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Unsaved_changes_are_indicated_guarded_and_can_be_discarded()
    {
        var docs = Server.CopyExample("legacy-docs", "guard-docs");
        await Server.CreateProjectAsync("guard-test", "Guard test", ("docs", docs, SourceKind.Documentation));
        await GotoAsync("/projects/guard-test?tab=settings");
        await Expect(Page.Locator("[data-ui-id='projects.id.save-bar']")).ToHaveCountAsync(0);

        var name = Page.GetByLabel("Name", new() { Exact = true });
        await name.FillAsync("Guard test (edited)");
        await Expect(Page.GetByText("Unsaved changes", new() { Exact = true })).ToBeVisibleAsync();

        // Discard restores the saved values.
        await Page.GetByRole(AriaRole.Button, new() { Name = "Discard changes" }).ClickAsync();
        await Expect(name).ToHaveValueAsync("Guard test");
        await Expect(Page.Locator("[data-ui-id='projects.id.save-bar']")).ToHaveCountAsync(0);

        // Indexing with unsaved changes asks first.
        await name.FillAsync("Guard test (edited)");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Index now" }).ClickAsync();
        await Expect(Dialog.GetByText("You have unsaved changes. Indexing uses the saved configuration.")).ToBeVisibleAsync();
        await ConfirmDialogAsync("Cancel");

        // Leaving the page asks too; staying keeps the edit.
        await Page.Locator("[data-testid=side-nav]").GetByRole(AriaRole.Link, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Dialog.GetByText("Leave this page and discard them?", new() { Exact = false })).ToBeVisibleAsync();
        await ConfirmDialogAsync("Stay on this page");
        await Expect(Page).ToHaveURLAsync(new Regex(@"/projects/guard-test\?tab=settings$"));
        await Expect(name).ToHaveValueAsync("Guard test (edited)");

        await Page.Locator("[data-testid=side-nav]").GetByRole(AriaRole.Link, new() { Name = "Search", Exact = true }).ClickAsync();
        await ConfirmDialogAsync("Leave without saving");
        await Expect(Page).ToHaveURLAsync(new Regex("/search$"));
        var stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "guard-test"));
        Assert.Equal("Guard test", stored!.Name);

        // Saved changes do not trigger the guard.
        await GotoAsync("/projects/guard-test?tab=settings");
        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Guard test (saved)");
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");
        await Page.Locator("[data-testid=side-nav]").GetByRole(AriaRole.Link, new() { Name = "Projects" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Guard test (saved)", Exact = true })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Projects_are_deleted_only_after_confirmation()
    {
        await Server.CreateProjectAsync("delete-me", "Delete me");
        await Server.CreateProjectAsync("delete-me-too", "Delete me too");

        // From the list.
        await GotoAsync("/projects");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Delete project Delete me", Exact = true }).ClickAsync();
        await Expect(Dialog.GetByText("Delete the project \"Delete me\"", new() { Exact = false })).ToBeVisibleAsync();
        await ConfirmDialogAsync("Cancel");
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Delete me", Exact = true })).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Delete project Delete me", Exact = true }).ClickAsync();
        await ConfirmDialogAsync("Delete");
        await ExpectSnackbarAsync("Project \"Delete me\" deleted. Source files were not touched.");
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Delete me", Exact = true })).ToHaveCountAsync(0);
        // The project's database went with it (nothing is left for a storage cleanup).
        var databases = await Server.WithScopeAsync(sp => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().ProjectDatabases.Where(d => d.ProjectId == "delete-me")));
        Assert.All(databases, d => Assert.Equal(ContextIndex.Infrastructure.Storage.ProjectDatabaseStates.Deleted, d.State));
        Assert.All(databases, d => Assert.False(File.Exists(Path.Combine(Server.DataDirectory, "projects", d.Location))));
        Assert.Equal(ProjectDeletionStates.Completed,
            (await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetDeletionAsync(AppServer.AdminScope, "delete-me")))!.State);

        // From the project page (danger zone).
        await GotoAsync("/projects/delete-me-too?tab=settings");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Delete project" }).ClickAsync();
        await ConfirmDialogAsync("Delete");
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Delete me too", Exact = true })).ToHaveCountAsync(0);
        Assert.Null(await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "delete-me-too")));

        // Unknown project ids show a friendly message.
        await GotoAsync("/projects/delete-me-too?tab=settings");
        await Expect(Page.GetByText("Project \"delete-me-too\" was not found or you do not have access to it.")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    /// <summary>The folder editor showing a folder (by its heading, which is the folder name).</summary>
    private ILocator Folder(string name) =>
        Page.GetByTestId("folder-editor").Filter(new() { Has = Page.Locator(".ci-folder-name", new() { HasText = name }) });

    private ILocator LinksSection =>
        Page.Locator(".ci-section").Filter(new() { Has = Page.GetByRole(AriaRole.Heading, new() { Name = "Linked projects" }) });

    private async Task SaveAsync() => await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();

    /// <summary>
    /// Types a value and leaves the field so the circuit has the committed value before the next click (clicking right
    /// after typing could submit the previous value on a busy runner).
    /// </summary>
    private static async Task CommitFieldAsync(ILocator field, string value)
    {
        await field.FillAsync(value);
        await field.PressAsync("Tab");
        // The id field normalizes to lower case when it is committed.
        await Expect(field).ToHaveValueAsync(new Regex("^" + Regex.Escape(value) + "$", RegexOptions.IgnoreCase));
    }
}
