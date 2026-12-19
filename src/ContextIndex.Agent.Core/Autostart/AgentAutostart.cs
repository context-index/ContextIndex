// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace ContextIndex.Agent.Autostart;

/// <summary>The exit code and the combined output of a program call.</summary>
public sealed record AutostartProcessResult(int ExitCode, string Output);

/// <summary>Runs the programs of an autostart step (<c>schtasks</c>, <c>launchctl</c>, <c>systemctl</c>); the tests pass their own.</summary>
public interface IAutostartProcessRunner
{
    AutostartProcessResult Run(IReadOnlyList<string> arguments);
}

/// <summary>Starts the program without a shell and waits up to a minute for it.</summary>
public sealed class SystemAutostartProcessRunner : IAutostartProcessRunner
{
    public AutostartProcessResult Run(IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(arguments[0])
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        foreach (var argument in arguments.Skip(1)) start.ArgumentList.Add(argument);
        try
        {
            using var process = Process.Start(start) ?? throw new AgentException($"{arguments[0]} could not be started.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromMinutes(1)))
            {
                process.Kill(entireProcessTree: true);
                throw new AgentException($"{arguments[0]} did not finish within a minute.");
            }
            return new AutostartProcessResult(process.ExitCode, (output.Result + error.Result).Trim());
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new AgentException($"{arguments[0]} could not be started: {ex.Message}", AgentExitCodes.Failed, ex);
        }
    }
}

/// <summary>Where and as whom the autostart is set up; <see cref="ForCurrentProcess"/> reads it from this process, the tests build their own.</summary>
/// <param name="Platform">The operating system.</param>
/// <param name="Executable">The agent executable the background start runs (absolute).</param>
/// <param name="Home">The user's home directory (macOS LaunchAgents).</param>
/// <param name="ConfigHome">The user's <c>$XDG_CONFIG_HOME</c> (Linux user units).</param>
/// <param name="UserSid">The user's security identifier (Windows).</param>
/// <param name="Uid">The user's numeric id (macOS GUI domain).</param>
/// <param name="Elevated">Administrator or root: needed for the all-users definitions.</param>
/// <param name="TempDirectory">Where the task file is written before <c>schtasks</c> reads it.</param>
/// <param name="Conhost">The path of <c>conhost.exe</c> (Windows).</param>
public sealed record AutostartHost(AutostartPlatform Platform, string Executable, string Home, string ConfigHome, string? UserSid, string? Uid, bool Elevated,
    string TempDirectory, string Conhost)
{
    /// <summary>The host of this process: <see cref="Environment.ProcessPath"/> as the executable, the user and the OS of this process.</summary>
    public static AutostartHost ForCurrentProcess(Func<string, string?> environment)
    {
        var executable = Environment.ProcessPath ?? throw new AgentException("The path of the agent executable is unknown.");
        var name = Path.GetFileNameWithoutExtension(executable);
        if (!string.Equals(name, "contextindex-agent", StringComparison.OrdinalIgnoreCase))
            throw new AgentException($"autostart needs the contextindex-agent executable, but this process is {executable}.");
        var home = environment("HOME") is { Length: > 0 } h ? h : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var configHome = environment("XDG_CONFIG_HOME") is { Length: > 0 } xc && Path.IsPathRooted(xc) ? xc : Path.Combine(home, ".config");
        if (OperatingSystem.IsWindows())
            return new AutostartHost(AutostartPlatform.Windows, executable, home, configHome, CurrentSid(), null, Environment.IsPrivilegedProcess, Path.GetTempPath(),
                Path.Combine(Environment.SystemDirectory, "conhost.exe"));
        return new AutostartHost(OperatingSystem.IsMacOS() ? AutostartPlatform.MacOS : AutostartPlatform.Linux, executable, home, configHome, null,
            Native.GetUid().ToString(System.Globalization.CultureInfo.InvariantCulture), Environment.IsPrivilegedProcess, Path.GetTempPath(), "");
    }

    [SupportedOSPlatform("windows")]
    private static string CurrentSid() =>
        System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value ?? throw new AgentException("The security identifier of this user is unknown.");
}

/// <summary>The state of a background start: <see cref="Installed"/> (the task, LaunchAgent or unit exists), whether it is loaded or enabled,
/// and the executable it starts.</summary>
public sealed record AutostartStatus(string Scope, string Mechanism, string Name, string Location, bool Installed, bool? Enabled, string? Executable);

/// <summary>
/// Sets up, removes and inspects the background start of the agent for the current OS user or, elevated, for every user (ticket P2-01):
/// writes the definition generated by <see cref="AgentServiceDefinition"/> and calls <c>schtasks</c>, <c>launchctl</c> or <c>systemctl</c>.
/// </summary>
public sealed class AgentAutostart(AutostartHost host, IAutostartProcessRunner? runner = null)
{
    private readonly IAutostartProcessRunner runner = runner ?? new SystemAutostartProcessRunner();

    /// <summary>The program calls made (for <c>--json</c> and the tests).</summary>
    public List<AutostartStep> Calls { get; } = [];

    public static string ScopeName(bool allUsers) => allUsers ? "all-users" : "user";

    /// <summary>Installs (or replaces) the background start; <paramref name="start"/> also starts it now (for the current user).</summary>
    public AutostartStatus Install(bool allUsers, bool start)
    {
        RequireElevation(allUsers);
        switch (host.Platform)
        {
            case AutostartPlatform.Windows:
            {
                var name = TaskName(allUsers);
                var xml = AgentServiceDefinition.RenderTask(AgentServiceDefinition.TaskTemplate(), host.Executable, host.Conhost, allUsers ? null : host.UserSid);
                var file = Path.Combine(host.TempDirectory, $"contextindex-agent-task-{Guid.NewGuid():N}.xml");
                File.WriteAllBytes(file, AgentServiceDefinition.TaskFileBytes(xml));
                try
                {
                    // The all-users task starts at each sign-in; starting it now would run it for the elevated account only.
                    RunAll(AgentServiceDefinition.WindowsInstallCommands(name, file, start && !allUsers));
                }
                finally
                {
                    File.Delete(file);
                }
                break;
            }
            case AutostartPlatform.MacOS:
            {
                var path = AgentServiceDefinition.LaunchAgentPath(host.Home, allUsers);
                WriteFile(path, AgentServiceDefinition.RenderLaunchAgent(AgentServiceDefinition.LaunchAgentTemplate(), host.Executable));
                if (!allUsers) RunAll(AgentServiceDefinition.LaunchdInstallCommands(RequireUid(), path, start));
                break;
            }
            default:
            {
                var path = AgentServiceDefinition.SystemdUnitPath(host.ConfigHome, allUsers);
                WriteFile(path, AgentServiceDefinition.RenderSystemdUnit(AgentServiceDefinition.SystemdUnitTemplate(), host.Executable));
                WriteFile(AgentServiceDefinition.TrayEntryPath(host.ConfigHome, allUsers),
                    AgentServiceDefinition.RenderTrayEntry(AgentServiceDefinition.TrayEntryTemplate(), host.Executable));
                RunAll(AgentServiceDefinition.SystemdInstallCommands(allUsers, start));
                break;
            }
        }
        return Status(allUsers);
    }

    /// <summary>Stops and removes the background start; true when there was one.</summary>
    public bool Uninstall(bool allUsers)
    {
        RequireElevation(allUsers);
        var before = Status(allUsers);
        if (!before.Installed) return false;
        switch (host.Platform)
        {
            case AutostartPlatform.Windows:
                RunAll(AgentServiceDefinition.WindowsRemoveCommands(TaskName(allUsers)));
                break;
            case AutostartPlatform.MacOS:
                if (!allUsers) RunAll(AgentServiceDefinition.LaunchdRemoveCommands(RequireUid()));
                File.Delete(before.Location);
                break;
            default:
                RunAll(AgentServiceDefinition.SystemdRemoveCommands(allUsers));
                File.Delete(before.Location);
                var trayEntry = AgentServiceDefinition.TrayEntryPath(host.ConfigHome, allUsers);
                if (File.Exists(trayEntry)) File.Delete(trayEntry);
                if (!allUsers) RunAll([AgentServiceDefinition.SystemdReloadCommand()]);
                break;
        }
        return true;
    }

    /// <summary>
    /// Windows: runs the installed, enabled scheduled task of this OS user (the caller checked that no agent runs). True when it was started.
    /// systemd and launchd start a stopped agent again on their own (Restart=on-failure, KeepAlive), so elsewhere nothing happens.
    /// </summary>
    public bool StartStopped()
    {
        if (host.Platform != AutostartPlatform.Windows) return false;
        var status = Status(allUsers: false);
        if (!status.Installed || status.Enabled == false) return false;
        return Run(new AutostartStep(["schtasks", "/Run", "/TN", TaskName(false)], MayFail: true)).ExitCode == 0;
    }

    /// <summary>Whether the background start is installed, enabled or loaded, and which executable it starts.</summary>
    public AutostartStatus Status(bool allUsers)
    {
        var scope = ScopeName(allUsers);
        switch (host.Platform)
        {
            case AutostartPlatform.Windows:
            {
                var name = TaskName(allUsers);
                var query = Run(AgentServiceDefinition.WindowsQueryCommand(name));
                if (query.ExitCode != 0) return new AutostartStatus(scope, "scheduled-task", name, @"\" + name, false, null, null);
                var action = AgentServiceDefinition.TaskAction(query.Output);
                return new AutostartStatus(scope, "scheduled-task", name, @"\" + name, true, !SettingsDisabled(query.Output),
                    action is { } a ? AgentServiceDefinition.TaskExecutable(a.Arguments) ?? a.Command : null);
            }
            case AutostartPlatform.MacOS:
            {
                var path = AgentServiceDefinition.LaunchAgentPath(host.Home, allUsers);
                if (!File.Exists(path)) return new AutostartStatus(scope, "launch-agent", AgentServiceDefinition.LaunchAgentLabel, path, false, null, null);
                bool? loaded = allUsers ? null : Run(AgentServiceDefinition.LaunchdQueryCommand(RequireUid())).ExitCode == 0;
                return new AutostartStatus(scope, "launch-agent", AgentServiceDefinition.LaunchAgentLabel, path, true, loaded,
                    AgentServiceDefinition.LaunchAgentExecutable(File.ReadAllText(path)));
            }
            default:
            {
                var path = AgentServiceDefinition.SystemdUnitPath(host.ConfigHome, allUsers);
                if (!File.Exists(path)) return new AutostartStatus(scope, "systemd-user-unit", AgentServiceDefinition.SystemdUnitName, path, false, null, null);
                var enabled = Run(AgentServiceDefinition.SystemdEnabledCommand(allUsers));
                return new AutostartStatus(scope, "systemd-user-unit", AgentServiceDefinition.SystemdUnitName, path, true,
                    enabled.Output.Trim() == "enabled", AgentServiceDefinition.SystemdUnitExecutable(File.ReadAllText(path)));
            }
        }
    }

    // The task's own Enabled flag is the one in Settings (a trigger has another).
    private static bool SettingsDisabled(string xml)
    {
        var settings = xml.IndexOf("<Settings>", StringComparison.Ordinal);
        var end = xml.IndexOf("</Settings>", StringComparison.Ordinal);
        return settings >= 0 && end > settings && System.Text.RegularExpressions.Regex.IsMatch(xml[settings..end], @"^\s*<Enabled>false</Enabled>",
            System.Text.RegularExpressions.RegexOptions.Multiline);
    }

    private string TaskName(bool allUsers) =>
        AgentServiceDefinition.TaskNameFor(allUsers ? null : host.UserSid ?? throw new AgentException("The security identifier of this user is unknown."));

    private string RequireUid() => host.Uid ?? throw new AgentException("The user id of this user is unknown.");

    private void RequireElevation(bool allUsers)
    {
        if (allUsers && !host.Elevated)
            throw new AgentException(host.Platform == AutostartPlatform.Windows
                ? "--all-users changes the computer for every user: run it in an elevated prompt (Run as administrator)."
                : "--all-users changes the computer for every user: run it as root (sudo).");
    }

    private static void WriteFile(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, content, new UTF8Encoding(false));
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        File.Move(temp, path, overwrite: true);
    }

    private void RunAll(IEnumerable<AutostartStep> commands)
    {
        foreach (var command in commands)
        {
            var result = Run(command);
            if (result.ExitCode != 0 && !command.MayFail)
                throw new AgentException($"'{command}' failed (exit code {result.ExitCode}){(result.Output.Length > 0 ? ": " + result.Output : ".")}");
        }
    }

    private AutostartProcessResult Run(AutostartStep command)
    {
        Calls.Add(command);
        return runner.Run(command.Arguments);
    }
}

internal static partial class Native
{
    [LibraryImport("libc", EntryPoint = "getuid")]
    internal static partial uint GetUid();
}
