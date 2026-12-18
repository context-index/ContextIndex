// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using ContextIndex.Agent.Protocol;
using ContextIndex.Agent.Security;
using ContextIndex.Agent.Sync;

namespace ContextIndex.Agent.Cli;

/// <summary>
/// <c>contextindex-agent run --background</c>, what the background start (Scheduled Task, LaunchAgent, systemd user unit) runs: the
/// <c>run</c> loop without console output that never ends by itself, so the service manager has nothing to restart. While this OS user has
/// not enrolled the computer it waits for an enrollment (and completes a pending installer enrollment once the server answers); after the
/// server refused the device it waits for a new enrollment and tries the old token again after an hour (a disabled owner may be enabled
/// again). A second start for the same user ends at once: the first holds the run lock.
/// </summary>
internal static class AgentBackground
{
    /// <summary>How long the loop waits before it looks for an enrollment again.</summary>
    internal static TimeSpan IdlePoll { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>How long a refused token is left alone before it is tried again.</summary>
    internal static TimeSpan RefusedRetry { get; set; } = TimeSpan.FromHours(1);

    /// <summary>How long the loop waits after an error that is neither a network problem nor a refusal (an unreadable token, an outdated agent).</summary>
    internal static TimeSpan ErrorRetry { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Takes the run lock of this OS user, or null when another <c>run</c> holds it. The holder's process id goes to <c>run.pid</c> (the lock
    /// file itself cannot be read while it is held), so <see cref="Stop"/> finds it.
    /// </summary>
    public static FileStream? TryLock(AgentPaths paths)
    {
        paths.EnsureStateDirectory();
        FileStream gate;
        try
        {
            gate = new FileStream(paths.RunLockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
        try
        {
            File.WriteAllText(PidFile(paths), Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Without it the agent still runs; only Stop cannot find it.
        }
        return gate;
    }

    private static string PidFile(AgentPaths paths) => Path.Combine(paths.StateDirectory, "run.pid");

    /// <summary>
    /// Stops the agent that runs for this OS user in another process (the background start or a <c>run</c> in a terminal) and waits until
    /// it released the run lock: <c>logout</c> deletes the state it holds open, and on Windows ending the scheduled task ends only the
    /// console host around it. False when none runs (or it cannot be stopped: another program reuses the process id, another user's process).
    /// </summary>
    public static bool Stop(AgentPaths paths, TimeSpan timeout)
    {
        if (!IsRunning(paths)) return false;
        int pid;
        try
        {
            if (!int.TryParse(File.ReadAllText(PidFile(paths)).Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out pid)
                || pid == Environment.ProcessId) return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!string.Equals(process.ProcessName, "contextindex-agent", StringComparison.OrdinalIgnoreCase)) return false;
            process.Kill(entireProcessTree: true);
            process.WaitForExit(timeout);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return false;
        }
        var deadline = DateTime.UtcNow + timeout;
        while (IsRunning(paths) && DateTime.UtcNow < deadline) Thread.Sleep(100);
        return !IsRunning(paths);
    }

    /// <summary>Whether a <c>run</c> of this OS user holds the run lock (the agent is running).</summary>
    public static bool IsRunning(AgentPaths paths)
    {
        if (!File.Exists(paths.RunLockFile)) return false;
        try
        {
            using var probe = new FileStream(paths.RunLockFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static async Task<int> RunAsync(AgentContext context)
    {
        var paths = AgentPaths.ForCurrentUser(context.Environment);
        using var gate = TryLock(paths);
        if (gate is null)
        {
            new AgentLog(paths.LogDirectory).Info("The agent already runs for this OS user; this background start ends.");
            return AgentExitCodes.Success;
        }
        Tray.TrayCommand.StartBeside(context, paths);
        var cancellationToken = context.CancellationToken;
        var pending = PendingEnrollmentStore.ForCurrentUser(paths);
        string? refusedToken = null;
        var refusedAt = DateTimeOffset.MinValue;
        var announced = "";
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var wait = IdlePoll;
                using (var workspace = context.CreateWorkspace())
                {
                    void Announce(string message, bool warn = false)
                    {
                        if (message == announced) return;
                        announced = message;
                        if (warn) workspace.Log.Warn(message);
                        else workspace.Log.Info(message);
                    }
                    try
                    {
                        var token = workspace.Tokens.Read();
                        if (token is null || workspace.EnrolledServer is null)
                        {
                            if (pending.Read() is { } enrollment)
                            {
                                try
                                {
                                    await AgentCommands.EnrollCoreAsync(workspace, new Uri(enrollment.Server), enrollment.Code,
                                        enrollment.DeviceName ?? workspace.Settings.Settings.DeviceName ?? Environment.MachineName, cancellationToken);
                                    Announce("The pending installer enrollment is complete.");
                                    continue;
                                }
                                catch (AgentApiException ex) when (ex.IsTransient)
                                {
                                    Announce($"The enrollment is pending: {ex.Message} The agent tries again.", warn: true);
                                }
                                catch (AgentException ex)
                                {
                                    pending.Delete();
                                    workspace.Log.Error($"The pending enrollment failed: {ex.Message}");
                                }
                            }
                            else Announce("This computer is not enrolled for this OS user; the agent waits for 'contextindex-agent enroll'.");
                        }
                        else if (token == refusedToken && DateTimeOffset.UtcNow - refusedAt < RefusedRetry)
                        {
                            // Refused recently: wait for a new enrollment (a new token) or the retry time.
                        }
                        else
                        {
                            announced = "";
                            int exit;
                            using (var api = workspace.CreateClient())
                            {
                                var engine = new SyncEngine(workspace, api) { Background = true };
                                using var runner = new AgentRunner(workspace, engine);
                                exit = await runner.RunAsync(cancellationToken);
                            }
                            if (exit != AgentExitCodes.Forbidden) return exit;
                            refusedToken = token;
                            refusedAt = DateTimeOffset.UtcNow;
                            Announce("The server refused this device (revoked, or the owner is disabled or not allowed). The agent waits for a new " +
                                     "enrollment ('contextindex-agent enroll --force') and tries again in an hour.", warn: true);
                        }
                    }
                    catch (AgentException ex)
                    {
                        Announce(ex.Message + $" The agent tries again in {ErrorRetry.TotalMinutes:0} minutes.", warn: true);
                        wait = ErrorRetry;
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
                    {
                        // A local file or the state database is busy or unreadable (another command writes it): the background start must not
                        // end over it, nothing would start it again before the next sign-in.
                        Announce(ex.Message + $" The agent tries again in {ErrorRetry.TotalMinutes:0} minutes.", warn: true);
                        wait = ErrorRetry;
                    }
                }
                await Task.Delay(wait, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        return AgentExitCodes.Success;
    }
}
