// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net.Http.Json;
using ContextIndex.Core.ClientAgents;
using ContextIndex.E2ETests.Infrastructure;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// The browser approval of the client agent (ticket P2-04) in the browser: a fake agent starts a connect request over the agent protocol,
/// the signed-in user opens the link the agent would open, sees what the agent reported, approves after the confirmation, and the agent's
/// poll receives its device token once; a second request is denied and its agent hears <c>denied</c>.
/// </summary>
public sealed class ClientAgentConnectPageTests(ClientAgentServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ClientAgentServerFixture>(fixture, playwright), IClassFixture<ClientAgentServerFixture>
{
    private async Task<AgentConnectStartResponse> StartAsync(HttpClient agent, string name)
    {
        var response = await agent.PostAsJsonAsync(ClientAgentProtocol.BasePath.TrimStart('/') + ClientAgentProtocol.Routes.Connect,
            new AgentConnectStartRequest(name, "linux-x64", "1.0.0") { OsDescription = "Ubuntu 24.04" });
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<AgentConnectStartResponse>())!;
    }

    private static async Task<AgentConnectPollResponse> PollAsync(HttpClient agent, string deviceCode)
    {
        var response = await agent.PostAsJsonAsync(ClientAgentProtocol.BasePath.TrimStart('/') + ClientAgentProtocol.Routes.ConnectPoll,
            new AgentConnectPollRequest(deviceCode));
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<AgentConnectPollResponse>())!;
    }

    [Fact]
    public async Task An_agent_is_approved_on_the_connect_page_and_another_is_denied()
    {
        using var agent = new HttpClient { BaseAddress = Server.BaseUri };
        var started = await StartAsync(agent, "e2e-build-server");
        Assert.Equal(AgentConnectStatuses.Pending, (await PollAsync(agent, started.DeviceCode)).Status);

        // The link the agent opens: the page looks the code up at once.
        await GotoAsync(ClientAgentProtocol.ConnectPagePath + "?code=" + started.UserCode);
        await Expect(Page.Locator("[data-ui-id='account.agent.approve']")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("agent-approve-user-code")).ToHaveTextAsync(started.UserCode);
        await Expect(Page.GetByTestId("agent-approve-device")).ToHaveTextAsync("e2e-build-server");

        await Page.GetByTestId("agent-approve-approve").ClickAsync();
        await Page.GetByTestId("agent-approve-confirm").ClickAsync();
        await Expect(Page.GetByTestId("agent-approve-outcome")).ToContainTextAsync("e2e-build-server");

        await Task.Delay(TimeSpan.FromSeconds(4.2));
        var approved = await PollAsync(agent, started.DeviceCode);
        Assert.Equal(AgentConnectStatuses.Approved, approved.Status);
        Assert.StartsWith("cid_", approved.Enrollment!.Token, StringComparison.Ordinal);
        await Task.Delay(TimeSpan.FromSeconds(4.2));
        Assert.Equal(AgentConnectStatuses.Expired, (await PollAsync(agent, started.DeviceCode)).Status);

        await GotoAsync("/account/agent");
        await Expect(Page.GetByTestId("agent-devices")).ToContainTextAsync("e2e-build-server");

        // A second request, entered by hand (lower case, without the dash), is denied.
        var second = await StartAsync(agent, "e2e-unknown-pc");
        await GotoAsync(ClientAgentProtocol.ConnectPagePath);
        await Page.Locator("#agent-approve-code").FillAsync(second.UserCode.Replace("-", "").ToLowerInvariant());
        await Page.GetByTestId("agent-approve-find").ClickAsync();
        await Expect(Page.GetByTestId("agent-approve-device")).ToHaveTextAsync("e2e-unknown-pc");
        await Page.GetByTestId("agent-approve-deny").ClickAsync();
        await Expect(Page.GetByTestId("agent-approve-outcome")).ToBeVisibleAsync();
        Assert.Equal(AgentConnectStatuses.Denied, (await PollAsync(agent, second.DeviceCode)).Status);
        await AssertHealthyAsync();
    }
}
