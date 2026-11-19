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
    public async Task Create_project_dialog_suggests_an_id_validates_and_creates()
    {
        await GotoAsync("/projects");
        await Page.GetByRole(AriaRole.Button, new() { Name = "New project" }).First.ClickAsync();
        var dialog = Dialog;
        await Expect(dialog).ToBeVisibleAsync();
        var create = dialog.GetByRole(AriaRole.Button, new() { Name = "Create" });
        await Expect(create).ToBeDisabledAsync();

        // The id is suggested from the name (umlauts transliterated) until it is edited by hand.
        await dialog.GetByLabel("Name").FillAsync("Billing Größe Service");
        await Expect(dialog.GetByLabel("Project id")).ToHaveValueAsync("billing-groesse-service");

        // Invalid id: server-side validation shown on the field.
        await CommitFieldAsync(dialog.GetByLabel("Project id"), "Bad Id!");
        await create.ClickAsync();
        await Expect(dialog.GetByText("Use 1-63 lowercase letters", new() { Exact = false })).ToBeVisibleAsync();
        await ExpectSnackbarAsync("Please correct the highlighted fields.");

        // Duplicate id.
        await CommitFieldAsync(dialog.GetByLabel("Project id"), SeededServerFixture.ShopProject);
        await create.ClickAsync();
        await Expect(dialog.GetByText("A project with id 'shop' already exists.")).ToBeVisibleAsync();

        // Valid.
        await dialog.GetByLabel("Project id").FillAsync("billing");
        await dialog.GetByLabel("Description").FillAsync("Invoices and payments");
        await create.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects/billing$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Billing Größe Service", Level = 1 })).ToBeVisibleAsync();
        await ExpectSnackbarAsync("Project created. Add source folders next.");
        await Expect(Page.GetByText("Add at least one source folder to index this project.")).ToBeVisibleAsync();

        await GotoAsync("/projects");
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Billing Größe Service", Exact = true })).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Folders_are_validated_saved_edited_and_removed()
    {
        await Server.CreateProjectAsync("folders-test", "Folders test");
        var docs = Server.CopyExample("legacy-docs", "folders-test-docs");
        await GotoAsync("/projects/folders-test");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Add folder" }).ClickAsync();
        var folder = Folder("docs");
        await Expect(folder.GetByLabel("Folder name")).ToHaveValueAsync("docs");
        await Expect(Page.GetByText("Unsaved changes", new() { Exact = true })).ToBeVisibleAsync();

        // Missing, relative and non-existent paths are rejected by the server.
        await SaveAsync();
        await Expect(folder.GetByText("An absolute folder path is required.")).ToBeVisibleAsync();
        await folder.GetByLabel("Absolute path").FillAsync("relative/docs");
        await SaveAsync();
        await Expect(folder.GetByText("The path must be absolute (as seen by the server).")).ToBeVisibleAsync();
        await folder.GetByLabel("Absolute path").FillAsync(Path.Combine(Server.Root, "does-not-exist"));
        await SaveAsync();
        await Expect(folder.GetByText("The folder does not exist or is not accessible to the server.")).ToBeVisibleAsync();

        // Invalid extension.
        await folder.GetByLabel("Absolute path").FillAsync(docs);
        await folder.GetByLabel("Include extensions").FillAsync("md, t*t");
        await SaveAsync();
        await Expect(folder.GetByText("'.t*t' is not a valid file extension (e.g. .md).")).ToBeVisibleAsync();

        // Valid folder with include/exclude patterns.
        await folder.GetByLabel("Include extensions").FillAsync("md, .TXT");
        await folder.GetByLabel("Include extensions").PressAsync("Tab");
        await Expect(folder.Locator(".mud-chip").Filter(new() { HasText = ".md" })).ToBeVisibleAsync();
        await Expect(folder.Locator(".mud-chip").Filter(new() { HasText = ".txt" })).ToBeVisibleAsync();
        await folder.GetByLabel("Exclude patterns").FillAsync("drafts/\n*.tmp");
        await SelectAsync("Kind", "Mixed", folder);
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");
        await Expect(Page.GetByText("All changes are saved.")).ToBeVisibleAsync();

        // Persisted (reload).
        await GotoAsync("/projects/folders-test");
        folder = Folder("docs");
        await Expect(folder.GetByLabel("Absolute path")).ToHaveValueAsync(docs);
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
        await Expect(Page.Locator(".mud-input-control").Filter(new() { Has = Page.GetByLabel("Name", new() { Exact = true }) }).GetByText("Use 1-63")).ToHaveCountAsync(0);
        await Page.GetByTestId("folder-editor").GetByLabel("Folder name").FillAsync("manuals");
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");

        // Remove (never indexed: no confirmation needed).
        await Folder("manuals").GetByRole(AriaRole.Button, new() { Name = "Remove folder" }).ClickAsync();
        await Expect(Page.GetByText("Folders (0)")).ToBeVisibleAsync();
        await SaveAsync();
        // The snackbar of the previous save may still be visible: wait for the page state of this save.
        await Expect(Page.GetByText("All changes are saved.")).ToBeVisibleAsync();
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
        await GotoAsync("/projects/indexed-folder");

        await Folder("docs").GetByRole(AriaRole.Button, new() { Name = "Remove folder" }).ClickAsync();
        await ConfirmDialogAsync("Cancel");
        await Expect(Page.GetByText("Folders (1)")).ToBeVisibleAsync();

        await Folder("docs").GetByRole(AriaRole.Button, new() { Name = "Remove folder" }).ClickAsync();
        await ConfirmDialogAsync("Remove");
        await Expect(Page.GetByText("Folders (0)")).ToBeVisibleAsync();
        await SaveAsync();
        // The snackbar of the previous save may still be visible: wait for the page state of this save.
        await Expect(Page.GetByText("All changes are saved.")).ToBeVisibleAsync();
        await ExpectSnackbarAsync("Project saved.");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Project_links_can_be_added_saved_and_removed()
    {
        await Server.CreateProjectAsync("links-test", "Links test");
        await GotoAsync("/projects/links-test");
        await Expect(Page.GetByText("No linked projects.")).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Add link" }).ClickAsync();
        var links = LinksSection;
        await SelectAsync("Project", "Legacy docs (legacy)", links);
        await SelectAsync("Link type", "Shares database", links);
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");

        await GotoAsync("/projects/links-test");
        await Expect(LinksSection.GetByRole(AriaRole.Combobox, new() { Name = "Project" })).ToHaveTextAsync("Legacy docs (legacy)");
        await Expect(LinksSection.GetByRole(AriaRole.Combobox, new() { Name = "Link type" })).ToHaveTextAsync("Shares database");
        var stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "links-test"));
        var link = Assert.Single(stored!.Links);
        Assert.Equal((SeededServerFixture.LegacyProject, ProjectLinkKind.SharesDatabase), (link.LinkedProjectId, link.Kind));

        // Saving other changes keeps the link.
        await Page.GetByLabel("Description").FillAsync("Depends on the legacy database");
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");
        stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "links-test"));
        Assert.Single(stored!.Links);
        Assert.Equal("Depends on the legacy database", stored.Description);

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
        await GotoAsync("/projects/guard-test");
        await Expect(Page.GetByText("All changes are saved.")).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Save" })).ToBeDisabledAsync();

        var name = Page.GetByLabel("Name", new() { Exact = true });
        await name.FillAsync("Guard test (edited)");
        await Expect(Page.GetByText("Unsaved changes", new() { Exact = true })).ToBeVisibleAsync();

        // Discard restores the saved values.
        await Page.GetByRole(AriaRole.Button, new() { Name = "Discard changes" }).ClickAsync();
        await Expect(name).ToHaveValueAsync("Guard test");
        await Expect(Page.GetByText("All changes are saved.")).ToBeVisibleAsync();

        // Indexing with unsaved changes asks first.
        await name.FillAsync("Guard test (edited)");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Index now" }).ClickAsync();
        await Expect(Dialog.GetByText("You have unsaved changes. Indexing uses the saved configuration.")).ToBeVisibleAsync();
        await ConfirmDialogAsync("Cancel");

        // Leaving the page asks too; staying keeps the edit.
        await Page.Locator(".mud-navmenu").GetByRole(AriaRole.Link, new() { Name = "Search" }).ClickAsync();
        await Expect(Dialog.GetByText("Leave this page and discard them?", new() { Exact = false })).ToBeVisibleAsync();
        await ConfirmDialogAsync("Stay on this page");
        await Expect(Page).ToHaveURLAsync(new Regex("/projects/guard-test$"));
        await Expect(name).ToHaveValueAsync("Guard test (edited)");

        await Page.Locator(".mud-navmenu").GetByRole(AriaRole.Link, new() { Name = "Search" }).ClickAsync();
        await ConfirmDialogAsync("Leave without saving");
        await Expect(Page).ToHaveURLAsync(new Regex("/search$"));
        var stored = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "guard-test"));
        Assert.Equal("Guard test", stored!.Name);

        // Saved changes do not trigger the guard.
        await GotoAsync("/projects/guard-test");
        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Guard test (saved)");
        await SaveAsync();
        await ExpectSnackbarAsync("Project saved.");
        await Page.Locator(".mud-navmenu").GetByRole(AriaRole.Link, new() { Name = "Projects" }).ClickAsync();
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

        // From the project page (danger zone).
        await GotoAsync("/projects/delete-me-too");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Delete project" }).ClickAsync();
        await ConfirmDialogAsync("Delete");
        await Expect(Page).ToHaveURLAsync(new Regex("/projects$"));
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Delete me too", Exact = true })).ToHaveCountAsync(0);
        Assert.Null(await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "delete-me-too")));

        // Unknown project ids show a friendly message.
        await GotoAsync("/projects/delete-me-too");
        await Expect(Page.GetByText("Project \"delete-me-too\" was not found or you do not have access to it.")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    /// <summary>The folder editor showing a folder (by its heading, which is the folder name).</summary>
    private ILocator Folder(string name) =>
        Page.GetByTestId("folder-editor").Filter(new() { Has = Page.Locator(".mud-typography-subtitle1", new() { HasText = name }) });

    private ILocator LinksSection =>
        Page.Locator(".mud-paper").Filter(new() { Has = Page.GetByRole(AriaRole.Heading, new() { Name = "Linked projects" }) });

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
