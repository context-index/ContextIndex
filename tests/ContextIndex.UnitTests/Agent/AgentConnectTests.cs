// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Agent;
using ContextIndex.Agent.Cli;
using ContextIndex.Agent.Cli.Tray;
using ContextIndex.Core.ClientAgents;

namespace ContextIndex.UnitTests.Agent;

/// <summary>
/// <c>contextindex-agent enroll --browser</c> (P2-04): the agent shows the user code and the approval page, opens the browser (unless
/// <c>--no-open</c>), polls until the request is approved and stores the device token, or stops when it is denied or expires.
/// </summary>
public sealed class AgentConnectTests : IDisposable
{
    private readonly List<string> opened = [];

    public AgentConnectTests()
    {
        AgentCommands.ConnectDelay = (_, _) => Task.CompletedTask;
        AgentCommands.OpenBrowser = url =>
        {
            opened.Add(url);
            return true;
        };
    }

    public void Dispose()
    {
        AgentCommands.ConnectDelay = (delay, token) => Task.Delay(delay, token);
        AgentCommands.OpenBrowser = _ => false;
    }

    [Fact]
    public async Task The_browser_approval_enrolls_the_device_after_the_user_approved_the_code()
    {
        using var host = new AgentTestHost();
        var (exit, output, error) = await host.RunAsync("enroll", "https://agent.test", "--browser", "--name", "TEST-PC");
        Assert.True(exit == 0, error);
        Assert.Contains(FakeAgentServer.ConnectUserCode, output, StringComparison.Ordinal);
        Assert.Contains("https://agent.test/account/agent/connect", output, StringComparison.Ordinal);
        Assert.Equal(["https://agent.test/account/agent/connect?code=" + FakeAgentServer.ConnectUserCode], opened);
        Assert.Equal(3, host.Server.ConnectPolls);
        Assert.Equal("TEST-PC", host.Server.ConnectStarted!.DeviceName);
        Assert.Contains("Enrolled TEST-PC", output, StringComparison.Ordinal);
        Assert.Equal(host.Server.Token, host.Workspace().Tokens.Read());
        Assert.DoesNotContain(host.Server.Token!, output + error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_tray_connects_in_the_browser_and_opens_the_dashboard()
    {
        using var host = new AgentTestHost();
        Assert.Equal(0, (await host.RunAsync("configure", "--scope", "user", "--server", "https://agent.test")).Exit);
        var menu = new TrayMenu(new AgentContext(AgentCatalog.Find("tray")!, [], [], TextWriter.Null, TextWriter.Null, TextReader.Null, inputRedirected: true,
            host.Environment, TestContext.Current.CancellationToken), new TrayStrings(System.Globalization.CultureInfo.GetCultureInfo("en")));

        menu.Invoke(TrayAction.Connect);
        await menu.Connecting;

        Assert.Equal(host.Server.Token, host.Workspace().Tokens.Read());
        menu.Invoke(TrayAction.Dashboard);
        Assert.Equal(["https://agent.test/account/agent/connect?code=" + FakeAgentServer.ConnectUserCode, "https://agent.test/account/agent"], opened);
    }

    [Theory]
    [InlineData(AgentConnectStatuses.Denied, "denied")]
    [InlineData(AgentConnectStatuses.Expired, "expired")]
    public async Task A_denied_or_expired_request_stops_without_a_token(string outcome, string message)
    {
        using var host = new AgentTestHost();
        host.Server.ConnectOutcome = outcome;
        var (exit, output, error) = await host.RunAsync("enroll", "https://agent.test", "--browser", "--no-open");
        Assert.Equal(AgentExitCodes.Failed, exit);
        Assert.Empty(opened);
        Assert.Contains(FakeAgentServer.ConnectUserCode, output, StringComparison.Ordinal);
        Assert.Contains(message, error, StringComparison.OrdinalIgnoreCase);
        Assert.Null(host.Server.Token);
    }

    [Fact]
    public async Task A_code_and_the_browser_approval_exclude_each_other_and_json_keeps_the_instructions_on_standard_error()
    {
        using var host = new AgentTestHost();
        var (exit, _, error) = await host.RunAsync("enroll", "https://agent.test", "--browser", "--code", FakeAgentServer.ValidCode);
        Assert.Equal(AgentExitCodes.Failed, exit);
        Assert.Contains("--browser", error, StringComparison.Ordinal);

        (exit, var output, error) = await host.RunAsync("enroll", "https://agent.test", "--browser", "--no-open", "--json");
        Assert.True(exit == 0, error);
        Assert.Contains(FakeAgentServer.ConnectUserCode, error, StringComparison.Ordinal);
        Assert.StartsWith("{", output.TrimStart(), StringComparison.Ordinal);
        Assert.DoesNotContain(FakeAgentServer.ConnectUserCode, output, StringComparison.Ordinal);
    }
}
