// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Cli.Framework;
using ContextIndex.Cli.Tray;

namespace ContextIndex.IntegrationTests.Cli;

/// <summary>
/// The server's own tray icon (<c>contextindex tray</c>, distinct from the client agent's own tray, ContextIndex.Agent/Cli/Tray): the menu's
/// text and translations, the URLs it shows, and the guard that refuses to run without a desktop. The native Windows message loop
/// (WindowsServerTray) itself needs a real desktop and is not tested here (the same scope as AgentTrayTests for the agent's tray).
/// </summary>
public sealed class ServerTrayCommandTests
{
    [Fact]
    public void Every_tray_text_exists_in_every_language_with_its_placeholders()
    {
        var all = ServerTrayStrings.All();
        Assert.Equal(["ar", "de", "el", "en", "es", "fr", "it", "pt", "tr"], all.Keys.Order(StringComparer.Ordinal));
        static string Placeholders(string text) => string.Join(',', Regex.Matches(text, @"\{\d\}").Select(m => m.Value).Order(StringComparer.Ordinal));
        foreach (var (language, texts) in all)
        {
            Assert.Equal(all["en"].Keys.Order(StringComparer.Ordinal), texts.Keys.Order(StringComparer.Ordinal));
            foreach (var (key, text) in texts)
                Assert.True(text.Length > 0 && Placeholders(text) == Placeholders(all["en"][key]), $"{language}: {key}");
        }
        Assert.True(new ServerTrayStrings(CultureInfo.GetCultureInfo("ar-EG")).RightToLeft);
        Assert.False(new ServerTrayStrings(CultureInfo.GetCultureInfo("en-US")).RightToLeft);
    }

    [Fact]
    public void Urls_default_to_the_documented_loopback_address_and_otherwise_parse_the_option()
    {
        var defaulted = ServerTrayCommand.ParseUrls(null);
        Assert.Equal(["http://127.0.0.1:5184/"], defaulted.Select(u => u.ToString()));

        var parsed = ServerTrayCommand.ParseUrls("http://127.0.0.1:5184/;http://192.168.1.5:5184/");
        Assert.Equal(["http://127.0.0.1:5184/", "http://192.168.1.5:5184/"], parsed.Select(u => u.ToString()));

        // Garbage falls back to the default rather than crash the tray helper.
        Assert.Equal(["http://127.0.0.1:5184/"], ServerTrayCommand.ParseUrls("not a url").Select(u => u.ToString()));
    }

    [Fact]
    public void The_menu_shows_whether_the_server_answers_its_health_check_and_every_url()
    {
        var strings = new ServerTrayStrings(CultureInfo.GetCultureInfo("en"));
        var urls = ServerTrayCommand.ParseUrls("http://127.0.0.1:5184/;http://192.168.1.5:5184/");

        var up = new ServerTrayMenu(urls, strings, reachable: _ => true, update: _ => null).Items();
        Assert.Contains(up, i => i.Text == "Running");
        Assert.Contains(up, i => i.Text == "Server: 127.0.0.1:5184");
        Assert.Contains(up, i => i.Text == "Server: 192.168.1.5:5184");
        Assert.Contains(up, i => i.Action == ServerTrayAction.Dashboard);
        Assert.Contains(up, i => i.Action == ServerTrayAction.Logs);
        Assert.Contains(up, i => i.Action == ServerTrayAction.Hide);

        var down = new ServerTrayMenu(urls, strings, reachable: _ => false, update: _ => null).Items();
        Assert.Contains(down, i => i.Text == "Not reachable right now");
    }

    [Fact]
    public void The_menu_shows_a_newer_release_only_when_one_is_available()
    {
        var strings = new ServerTrayStrings(CultureInfo.GetCultureInfo("en"));
        var urls = ServerTrayCommand.ParseUrls(null);

        var none = new ServerTrayMenu(urls, strings, reachable: _ => true, update: _ => null).Items();
        Assert.DoesNotContain(none, i => i.Action == ServerTrayAction.Update);

        var unavailable = new ServerTrayMenu(urls, strings, reachable: _ => true, update: _ => new ServerTrayUpdate(false, "1.2.3")).Items();
        Assert.DoesNotContain(unavailable, i => i.Action == ServerTrayAction.Update);

        var available = new ServerTrayMenu(urls, strings, reachable: _ => true, update: _ => new ServerTrayUpdate(true, "1.2.3")).Items();
        Assert.Contains(available, i => i.Action == ServerTrayAction.Update && i.Text == "Update available: v1.2.3");
    }

    [Fact]
    public void Hide_sets_the_menu_hidden()
    {
        var menu = new ServerTrayMenu(ServerTrayCommand.ParseUrls(null), new ServerTrayStrings(CultureInfo.GetCultureInfo("en")), reachable: _ => true, update: _ => null);
        Assert.False(menu.Hidden);
        menu.Invoke(ServerTrayAction.Hide);
        Assert.True(menu.Hidden);
    }

    [Fact]
    public async Task The_tray_command_says_why_there_is_no_icon_and_exits_negative_when_turned_off()
    {
        Environment.SetEnvironmentVariable(ServerTrayCommand.DisableVariable, "0");
        try
        {
            using var output = new StringWriter();
            using var error = new StringWriter();
            var exit = await CliApplication.RunAsync(["tray"], output, error, new StringReader(""), inputRedirected: true);
            Assert.Equal(CliExitCodes.Negative, exit);
            Assert.Contains(ServerTrayCommand.DisableVariable, output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ServerTrayCommand.DisableVariable, null);
        }
    }

    [Fact]
    public void Tray_is_excluded_from_the_cli_feature_usage_allow_list_like_service_and_version()
    {
        // It opens no database (ServerTrayCommand.RunAsync never touches CliContext.Services), so it never reports usage; keeping it off the
        // allow-list avoids a feature-usage-keys.json (and receiver) change for a command that would never actually produce the key.
        Assert.DoesNotContain(CliApplication.UsageKeys(), k => k.StartsWith("tray.", StringComparison.Ordinal));
    }
}
