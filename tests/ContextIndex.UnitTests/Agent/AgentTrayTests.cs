// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Agent;
using ContextIndex.Agent.Cli;
using ContextIndex.Agent.Cli.Tray;

namespace ContextIndex.UnitTests.Agent;

/// <summary>The tray icon's menu (the same on every operating system); the native icons need a desktop and are not tested here.</summary>
public sealed class AgentTrayTests
{
    private static TrayMenu Menu(AgentTestHost host) => new(
        new AgentContext(AgentCatalog.Find("tray")!, [], [], TextWriter.Null, TextWriter.Null, TextReader.Null, inputRedirected: true, host.Environment,
            TestContext.Current.CancellationToken),
        new TrayStrings(CultureInfo.GetCultureInfo("en")));

    [Fact]
    public void Every_tray_text_exists_in_every_language_with_its_placeholders()
    {
        var all = TrayStrings.All();
        Assert.Equal(["ar", "de", "el", "en", "es", "fr", "it", "pt", "tr"], all.Keys.Order(StringComparer.Ordinal));
        static string Placeholders(string text) => string.Join(',', Regex.Matches(text, @"\{\d\}").Select(m => m.Value).Order(StringComparer.Ordinal));
        foreach (var (language, texts) in all)
        {
            Assert.Equal(all["en"].Keys.Order(StringComparer.Ordinal), texts.Keys.Order(StringComparer.Ordinal));
            foreach (var (key, text) in texts)
                Assert.True(text.Length > 0 && Placeholders(text) == Placeholders(all["en"][key]), $"{language}: {key}");
        }
        Assert.True(new TrayStrings(CultureInfo.GetCultureInfo("ar-EG")).RightToLeft);
    }

    [Fact]
    public async Task The_menu_offers_to_connect_then_shows_the_status_and_pauses_and_resumes_the_folders()
    {
        using var host = new AgentTestHost();
        var menu = Menu(host);
        Assert.Contains(menu.Items(), i => i.Text.Contains("contextindex-agent enroll", StringComparison.Ordinal));
        Assert.DoesNotContain(menu.Items(), i => i.Action == TrayAction.Connect);

        var configure = await host.RunAsync("configure", "--scope", "user", "--server", "https://agent.test");
        Assert.True(configure.Exit == 0, configure.Error);
        Assert.Contains(menu.Items(), i => i.Action == TrayAction.Connect);

        await host.EnrollAndAddAsync();
        var items = menu.Items();
        Assert.Contains(items, i => i.Text == "Server: agent.test");
        Assert.Contains(items, i => i.Text == "Synced folders: 1");
        Assert.Contains(items, i => i.Action == TrayAction.Dashboard);
        Assert.Contains(items, i => i.Action == TrayAction.Pause);
        Assert.DoesNotContain(items, i => i.Text.Contains(host.Server.Token!, StringComparison.Ordinal));

        menu.Invoke(TrayAction.Pause);
        Assert.All(host.Workspace().State.ListRoots(), r => Assert.True(r.Paused));
        Assert.Contains(menu.Items(), i => i.Action == TrayAction.Resume);
        menu.Invoke(TrayAction.Resume);
        Assert.All(host.Workspace().State.ListRoots(), r => Assert.False(r.Paused));

        // The next handshake reports that the icon was shown, once.
        var sync = await host.RunAsync("sync");
        Assert.True(sync.Exit == 0, sync.Error);
        Assert.Single(host.Server.Hellos, h => h.TrayShown);
        menu.Items();
        Assert.True((await host.RunAsync("sync")).Exit == 0);
        Assert.Single(host.Server.Hellos, h => h.TrayShown);

        menu.Invoke(TrayAction.Hide);
        Assert.True(menu.Hidden);
    }

    [Fact]
    public async Task The_tray_command_says_why_there_is_no_icon_and_exits_with_1()
    {
        using var host = new AgentTestHost();
        host.Variables[TrayCommand.DisableVariable] = "0";
        var (exit, output, _) = await host.RunAsync("tray");
        Assert.Equal(AgentExitCodes.Negative, exit);
        Assert.Contains(TrayCommand.DisableVariable, output, StringComparison.Ordinal);
    }
}
