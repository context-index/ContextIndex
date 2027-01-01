// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Cli.Framework;

namespace ContextIndex.Cli.Tray;

/// <summary>
/// <c>contextindex tray</c>: the status icon of the ContextIndex SERVER in the Windows notification area, started beside the web host
/// (<see cref="ContextIndex.Web.ServerTray"/>) when it runs with a desktop. A process of its own, like the client agent's own tray
/// (ContextIndex.Agent/Cli/Tray/TrayCommand.cs), so that a fault of the desktop libraries never stops the server; its icon and menu are
/// intentionally distinct from the client agent's (owner decision, beta.10, Server tray icon).
/// Under a Windows service (which has no desktop to start this beside the host) <c>contextindex service install</c>
/// (ContextIndex.Cli/ServiceCommands.cs) registers a Scheduled Task that starts this same command at every sign-in instead, without
/// <c>--urls</c>: it then polls the documented default address (<see cref="ParseUrls"/>) over HTTP, exactly like the menu already does
/// for the interactive case - no code here needs to know which of the two started it.
/// </summary>
internal static class ServerTrayCommand
{
    /// <summary>Set to <c>0</c> to turn the icon off.</summary>
    public const string DisableVariable = "CONTEXTINDEX_SERVER_TRAY";

    public static Task<int> RunAsync(CliContext c)
    {
        if (Environment.GetEnvironmentVariable(DisableVariable) == "0") return Unavailable(c, $"The server tray icon is turned off ({DisableVariable}=0).");
        if (!OperatingSystem.IsWindows()) return Unavailable(c, "No server tray icon on this operating system yet. The server works without it.");
        if (!Environment.UserInteractive)
            return Unavailable(c, "This session has no desktop, so there is no tray icon. The server works without it; see contextindex info.");
        var urls = ParseUrls(c.Value("urls"));
        using var gate = Lock();
        if (gate is null)
        {
            c.Line("The server tray icon is already shown for this OS user.");
            return Task.FromResult(CliExitCodes.Success);
        }
        var menu = new ServerTrayMenu(urls, new ServerTrayStrings(CultureInfo.CurrentUICulture));
        try
        {
            WindowsServerTray.Run(menu, Icon(), CancellationToken.None);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or TrayUnavailableException)
        {
            return Unavailable(c, "No tray icon on this desktop: " + ex.Message.Split('\n')[0]);
        }
        return Task.FromResult(CliExitCodes.Success);
    }

    /// <summary>A semicolon-separated <c>--urls</c> option (the server's own bound addresses), or the documented default.</summary>
    internal static IReadOnlyList<Uri> ParseUrls(string? option)
    {
        var values = (option is { Length: > 0 } ? option : "http://127.0.0.1:5184/").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var urls = values.Where(v => Uri.TryCreate(v, UriKind.Absolute, out _)).Select(v => new Uri(v, UriKind.Absolute)).ToList();
        return urls.Count > 0 ? urls : [new Uri("http://127.0.0.1:5184/")];
    }

    private static Task<int> Unavailable(CliContext c, string reason)
    {
        c.Line(reason);
        return Task.FromResult(CliExitCodes.Negative);
    }

    // One icon per OS user: a second "contextindex tray" (another restart of the server, a user running it by hand, or the Scheduled Task
    // of "contextindex service install" firing while one already runs) just reports it.
    private static FileStream? Lock()
    {
        try
        {
            return new FileStream(Path.Combine(Path.GetTempPath(), "contextindex-server-tray.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }

    // The desktop libraries load an icon from a file: the embedded one is written next to the lock file.
    private static string Icon()
    {
        var file = Path.Combine(Path.GetTempPath(), "contextindex-server-tray.ico");
        using var source = typeof(ServerTrayCommand).Assembly.GetManifestResourceStream("server-tray.ico")
                            ?? throw new TrayUnavailableException("The embedded server tray icon is missing.");
        using var target = File.Create(file);
        source.CopyTo(target);
        return file;
    }
}

/// <summary>The desktop cannot show a tray icon (no tray, no display, a missing library).</summary>
internal sealed class TrayUnavailableException(string message) : Exception(message);
