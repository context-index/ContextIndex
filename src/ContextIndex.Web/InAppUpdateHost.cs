// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Updates.Install;
using Microsoft.Extensions.Hosting.Systemd;

namespace ContextIndex.Web;

/// <summary>
/// The web host's part of an in-app installation (<see cref="InAppUpdateService"/>): which service manager restarts the process, and the
/// stop after which <c>Program</c> switches to the new version. Like <see cref="HostRestart"/>, hosts that <c>Program</c> did not start
/// (integration and browser tests) only record the request and keep running.
/// </summary>
public sealed class InAppUpdateHost(IHostApplicationLifetime lifetime, IServiceProvider services, ILogger<InAppUpdateHost> logger) : IInAppUpdateHost
{
    /// <summary>Set by <c>Program</c>: true when stopping the host ends this process.</summary>
    public bool StopsHost { get; set; }

    /// <summary>An installation asked the host to stop.</summary>
    public bool Requested { get; private set; }

    public UpdateServiceManager ServiceManager => ServiceHosting.Current(services) switch
    {
        Infrastructure.Hosting.ServiceManager.WindowsService => UpdateServiceManager.WindowsService,
        Infrastructure.Hosting.ServiceManager.Systemd => UpdateServiceManager.Systemd,
        _ => RunsUnderLaunchd() ? UpdateServiceManager.Launchd : UpdateServiceManager.None,
    };

    public void RequestStop(string reason)
    {
        if (Requested) return;
        Requested = true;
        logger.LogWarning("Stopping ContextIndex: {Reason}", reason);
        if (!StopsHost) return;
        if (ServiceHosting.Current(services) != Infrastructure.Hosting.ServiceManager.None) ServiceHosting.PrepareRestart(services);
        _ = Task.Run(async () =>
        {
            await Task.Delay(HostRestart.Delay);
            lifetime.StopApplication();
        });
    }

    /// <summary>The service manager before the host exists (the first steps of <c>Program</c>).</summary>
    public static UpdateServiceManager DetectBeforeHost() =>
        ServiceHosting.RunsAsWindowsService() ? UpdateServiceManager.WindowsService
        : SystemdHelpers.IsSystemdService() ? UpdateServiceManager.Systemd
        : RunsUnderLaunchd() ? UpdateServiceManager.Launchd : UpdateServiceManager.None;

    /// <summary>launchd sets XPC_SERVICE_NAME to the job's label (a terminal session has "0").</summary>
    private static bool RunsUnderLaunchd() =>
        OperatingSystem.IsMacOS() && Environment.GetEnvironmentVariable("XPC_SERVICE_NAME") is { Length: > 0 } label && label != "0";
}
