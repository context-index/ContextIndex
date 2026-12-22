// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Settings;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Three indexed projects (Alpha and Beta follow the default, Gamma uses the "Hash B" profile), a second hash profile and an
/// installed catalog model (Snowflake Arctic Embed; fake files: no project is indexed with it).
/// </summary>
public sealed class ProjectEmbeddingServerFixture : ServerFixture
{
    public const string HashB = "Hash B";

    protected override async Task SeedAsync(AppServer app)
    {
        await app.WithScopeAsync(async sp =>
        {
            await sp.GetRequiredService<IEmbeddingProfileStore>().SaveAsync(new EmbeddingProfile
            {
                Id = "hash-b", DisplayName = HashB, Provider = HashEmbeddingProviderFactory.Id, Model = "hash-b", Dimensions = 64, Enabled = true,
            });
            sp.GetRequiredService<IEmbeddingService>().Invalidate();
            var model = ModelCatalog.Find(ModelCatalog.ArcticEmbedId)!;
            var directory = Path.Combine(sp.GetRequiredService<IDataPaths>().ModelsDirectory, ModelCatalog.SafeDirectoryName(model.Id));
            Directory.CreateDirectory(directory);
            foreach (var file in model.Files) await File.WriteAllTextAsync(Path.Combine(directory, file.LocalName), "x");
        });
        foreach (var (id, name, profile) in new[] { ("alpha", "Alpha Shop", (string?)null), ("beta", "Beta Billing", null), ("gamma", "Gamma Legacy", "hash-b") })
        {
            var docs = app.CopyExample("legacy-docs", "docs-" + id);
            await app.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(AppServer.AdminScope, new Project
            {
                Id = id, Name = name, IndexingMode = IndexingMode.Manual, EmbeddingProfileId = profile,
                Folders = [new SourceFolder { Name = "docs", Path = docs, Kind = SourceKind.Documentation, GitMode = GitMode.None }],
            }));
            Assert.Equal(IndexRunStatus.Succeeded, (await app.IndexAndWaitAsync(id)).Status);
        }
    }
}

/// <summary>
/// Embedding model per project: choosing it when creating a project, the projects tab of the embedding models page (search,
/// filter, URL state), changing one project, the selected projects and all projects (both confirmations, cancel path),
/// both themes and a phone-sized screen.
/// </summary>
public sealed class ProjectEmbeddingTests(ProjectEmbeddingServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ProjectEmbeddingServerFixture>(fixture, playwright), IClassFixture<ProjectEmbeddingServerFixture>
{
    private const string ArcticName = "Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)";

    private ILocator Rows => Page.GetByTestId("project-embedding-row");
    private ILocator Row(string name) => Rows.Filter(new() { HasText = name });
    private ILocator ChangeDialog => Page.GetByTestId("project-embedding-dialog");
    private ILocator ConfirmDialog => Page.GetByTestId("project-embedding-confirm-dialog");

    private static ILocator Choice(ILocator scope, string key) => scope.Locator($"[data-testid=embedding-choice][data-key='{key}']");

    /// <summary>
    /// Chooses the scope of the change of all projects and waits until its preview is back. The choice computes the preview again, Continue is
    /// disabled meanwhile and a click on it is ignored (ProjectEmbeddingsPanel.ContinueToConfirm). The counts of the earlier preview can be
    /// the same as the new ones ("1 already uses this model · 0 keep their own profile" with and without own profiles), so waiting for the
    /// text alone clicked Continue while the preview was computed, and the confirmation never opened.
    /// </summary>
    private async Task ChooseScopeAsync(string label)
    {
        var card = ChangeDialog.Locator("label.ci-radio-card", new() { HasText = label });
        await card.ClickAsync();
        // The server rendered the choice (with Continue disabled while the preview is computed), then the preview arrived.
        await Expect(card).ToHaveClassAsync(new Regex(@"\bci-radio-card-selected\b"));
        await Expect(ChangeDialog.GetByTestId("project-embedding-continue")).ToBeEnabledAsync();
    }

    /// <summary>
    /// Tests run in any order: restore the seeded assignments (Gamma uses Hash B, every other project follows the default). This includes
    /// the projects other tests of the class created with their own model (Delta Search with Arctic, the picker projects): left as they
    /// were, they changed the counts of the bulk dialog ("1 keeps its own profile") depending on which tests had run before.
    /// </summary>
    private Task ResetAssignmentsAsync() => Server.WithScopeAsync(async sp =>
    {
        var db = sp.GetRequiredService<IProjectsDb>();
        foreach (var project in await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(db.Projects))
            project.EmbeddingProfileId = project.Id == "gamma" ? "hash-b" : null;
        await db.SaveChangesAsync();
        sp.GetRequiredService<IEmbeddingService>().Invalidate();
    });

    /// <summary>
    /// From the details step to the wizard's embedding model step: the sources step without folders (the initial empty rows removed),
    /// the schedule and the database with their defaults.
    /// </summary>
    private async Task SkipFoldersAsync(ILocator next)
    {
        await next.ClickAsync();
        await Expect(Page.GetByTestId("folders-code")).ToBeVisibleAsync();
        var remove = Page.GetByRole(AriaRole.Button, new() { Name = "Remove folder" });
        for (var count = await remove.CountAsync(); count > 0; count--)
        {
            await remove.First.ClickAsync();
            await Expect(remove).ToHaveCountAsync(count - 1);
        }
        foreach (var step in new[] { "schedule", "database", "embedding" })
        {
            await next.ClickAsync();
            await Expect(Page.Locator("#wizard-step")).ToHaveAttributeAsync("data-step", step);
        }
    }

    private async Task OpenProjectsTabAsync(string query = "")
    {
        await ResetAssignmentsAsync();
        await GotoAsync("/admin/models?tab=projects" + query);
        await Expect(Page.GetByRole(AriaRole.Tab, new() { Name = "Vector spaces" })).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(Page.GetByTestId("project-embeddings-table")).ToBeVisibleAsync();
        await WaitForLoadedAsync();
    }

    [Fact]
    public async Task A_project_is_created_with_a_chosen_catalog_model()
    {
        await GotoAsync("/projects/new");
        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Delta Search");
        await Expect(Page.GetByLabel("Project id")).ToHaveValueAsync("delta-search");
        var next = Page.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true });
        await SkipFoldersAsync(next);

        // "Follow the system default" is preselected and names the current default; the default model is offered once more only as
        // "Pin …" (never as a second identical card). Not installed catalog models are disabled, grouped and highlighted with a
        // download link that opens the models page in a new tab.
        var picker = Page.GetByTestId("project-embedding");
        await Expect(Choice(picker, "default")).ToHaveAttributeAsync("data-selected", "true");
        await Expect(Choice(picker, "default")).ToContainTextAsync("Follow the system default");
        await Expect(picker.GetByTestId("embedding-default-model")).ToContainTextAsync("Local multilingual (default)");
        await Expect(Choice(picker, "default").GetByTestId("embedding-choice-default")).ToHaveTextAsync("Default");
        await Expect(Choice(picker, "profile:default")).ToContainTextAsync("Pin Local multilingual (default)");
        await Expect(picker.GetByTestId("embedding-group").Locator("[data-key='profile:default']")).ToHaveCountAsync(0);
        var gemma = Choice(picker, "model:embeddinggemma-300m");
        await Expect(gemma.Locator("input")).ToBeDisabledAsync();
        await Expect(gemma.GetByTestId("embedding-choice-not-installed")).ToHaveAttributeAsync("data-status", "warning");
        var download = gemma.GetByTestId("embedding-choice-download").GetByRole(AriaRole.Link, new() { Name = "Download" });
        await Expect(download).ToHaveAttributeAsync("href", "/admin/models");
        await Expect(download).ToHaveAttributeAsync("target", "_blank");
        await Expect(picker.Locator("[data-testid=embedding-group][data-group=missing]").Locator("[data-key='model:embeddinggemma-300m']")).ToHaveCountAsync(1);
        var arctic = Choice(picker, "model:snowflake-arctic-embed-l-v2.0");
        await Expect(arctic).ToContainTextAsync("Creates a profile");
        await Expect(arctic.GetByTestId("embedding-choice-estimate")).ToContainTextAsync("chunks per second on this machine");
        await arctic.Locator("input").CheckAsync();
        await Expect(arctic).ToHaveAttributeAsync("data-selected", "true");

        await next.ClickAsync();
        await Expect(Page.GetByTestId("review-embedding")).ToHaveTextAsync(ArcticName);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Create project", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/projects/delta-search$"));

        await Page.Locator("[data-ui-id='projects.id.tab.search']").ClickAsync();
        // The project page shows the created profile as the current (and selected) choice.
        var current = Choice(Page.GetByTestId("embedding-picker"), "profile:snowflake-arctic-embed-l-v2.0");
        await Expect(current).ToHaveAttributeAsync("data-selected", "true");
        await Expect(current.GetByTestId("embedding-choice-current")).ToBeVisibleAsync();
        var created = await Server.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(AppServer.AdminScope, "delta-search"));
        Assert.Equal("snowflake-arctic-embed-l-v2.0", created!.EmbeddingProfileId);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_projects_tab_searches_filters_and_keeps_its_state_in_the_url()
    {
        await ResetAssignmentsAsync();
        await GotoAsync("/admin/models");
        await Expect(Page.GetByTestId("model-entry").First).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vector spaces" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/admin/models\\?tab=vector-spaces$"));
        await Expect(Row("Alpha Shop")).ToBeVisibleAsync();
        await Expect(Row("Gamma Legacy")).ToBeVisibleAsync();
        // Every row shows embedded/total chunks and its last indexing; actions are buttons, "Default" is a badge.
        await Expect(Row("Alpha Shop").GetByTestId("project-embedding-progress")).ToContainTextAsync("chunks with vectors");
        await Expect(Row("Alpha Shop").GetByRole(AriaRole.Button, new() { Name = "Change the embedding model of Alpha Shop" })).ToBeVisibleAsync();

        await Page.GetByLabel("Search projects").FillAsync("gamma");
        await Expect(Rows).ToHaveCountAsync(1);
        await Expect(Row("Gamma Legacy")).ToContainTextAsync(ProjectEmbeddingServerFixture.HashB);
        await Expect(Page).ToHaveURLAsync(new Regex("tab=vector-spaces&q=gamma"));

        // Reloading keeps the tab and the search.
        await GotoAsync(CurrentPath);
        await Expect(Page.GetByLabel("Search projects")).ToHaveValueAsync("gamma");
        await Expect(Rows).ToHaveCountAsync(1);

        // Searching by model name; then filtering by model.
        await Page.GetByLabel("Search projects").FillAsync("hash-b");
        await Expect(Row("Gamma Legacy")).ToBeVisibleAsync();
        await Page.GetByLabel("Search projects").FillAsync("");
        await SelectAsync("Model", "Following the default");
        await Expect(Page).ToHaveURLAsync(new Regex("model=default"));
        await Expect(Rows.Filter(new() { HasNot = Page.GetByTestId("project-embedding-default") })).ToHaveCountAsync(0);
        await SelectAsync("Model", "All models");
        await Expect(Page).Not.ToHaveURLAsync(new Regex("model="));

        // The models tab keeps its content.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Embedding models" }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex(@"/admin/models\?tab=models$"));
        await Expect(Page.GetByTestId("profile-table")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task One_project_and_the_selected_projects_change_their_model()
    {
        await OpenProjectsTabAsync();
        await Row("Beta Billing").GetByRole(AriaRole.Button, new() { Name = "Change the embedding model of Beta Billing" }).ClickAsync();
        await Expect(ChangeDialog).ToBeVisibleAsync();
        await Expect(ChangeDialog.GetByRole(AriaRole.Heading, new() { Name = "Change the embedding model of Beta Billing" })).ToBeVisibleAsync();
        var apply = ChangeDialog.GetByRole(AriaRole.Button, new() { Name = "Change model", Exact = true });
        await Expect(apply).ToBeDisabledAsync();
        await Choice(ChangeDialog, "profile:hash-b").Locator("input").CheckAsync();
        await Expect(ChangeDialog.GetByTestId("project-embedding-affected")).ToContainTextAsync("1 project changes");
        await Expect(ChangeDialog.GetByTestId("project-embedding-estimate")).ToContainTextAsync("chunks need new vectors");
        await Expect(ChangeDialog.GetByLabel("Re-embed now (queue indexing runs for the affected projects)")).ToBeCheckedAsync();
        await apply.ClickAsync();
        await ExpectSnackbarAsync("Embedding model changed for 1 project.");
        await Expect(ChangeDialog).ToBeHiddenAsync();
        await Expect(Row("Beta Billing")).ToContainTextAsync(ProjectEmbeddingServerFixture.HashB);
        await Expect(Row("Beta Billing").GetByTestId("project-embedding-default")).ToHaveCountAsync(0);

        // Selected projects: Alpha and Beta back to the default, without re-embedding.
        await Row("Alpha Shop").GetByLabel("Select Alpha Shop").CheckAsync();
        await Row("Beta Billing").GetByLabel("Select Beta Billing").CheckAsync();
        await Page.GetByTestId("project-embeddings-change-selected").ClickAsync();
        await Expect(ChangeDialog.GetByRole(AriaRole.Heading, new() { Name = "Change the embedding model of 2 projects" })).ToBeVisibleAsync();
        await Choice(ChangeDialog, "default").Locator("input").CheckAsync();
        await Expect(ChangeDialog.GetByTestId("project-embedding-affected")).ToContainTextAsync(new Regex("projects? changes?"));
        await ChangeDialog.GetByRole(AriaRole.Button, new() { Name = "Change model", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Embedding model changed for");
        await Expect(Row("Beta Billing").GetByTestId("project-embedding-default")).ToBeVisibleAsync();
        await Expect(Row("Alpha Shop").GetByTestId("project-embedding-default")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task All_projects_change_only_after_the_second_confirmation()
    {
        await OpenProjectsTabAsync();
        var changeAll = Page.GetByRole(AriaRole.Button, new() { Name = "Change all projects" });

        // Cancel path: the phrase must match, and cancelling changes nothing.
        await changeAll.ClickAsync();
        await Expect(ChangeDialog.GetByRole(AriaRole.Heading, new() { Name = "Change the embedding model of all projects" })).ToBeVisibleAsync();
        await Choice(ChangeDialog, "profile:hash-b").Locator("input").CheckAsync();
        await ChooseScopeAsync("Keep own profiles");
        // Gamma already uses Hash B; no project has another own profile (whatever the other tests created, see ResetAssignmentsAsync).
        await Expect(ChangeDialog.GetByTestId("project-embedding-affected")).ToContainTextAsync("1 already uses this model · 0 keep their own profile");
        await ChangeDialog.GetByRole(AriaRole.Button, new() { Name = "Continue" }).ClickAsync();
        await Expect(ConfirmDialog).ToBeVisibleAsync();
        await Expect(ChangeDialog).ToBeHiddenAsync();
        var confirm = ConfirmDialog.GetByRole(AriaRole.Button, new() { Name = "Change all projects" });
        await Expect(confirm).ToBeDisabledAsync();
        await ConfirmDialog.GetByLabel("Type CHANGE ALL to confirm").FillAsync("change all");
        await Expect(confirm).ToBeDisabledAsync();
        await ConfirmDialog.GetByRole(AriaRole.Button, new() { Name = "Back" }).ClickAsync();
        await Expect(ChangeDialog).ToBeVisibleAsync();
        await Expect(Choice(ChangeDialog, "profile:hash-b")).ToHaveAttributeAsync("data-selected", "true");
        await ChangeDialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(ChangeDialog).ToBeHiddenAsync();
        await Expect(Row("Gamma Legacy").GetByTestId("project-embedding-default")).ToHaveCountAsync(0);

        // Both confirmations: every project follows the default afterwards.
        await changeAll.ClickAsync();
        await Choice(ChangeDialog, "default").Locator("input").CheckAsync();
        await Expect(ChangeDialog.GetByTestId("project-embedding-affected")).ToContainTextAsync(new Regex("projects? changes?"));
        await ChangeDialog.GetByRole(AriaRole.Button, new() { Name = "Continue" }).ClickAsync();
        await Expect(ConfirmDialog.GetByTestId("project-embedding-confirm-summary")).ToContainTextAsync(new Regex(@"switch(es)? to Local multilingual \(default\)"));
        await ConfirmDialog.GetByLabel("Type CHANGE ALL to confirm").FillAsync("CHANGE ALL");
        await Expect(confirm).ToBeEnabledAsync();
        await confirm.ClickAsync();
        await ExpectSnackbarAsync("Embedding model changed for");
        await Expect(ConfirmDialog).ToBeHiddenAsync();
        await Expect(Rows.Filter(new() { HasNot = Page.GetByTestId("project-embedding-default") })).ToHaveCountAsync(0);
        var audit = await Server.WithScopeAsync(sp => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(
            sp.GetRequiredService<ContextIndex.Modules.Identity.IIdentityDb>().AuditEvents, a => a.Action == "project.embedding-bulk-changed"));
        Assert.True(audit >= 1);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Follow_and_pin_the_default_are_two_equal_cards_side_by_side_and_stacked_on_phones()
    {
        await Page.SetViewportSizeAsync(1440, 1000);
        await GotoAsync("/projects/new");
        await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Picker Layout");
        await SkipFoldersAsync(Page.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true }));
        var group = Page.GetByTestId("project-embedding").GetByTestId("embedding-default-group");
        await Expect(group.Locator(".ci-emb-group-title")).ToHaveTextAsync("System default model");
        var cards = group.GetByTestId("embedding-choice");
        await Expect(cards).ToHaveCountAsync(2);
        // The technical line (provider · model · dimensions) is shown once for the group, not in the cards.
        await Expect(group.Locator(".ci-emb-choice-facts")).ToHaveCountAsync(1);
        await Expect(cards.Nth(0)).ToContainTextAsync("Changes when the administrator changes the default.");
        await Expect(cards.Nth(1)).ToContainTextAsync("Stays on this model.");

        // Same size, same solid border and radius, side by side; the selected one has the accent border.
        var boxes = await cards.EvaluateAllAsync<double[][]>("""
            cs => cs.map(c => { const r = c.getBoundingClientRect(); const st = getComputedStyle(c);
                return [r.top, r.left, r.width, r.height, st.borderTopStyle === "solid" ? 1 : 0, parseFloat(st.borderTopLeftRadius), parseFloat(st.paddingTop)]; })
            """);
        Assert.Equal(boxes[0][0], boxes[1][0], 1);
        Assert.Equal(boxes[0][2], boxes[1][2], 1);
        Assert.Equal(boxes[0][3], boxes[1][3], 1);
        Assert.Equal([1, 1], boxes.Select(b => b[4]));
        Assert.Equal(boxes[0][5], boxes[1][5]);
        Assert.Equal(boxes[0][6], boxes[1][6]);
        Assert.Equal(boxes[0][5], await Choice(Page.GetByTestId("project-embedding"), "profile:hash-b")
            .EvaluateAsync<double>("c => parseFloat(getComputedStyle(c).borderTopLeftRadius)"));
        await cards.Nth(1).Locator("input").CheckAsync();
        await Expect(cards.Nth(1)).ToHaveAttributeAsync("data-selected", "true");
        await Page.WaitForTimeoutAsync(300); // border transition
        var accent = await cards.Nth(1).EvaluateAsync<string[]>("""
            c => { const p = document.createElement("span"); p.style.color = "var(--ci-accent)"; c.appendChild(p); const a = getComputedStyle(p).color; p.remove();
                   return [a, getComputedStyle(c).borderTopColor]; }
            """);
        Assert.Equal(accent[0], accent[1]);
        await cards.Nth(0).Locator("input").CheckAsync();

        // Phone width: stacked, no horizontal scroll.
        await Page.SetViewportSizeAsync(390, 844);
        await Page.WaitForTimeoutAsync(200);
        var stacked = await cards.EvaluateAllAsync<double[][]>("cs => cs.map(c => { const r = c.getBoundingClientRect(); return [r.top, r.bottom, r.left]; })");
        Assert.True(stacked[1][0] >= stacked[0][1], "The default cards are not stacked at 390 px.");
        Assert.False(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1"), "The wizard scrolls horizontally at 390 px.");

        // Arabic (right-to-left): "Follow" is the first card on the right.
        await Page.SetViewportSizeAsync(1440, 1000);
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fprojects%2Fnew");
        await WaitForInteractiveAsync();
        await Page.Locator("#project-name").FillAsync("Picker RTL");
        var next = Page.GetByRole(AriaRole.Button, new() { Name = "التالي", Exact = true });
        await next.ClickAsync();
        var remove = Page.Locator("[data-testid=source-folder-row] .ci-path-row button:not([data-testid=folder-browse])");
        await Expect(remove).ToHaveCountAsync(2);
        for (var count = 2; count > 0; count--)
        {
            await remove.First.ClickAsync();
            await Expect(remove).ToHaveCountAsync(count - 1);
        }
        foreach (var step in new[] { "schedule", "database", "embedding" })
        {
            await next.ClickAsync();
            await Expect(Page.Locator("#wizard-step")).ToHaveAttributeAsync("data-step", step);
        }
        cards = Page.GetByTestId("project-embedding").GetByTestId("embedding-default-group").GetByTestId("embedding-choice");
        // The click returns before the next step is rendered: measure the two cards once they are there.
        await Expect(cards).ToHaveCountAsync(2);
        var rtl =await cards.EvaluateAllAsync<double[]>("cs => cs.map(c => c.getBoundingClientRect().left)");
        Assert.True(rtl[0] > rtl[1], "In Arabic the first default card is not on the right.");
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.WaitForTimeoutAsync(300);
                await Page.GetByTestId("project-embedding").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory, $"project-create-picker-ar-{theme}.png") });
            }
        }
        await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        await WaitForInteractiveAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_projects_tab_fits_a_phone_screen_and_has_no_horizontal_scroll()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await OpenProjectsTabAsync();
        var overflow = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1");
        Assert.False(overflow, "The projects tab scrolls horizontally at 390 px.");
        await Row("Alpha Shop").GetByRole(AriaRole.Button, new() { Name = "Change the embedding model of Alpha Shop" }).ClickAsync();
        await Expect(ChangeDialog).ToBeVisibleAsync();
        overflow = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > window.innerWidth + 1");
        Assert.False(overflow, "The change dialog scrolls horizontally at 390 px.");
        await ChangeDialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Screenshots_in_light_and_dark_mode()
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        Assert.SkipWhen(string.IsNullOrEmpty(directory), "Set CONTEXTINDEX_E2E_SCREENSHOTS to a folder to capture screenshots.");
        Directory.CreateDirectory(directory!);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.SetViewportSizeAsync(1440, 1000);
            await OpenProjectsTabAsync();
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(400);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"project-embeddings-tab-{theme}.png"), FullPage = true });

            await Page.GetByRole(AriaRole.Button, new() { Name = "Change all projects" }).ClickAsync();
            await Choice(ChangeDialog, "profile:hash-b").Locator("input").CheckAsync();
            await Expect(ChangeDialog.GetByTestId("project-embedding-affected")).ToBeVisibleAsync();
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"project-embeddings-change-all-{theme}.png") });
            await ChangeDialog.GetByRole(AriaRole.Button, new() { Name = "Continue" }).ClickAsync();
            await ConfirmDialog.GetByLabel("Type CHANGE ALL to confirm").FillAsync("CHANGE");
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"project-embeddings-confirm-{theme}.png") });
            await ConfirmDialog.GetByRole(AriaRole.Button, new() { Name = "Back" }).ClickAsync();
            await ChangeDialog.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();

            await GotoAsync("/projects/gamma?tab=search");
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(400);
            await Page.GetByTestId("embedding-picker").ScrollIntoViewIfNeededAsync();
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"project-detail-embedding-{theme}.png") });

            await GotoAsync("/projects/new");
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Screenshot");
            var next = Page.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true });
            await SkipFoldersAsync(next);
            await Page.GetByTestId("project-embedding").ScrollIntoViewIfNeededAsync();
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"project-create-embedding-{theme}.png"), FullPage = true });
            await Page.GetByTestId("project-embedding").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, $"project-create-picker-{theme}.png") });
            await Page.SetViewportSizeAsync(390, 844);
            await Page.WaitForTimeoutAsync(300);
            await Page.GetByTestId("project-embedding").ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory!, $"project-create-picker-phone-{theme}.png") });
            await Page.SetViewportSizeAsync(1440, 1000);

            await Page.SetViewportSizeAsync(390, 844);
            await OpenProjectsTabAsync();
            await Page.WaitForTimeoutAsync(300);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory!, $"project-embeddings-phone-{theme}.png"), FullPage = true });
        }
    }
}
