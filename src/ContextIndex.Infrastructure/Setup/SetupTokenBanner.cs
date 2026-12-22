// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.Text;
using ContextIndex.Core.Diagnostics;
using ContextIndex.Modules.Identity;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Setup;

/// <summary>
/// Shows a first-run setup token where the operator looks: a framed banner on the console (coloured when the console is a terminal,
/// plain text when the output is redirected, e.g. journald, a log file or <c>docker logs</c>) and a warning in the log (journald, the
/// Windows Event Log). The token is never shown on a web page.
/// </summary>
public static class SetupTokenBanner
{
    /// <summary>
    /// The server's time of <paramref name="at"/> with its zone spelled out ("2026-12-10 09:30:00 UTC+00:00"): a server in a container
    /// usually runs on UTC while the reader's clock does not, so a bare time looks an hour or more off and the token seems expired.
    /// </summary>
    public static string ServerTime(DateTimeOffset at, string format = "yyyy-MM-dd HH:mm:ss")
    {
        var local = at.ToLocalTime();
        var offset = local.Offset;
        var zone = "UTC" + (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString(@"hh\:mm", CultureInfo.InvariantCulture);
        return local.ToString(format, CultureInfo.InvariantCulture) + " " + zone;
    }

    /// <summary>The banner text (without colours).</summary>
    public static IReadOnlyList<string> Lines(IssuedSetupToken token, string? setupUrl)
    {
        var minutes = Math.Max(1, (int)Math.Round((token.ExpiresAt - token.IssuedAt).TotalMinutes)).ToString(CultureInfo.InvariantCulture);
        var lines = new List<string>
        {
            "ContextIndex first-run setup",
            "",
            "Setup token:  " + token.Value,
            // The duration first: it does not depend on the time zone of the server or of the reader.
            $"Valid for:    {minutes} minutes (until {ServerTime(token.ExpiresAt)})",
        };
        if (!string.IsNullOrEmpty(setupUrl)) lines.Add("Setup page:   " + setupUrl);
        lines.Add("");
        lines.Add("Enter the token on the setup page. A new token: 'Request a new token'");
        lines.Add("on the setup page, or run: contextindex setup-token --new");
        return lines;
    }

    /// <summary>Writes the banner to <paramref name="console"/> (ANSI colours when <paramref name="colors"/>) and the log entry.</summary>
    public static void Show(IssuedSetupToken token, string? setupUrl, ILogger logger, TextWriter? console, bool colors)
    {
        logger.LogWarning("ContextIndex has no users yet. First-run setup token: {SetupToken} (valid until {ExpiresAt:u}). " +
                          "Open {SetupUrl} and enter the token. A new token: 'contextindex setup-token --new'.",
            token.Value, token.ExpiresAt, LogText.OneLine(setupUrl ?? "/account/setup"));
        if (console is null) return;
        try
        {
            console.Write(Render(Lines(token, setupUrl), colors));
            console.Flush();
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // No console (service): the log entry is enough.
        }
    }

    /// <summary>The framed banner; with colours the frame is yellow and the token bold.</summary>
    public static string Render(IReadOnlyList<string> lines, bool colors)
    {
        var width = lines.Max(l => l.Length) + 4;
        string Color(string text, string code) => colors ? $"\u001b[{code}m{text}\u001b[0m" : text;
        var border = "+" + new string('-', width - 2) + "+";
        var text = new StringBuilder();
        text.AppendLine();
        text.AppendLine(Color(border, "1;33"));
        foreach (var line in lines)
        {
            var padded = line.PadRight(width - 4);
            var content = line.StartsWith("Setup token:", StringComparison.Ordinal) ? Color(padded, "1;97;44")
                : line.StartsWith("ContextIndex first-run setup", StringComparison.Ordinal) ? Color(padded, "1") : padded;
            text.Append(Color("| ", "1;33")).Append(content).AppendLine(Color(" |", "1;33"));
        }
        text.AppendLine(Color(border, "1;33"));
        text.AppendLine();
        return text.ToString();
    }

    /// <summary>
    /// ANSI colours only for a terminal: not when the output is redirected (services, Docker without a TTY, files), not with <c>NO_COLOR</c>
    /// and not for <c>TERM=dumb</c>.
    /// </summary>
    public static bool ConsoleSupportsColors()
    {
        if (Console.IsOutputRedirected) return false;
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"))) return false;
        return !string.Equals(Environment.GetEnvironmentVariable("TERM"), "dumb", StringComparison.Ordinal);
    }
}
