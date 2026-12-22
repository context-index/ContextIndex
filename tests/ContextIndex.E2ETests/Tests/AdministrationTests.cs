// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Seeded server plus a project whose folder vanished (an indexing error).</summary>
public sealed class AdministrationServerFixture : SeededServerFixture
{
    protected override async Task SeedAsync(AppServer app)
    {
        await base.SeedAsync(app);
        var gone = app.CopyExample("legacy-docs", "gone");
        await app.CreateProjectAsync("gone", "Gone folder", ("docs", gone, SourceKind.Documentation));
        Directory.Delete(gone, recursive: true);
        await app.IndexAndWaitAsync("gone");
    }
}

/// <summary>Administration: settings, users and permissions, audit log, diagnostics, reports and the developer page.</summary>
public sealed class AdministrationTests(AdministrationServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<AdministrationServerFixture>(fixture, playwright), IClassFixture<AdministrationServerFixture>
{
    [Fact]
    public async Task Settings_are_validated_saved_persisted_and_take_effect()
    {
        await GotoAsync("/admin/settings?tab=indexing-search");
        await SelectAsync("Default search mode", "Keyword");
        var defaultPageSize = Page.GetByLabel("Default page size");
        await defaultPageSize.FillAsync("40");
        await Page.GetByLabel("Maximum page size").FillAsync("20");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await Expect(Page.Locator(".ci-callout").Filter(new() { HasText = "Search page sizes must be between 1 and 50 (default ≤ maximum)." })).ToBeVisibleAsync();
        // The setting that breaks the rule is marked and receives the focus.
        await Expect(defaultPageSize).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(defaultPageSize).ToBeFocusedAsync();

        await defaultPageSize.FillAsync("20");
        await Page.GetByLabel("Maximum page size").FillAsync("30");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Settings saved.");

        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(SelectedOption("Default search mode")).ToHaveTextAsync("Keyword");
        await Expect(Page.GetByLabel("Default page size")).ToHaveValueAsync("20");
        await Expect(Page.GetByLabel("Maximum page size")).ToHaveValueAsync("30");

        // The defaults apply to the search page (and are omitted from its URLs).
        await GotoAsync("/search?q=orders");
        await Expect(Page.GetByRole(AriaRole.Radiogroup, new() { Name = "Mode" }).GetByRole(AriaRole.Radio, new() { Name = "Keyword", Exact = true })).ToBeCheckedAsync();
        await Page.Locator("button[aria-controls=search-filters]").ClickAsync();
        await Expect(SelectedOption("Per page")).ToHaveTextAsync("20");
        await Expect(Page.Locator(".ci-badge").Filter(new() { HasTextRegex = new Regex("^Keyword$") }).First).ToBeVisibleAsync();

        // Discard and restore defaults.
        await GotoAsync("/admin/settings?tab=indexing-search");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Restore defaults" }).ClickAsync();
        await ConfirmDialogAsync("Restore defaults");
        await Expect(SelectedOption("Default search mode")).ToHaveTextAsync("Hybrid");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Discard changes" }).ClickAsync();
        await Expect(SelectedOption("Default search mode")).ToHaveTextAsync("Keyword");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Restore defaults" }).ClickAsync();
        await ConfirmDialogAsync("Restore defaults");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Settings saved.");

        await Page.Locator("[data-ui-id='admin.settings.tab.privacy-retention']").ClickAsync();
        // Deleting audit entries is off by default and needs a second confirmation.
        await Expect(Page.GetByLabel("Delete audit entries after (days)")).ToHaveValueAsync("0");
        await Page.GetByLabel("Delete audit entries after (days)").FillAsync("400");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ConfirmDialogAsync("Delete audit entries automatically");
        await ExpectSnackbarAsync("Settings saved.");
        await Page.GetByLabel("Delete audit entries after (days)").FillAsync("0");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Settings saved.");

        // Audited, with old → new values.
        await GotoAsync("/admin/audit");
        await Expect(AuditRows.Filter(new() { HasText = "settings.updated" }).First).ToBeVisibleAsync();
        await Expect(AuditRows.Filter(new() { HasText = "AuditRetentionDays" }).First).ToContainTextAsync("400");
        await AssertHealthyAsync();
    }

    /// <summary>
    /// The NPU option without an NPU plugin: on a computer with an NPU it is offered, and switching it on shows where to get
    /// one (the plugin store page, PluginStoreLinks.For, filtered to it) without changing the setting; without an NPU it is disabled. The Hardware tab of the
    /// embedding models has its NPU section either way.
    /// </summary>
    [Fact]
    public async Task The_NPU_option_without_the_plugin_leads_to_the_plugin_and_changes_nothing()
    {
        await GotoAsync("/admin/settings?tab=indexing-search");
        var option = Page.Locator("#settings-use-npu");
        await Expect(option).ToBeAttachedAsync();
        var note = Page.GetByTestId("resource-limits-npu-note");
        await Expect(note).ToBeVisibleAsync();
        if (await option.IsDisabledAsync())
        {
            await Expect(note).ToContainTextAsync("this computer has no NPU");
        }
        else if (await Page.GetByTestId("resource-limits-npu-plugin").CountAsync() > 0)
        {
            await Page.Locator("label[for='settings-use-npu']").ClickAsync();
            var dialog = Page.GetByTestId("npu-plugin-text");
            await Expect(dialog).ToBeVisibleAsync();
            await Expect(dialog).ToContainTextAsync("Your NPU can run this model. NPU acceleration is provided by a plugin.");
            await Expect(option).Not.ToBeCheckedAsync();
            await Page.GetByTestId("npu-plugin-open").ClickAsync();
            // Blazor navigates within the page (no load event to wait for under load): the address and the filtered catalog are what count.
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/admin/plugins/store\?plugin=contextindex\.npu-acceleration"), new() { Timeout = 30_000 });
            await WaitForInteractiveAsync();
            await Expect(Page.GetByTestId("plugin-catalog-filter")).ToHaveAttributeAsync("data-plugin", "contextindex.npu-acceleration");
        }
        await GotoAsync("/admin/models?tab=hardware");
        await Expect(Page.GetByTestId("npu-panel")).ToBeVisibleAsync();
        // Without an active NPU plugin the top bar shows no NPU figure.
        await Expect(Page.GetByTestId("resource-indicator")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("indicator-npu")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Resource_limits_explain_warn_above_eighty_percent_save_and_are_audited()
    {
        await GotoAsync("/admin/settings?tab=indexing-search");
        var section = Page.Locator("[data-ui-id='admin.settings.resource-limits']");
        await Expect(section).ToBeVisibleAsync();
        await Expect(section.Locator("[data-ui-id='admin.settings.resource-limits.explanation']")).ToContainTextAsync("cannot limit other applications");
        var gpu = Page.Locator("#settings-gpu-limit");
        await Expect(gpu).ToHaveValueAsync("80");
        await Expect(Page.Locator("#settings-chat-gpu-limit")).ToHaveAttributeAsync("placeholder", "Inherited: 80 %");
        await Expect(Page.GetByTestId("resource-limit-warning")).ToHaveCountAsync(0);

        // Above 80 %: allowed, with the red warning naming the limit; saved and still there after a reload.
        await gpu.FillAsync("95");
        await gpu.BlurAsync();
        var warning = Page.GetByTestId("resource-limit-warning");
        await Expect(warning).ToBeVisibleAsync();
        await Expect(warning).ToContainTextAsync("GPU limit: 95 %");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Settings saved.");
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("#settings-gpu-limit")).ToHaveValueAsync("95");
        await Expect(Page.GetByTestId("resource-limit-warning")).ToBeVisibleAsync();

        // Out of range is refused at the field.
        await Page.Locator("#settings-chat-cpu-limit").FillAsync("5");
        await Page.Locator("#settings-chat-cpu-limit").BlurAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await Expect(Page.Locator("#settings-chat-cpu-limit")).ToHaveAttributeAsync("aria-invalid", "true");
        await Page.Locator("#settings-chat-cpu-limit").FillAsync("");
        await Page.Locator("#settings-chat-cpu-limit").BlurAsync();
        await Page.Locator("#settings-gpu-limit").FillAsync("80");
        await Page.Locator("#settings-gpu-limit").BlurAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Settings saved.");

        // The section in Arabic (right to left), then the audit entries with old → new.
        await SwitchLanguageAsync("ar");
        await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Expect(Page.Locator("[data-ui-id='admin.settings.resource-limits']")).ToContainTextAsync("حدود الموارد");
        await SwitchLanguageAsync("en");
        await GotoAsync("/admin/audit");
        await Expect(AuditRows.Filter(new() { HasText = "GpuLimitPercent" }).First).ToContainTextAsync("95");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Users_can_be_created_granted_disabled_reset_and_deleted()
    {
        await GotoAsync("/admin/users");

        // Create a reader.
        await Page.GetByRole(AriaRole.Button, new() { Name = "New user" }).ClickAsync();
        var dialog = Dialog;
        await dialog.GetByLabel("User name").FillAsync("carol");
        await dialog.GetByLabel("Display name").FillAsync("Carol Reader");
        await dialog.GetByLabel("E-mail").FillAsync("carol@example.org");
        await SelectAsync("Role", "Reader", dialog);
        await dialog.GetByLabel("Password").FillAsync("short");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await Expect(dialog.Locator(".ci-callout").First).ToContainTextAsync("at least 12 characters");
        // Password rules are reported on the password field.
        await Expect(dialog.GetByLabel("Password")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(dialog.GetByLabel("Password")).ToBeFocusedAsync();
        await dialog.GetByLabel("Password").FillAsync("Carol-Password-1");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await ExpectSnackbarAsync("User carol created.");
        var carol = UserRow("carol");
        await Expect(carol).ToContainTextAsync("Carol Reader");
        await Expect(carol).ToContainTextAsync("Reader");
        await Expect(carol).ToContainTextAsync("Active");

        // Without a grant the reader sees no projects. A new user saves the recovery codes first.
        await SwitchUserAsync("carol", "Carol-Password-1");
        Assert.Equal(10, (await SaveRecoveryCodesAsync()).Count);
        await GotoAsync("/projects");
        await Expect(Page.GetByText("No projects yet.")).ToBeVisibleAsync();

        // Grant all projects (*) to carol.
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/admin/users");
        await SelectAsync("Project", "All projects (*)");
        await SelectAsync("Principal type", "User");
        await SelectAsync("User", "carol (Carol Reader)");
        await SelectAsync("Access level", "Read");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Grant" }).ClickAsync();
        await ExpectSnackbarAsync("Permission granted.");
        var grant = PermissionRows.Filter(new() { HasText = "carol" });
        await Expect(grant).ToContainTextAsync("All projects (*)");

        // And manage permission on one project to a maintainer created through the dialog.
        await Page.GetByRole(AriaRole.Button, new() { Name = "New user" }).ClickAsync();
        await Dialog.GetByLabel("User name").FillAsync("mike");
        await SelectAsync("Role", "Maintainer", Dialog);
        await Dialog.GetByLabel("Password").FillAsync("Mike-Password-12");
        await Dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await ExpectSnackbarAsync("User mike created.");
        await SelectAsync("Project", "Shop system (shop)");
        await SelectAsync("User", "mike (mike)");
        await SelectAsync("Access level", "Manage");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Grant" }).ClickAsync();
        await Expect(PermissionRows.Filter(new() { HasText = "mike" })).ToContainTextAsync("Manage");

        await SwitchUserAsync("carol", "Carol-Password-1");
        await GotoAsync("/projects");
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Shop system", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Legacy docs", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "New project" })).ToHaveCountAsync(0);

        // Disable carol: she cannot sign in any more.
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/admin/users");
        await UserRow("carol").GetByRole(AriaRole.Button, new() { Name = "Edit carol" }).ClickAsync();
        await Dialog.GetByText("Enabled").ClickAsync();
        await Dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await ExpectSnackbarAsync("User carol updated.");
        await Expect(UserRow("carol")).ToContainTextAsync("Disabled");
        await AssertLoginFailsAsync("carol", "Carol-Password-1");

        // Reset mike's password; the new one works.
        await GotoAsync("/admin/users");
        await UserRow("mike").GetByRole(AriaRole.Button, new() { Name = "Reset password of mike" }).ClickAsync();
        await Dialog.GetByLabel("New password").FillAsync("Mike-New-Pass-34");
        await Dialog.GetByLabel("Confirm password").FillAsync("Mike-New-Pass-34");
        await Dialog.GetByRole(AriaRole.Button, new() { Name = "Reset password" }).ClickAsync();
        await ExpectSnackbarAsync("The password of mike was reset.");
        await SwitchUserAsync(null, null);
        await LoginAsync("mike", "Mike-New-Pass-34");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Overview", Level = 1 })).ToBeVisibleAsync();

        // Revoke a permission and delete a user (with confirmation); the own account cannot be deleted.
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/admin/users");
        await PermissionRows.Filter(new() { HasText = "mike" }).GetByRole(AriaRole.Button, new() { Name = "Revoke" }).ClickAsync();
        await ConfirmDialogAsync("Revoke");
        await ExpectSnackbarAsync("Permission revoked.");
        await Expect(PermissionRows.Filter(new() { HasText = "mike" })).ToHaveCountAsync(0);
        await Expect(UserRow("admin").GetByRole(AriaRole.Button, new() { Name = "Delete admin" })).ToBeDisabledAsync();
        // carol (disabled above, which deletes nothing) has a chat conversation: the confirmation names it and the deletion takes it along.
        var carolId = "";
        await Server.WithScopeAsync(async sp =>
        {
            carolId = (await sp.GetRequiredService<UserManager<ApplicationUser>>().FindByNameAsync("carol"))!.Id;
            var db = sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>();
            db.ChatConversations.Add(new ContextIndex.Modules.Chat.Conversations.ChatConversation { UserId = carolId, Title = "Orders" });
            await db.SaveChangesAsync();
        });
        await UserRow("carol").GetByRole(AriaRole.Button, new() { Name = "Delete carol" }).ClickAsync();
        await Expect(Dialog.GetByText("Delete the user \"carol\"? Their API keys are revoked.")).ToBeVisibleAsync();
        await Expect(Dialog.GetByText("Their chat conversations are deleted with the account: 1 conversation.")).ToBeVisibleAsync();
        await ConfirmDialogAsync("Delete");
        await ExpectSnackbarAsync("User carol deleted.");
        await Expect(UserRow("carol")).ToHaveCountAsync(0);
        await Server.WithScopeAsync(async sp => Assert.False(await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
            sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().ChatConversations, c => c.UserId == carolId)));
        await Expect(PermissionRows.Filter(new() { HasText = "carol" })).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_locked_out_user_can_be_unlocked()
    {
        await Server.CreateUserAsync("lena", "Lena-Password-12", Roles.Reader);
        // Lock the account as five failed remote sign-ins would (sign-ins from this machine never lock in local mode).
        await Server.WithScopeAsync(async sp =>
        {
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            await users.SetLockoutEndDateAsync((await users.FindByNameAsync("lena"))!, DateTimeOffset.UtcNow.AddMinutes(15));
        });

        await GotoAsync("/admin/users");
        var lena = UserRow("lena");
        await Expect(lena).ToContainTextAsync("Locked out");
        // Only locked-out accounts offer the action.
        await Expect(UserRow("admin").GetByRole(AriaRole.Button, new() { Name = "Unlock admin" })).ToHaveCountAsync(0);
        await lena.GetByRole(AriaRole.Button, new() { Name = "Unlock lena" }).ClickAsync();
        await ExpectSnackbarAsync("lena was unlocked and can sign in again.");
        await Expect(lena).ToContainTextAsync("Active");
        await Expect(lena.GetByRole(AriaRole.Button, new() { Name = "Unlock lena" })).ToHaveCountAsync(0);

        // The password is unchanged.
        await SwitchUserAsync(null, null);
        await LoginAsync("lena", "Lena-Password-12");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Overview", Level = 1 })).ToBeVisibleAsync();
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/admin/audit");
        await Expect(AuditRows.Filter(new() { HasText = "user.unlocked" }).First).ToContainTextAsync("lena");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Audit_log_lists_events_and_filters_by_action_actor_and_failures()
    {
        // Generate a failed and a successful sign-in plus an administrative action.
        await Server.CreateUserAsync("auditee", "Auditee-Password-1", Roles.Reader);
        await SwitchUserAsync(null, null);
        await AssertLoginFailsAsync("auditee", "wrong-password-1");
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/projects/legacy");
        await OpenTabAsync("projects.id", "settings");
        await Page.GetByLabel("Description").FillAsync("Audited change");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Save", Exact = true }).ClickAsync();
        await ExpectSnackbarAsync("Project saved.");

        await GotoAsync("/admin/audit");
        await Expect(AuditRows.Filter(new() { HasText = "project.updated" }).First).ToContainTextAsync("legacy");
        await Expect(AuditRows.Filter(new() { HasText = "login.failed" }).First).ToContainTextAsync("Failure");

        await Page.GetByLabel("Action").FillAsync("LOGIN.");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Apply filters" }).ClickAsync();
        await Expect(AuditRows.Filter(new() { HasText = "project.updated" })).ToHaveCountAsync(0);
        await Expect(AuditRows.Filter(new() { HasText = "login.succeeded" }).First).ToBeVisibleAsync();

        await Page.GetByText("Failures only").ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Apply filters" }).ClickAsync();
        await Expect(AuditRows.Filter(new() { HasText = "login.succeeded" })).ToHaveCountAsync(0);
        await Expect(AuditRows.Filter(new() { HasText = "auditee" }).First).ToContainTextAsync("login.failed");

        await Page.GetByLabel("Action").FillAsync("");
        await Page.GetByText("Failures only").ClickAsync();
        await Page.GetByLabel("Actor").FillAsync("administrator");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Apply filters" }).ClickAsync();
        await Expect(AuditRows.Filter(new() { HasText = "project.updated" }).First).ToBeVisibleAsync();
        await Expect(AuditRows.Filter(new() { HasText = "auditee" })).ToHaveCountAsync(0);

        // Area and channel: the change made in the user interface, with its old → new value; the export takes the same filters.
        await Page.GetByLabel("Actor").FillAsync("");
        await Page.GetByLabel("Area").SelectOptionAsync("project");
        await Page.GetByLabel("Channel").SelectOptionAsync("ui");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Apply filters" }).ClickAsync();
        var change = AuditRows.Filter(new() { HasText = "project.updated" }).First;
        await Expect(change).ToContainTextAsync("User interface");
        await Expect(change.GetByTestId("audit-details")).ToContainTextAsync("Description");
        await Expect(change.GetByTestId("audit-details")).ToContainTextAsync("Audited change");
        await Expect(AuditRows.Filter(new() { HasText = "login." })).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("audit-export-csv")).ToHaveAttributeAsync("href", new Regex("format=csv&area=project&channel=ui"));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Diagnostics_page_shows_system_information_and_recent_errors()
    {
        await GotoAsync("/admin/diagnostics");
        var page = Page.Locator("#ci-main");
        await Expect(page).ToContainTextAsync(Server.DataDirectory);
        await Expect(page).ToContainTextAsync("Sqlite");
        await Expect(page.Locator(".ci-status").Filter(new() { HasTextRegex = new Regex("^\\s*Healthy") })).ToBeVisibleAsync();
        var errors = page.Locator(".ci-table tbody tr").Filter(new() { HasText = "gone" });
        await Expect(errors.First).ToBeVisibleAsync();
        await Expect(page.GetByText("Skipped binary file.")).ToHaveCountAsync(0);
        await Expect(page.GetByText("The project has no enabled source folders.")).ToHaveCountAsync(0);

        // The health endpoint link works.
        var popup = await Context.RunAndWaitForPageAsync(() => Page.GetByRole(AriaRole.Link, new() { Name = "Health endpoint", Exact = false }).ClickAsync());
        await Expect(popup.Locator("body")).ToContainTextAsync("Healthy");
        await popup.CloseAsync();
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Reports_filter_by_project_and_period_and_export_html_and_pdf()
    {
        await GotoAsync("/reports");
        var content = Page.Locator("#ci-main");
        await Expect(content).ToContainTextAsync("Shop system");
        await SelectAsync("Project", "Shop system");
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Download PDF" })).ToHaveAttributeAsync("href", new Regex("projectId=shop"));
        await Page.GetByRole(AriaRole.Button, new() { Name = "7 days", Exact = true }).Or(Page.GetByText("7 days", new() { Exact = true })).First.ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Download PDF" })).ToHaveAttributeAsync("href", new Regex("days=7"));

        // HTML report in a new tab.
        var report = await Context.RunAndWaitForPageAsync(() => Page.GetByRole(AriaRole.Link, new() { Name = "Open HTML report" }).ClickAsync());
        await report.WaitForLoadStateAsync();
        Assert.Contains("/api/v1/reports/summary.html", report.Url, StringComparison.Ordinal);
        await Expect(report.Locator("body")).ToContainTextAsync("shop");
        await report.CloseAsync();

        // PDF download.
        var download = await Page.RunAndWaitForDownloadAsync(() => Page.GetByRole(AriaRole.Link, new() { Name = "Download PDF" }).ClickAsync());
        var file = Path.Combine(Server.Root, "report.pdf");
        await download.SaveAsAsync(file);
        var bytes = await File.ReadAllBytesAsync(file);
        Assert.True(bytes.Length > 1000);
        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Developer_page_copies_the_codex_cli_configuration_for_both_transports()
    {
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await GotoAsync("/developers");

        // Local (stdio, the default tab): the config.toml table with the CLI's MCP server and this installation's data directory.
        await Page.GetByRole(AriaRole.Tabpanel).GetByRole(AriaRole.Radio, new() { Name = "Codex CLI", Exact = true }).ClickAsync();
        var local = Page.GetByTestId("codex-local-toml");
        await Expect(local).ToContainTextAsync("[mcp_servers.contextindex.env]");
        var localToml = await CopyAndReadClipboardAsync(local.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Copy") }),
            text => text.StartsWith("[mcp_servers.contextindex]", StringComparison.Ordinal), "the local Codex configuration");
        Assert.Contains("args = [\"mcp\"]", localToml, StringComparison.Ordinal);
        Assert.Contains("ContextIndex__DataDirectory = ", localToml, StringComparison.Ordinal);
        await Expect(Page.GetByTestId("codex-local-command")).ToContainTextAsync("codex mcp add contextindex --env ContextIndex__DataDirectory=");

        // Remote (streamable HTTP): this host's endpoint; the API key comes from an environment variable as a bearer token.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Remote · HTTP" }).ClickAsync();
        // The click returns before the remote panel replaces the local one: choose the client in the remote panel, not again in the
        // local one (where Codex CLI is already chosen).
        await Expect(Page.GetByRole(AriaRole.Tabpanel).GetByTestId("mcp-endpoint")).ToBeVisibleAsync();
        var remoteCodex = Page.GetByRole(AriaRole.Tabpanel).GetByRole(AriaRole.Radio, new() { Name = "Codex CLI", Exact = true });
        await remoteCodex.ClickAsync();
        await Expect(remoteCodex).ToBeCheckedAsync();
        var mcpUrl = Server.BaseUrl + "/mcp";
        var remote = Page.GetByTestId("codex-remote-toml");
        var remoteToml = await CopyAndReadClipboardAsync(remote.GetByRole(AriaRole.Button, new() { NameRegex = new Regex("^Copy") }),
            text => text.Contains(mcpUrl, StringComparison.Ordinal), "the remote Codex configuration");
        Assert.Equal($"[mcp_servers.contextindex]\nurl = \"{mcpUrl}\"\nbearer_token_env_var = \"CONTEXTINDEX_API_KEY\"\n", remoteToml.Replace("\r\n", "\n"));
        await Expect(Page.GetByTestId("codex-remote-command"))
            .ToContainTextAsync($"codex mcp add contextindex --url {mcpUrl} --bearer-token-env-var CONTEXTINDEX_API_KEY");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Developer_page_copy_buttons_and_api_links_work()
    {
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await GotoAsync("/developers");
        // The local tab (default): the CLI must be on the PATH, with the link to "Installing the CLI" of the docs site in a new tab.
        var pathHint = Page.Locator("[data-ui-id='developers.local.cli-path-hint']");
        await Expect(pathHint).ToContainTextAsync("PATH");
        var installDocs = pathHint.GetByRole(AriaRole.Link, new() { NameRegex = new Regex("^Installing the CLI") });
        await Expect(installDocs).ToHaveAttributeAsync("href", new Regex("/docs/" + Regex.Escape(new ContextIndex.Infrastructure.Configuration.DocumentationOptions().ResolveVersion() ?? "") + "/cli/install$"));
        await Expect(installDocs).ToHaveAttributeAsync("target", "_blank");
        var mcpUrl = Server.BaseUrl + "/mcp";
        // The remote (HTTP) tab shows this host's MCP endpoint.
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Remote · HTTP" }).ClickAsync();
        await Expect(Page.GetByTestId("mcp-endpoint")).ToHaveTextAsync(mcpUrl);

        await CopyAndReadClipboardAsync(Page.GetByRole(AriaRole.Button, new() { Name = "Copy URL: Endpoint", Exact = true }), text => text == mcpUrl, "the MCP URL");

        await Page.Locator("[data-ui-id='developers.tab.api']").ClickAsync();
        var curl = await CopyAndReadClipboardAsync(Page.GetByRole(AriaRole.Button, new() { Name = "Copy: curl" }), text => text.Length > 0, "the curl example");
        await ExpectSnackbarAsync("Copied to the clipboard.");
        Assert.Contains("curl", curl, StringComparison.Ordinal);
        Assert.Contains(Server.BaseUrl + "/api/v1/search", curl, StringComparison.Ordinal);

        // The HTTP API: its base URL and the interactive docs of this host, copyable, and how requests authenticate.
        var apiUrl = Server.BaseUrl + "/api/v1";
        await Expect(Page.GetByTestId("api-endpoint")).ToHaveTextAsync(apiUrl);
        await Expect(Page.GetByTestId("api-docs-url")).ToHaveTextAsync(Server.BaseUrl + "/api/docs");
        await CopyAndReadClipboardAsync(Page.GetByTestId("api-endpoint-copy"), text => text == apiUrl, "the API URL");
        await CopyAndReadClipboardAsync(Page.GetByTestId("api-docs-copy"), text => text == Server.BaseUrl + "/api/docs", "the docs URL");
        await Expect(Page.GetByTestId("api-key-hint")).ToContainTextAsync("Authorization: Bearer");
        await Expect(Page.GetByTestId("api-key-link")).ToHaveAttributeAsync("href", "/account/api-keys");

        var docs = await Context.RunAndWaitForPageAsync(() => Page.GetByRole(AriaRole.Link, new() { Name = "API docs", Exact = true }).ClickAsync());
        await docs.WaitForLoadStateAsync();
        Assert.Contains("/api/docs", docs.Url, StringComparison.Ordinal);
        await Expect(docs.Locator("body")).ToContainTextAsync("ContextIndex API", new() { Timeout = 30_000 });
        await docs.CloseAsync();

        var openApi = await Context.RunAndWaitForPageAsync(() => Page.GetByRole(AriaRole.Link, new() { Name = "OpenAPI (JSON)" }).ClickAsync());
        await openApi.WaitForLoadStateAsync();
        Assert.EndsWith("/openapi/v1.json", openApi.Url, StringComparison.Ordinal);
        await Expect(openApi.Locator("body")).ToContainTextAsync("\"openapi\"");
        await openApi.CloseAsync();

        // From any page, the account menu leads to the developers page.
        await GotoAsync("/projects");
        await Page.GetByTestId("user-menu").ClickAsync();
        await Page.GetByRole(AriaRole.Menuitem, new() { Name = "Developers: API & MCP" }).ClickAsync();
        await Expect(Page.GetByTestId("api-endpoint")).ToHaveTextAsync(apiUrl);
        Assert.Equal("/developers", CurrentPath);
        await AssertHealthyAsync();
    }

    private ILocator AuditRows => Page.Locator(".ci-table tbody tr");

    private ILocator UserRow(string userName) =>
        Page.Locator(".ci-table").First.Locator("tbody tr").Filter(new() { Has = Page.Locator(".ci-mono", new() { HasTextRegex = new Regex($"^{Regex.Escape(userName)}$") }) });

    private ILocator PermissionRows => Page.Locator(".ci-table").Nth(1).Locator("tbody tr");

    private async Task LoginAsync(string user, string password)
    {
        await Page.GotoAsync("/account/login");
        await Page.GetByLabel("User name").FillAsync(user);
        await Page.GetByLabel("Password").FillAsync(password);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Page.WaitForURLAsync(url => !url.Contains("/account/login", StringComparison.Ordinal));
        // New users and users whose password an administrator reset save their recovery codes first.
        if (Page.Url.Contains("/account/recovery-codes", StringComparison.Ordinal)) await SaveRecoveryCodesAsync();
        await WaitForInteractiveAsync();
    }

    private async Task AssertLoginFailsAsync(string user, string password)
    {
        var page = await Context.NewPageAsync();
        AttachListeners(page);
        await page.GotoAsync("/account/login");
        await page.GetByLabel("User name").FillAsync(user);
        await page.GetByLabel("Password").FillAsync(password);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Expect(page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("Invalid user name or password.");
        await page.CloseAsync();
    }
}
