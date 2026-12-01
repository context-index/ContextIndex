// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Projects;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Plugin loading enabled; the sample plugin is copied into the plugins folder and a project contains a .proto file.</summary>
public sealed class PluginServerFixture : ServerFixture
{
    public const string Project = "contracts";

    protected override AppServerOptions Options => new() {
        EnvironmentName = "Development", ConfigureServices = services => services.AddSingleton<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider()), Settings = new Dictionary<string, string?> { ["ContextIndex:Plugins:Enabled"] = "true" } };

    protected override async Task SeedAsync(AppServer app)
    {
        PluginFiles.Install(app.DataDirectory);
        var folder = Path.Combine(app.Root, "sources", Project);
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "orders.proto"), """
            syntax = "proto3";
            package shop;

            message OrderRequest {
              string id = 1;
            }

            service OrderService {
              rpc GetOrder (OrderRequest) returns (OrderReply);
            }

            message OrderReply {
              string id = 1;
            }
            """);
        await app.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().CreateAsync(AppServer.AdminScope, new Project
        {
            Id = Project, Name = "Contracts", IndexingMode = IndexingMode.Manual,
            Folders = [new SourceFolder { Name = "api", Path = folder, Kind = SourceKind.Code, GitMode = GitMode.None, IncludeExtensions = [".proto"] }],
        }));
        await app.IndexAndWaitAsync(Project);
    }
}

internal static class PluginFiles
{
    public const string RelativePath = "proto/ContextIndex.Samples.ProtoAnalyzer.dll";

    public static string Sample()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ContextIndex.sln"))) directory = directory.Parent;
        Assert.NotNull(directory);
        var bin = Path.Combine(directory.FullName, "samples", "ContextIndex.Samples.ProtoAnalyzer", "bin");
        var dll = Directory.EnumerateFiles(bin, "ContextIndex.Samples.ProtoAnalyzer.dll", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        Assert.True(dll is not null, "Build samples/ContextIndex.Samples.ProtoAnalyzer first (it is referenced by this test project).");
        return dll;
    }

    /// <summary>Copies the sample plugin (assembly, symbols, deps.json) into &lt;data&gt;/plugins/proto and returns its SHA-256.</summary>
    public static string Install(string dataDirectory)
    {
        var sample = Sample();
        var target = Path.Combine(dataDirectory, "plugins", "proto");
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(sample)!, "ContextIndex.Samples.ProtoAnalyzer.*"))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        return Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(sample)));
    }
}

/// <summary>
/// Plugin approval in the UI as documented in docs/PLUGINS.md: the administrator reviews the hash, confirms the approval by
/// typing the plugin id, the analyzer becomes active without a restart, re-indexing yields the plugin's entities, and
/// revoking deactivates it again.
/// </summary>
public sealed class PluginTests(PluginServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PluginServerFixture>(fixture, playwright), IClassFixture<PluginServerFixture>
{
    private ILocator Card => Page.Locator($"[data-testid=plugin-card][data-plugin-path='{PluginFiles.RelativePath}']");
    private ILocator Registry => Page.Locator("[data-testid=analyzer-registry] tbody tr");

    /// <summary>Opens the row's details (Plugin assemblies lists compact rows; the hashes, files and approval are in the details).</summary>
    private ILocator Detail => Page.Locator("[data-ui-id='admin.plugins.detail']");
    private async Task ExpandAsync()
    {
        await Card.GetByTestId("plugin-expand").ClickAsync();
        await Detail.Locator("#plugin-tab-technical").ClickAsync();
        await Expect(Detail.GetByTestId("plugin-details")).ToBeVisibleAsync();
    }
    private ILocator EntityRows => Page.GetByTestId("entity-table").Locator("tbody tr");

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Installed_deep_link_opens_the_plugin_detail_with_keyboard_accessible_tabs(string culture)
    {
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fadmin%2Fplugins");
        var tabs = Page.Locator("[data-ui-id='admin.plugins.tabs'] a");
        await Expect(tabs).ToHaveCountAsync(4);
        await tabs.Last.FocusAsync();
        await tabs.Last.PressAsync("Enter");
        await Expect(Page.Locator("[data-ui-key='settings'][aria-current='page']")).ToBeVisibleAsync();
        await GotoAsync("/admin/plugins#plugin-catalog-source");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/admin/plugins/settings#plugin-catalog-source$"));
        await tabs.First.ClickAsync();
        var id = await Card.GetAttributeAsync("data-plugin-id");
        Assert.False(string.IsNullOrWhiteSpace(id));
        await GotoAsync("/admin/plugins?installed=" + Uri.EscapeDataString(id));
        var detail = Page.Locator("[data-ui-id='admin.plugins.detail']");
        await Expect(detail).ToBeVisibleAsync();
        if (culture == "ar") await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Page.SetViewportSizeAsync(320, 860);
        var overview = detail.Locator("#plugin-tab-overview");
        await overview.FocusAsync();
        await overview.PressAsync("End");
        await Expect(detail.Locator("#plugin-tab-technical")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(detail.GetByTestId("plugin-sha256")).ToBeVisibleAsync();
        await GotoAsync("/admin/plugins/my-blog");
        await Expect(Page.Locator("[data-ui-id='admin.plugins.detail']")).ToContainTextAsync("my-blog");
    }

    [Fact]
    public async Task Plugin_is_approved_in_the_ui_activated_without_restart_used_for_indexing_and_revoked()
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(PluginFiles.Sample())));
        await Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await GotoAsync("/admin/plugins/settings");
        await Expect(Page.GetByText("Enabled for approved assemblies")).ToBeVisibleAsync();
        await GotoAsync("/admin/plugins");
        await Expect(Card.Locator("[data-testid=plugin-status]")).ToHaveTextAsync("Needs approval");
        await Expect(Card).ToContainTextAsync("Protocol Buffers (sample plugin)");
        // Installing packages is not offered yet (ContextIndex:Plugins:PackageInstallAvailable off): the section says so, the present plugin works.
        await Page.GetByTestId("plugin-upload-open").ClickAsync();
        var install = Page.Locator("[data-testid=plugin-install]");
        await Expect(install.Locator("[data-testid=plugin-install-unavailable]")).ToContainTextAsync("Plugins are not available yet");
        await Expect(install.Locator("[data-testid=plugin-upload]")).ToHaveCountAsync(0);
        await Expect(install.Locator("[data-testid=plugin-instance-id]")).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await ExpandAsync();
        // The hash is shortened in the row's details; the full value is its data-value, its tooltip and what the copy button copies.
        await Expect(Detail.Locator("[data-testid=plugin-sha256]")).ToHaveAttributeAsync("data-value", hash);
        await Expect(Detail.Locator("[data-testid=plugin-sha256]")).ToHaveTextAsync(hash[..8] + "…" + hash[^8..]);
        // Every package file is part of the approval, including the files that decide what is loaded (.deps.json).
        foreach (var file in new[] { "ContextIndex.Samples.ProtoAnalyzer.pdb", "ContextIndex.Samples.ProtoAnalyzer.deps.json", "ContextIndex.Samples.ProtoAnalyzer.runtimeconfig.json" })
            await Expect(Detail.Locator("[data-testid=plugin-dependency]").Filter(new() { HasText = file })).ToHaveCountAsync(1);
        await CopyAndReadClipboardAsync(Detail.GetByRole(AriaRole.Button, new() { Name = "Copy hash" }).First, text => text == hash, "the hash in the clipboard");
        await ExpectSnackbarAsync("Copied to the clipboard.");
        await GotoAsync("/admin/settings?tab=code-extensions");
        await Expect(Registry.Filter(new() { HasText = "Protocol Buffers" })).ToHaveCountAsync(0);
        // Not analyzed yet: the service is unknown.
        await SearchEntitiesAsync("OrderService");
        await Expect(EntityRows.Filter(new() { HasText = "OrderService" })).ToHaveCountAsync(0);

        // The confirmation dialog shows the hash, warns about the permissions and requires the plugin id.
        await GotoAsync("/admin/plugins");
        await Card.GetByTestId("plugin-approve").ClickAsync();
        var dialog = Page.Locator("[data-testid=plugin-approve-dialog]");
        await Expect(dialog).ToBeVisibleAsync();
        await dialog.Locator("summary").ClickAsync();
        await Expect(dialog.Locator("[data-testid=plugin-approve-sha256]")).ToHaveTextAsync(hash);
        await Expect(dialog).ToContainTextAsync("run inside ContextIndex with its permissions");
        var confirm = Page.GetByRole(AriaRole.Button, new() { Name = "Approve", Exact = true });
        await Expect(confirm).ToBeDisabledAsync();
        var idField = Page.GetByLabel("Type the plugin id \"sample-proto\" to confirm");
        await idField.FillAsync("sample");
        await Expect(confirm).ToBeDisabledAsync();
        await idField.FillAsync("sample-proto");
        await Page.GetByLabel("Note (optional, e.g. review reference)").FillAsync("Reviewed in E2E");
        await Expect(confirm).ToBeEnabledAsync();
        await confirm.ClickAsync();
        await ExpectSnackbarAsync("The plugin is active.");
        await Page.GetByTestId("plugin-approve-done").ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();

        // Active immediately: no restart, the analyzer is in the registry.
        await Expect(Card.Locator("[data-testid=plugin-status]")).ToHaveTextAsync("In use");
        await ExpandAsync();
        await Expect(Detail.Locator("[data-testid=plugin-contributions]")).ToContainTextAsync("content-analyzer:proto");
        await Expect(Detail).ToContainTextAsync("Approved by Administrator");
        await Expect(Detail).ToContainTextAsync("Reviewed in E2E");
        await GotoAsync("/admin/settings?tab=code-extensions");
        await Expect(Registry.Filter(new() { HasText = "Protocol Buffers" })).ToContainTextAsync("plugin:sample-proto");
        await GotoAsync("/admin/plugins/settings");
        var approvals = Page.Locator("[data-testid=plugin-approvals] tbody tr").Filter(new() { HasText = hash });
        await Expect(approvals).ToHaveCountAsync(1);

        // Re-index from the hint: the unchanged .proto file is re-analyzed by the plugin.
        await GotoAsync("/admin/plugins");
        var runsBefore = await RunCountAsync();
        await Page.GetByTestId("plugins-menu").ClickAsync();
        await Page.GetByTestId("plugin-reindex").ClickAsync();
        await ExpectSnackbarAsync("Indexing queued for 1 project.");
        await WaitForRunsAsync(runsBefore + 1);
        await SearchEntitiesAsync("OrderService");
        await Expect(EntityRows.Filter(new() { HasText = "OrderService" }).First).ToContainTextAsync("service");
        await SearchEntitiesAsync("OrderRequest");
        await Expect(EntityRows.Filter(new() { HasText = "OrderRequest" }).First).ToBeVisibleAsync();

        // Revoke (in the row's menu): deactivated immediately, the next run removes the plugin's entities.
        await GotoAsync("/admin/plugins");
        await Card.GetByTestId("plugin-actions").ClickAsync();
        await Card.GetByTestId("plugin-revoke").ClickAsync();
        await ConfirmDialogAsync("Revoke");
        await ExpectSnackbarAsync("The plugin was deactivated");
        await Expect(Card.Locator("[data-testid=plugin-status]")).ToHaveTextAsync("Needs approval");
        await GotoAsync("/admin/settings?tab=code-extensions");
        await Expect(Registry.Filter(new() { HasText = "Protocol Buffers" })).ToHaveCountAsync(0);
        await GotoAsync("/admin/plugins/settings");
        await Expect(approvals).ToHaveCountAsync(0);
        await GotoAsync("/admin/plugins");
        runsBefore = await RunCountAsync();
        await Page.GetByTestId("plugins-menu").ClickAsync();
        await Page.GetByTestId("plugin-reindex").ClickAsync();
        await ExpectSnackbarAsync("Indexing queued for 1 project.");
        await WaitForRunsAsync(runsBefore + 1);
        await SearchEntitiesAsync("OrderService");
        await Expect(EntityRows.Filter(new() { HasText = "OrderService" })).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    /// <summary>
    /// Plugin assemblies at desktop and phone width, left to right and right to left: the row and its opened details stay inside the page
    /// (no sideways scrolling), the name, the chips and the actions stay inside the row, and the hashes are shortened. Screenshots of both
    /// themes with CONTEXTINDEX_E2E_SCREENSHOTS.
    /// </summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Plugin_assemblies_fit_the_page_at_desktop_and_phone_width_in_both_directions(string culture)
    {
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fadmin%2Fplugins");
        await Expect(Card).ToBeVisibleAsync();
        if (culture == "ar") await Expect(Page.Locator("html")).ToHaveAttributeAsync("dir", "rtl");
        await Card.GetByTestId("plugin-expand").FocusAsync();
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        foreach (var width in new[] { 1280, 390, 320 })
        {
            await Page.SetViewportSizeAsync(width, 1400);
            await Card.ScrollIntoViewIfNeededAsync();
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                foreach (var theme in new[] { "light", "dark" })
                {
                    await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                    await Page.WaitForTimeoutAsync(400);
                    await Page.Locator("[data-testid=plugin-list]").ScreenshotAsync(new() { Path = Path.Combine(directory, $"plugin-assemblies-{culture}-{width}-{theme}.png") });
                }
            }
            var layout = await Page.EvaluateAsync<AssembliesLayout>("""
                () => {
                  const row = document.querySelector('[data-testid=plugin-card]').getBoundingClientRect();
                  const inside = s => [...document.querySelectorAll('[data-testid=plugin-card] ' + s)].every(e => {
                    const r = e.getBoundingClientRect();
                    return r.width === 0 || (r.left >= row.left - 1 && r.right <= row.right + 1);
                  });
                  return {
                    overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
                    inside: inside('[data-testid=plugin-expand]') && inside('[data-testid=plugin-status]') && inside('[data-testid=plugin-actions]')
                      && inside('[data-testid=plugin-sha256]'),
                  };
                }
                """);
            Assert.True(layout.Overflow <= 0, $"The page scrolls sideways by {layout.Overflow} px at {width} px ({culture}).");
            Assert.True(layout.Inside, $"A part of the plugin row leaves the row at {width} px ({culture}).");
        }
        await ExpandAsync();
        await Expect(Detail.GetByTestId("plugin-sha256")).ToContainTextAsync("…");
        await Page.SetViewportSizeAsync(1280, 900);
        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fplugins");
    }

    /// <summary>
    /// The link of the Dark Mode dialog ("its theme is not switched on yet"): the ui-contributions row under Extension points is rendered,
    /// scrolled into view and highlighted. It was the 15th of 16 points on a table of ten rows per page, so the link landed on a page without it.
    /// </summary>
    [Fact]
    public async Task The_dark_mode_link_reaches_the_ui_contributions_row_of_the_extension_points()
    {
        await GotoAsync(ContextIndex.Web.Components.Shared.DarkModePluginDialog.SettingsLink(ContextIndex.Core.Extensions.UiThemeWithheld.NotSelected));
        var row = Page.Locator("#plugin-extension-point-ui-contributions");
        await Expect(row).ToBeVisibleAsync();
        await Expect(row).ToHaveClassAsync(new Regex("is-linked"));
        await Expect(row.GetByTestId("extension-point-default")).ToContainTextAsync("light theme");
        await Expect(row).ToBeInViewportAsync();
        // Every point is on the page: no pager below the table.
        await Expect(Page.Locator("[data-ui-id='admin.plugins.features.point']")).ToHaveCountAsync(ContextIndex.Core.Plugins.PluginExtensionPoints.All.Count);
        await Expect(Page.Locator("[data-testid=plugin-extension-points] .ci-table-pager")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    private sealed class AssembliesLayout
    {
        public double Overflow { get; set; }
        public bool Inside { get; set; }
    }

    private async Task SearchEntitiesAsync(string name)
    {
        await GotoAsync("/explore");
        await Page.GetByLabel("Name or key").FillAsync(name);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Search", Exact = true }).ClickAsync();
        await Expect(Page).ToHaveURLAsync(new Regex("/explore\\?q=" + name));
    }

    private Task<int> RunCountAsync() => Server.WithScopeAsync(sp =>
        sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking().CountAsync(r => r.ProjectId == PluginServerFixture.Project));

    private Task WaitForRunsAsync(int count) => EventuallyAsync(
        () => Server.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexRuns.AsNoTracking()
            .Where(r => r.ProjectId == PluginServerFixture.Project).Select(r => r.Status).ToListAsync()),
        statuses => statuses.Count >= count && statuses.All(s => s is not (IndexRunStatus.Queued or IndexRunStatus.Running)),
        "the re-index run", timeoutMs: 120_000);
}

/// <summary>Plugin loading disabled by the deployment, then approval by configuration (read-only in the UI).</summary>
public sealed class PluginConfigurationTests(PluginConfigurationFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PluginConfigurationFixture>(fixture, playwright), IClassFixture<PluginConfigurationFixture>
{
    private ILocator Card => Page.Locator($"[data-testid=plugin-card][data-plugin-path='{PluginFiles.RelativePath}']");

    [Fact]
    public async Task Disabled_loading_is_explained_and_configuration_approvals_are_read_only()
    {
        var hash = PluginFiles.Install(Server.DataDirectory);
        await GotoAsync("/admin/plugins/settings");
        await Expect(Page.Locator("[data-testid=plugin-loading-disabled]")).ToContainTextAsync("ContextIndex:Plugins:Enabled");
        await Expect(Page.Locator("[data-testid=plugin-loading]")).ToContainTextAsync("ContextIndex__Plugins__Enabled=true");
        await GotoAsync("/admin/plugins");
        await Expect(Card.Locator("[data-testid=plugin-status]")).ToHaveTextAsync("Blocked by configuration");
        await Expect(Card.GetByTestId("plugin-approve")).ToHaveCountAsync(0);

        // The hash approval is read-only and cannot authorize unsigned code in production.
        await Page.GotoAsync("about:blank"); // leave the circuit before the server stops
        await Fixture.RestartAsync(new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:Enabled"] = "true", ["ContextIndex:Plugins:ApprovedSha256:0"] = hash,
        });
        await SwitchUserAsync(AppServer.AdminUser, AppServer.AdminPassword);
        await GotoAsync("/admin/plugins/settings");
        await Expect(Page.GetByText("1 hash approved by configuration")).ToBeVisibleAsync();
        await GotoAsync("/admin/plugins");
        await Expect(Card.Locator("[data-testid=plugin-status]")).ToHaveTextAsync("Failed");
        await Card.GetByTestId("plugin-expand").ClickAsync();
        await Page.Locator("#plugin-tab-technical").ClickAsync();
        await Expect(Page.GetByTestId("plugin-details")).ToContainTextAsync("Approved by configuration");
        await Expect(Page.GetByTestId("plugin-details")).ToContainTextAsync(ContextIndex.Core.Text.ServiceMessages.PluginFirstPartyRequired);
        await GotoAsync("/admin/plugins");
        await Expect(Card.GetByRole(AriaRole.Button, new() { Name = "Revoke plugin sample-proto" })).ToHaveCountAsync(0);
        await GotoAsync("/admin/plugins/settings");
        var approval = Page.Locator("[data-testid=plugin-approvals] tbody tr").Filter(new() { HasText = hash });
        await Expect(approval).ToHaveCountAsync(1);
        await Expect(approval).ToContainTextAsync("Read-only here");
        await Expect(approval.GetByRole(AriaRole.Button, new() { Name = "Revoke" })).ToHaveCountAsync(0);
        await GotoAsync("/admin/settings?tab=code-extensions");
        await Expect(Page.Locator("[data-testid=analyzer-registry] tbody tr").Filter(new() { HasText = "Protocol Buffers" })).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }
}
