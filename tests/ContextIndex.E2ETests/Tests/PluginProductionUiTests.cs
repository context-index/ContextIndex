// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Core.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A production host, which accepts no unsigned package, with an installed one whose manifest id is not the id its assembly declares.
/// </summary>
public sealed class PluginProductionUiServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new()
    {
        Settings = new Dictionary<string, string?> { ["ContextIndex:Plugins:Enabled"] = "true" },
        ConfigureServices = services => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()),
    };

    protected override Task SeedAsync(AppServer app)
    {
        PluginFiles.Install(app.DataDirectory);
        return File.WriteAllTextAsync(Path.Combine(app.DataDirectory, "plugins", "proto", "contextindex-plugin.json"), """
            {
              "schemaVersion": 1, "id": "example.proto", "name": "Example plugin", "version": "1.0.0",
              "publisher": { "name": "Example" }, "license": "MIT", "pluginApiVersion": 1, "pluginApiMinorVersion": 6,
              "host": { "minVersion": "0.9.0" }, "capabilities": ["vector-search"], "pricing": { "model": "paid" }
            }
            """);
    }
}

public sealed class PluginProductionUiTests(PluginProductionUiServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PluginProductionUiServerFixture>(fixture, playwright), IClassFixture<PluginProductionUiServerFixture>
{
    [Fact]
    public async Task Review_and_approve_on_Features_opens_the_dialog_that_says_why_the_package_is_refused()
    {
        await GotoAsync("/admin/plugins/features?point=vector-search");
        var card = Page.Locator("#plugin-extension-point-vector-search");
        await card.Locator("[data-ui-id='admin.plugins.features.approve']").ClickAsync();
        await Expect(Page.GetByTestId("plugin-approve-refused")).ToContainTextAsync(ServiceMessages.PluginFirstPartyRequired);
        await Expect(Page.GetByTestId("plugin-approve-confirm")).ToBeDisabledAsync();
        await Expect(Page.GetByTestId("plugin-confirm-id")).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Escape");
        await card.Locator("[data-ui-id='admin.plugins.features.licence']").ClickAsync();
        await Expect(Page.Locator("[data-ui-id='admin.plugins.features.licence-dialog']")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }
}

/// <summary>An installed package on a host whose plugin loading is switched off.</summary>
public sealed class PluginLoadingOffUiServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new()
    {
        Settings = new Dictionary<string, string?> { ["ContextIndex:Plugins:Enabled"] = "false" },
        ConfigureServices = services => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()),
    };

    protected override Task SeedAsync(AppServer app)
    {
        PluginFiles.Install(app.DataDirectory);
        return File.WriteAllTextAsync(Path.Combine(app.DataDirectory, "plugins", "proto", "contextindex-plugin.json"), """
            {
              "schemaVersion": 1, "id": "sample-proto", "name": "Example plugin", "version": "1.0.0",
              "publisher": { "name": "Example" }, "license": "MIT", "pluginApiVersion": 1, "pluginApiMinorVersion": 6,
              "host": { "minVersion": "0.9.0" }, "capabilities": ["vector-search"], "pricing": { "model": "paid" }
            }
            """);
    }
}

public sealed class PluginLoadingOffUiTests(PluginLoadingOffUiServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PluginLoadingOffUiServerFixture>(fixture, playwright), IClassFixture<PluginLoadingOffUiServerFixture>
{
    [Fact]
    public async Task Review_and_approve_with_plugin_loading_off_leads_to_the_page_of_the_plugin()
    {
        await GotoAsync("/admin/plugins/features?point=vector-search");
        await Page.Locator("#plugin-extension-point-vector-search [data-ui-id='admin.plugins.features.approve']").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/admin/plugins/sample-proto$"), new() { Timeout = 30_000 });
        await Expect(Page.Locator("[data-ui-id='admin.plugins.detail.status']")).ToBeVisibleAsync();
        await AssertHealthyAsync();
    }
}
