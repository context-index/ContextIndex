// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Hosting;
using Microsoft.Extensions.Hosting.Systemd;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Logging.EventLog;

namespace ContextIndex.Web;

/// <summary>
/// Native service hosting (docs/DEPLOYMENT.md, "Running as a service"). As a Windows service the host reports its state to the
/// Service Control Manager, stops gracefully on a stop request and logs to the Event Log (source "ContextIndex") in addition to the
/// other providers; under systemd it reports readiness and shutdown (<c>Type=notify</c>) and writes journald-friendly console logs.
/// Both lifetimes detect their service manager themselves: console runs, Docker, launchd and test hosts keep the console lifetime.
/// </summary>
internal static class ServiceHosting
{
    /// <summary>The Service Control Manager started this process (checked before the builder exists: it decides the content root).</summary>
    [System.Runtime.Versioning.SupportedOSPlatformGuard("windows")]
    public static bool RunsAsWindowsService() => OperatingSystem.IsWindows() && WindowsServiceHelpers.IsWindowsService();

    public static void AddServiceLifetimes(WebApplicationBuilder builder)
    {
        // Both are no-ops unless their service manager started the process.
        builder.Services.AddWindowsService(o => o.ServiceName = ServiceDefinition.ServiceName);
        builder.Services.AddSystemd();
        // The Event Log source registered by `contextindex service install` (the framework default is the application name).
        if (RunsAsWindowsService()) builder.Services.Configure<EventLogSettings>(UseServiceEventSource);
    }

    /// <summary>The console logger used before the host exists writes the journal's format under systemd too.</summary>
    public static void ConfigureStartupConsole(ConsoleLoggerOptions options)
    {
        if (SystemdHelpers.IsSystemdService()) options.FormatterName = ConsoleFormatterNames.Systemd;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void UseServiceEventSource(EventLogSettings settings)
    {
        settings.SourceName = ServiceDefinition.EventLogSource;
        settings.LogName = ServiceDefinition.EventLogName;
    }

    /// <summary>The service manager whose lifetime the host uses (none for the console lifetime).</summary>
    public static ServiceManager Current(IServiceProvider services) => services.GetService<IHostLifetime>() switch
    {
        WindowsServiceLifetime when OperatingSystem.IsWindows() => ServiceManager.WindowsService,
        SystemdLifetime => ServiceManager.Systemd,
        _ => ServiceManager.None,
    };

    /// <summary>
    /// Prepares a stop that the service manager answers with a new process: a Windows service reports the stop with the error exit
    /// code <see cref="ServiceDefinition.RestartExitCode"/>, so its recovery actions (with failure actions on non-crash failures, as
    /// <c>contextindex service install</c> configures them) start it again; under systemd the process exit code is enough
    /// (<c>Restart=on-failure</c>).
    /// </summary>
    public static void PrepareRestart(IServiceProvider services)
    {
        if (OperatingSystem.IsWindows() && services.GetService<IHostLifetime>() is WindowsServiceLifetime service)
            service.ExitCode = ServiceDefinition.RestartExitCode;
        Environment.ExitCode = ServiceDefinition.RestartExitCode;
    }
}

/// <summary>How the data directory was chosen, recorded before the database is created (for the service's data-directory notice).</summary>
internal sealed record DataDirectoryOrigin(bool Configured, bool InstallationExisted);
