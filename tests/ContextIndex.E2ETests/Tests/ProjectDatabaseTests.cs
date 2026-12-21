// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Database connections and project databases in the browser: the single PostgreSQL connection (test, save, re-test, remove),
/// provider indicators, the explicitly confirmed SQLite fallback, the two-step "Change database" workflow and federated search.
/// </summary>
public sealed class ProjectDatabaseTests(ServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ServerFixture>(fixture, playwright), IClassFixture<ServerFixture>
{
    /// <summary>Screenshots for the report (outside the repository): CONTEXTINDEX_E2E_SCREENSHOTS names the folder.</summary>
    private async Task ScreenshotAsync(string name)
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        await Page.ScreenshotAsync(new() { Path = Path.Combine(folder, name + ".png"), FullPage = true });
    }

    private async Task FillConnectorAsync(string host, int port, string user, string password)
    {
        await Page.GetByLabel("Host name or IP address").FillAsync(host);
        await Page.GetByLabel("Port", new() { Exact = true }).FillAsync(port.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await Page.GetByLabel("Provisioning user").FillAsync(user);
        await Page.GetByLabel("Password", new() { Exact = true }).FillAsync(password);
        await Page.GetByLabel("Connection timeout").FillAsync("3");
    }

    private ILocator Check(string id) => Page.GetByTestId("connector-checks").Locator($"[data-check={id}]");

    [Fact]
    public async Task One_postgresql_connection_is_tested_saved_retested_and_removed_without_showing_the_password()
    {
        await GotoAsync("/admin/database-connections");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Database connections", Level = 1 })).ToBeVisibleAsync();
        var connector = Page.GetByTestId("postgres-connector");
        await Expect(connector.GetByText("Not configured")).ToBeVisibleAsync();

        // An unreachable server: an actionable connectivity failure, later checks are "unknown".
        await FillConnectorAsync("127.0.0.1", 1, "ci_owner", "Secret-For-E2E-1");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Test connection" }).ClickAsync();
        await Expect(Check("connectivity")).ToContainTextAsync("Failed", new() { Timeout = 30_000 });
        await Expect(Check("connectivity")).ToContainTextAsync(new Regex("refused|did not respond|timed out"));
        await Expect(Check("authentication")).ToContainTextAsync("Unknown – not tested");
        await Expect(Page.GetByTestId("connector-checks")).ToContainTextAsync("cannot be provisioned");
        await ScreenshotAsync("database-connections-test-failed");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Save changes" }).ClickAsync();
        await ExpectSnackbarAsync("The PostgreSQL connection was saved.");

        // After a reload the password is not shown again; the profile can only be edited (one profile per type).
        await GotoAsync("/admin/database-connections");
        await Expect(Page.GetByLabel("Host name or IP address")).ToHaveValueAsync("127.0.0.1");
        await Expect(Page.GetByLabel("Password", new() { Exact = true })).ToHaveValueAsync("");
        await Expect(Page.GetByLabel("Password", new() { Exact = true })).ToHaveAttributeAsync("placeholder", "•••••• (stored)");
        Assert.DoesNotContain("Secret-For-E2E-1", await Page.ContentAsync());
        await Page.GetByRole(AriaRole.Button, new() { Name = "Re-test saved connection" }).ClickAsync();
        await Expect(Check("connectivity")).ToContainTextAsync("Failed", new() { Timeout = 30_000 });
        Assert.Equal(1, await Server.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().DatabaseConnectors.CountAsync()));
        await ScreenshotAsync("database-connections-saved");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Remove connection" }).ClickAsync();
        await ConfirmDialogAsync("Remove connection");
        await ExpectSnackbarAsync("The PostgreSQL connection was removed.");
        await Expect(connector.GetByText("Not configured")).ToBeVisibleAsync();
        Assert.Equal(0, await Server.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().DatabaseConnectors.CountAsync()));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Sqlite_is_used_instead_of_postgresql_only_after_an_explicit_confirmation()
    {
        // A configured but unreachable PostgreSQL connection.
        await Server.WithScopeAsync(sp => sp.GetRequiredService<DatabaseConnectorService>().CreateAsync(AppServer.AdminScope, ConnectorTypes.PostgreSql,
            new DatabaseConnectorRequest { Host = "127.0.0.1", Port = 1, Username = "ci_owner", Password = "x", ConnectTimeoutSeconds = 2 }, CancellationToken.None));
        try
        {
            await GotoAsync("/projects/new");
            await Page.GetByLabel("Name", new() { Exact = true }).FillAsync("Fallback Demo");
            var next = Page.GetByRole(AriaRole.Button, new() { Name = "Next", Exact = true });
            await next.ClickAsync();
            await Expect(Page.GetByTestId("folders-code")).ToBeVisibleAsync();
            var remove = Page.GetByRole(AriaRole.Button, new() { Name = "Remove folder" });
            for (var count = await remove.CountAsync(); count > 0; count--)
            {
                await remove.First.ClickAsync();
                await Expect(remove).ToHaveCountAsync(count - 1);
            }
            await next.ClickAsync();
            await Expect(Page.Locator("#wizard-step")).ToHaveAttributeAsync("data-step", "schedule");
            await next.ClickAsync();
            await Page.GetByTestId("project-storage").GetByText("PostgreSQL", new() { Exact = true }).ClickAsync();
            await next.ClickAsync();
            await Expect(Page.Locator("#wizard-step")).ToHaveAttributeAsync("data-step", "embedding");
            await next.ClickAsync();
            await Page.GetByRole(AriaRole.Button, new() { Name = "Create project", Exact = true }).ClickAsync();

            var problem = Page.GetByTestId("storage-unavailable");
            await Expect(problem).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await Expect(problem).ToContainTextAsync("127.0.0.1:1");
            await ScreenshotAsync("project-create-postgres-unavailable");
            // Nothing was created yet.
            Assert.False(await Server.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().Projects.AnyAsync(p => p.Id == "fallback-demo")));

            await Page.GetByTestId("use-sqlite-instead").ClickAsync();
            await ConfirmDialogAsync("Use SQLite instead");
            await Expect(Page).ToHaveURLAsync(new Regex("/projects/fallback-demo$"), new() { Timeout = 30_000 });
            await Expect(Page.GetByRole(AriaRole.Main).GetByTestId("storage-badge").First).ToHaveAttributeAsync("data-storage", "sqlite");
            await Page.Locator("[data-ui-id='projects.id.tab.settings']").ClickAsync();
            var panel = Page.GetByTestId("project-database");
            await Expect(panel).ToContainTextAsync("SQLite was chosen after PostgreSQL was unavailable");
            await ScreenshotAsync("project-database-panel-fallback");

            var actions = await Server.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
                .Where(a => a.Target == "fallback-demo").Select(a => a.Action).ToListAsync());
            Assert.Contains("project.storage.fallback-confirmed", actions);
            await AssertHealthyAsync();
        }
        finally
        {
            await Server.WithScopeAsync(async sp =>
            {
                var db = sp.GetRequiredService<ContextIndexDbContext>();
                db.DatabaseConnectors.RemoveRange(db.DatabaseConnectors);
                await db.SaveChangesAsync();
            });
        }
    }

    [Fact]
    public async Task Changing_the_database_requires_two_confirmations_and_shows_progress_until_it_completes()
    {
        var docs = Server.CopyExample("legacy-docs", "move-docs");
        await Server.CreateProjectAsync("move-me", "Move Me", ("docs", docs, Core.Projects.SourceKind.Documentation));
        await Server.IndexAndWaitAsync("move-me");

        await GotoAsync("/projects");
        var row = Page.Locator(".ci-table tbody tr").Filter(new() { HasText = "Move Me" });
        await Expect(row.GetByTestId("storage-badge")).ToHaveAttributeAsync("data-storage", "sqlite");
        await Expect(row.GetByTestId("storage-badge")).ToHaveAttributeAsync("title", "Database: SQLite");

        await GotoAsync("/projects/move-me?tab=settings");
        var panel = Page.GetByTestId("project-database");
        await panel.GetByRole(AriaRole.Button, new() { Name = "Check connection" }).ClickAsync();
        await Expect(panel.GetByTestId("project-database-facts")).ToContainTextAsync("Healthy");
        await panel.GetByTestId("change-database-button").ClickAsync();

        var dialog = Page.GetByTestId("change-database-dialog");
        await dialog.GetByText("SQLite", new() { Exact = true }).First.ClickAsync();
        await dialog.GetByText("Migrate existing data", new() { Exact = true }).ClickAsync();
        await dialog.GetByTestId("check-target").ClickAsync();
        await Expect(dialog.GetByTestId("migration-plan")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(dialog.GetByTestId("migration-warning")).ToContainTextAsync("is kept unchanged");
        var continueButton = dialog.GetByRole(AriaRole.Button, new() { Name = "Continue" });
        await Expect(continueButton).ToBeDisabledAsync();
        await dialog.GetByLabel("I have read the warning and want to move this project to a new database.").CheckAsync();
        await ScreenshotAsync("change-database-step1");
        await continueButton.ClickAsync();

        // Second confirmation: the exact project name.
        var start = dialog.GetByTestId("start-migration");
        await Expect(start).ToBeDisabledAsync();
        await dialog.GetByTestId("confirm-project-name").FillAsync("move me");
        await Expect(start).ToBeDisabledAsync();
        await dialog.GetByTestId("confirm-project-name").FillAsync("Move Me");
        await ScreenshotAsync("change-database-step2");
        await start.ClickAsync();
        await ExpectSnackbarAsync("The database change was started; progress is shown on the project.");
        await Expect(panel.GetByTestId("migration-status")).ToContainTextAsync("Completed", new() { Timeout = 60_000 });
        await ScreenshotAsync("project-database-after-change");

        var databases = await Server.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().ProjectDatabases.AsNoTracking()
            .Where(d => d.ProjectId == "move-me").ToListAsync());
        Assert.Equal(2, databases.Count);
        Assert.Single(databases, d => d.State == ProjectDatabaseStates.Active);
        Assert.Single(databases, d => d.State == ProjectDatabaseStates.Retired);
        await Expect(panel.GetByTestId("other-databases")).ToContainTextAsync("Retired");

        // The project is searchable from its new database; results name their database.
        await GotoAsync("/search?q=inventory&project=move-me");
        var card = Page.GetByTestId("search-result").First;
        await Expect(card.GetByTestId("storage-badge")).ToHaveAttributeAsync("data-storage", "sqlite");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Search_scope_switches_between_current_selected_and_all_projects()
    {
        var a = Server.CopyExample("legacy-docs", "scope-a-docs");
        var b = Server.CopyExample("legacy-docs", "scope-b-docs");
        await Server.CreateProjectAsync("scope-a", "Scope A", ("docs", a, Core.Projects.SourceKind.Documentation));
        await Server.CreateProjectAsync("scope-b", "Scope B", ("docs", b, Core.Projects.SourceKind.Documentation));
        await Server.IndexAndWaitAsync("scope-a");
        await Server.IndexAndWaitAsync("scope-b");

        await GotoAsync("/search?q=inventory&project=scope-a&project=scope-b");
        var scope = Page.GetByTestId("search-scope");
        await Expect(scope.GetByRole(AriaRole.Radio, new() { Name = "Selected projects" })).ToBeCheckedAsync();
        await Expect(Page.GetByText("2 projects searched")).ToBeVisibleAsync();
        var projects = await Page.Locator(".ci-sourceref-project").AllInnerTextsAsync();
        Assert.Contains("scope-a", projects);
        Assert.Contains("scope-b", projects);
        await Expect(Page.GetByTestId("search-result").First.GetByTestId("storage-badge")).ToHaveAttributeAsync("data-storage", "sqlite");
        await ScreenshotAsync("federated-search");

        await scope.GetByRole(AriaRole.Radio, new() { Name = "All my projects" }).ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/search\\?q=inventory$"));
        await Expect(scope.GetByRole(AriaRole.Radio, new() { Name = "All my projects" })).ToBeCheckedAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task The_connections_view_fits_a_phone_in_arabic_in_dark_and_light_themes()
    {
        await Page.SetViewportSizeAsync(390, 844);
        await Page.GotoAsync("/culture/set?culture=ar&returnUrl=%2Fadmin%2Fdatabase-connections");
        try
        {
            var usage = Page.GetByTestId("connection-usage");
            await Expect(usage.GetByTestId("sqlite-connections")).ToBeVisibleAsync();
            await Expect(usage.GetByRole(AriaRole.Heading, new() { Name = "الاتصالات", Exact = true })).ToBeVisibleAsync();
            await Expect(usage.GetByTestId("sqlite-journal-mode")).ToHaveTextAsync("WAL");
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
            foreach (var theme in new[] { "dark", "light" })
            {
                await Page.EvaluateAsync("t => document.documentElement.setAttribute('data-theme', t)", theme);
                var overflow = await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - window.innerWidth");
                Assert.True(overflow <= 0, $"{theme}: the page scrolls horizontally by {overflow}px at 390px width");
                // Text and background of the section differ in both themes (tokens, not fixed colors).
                var colors = await usage.EvaluateAsync<string[]>("e => [getComputedStyle(e).color, getComputedStyle(e).backgroundColor]");
                Assert.NotEqual(colors[0], colors[1]);
                await ScreenshotAsync("database-connections-phone-ar-" + theme);
            }
            await usage.GetByTestId("connection-usage-refresh").ClickAsync();
            await Expect(usage.GetByTestId("sqlite-connections")).ToBeVisibleAsync();
        }
        finally
        {
            await Page.GotoAsync("/culture/set?culture=en&returnUrl=%2F");
        }
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_leftover_database_of_an_interrupted_deletion_is_listed_and_removed_after_confirmation()
    {
        await Server.CreateProjectAsync("orphan-e2e", "Orphan E2E");
        var database = await Server.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().ProjectDatabases.SingleAsync(d => d.ProjectId == "orphan-e2e"));
        var file = Server.Services.GetRequiredService<ProjectDatabaseLocator>().SqliteFile(database);
        Assert.True(File.Exists(file));
        // What an interrupted deletion of an earlier version left: the project is gone, its database row (active) and its file are not.
        await Server.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<ContextIndexDbContext>();
            db.Projects.Remove(await db.Projects.SingleAsync(p => p.Id == "orphan-e2e"));
            return await db.SaveChangesAsync();
        });
        await Server.Services.GetRequiredService<KnowledgeStorePool>().CloseAsync(database.Id);

        await GotoAsync("/admin/database-connections");
        var cleanup = Page.GetByTestId("storage-cleanup");
        var orphans = cleanup.GetByTestId("storage-cleanup-orphans");
        await Expect(orphans).ToBeVisibleAsync();
        await Expect(orphans.GetByRole(AriaRole.Checkbox, new() { Name = database.Location, Exact = true })).ToBeVisibleAsync();
        // The reason is a column on wide screens and a line under the location on narrow ones.
        await Expect(orphans.GetByText("Its project no longer exists (the deletion was interrupted).").First).ToBeAttachedAsync();
        await Expect(cleanup.GetByTestId("storage-cleanup-remove")).ToBeDisabledAsync();
        await orphans.GetByRole(AriaRole.Checkbox, new() { Name = database.Location, Exact = true }).CheckAsync();
        await cleanup.GetByTestId("storage-cleanup-remove").ClickAsync();
        await Expect(Dialog.Last.GetByText(database.Location, new() { Exact = false })).ToBeVisibleAsync();
        await ConfirmDialogAsync("Remove selected (1)");
        await ExpectSnackbarAsync("Leftover databases removed: 1.");
        await Expect(orphans.GetByRole(AriaRole.Checkbox, new() { Name = database.Location, Exact = true })).ToHaveCountAsync(0);
        Assert.False(File.Exists(file));
        Assert.Equal(ProjectDatabaseStates.Deleted,
            (await Server.WithScopeAsync(sp => sp.GetRequiredService<ContextIndexDbContext>().ProjectDatabases.SingleAsync(d => d.Id == database.Id))).State);
        await AssertHealthyAsync();
    }
}
