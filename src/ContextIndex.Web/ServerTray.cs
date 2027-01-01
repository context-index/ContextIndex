// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.ComponentModel;
using System.Diagnostics;

namespace ContextIndex.Web;

/// <summary>
/// Starts the server's own tray icon (<c>contextindex tray</c>, ContextIndex.Cli/Tray) beside the web host, in its own process, so that a
/// fault of the desktop libraries can never affect the server - the same reasoning as the client agent's own tray
/// (ContextIndex.Agent/Cli/Tray/TrayCommand.cs). Only when this process has a desktop (never a Windows service, systemd or launchd unit,
/// none of which has one: <see cref="Environment.UserInteractive"/> is already false for all three). The icon and its menu are
/// intentionally distinct from the client agent's (owner decision, beta.10, "Server tray icon").
/// A Windows service has no desktop session for this method to use, but it is not left without a tray: <c>contextindex service install</c>
/// (ContextIndex.Cli/ServiceCommands.cs) separately registers a Scheduled Task that starts <c>contextindex tray</c> in every interactive
/// session instead, polling this host over HTTP rather than being spawned by it. <c>contextindex tray</c>'s own per-OS-user lock
/// (ContextIndex.Cli/Tray/ServerTrayCommand.Lock) keeps the two mechanisms from ever showing two icons on the same machine.
/// </summary>
internal static class ServerTray
{
    /// <summary>Set to <c>0</c> to turn the icon off (also read by <c>contextindex tray</c> itself, the real guard).</summary>
    public const string DisableVariable = "CONTEXTINDEX_SERVER_TRAY";

    public static void StartBeside(WebApplication app)
    {
        if (Environment.GetEnvironmentVariable(DisableVariable) == "0" || !OperatingSystem.IsWindows() || !Environment.UserInteractive) return;
        // Release layout: web/ContextIndex.Web.exe next to cli/contextindex.exe (ServiceCommands.ResolveWebExecutable). Not found: a
        // development run, or an installation without the cli/ folder - nothing to start beside.
        var cli = Path.Combine(AppContext.BaseDirectory, "..", "cli", "contextindex.exe");
        if (!File.Exists(cli)) return;
        try
        {
            var start = new ProcessStartInfo(cli) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add("tray");
            start.ArgumentList.Add("--urls");
            start.ArgumentList.Add(string.Join(';', Urls(app)));
            using var process = Process.Start(start);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            app.Logger.LogWarning("The server tray icon could not be started: {Message}", ex.Message);
        }
    }

    /// <summary>
    /// The server's bound address(es) to show: the actual URL(s) Kestrel is listening on and, when <c>AllowedHosts</c> names explicit LAN
    /// hosts (anything other than <c>*</c>), one URL per such host on the same port as the first bound address.
    /// </summary>
    internal static IReadOnlyList<string> Urls(WebApplication app)
    {
        var bound = app.Urls.Count > 0 ? app.Urls.ToList() : ["http://127.0.0.1:5184/"];
        var primary = new Uri(bound[0]);
        var allowedHosts = (app.Configuration["AllowedHosts"] ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(h => h != "*" && !bound.Any(u => new Uri(u).Host.Equals(h, StringComparison.OrdinalIgnoreCase)));
        return [.. bound, .. allowedHosts.Select(h => $"{primary.Scheme}://{h}:{primary.Port}/")];
    }
}
