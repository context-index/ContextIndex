// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace ContextIndex.Agent.Cli.Tray;

/// <summary>
/// <c>contextindex-agent tray</c>: the status icon in the Windows notification area, the macOS menu bar or a Linux panel. A process of its
/// own, so that a fault of the desktop libraries never stops the syncing; <c>run --background</c> starts it on a desktop. No third-party UI
/// library: the icon uses the operating system's own (user32 and shell32, AppKit, GTK with AppIndicator when the distribution has it).
/// </summary>
internal static class TrayCommand
{
    /// <summary>Set to <c>0</c> to turn the icon off.</summary>
    public const string DisableVariable = "CONTEXTINDEX_AGENT_TRAY";

    public static Task<int> RunAsync(AgentContext context)
    {
        if (context.Environment(DisableVariable) == "0") return Unavailable(context, $"The tray icon is turned off ({DisableVariable}=0).");
        if (!HasDesktop(context.Environment))
            return Unavailable(context, "This session has no desktop, so there is no tray icon. The agent works without it; see contextindex-agent status.");
        var paths = AgentPaths.ForCurrentUser(context.Environment);
        paths.EnsureStateDirectory();
        FileStream gate;
        try
        {
            gate = new FileStream(Path.Combine(paths.StateDirectory, "tray.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            context.Output.WriteLine("The tray icon is already shown for this OS user.");
            return Task.FromResult(AgentExitCodes.Success);
        }
        var menu = new TrayMenu(context, new TrayStrings(CultureInfo.CurrentUICulture));
        // Synchronous from here on: AppKit works on the main thread only, and nothing before this awaited.
        using (gate)
        {
            try
            {
                if (OperatingSystem.IsWindows()) WindowsTray.Run(menu, Icon(paths, "tray.ico"), context.CancellationToken);
                else if (OperatingSystem.IsMacOS()) MacTray.Run(menu, Icon(paths, "contextindex-tray.png"), context.CancellationToken);
                else if (OperatingSystem.IsLinux()) LinuxTray.Run(menu, Icon(paths, "contextindex-tray.png"), context.CancellationToken);
                else return Unavailable(context, "No tray icon on this operating system.");
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or TrayUnavailableException)
            {
                return Unavailable(context, "No tray icon on this desktop: " + ex.Message.Split('\n')[0]);
            }
        }
        return Task.FromResult(AgentExitCodes.Success);
    }

    /// <summary>Whether this process is in a graphical session: an interactive Windows session, macOS outside SSH, or an X11 or Wayland display.</summary>
    internal static bool HasDesktop(Func<string, string?> environment) =>
        OperatingSystem.IsWindows() ? Environment.UserInteractive
        : OperatingSystem.IsMacOS() ? environment("SSH_CONNECTION") is null
        : environment("DISPLAY") is { Length: > 0 } || environment("WAYLAND_DISPLAY") is { Length: > 0 };

    /// <summary>
    /// From <c>run --background</c>: starts <c>contextindex-agent tray</c> beside it when there is a desktop. Never for a portable agent or a
    /// process that is not the agent executable (tests, <c>dotnet run</c>).
    /// </summary>
    internal static void StartBeside(AgentContext context, AgentPaths paths)
    {
        var executable = Environment.ProcessPath;
        if (paths.Portable || executable is null
            || !string.Equals(Path.GetFileNameWithoutExtension(executable), "contextindex-agent", StringComparison.OrdinalIgnoreCase)
            || context.Environment(DisableVariable) == "0" || !HasDesktop(context.Environment))
            return;
        try
        {
            using var process = Process.Start(new ProcessStartInfo(executable, "tray") { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            new AgentLog(paths.LogDirectory).Warn($"The tray icon could not be started: {ex.Message}");
        }
    }

    private static Task<int> Unavailable(AgentContext context, string reason)
    {
        context.Output.WriteLine(reason);
        return Task.FromResult(AgentExitCodes.Negative);
    }

    // The desktop libraries load an icon from a file: the embedded one is written next to the state.
    private static string Icon(AgentPaths paths, string name)
    {
        var file = Path.Combine(paths.StateDirectory, name);
        using var source = typeof(TrayCommand).Assembly.GetManifestResourceStream(name) ?? throw new TrayUnavailableException($"The embedded icon {name} is missing.");
        using var target = File.Create(file);
        source.CopyTo(target);
        return file;
    }
}

/// <summary>The desktop cannot show a tray icon (no tray, no display, a missing library).</summary>
internal sealed class TrayUnavailableException(string message) : Exception(message);
