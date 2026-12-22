// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Agent.Cli;

/// <summary>Every command of <c>contextindex-agent</c> (phases 1 and 2 of the client agent plan).</summary>
public static class AgentCatalog
{
    private const string Base = "/api/agent/v1";

    private static readonly AgentOption ProxyOverride =
        AgentOption.Text("proxy", "url", "Use this HTTP proxy for this run instead of the configured one (default: the system proxy).");

    private static readonly AgentOption CertificateOverride =
        AgentOption.Text("extra-root-certificate", "file", "Trust this PEM or DER root certificate for this run in addition to the system's.");

    public static IReadOnlyList<AgentCommand> All { get; } =
    [
        new("enroll", "[server]",
            "Connect this computer to a ContextIndex server: approve it in the browser, or use a one-time enrollment code from the dashboard.",
            [
                AgentOption.Text("code", "code", "The enrollment code (also read from standard input or CONTEXTINDEX_AGENT_ENROLL_CODE); it is never stored."),
                AgentOption.Flag("browser", "Connect by approving this computer in the browser (the default at a terminal when no code is given)."),
                AgentOption.Flag("no-open", "With the browser approval: only print the address and the code, do not open the browser."),
                AgentOption.Text("name", "name", "The device name shown in the dashboard (default: the computer name)."),
                AgentOption.Flag("force", "Replace an existing enrollment: the old device is logged out and the list of synced folders is cleared."),
                AgentOption.Flag("installer", "Used by installers: keep an existing enrollment, and when the server cannot be reached, enroll later when the agent starts."),
                AgentOption.Text("link", "url", "A contextindex-agent://connect link with the server and the code (the Windows installer registers the link type); asks before connecting."),
                ProxyOverride, CertificateOverride,
            ],
            $"POST {Base}/enroll, POST {Base}/connect, POST {Base}/connect/poll, POST {Base}/hello", ["agent.device-enrolled", "agent.enrollment-failed"],
            AgentCommands.EnrollAsync,
            Details: "Without a code (or with --browser) the agent shows a short code and opens the connect page of the dashboard: sign in as usual " +
                     "(single sign-on, passkey, two-step verification), compare the code and approve; the agent then receives its device token. " +
                     "With input redirected and no --browser, the code is read from standard input. " +
                     "The server address needs HTTPS (plain HTTP only on this computer's loopback address); without it the configured server is used. " +
                     "The device token goes to the protected store of this OS user (DPAPI on Windows, a file only the owner can read elsewhere)."),
        new("status", "",
            "Show the server, account, device, synced folders, pending changes, skipped files, storage and index state.",
            [ProxyOverride, CertificateOverride],
            $"POST {Base}/hello, GET {Base}/sources/{{id}}/status", ["agent.token-rotated"], AgentCommands.StatusAsync,
            Details: "Without a connection to the server it shows what this computer knows and exits with code 3."),
        new("list", "",
            "List the synced folders of this computer without contacting the server.",
            [], null, [], AgentCommands.ListAsync),
        new("add", "<dir>",
            "Sync a local folder: the server creates a personal project for it that only you can read.",
            [
                AgentOption.Text("project", "name|id", "The name of the new personal project, or the id (u-…) of one of yours to add the folder to (default: a new project named after the folder)."),
                AgentOption.Text("kind", "code|documentation|mixed", "The file selection to use until the server has detected the folder's kind (default: mixed)."),
                AgentOption.Text("takeover", "source-id", "Take over a folder that another of your devices syncs; that device stops syncing it."),
                ProxyOverride, CertificateOverride,
            ],
            $"POST {Base}/sources, POST {Base}/sources/{{id}}/takeover", ["agent.source-added", "agent.source-taken-over"], AgentCommands.AddAsync,
            Details: "Only the folder's name, a random id and the Git remote without credentials leave the computer, never the local path. " +
                     "Run sync or run afterwards to upload the files."),
        new("remove", "<dir>",
            "Stop syncing a folder; the server copy is kept unless --delete-server-copy is given.",
            [AgentOption.Flag("delete-server-copy", "Also delete the folder's server copy and its personal project."), ProxyOverride, CertificateOverride],
            $"DELETE {Base}/sources/{{id}}", ["agent.source-removed"], AgentCommands.RemoveAsync, Confirm: true),
        new("sync", "[dir]",
            "Upload the changes of every synced folder (or of one) once and exit.",
            [AgentOption.Flag("full", "Send the complete list of files instead of the changes (repairs a diverged state; only content the server lacks is uploaded)."),
             ProxyOverride, CertificateOverride],
            $"POST {Base}/hello, POST {Base}/sources/{{id}}/sessions, PUT {Base}/sessions/{{id}}/manifest, PUT {Base}/sessions/{{id}}/changes, " +
            $"POST {Base}/blobs/packs, POST {Base}/blobs/uploads, POST {Base}/sessions/{{id}}/commit",
            ["agent.sync-started", "agent.sync-committed"], AgentCommands.SyncAsync,
            Details: "Files are selected with the server's rules (.gitignore, exclusions, extensions, size limit); files with secret-like values, cloud " +
                     "placeholders and locked files are skipped and reported. Unchanged content is never uploaded twice."),
        new("run", "",
            "Run in the foreground: watch the synced folders, sync changes after they settle, rescan periodically and send a heartbeat; stop with Ctrl+C.",
            [
                AgentOption.Flag("background", "Used by the background start: write to the log only, wait for an enrollment instead of ending, and keep running after the device was refused."),
                ProxyOverride, CertificateOverride,
            ],
            $"POST {Base}/hello, the sync endpoints", ["agent.sync-started", "agent.sync-committed"], AgentCommands.RunAsync,
            Details: "While the server is unreachable changes are kept and sent later; retries back off up to 15 minutes. The command ends with exit code 4 " +
                     "when the device is revoked. Only one run per OS user: with --background a second start ends at once."),
        new("pause", "[dir]",
            "Pause syncing of every synced folder (or of one); changes are picked up after resume.",
            [], null, [], AgentCommands.PauseAsync),
        new("resume", "[dir]",
            "Resume syncing of paused folders.",
            [], null, [], AgentCommands.ResumeAsync),
        new("tray", "",
            "Show the status icon of the agent in the notification area, menu bar or panel of this desktop.",
            [],
            null, [], Tray.TrayCommand.RunAsync,
            Details: "The menu shows the server, account, synced folders, waiting changes and the last sync, and offers connect (the browser approval), " +
                     "pause and resume, open the dashboard and hide the icon. 'run --background' starts it on a desktop by itself; " +
                     "CONTEXTINDEX_AGENT_TRAY=0 turns it off. Without a desktop it ends with exit code 1 and the agent works as before. " +
                     "Linux needs the distribution's GTK 3 and libayatana-appindicator3; GNOME shows the icon with its AppIndicator extension."),
        new("logout", "",
            "Revoke this device on the server and delete the device token and the local state of this OS user.",
            [ProxyOverride, CertificateOverride],
            $"POST {Base}/logout", ["agent.device-revoked"], AgentCommands.LogoutAsync, Confirm: true,
            Details: "The server copies of the synced folders are kept; delete them in the dashboard if they are no longer needed."),
        new("configure", "",
            "Show the effective settings and where they come from, or change the settings of this OS user or of the computer.",
            [
                AgentOption.Text("server", "url", "The server address that enroll uses when none is given."),
                AgentOption.Text("device-name", "name", "The device name sent at enrollment."),
                AgentOption.Text("proxy", "url", "An explicit HTTP proxy (default: the system proxy, HTTPS_PROXY and NO_PROXY)."),
                AgentOption.Text("extra-root-certificate", "file", "A PEM or DER root certificate trusted in addition to the system's (TLS-inspecting proxies, a private CA)."),
                AgentOption.Text("extra-exclude", "pattern", "A gitignore-style pattern excluded in addition to the server's rules.", repeatable: true),
                AgentOption.Text("unset", "setting", "Remove a setting from the file.", repeatable: true),
                AgentOption.Text("import", "file", "Take the settings of a JSON file in the agent.json format (installers, MDM)."),
                AgentOption.Text("import-next-to", "file", "Take the settings of contextindex-agent.json in the folder of this file, if there is one (installers pass their own path)."),
                AgentOption.Text("scope", "user|machine", "The file to change (default: machine when run as administrator or root, else user)."),
            ],
            null, [], AgentCommands.ConfigureAsync,
            Details: "Precedence, highest first: policy (on Windows the Group Policy or Intune settings, or a locked machine configuration with \"locked\": true), " +
                     "command-line options, CONTEXTINDEX_AGENT_* environment variables, the user configuration, the machine configuration, the values the Windows " +
                     "installer wrote. An imported file with \"locked\": true locks the machine configuration. The server's policy always wins for limits, exclusions " +
                     "and secret scanning."),
        new("autostart", "<install|uninstall|status>",
            "Start the agent in the background at every sign-in of this OS user (or of every user), remove that start, or show it.",
            [
                AgentOption.Flag("all-users", "For every user of this computer instead of this OS user only (needs an elevated prompt or root)."),
                AgentOption.Flag("start", "With install: also start the agent now (this OS user only)."),
            ],
            null, [], AutostartCommand.RunAsync,
            Details: "Windows: a scheduled task started at sign-in (\"ContextIndex Agent\" for every user); macOS: a LaunchAgent; Linux: a systemd user unit. " +
                     "The agent always runs as the signed-in user, never as a service, and starts 'contextindex-agent run --background'. status ends with exit code 1 " +
                     "when nothing is installed."),
        new("tools", "<list|setup|remove> [tool]",
            "Set up the company's ContextIndex MCP server in Claude Code, VS Code and Cursor of this OS user, show that setup, or remove it.",
            [
                AgentOption.Flag("dry-run", "With setup or remove: show which files would change and how, without writing anything."),
                AgentOption.Text("auth", "oauth|api-key", "With setup: how the tool signs in (default: oauth when the server lets applications register themselves, else api-key)."),
                AgentOption.Text("client-id", "id", "With setup and OAuth: the client ID your administrator registered, for a server without self-registration."),
                AgentOption.Flag("replace", "With setup: overwrite a server named contextindex that points somewhere else."),
                AgentOption.Text("server", "url", "The server address (default: the server this computer is enrolled with, else the configured one)."),
                ProxyOverride, CertificateOverride,
            ],
            "GET /.well-known/oauth-authorization-server", [], ToolsCommand.RunAsync,
            Details: "The tool is claude, vscode, cursor or all (every tool found for this OS user). Nothing is written without this command. " +
                     "Only the entry named contextindex is added, changed or removed in the tool's user-wide configuration file; other servers and settings stay, " +
                     "the previous file is kept as a backup, and a file that is not plain JSON (comments included) is left untouched. " +
                     "No password, device token or API key is written: with OAuth the tool signs you in through the browser, with api-key the entry only names " +
                     "where the tool reads your read-only API key from."),
    ];

    public static AgentCommand? Find(string name) => All.FirstOrDefault(c => c.Name == name);
}
