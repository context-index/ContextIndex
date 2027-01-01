// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Infrastructure.Chat.Web.Searxng;
using ContextIndex.Infrastructure.Configuration;

namespace ContextIndex.Cli;

/// <summary>
/// <c>contextindex searxng install|status|uninstall</c>: the one-click, no-Docker replacement for "run your own SearXNG and paste its
/// URL into the chat settings" (docs/user-guide, "Set up a local SearXNG instance"). <c>install</c> downloads the pinned SearXNG source,
/// creates its virtual environment, installs its requirements and Granian (a Windows-, Linux- and macOS-compatible WSGI server used
/// instead of uWSGI, which has no Windows build) and writes a settings.yml with the JSON format enabled. The running instance itself is
/// started and supervised by the web host (<see cref="SearxngProcessSupervisor"/>), not by this command: after installing, turn on
/// "Managed by ContextIndex" next to the web search endpoint in the chat settings (Administration &gt; AI chat) and point it at the
/// printed URL.
/// </summary>
public static class SearxngCommands
{
    public const string Usage = """
        Usage: contextindex searxng install [--data <dir>] [--name <name>]
               contextindex searxng status [--data <dir>]
               contextindex searxng uninstall [--data <dir>]
          --data  the data directory whose installation this manages (default: this user's own, as the web host uses it interactively)
          --name  the instance name shown in SearXNG's own pages (default: "ContextIndex")
        Uses Python 3 from PATH (python3, python, or on Windows py -3) when one is found; otherwise downloads a matching Python build
        (python-build-standalone) so nothing needs to be preinstalled. Needs internet access to github.com once, to download the pinned
        source (and, without a usable Python, that build). Installs nothing globally: everything lives under the data directory's
        searxng/ folder; "uninstall" removes it.
        """;

    public static async Task<int> RunAsync(ParsedCommand parsed, CancellationToken cancellationToken)
    {
        var sub = parsed.Arguments.FirstOrDefault();
        if (sub is not ("install" or "status" or "uninstall")) return Fail(Usage);
        var dataDirectory = Path.GetFullPath(parsed.DataDirectory ?? DataPaths.DefaultDataDirectory());
        return sub switch
        {
            "install" => await InstallAsync(parsed, dataDirectory, cancellationToken),
            "uninstall" => Uninstall(dataDirectory),
            _ => Status(dataDirectory),
        };
    }

    private static async Task<int> InstallAsync(ParsedCommand parsed, string dataDirectory, CancellationToken cancellationToken)
    {
        var name = parsed.Value("name") is { Length: > 0 } n ? n : "ContextIndex";
        Console.WriteLine($"Installing SearXNG (commit {SearxngLocalInstance.PinnedCommit[..12]}…) into {SearxngLocalInstance.InstallDirectory(dataDirectory)}");
        using var client = new HttpClient();
        var installer = new SearxngInstaller(client);
        try
        {
            var installed = await installer.InstallAsync(dataDirectory, name, cancellationToken);
            var url = SearxngLocalInstance.EndpointUrl(installed.Port);
            Console.WriteLine($"Installed. Running on {url} once started.");
            Console.WriteLine("Next: Administration > AI chat > web search - set the endpoint to this URL and turn on \"Managed by ContextIndex\"; " +
                               "the web host starts and supervises it automatically while that setting and web search are both on.");
            if (OperatingSystem.IsWindows())
                Console.WriteLine("Windows note: SearXNG itself documents no native Windows install; this command works around its one confirmed " +
                                   "Windows-incompatible import (searx/valkeydb.py's unconditional 'import pwd') with a venv-local compatibility shim. " +
                                   "It has not been verified to cover every code path SearXNG may exercise on Windows beyond that one.");
            return 0;
        }
        catch (SearxngInstallException ex)
        {
            return Fail(ex.Message);
        }
    }

    private static int Status(string dataDirectory)
    {
        var installed = SearxngInstaller.GetStatus(dataDirectory);
        if (installed is null)
        {
            Console.WriteLine("SearXNG: not installed. Run: contextindex searxng install");
            return 4;
        }
        Console.WriteLine($"SearXNG: installed (commit {installed.Commit[..12]}…, installed {installed.InstalledAtUtc:u})");
        Console.WriteLine($"  endpoint: {SearxngLocalInstance.EndpointUrl(installed.Port)}");
        Console.WriteLine($"  files:    {SearxngLocalInstance.InstallDirectory(dataDirectory)}");
        Console.WriteLine("  Running and restarting it is done by the web host while web search is on with \"Managed by ContextIndex\" " +
                          "(Administration > AI chat); this command manages only the installed files.");
        return 0;
    }

    private static int Uninstall(string dataDirectory)
    {
        if (SearxngInstaller.GetStatus(dataDirectory) is null)
        {
            Console.WriteLine("No installed SearXNG instance to remove.");
            return 0;
        }
        SearxngInstaller.Uninstall(dataDirectory);
        Console.WriteLine($"Removed {SearxngLocalInstance.InstallDirectory(dataDirectory)}. Turn off \"Managed by ContextIndex\" in the chat settings " +
                          "if it was on; the web host otherwise logs that no installation is found.");
        return 0;
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine("error: " + message);
        return 2;
    }
}
