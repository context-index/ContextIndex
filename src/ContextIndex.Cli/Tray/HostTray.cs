// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text.RegularExpressions;
using ContextIndex.Agent.Autostart;

namespace ContextIndex.Cli.Tray;

/// <summary>
/// The definitions of <c>contextindex tray</c>, without side effects: the sign-in task (the client agent's Windows task template and
/// commands), its arguments, the addresses and the lines of the supervised web host's output.
/// </summary>
public static partial class HostTray
{
    /// <summary>The task of one user: this name with the user's SID.</summary>
    public const string TaskName = "ContextIndex Host";

    public const string DefaultUrl = "http://127.0.0.1:5184";

    private const string Description = "ContextIndex: starts the web host and its tray icon at sign-in (contextindex tray).";

    public static string TaskNameFor(string userSid) => $"{TaskName} ({AgentServiceDefinition.RequireSid(userSid)})";

    /// <summary>The arguments of the sign-in task: <c>tray</c> and the options given to <c>tray install</c>.</summary>
    public static IReadOnlyList<string> RunArguments(string? data, string? web, string? url)
    {
        var arguments = new List<string> { "tray" };
        if (data is not null) arguments.AddRange(["--data", Path.GetFullPath(data)]);
        if (web is not null) arguments.AddRange(["--web", Path.GetFullPath(web)]);
        if (url is not null) arguments.AddRange(["--url", ListenUrl(url)]);
        return arguments;
    }

    public static string RenderTask(string executable, string conhost, string userSid, IReadOnlyList<string> arguments) =>
        AgentServiceDefinition.RenderTask(AgentServiceDefinition.TaskTemplate(), executable, conhost, userSid, arguments, Description);

    /// <summary>The address to listen on, rebuilt from its checked parts (<c>http://127.0.0.1:5184</c>, <c>http://0.0.0.0:5184</c>).</summary>
    public static string ListenUrl(string value)
    {
        var match = Address().Match(value.Trim());
        if (match.Success && int.TryParse(match.Groups["port"].Value, System.Globalization.CultureInfo.InvariantCulture, out var port) && port is > 0 and <= 65535)
        {
            var scheme = match.Groups["scheme"].Value.Equals("https", StringComparison.OrdinalIgnoreCase) ? "https" : "http";
            return $"{scheme}://{match.Groups["host"].Value}:{port}";
        }
        throw new ArgumentException($"'{value}' is not an address like http://127.0.0.1:5184.");
    }

    /// <summary>The address this computer reaches a listening address at (a wildcard becomes 127.0.0.1), or null when it is none.</summary>
    public static string? LocalUrl(string? listen)
    {
        if (listen is null) return null;
        try
        {
            return ListenUrl(listen).Replace("://0.0.0.0:", "://127.0.0.1:", StringComparison.Ordinal).Replace("://[::]:", "://127.0.0.1:", StringComparison.Ordinal)
                .Replace("://+:", "://127.0.0.1:", StringComparison.Ordinal).Replace("://*:", "://127.0.0.1:", StringComparison.Ordinal);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The address of the web host's "Now listening on:" line, or null.</summary>
    public static string? ListeningAddress(string line)
    {
        var at = line.IndexOf("Now listening on: ", StringComparison.Ordinal);
        return at < 0 ? null : LocalUrl(line[(at + "Now listening on: ".Length)..].Trim());
    }

    /// <summary>The first-run setup token in a line of the web host's output (its banner or log entry), or null.</summary>
    public static string? SetupToken(string line) =>
        line.Contains("setup token", StringComparison.OrdinalIgnoreCase) && Token().Match(line) is { Success: true } match ? match.Value : null;

    /// <summary>The line without setup tokens, for the tray's log file.</summary>
    public static string Redact(string line) => Token().Replace(line, "*****");

    [GeneratedRegex(@"^(?<scheme>https?)://(?<host>[A-Za-z0-9.-]{1,253}|\[[0-9A-Fa-f:]{2,45}\]|\+|\*):(?<port>[0-9]{1,5})/?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Address();

    [GeneratedRegex(@"(?<![0-9A-Z])[0-9A-Z]{5}(?:-[0-9A-Z]{5}){3}(?![0-9A-Z])", RegexOptions.CultureInvariant)]
    private static partial Regex Token();
}
