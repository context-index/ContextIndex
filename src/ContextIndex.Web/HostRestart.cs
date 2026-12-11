// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Web;

/// <summary>
/// Restarts the web host inside the same process (<c>Program</c> builds a new host when the old one stopped for a restart).
/// Used by the first-run setup after a database was chosen: the management database is selected before the service
/// container is built, so the new database is only used by a new host. The current request is answered first.
/// Under a service manager (Windows service, systemd) the process ends instead and the service manager starts a new one: the
/// service lifetime belongs to the process, a second host cannot report to it.
/// </summary>
public sealed class HostRestart(IHostApplicationLifetime lifetime, ILogger<HostRestart> logger, IServiceProvider services)
{
    private readonly TaskCompletionSource requested = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>How long the host keeps serving after a restart was requested (the response that announced it is sent first).</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);

    /// <summary>Identifies this host (a new one after a restart in the same process): the setup's restarting page waits until it changes.</summary>
    public string BootId { get; } = Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(8));

    /// <summary>A restart was requested: <c>Program</c> starts a new host after this one stopped.</summary>
    public bool Requested => requested.Task.IsCompleted;

    /// <summary>
    /// The restart ends the process (exit code <see cref="Infrastructure.Hosting.ServiceDefinition.RestartExitCode"/>) and the
    /// service manager starts it again, instead of a new host in the same process.
    /// </summary>
    public bool ExitsProcess { get; private set; }

    /// <summary>Completes when a restart is requested (tests restart their own host).</summary>
    public Task WhenRequested => requested.Task;

    /// <summary>
    /// Set by <c>Program</c>. False in hosts it does not start (integration and browser tests): the request is recorded but the
    /// host keeps running, and the test restarts it.
    /// </summary>
    public bool StopsHost { get; set; }

    public void Request(string reason)
    {
        if (!requested.TrySetResult()) return;
        logger.LogWarning("Restarting ContextIndex: {Reason}", reason);
        if (!StopsHost) return;
        if (ServiceHosting.Current(services) is var manager and not Infrastructure.Hosting.ServiceManager.None)
        {
            ExitsProcess = true;
            ServiceHosting.PrepareRestart(services);
            logger.LogWarning("ContextIndex runs as a {ServiceManager} service: the process ends with exit code {ExitCode} and the service manager starts it " +
                              "again (Windows: the service's recovery actions; systemd: Restart=on-failure)", manager, Infrastructure.Hosting.ServiceDefinition.RestartExitCode);
        }
        _ = Task.Run(async () =>
        {
            await Task.Delay(Delay);
            lifetime.StopApplication();
        });
    }
}
