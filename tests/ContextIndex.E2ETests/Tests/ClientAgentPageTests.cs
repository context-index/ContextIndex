// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net.Http.Json;
using ContextIndex.Core.ClientAgents;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Modules.ClientSync;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>A server in Central mode with the client agent switched on (it is off by default).</summary>
public sealed class ClientAgentServerFixture : ServerFixture
{
    protected override AppServerOptions Options => new()
    {
        Settings = new Dictionary<string, string?>
        {
            ["ContextIndex:DeploymentMode"] = "Central", ["ContextIndex:AllowInsecureHttp"] = "true",
        },
    };

    protected override Task SeedAsync(AppServer app) =>
        app.Services.GetRequiredService<ClientAgentPolicyService>().SaveAsync(new ClientAgentPolicy { Enabled = true }, "admin", null, CancellationToken.None);
}

/// <summary>
/// /account/agent in the browser (ticket P1-08): a code is created and shown once, an agent enrolls with it over the agent protocol (a fake
/// agent: one HTTP request), the device appears on the page and is revoked there; the administration page lists it.
/// </summary>
public sealed class ClientAgentPageTests(ClientAgentServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ClientAgentServerFixture>(fixture, playwright), IClassFixture<ClientAgentServerFixture>
{
    [Fact]
    public async Task A_code_connects_a_device_that_appears_on_the_page_and_is_revoked_there()
    {
        await GotoAsync("/account/agent");
        await Expect(Page.Locator("[data-ui-id='account.agent']")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("agent-no-devices")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("agent-download-primary")).ToHaveAttributeAsync("href", new System.Text.RegularExpressions.Regex("^https://github.com/"));

        await Page.GetByTestId("agent-create-code").ClickAsync();
        var codeValue = Page.GetByTestId("agent-code-value");
        await Expect(codeValue).ToHaveTextAsync(new System.Text.RegularExpressions.Regex("^[0-9A-Z]{4}-[0-9A-Z]{4}-[0-9A-Z]{4}$"));
        var code = (await codeValue.TextContentAsync())!.Trim();
        await Expect(Page.GetByTestId("agent-enroll-command")).ToContainTextAsync("--code " + code);
        // The expiry is shown in the browser's time zone (js/ci.js fills the <time>).
        await Expect(Page.Locator("[data-testid='agent-code-expires'] time")).Not.ToBeEmptyAsync();

        // The fake agent enrolls with the code over the agent protocol.
        using (var agent = new HttpClient { BaseAddress = Server.BaseUri })
        {
            var enrolled = await agent.PostAsJsonAsync(ClientAgentProtocol.BasePath.TrimStart('/') + "/enroll", new AgentEnrollRequest(code, "e2e-laptop", "linux-x64", "1.0.0"));
            Assert.True(enrolled.IsSuccessStatusCode, await enrolled.Content.ReadAsStringAsync());
        }

        // Done: the code is gone for good; the page shows the new device.
        await Page.GetByTestId("agent-code-done").ClickAsync();
        await Expect(Page.GetByTestId("agent-code-value")).ToHaveCountAsync(0);
        await GotoAsync("/account/agent");
        var devices = Page.GetByTestId("agent-devices");
        await Expect(devices).ToContainTextAsync("e2e-laptop");
        await Expect(Page.GetByTestId("agent-device-active")).ToHaveCountAsync(1);

        // The administrator sees it too (metadata only).
        await GotoAsync("/admin/client-agents?tab=devices");
        await Expect(Page.GetByTestId("agent-admin-devices")).ToContainTextAsync("e2e-laptop");

        await GotoAsync("/account/agent");
        await Page.GetByTestId("agent-device-revoke").ClickAsync();
        var dialog = Page.GetByRole(AriaRole.Alertdialog);
        await Expect(dialog).ToContainTextAsync("e2e-laptop");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Revoke", Exact = true }).ClickAsync();
        await Expect(Page.GetByTestId("agent-no-devices")).ToBeVisibleAsync();
        await Page.Locator("input[data-ui-id='account.agent.devices.show-revoked']").CheckAsync();
        await Expect(Page.GetByTestId("agent-device-revoked")).ToHaveCountAsync(1);
        await AssertHealthyAsync();
    }
}
