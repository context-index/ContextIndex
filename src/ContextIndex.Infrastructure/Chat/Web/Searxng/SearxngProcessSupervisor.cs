// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Chat;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Chat.Web.Searxng;

/// <summary>
/// Starts and supervises the locally installed SearXNG instance as a child process of the ContextIndex web host - the same pattern as
/// the product's other local helper processes (no second Windows service, systemd unit or launchd daemon is registered for it: this
/// process lives and dies with the host, which is already installed as a service by <c>contextindex service install</c> when the
/// administrator wants it to survive a reboot). Runs only while <see cref="WebSearchSettings.Enabled"/>,
/// <see cref="WebSearchSettings.Provider"/> is <see cref="WebSearchProviders.Searxng"/> and <see cref="WebSearchSettings.LocalManaged"/>
/// are all true and <c>contextindex searxng install</c> has run; otherwise it does nothing (checked every <see cref="PollInterval"/>, the
/// same way <see cref="ContextIndex.Infrastructure.Chat.ChatRuntimeMaintenanceService"/> polls the chat settings).
/// </summary>
public sealed class SearxngProcessSupervisor(IChatSettingsStore settings, IDataPaths paths, ILogger<SearxngProcessSupervisor> logger, TimeProvider? time = null)
    : BackgroundService
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);
    /// <summary>A crashing process is restarted no more often than this (the same backoff shape as <see cref="ContextIndex.Infrastructure.Hosting.ServiceDefinition"/>'s Windows recovery actions).</summary>
    public static readonly TimeSpan RestartBackoff = TimeSpan.FromSeconds(10);

    private Process? process;
    private DateTimeOffset lastStartAttempt = DateTimeOffset.MinValue;

    /// <summary>The process id while running, for diagnostics and tests; null while stopped.</summary>
    public int? RunningProcessId => process is { HasExited: false } p ? p.Id : null;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval, time ?? TimeProvider.System);
        try
        {
            do
            {
                try
                {
                    await ReconcileAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException)
                {
                    logger.LogWarning(ex, "Supervising the local SearXNG instance failed; it is checked again in {Seconds} s", PollInterval.TotalSeconds);
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            Stop();
        }
    }

    private async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        var wanted = current is { Enabled: true, WebSearch.Enabled: true, WebSearch.Provider: WebSearchProviders.Searxng, WebSearch.LocalManaged: true };
        if (!wanted)
        {
            Stop();
            return;
        }
        if (process is { HasExited: false }) return; // already running
        var installed = SearxngInstaller.GetStatus(paths.DataDirectory);
        if (installed is null)
        {
            logger.LogWarning("Web search is set to a locally managed SearXNG instance, but none is installed; run 'contextindex searxng install' first.");
            return;
        }
        var now = time?.GetUtcNow() ?? DateTimeOffset.UtcNow;
        if (now - lastStartAttempt < RestartBackoff) return;
        lastStartAttempt = now;
        Start(installed.Port);
    }

    private void Start(int port)
    {
        var dataDirectory = paths.DataDirectory;
        var command = SearxngLocalInstance.RunCommand(dataDirectory, port);
        var start = new ProcessStartInfo(command[0])
        {
            WorkingDirectory = SearxngLocalInstance.SourceDirectory(dataDirectory), UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        foreach (var argument in command.Skip(1)) start.ArgumentList.Add(argument);
        foreach (var (key, value) in SearxngLocalInstance.RunEnvironment(dataDirectory)) start.Environment[key] = value;
        try
        {
            process = Process.Start(start);
            if (process is null) return;
            // The log is small and rotated by overwrite (install-time setup output, not a growing audit trail): one file is enough.
            LogOutputAsync(process, SearxngLocalInstance.LogFilePath(dataDirectory));
            logger.LogInformation("Started the local SearXNG instance on 127.0.0.1:{Port} (pid {Pid})", port, process.Id);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            logger.LogError(ex, "The local SearXNG instance could not be started");
        }
    }

    private static async void LogOutputAsync(Process started, string logFile)
    {
        try
        {
            await using var file = new FileStream(logFile, FileMode.Create, FileAccess.Write, FileShare.Read);
            await using var writer = new StreamWriter(file) { AutoFlush = true };
            var stdout = started.StandardOutput.BaseStream;
            var stderr = started.StandardError.BaseStream;
            await Task.WhenAll(CopyAsync(stdout, writer), CopyAsync(stderr, writer));
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // The process was stopped while its output was still being copied.
        }

        static async Task CopyAsync(Stream source, StreamWriter writer)
        {
            using var reader = new StreamReader(source);
            char[] buffer = new char[4096];
            int read;
            while ((read = await reader.ReadAsync(buffer)) > 0) await writer.WriteAsync(buffer, 0, read);
        }
    }

    private void Stop()
    {
        if (process is null) return;
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Already exited between the check and Kill.
        }
        finally
        {
            process.Dispose();
            process = null;
        }
    }

    public override void Dispose()
    {
        Stop();
        base.Dispose();
    }
}
