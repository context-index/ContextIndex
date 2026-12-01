// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web;

/// <summary>
/// The ContextIndex CLI of this installation, for the commands that the Integrations &amp; MCP page shows (the stdio MCP server is the
/// CLI's <c>mcp</c> command). Checked next to the web host, in its <c>cli/</c> subfolder and in the <c>cli/</c> folder beside it (the
/// release archive: <c>web/</c> and <c>cli/</c> side by side). Without a bundled CLI (the CLI installed as a .NET tool, the container
/// image's wrapper script, a source checkout) the command is <c>contextindex</c> from the PATH.
/// </summary>
public static class CliLocator
{
    /// <summary>The command name of the CLI on the PATH (the .NET tool's command, the container image's wrapper).</summary>
    public const string PathCommand = "contextindex";

    /// <summary>The CLI executable's file name on this operating system.</summary>
    public static string ExecutableName(bool windows) => windows ? "contextindex.exe" : "contextindex";

    /// <summary>The full path of the CLI installed together with the web host in <paramref name="hostDirectory"/>, or null.</summary>
    public static string? FindBundled(string hostDirectory, bool windows)
    {
        var name = ExecutableName(windows);
        foreach (var candidate in new[] { Path.Combine(hostDirectory, name), Path.Combine(hostDirectory, "cli", name), Path.Combine(hostDirectory, "..", "cli", name) })
        {
            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
        }
        return null;
    }

    /// <summary>The command that starts the CLI: the bundled executable, else <see cref="PathCommand"/>.</summary>
    public static string Command(string hostDirectory, bool windows) => FindBundled(hostDirectory, windows) ?? PathCommand;
}

/// <summary>Where the web host is installed (its directory and operating system); tests register their own.</summary>
public sealed record CliInstallation(string HostDirectory, bool Windows)
{
    /// <summary>This process: the web host's directory and operating system.</summary>
    public static CliInstallation Current { get; } = new(AppContext.BaseDirectory, OperatingSystem.IsWindows());

    /// <summary>The bundled CLI (full path), or null when the commands use <see cref="CliLocator.PathCommand"/>.</summary>
    public string? Bundled => CliLocator.FindBundled(HostDirectory, Windows);
}
