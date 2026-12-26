// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Runtime.Versioning;
using System.Security.Principal;
using ContextIndex.Agent;
using ContextIndex.Agent.Autostart;
using ContextIndex.Agent.Tray;
using ContextIndex.Cli.Framework;

namespace ContextIndex.Cli.Tray;

/// <summary>
/// <c>contextindex tray [install|uninstall|status]</c> and <c>contextindex setup-info</c>: the web host as a normal process of the signed-in
/// user with a tray icon, started at sign-in by a scheduled task - the alternative to <c>contextindex service install</c> for a computer
/// someone works on (a Windows service cannot show an icon). Windows only so far; no database is opened.
/// </summary>
public static class HostTrayCommands
{
    /// <summary>Exit codes of <c>tray status</c>, like <c>service status</c>: 0 running, 3 installed but not running, 4 not installed.</summary>
    private const int NotRunning = 3, NotInstalled = 4;

    public static IEnumerable<CliCommand> All()
    {
        var web = CliOption.Text("web", "path", "The web host executable.");
        var url = CliOption.Text("url", "url", "The address the web host listens on (default: its configuration, http://127.0.0.1:5184).");
        yield return new("tray", "", "Run the web host with a tray icon to start, stop and open it (Windows).", CliModes.Local, [web, url], null,
            ["host.tray-started", "host.tray-stopped"], RunAsync,
            Details: "For a computer someone works on: a Windows service cannot show an icon. The web host runs as your user with your data directory. " +
                     "Hide this icon leaves it running; run tray again to show the icon.");
        yield return new("tray install", "", "Start the web host and its tray icon at every sign-in (a scheduled task of your user).", CliModes.Local,
            [web, url, CliOption.Flag("start", "Also start it now.")], null, [], RunAsync,
            Details: "Needs no administrator rights. contextindex service install stays the choice for servers without a desktop session.");
        yield return new("tray uninstall", "", "Stop the web host of the tray icon and remove the sign-in task.", CliModes.Local, [], null, [],
            RunAsync);
        yield return new("tray status", "", "Show whether the tray's web host is running and starts at sign-in (exit 0 running, 3 stopped, 4 not installed).",
            CliModes.Local, [], null, [], RunAsync);
        yield return new("setup-info", "", "Show the setup token and the setup page of a newly installed Windows service.", CliModes.Local,
            [CliOption.Flag("window", "Show them in a window with copy buttons (the installer does this)."), CliOption.Text("wait", "seconds", "Wait up to this long for the token (default 0).")],
            null, [], RunAsync,
            Details: "Reads the token the service wrote to the Windows event log in the last ten minutes; opens no database and issues no token.");
    }

    private static async Task<int> RunAsync(CliContext c)
    {
        if (!OperatingSystem.IsWindows())
            throw new CliException($"'contextindex {c.Command.Name}' is available on Windows only so far; use contextindex service install.");
        try
        {
            return c.Command.Name switch
            {
                "tray" => await RunTray(c),
                "tray install" => await Install(c),
                "tray uninstall" => await Uninstall(c),
                "tray status" => await Status(c),
                _ => await ShowSetupInfo(c),
            };
        }
        catch (Exception ex) when (ex is AgentException or TrayUnavailableException or ArgumentException or UnauthorizedAccessException or IOException)
        {
            throw new CliException(ex.Message);
        }
    }

    [SupportedOSPlatform("windows")]
    private static Task<int> RunTray(CliContext c)
    {
        if (!Environment.UserInteractive) throw new CliException("This session has no desktop, so there is no tray icon: use contextindex service install.");
        var web = ServiceCommands.ResolveWebExecutable(c.Value("web"));
        Directory.CreateDirectory(HostTrayState.Directory);
        FileStream gate;
        try
        {
            gate = new FileStream(Path.Combine(HostTrayState.Directory, "tray.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            c.Line("The tray icon is already shown for this user.");
            return Task.FromResult(0);
        }
        using (gate)
        {
            var strings = new HostTrayStrings(CultureInfo.CurrentUICulture);
            var icon = Path.Combine(HostTrayState.Directory, "tray.ico");
            using (var source = typeof(HostTrayCommands).Assembly.GetManifestResourceStream("host-tray.ico")!)
            using (var target = File.Create(icon))
                source.CopyTo(target);
            HostSupervisor? supervisor = null;
            using var host = supervisor = new HostSupervisor(web, c.Value("data"), c.Value("url"), token =>
                new Thread(() => ShowWindow(strings, token, supervisor!.Snapshot.Url)) { IsBackground = true }.Start());
            host.Begin();
            host.Start();
            WindowsTray.Run(new HostTrayMenu(host, strings), "ContextIndexHostTray", icon, CancellationToken.None);
        }
        return Task.FromResult(0);
    }

    [SupportedOSPlatform("windows")]
    private static void ShowWindow(HostTrayStrings strings, string? token, string url)
    {
        try
        {
            WindowsValueWindow.Show(SetupInfo.Window(strings, token, url, () => HostSupervisor.Open(url + "/account/setup")));
        }
        catch (TrayUnavailableException ex)
        {
            Console.Error.WriteLine("error: " + ex.Message);
        }
    }

    [SupportedOSPlatform("windows")]
    private static async Task<int> ShowSetupInfo(CliContext c)
    {
        var seconds = c.IntValue("wait") ?? 0;
        if (seconds is < 0 or > 120) throw new CliException("--wait needs 0 to 120 seconds.");
        var token = await SetupInfo.PollAsync(SetupInfo.ReadEventLog, TimeSpan.FromSeconds(seconds));
        if (c.Has("window"))
        {
            ShowWindow(new HostTrayStrings(CultureInfo.CurrentUICulture), token, HostTray.DefaultUrl);
            return 0;
        }
        if (token is null)
        {
            c.Line($"No setup token was found in the event log ({SetupInfo.Where}). If setup is complete, sign in at {HostTray.DefaultUrl}.");
            c.Line($"A new token (as an administrator): {SetupInfo.NewTokenCommand}");
            return 1;
        }
        c.Line($"Setup token: {token}");
        c.Line($"Setup page:  {HostTray.DefaultUrl}/account/setup");
        return 0;
    }

    [SupportedOSPlatform("windows")]
    private static string UserSid()
    {
        var sid = WindowsIdentity.GetCurrent().User;
        if (sid is null || sid.IsWellKnown(WellKnownSidType.LocalSystemSid))
            throw new CliException("The sign-in task belongs to a person: run this as your own user, not as the system account.");
        return sid.Value;
    }

    private static AutostartProcessResult Schtasks(AutostartStep step)
    {
        var result = new SystemAutostartProcessRunner().Run(step.Arguments);
        if (result.ExitCode != 0 && !step.MayFail) throw new CliException($"'{step}' failed (exit code {result.ExitCode}): {result.Output}");
        return result;
    }

    [SupportedOSPlatform("windows")]
    private static Task<int> Install(CliContext c)
    {
        var executable = Environment.ProcessPath;
        if (executable is null || !string.Equals(Path.GetFileNameWithoutExtension(executable), "contextindex", StringComparison.OrdinalIgnoreCase))
            throw new CliException("tray install needs the contextindex executable of a release archive or installer.");
        ServiceCommands.ResolveWebExecutable(c.Value("web"));
        var name = HostTray.TaskNameFor(UserSid());
        var xml = HostTray.RenderTask(executable, Path.Combine(Environment.SystemDirectory, "conhost.exe"), UserSid(),
            HostTray.RunArguments(c.Value("data"), c.Value("web"), c.Value("url")));
        var file = Path.Combine(Path.GetTempPath(), $"contextindex-tray-task-{Guid.NewGuid():N}.xml");
        File.WriteAllBytes(file, AgentServiceDefinition.TaskFileBytes(xml));
        try
        {
            foreach (var step in AgentServiceDefinition.WindowsInstallCommands(name, file, c.Has("start"))) Schtasks(step);
        }
        finally
        {
            File.Delete(file);
        }
        c.Line($"Installed the scheduled task \"{name}\": the web host and its tray icon start at every sign-in" + (c.Has("start") ? " and were started now." : "."));
        c.Line($"Open {HostTray.LocalUrl(c.Value("url")) ?? HostTray.DefaultUrl} to complete the first-run setup of a new installation; the setup token is shown in a window.");
        return Task.FromResult(0);
    }

    [SupportedOSPlatform("windows")]
    private static Task<int> Uninstall(CliContext c)
    {
        var name = HostTray.TaskNameFor(UserSid());
        var installed = Schtasks(AgentServiceDefinition.WindowsQueryCommand(name)).ExitCode == 0;
        var saved = HostTrayState.Read();
        // The icon first, so that it does not report the server's end as a failure.
        if (saved is not null)
            using (var tray = HostTrayState.Find(saved.TrayId, saved.TrayStarted, "contextindex"))
                if (tray is not null && tray.Id != Environment.ProcessId)
                {
                    tray.Kill();
                    tray.WaitForExit(TimeSpan.FromSeconds(10));
                }
        var stopped = saved is not null && HostSupervisor.StopServer(saved);
        if (saved is not null) HostTrayState.Delete();
        if (installed)
            foreach (var step in AgentServiceDefinition.WindowsRemoveCommands(name)) Schtasks(step);
        if (stopped) c.Line("Stopped the web host of the tray icon.");
        c.Line(installed ? $"Removed the scheduled task \"{name}\". The data directory was kept." : "No sign-in task of the tray icon is installed.");
        return Task.FromResult(0);
    }

    [SupportedOSPlatform("windows")]
    private static Task<int> Status(CliContext c)
    {
        var name = HostTray.TaskNameFor(UserSid());
        var installed = Schtasks(AgentServiceDefinition.WindowsQueryCommand(name)).ExitCode == 0;
        var saved = HostTrayState.Read();
        using var server = saved is null ? null : HostTrayState.Find(saved.ServerId, saved.ServerStarted, HostSupervisor.ServerProcessName);
        c.Line(installed ? $"Starts at sign-in: yes (scheduled task \"{name}\")" : "Starts at sign-in: no");
        c.Line(server is null ? "Web host: not running" : $"Web host: running (process {server.Id}), {saved!.Url}");
        return Task.FromResult(server is not null ? 0 : installed ? NotRunning : NotInstalled);
    }
}
