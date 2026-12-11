// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Auditing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Parity;

/// <summary>
/// The guard of the owner's rule "every action of the user interface is also possible over the HTTP API and the CLI" (docs/CLI-API-PARITY.md):
/// the matrix names only endpoints and commands that exist, every state-changing endpoint has a CLI command (or a reason), every audited action
/// is in the matrix (or written by the system), and the committed document is generated from the matrix (CONTEXTINDEX_UPDATE_PARITY_DOCS=1
/// rewrites it).
/// </summary>
public sealed partial class ParityGuardTests(ParityGuardTests.Fixture fixture) : IClassFixture<ParityGuardTests.Fixture>
{
    public sealed class Fixture : WebTestFactory;

    /// <summary>State-changing endpoints without a CLI command, each with the reason.</summary>
    public static readonly IReadOnlyDictionary<string, string> EndpointsWithoutCommand = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["POST /api/v1/chat/conversations/{id}/viewed"] = "An unread marker of the interface.",
        ["POST /api/agent/v1/enroll"] = "The client agent protocol (contextindex-agent enroll), not an action of the dashboard.",
        ["POST /api/agent/v1/hello"] = "The client agent protocol (the agent's handshake with its device token).",
        ["POST /api/agent/v1/token/confirm"] = "The client agent protocol (the agent confirms its rotated device token).",
        ["POST /api/agent/v1/logout"] = "The client agent protocol (contextindex-agent logout).",
        ["POST /api/agent/v1/connect"] = "The client agent protocol (contextindex-agent enroll without a code starts the browser approval).",
        ["POST /api/agent/v1/connect/poll"] = "The client agent protocol (contextindex-agent enroll waits for the browser approval).",
        ["POST /api/v1/account/agent/connect/{userCode}/approve"] = "The browser approval of a client agent: it must happen in a signed-in browser session (the device-authorization step).",
        ["POST /api/v1/account/agent/connect/{userCode}/deny"] = "The browser approval of a client agent: it must happen in a signed-in browser session (the device-authorization step).",
        ["POST /api/agent/v1/sources/{sourceId}/sessions"] = AgentSync,
        ["PUT /api/agent/v1/sessions/{sessionId}/manifest"] = AgentSync,
        ["PUT /api/agent/v1/sessions/{sessionId}/changes"] = AgentSync,
        ["POST /api/agent/v1/sessions/{sessionId}/commit"] = AgentSync,
        ["DELETE /api/agent/v1/sessions/{sessionId}"] = AgentSync,
        ["POST /api/agent/v1/blobs/packs"] = AgentSync,
        ["POST /api/agent/v1/blobs/uploads"] = AgentSync,
        ["PUT /api/agent/v1/blobs/uploads/{uploadId}/parts/{partNumber}"] = AgentSync,
        ["POST /api/agent/v1/blobs/uploads/{uploadId}/complete"] = AgentSync,
        ["POST /api/agent/v1/sources/{sourceId}/takeover"] = "The client agent protocol (the agent takes a synced folder over for its device).",
        ["POST /api/agent/v1/sources"] = "The client agent protocol (the agent registers a local folder of its device as a synced folder of a personal project).",
        ["DELETE /api/agent/v1/sources/{sourceId}"] = "The client agent protocol (the agent stops syncing a folder of its device, keeping or deleting its server copy).",
    };

    private const string AgentSync = "The client agent sync protocol (the agent's sync of a folder), not an action of the dashboard.";

    private static readonly string[] Mutating = [HttpMethods.Post, HttpMethods.Put, HttpMethods.Patch, HttpMethods.Delete];

    /// <summary>"METHOD /route" of every API endpoint of the running application, route constraints removed ({id:guid} → {id}).</summary>
    private HashSet<string> Routes(bool mutatingOnly = false) =>
        fixture.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true)
            .SelectMany(e => (e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? []).Select(m => (Method: m, Endpoint: e)))
            .Where(x => !mutatingOnly || Mutating.Contains(x.Method, StringComparer.OrdinalIgnoreCase))
            .Select(x => x.Method + " " + Normalize(x.Endpoint.RoutePattern.RawText!))
            .ToHashSet(StringComparer.Ordinal);

    public static string Normalize(string route) => Constraint().Replace(route.TrimEnd('/'), "{$1}");

    private static IEnumerable<string> Split(string? apis) =>
        (apis ?? "").Split(", ", StringSplitOptions.RemoveEmptyEntries).Select(a => a.Split(' ', 2)).Select(p => p[0] + " " + Normalize(p[1]));

    [Fact]
    public void The_matrix_names_only_endpoints_that_exist()
    {
        var routes = Routes();
        Assert.True(routes.Count > 250, $"Only {routes.Count} API routes were found.");
        // The OAuth client endpoints exist only with OAuth enabled (not in the test host): known by name.
        var missing = ParityCatalog.Rows.SelectMany(r => Split(r.Api).Select(a => (r.Action, a)))
            .Where(x => !routes.Contains(x.a) && !x.a.Contains("/oauth-clients", StringComparison.Ordinal)).ToList();
        Assert.True(missing.Count == 0, "Unknown endpoints in ParityCatalog:\n" + string.Join("\n", missing.Select(m => $"{m.Action}: {m.a}")));
    }

    [Fact]
    public void The_matrix_names_only_commands_that_exist_and_complete_rows_have_both()
    {
        var commands = CliCatalog.All.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
        var missing = ParityCatalog.Rows.SelectMany(r => r.CliCommands.Select(c => (r.Action, c))).Where(x => !commands.Contains(x.c)).ToList();
        Assert.True(missing.Count == 0, "Unknown CLI commands in ParityCatalog:\n" + string.Join("\n", missing.Select(m => $"{m.Action}: {m.c}")));
        var incomplete = ParityCatalog.Rows.Where(r => r.Status == ParityStatus.Complete && (r.Api is null || r.Cli is null)).Select(r => r.Action).ToList();
        Assert.True(incomplete.Count == 0, "Rows marked complete without an endpoint or a command:\n" + string.Join("\n", incomplete));
        var unexplained = ParityCatalog.Rows.Where(r => r.Status != ParityStatus.Complete && string.IsNullOrWhiteSpace(r.Note)).Select(r => r.Action).ToList();
        Assert.True(unexplained.Count == 0, "Rows that are not complete need a note:\n" + string.Join("\n", unexplained));
    }

    [Fact]
    public void Every_command_names_endpoints_that_exist_and_actions_of_the_audit_catalog()
    {
        var routes = Routes();
        foreach (var command in CliCatalog.All)
        {
            foreach (var api in Split(command.Api).Where(a => !a.Contains("/oauth-clients", StringComparison.Ordinal)))
                Assert.True(routes.Contains(api), $"{command.Name}: {api} does not exist.");
            foreach (var action in command.Audit) Assert.True(AuditActions.Find(action) is not null, $"{command.Name}: {action} is not in the audit catalog.");
            if (command.Modes.HasFlag(CliModes.Remote)) Assert.False(command.Api is null, $"{command.Name} runs remotely but names no endpoint.");
        }
    }

    [Fact]
    public void Every_state_changing_endpoint_has_a_command()
    {
        var covered = CliCatalog.All.SelectMany(c => Split(c.Api)).ToHashSet(StringComparer.Ordinal);
        var mutating = Routes(mutatingOnly: true);
        var missing = mutating.Where(r => !covered.Contains(r) && !EndpointsWithoutCommand.ContainsKey(r)).Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, "State-changing endpoints without a CLI command (add one to the CLI catalog, or a reason to EndpointsWithoutCommand):\n" +
                                        string.Join("\n", missing));
        Assert.All(EndpointsWithoutCommand.Keys, k => Assert.Contains(k, mutating));
    }

    [Fact]
    public void Every_audited_action_is_in_the_matrix_or_written_by_the_system()
    {
        var inRows = ParityCatalog.Rows.SelectMany(r => r.AuditActions).ToHashSet(StringComparer.Ordinal);
        foreach (var action in inRows) Assert.True(AuditActions.Find(action) is not null, $"{action} (ParityCatalog) is not in the audit catalog.");
        foreach (var action in ParityCatalog.SystemActions.Keys) Assert.True(AuditActions.Find(action) is not null, $"{action} (SystemActions) is not in the audit catalog.");
        var missing = AuditActions.All.Select(a => a.Name).Where(a => !inRows.Contains(a) && !ParityCatalog.SystemActions.ContainsKey(a) && !ParityCatalog.RetiredActions.Contains(a)).ToList();
        Assert.True(missing.Count == 0, "Audited actions that are in no row of the parity matrix (a new UI action needs its endpoint, its CLI command and a row; " +
                                        "an action the server writes by itself goes to SystemActions):\n" + string.Join("\n", missing));
    }

    [Fact]
    public void The_parity_document_is_generated_from_the_matrix()
    {
        var path = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "docs", "CLI-API-PARITY.md");
        var generated = Generate();
        var current = File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n") : "";
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_UPDATE_PARITY_DOCS") == "1" && current != generated)
        {
            File.WriteAllText(path, generated);
            current = generated;
        }
        Assert.True(current == generated, "docs/CLI-API-PARITY.md is out of date: run ParityGuardTests with CONTEXTINDEX_UPDATE_PARITY_DOCS=1.");
    }

    /// <summary>The Markdown of docs/CLI-API-PARITY.md.</summary>
    public static string Generate()
    {
        // Sales are closed: the sales endpoints, commands and rows are left out of the document (SalesClosedDocs); the guards above check every row.
        var rows = ParityCatalog.Rows.Select(SalesClosedDocs.DocumentedRow).OfType<ParityRow>().ToList();
        string Count(Func<ParityRow, bool> predicate) => rows.Count(predicate).ToString(CultureInfo.InvariantCulture);
        bool HadApi(ParityRow r) => r.Before is "api" or "api+cli";
        bool HadCli(ParityRow r) => r.Before is "cli" or "api+cli";
        var text = new StringBuilder();
        text.Append("""
            # CLI and API parity

            Every action an administrator or user can do in the web UI must also be possible over the HTTP API (`/api/v1`) and with the
            command-line tool (`contextindex`). This matrix lists every action and read view of the UI with the service behind it, the endpoint, the
            CLI command, who may do it and the audit entry it writes.

            **Generated** from `tests/ContextIndex.IntegrationTests/Parity/ParityCatalog.cs` by `ParityGuardTests` (run them with
            `CONTEXTINDEX_UPDATE_PARITY_DOCS=1` after changing the catalog). The tests keep it green: every endpoint and command named here exists,
            every state-changing endpoint has a CLI command, and every audited action is in a row or written by the server itself. A new UI action
            writes a new audit action, so it fails the build until it has its endpoint, its command and its row.

            ## How the CLI reaches the server

            - **Local mode** (default): the command works in its own process on the data directory and the database, as a local administrator
              (audited as `cli:<operating-system user>`, channel `cli`). Project and settings changes are signalled to a server running on the same
              data directory (`<data>/signals`, read every two seconds): it refreshes its watchers, queues configuration-change runs and reloads the
              settings. Users, grants and API keys are read from the database at each request (the permission cache lives 20 seconds).
            - **Remote mode**: `--server <url>` (or `CONTEXTINDEX_SERVER`) calls the HTTP API with an API key from `CONTEXTINDEX_API_KEY` or
              `--api-key-file` (never on the command line). The key's owner is the actor (channel `api`). Keys have scopes: `read` (default),
              `write` (the owner's non-administrative actions) and `admin` (administration; the owner must be an administrator). Scopes never apply
              on MCP and never exceed the owner's rights; credentials (passwords, sign-in methods) stay in the browser.
            - Commands that change what a running server holds in memory (devices, loaded models, runs, logs, the sign-in policy, notification
              channels, monitoring) are **remote only**: a local change would not reach the server. They say so when run without `--server`.

            """);
        text.Append("\n## Summary\n\n| | Rows | With API | With CLI | With both |\n|---|---:|---:|---:|---:|\n");
        text.Append($"| Before | {rows.Count} | {Count(HadApi)} | {Count(HadCli)} | {Count(r => HadApi(r) && HadCli(r))} |\n");
        text.Append($"| Now | {rows.Count} | {Count(r => r.Api is not null)} | {Count(r => r.Cli is not null)} | {Count(r => r.Api is not null && r.Cli is not null)} |\n\n");
        text.Append("Before, every endpoint except the knowledge reads needed a browser session: API keys were read-only, so \"With API\" of the first line was " +
                    "usable by tools only for read views. Now API keys with the `write` or `admin` scope reach every endpoint their owner may use.\n\n");
        text.Append($"Status now: {Count(r => r.Status == ParityStatus.Complete)} complete, {Count(r => r.Status == ParityStatus.InteractiveOnly)} browser only by design, " +
                    $"{Count(r => r.Status == ParityStatus.Gap)} open gaps, {Count(r => r.Status == ParityStatus.NotApplicable)} not applicable. " +
                    $"CLI commands: {CliCatalog.All.Count} ({CliCatalog.All.Count(c => c.Modes == CliModes.Local)} local only, " +
                    $"{CliCatalog.All.Count(c => c.Modes == CliModes.Remote)} remote only, {CliCatalog.All.Count(c => c.Modes == CliModes.Both)} both).\n");
        foreach (var area in rows.Select(r => r.Area).Distinct())
        {
            text.Append($"\n## {area}\n\n| UI | Action | | Service | HTTP API | CLI | Permission | Audit | Status | Before |\n|---|---|---|---|---|---|---|---|---|---|\n");
            foreach (var r in rows.Where(r => r.Area == area))
            {
                var status = r.Status switch
                {
                    ParityStatus.Complete => "✅",
                    ParityStatus.InteractiveOnly => "🔒 browser only",
                    ParityStatus.Gap => "⚠️ gap",
                    _ => "n/a",
                } + (r.Note is null ? "" : ": " + r.Note);
                text.Append($"| {r.Ui} | {r.Action} | {(r.Write ? "W" : "R")} | {r.Service} | {Code(r.ApiRoutes)} | {Code(r.CliCommands)} | {r.Permission} | " +
                            $"{Code(r.AuditActions)} | {status} | {r.Before} |\n");
            }
        }
        text.Append("\n## Endpoints without a CLI command\n\n");
        foreach (var (endpoint, reason) in EndpointsWithoutCommand) text.Append($"- `{endpoint}`: {reason}\n");
        text.Append("\n## Audited actions written by the server itself\n\n");
        foreach (var (action, reason) in ParityCatalog.SystemActions) text.Append($"- `{action}`: {SalesClosedDocs.Text(reason)}\n");
        // The raw string literal has the line endings of this file's checkout: normalized like the file it is compared with.
        return text.ToString().ReplaceLineEndings("\n");
    }

    private static string Code(IEnumerable<string> items)
    {
        var list = items.ToList();
        return list.Count == 0 ? "–" : string.Join("<br/>", list.Select(i => "`" + i + "`"));
    }

    [GeneratedRegex(@"\{([A-Za-z]+):[^}]+\}")]
    private static partial Regex Constraint();
}
