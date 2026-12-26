// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text.RegularExpressions;
using ContextIndex.Cli.Tray;
using ContextIndex.Infrastructure.Hosting;

namespace ContextIndex.IntegrationTests.Hosting;

/// <summary><c>contextindex tray</c> without a desktop: the texts, the sign-in task, the menu, the output lines and the stop signal.</summary>
public sealed class HostTrayTests
{
    private sealed class FakeHost(HostSnapshot snapshot) : IHostControl
    {
        public HostSnapshot Snapshot { get; set; } = snapshot;
        public List<string> Calls { get; } = [];
        public void Start() => Calls.Add("start");
        public void Stop() => Calls.Add("stop");
        public void OpenDashboard() => Calls.Add("dashboard");
        public void ShowSetupToken() => Calls.Add("token");
    }

    private static readonly HostTrayStrings English = new(CultureInfo.GetCultureInfo("en"));

    [Fact]
    public void Every_text_exists_in_every_language_with_its_placeholders()
    {
        var all = HostTrayStrings.All();
        Assert.Equal(["ar", "de", "el", "en", "es", "fr", "it", "pt", "tr"], all.Keys.Order(StringComparer.Ordinal));
        static string Placeholders(string text) => string.Join(',', Regex.Matches(text, @"\{\d\}").Select(m => m.Value));
        foreach (var (language, texts) in all)
        {
            Assert.Equal(all["en"].Keys.Order(StringComparer.Ordinal), texts.Keys.Order(StringComparer.Ordinal));
            foreach (var (key, text) in texts)
                Assert.True(text.Length > 0 && Placeholders(text) == Placeholders(all["en"][key]), $"{language}: {key}");
        }
        foreach (var state in Enum.GetValues<HostState>()) Assert.Contains("status" + state, all["en"].Keys);
        Assert.True(new HostTrayStrings(CultureInfo.GetCultureInfo("ar-EG")).RightToLeft);
    }

    [Theory]
    [InlineData(HostState.Running, "Stop the server|Open the dashboard|Hide this icon", "stop|dashboard")]
    [InlineData(HostState.Starting, "Stop the server|Hide this icon", "stop")]
    [InlineData(HostState.Stopping, "Hide this icon", "")]
    [InlineData(HostState.Stopped, "Start the server|Hide this icon", "start")]
    [InlineData(HostState.Failed, "Start the server|Hide this icon", "start")]
    [InlineData(HostState.External, "Open the dashboard|Hide this icon", "dashboard")]
    public void The_menu_offers_what_the_state_allows(HostState state, string actions, string calls)
    {
        var host = new FakeHost(new HostSnapshot(state, null, "http://127.0.0.1:5184", null));
        var menu = new HostTrayMenu(host, English);
        var lines = menu.Lines();
        Assert.Equal(actions.Split('|'), lines.Where(l => l.Enabled).Select(l => l.Text));
        Assert.Contains(lines, l => !l.Enabled && l.Text == "Address: 127.0.0.1:5184");
        for (var i = 0; i < lines.Count; i++) menu.Choose(i);
        Assert.Equal(calls, string.Join('|', host.Calls));
        Assert.True(menu.Hidden);
    }

    [Fact]
    public void The_menu_shows_the_health_and_offers_the_setup_token_it_has()
    {
        var host = new FakeHost(new HostSnapshot(HostState.Running, "degraded", "http://127.0.0.1:5184", "AAAAA-BBBBB-CCCCC-DDDDD"));
        var menu = new HostTrayMenu(host, English);
        var lines = menu.Lines().Select(l => l.Text).ToList();
        Assert.Equal("ContextIndex: Server: running", menu.Title);
        Assert.Contains("Health: degraded", lines);
        Assert.DoesNotContain(lines, l => l.Contains("AAAAA", StringComparison.Ordinal));
        menu.Choose(lines.IndexOf("Show the setup token"));
        Assert.Equal(["token"], host.Calls);
        Assert.False(menu.Hidden);
    }

    [Fact]
    public void The_sign_in_task_runs_tray_with_its_options_for_one_user_only()
    {
        const string sid = "S-1-5-21-1-2-3-1001";
        var arguments = HostTray.RunArguments(@"D:\my data\", null, "http://127.0.0.1:5199/");
        var xml = HostTray.RenderTask(@"C:\Program Files\ContextIndex\cli\contextindex.exe", @"C:\Windows\System32\conhost.exe", sid, arguments);
        Assert.Equal("ContextIndex Host (" + sid + ")", HostTray.TaskNameFor(sid));
        Assert.Contains("--headless \"C:\\Program Files\\ContextIndex\\cli\\contextindex.exe\" tray --data \"D:\\my data\\\\\" --url http://127.0.0.1:5199", xml,
            StringComparison.Ordinal);
        Assert.Contains("<UserId>" + sid + "</UserId>", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("GroupId", xml, StringComparison.Ordinal);
        Assert.Contains("contextindex tray", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("client agent", xml, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => HostTray.RenderTask(@"C:\a\contextindex.exe", @"C:\Windows\System32\conhost.exe", sid, ["tray", "a\"b"]));
    }

    [Theory]
    [InlineData("http://127.0.0.1:5184", "http://127.0.0.1:5184")]
    [InlineData("http://0.0.0.0:80/", "http://127.0.0.1:80")]
    [InlineData("HTTPS://[::]:8443", "https://127.0.0.1:8443")]
    [InlineData("http://+:5184", "http://127.0.0.1:5184")]
    [InlineData("file:///c:/x", null)]
    [InlineData("http://host:99999", null)]
    [InlineData("http://127.0.0.1:5184/path", null)]
    [InlineData("http://a b:1", null)]
    public void Only_a_plain_web_address_is_used(string listen, string? local) => Assert.Equal(local, HostTray.LocalUrl(listen));

    [Fact]
    public void The_token_is_read_from_the_output_and_kept_out_of_the_log_file()
    {
        const string banner = "| Setup token:  ABCDE-FGHIJ-23456-7KLMN                                |";
        Assert.Equal("ABCDE-FGHIJ-23456-7KLMN", HostTray.SetupToken(banner));
        Assert.Equal("ABCDE-FGHIJ-23456-7KLMN", HostTray.SetupToken("      ContextIndex has no users yet. First-run setup token: ABCDE-FGHIJ-23456-7KLMN (valid)"));
        Assert.Null(HostTray.SetupToken("an id ABCDE-FGHIJ-23456-7KLMN"));
        Assert.DoesNotContain("ABCDE", HostTray.Redact(banner), StringComparison.Ordinal);
        Assert.Equal("http://127.0.0.1:5199", HostTray.ListeningAddress("      Now listening on: http://0.0.0.0:5199"));
        Assert.Null(HostTray.ListeningAddress("Application started."));
    }

    [Fact]
    public async Task The_installer_window_waits_a_bounded_time_for_the_token()
    {
        var reads = 0;
        Task NoDelay(TimeSpan _) => Task.CompletedTask;
        Assert.Equal("T", await SetupInfo.PollAsync(() => ++reads == 3 ? "T" : null, TimeSpan.FromSeconds(5), NoDelay));
        Assert.Equal(3, reads);
        reads = 0;
        Assert.Null(await SetupInfo.PollAsync(() => { reads++; return null; }, TimeSpan.FromSeconds(2), NoDelay));
        Assert.Equal(5, reads);

        var found = SetupInfo.Window(English, "AAAAA-BBBBB-CCCCC-DDDDD", HostTray.DefaultUrl, () => { });
        Assert.Equal(["AAAAA-BBBBB-CCCCC-DDDDD", "http://127.0.0.1:5184/account/setup"], found.Rows.Select(r => r.Value));
        Assert.All(found.Rows, r => Assert.NotNull(r.CopyButton));
        var missing = SetupInfo.Window(English, null, HostTray.DefaultUrl, () => { });
        Assert.Contains(missing.Rows, r => r.Value == SetupInfo.Where);
    }

    [Fact]
    public async Task The_stop_signal_accepts_only_its_own_names_and_stops_once_set()
    {
        var name = HostStopSignal.NewName();
        Assert.Equal(name, HostStopSignal.Parse(name));
        foreach (var other in new[] { null, "", "x", @"Global\ContextIndex-host-stop-" + new string('a', 32), name[..^1] + "Z" }) Assert.Null(HostStopSignal.Parse(other));
        if (!OperatingSystem.IsWindows()) return;
        var stopped = new TaskCompletionSource();
        using var registration = HostStopSignal.Register(name, () => stopped.TrySetResult());
        Assert.False(stopped.Task.IsCompleted);
        using (var handle = EventWaitHandle.OpenExisting(name)) handle.Set();
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }
}
