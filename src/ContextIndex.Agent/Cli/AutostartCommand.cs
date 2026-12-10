// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Text.Json.Nodes;
using ContextIndex.Agent.Autostart;

namespace ContextIndex.Agent.Cli;

/// <summary><c>contextindex-agent autostart install|uninstall|status [--all-users] [--start]</c> (ticket P2-01).</summary>
internal static class AutostartCommand
{
    private static readonly AsyncLocal<Func<AgentContext, AgentAutostart>?> factory = new();

    /// <summary>
    /// Builds the autostart of a run (tests: a fake host and process runner); default: this process and the real programs. Set per async
    /// flow, so tests running in parallel never see another test's fake.
    /// </summary>
    internal static Func<AgentContext, AgentAutostart>? Factory
    {
        get => factory.Value;
        set => factory.Value = value;
    }

    public static Task<int> RunAsync(AgentContext context)
    {
        var action = context.Argument(0);
        if (action is not ("install" or "uninstall" or "status"))
            throw new AgentException($"autostart needs install, uninstall or status, not '{action}'.");
        var allUsers = context.Has("all-users");
        var start = context.Has("start");
        if (start && action != "install") throw new AgentException("--start works with autostart install only.");
        var paths = AgentPaths.ForCurrentUser(context.Environment);
        if (Factory is null && paths.Portable && action == "install")
            throw new AgentException($"The background start uses the standard locations of this OS user; {AgentPaths.HomeVariable} is set. Unset it first.");
        var autostart = Factory?.Invoke(context) ?? new AgentAutostart(AutostartHost.ForCurrentProcess(context.Environment));
        var log = new AgentLog(paths.LogDirectory);
        var who = allUsers ? "every user of this computer" : "this OS user";
        switch (action)
        {
            case "install":
            {
                var status = autostart.Install(allUsers, start);
                log.Info($"Background start installed for {who}: {status.Mechanism} {status.Name} ({status.Location}).");
                if (context.Json) context.WriteJson(Json(status, paths, autostart, "installed"));
                else
                {
                    context.Output.WriteLine($"Installed the background start for {who}: {Describe(status)}. It runs 'contextindex-agent run --background' at every sign-in" +
                                             (start && !allUsers ? " and was started now." : "."));
                    if (!allUsers && !Enrolled(paths))
                        context.Output.WriteLine("This computer is not enrolled for this OS user yet: the agent waits until you run contextindex-agent enroll <server> --code <code>.");
                }
                return Task.FromResult(AgentExitCodes.Success);
            }
            case "uninstall":
            {
                var before = autostart.Status(allUsers);
                var removed = autostart.Uninstall(allUsers);
                if (removed) log.Info($"Background start removed for {who}: {before.Mechanism} {before.Name}.");
                // systemd and launchd stop the agent with its unit; ending a scheduled task ends only the console host around it.
                if (removed && before.Mechanism == "scheduled-task" && AgentBackground.Stop(paths, TimeSpan.FromSeconds(15)))
                    log.Info("Stopped the running agent of this OS user.");
                if (context.Json) context.WriteJson(Json(before with { Installed = false, Enabled = null }, paths, autostart, removed ? "removed" : "not-installed"));
                else context.Output.WriteLine(removed
                    ? $"Removed the background start for {who} ({Describe(before)}); the agent no longer starts at sign-in."
                    : $"No background start is installed for {who}.");
                return Task.FromResult(AgentExitCodes.Success);
            }
            default:
            {
                var status = autostart.Status(allUsers);
                if (context.Json) context.WriteJson(Json(status, paths, autostart, null));
                else
                {
                    context.Output.WriteLine(status.Installed
                        ? $"Background start for {who}: {Describe(status)}{(status.Enabled == false ? ", DISABLED" : "")}; starts {status.Executable ?? "?"}."
                        : $"No background start is installed for {who}.");
                    context.Output.WriteLine(AgentBackground.IsRunning(paths)
                        ? "The agent is running for this OS user."
                        : "The agent is not running for this OS user.");
                }
                return Task.FromResult(status.Installed ? AgentExitCodes.Success : AgentExitCodes.Negative);
            }
        }
    }

    /// <summary>
    /// After an enrollment: starts the installed scheduled task of this OS user when no agent runs (a logout or a replaced enrollment stopped
    /// it; unlike systemd and launchd, the task does not start it again). Best effort: a portable agent or a failure changes nothing.
    /// </summary>
    internal static void StartAfterEnrollment(AgentContext context, AgentPaths paths)
    {
        if (paths.Portable && Factory is null) return;
        try
        {
            if (AgentBackground.IsRunning(paths)) return;
            var autostart = Factory?.Invoke(context) ?? new AgentAutostart(AutostartHost.ForCurrentProcess(context.Environment));
            if (autostart.StartStopped()) new AgentLog(paths.LogDirectory).Info("Started the background start of this OS user for the new enrollment.");
        }
        catch (Exception ex) when (ex is AgentException or IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The enrollment stands; the agent starts at the next sign-in.
        }
    }

    private static string Describe(AutostartStatus status) => status.Mechanism switch
    {
        "scheduled-task" => $"scheduled task \"{status.Name}\"",
        "launch-agent" => $"LaunchAgent {status.Location}",
        _ => $"systemd user unit {status.Location}",
    };

    private static bool Enrolled(AgentPaths paths) => File.Exists(paths.TokenFile) || File.Exists(paths.PendingEnrollmentFile);

    private static JsonObject Json(AutostartStatus status, AgentPaths paths, AgentAutostart autostart, string? result) => new()
    {
        ["result"] = result, ["scope"] = status.Scope, ["mechanism"] = status.Mechanism, ["name"] = status.Name, ["location"] = status.Location,
        ["installed"] = status.Installed, ["enabled"] = status.Enabled, ["executable"] = status.Executable, ["running"] = AgentBackground.IsRunning(paths),
        ["commands"] = new JsonArray([.. autostart.Calls.Select(c => (JsonNode)JsonValue.Create(c.ToString()))]),
    };
}
