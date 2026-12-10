// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Agent;
using ContextIndex.Agent.Cli;

namespace ContextIndex.UnitTests.Agent;

/// <summary>The <c>contextindex-agent:</c> links the Windows installer registers (<c>enroll --link</c>, ticket P2-02).</summary>
public sealed class AgentLinkTests
{
    private const string Link = "contextindex-agent://connect?server=https%3A%2F%2Fagent.test&code=" + FakeAgentServer.ValidCode;

    [Theory]
    [InlineData("contextindex-agent://connect?server=https%3A%2F%2Fci.example.org&code=ABCD-EFGH-JKMN", "https://ci.example.org", "ABCD-EFGH-JKMN")]
    [InlineData("contextindex-agent:connect?server=https://ci.example.org", "https://ci.example.org", null)]
    [InlineData("CONTEXTINDEX-AGENT://connect/?code=abcdefghjkmn", null, "abcdefghjkmn")]
    public void Connect_links_give_the_server_and_the_code(string link, string? server, string? code)
    {
        var parsed = AgentCommands.ParseLink(link);
        Assert.Equal(server, parsed.Server);
        Assert.Equal(code, parsed.Code);
    }

    [Theory]
    [InlineData("https://ci.example.org/connect?code=ABCD-EFGH-JKMN")]
    [InlineData("contextindex-agent://logout")]
    [InlineData("contextindex-agent://connect?server=https://a.test&server=https://b.test")]
    [InlineData("not a link")]
    public void Other_links_are_refused(string link) =>
        Assert.Throws<AgentException>(() => AgentCommands.ParseLink(link));

    [Fact]
    public async Task A_link_enrolls_only_after_the_user_confirms_the_server()
    {
        using var host = new AgentTestHost();
        var refused = await host.RunInTerminalAsync("n\n", "enroll", "--link", Link);
        Assert.Equal(AgentExitCodes.Negative, refused.Exit);
        Assert.Contains("https://agent.test", refused.Output, StringComparison.Ordinal);
        Assert.Contains("Press Enter to close this window.", refused.Output, StringComparison.Ordinal);
        using (var workspace = host.Workspace()) Assert.Null(workspace.Tokens.Read());

        var accepted = await host.RunInTerminalAsync("y\n\n", "enroll", "--link", Link);
        Assert.True(accepted.Exit == 0, accepted.Error);
        using (var workspace = host.Workspace()) Assert.NotNull(workspace.Tokens.Read());
    }

    [Fact]
    public async Task A_link_without_a_terminal_never_enrolls()
    {
        using var host = new AgentTestHost();
        var result = await host.RunAsync("enroll", "--link", Link);
        Assert.Equal(AgentExitCodes.Failed, result.Exit);
        using var workspace = host.Workspace();
        Assert.Null(workspace.Tokens.Read());
    }

    [Fact]
    public async Task A_link_cannot_replace_an_enrollment_or_take_other_options()
    {
        using var host = new AgentTestHost();
        await host.EnrollAndAddAsync();
        var force = await host.RunInTerminalAsync("y\n", "enroll", "--link", Link, "--force");
        Assert.Equal(AgentExitCodes.Failed, force.Exit);
        Assert.Contains("--link cannot be combined", force.Error, StringComparison.Ordinal);
        var again = await host.RunInTerminalAsync("y\n", "enroll", "--link", Link);
        Assert.Equal(AgentExitCodes.Failed, again.Exit);
        Assert.Contains("already enrolled", again.Error, StringComparison.Ordinal);
    }
}
