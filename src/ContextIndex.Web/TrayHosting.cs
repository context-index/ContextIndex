// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Usage;
using ContextIndex.Infrastructure.Hosting;

namespace ContextIndex.Web;

/// <summary>
/// The web host started by <c>contextindex tray</c>: it stops when the tray asks for it (<see cref="HostStopSignal"/>), and it records the
/// start and the stop in the audit log (the tray itself opens no database) and counts the meter <c>feature:host.tray</c>.
/// </summary>
internal static class TrayHosting
{
    public static async Task AttachAsync(WebApplication app)
    {
        if (!OperatingSystem.IsWindows() || HostStopSignal.Parse(Environment.GetEnvironmentVariable(HostStopSignal.EnvironmentVariable)) is not { } name)
            return;
        app.Services.GetRequiredService<FeatureUsageCounters>().Count(FeatureUsageKeys.Feature, "host.tray");
        await AuditAsync(app.Services, "host.tray-started", "the web host was started by the tray icon (contextindex tray); channel=system");
        var registration = HostStopSignal.Register(name, () =>
        {
            try
            {
                AuditAsync(app.Services, "host.tray-stopped", "a stop was requested from the tray icon; channel=system").GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                app.Logger.LogError(ex, "The stop requested by the tray icon could not be recorded in the audit log");
            }
            app.Lifetime.StopApplication();
        });
        app.Lifetime.ApplicationStopped.Register(registration.Dispose);
    }

    private static async Task AuditAsync(IServiceProvider services, string action, string details)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAuditLog>().WriteAsync(new AuditEvent { Actor = "system", Action = action, Details = details });
    }
}
