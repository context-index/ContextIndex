// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using ContextIndex.Agent;
using ContextIndex.Agent.Autostart;
using ContextIndex.Agent.Cli;
using ContextIndex.Agent.Security;

namespace ContextIndex.UnitTests.Agent;

/// <summary>
/// Phase 2 of the client agent: the background start per OS user (ticket P2-01: the generators of <see cref="AgentServiceDefinition"/>, the
/// operations of <see cref="AgentAutostart"/> with a fake process runner, the autostart command, <c>run --background</c>) and what the
/// Windows installer needs (ticket P2-02: registry settings layers, <c>enroll --installer</c> with a pending enrollment,
/// <c>configure --import-next-to</c> with a locked settings file).
/// </summary>
public sealed class AgentAutostartTests : IDisposable
{
    private const string Sid = "S-1-5-21-1004336348-1177238915-682003330-1001";
    private const string WindowsExe = @"C:\Users\jane\AppData\Local\Programs\ContextIndex Agent\contextindex-agent.exe";
    private const string Conhost = @"C:\Windows\System32\conhost.exe";
    private static readonly XNamespace TaskNs = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private readonly string home = Path.Combine(Path.GetTempPath(), "ci-agent-autostart-" + Guid.NewGuid().ToString("N")[..12]);

    public void Dispose()
    {
        AutostartCommand.Factory = null;
        AgentBackground.IdlePoll = TimeSpan.FromSeconds(30);
        AgentBackground.ErrorRetry = TimeSpan.FromMinutes(15);
        try { Directory.Delete(home, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // ---- generators -------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_all_users_task_runs_the_agent_hidden_for_the_group_users_at_every_sign_in()
    {
        var xml = AgentServiceDefinition.RenderTask(AgentServiceDefinition.TaskTemplate(), WindowsExe, Conhost, null);

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-16\"?>", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("<!--", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("Copyright", xml, StringComparison.Ordinal);
        var task = XDocument.Parse(xml).Root!;
        var principal = task.Element(TaskNs + "Principals")!.Element(TaskNs + "Principal")!;
        Assert.Equal(AgentServiceDefinition.UsersGroupSid, principal.Element(TaskNs + "GroupId")?.Value);
        Assert.Null(principal.Element(TaskNs + "UserId"));
        Assert.Equal("LeastPrivilege", principal.Element(TaskNs + "RunLevel")?.Value);
        var trigger = task.Element(TaskNs + "Triggers")!.Element(TaskNs + "LogonTrigger")!;
        Assert.Null(trigger.Element(TaskNs + "UserId"));
        var exec = task.Element(TaskNs + "Actions")!.Element(TaskNs + "Exec")!;
        Assert.Equal(Conhost, exec.Element(TaskNs + "Command")!.Value);
        Assert.Equal($"--headless \"{WindowsExe}\" run --background", exec.Element(TaskNs + "Arguments")!.Value);
        var settings = task.Element(TaskNs + "Settings")!;
        Assert.Equal("PT0S", settings.Element(TaskNs + "ExecutionTimeLimit")!.Value);
        Assert.Equal("false", settings.Element(TaskNs + "DisallowStartIfOnBatteries")!.Value);
        Assert.Equal("IgnoreNew", settings.Element(TaskNs + "MultipleInstancesPolicy")!.Value);
        Assert.NotNull(settings.Element(TaskNs + "RestartOnFailure"));
    }

    [Fact]
    public void A_users_own_task_names_the_user_as_principal_and_in_the_logon_trigger()
    {
        var xml = AgentServiceDefinition.RenderTask(AgentServiceDefinition.TaskTemplate(), WindowsExe, Conhost, Sid);

        var task = XDocument.Parse(xml).Root!;
        var principal = task.Element(TaskNs + "Principals")!.Element(TaskNs + "Principal")!;
        Assert.Null(principal.Element(TaskNs + "GroupId"));
        // The schema's order: UserId, LogonType, …, RunLevel.
        Assert.Equal(["UserId", "LogonType", "RunLevel"], principal.Elements().Select(e => e.Name.LocalName));
        Assert.Equal(Sid, principal.Element(TaskNs + "UserId")!.Value);
        Assert.Equal("InteractiveToken", principal.Element(TaskNs + "LogonType")!.Value);
        var trigger = task.Element(TaskNs + "Triggers")!.Element(TaskNs + "LogonTrigger")!;
        Assert.Equal(["Enabled", "UserId", "Delay"], trigger.Elements().Select(e => e.Name.LocalName));
        Assert.Equal($"{AgentServiceDefinition.TaskName} ({Sid})", AgentServiceDefinition.TaskNameFor(Sid));
        Assert.Equal(AgentServiceDefinition.TaskName, AgentServiceDefinition.TaskNameFor(null));
    }

    [Fact]
    public void Task_files_are_UTF16_and_the_registered_executable_is_read_back()
    {
        var xml = AgentServiceDefinition.RenderTask(AgentServiceDefinition.TaskTemplate(), WindowsExe, Conhost, Sid);
        var bytes = AgentServiceDefinition.TaskFileBytes(xml);
        Assert.Equal([0xFF, 0xFE], bytes[..2]);
        Assert.Equal(xml, Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2));

        var action = Assert.NotNull(AgentServiceDefinition.TaskAction(xml));
        Assert.Equal(Conhost, action.Command);
        Assert.Equal(WindowsExe, AgentServiceDefinition.TaskExecutable(action.Arguments));
        Assert.Null(AgentServiceDefinition.TaskAction("not xml"));
    }

    [Theory]
    [InlineData("relative\\contextindex-agent.exe", null)]
    [InlineData("C:\\agent\\contextindex-agent.exe", "S-1-5-21-1;DROP")]
    [InlineData("C:\\a\"b\\contextindex-agent.exe", null)]
    public void Task_rendering_refuses_relative_paths_quotes_and_bad_security_identifiers(string executable, string? sid)
    {
        Assert.Throws<ArgumentException>(() => AgentServiceDefinition.RenderTask(AgentServiceDefinition.TaskTemplate(), executable, Conhost, sid));
    }

    [Fact]
    public void The_LaunchAgent_starts_the_installed_executable_in_the_users_session()
    {
        const string executable = "/Users/jane/Apps & Tools/contextindex-agent";
        var plist = AgentServiceDefinition.RenderLaunchAgent(AgentServiceDefinition.LaunchAgentTemplate(), executable);

        Assert.Contains("<string>/Users/jane/Apps &amp; Tools/contextindex-agent</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<string>run</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<string>--background</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<string>local.contextindex.agent</string>", plist, StringComparison.Ordinal);
        Assert.Contains("<!DOCTYPE plist PUBLIC", plist, StringComparison.Ordinal);
        Assert.DoesNotContain("[]", plist, StringComparison.Ordinal);
        Assert.Equal(executable, AgentServiceDefinition.LaunchAgentExecutable(plist));
        Assert.Equal("/Users/jane/Library/LaunchAgents/local.contextindex.agent.plist", AgentServiceDefinition.LaunchAgentPath("/Users/jane/", allUsers: false));
        Assert.Equal("/Library/LaunchAgents/local.contextindex.agent.plist", AgentServiceDefinition.LaunchAgentPath("/Users/jane", allUsers: true));
        Assert.Throws<ArgumentException>(() => AgentServiceDefinition.RenderLaunchAgent(AgentServiceDefinition.LaunchAgentTemplate(), "contextindex-agent"));
    }

    [Fact]
    public void The_systemd_user_unit_starts_the_installed_executable_and_refuses_paths_systemd_would_interpret()
    {
        var unit = AgentServiceDefinition.RenderSystemdUnit(AgentServiceDefinition.SystemdUnitTemplate(), "/home/jane/.local/bin/contextindex-agent");

        Assert.Contains("\nExecStart=/home/jane/.local/bin/contextindex-agent run --background\n", unit, StringComparison.Ordinal);
        Assert.Contains("\nWantedBy=default.target\n", unit, StringComparison.Ordinal);
        Assert.Contains("\nRestart=on-failure\n", unit, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", unit, StringComparison.Ordinal);
        Assert.Equal("/home/jane/.local/bin/contextindex-agent", AgentServiceDefinition.SystemdUnitExecutable(unit));
        Assert.Equal("/home/jane/.config/systemd/user/contextindex-agent.service", AgentServiceDefinition.SystemdUnitPath("/home/jane/.config", allUsers: false));
        Assert.Equal("/etc/systemd/user/contextindex-agent.service", AgentServiceDefinition.SystemdUnitPath("/home/jane/.config", allUsers: true));
        foreach (var bad in new[] { "/opt/my apps/contextindex-agent", "/opt/$HOME/contextindex-agent", "/opt/100%/contextindex-agent", "bin/contextindex-agent" })
            Assert.Throws<ArgumentException>(() => AgentServiceDefinition.RenderSystemdUnit(AgentServiceDefinition.SystemdUnitTemplate(), bad));
    }

    [Fact]
    public void The_commands_register_start_stop_and_remove_the_definition_per_OS()
    {
        Assert.Equal(["schtasks /Create /TN \"ContextIndex Agent\" /XML C:\\t.xml /F", "schtasks /Run /TN \"ContextIndex Agent\""],
            AgentServiceDefinition.WindowsInstallCommands("ContextIndex Agent", @"C:\t.xml", start: true).Select(c => c.ToString()));
        Assert.Single(AgentServiceDefinition.WindowsInstallCommands("ContextIndex Agent", @"C:\t.xml", start: false));
        var remove = AgentServiceDefinition.WindowsRemoveCommands("ContextIndex Agent");
        Assert.True(remove[0].MayFail);
        Assert.Equal(["schtasks", "/Delete", "/TN", "ContextIndex Agent", "/F"], remove[1].Arguments);

        Assert.Equal(["launchctl bootout gui/501/local.contextindex.agent", "launchctl bootstrap gui/501 /p.plist"],
            AgentServiceDefinition.LaunchdInstallCommands("501", "/p.plist", start: true).Select(c => c.ToString()));
        Assert.Empty(AgentServiceDefinition.LaunchdInstallCommands("501", "/p.plist", start: false));

        Assert.Equal(["systemctl --user daemon-reload", "systemctl --user enable --now contextindex-agent.service"],
            AgentServiceDefinition.SystemdInstallCommands(allUsers: false, start: true).Select(c => c.ToString()));
        Assert.Equal(["systemctl --global enable contextindex-agent.service"],
            AgentServiceDefinition.SystemdInstallCommands(allUsers: true, start: true).Select(c => c.ToString()));
        Assert.Equal(["systemctl --user disable --now contextindex-agent.service"],
            AgentServiceDefinition.SystemdRemoveCommands(allUsers: false).Select(c => c.ToString()));
    }

    [Fact]
    public void The_contrib_templates_are_the_embedded_ones()
    {
        var root = PluginLoaderTestsRoot();
        Assert.Equal(File.ReadAllText(Path.Combine(root, "contrib", "windows-agent", "contextindex-agent.task.xml")).ReplaceLineEndings("\n"), AgentServiceDefinition.TaskTemplate());
        Assert.Equal(File.ReadAllText(Path.Combine(root, "contrib", "launchd-agent", "local.contextindex.agent.plist")).ReplaceLineEndings("\n"), AgentServiceDefinition.LaunchAgentTemplate());
        Assert.Equal(File.ReadAllText(Path.Combine(root, "contrib", "systemd-agent", "contextindex-agent.service")).ReplaceLineEndings("\n"), AgentServiceDefinition.SystemdUnitTemplate());
        Assert.Equal(File.ReadAllText(Path.Combine(root, "packaging", "agent-linux", "contextindex-agent-tray.desktop")).ReplaceLineEndings("\n"), AgentServiceDefinition.TrayEntryTemplate());
    }

    // ---- operations with a fake process runner -----------------------------------------------------------------------------------------

    private sealed class FakeRunner : IAutostartProcessRunner
    {
        public List<string> Calls { get; } = [];
        public Func<IReadOnlyList<string>, AutostartProcessResult?>? Answer { get; set; }
        public string? RegisteredXml { get; private set; }

        public AutostartProcessResult Run(IReadOnlyList<string> arguments)
        {
            Calls.Add(string.Join(' ', arguments));
            if (arguments is ["schtasks", "/Create", _, _, "/XML", var file, ..])
                RegisteredXml = Encoding.Unicode.GetString(File.ReadAllBytes(file)[2..]);
            if (arguments is ["schtasks", "/Delete", ..]) RegisteredXml = null;
            if (Answer?.Invoke(arguments) is { } answer) return answer;
            if (arguments is ["schtasks", "/Query", ..])
                return RegisteredXml is null ? new AutostartProcessResult(1, "ERROR: The system cannot find the file specified.") : new AutostartProcessResult(0, RegisteredXml);
            return new AutostartProcessResult(0, arguments is [_, _, "is-enabled", ..] ? "enabled" : "");
        }
    }

    private AutostartHost Host(AutostartPlatform platform, bool elevated = false) => platform switch
    {
        AutostartPlatform.Windows => new AutostartHost(platform, WindowsExe, home, Path.Combine(home, ".config"), Sid, null, elevated, home, Conhost),
        _ => new AutostartHost(platform, "/opt/contextindex-agent/contextindex-agent", home.Replace('\\', '/'), home.Replace('\\', '/') + "/.config", null, "501",
            elevated, home, ""),
    };

    [Fact]
    public void Windows_install_registers_the_users_task_from_a_temporary_file_status_reads_it_and_uninstall_ends_and_deletes_it()
    {
        Directory.CreateDirectory(home);
        var runner = new FakeRunner();
        var autostart = new AgentAutostart(Host(AutostartPlatform.Windows), runner);

        var status = autostart.Install(allUsers: false, start: true);

        Assert.True(status.Installed);
        Assert.True(status.Enabled);
        Assert.Equal(WindowsExe, status.Executable);
        Assert.Equal($"ContextIndex Agent ({Sid})", status.Name);
        Assert.Contains(runner.Calls, c => c.StartsWith($"schtasks /Create /TN ContextIndex Agent ({Sid}) /XML ", StringComparison.Ordinal));
        Assert.Contains($"schtasks /Run /TN ContextIndex Agent ({Sid})", runner.Calls);
        Assert.Contains("<UserId>" + Sid + "</UserId>", runner.RegisteredXml, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(home, "*.xml")); // the temporary task file is removed

        Assert.True(autostart.Uninstall(allUsers: false));
        Assert.Contains($"schtasks /End /TN ContextIndex Agent ({Sid})", runner.Calls);
        Assert.False(autostart.Status(allUsers: false).Installed);
        Assert.False(autostart.Uninstall(allUsers: false));
    }

    [Fact]
    public void The_all_users_definitions_need_elevation_and_the_all_users_task_is_not_started_for_the_administrator()
    {
        Directory.CreateDirectory(home);
        var runner = new FakeRunner();
        var error = Assert.Throws<AgentException>(() => new AgentAutostart(Host(AutostartPlatform.Windows), runner).Install(allUsers: true, start: true));
        Assert.Contains("elevated", error.Message, StringComparison.Ordinal);
        Assert.Empty(runner.Calls);

        var status = new AgentAutostart(Host(AutostartPlatform.Windows, elevated: true), runner).Install(allUsers: true, start: true);
        Assert.Equal("ContextIndex Agent", status.Name);
        Assert.Contains("<GroupId>S-1-5-32-545</GroupId>", runner.RegisteredXml, StringComparison.Ordinal);
        Assert.DoesNotContain(runner.Calls, c => c.StartsWith("schtasks /Run", StringComparison.Ordinal));
    }

    [Fact]
    public void A_failing_registration_reports_the_programs_output()
    {
        Directory.CreateDirectory(home);
        var runner = new FakeRunner { Answer = a => a[1] == "/Create" ? new AutostartProcessResult(1, "ERROR: Access is denied.") : null };
        var error = Assert.Throws<AgentException>(() => new AgentAutostart(Host(AutostartPlatform.Windows), runner).Install(allUsers: false, start: false));
        Assert.Contains("Access is denied", error.Message, StringComparison.Ordinal);
        Assert.Contains("exit code 1", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Linux_install_writes_the_user_unit_enables_it_and_uninstall_disables_and_removes_it()
    {
        var runner = new FakeRunner();
        var autostart = new AgentAutostart(Host(AutostartPlatform.Linux), runner);

        var status = autostart.Install(allUsers: false, start: true);

        var unit = Path.Combine(home, ".config", "systemd", "user", "contextindex-agent.service");
        Assert.True(File.Exists(unit));
        Assert.Contains("ExecStart=/opt/contextindex-agent/contextindex-agent run --background", File.ReadAllText(unit), StringComparison.Ordinal);
        // The desktop starts the tray icon: the unit starts before DISPLAY is set.
        var trayEntry = Path.Combine(home, ".config", "autostart", "contextindex-agent-tray.desktop");
        Assert.Contains("\nExec=\"/opt/contextindex-agent/contextindex-agent\" tray\n", File.ReadAllText(trayEntry), StringComparison.Ordinal);
        Assert.True(status.Installed);
        Assert.True(status.Enabled);
        Assert.Equal(["systemctl --user daemon-reload", "systemctl --user enable --now contextindex-agent.service", "systemctl --user is-enabled contextindex-agent.service"],
            runner.Calls);

        Assert.True(autostart.Uninstall(allUsers: false));
        Assert.False(File.Exists(unit));
        Assert.False(File.Exists(trayEntry));
        Assert.Contains("systemctl --user disable --now contextindex-agent.service", runner.Calls);
        Assert.Equal("systemctl --user daemon-reload", runner.Calls[^1]);
    }

    [Fact]
    public void macOS_install_writes_the_LaunchAgent_and_bootstraps_it_into_the_users_GUI_domain()
    {
        var runner = new FakeRunner();
        var autostart = new AgentAutostart(Host(AutostartPlatform.MacOS), runner);

        var status = autostart.Install(allUsers: false, start: true);

        var plist = Path.Combine(home, "Library", "LaunchAgents", "local.contextindex.agent.plist");
        Assert.True(File.Exists(plist));
        Assert.Equal("/opt/contextindex-agent/contextindex-agent", status.Executable);
        Assert.Contains($"launchctl bootstrap gui/501 {home.Replace('\\', '/')}/Library/LaunchAgents/local.contextindex.agent.plist", runner.Calls);
        Assert.True(status.Enabled); // launchctl print answered 0: loaded

        Assert.True(autostart.Uninstall(allUsers: false));
        Assert.False(File.Exists(plist));
        Assert.Contains("launchctl bootout gui/501/local.contextindex.agent", runner.Calls);
    }

    // ---- the command ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_autostart_command_installs_shows_and_removes_the_background_start()
    {
        using var host = new AgentTestHost();
        var runner = new FakeRunner();
        Directory.CreateDirectory(home);
        AutostartCommand.Factory = _ => new AgentAutostart(Host(AutostartPlatform.Windows), runner);

        var missing = await host.RunAsync("autostart", "status");
        Assert.Equal(1, missing.Exit);
        Assert.Contains("No background start", missing.Output, StringComparison.Ordinal);

        var install = await host.RunAsync("autostart", "install", "--start", "--json");
        Assert.True(install.Exit == 0, install.Error);
        var json = JsonNode.Parse(install.Output)!;
        Assert.Equal("installed", (string?)json["result"]);
        Assert.Equal("user", (string?)json["scope"]);
        Assert.Equal("scheduled-task", (string?)json["mechanism"]);
        Assert.True((bool)json["installed"]!);
        Assert.Equal(WindowsExe, (string?)json["executable"]);
        Assert.False((bool)json["running"]!);

        var status = await host.RunAsync("autostart", "status");
        Assert.Equal(0, status.Exit);
        Assert.Contains("scheduled task", status.Output, StringComparison.Ordinal);
        Assert.Contains("not running", status.Output, StringComparison.Ordinal);

        var remove = await host.RunAsync("autostart", "uninstall");
        Assert.Equal(0, remove.Exit);
        Assert.Contains("Removed the background start", remove.Output, StringComparison.Ordinal);
        Assert.Contains("No background start", (await host.RunAsync("autostart", "uninstall")).Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_enrollment_starts_the_users_installed_task_when_no_agent_runs()
    {
        using var host = new AgentTestHost();
        var runner = new FakeRunner();
        Directory.CreateDirectory(home);
        AutostartCommand.Factory = _ => new AgentAutostart(Host(AutostartPlatform.Windows), runner);
        Assert.Equal(0, (await host.RunAsync("autostart", "install")).Exit);
        Assert.DoesNotContain(runner.Calls, c => c.StartsWith("schtasks /Run", StringComparison.Ordinal));

        // A logout stopped the agent (the task does not start it again): the next enrollment does.
        await host.EnrollAndAddAsync();
        Assert.Contains($"schtasks /Run /TN ContextIndex Agent ({Sid})", runner.Calls);

        // An agent that runs (waiting for the enrollment) is left alone; it finds the token by itself.
        runner.Calls.Clear();
        using (AgentBackground.TryLock(host.Paths))
        {
            Assert.True(AgentBackground.IsRunning(host.Paths));
            Assert.False(AgentBackground.Stop(host.Paths, TimeSpan.FromSeconds(1))); // never this process itself
            Assert.Equal(0, (await host.RunAsync("enroll", "https://agent.test", "--code", FakeAgentServer.ValidCode, "--force")).Exit);
        }
        Assert.DoesNotContain(runner.Calls, c => c.StartsWith("schtasks /Run", StringComparison.Ordinal));

        // systemd and launchd start a stopped agent again by themselves.
        AutostartCommand.Factory = _ => new AgentAutostart(Host(AutostartPlatform.Linux), runner);
        Assert.False(new AgentAutostart(Host(AutostartPlatform.Linux), runner).StartStopped());
    }

    [Fact]
    public async Task The_autostart_command_checks_its_action_and_options()
    {
        using var host = new AgentTestHost();
        Assert.Equal(2, (await host.RunAsync("autostart")).Exit);
        var unknown = await host.RunAsync("autostart", "enable");
        Assert.Equal(2, unknown.Exit);
        Assert.Contains("install, uninstall or status", unknown.Error, StringComparison.Ordinal);
        var start = await host.RunAsync("autostart", "status", "--start");
        Assert.Equal(2, start.Exit);
        // The background start uses the standard locations: refused while CONTEXTINDEX_AGENT_HOME moves them.
        var portable = await host.RunAsync("autostart", "install");
        Assert.Equal(2, portable.Exit);
        Assert.Contains(AgentPaths.HomeVariable, portable.Error, StringComparison.Ordinal);
    }

    // ---- run --background -----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_background_run_waits_for_an_enrollment_then_syncs_and_reports_the_background_start_once()
    {
        using var host = new AgentTestHost();
        AgentBackgroundIdle(TimeSpan.FromMilliseconds(50));
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var output = new StringWriter();
        var run = Task.Run(() => AgentApplication.RunAsync(["run", "--background"], output, TextWriter.Null, new StringReader(""), true, host.Environment, stop.Token));
        try
        {
            // Not enrolled: it waits (holding the run lock), it does not end.
            await WaitUntilAsync(run, () => File.Exists(host.Paths.RunLockFile) && IsLocked(host.Paths.RunLockFile), stop.Token);
            Assert.False(run.IsCompleted);
            var second = await host.RunAsync("run", "--background");
            Assert.Equal(0, second.Exit); // a second start ends at once

            host.Write("README.md", "background sync");
            await host.EnrollAndAddAsync();
            await WaitUntilAsync(run, () => host.Server.Sources.Count == 1 && host.Source.Manifest.ContainsKey("README.md"), stop.Token, () => Log(host));
            Assert.True(host.Server.Hellos.Any(h => h.AutostartInstalled), "the background start was not reported");
            Assert.Single(host.Server.Hellos, h => h.AutostartInstalled);
        }
        finally
        {
            await stop.CancelAsync();
        }
        Assert.Equal(0, await run);
        Assert.Empty(output.ToString()); // the background start writes to its log only
    }

    [Fact]
    public async Task The_background_run_keeps_running_when_the_device_is_refused()
    {
        using var host = new AgentTestHost();
        AgentBackgroundIdle(TimeSpan.FromMilliseconds(50));
        await host.EnrollAndAddAsync();
        host.Server.Revoked = true;
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var run = Task.Run(() => AgentApplication.RunAsync(["run", "--background"], TextWriter.Null, TextWriter.Null, new StringReader(""), true, host.Environment, stop.Token));
        try
        {
            await WaitUntilAsync(run, () => host.Server.Requests.Count(r => r.EndsWith("/hello", StringComparison.Ordinal)) >= 2, stop.Token);
            await Task.Delay(300, stop.Token);
            Assert.False(run.IsCompleted, "the background run ended after the refusal");
            // The refused token is not retried every poll.
            var hellos = host.Server.Requests.Count(r => r.EndsWith("/hello", StringComparison.Ordinal));
            await Task.Delay(300, stop.Token);
            Assert.Equal(hellos, host.Server.Requests.Count(r => r.EndsWith("/hello", StringComparison.Ordinal)));
        }
        finally
        {
            await stop.CancelAsync();
        }
        Assert.Equal(0, await run);
    }

    // ---- installer: enroll --installer, configure --import-next-to, registry layers ------------------------------------------------

    [Fact]
    public async Task An_installer_enrollment_while_the_server_is_unreachable_is_completed_by_the_background_run()
    {
        using var host = new AgentTestHost();
        AgentBackgroundIdle(TimeSpan.FromMilliseconds(50));
        host.Server.Offline = true;

        var enroll = await host.RunAsync("enroll", "https://agent.test", "--code", FakeAgentServer.ValidCode, "--installer", "--json");

        Assert.True(enroll.Exit == 0, enroll.Error);
        Assert.True((bool)JsonNode.Parse(enroll.Output)!["pending"]!);
        Assert.True(File.Exists(host.Paths.PendingEnrollmentFile));
        // Protected like the device token: DPAPI on Windows, a file only the owner can read elsewhere.
        if (OperatingSystem.IsWindows())
            Assert.DoesNotContain(FakeAgentServer.ValidCode, File.ReadAllText(host.Paths.PendingEnrollmentFile), StringComparison.Ordinal);
        else
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(host.Paths.PendingEnrollmentFile));
        Assert.Equal(FakeAgentServer.ValidCode, PendingEnrollmentStore.ForCurrentUser(host.Paths).Read()?.Code);

        host.Server.Offline = false;
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var run = Task.Run(() => AgentApplication.RunAsync(["run", "--background"], TextWriter.Null, TextWriter.Null, new StringReader(""), true, host.Environment, stop.Token));
        try
        {
            await WaitUntilAsync(run, () => host.Server.Token is not null && host.Server.Hellos.Count > 0, stop.Token);
            Assert.False(File.Exists(host.Paths.PendingEnrollmentFile));
        }
        finally
        {
            await stop.CancelAsync();
        }
        Assert.Equal(0, await run);
        var status = await host.RunAsync("status", "--json");
        Assert.True((bool)JsonNode.Parse(status.Output)!["enrolled"]!);
    }

    [Fact]
    public async Task An_installer_enrollment_keeps_an_existing_enrollment_and_needs_a_code()
    {
        using var host = new AgentTestHost();
        Assert.Equal(2, (await host.RunAsync("enroll", "https://agent.test", "--installer")).Exit);
        await host.EnrollAndAddAsync();
        var token = host.Server.Token;

        var again = await host.RunAsync("enroll", "https://agent.test", "--code", "ZZZZ-ZZZZ-ZZZZ", "--installer");

        Assert.Equal(0, again.Exit);
        Assert.Contains("already enrolled", again.Output, StringComparison.Ordinal);
        Assert.Equal(token, host.Server.Token);
        Assert.Single(host.Server.Sources);
    }

    [Fact]
    public async Task A_settings_file_next_to_the_installer_is_imported_and_a_locked_one_locks_the_machine_configuration()
    {
        using var host = new AgentTestHost();
        var packageFolder = Path.Combine(host.Home, "package");
        Directory.CreateDirectory(packageFolder);
        var msi = Path.Combine(packageFolder, "contextindex-agent-1.0.0-win-x64.msi");

        var none = await host.RunAsync("configure", "--scope", "user", "--import-next-to", msi);
        Assert.Equal(0, none.Exit);
        Assert.Contains("nothing to import", none.Output, StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(packageFolder, "contextindex-agent.json"),
            """{ "locked": true, "server": "https://ci.example.org", "extraExcludePatterns": ["*.secret"] }""");
        var user = await host.RunAsync("configure", "--scope", "user", "--import-next-to", msi);
        Assert.Equal(2, user.Exit);
        Assert.Contains("--scope machine", user.Error, StringComparison.Ordinal);

        var machine = await host.RunAsync("configure", "--scope", "machine", "--import-next-to", msi, "--json");
        Assert.True(machine.Exit == 0, machine.Error);
        var written = JsonNode.Parse(File.ReadAllText(host.Paths.MachineConfigFile))!;
        Assert.True((bool)written["locked"]!);
        Assert.Equal("https://ci.example.org", (string?)written["server"]);
        var settings = JsonNode.Parse(machine.Output)!["settings"]!;
        Assert.Equal("policy", (string?)settings["server"]!["source"]);

        // Locked: the user's own value does not win.
        Assert.Equal(0, (await host.RunAsync("configure", "--scope", "user", "--server", "https://other.example.org")).Exit);
        Assert.Equal("https://ci.example.org", AgentConfiguration.Load(host.Paths, null, host.Environment).Settings.Server);
    }

    [Fact]
    public void Registry_policy_wins_over_everything_and_installer_values_lose_to_every_file()
    {
        Directory.CreateDirectory(home);
        var variables = new Dictionary<string, string> { [AgentPaths.HomeVariable] = home };
        var paths = AgentPaths.ForCurrentUser(variables.GetValueOrDefault);
        File.WriteAllText(paths.UserConfigFile, """{ "deviceName": "from-user-file" }""");
        var registry = new AgentRegistryLayers(
            Policy: new Dictionary<string, string> { ["proxy"] = "http://policy.example:3128", ["extraExcludePatterns"] = "*.policy" },
            Installer: new Dictionary<string, string> { ["server"] = "https://installer.example", ["deviceName"] = "from-installer" });
        var options = new Dictionary<string, string> { ["proxy"] = "http://option.example:3128" };

        var effective = AgentConfiguration.Load(paths, options, variables.GetValueOrDefault, registry);

        Assert.Equal("http://policy.example:3128", effective.Settings.Proxy);
        Assert.Equal("policy", effective.Sources["proxy"]);
        Assert.Equal("https://installer.example", effective.Settings.Server);
        Assert.Equal("installer", effective.Sources["server"]);
        Assert.Equal("from-user-file", effective.Settings.DeviceName);
        Assert.Contains("*.policy", effective.Settings.ExtraExcludePatterns);
        Assert.False(paths.ReadsRegistry); // CONTEXTINDEX_AGENT_HOME: never the real registry
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------------------------------

    private static void AgentBackgroundIdle(TimeSpan idle)
    {
        AgentBackground.IdlePoll = idle;
        AgentBackground.ErrorRetry = idle;
    }

    private static bool IsLocked(string path)
    {
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
    }

    /// <summary>Waits for the condition; fails at once (with its exit code and log) when the background run ended, which it never does by itself.</summary>
    private static async Task WaitUntilAsync(Task<int> run, Func<bool> condition, CancellationToken cancellationToken, Func<string>? diagnostics = null)
    {
        while (!condition())
        {
            if (run.IsCompleted) Assert.Fail($"The background run ended with {(run.IsCompletedSuccessfully ? "exit code " + run.Result : run.Exception)}. " + diagnostics?.Invoke());
            if (cancellationToken.IsCancellationRequested) Assert.Fail("Timed out. " + diagnostics?.Invoke());
            await Task.Delay(25, CancellationToken.None);
        }
    }

    /// <summary>The agent's log files (for a failure message).</summary>
    private static string Log(AgentTestHost host) =>
        Directory.Exists(host.Paths.LogDirectory)
            ? string.Join(Environment.NewLine, Directory.GetFiles(host.Paths.LogDirectory).Select(f => File.ReadAllText(f)))
            : "(no log)";

    private static string PluginLoaderTestsRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AGENTS.md"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
