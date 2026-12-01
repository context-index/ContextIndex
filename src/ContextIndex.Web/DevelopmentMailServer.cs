// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
#if DEBUG
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using ContextIndex.Modules.Notifications;

namespace ContextIndex.Web;

internal sealed class DevelopmentMailServer(MailDeliveryRoute route, IConfiguration configuration, ILogger<DevelopmentMailServer> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (route.Mode != "capture") return;
        logger.LogInformation("Development e-mail is routed to {Host}:{Port}. Open the inbox at {WebUrl}", route.CaptureHost, route.CapturePort, route.Inbox);
        if (!configuration.GetValue("ContextIndex:DevMail:AutoStart", false)) return;

        var smtpAddress = IPAddress.Parse(route.CaptureHost!);
        var inbox = route.Inbox!;
        var webAddress = inbox.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
            ? IPAddress.Loopback : IPAddress.Parse(inbox.DnsSafeHost);
        if (!PortAvailable(smtpAddress, route.CapturePort)) return;
        if (!PortAvailable(webAddress, inbox.Port) || inbox.Scheme != "http")
        {
            logger.LogWarning("MailDev cannot start its HTTP inbox at {WebUrl}. E-mail remains routed to local capture.", inbox);
            return;
        }

        var start = new ProcessStartInfo(OperatingSystem.IsWindows() ? "cmd.exe" : "npx")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = OperatingSystem.IsWindows(),
        };
        // A capture server must not inherit an outgoing relay from another MailDev installation.
        start.Environment.Remove("MAILDEV_AUTO_RELAY");
        start.Environment.Remove("MAILDEV_AUTO_RELAY_RULES");
        start.Environment.Remove("MAILDEV_OUTGOING_HOST");
        var arguments = new[] { "--yes", "maildev@2.2.1", "--ip", smtpAddress.ToString(),
            "--smtp", route.CapturePort.ToString(CultureInfo.InvariantCulture), "--web-ip", webAddress.ToString(),
            "--web", inbox.Port.ToString(CultureInfo.InvariantCulture) };
        using var job = OperatingSystem.IsWindows() ? new DevelopmentMailProcessJob() : null;
        if (OperatingSystem.IsWindows())
        {
            start.ArgumentList.Add("/d");
            start.ArgumentList.Add("/q");
        }
        else
        {
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
            if (OperatingSystem.IsWindows())
            {
                // Attach before npx can spawn node. Only parsed IP addresses and numeric ports enter this command.
                try
                {
                    job!.Attach(process);
                    await process.StandardInput.WriteLineAsync("npx.cmd " + string.Join(' ', arguments));
                }
                finally
                {
                    process.StandardInput.Close();
                }
            }
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            logger.LogWarning(ex, "Could not launch npx for MailDev. E-mail remains routed to local capture.");
            return;
        }
        try
        {
            await process.WaitForExitAsync(stoppingToken);
            logger.LogWarning("MailDev exited with code {ExitCode}. E-mail remains routed to local capture.", process.ExitCode);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (OperatingSystem.IsWindows()) job!.Dispose();
                else if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
                // The owned process exited between the check and shutdown.
            }
            await process.WaitForExitAsync(CancellationToken.None);
        }
    }

    private static bool PortAvailable(IPAddress address, int port)
    {
        using var listener = new TcpListener(address, port);
        try
        {
            listener.ExclusiveAddressUse = true;
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}
#endif
