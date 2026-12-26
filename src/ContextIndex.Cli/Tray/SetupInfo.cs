// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.Runtime.Versioning;
using ContextIndex.Agent.Tray;
using ContextIndex.Infrastructure.Hosting;

namespace ContextIndex.Cli.Tray;

/// <summary>
/// The setup token and the setup page after an installation: the service logs the token as a warning, so it is read from the Windows event
/// log (source ContextIndex) and shown in a window with copy buttons (the MSI starts it when the installation is finished), or printed.
/// </summary>
public static class SetupInfo
{
    public const string Where = "Event Viewer > Windows Logs > Application, source ContextIndex";
    public const string NewTokenCommand = "contextindex setup-token --new --data \"%ProgramData%\\ContextIndex\"";

    /// <summary>Only entries of the last minutes: an older installation's token is no longer the one the server accepts.</summary>
    private const int MaxAgeMilliseconds = 10 * 60 * 1000;

    /// <summary>Calls <paramref name="read"/> every half second until it finds a token or <paramref name="wait"/> has passed.</summary>
    public static async Task<string?> PollAsync(Func<string?> read, TimeSpan wait, Func<TimeSpan, Task>? delay = null)
    {
        var step = TimeSpan.FromMilliseconds(500);
        for (var waited = TimeSpan.Zero; ; waited += step)
        {
            if (read() is { } token) return token;
            if (waited >= wait) return null;
            await (delay ?? Task.Delay)(step);
        }
    }

    /// <summary>The newest setup token the service logged, or null (none, or the log cannot be read).</summary>
    [SupportedOSPlatform("windows")]
    public static string? ReadEventLog()
    {
        var query = new EventLogQuery(ServiceDefinition.EventLogName, PathType.LogName,
            string.Create(CultureInfo.InvariantCulture,
                $"*[System[Provider[@Name='{ServiceDefinition.EventLogSource}'] and TimeCreated[timediff(@SystemTime) <= {MaxAgeMilliseconds}]]]"))
        {
            ReverseDirection = true,
        };
        try
        {
            using var reader = new EventLogReader(query);
            while (reader.ReadEvent() is { } entry)
                using (entry)
                    foreach (var property in entry.Properties)
                        foreach (var line in (property.Value?.ToString() ?? "").Split('\n'))
                            if (HostTray.SetupToken(line) is { } token)
                                return token;
        }
        catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException or InvalidOperationException)
        {
            // Not readable for this user: the window says where to look.
        }
        return null;
    }

    public static ValueWindowContent Window(HostTrayStrings strings, string? token, string url, Action open) => token is null
        ? new ValueWindowContent(strings["noTokenTitle"], strings["noTokenMessage"],
            [
                new ValueWindowRow(strings["urlLabel"], url + "/account/setup", strings["copyAddress"]),
                new ValueWindowRow(strings["whereLabel"], Where, strings["copy"]),
                new ValueWindowRow(strings["commandLabel"], NewTokenCommand, strings["copy"]),
            ], strings["close"], strings.RightToLeft, strings["openSetup"], open)
        : new ValueWindowContent(strings["setupTitle"], strings["setupMessage"],
            [
                new ValueWindowRow(strings["tokenLabel"], token, strings["copyToken"]),
                new ValueWindowRow(strings["urlLabel"], url + "/account/setup", strings["copyAddress"]),
            ], strings["close"], strings.RightToLeft, strings["openSetup"], open, strings["tokenNote"]);
}
