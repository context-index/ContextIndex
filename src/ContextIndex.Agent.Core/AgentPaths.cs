// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Agent;

/// <summary>
/// Where the agent keeps its files, per operating system and OS user:
/// <list type="bullet">
/// <item>Windows: machine config <c>%ProgramData%\ContextIndex Agent\agent.json</c>, user config <c>%APPDATA%\ContextIndex Agent\agent.json</c>,
/// state and token <c>%LOCALAPPDATA%\ContextIndex Agent</c>, logs <c>…\logs</c>.</item>
/// <item>macOS: <c>/Library/Application Support/ContextIndex Agent/agent.json</c>, <c>~/Library/Application Support/ContextIndex Agent</c>
/// (user config and state), logs <c>~/Library/Logs/ContextIndex Agent</c>.</item>
/// <item>Linux: <c>/etc/contextindex-agent/agent.json</c>, <c>$XDG_CONFIG_HOME/contextindex-agent/agent.json</c>, state and logs
/// <c>$XDG_STATE_HOME/contextindex-agent</c>.</item>
/// </list>
/// <see cref="HomeVariable"/> puts everything below one directory (portable use and tests).
/// </summary>
public sealed record AgentPaths(string MachineConfigFile, string UserConfigFile, string StateDirectory, string LogDirectory)
{
    /// <summary>A directory for every agent file (machine config in <c>machine/agent.json</c> below it).</summary>
    public const string HomeVariable = "CONTEXTINDEX_AGENT_HOME";

    public const string ConfigFileName = "agent.json";

    /// <summary>The local state database (relative paths, sizes, times and hashes; never content).</summary>
    public string StateDatabase => Path.Combine(StateDirectory, "state.db");

    /// <summary>The protected device token (DPAPI on Windows, a 0600 file elsewhere).</summary>
    public string TokenFile => Path.Combine(StateDirectory, OperatingSystem.IsWindows() ? "device-token.dpapi" : "device-token");

    /// <summary>The paths of the current OS user; <paramref name="environment"/> reads variables (default: the process environment).</summary>
    public static AgentPaths ForCurrentUser(Func<string, string?>? environment = null)
    {
        environment ??= Environment.GetEnvironmentVariable;
        if (environment(HomeVariable) is { Length: > 0 } home)
        {
            home = Path.GetFullPath(home);
            return new AgentPaths(Path.Combine(home, "machine", ConfigFileName), Path.Combine(home, ConfigFileName), home, Path.Combine(home, "logs"));
        }
        if (OperatingSystem.IsWindows())
        {
            const string folder = "ContextIndex Agent";
            var programData = environment("ProgramData") is { Length: > 0 } pd ? pd : Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var appData = environment("APPDATA") is { Length: > 0 } ad ? ad : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var localAppData = environment("LOCALAPPDATA") is { Length: > 0 } la ? la : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var state = Path.Combine(localAppData, folder);
            return new AgentPaths(Path.Combine(programData, folder, ConfigFileName), Path.Combine(appData, folder, ConfigFileName), state, Path.Combine(state, "logs"));
        }
        var userHome = environment("HOME") is { Length: > 0 } h ? h : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsMacOS())
        {
            const string folder = "ContextIndex Agent";
            var support = Path.Combine(userHome, "Library", "Application Support", folder);
            return new AgentPaths(Path.Combine("/Library/Application Support", folder, ConfigFileName), Path.Combine(support, ConfigFileName), support,
                Path.Combine(userHome, "Library", "Logs", folder));
        }
        const string name = "contextindex-agent";
        var configHome = environment("XDG_CONFIG_HOME") is { Length: > 0 } xc && Path.IsPathRooted(xc) ? xc : Path.Combine(userHome, ".config");
        var stateHome = environment("XDG_STATE_HOME") is { Length: > 0 } xs && Path.IsPathRooted(xs) ? xs : Path.Combine(userHome, ".local", "state");
        var stateDirectory = Path.Combine(stateHome, name);
        return new AgentPaths(Path.Combine("/etc", name, ConfigFileName), Path.Combine(configHome, name, ConfigFileName), stateDirectory,
            Path.Combine(stateDirectory, "logs"));
    }

    /// <summary>Creates the state directory (owner-only on Linux and macOS).</summary>
    public void EnsureStateDirectory()
    {
        CreatePrivateDirectory(StateDirectory);
    }

    /// <summary>Creates a directory that only the current user can read (mode 0700 outside Windows; Windows inherits the profile ACL).</summary>
    public static void CreatePrivateDirectory(string directory)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(directory);
            return;
        }
        Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
}
